using System.Globalization;
using System.Numerics;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Techub.BaseInstalada.Application.Auth;
using Techub.BaseInstalada.Application.Configuracoes;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Diretorio;

/// <summary>Usuário encontrado no AD (<c>DirectoryUser</c> do LdapService do Node).</summary>
public sealed record DirectoryEntry(
    string Dn,
    string Name,
    string Email,
    string Login,
    string? UserPrincipalName,
    bool? Enabled,
    bool Locked,
    bool Expired,
    bool Restricted,
    string? Department,
    string? Title,
    string? Manager,
    string? LastLogonDate);

/// <summary>Configuração efetiva do LDAP (<c>LdapRuntimeConfig</c> do Node).</summary>
public sealed record LdapRuntimeConfig(
    string Url, string BaseDn, string BindDn, string BindPassword, string AuthUsername, string AuthPassword, int TimeoutMs,
    bool TlsRejectUnauthorized, bool TlsUseSystemCa, string TlsCaPem, string TlsServerName, bool TlsSkipHostnameCheck, bool EnforcePrecheck,
    string AttrDisplayName, string AttrSamAccountName, string AttrMail, string AttrEnabled, string AttrDepartment, string AttrTitle,
    string AttrManager, string AttrLastLogonDate);

/// <summary>Dados do teste de conexão (<c>LdapConnectionTestInput</c> do Node).</summary>
public sealed record LdapTestInput(
    string Url, string AuthUsername, string AuthPassword, double TimeoutMs, bool TlsRejectUnauthorized, bool TlsUseSystemCa, string TlsCaPem,
    string TlsServerName, bool TlsSkipHostnameCheck);

/// <summary>Resultado do teste de conexão: sucesso ou a mensagem de erro (já traduzida como o Node).</summary>
public sealed record LdapTestResult(bool Success, string? Error = null);

/// <summary>
/// Diretório (LdapService do Node): configuração (<c>system_configs</c> com a reserva das variáveis de ambiente), teste de conexão (bind com a
/// conta informada) e busca de usuário (bind de serviço + pesquisa por sAMAccountName/UPN/e-mail + escolha da melhor entrada), com as
/// mesmas regras de atributos do AD (conta desabilitada, bloqueada, expirada, senha expirada) e, desde a etapa 9, a autenticação da conta AD
/// no login (<c>authenticateAdUser</c>: bind de serviço, pesquisa, situação da conta e bind do usuário com o DN real). A conexão fica atrás do
/// <see cref="ILdapConnector"/>.
/// </summary>
public sealed class LdapDirectoryService(
    ISystemConfigRepository configs,
    ILdapConnector connector,
    IOptions<LdapEnvOptions> env,
    IClock clock,
    ILogger<LdapDirectoryService> logger)
{
    public static readonly string[] ConfigKeys =
    [
        "LDAP_URL", "LDAP_BASE_DN", "LDAP_BIND_DN", "LDAP_BIND_PASSWORD", "LDAP_AUTH_USERNAME", "LDAP_AUTH_PASSWORD", "LDAP_TIMEOUT_MS",
        "LDAP_TLS_REJECT_UNAUTHORIZED", "LDAP_TLS_USE_SYSTEM_CA", "LDAP_TLS_CA_PEM", "LDAP_TLS_SERVER_NAME", "LDAP_TLS_SKIP_HOSTNAME_CHECK",
        "LDAP_ENFORCE_PRECHECK", "LDAP_ATTR_DISPLAY_NAME", "LDAP_ATTR_SAM_ACCOUNT_NAME", "LDAP_ATTR_MAIL", "LDAP_ATTR_ENABLED",
        "LDAP_ATTR_DEPARTMENT", "LDAP_ATTR_TITLE", "LDAP_ATTR_MANAGER", "LDAP_ATTR_LAST_LOGON_DATE",
    ];

    public const string UntrustedCertificate =
        "Falha TLS no LDAP: certificado não confiável. Configure a CA pela tela (campo CA PEM), habilite uso das CAs do sistema, ou desative temporariamente a validação de certificado.";

    public const string HostnameMismatch =
        "Falha TLS no LDAP: o nome no certificado não corresponde ao host da URL. Use um hostname válido na URL LDAP, preencha o campo \"Server Name TLS (SNI)\", ou desative temporariamente a validação de nome do host.";

    public const string Unreachable = "Não foi possível conectar ao servidor LDAP.";

    /// <summary><c>LDAP_URL_INVALID_MESSAGE</c> do Node de 30/11: URL que o cliente LDAP recusa (antes o texto da biblioteca chegava à resposta).</summary>
    public const string UrlInvalida = "URL do servidor LDAP inválida. Use ldap://servidor:389 ou ldaps://servidor:636.";

    /// <summary>Código do erro de regra do check-ad com URL LDAP inválida (<c>LdapUrlError.code</c>).</summary>
    public const string UrlInvalidaCode = "LDAP_URL_INVALID";

    public const string ServiceBindFailed = "Falha na autenticação da conta de consulta LDAP.";
    public const string SearchFailed = "Falha ao pesquisar usuário no Active Directory.";
    public const string UserNotFound = "Usuário não encontrado no Active Directory.";
    public const string UserDisabled = "Usuário localizado no Active Directory, porém está desabilitado.";
    public const string UserLocked = "Usuário localizado no Active Directory, porém está bloqueado.";
    public const string UserRestricted = "Usuário localizado no Active Directory, porém não está apto para autenticação.";
    public const string InvalidCredentials = "Usuário ou senha inválidos.";
    public const string UserBindFailed = "Falha ao validar credenciais do usuário no Active Directory.";

    /// <summary>Senha da conta de consulta do ambiente (<c>env.ldap.authPassword</c>: <c>LDAP_AUTH_PASSWORD</c> → <c>LDAP_BIND_PASSWORD</c>).</summary>
    public string EnvironmentAuthPassword => env.Value.AuthPassword ?? string.Empty;

    /// <summary>
    /// <c>getLdapConfig</c>: cada chave do banco ou a variável de ambiente (o <c>||</c> do Node). A conta de consulta é a do banco
    /// (<c>LDAP_AUTH_*</c> ou <c>LDAP_BIND_*</c>) e, sem nada no banco, a do ambiente (<c>LDAP_AUTH_*</c> com reserva em <c>LDAP_BIND_*</c> — o Node de
    /// 30/11; antes só <c>LDAP_BIND_*</c>). Erro de leitura = só o ambiente.
    /// </summary>
    public async Task<LdapRuntimeConfig> GetConfigAsync(CancellationToken cancellationToken = default)
    {
        var e = env.Value;
        try
        {
            var map = (await configs.ListAsync(ConfigKeys, cancellationToken)).ToDictionary(c => c.Key, c => c.Value, StringComparer.OrdinalIgnoreCase);
            string? Raw(string key) => map.GetValueOrDefault(key);
            string Or(params string?[] values) => values.FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? string.Empty;
            return new LdapRuntimeConfig(
                Or(Raw("LDAP_URL"), e.Url), Or(Raw("LDAP_BASE_DN"), e.BaseDn), Or(Raw("LDAP_BIND_DN"), e.BindDn), Or(Raw("LDAP_BIND_PASSWORD"), e.BindPassword),
                Or(Raw("LDAP_AUTH_USERNAME"), Raw("LDAP_BIND_DN"), e.AuthUsername), Or(Raw("LDAP_AUTH_PASSWORD"), Raw("LDAP_BIND_PASSWORD"), e.AuthPassword),
                ParseNumber(Raw("LDAP_TIMEOUT_MS"), e.TimeoutMs),
                ParseBoolean(Raw("LDAP_TLS_REJECT_UNAUTHORIZED"), e.TlsRejectUnauthorized), ParseBoolean(Raw("LDAP_TLS_USE_SYSTEM_CA"), e.TlsUseSystemCa),
                Or(Raw("LDAP_TLS_CA_PEM"), e.TlsCaPem), Or(Raw("LDAP_TLS_SERVER_NAME"), e.TlsServerName),
                ParseBoolean(Raw("LDAP_TLS_SKIP_HOSTNAME_CHECK"), e.TlsSkipHostnameCheck), ParseBoolean(Raw("LDAP_ENFORCE_PRECHECK"), true),
                SanitizeAttrName(Or(Raw("LDAP_ATTR_DISPLAY_NAME"), "displayName"), "displayName"),
                SanitizeAttrName(Or(Raw("LDAP_ATTR_SAM_ACCOUNT_NAME"), "sAMAccountName"), "sAMAccountName"),
                SanitizeAttrName(Or(Raw("LDAP_ATTR_MAIL"), "mail"), "mail"),
                SanitizeAttrName(Or(Raw("LDAP_ATTR_ENABLED"), "userAccountControl"), "userAccountControl"),
                SanitizeAttrName(Or(Raw("LDAP_ATTR_DEPARTMENT"), "department"), "department"),
                SanitizeAttrName(Or(Raw("LDAP_ATTR_TITLE"), "title"), "title"),
                SanitizeAttrName(Or(Raw("LDAP_ATTR_MANAGER"), "manager"), "manager"),
                SanitizeAttrName(Or(Raw("LDAP_ATTR_LAST_LOGON_DATE"), "lastLogonTimestamp"), "lastLogonTimestamp"));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[LDAP Config Error] Falha ao ler as configurações do banco; usando as variáveis de ambiente.");
            return new LdapRuntimeConfig(e.Url, e.BaseDn, e.BindDn, e.BindPassword, e.AuthUsername, e.AuthPassword, e.TimeoutMs, e.TlsRejectUnauthorized,
                e.TlsUseSystemCa, e.TlsCaPem, e.TlsServerName, e.TlsSkipHostnameCheck, true, "displayName", "sAMAccountName", "mail",
                "userAccountControl", "department", "title", "manager", "lastLogonTimestamp");
        }
    }

    /// <summary>
    /// <c>testConnection</c>: tempo limite entre 1 e 120 s; bind com a conta informada; falha traduzida (<see cref="MapTlsError"/>) ou
    /// "Falha de autenticação/comunicação LDAP: &lt;mensagem&gt;". URL inválida = falha com <see cref="UrlInvalida"/> (o <c>tryCreateClient</c> do Node
    /// de 30/11; antes o erro da biblioteca saía do <c>try</c>).
    /// </summary>
    public async Task<LdapTestResult> TestConnectionAsync(LdapTestInput input, CancellationToken cancellationToken = default)
    {
        var timeoutMs = ParseNumber(input.TimeoutMs, env.Value.TimeoutMs);
        if (string.IsNullOrEmpty(input.Url) || string.IsNullOrEmpty(input.AuthUsername) || string.IsNullOrEmpty(input.AuthPassword))
            return new LdapTestResult(false, "URL, usuário e senha LDAP são obrigatórios para teste.");

        if (TrySettings(input.Url, timeoutMs, input.TlsRejectUnauthorized, input.TlsUseSystemCa, input.TlsCaPem, input.TlsServerName,
                input.TlsSkipHostnameCheck) is not { } settings)
            return new LdapTestResult(false, UrlInvalida);
        try
        {
            await using var session = await connector.ConnectAsync(settings, cancellationToken);
            await session.BindAsync(input.AuthUsername, input.AuthPassword, cancellationToken);
            return new LdapTestResult(true);
        }
        catch (LdapConnectorException ex)
        {
            return new LdapTestResult(false, MapTlsError(ex.Kind, ex.Message)
                ?? $"Falha de autenticação/comunicação LDAP: {(string.IsNullOrEmpty(ex.Message) ? "erro desconhecido" : ex.Message)}");
        }
    }

    /// <summary>
    /// <c>findUser</c>: configuração incompleta = nulo; bind de serviço e pesquisa; qualquer falha de comunicação = nulo (como o Node). URL
    /// inválida lança <see cref="LdapInvalidUrlException"/> — não é "usuário não encontrado": o check-ad responde 400 <c>LDAP_URL_INVALID</c> com
    /// <see cref="UrlInvalida"/> (o <c>LdapUrlError</c> do Node de 30/11).
    /// </summary>
    public async Task<DirectoryEntry?> FindUserAsync(string login, CancellationToken cancellationToken = default)
    {
        var config = await GetConfigAsync(cancellationToken);
        if (string.IsNullOrEmpty(config.Url) || string.IsNullOrEmpty(config.BaseDn) || string.IsNullOrEmpty(config.AuthUsername)
            || string.IsNullOrEmpty(config.AuthPassword))
            return null;

        var settings = Settings(config.Url, config.TimeoutMs, config.TlsRejectUnauthorized, config.TlsUseSystemCa, config.TlsCaPem,
            config.TlsServerName, config.TlsSkipHostnameCheck);
        try
        {
            await using var session = await connector.ConnectAsync(settings, cancellationToken);
            await session.BindAsync(config.AuthUsername, config.AuthPassword, cancellationToken);
            return PickBestEntry(await SearchUsersAsync(session, config, login, cancellationToken), login);
        }
        catch (LdapConnectorException ex)
        {
            logger.LogWarning("Busca no AD falhou ({Kind}).", ex.Kind);
            return null;
        }
    }

    /// <summary>
    /// <c>authenticateAdUser</c> do LdapService do Node, etapa a etapa, com os mesmos estágios, códigos e mensagens: sem URL = <c>connect</c>
    /// LDAP_CONNECTION_ERROR; sem base/conta de consulta = <c>service_bind</c> LDAP_SERVICE_BIND_FAILED; (1) bind de serviço — falha de rede/TLS
    /// traduzida = <c>connect</c>, outra = <c>service_bind</c>; (2) pesquisa (até 5 entradas) — <c>search</c> LDAP_OPERATION_ERROR; nenhuma entrada =
    /// LDAP_USER_NOT_FOUND; (3) situação da conta (<c>status_check</c>: desabilitada, bloqueada, expirada/senha expirada); (4) bind com o DN real e a
    /// senha digitada — credencial recusada (código 49, "data 52e", "invalid credentials") = <c>user_bind</c> LDAP_INVALID_CREDENTIALS. Qualquer outra
    /// falha = <c>connect</c> (traduzida ou "Não foi possível conectar…"). URL inválida = <c>connect</c>
    /// LDAP_CONNECTION_ERROR com <see cref="UrlInvalida"/> (o <c>tryCreateClient</c> do Node de 30/11; antes o erro da biblioteca chegava ao controller).
    /// </summary>
    public async Task<(DirectoryEntry? User, DirectoryAuthenticationFailure? Failure)> AuthenticateAsync(string loginInput, string password,
        CancellationToken cancellationToken = default)
    {
        var config = await GetConfigAsync(cancellationToken);
        if (string.IsNullOrEmpty(config.Url)) return Failure("connect", "LDAP_CONNECTION_ERROR", Unreachable);
        if (string.IsNullOrEmpty(config.BaseDn) || string.IsNullOrEmpty(config.AuthUsername) || string.IsNullOrEmpty(config.AuthPassword))
            return Failure("service_bind", "LDAP_SERVICE_BIND_FAILED", ServiceBindFailed);

        // URL que o cliente recusa = connect LDAP_CONNECTION_ERROR com a mensagem de regra (o tryCreateClient do Node de 30/11).
        if (TrySettings(config.Url, config.TimeoutMs, config.TlsRejectUnauthorized, config.TlsUseSystemCa, config.TlsCaPem,
                config.TlsServerName, config.TlsSkipHostnameCheck) is not { } settings)
            return Failure("connect", "LDAP_CONNECTION_ERROR", UrlInvalida);
        ILdapSession? session = null;
        try
        {
            // Etapa 1: bind de serviço (a conexão do ldapjs só abre no primeiro bind: falha de rede aparece aqui).
            try
            {
                session = await connector.ConnectAsync(settings, cancellationToken);
                await session.BindAsync(config.AuthUsername, config.AuthPassword, cancellationToken);
            }
            catch (LdapConnectorException ex)
            {
                return MapTlsError(ex.Kind, ex.Message) is { } tls
                    ? Failure("connect", "LDAP_CONNECTION_ERROR", tls)
                    : Failure("service_bind", "LDAP_SERVICE_BIND_FAILED", ServiceBindFailed);
            }

            // Etapa 2: pesquisa em subárvore por sAMAccountName/UPN/e-mail.
            IReadOnlyList<DirectoryEntry> users;
            try
            {
                users = await SearchUsersAsync(session, config, loginInput, cancellationToken);
            }
            catch (LdapConnectorException ex)
            {
                return MapTlsError(ex.Kind, ex.Message) is { } tls
                    ? Failure("connect", "LDAP_CONNECTION_ERROR", tls)
                    : Failure("search", "LDAP_OPERATION_ERROR", SearchFailed);
            }

            var target = PickBestEntry(users, loginInput);
            if (target is null) return Failure("search", "LDAP_USER_NOT_FOUND", UserNotFound);

            // Etapa 3: situação da conta no AD.
            if (StatusFailure(target) is { } status) return (null, status);

            // Etapa 4: bind do usuário com o DN real.
            try
            {
                await session.BindAsync(target.Dn, password, cancellationToken);
            }
            catch (LdapConnectorException ex)
            {
                if (MapTlsError(ex.Kind, ex.Message) is { } tls) return Failure("connect", "LDAP_CONNECTION_ERROR", tls);
                return IsInvalidCredentials(ex)
                    ? Failure("user_bind", "LDAP_INVALID_CREDENTIALS", InvalidCredentials)
                    : Failure("user_bind", "LDAP_OPERATION_ERROR", UserBindFailed);
            }
            return (target, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Autenticação no AD falhou ({Type}).", ex.GetType().Name);
            return Failure("connect", "LDAP_CONNECTION_ERROR",
                ex is LdapConnectorException ldap ? MapTlsError(ldap.Kind, ldap.Message) ?? Unreachable : Unreachable);
        }
        finally
        {
            if (session is not null) await session.DisposeAsync();
        }
    }

    /// <summary><c>mapStatusFailure</c>: desabilitada → LDAP_USER_DISABLED; bloqueada → LDAP_USER_LOCKED; expirada ou senha expirada → LDAP_USER_RESTRICTED.</summary>
    public static DirectoryAuthenticationFailure? StatusFailure(DirectoryEntry user) =>
        user.Enabled == false ? new DirectoryAuthenticationFailure("status_check", "LDAP_USER_DISABLED", UserDisabled)
        : user.Locked ? new DirectoryAuthenticationFailure("status_check", "LDAP_USER_LOCKED", UserLocked)
        : user.Expired || user.Restricted ? new DirectoryAuthenticationFailure("status_check", "LDAP_USER_RESTRICTED", UserRestricted)
        : null;

    /// <summary>Credencial recusada no bind do usuário: código 49 (<c>InvalidCredentialsError</c>), "data 52e" ou "invalid credentials" na mensagem.</summary>
    public static bool IsInvalidCredentials(LdapConnectorException ex)
    {
        var message = ex.Message.ToLowerInvariant();
        return ex.ResultCode == LdapConnectorException.InvalidCredentials || message.Contains("invalidcredential", StringComparison.Ordinal)
               || message.Contains("data 52e", StringComparison.Ordinal) || message.Contains("invalid credentials", StringComparison.Ordinal);
    }

    private static (DirectoryEntry?, DirectoryAuthenticationFailure?) Failure(string stage, string code, string message) =>
        (null, new DirectoryAuthenticationFailure(stage, code, message));

    /// <summary><c>searchUsers</c>: filtro do login, atributos do Node, até 5 entradas e o tempo limite em segundos; entradas sem DN ignoradas.</summary>
    private async Task<IReadOnlyList<DirectoryEntry>> SearchUsersAsync(ILdapSession session, LdapRuntimeConfig config, string loginInput,
        CancellationToken cancellationToken)
    {
        var entries = await session.SearchAsync(config.BaseDn, BuildSearchFilter(config, loginInput), SearchAttributes(config), 5,
            Math.Max(1, (int)Math.Ceiling(config.TimeoutMs / 1000d)), cancellationToken);
        return entries.Select(entry => MapEntry(entry, config, loginInput, clock.UtcNow)).OfType<DirectoryEntry>().ToList();
    }

    /// <summary><see cref="Settings"/> sem lançar: URL inválida = nulo (o <c>tryCreateClient</c> do Node).</summary>
    private static LdapConnectionSettings? TrySettings(string url, int timeoutMs, bool rejectUnauthorized, bool useSystemCa, string caPem,
        string serverName, bool skipHostnameCheck)
    {
        try
        {
            return Settings(url, timeoutMs, rejectUnauthorized, useSystemCa, caPem, serverName, skipHostnameCheck);
        }
        catch (LdapInvalidUrlException)
        {
            return null;
        }
    }

    private static LdapConnectionSettings Settings(string url, int timeoutMs, bool rejectUnauthorized, bool useSystemCa, string caPem,
        string serverName, bool skipHostnameCheck)
    {
        var endpoint = ParseUrl(url);
        var resolvedServerName = serverName.Trim() is { Length: > 0 } name ? name : endpoint.UrlHostname;
        return new LdapConnectionSettings(endpoint, timeoutMs, rejectUnauthorized, useSystemCa, NormalizePem(caPem), resolvedServerName,
            skipHostnameCheck);
    }

    // ── Regras puras do LdapService do Node ──────────────────────────────────────────────────────────────────────────────

    /// <summary><c>url.parse</c> do ldapjs: só <c>ldap:</c>/<c>ldaps:</c>; host vazio = localhost; porta ausente = 389/636.</summary>
    public static LdapEndpoint ParseUrl(string url)
    {
        if (!Uri.TryCreate(NodeCompat.JsTrim(url), UriKind.Absolute, out var uri)
            || uri.Scheme.ToLowerInvariant() is not ("ldap" or "ldaps"))
            throw new LdapInvalidUrlException(url);
        var secure = uri.Scheme.Equals("ldaps", StringComparison.OrdinalIgnoreCase);
        var host = string.IsNullOrEmpty(uri.DnsSafeHost) ? "localhost" : uri.DnsSafeHost;
        var hostname = string.IsNullOrEmpty(uri.Host) ? "localhost" : uri.Host;
        return new LdapEndpoint(host, uri.Port > 0 ? uri.Port : secure ? 636 : 389, secure, hostname);
    }

    /// <summary><c>parseBoolean</c> do LdapService: vazio = padrão; "true"/"1"/"yes" = sim; "false"/"0"/"no" = não; outro = padrão.</summary>
    public static bool ParseBoolean(string? value, bool defaultValue) =>
        string.IsNullOrEmpty(value) ? defaultValue : NodeCompat.JsTrim(value).ToLowerInvariant() switch
        {
            "true" or "1" or "yes" => true,
            "false" or "0" or "no" => false,
            _ => defaultValue,
        };

    /// <summary><c>parseNumber(valor, padrão, 1000, 120000)</c>: <c>Number(valor)</c>; NaN = padrão (sem limitar); senão a parte inteira limitada.</summary>
    public static int ParseNumber(double value, int defaultValue, int min = 1000, int max = 120000) =>
        double.IsNaN(value) ? defaultValue : (int)Math.Min(max, Math.Max(min, Math.Floor(value)));

    /// <summary>Texto do banco (ausente = <c>Number(undefined)</c> = NaN).</summary>
    public static int ParseNumber(string? value, int defaultValue, int min = 1000, int max = 120000) =>
        ParseNumber(value is null ? double.NaN : NodeCompat.JsNumber(value), defaultValue, min, max);

    /// <summary><c>sanitizeAttrName</c>: nome de atributo só com letras, dígitos, "_" e "-" (aparado); senão o padrão.</summary>
    public static string SanitizeAttrName(string? attr, string fallback)
    {
        var safe = NodeCompat.JsTrim(attr ?? string.Empty);
        return safe.Length > 0 && safe.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') ? safe : fallback;
    }

    /// <summary><c>normalizePem</c>: "\n" escrito por extenso vira quebra de linha; aparado.</summary>
    public static string NormalizePem(string? pem) => NodeCompat.JsTrim((pem ?? string.Empty).Replace("\\n", "\n", StringComparison.Ordinal));

    /// <summary>
    /// <c>mapTlsError</c>: a categoria da falha (o .NET identifica certificado e servidor inacessível pela biblioteca) e, como no Node, os textos
    /// conhecidos na mensagem; nada conhecido = nulo.
    /// </summary>
    public static string? MapTlsError(LdapErrorKind kind, string? rawMessage)
    {
        switch (kind)
        {
            case LdapErrorKind.CertificateUntrusted: return UntrustedCertificate;
            case LdapErrorKind.HostnameMismatch: return HostnameMismatch;
            case LdapErrorKind.Unreachable: return Unreachable;
        }
        var lowered = (rawMessage ?? string.Empty).ToLowerInvariant();
        if (lowered.Contains("unable to verify the first certificate") || lowered.Contains("unable to get issuer certificate")
            || lowered.Contains("unable to get local issuer certificate") || lowered.Contains("self signed certificate"))
            return UntrustedCertificate;
        if (lowered.Contains("hostname/ip does not match certificate") || lowered.Contains("err_tls_cert_altname_invalid")
            || lowered.Contains("is not in the cert's list"))
            return HostnameMismatch;
        if (lowered.Contains("econnrefused") || lowered.Contains("etimedout") || lowered.Contains("enotfound") || lowered.Contains("socket hang up")
            || lowered.Contains("connection reset"))
            return Unreachable;
        return null;
    }

    /// <summary><c>escapeFilterValue</c> (RFC 4515): \ * ( ) e NUL viram \5c \2a \28 \29 \00.</summary>
    public static string EscapeFilterValue(string? value)
    {
        var builder = new StringBuilder();
        foreach (var c in value ?? string.Empty)
            builder.Append(c switch
            {
                '\\' => "\\5c",
                '*' => "\\2a",
                '(' => "\\28",
                ')' => "\\29",
                '\0' => "\\00",
                _ => c.ToString(),
            });
        return builder.ToString();
    }

    /// <summary><c>buildLoginSearchValues</c>: o login aparado, a parte depois da última "\" e a parte antes da primeira "@" (sem repetir).</summary>
    public static IReadOnlyList<string> BuildLoginSearchValues(string? loginInput)
    {
        var raw = NodeCompat.JsTrim(loginInput ?? string.Empty);
        if (raw.Length == 0) return [];
        var values = new List<string> { raw };
        void Add(string value)
        {
            if (value.Length > 0 && !values.Contains(value, StringComparer.Ordinal)) values.Add(value);
        }
        if (raw.Contains('\\')) Add(raw.Split('\\')[^1]);
        if (raw.Contains('@')) Add(raw.Split('@')[0]);
        return values;
    }

    /// <summary><c>buildSearchFilter</c>: <c>(&amp;(objectClass=user)(|(sAMAccountName=v)(userPrincipalName=v)(mail=v)...))</c>.</summary>
    public static string BuildSearchFilter(LdapRuntimeConfig config, string? loginInput)
    {
        var clauses = new StringBuilder();
        foreach (var value in BuildLoginSearchValues(loginInput))
        {
            var escaped = EscapeFilterValue(value);
            clauses.Append('(').Append(config.AttrSamAccountName).Append('=').Append(escaped).Append(')');
            clauses.Append("(userPrincipalName=").Append(escaped).Append(')');
            clauses.Append("(mail=").Append(escaped).Append(')');
        }
        if (clauses.Length == 0) clauses.Append('(').Append(config.AttrSamAccountName).Append("=__invalid__)");
        return $"(&(objectClass=user)(|{clauses}))";
    }

    /// <summary>Atributos pedidos na pesquisa (a lista do Node, sem repetir o mesmo texto).</summary>
    public static IReadOnlyList<string> SearchAttributes(LdapRuntimeConfig config)
    {
        string[] attrs =
        [
            "dn", "Name", "DisplayName", "SamAccountName", "EmailAddress", "Department", "Title", "Enabled", "LockedOut", "LastLogonDate",
            "distinguishedName", "cn", "name", "displayName", "userPrincipalName", "sAMAccountName", "samAccountName", "mail", "department", "title",
            "description", "accountExpires", "lockoutTime", "userAccountControl", "msDS-User-Account-Control-Computed",
            config.AttrDisplayName, config.AttrSamAccountName, config.AttrMail, config.AttrEnabled, config.AttrDepartment, config.AttrTitle,
            config.AttrManager, config.AttrLastLogonDate,
        ];
        return attrs.Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>Entrada da pesquisa → usuário (o <c>searchEntry</c> do Node); sem DN = ignorada (nulo).</summary>
    public static DirectoryEntry? MapEntry(LdapSearchEntry entry, LdapRuntimeConfig config, string loginInput, DateTime utcNow)
    {
        IReadOnlyList<string>? Attr(string name) =>
            entry.Attributes.TryGetValue(name, out var values) ? values
            : entry.Attributes.FirstOrDefault(a => a.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;
        string First(params IReadOnlyList<string>?[] candidates) =>
            candidates.Select(Flat).FirstOrDefault(v => v.Length > 0) ?? string.Empty;
        IReadOnlyList<string>? Coalesce(params string[] names) => names.Select(Attr).FirstOrDefault(v => v is not null);

        var dn = First(Attr("DistinguishedName"), Attr("distinguishedName"), Attr("dn"), [entry.Dn]);
        if (dn.Length == 0) return null;
        var sam = First(Attr(config.AttrSamAccountName), Attr("SamAccountName"), Attr("sAMAccountName"), Attr("samAccountName"));
        var upn = First(Attr("UserPrincipalName"), Attr("userPrincipalName"));
        var mail = First(Attr(config.AttrMail), Attr("mail"), Attr("Mail"), Attr("EmailAddress"), Attr("email"));
        var displayName = First(Attr(config.AttrDisplayName), Attr("DisplayName"), Attr("displayName"), Attr("Name"), Attr("name"), Attr("CN"),
            Attr("cn"), [sam], [upn], [loginInput]);

        var enabled = ParseEnabled(Coalesce(config.AttrEnabled, "userAccountControl", "UserAccountControl"));
        var enabledFromAttr = ParseBooleanLike(Coalesce("Enabled", "enabled"));
        var computed = JsNumberOf(Coalesce("msDS-User-Account-Control-Computed", "msds-user-account-control-computed")) is var n && double.IsNaN(n) ? 0 : n;
        var computedBits = JsValues.ToInt32(computed);
        var lockoutTime = ParseAsBigInt(Coalesce("lockoutTime", "LockoutTime"));
        var lockedFromAttr = ParseBooleanLike(Coalesce("LockedOut", "lockedOut"));
        var lockedComputed = (computedBits & 0x10) == 0x10 || (lockoutTime is { } lockout && lockout > 0);
        var expired = IsAccountExpired(Coalesce("accountExpires", "AccountExpires"), utcNow);
        var department = First(Attr(config.AttrDepartment), Attr("Department"), Attr("department"), Attr("Description"), Attr("description"));
        var title = First(Attr(config.AttrTitle), Attr("Title"), Attr("title"), Attr("Description"), Attr("description"));
        var manager = First(Attr(config.AttrManager), Attr("manager"), Attr("Manager"));
        var lastLogon = Attr(config.AttrLastLogonDate) ?? Attr("lastLogonTimestamp") ?? Attr("lastLogonDate");

        return new DirectoryEntry(
            dn, displayName, mail, ChooseBestLogin(loginInput, sam, upn, mail), upn.Length > 0 ? upn : null,
            enabledFromAttr ?? enabled, lockedFromAttr ?? lockedComputed, expired, (computedBits & 0x800000) == 0x800000,
            department.Length > 0 ? department : null, title.Length > 0 ? title : null, manager.Length > 0 ? manager : null,
            ParseLastLogonDate(lastLogon));
    }

    /// <summary><c>toFlatString</c>: o primeiro valor, aparado; ausente = "".</summary>
    private static string Flat(IReadOnlyList<string>? values) => values is { Count: > 0 } ? NodeCompat.JsTrim(values[0]) : string.Empty;

    /// <summary><c>String(lista)</c> do JavaScript: os valores separados por vírgula.</summary>
    private static string JsString(IReadOnlyList<string> values) => string.Join(",", values);

    /// <summary><c>Number(lista)</c>: lista vazia = 0; um valor = <c>Number(valor)</c>; mais de um = NaN; ausente = 0 (o <c>?? 0</c> do Node).</summary>
    private static double JsNumberOf(IReadOnlyList<string>? values) => values switch
    {
        null => 0,
        { Count: 0 } => 0,
        { Count: 1 } => NodeCompat.JsNumber(values[0]),
        _ => double.NaN,
    };

    /// <summary><c>parseEnabled</c>: "true"/"1"/"yes" = sim; "false"/"0"/"no" = não; número = bit 2 (ACCOUNTDISABLE) do userAccountControl desligado.</summary>
    public static bool? ParseEnabled(IReadOnlyList<string>? value)
    {
        if (value is null) return null;
        var text = JsString(value);
        var normalized = text.ToLowerInvariant();
        if (normalized is "true" or "1" or "yes") return true;
        if (normalized is "false" or "0" or "no") return false;
        var number = NodeCompat.JsNumber(text);
        return double.IsNaN(number) ? null : (JsValues.ToInt32(number) & 2) == 0;
    }

    /// <summary><c>parseBooleanLike</c>: ausente/"" = nulo; "true"/"1"/"yes" = sim; "false"/"0"/"no" = não; outro = nulo.</summary>
    public static bool? ParseBooleanLike(IReadOnlyList<string>? value)
    {
        if (value is null) return null;
        return NodeCompat.JsTrim(JsString(value)).ToLowerInvariant() switch
        {
            "" => null,
            "true" or "1" or "yes" => true,
            "false" or "0" or "no" => false,
            _ => null,
        };
    }

    /// <summary><c>parseAsBigInt</c>: só dígitos (aparado) = o inteiro; senão nulo.</summary>
    public static BigInteger? ParseAsBigInt(IReadOnlyList<string>? value)
    {
        if (value is null) return null;
        var text = NodeCompat.JsTrim(JsString(value));
        return text.Length > 0 && text.All(char.IsAsciiDigit) ? BigInteger.Parse(text, CultureInfo.InvariantCulture) : null;
    }

    private static readonly BigInteger EpochTicks = BigInteger.Parse("116444736000000000", CultureInfo.InvariantCulture);
    private static readonly BigInteger NeverExpires = BigInteger.Parse("9223372036854775807", CultureInfo.InvariantCulture);

    /// <summary><c>isAccountExpired</c>: accountExpires (FILETIME) 0 ou máximo = nunca; senão expirada se já passou.</summary>
    public static bool IsAccountExpired(IReadOnlyList<string>? value, DateTime utcNow)
    {
        if (ParseAsBigInt(value) is not { } ticks || ticks.IsZero || ticks == NeverExpires) return false;
        var unixMs = (long)(utcNow - DateTime.UnixEpoch).TotalMilliseconds;
        return ticks <= new BigInteger(unixMs) * 10000 + EpochTicks;
    }

    /// <summary><c>parseLastLogonDate</c>: FILETIME em ISO UTC; 0 = nulo; data em texto = ISO; outro texto = como veio.</summary>
    public static string? ParseLastLogonDate(IReadOnlyList<string>? value)
    {
        if (value is null) return null;
        var text = JsString(value);
        if (text.Length == 0) return null;
        if (ParseAsBigInt(value) is { } ticks)
        {
            if (ticks.IsZero) return null;
            var unixMs = BigInteger.Divide(ticks - EpochTicks, 10000);
            if (unixMs > 0 && unixMs <= 8_640_000_000_000_000)
                return DateTime.UnixEpoch.AddMilliseconds((double)unixMs).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        }
        return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture)
            : text;
    }

    private static string NormalizeIdentity(string? value) => NodeCompat.JsTrim(value ?? string.Empty).ToLowerInvariant();

    /// <summary><c>chooseBestLogin</c>: o sAMAccountName quando bate com o digitado (inteiro, depois de "\" ou antes de "@"), senão UPN/e-mail.</summary>
    public static string ChooseBestLogin(string loginInput, string sam, string upn, string mail)
    {
        var target = NormalizeIdentity(loginInput);
        var samN = NormalizeIdentity(sam);
        var upnN = NormalizeIdentity(upn);
        var mailN = NormalizeIdentity(mail);
        if (samN.Length > 0 && (samN == target || target.EndsWith($"\\{samN}", StringComparison.Ordinal) || target.Split('@')[0] == samN)) return sam;
        if (upnN.Length > 0 && upnN == target) return upn;
        if (mailN.Length > 0 && mailN == target) return sam.Length > 0 ? sam : upn.Length > 0 ? upn : mail;
        if (sam.Length > 0) return sam;
        if (upn.Length > 0 && upn.Contains('@')) return upn.Split('@')[0];
        return upn.Length > 0 ? upn : loginInput;
    }

    /// <summary><c>pickBestEntry</c>: uma entrada = ela; várias = a de maior pontuação (login 50, UPN 40, e-mail 30, depois de "\" 20, antes de "@" 10).</summary>
    public static DirectoryEntry? PickBestEntry(IReadOnlyList<DirectoryEntry> entries, string loginInput)
    {
        if (entries.Count == 0) return null;
        if (entries.Count == 1) return entries[0];
        var target = NormalizeIdentity(loginInput);
        int Score(DirectoryEntry entry)
        {
            var score = 0;
            var login = NormalizeIdentity(entry.Login);
            var upn = NormalizeIdentity(entry.UserPrincipalName);
            var mail = NormalizeIdentity(entry.Email);
            if (login.Length > 0 && login == target) score += 50;
            if (upn.Length > 0 && upn == target) score += 40;
            if (mail.Length > 0 && mail == target) score += 30;
            if (target.Contains('\\') && login.Length > 0 && login == target.Split('\\')[^1]) score += 20;
            if (target.Contains('@') && login.Length > 0 && login == target.Split('@')[0]) score += 10;
            return score;
        }
        return entries.OrderByDescending(Score).First(); // ordenação estável, como o sort do JavaScript
    }
}
