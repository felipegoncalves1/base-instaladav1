using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Configuracoes;

/// <summary>
/// Parâmetros de segurança (SecurityController do Node): validade do token de acesso (<c>JWT_EXPIRATION_MINUTES</c>, que o login já lê),
/// inatividade da sessão (<c>SESSION_INACTIVITY_MINUTES</c>, devolvida no <c>/auth/me</c>) e a senha forte (<c>ENFORCE_STRONG_PASSWORD</c>).
/// </summary>
public sealed class SecuritySettingsService(
    ISystemConfigRepository configs,
    IUnitOfWork unitOfWork,
    IAuditTrail audit,
    ICurrentUser currentUser)
{
    private static readonly string[] Keys = ["JWT_EXPIRATION_MINUTES", "SESSION_INACTIVITY_MINUTES", "ENFORCE_STRONG_PASSWORD"];

    private static Error BadRequest(string message) => new(ErrorType.Validation, message, "BAD_REQUEST");

    /// <summary>
    /// GET /api/settings/security: padrões 15, 30 e "true" sobrepostos pelo banco; <c>parseInt</c> nos minutos (NaN = <c>null</c>) e a senha
    /// forte como a troca de senha a lê: só o texto "false" desliga (o <c>!== 'false'</c> do Node de 30/11 — antes <c>=== 'true'</c>, e "1"/"TRUE"
    /// mostravam desligada uma política que estava valendo).
    /// </summary>
    public async Task<SecuritySettingsDto> GetAsync(CancellationToken cancellationToken = default)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["jwt_expiration_minutes"] = "15",
            ["session_inactivity_minutes"] = "30",
            ["enforce_strong_password"] = "true",
        };
        foreach (var row in await configs.ListAsync(Keys, cancellationToken)) values[row.Key.ToLowerInvariant()] = row.Value;
        static double? Int(string value) => NodeCompat.JsParseInt(value) is var n && double.IsNaN(n) ? null : n;
        return new SecuritySettingsDto(Int(values["jwt_expiration_minutes"]), Int(values["session_inactivity_minutes"]),
            values["enforce_strong_password"] != "false");
    }

    /// <summary>
    /// PUT /api/settings/security: os dois minutos obrigatórios (ausente = 400; <c>null</c> passa e cai no limite); <c>Number()</c> entre 1 e 1440
    /// e entre 5 e 480 (400 com a mensagem do Node); grava os textos como vieram (<c>toString()</c>) e a senha forte pela verdade do JavaScript,
    /// numa transação; trilha <c>alteracao_configuracao_seguranca</c> (o Node de 30/11; antes <c>alteracao_papel_permissao</c>).
    /// </summary>
    public async Task<Result> UpdateAsync(SettingsBody body, CancellationToken cancellationToken = default)
    {
        if (!body.Has("jwt_expiration_minutes") || !body.Has("session_inactivity_minutes")) return BadRequest(SettingsMessages.CamposObrigatorios);

        var jwtMin = body.Number("jwt_expiration_minutes");
        var sessMin = body.Number("session_inactivity_minutes");
        if (double.IsNaN(jwtMin) || jwtMin < 1 || jwtMin > 1440) return BadRequest(SettingsMessages.JwtForaDoLimite);
        if (double.IsNaN(sessMin) || sessMin < 5 || sessMin > 480) return BadRequest(SettingsMessages.InatividadeForaDoLimite);

        var updates = new List<SystemConfigEntry>
        {
            new("JWT_EXPIRATION_MINUTES", body.Text("jwt_expiration_minutes")),
            new("SESSION_INACTIVITY_MINUTES", body.Text("session_inactivity_minutes")),
            new("ENFORCE_STRONG_PASSWORD", body.IsTruthy("enforce_strong_password") ? "true" : "false"),
        };
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await configs.StageUpsertAsync(updates, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);

        var values = new AuditValues();
        foreach (var key in new[] { "jwt_expiration_minutes", "session_inactivity_minutes", "enforce_strong_password" })
            if (body[key] is { } value) values[key] = value;
        await audit.LogAsync(new AuditEntry("alteracao_configuracao_seguranca", "system_configs", AuditResult.Success)
        {
            ActorUserId = currentUser.Id, NewValues = values,
        }, cancellationToken);
        return Result.Success();
    }
}
