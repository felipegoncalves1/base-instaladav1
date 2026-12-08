using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Diretorio;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Configuracoes;

/// <summary>
/// Configuração do AD/LDAP (LdapController do Node): leitura com os padrões e as senhas mascaradas, teste de autenticação/comunicação e
/// gravação — que só acontece depois de um teste bem-sucedido com os valores resolvidos (as senhas não reenviadas vêm do banco). Como no Node,
/// as senhas ficam em texto puro em <c>system_configs</c>.
/// </summary>
public sealed class LdapSettingsService(
    ISystemConfigRepository configs,
    LdapDirectoryService directory,
    IUnitOfWork unitOfWork,
    IAuditTrail audit,
    ICurrentUser currentUser)
{
    private static Error BadRequest(string message) => new(ErrorType.Validation, message, "BAD_REQUEST");

    private static readonly string[] BooleanKeys = ["ldap_enforce_precheck", "ldap_tls_reject_unauthorized", "ldap_tls_use_system_ca", "ldap_tls_skip_hostname_check"];

    private static readonly string[] AttrKeys =
    [
        "ldap_attr_display_name", "ldap_attr_sam_account_name", "ldap_attr_mail", "ldap_attr_enabled", "ldap_attr_department", "ldap_attr_title",
        "ldap_attr_manager", "ldap_attr_last_logon_date",
    ];

    /// <summary><c>LDAP_DEFAULTS</c> do Node (a ordem das chaves da resposta).</summary>
    private static Dictionary<string, object?> Defaults() => new(StringComparer.Ordinal)
    {
        ["ldap_url"] = "",
        ["ldap_base_dn"] = "",
        ["ldap_bind_dn"] = "",
        ["ldap_bind_password"] = SettingsMessages.MaskedPassword,
        ["ldap_auth_username"] = "",
        ["ldap_auth_password"] = SettingsMessages.MaskedPassword,
        ["ldap_timeout_ms"] = 5000,
        ["ldap_tls_reject_unauthorized"] = true,
        ["ldap_tls_use_system_ca"] = false,
        ["ldap_tls_ca_pem"] = "",
        ["ldap_tls_server_name"] = "",
        ["ldap_tls_skip_hostname_check"] = false,
        ["ldap_enforce_precheck"] = true,
        ["ldap_attr_display_name"] = "displayName",
        ["ldap_attr_sam_account_name"] = "sAMAccountName",
        ["ldap_attr_mail"] = "mail",
        ["ldap_attr_enabled"] = "userAccountControl",
        ["ldap_attr_department"] = "department",
        ["ldap_attr_title"] = "title",
        ["ldap_attr_manager"] = "manager",
        ["ldap_attr_last_logon_date"] = "lastLogonTimestamp",
    };

    private async Task<Dictionary<string, string>> ReadMapAsync(CancellationToken cancellationToken) =>
        (await configs.ListAsync(LdapDirectoryService.ConfigKeys, cancellationToken))
        .GroupBy(c => c.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Last().Value, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// GET /api/settings/ldap: os padrões sobrepostos pelo banco — booleanos pelo <c>readConfigBoolean</c> do Node de 30/11 ("0", "false", "no",
    /// "off" e vazio = falso), tempo limite pelo <c>Number(valor) || 5000</c> e senhas sempre "********".
    /// </summary>
    public async Task<IReadOnlyDictionary<string, object?>> GetAsync(CancellationToken cancellationToken = default)
    {
        var result = Defaults();
        foreach (var row in await configs.ListAsync(LdapDirectoryService.ConfigKeys, cancellationToken))
        {
            var lowered = row.Key.ToLowerInvariant();
            if (BooleanKeys.Contains(lowered)) result[lowered] = ConfigBoolean.Read(row.Value);
            else if (lowered == "ldap_timeout_ms") result[lowered] = NodeCompat.JsNumber(row.Value) is var n && (double.IsNaN(n) || n == 0) ? 5000 : n;
            else if (lowered is not ("ldap_bind_password" or "ldap_auth_password")) result[lowered] = row.Value;
        }
        result["ldap_bind_password"] = SettingsMessages.MaskedPassword;
        result["ldap_auth_password"] = SettingsMessages.MaskedPassword;
        return result;
    }

    /// <summary>
    /// POST /api/settings/ldap/test: URL e usuário obrigatórios (400); senha digitada ou, mascarada ("********") ou vazia, a gravada
    /// (<c>LDAP_AUTH_PASSWORD</c>, <c>LDAP_BIND_PASSWORD</c>) e, sem nada no banco, a do ambiente (<c>LDAP_AUTH_PASSWORD</c> → <c>LDAP_BIND_PASSWORD</c>) —
    /// a ordem do LdapService (Node de 30/11); sem senha em lugar nenhum = 400 com a mesma mensagem; falha = 400 BAD_REQUEST com a mensagem do teste.
    /// </summary>
    public async Task<Result> TestAsync(SettingsBody body, CancellationToken cancellationToken = default)
    {
        if (!body.IsTruthy("ldap_url") || !body.IsTruthy("ldap_auth_username")) return BadRequest(SettingsMessages.LdapTesteObrigatorios);

        var password = body.UsableSecret("ldap_auth_password");
        if (password is null)
        {
            var current = await ReadMapAsync(cancellationToken);
            password = current.GetValueOrDefault("LDAP_AUTH_PASSWORD") is { Length: > 0 } auth ? auth
                : current.GetValueOrDefault("LDAP_BIND_PASSWORD") is { Length: > 0 } bind ? bind
                : directory.EnvironmentAuthPassword;
        }
        if (string.IsNullOrEmpty(password)) return BadRequest(SettingsMessages.LdapTesteObrigatorios);

        var timeout = body.Number("ldap_timeout_ms");
        var result = await directory.TestConnectionAsync(new LdapTestInput(body.Text("ldap_url"), body.Text("ldap_auth_username"),
            password, double.IsNaN(timeout) || timeout == 0 ? 5000 : timeout, body.IsNotFalse("ldap_tls_reject_unauthorized"),
            body.IsTrue("ldap_tls_use_system_ca"), body.TextOrEmpty("ldap_tls_ca_pem"), body.TextOrEmpty("ldap_tls_server_name"),
            body.IsTrue("ldap_tls_skip_hostname_check")), cancellationToken);
        return result.Success ? Result.Success() : BadRequest(string.IsNullOrEmpty(result.Error) ? SettingsMessages.LdapTesteFalhou : result.Error);
    }

    /// <summary>
    /// PUT /api/settings/ldap: URL e base DN obrigatórias (400); usuário de consulta = o enviado, o gravado, o bind DN enviado ou o gravado;
    /// senha = a enviada (se não for a máscara) ou a gravada; sem os dois = 400; testa a conexão com esses valores (falha = 400 "Nao foi possivel
    /// salvar..."); grava as 19 chaves (e as senhas só quando enviadas de verdade) numa transação; trilha <c>alteracao_configuracao_ldap</c>
    /// (CA PEM como "[INFORMADO]"/"[VAZIO]", sem senhas).
    /// </summary>
    public async Task<Result> UpdateAsync(SettingsBody body, CancellationToken cancellationToken = default)
    {
        if (!body.IsTruthy("ldap_url") || !body.IsTruthy("ldap_base_dn")) return BadRequest(SettingsMessages.LdapObrigatorios);

        var current = await ReadMapAsync(cancellationToken);
        string? Current(string key) => current.GetValueOrDefault(key);
        var resolvedAuthUsername =
            body.IsTruthy("ldap_auth_username") ? body.Text("ldap_auth_username")
            : Current("LDAP_AUTH_USERNAME") is { Length: > 0 } savedUser ? savedUser
            : body.IsTruthy("ldap_bind_dn") ? body.Text("ldap_bind_dn")
            : Current("LDAP_BIND_DN") ?? string.Empty;
        var incomingAuthPassword = body.IsTruthy("ldap_auth_password") ? body.Text("ldap_auth_password") : string.Empty;
        var resolvedAuthPassword = incomingAuthPassword.Length > 0 && incomingAuthPassword != SettingsMessages.MaskedPassword
            ? incomingAuthPassword
            : Current("LDAP_AUTH_PASSWORD") is { Length: > 0 } savedPassword ? savedPassword : Current("LDAP_BIND_PASSWORD") ?? string.Empty;
        if (resolvedAuthUsername.Length == 0 || resolvedAuthPassword.Length == 0) return BadRequest(SettingsMessages.LdapCredenciaisObrigatorias);

        var testTimeout = body.IsTruthy("ldap_timeout_ms") ? body.Number("ldap_timeout_ms")
            : Current("LDAP_TIMEOUT_MS") is { Length: > 0 } savedTimeout ? NodeCompat.JsNumber(savedTimeout) : 5000;
        var test = await directory.TestConnectionAsync(new LdapTestInput(body.Text("ldap_url"), resolvedAuthUsername, resolvedAuthPassword, testTimeout,
            body.IsNotFalse("ldap_tls_reject_unauthorized"), body.IsTrue("ldap_tls_use_system_ca"),
            body.IsTruthy("ldap_tls_ca_pem") ? body.Text("ldap_tls_ca_pem") : Current("LDAP_TLS_CA_PEM") ?? string.Empty,
            body.IsTruthy("ldap_tls_server_name") ? body.Text("ldap_tls_server_name") : Current("LDAP_TLS_SERVER_NAME") ?? string.Empty,
            body.IsTrue("ldap_tls_skip_hostname_check")), cancellationToken);
        if (!test.Success) return BadRequest(SettingsMessages.LdapSalvarFalhou(test.Error));

        var timeout = body.Number("ldap_timeout_ms");
        var savedTimeoutValue = double.IsNaN(timeout) || timeout == 0 ? 5000 : timeout;
        string Attr(string key, string fallback) => body.IsTruthy(key) ? body.Text(key) : fallback;
        var updates = new List<SystemConfigEntry>
        {
            new("LDAP_URL", body.Text("ldap_url")),
            new("LDAP_BASE_DN", body.Text("ldap_base_dn")),
            new("LDAP_BIND_DN", body.TextOrEmpty("ldap_bind_dn")),
            new("LDAP_AUTH_USERNAME", resolvedAuthUsername),
            new("LDAP_TIMEOUT_MS", NodeCompat.NumberToString(savedTimeoutValue)),
            new("LDAP_TLS_REJECT_UNAUTHORIZED", body.IsNotFalse("ldap_tls_reject_unauthorized") ? "true" : "false"),
            new("LDAP_TLS_USE_SYSTEM_CA", body.IsTrue("ldap_tls_use_system_ca") ? "true" : "false"),
            new("LDAP_TLS_CA_PEM", body.TextOrEmpty("ldap_tls_ca_pem")),
            new("LDAP_TLS_SERVER_NAME", body.TextOrEmpty("ldap_tls_server_name")),
            new("LDAP_TLS_SKIP_HOSTNAME_CHECK", body.IsTrue("ldap_tls_skip_hostname_check") ? "true" : "false"),
            new("LDAP_ENFORCE_PRECHECK", body.IsNotFalse("ldap_enforce_precheck") ? "true" : "false"),
            new("LDAP_ATTR_DISPLAY_NAME", Attr("ldap_attr_display_name", "displayName")),
            new("LDAP_ATTR_SAM_ACCOUNT_NAME", Attr("ldap_attr_sam_account_name", "sAMAccountName")),
            new("LDAP_ATTR_MAIL", Attr("ldap_attr_mail", "mail")),
            new("LDAP_ATTR_ENABLED", Attr("ldap_attr_enabled", "userAccountControl")),
            new("LDAP_ATTR_DEPARTMENT", Attr("ldap_attr_department", "department")),
            new("LDAP_ATTR_TITLE", Attr("ldap_attr_title", "title")),
            new("LDAP_ATTR_MANAGER", Attr("ldap_attr_manager", "manager")),
            new("LDAP_ATTR_LAST_LOGON_DATE", Attr("ldap_attr_last_logon_date", "lastLogonTimestamp")),
        };
        if (body.IsTruthy("ldap_bind_password") && body.Text("ldap_bind_password") != SettingsMessages.MaskedPassword)
            updates.Add(new("LDAP_BIND_PASSWORD", body.Text("ldap_bind_password")));
        if (incomingAuthPassword.Length > 0 && incomingAuthPassword != SettingsMessages.MaskedPassword)
            updates.Add(new("LDAP_AUTH_PASSWORD", incomingAuthPassword));

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await configs.StageUpsertAsync(updates, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);

        var values = new AuditValues();
        void Raw(string key)
        {
            if (body[key] is { } value) values[key] = value;
        }
        Raw("ldap_url");
        Raw("ldap_base_dn");
        Raw("ldap_bind_dn");
        values["ldap_auth_username"] = resolvedAuthUsername;
        values["ldap_timeout_ms"] = savedTimeoutValue;
        values["ldap_tls_reject_unauthorized"] = body.IsNotFalse("ldap_tls_reject_unauthorized");
        values["ldap_tls_use_system_ca"] = body.IsTrue("ldap_tls_use_system_ca");
        values["ldap_tls_ca_pem"] = body.IsTruthy("ldap_tls_ca_pem") ? "[INFORMADO]" : "[VAZIO]";
        values["ldap_tls_server_name"] = body.IsTruthy("ldap_tls_server_name") ? (object?)body["ldap_tls_server_name"] : "[VAZIO]";
        values["ldap_tls_skip_hostname_check"] = body.IsTrue("ldap_tls_skip_hostname_check");
        values["ldap_enforce_precheck"] = body.IsNotFalse("ldap_enforce_precheck");
        foreach (var key in AttrKeys) Raw(key);
        await audit.LogAsync(new AuditEntry("alteracao_configuracao_ldap", "system_configs", AuditResult.Success)
        {
            ActorUserId = currentUser.Id, NewValues = values,
        }, cancellationToken);
        return Result.Success();
    }
}
