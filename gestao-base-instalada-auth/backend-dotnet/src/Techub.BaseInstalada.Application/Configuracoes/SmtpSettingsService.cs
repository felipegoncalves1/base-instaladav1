using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Email;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Configuracoes;

/// <summary>
/// Configuração de SMTP (SmtpController do Node): leitura das chaves de <c>system_configs</c> (a senha sempre mascarada), gravação (a senha só
/// quando enviada e diferente da máscara; como o Node, em texto puro) e o teste de conexão com envio de e-mail.
/// </summary>
public sealed class SmtpSettingsService(
    ISystemConfigRepository configs,
    EmailService email,
    IUnitOfWork unitOfWork,
    IAuditTrail audit,
    ICurrentUser currentUser)
{
    private static readonly string[] ReadKeys = ["SMTP_HOST", "SMTP_PORT", "SMTP_USER", "SMTP_FROM_EMAIL", "SMTP_FROM_NAME"];

    /// <summary>Erro do <c>sendError(res, mensagem, null, status)</c>: código BAD_REQUEST, sem detalhes.</summary>
    private static Error BadRequest(string message, int status = 400) => new((ErrorType)status, message, "BAD_REQUEST");

    /// <summary>
    /// GET /api/settings/smtp: só as chaves gravadas (nome em minúsculas, na ordem das linhas) e <c>smtp_password: "********"</c> no fim. Chave
    /// sem linha no banco não aparece (como o Node).
    /// </summary>
    public async Task<IReadOnlyDictionary<string, string>> GetAsync(CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in await configs.ListAsync(ReadKeys, cancellationToken)) result[row.Key.ToLowerInvariant()] = row.Value;
        result["smtp_password"] = SettingsMessages.MaskedPassword;
        return result;
    }

    /// <summary>
    /// PUT /api/settings/smtp: host, porta, usuário e remetente obrigatórios (400); grava as cinco chaves (nome padrão "Techub Gestão") e a senha
    /// quando enviada e diferente de "********", numa transação; trilha <c>alteracao_configuracao_smtp</c> com os valores como vieram.
    /// </summary>
    public async Task<Result> UpdateAsync(SettingsBody body, CancellationToken cancellationToken = default)
    {
        if (!body.IsTruthy("smtp_host") || !body.IsTruthy("smtp_port") || !body.IsTruthy("smtp_user") || !body.IsTruthy("smtp_from_email"))
            return BadRequest(SettingsMessages.CamposObrigatorios);

        var updates = new List<SystemConfigEntry>
        {
            new("SMTP_HOST", body.Text("smtp_host")),
            new("SMTP_PORT", body.Text("smtp_port")),
            new("SMTP_USER", body.Text("smtp_user")),
            new("SMTP_FROM_EMAIL", body.Text("smtp_from_email")),
            new("SMTP_FROM_NAME", body.IsTruthy("smtp_from_name") ? body.Text("smtp_from_name") : "Techub Gestão"),
        };
        if (body.IsTruthy("smtp_password") && body.Text("smtp_password") != SettingsMessages.MaskedPassword)
            updates.Add(new("SMTP_PASSWORD", body.Text("smtp_password")));

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await configs.StageUpsertAsync(updates, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);

        var values = new AuditValues();
        foreach (var key in new[] { "smtp_host", "smtp_port", "smtp_user", "smtp_from_email" })
            if (body[key] is { } value) values[key] = value;
        await audit.LogAsync(new AuditEntry("alteracao_configuracao_smtp", "system_configs", AuditResult.Success)
        {
            ActorUserId = currentUser.Id, NewValues = values,
        }, cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// POST /api/settings/smtp/test: host, porta, remetente e destino obrigatórios (400); testa com a senha digitada ou, mascarada ("********") ou
    /// vazia, com a gravada (o <c>isUsableSubmittedSecret</c> + <c>SmtpService.getStoredPassword</c> do Node de 30/11); falha = 422 com a mensagem do
    /// cliente SMTP (código BAD_REQUEST, o padrão do <c>sendError</c>).
    /// </summary>
    public async Task<Result> TestAsync(SettingsBody body, CancellationToken cancellationToken = default)
    {
        if (!body.IsTruthy("smtp_host") || !body.IsTruthy("smtp_port") || !body.IsTruthy("smtp_from_email") || !body.IsTruthy("target_email"))
            return BadRequest(SettingsMessages.SmtpTesteObrigatorios);

        var password = body.UsableSecret("smtp_password") ?? await email.GetStoredPasswordAsync(cancellationToken);
        var result = await email.TestConnectionAsync(new SmtpTestInput(body.Text("smtp_host"), NodeCompat.ParseInt(body.Text("smtp_port")),
            body.TextOrEmpty("smtp_user"), password, body.Text("smtp_from_email"), body.Text("target_email")), cancellationToken);
        return result.Success ? Result.Success() : BadRequest(string.IsNullOrEmpty(result.Error) ? SettingsMessages.SmtpTesteFalhou : result.Error, 422);
    }
}
