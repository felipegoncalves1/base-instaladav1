using System.Globalization;
using Microsoft.Extensions.Options;
using Techub.BaseInstalada.Application.Configuracoes;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Email;

/// <summary>Dados do teste de conexão SMTP (<c>POST /api/settings/smtp/test</c>).</summary>
public sealed record SmtpTestInput(string Host, int? Port, string User, string Password, string FromEmail, string TargetEmail);

/// <summary>
/// E-mail (SmtpService do Node): configuração lida de <c>system_configs</c> com a reserva das variáveis de ambiente, envio pelo
/// <see cref="IEmailTransport"/> (MailKit na Api; dublê nos testes), registro de cada tentativa em <c>email_logs</c> e os três modelos (pedido de
/// aprovação, aviso de aprovação/rejeição e redefinição de senha). Nunca lança: falha vira <see cref="EmailResult"/> com a mensagem.
/// </summary>
public sealed class EmailService(
    ISystemConfigRepository configs,
    IEmailLogRepository logs,
    IEmailTransport transport,
    IOptions<SmtpEnvOptions> env,
    IClock clock)
{
    public const string NotConfigured = "SMTP não configurado. Configure em Configurações → E-mail/SMTP.";

    private static readonly string[] Keys = ["SMTP_HOST", "SMTP_PORT", "SMTP_USER", "SMTP_PASSWORD", "SMTP_FROM_EMAIL", "SMTP_FROM_NAME"];

    private sealed record Config(string Host, int? Port, string User, string Password, string FromEmail, string FromName);

    /// <summary>
    /// <c>getConfig</c>: cada chave do banco, ou a variável de ambiente quando vazia/ausente (o <c>||</c> do Node); porta pelo <c>parseInt</c>
    /// (NaN = nulo); sem host = sem configuração; erro de leitura = sem configuração.
    /// </summary>
    private async Task<Config?> GetConfigAsync(CancellationToken cancellationToken)
    {
        try
        {
            var map = (await configs.ListAsync(Keys, cancellationToken)).ToDictionary(c => c.Key, c => c.Value, StringComparer.OrdinalIgnoreCase);
            string Value(string key, string fallback) => map.GetValueOrDefault(key) is { Length: > 0 } value ? value : fallback;
            var smtp = env.Value;
            var host = Value("SMTP_HOST", smtp.Host);
            if (string.IsNullOrEmpty(host)) return null;
            var port = NodeCompat.ParseInt(Value("SMTP_PORT", smtp.Port.ToString(CultureInfo.InvariantCulture)));
            return new Config(host, port, Value("SMTP_USER", smtp.User), Value("SMTP_PASSWORD", smtp.Password), Value("SMTP_FROM_EMAIL", smtp.FromEmail),
                Value("SMTP_FROM_NAME", smtp.FromName));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>Tamanhos das colunas de <c>email_logs</c> (<c>EMAIL_LOG_LIMITS</c> do Node de 30/11).</summary>
    public const int RecipientMax = 150, SubjectMax = 150, TemplateNameMax = 50, ErrorMessageMax = 500;

    /// <summary>
    /// <c>buildEmailLogRow</c>: destinatário e assunto até 150, modelo até 50 e erro até 500 caracteres (antes o Node cortava o assunto em 255 numa
    /// coluna de 150 e o registro sumia); erro vazio = nulo.
    /// </summary>
    public static EmailLogEntry BuildLogEntry(string to, string subject, string template, bool success, string? error, DateTime sentAt) =>
        new(Cut(to, RecipientMax), Cut(subject, SubjectMax), Cut(template, TemplateNameMax), success ? "SUCCESS" : "FAILED",
            string.IsNullOrEmpty(error) ? null : Cut(error, ErrorMessageMax), sentAt);

    private Task LogAsync(string to, string subject, string template, bool success, string? error, CancellationToken cancellationToken) =>
        logs.AddAsync(BuildLogEntry(to, subject, template, success, error, clock.Now), cancellationToken);

    private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];

    /// <summary>
    /// <c>sendMail</c>: sem configuração = falha "SMTP não configurado..." (registrada); senão envia com o remetente
    /// <c>"nome" &lt;endereço&gt;</c> e o texto = o HTML sem as tags.
    /// </summary>
    public async Task<EmailResult> SendMailAsync(string to, string subject, string html, string templateName, string? text = null,
        CancellationToken cancellationToken = default)
    {
        var config = await GetConfigAsync(cancellationToken);
        if (config is null)
        {
            await LogAsync(to, subject, templateName, false, "SMTP não configurado.", cancellationToken);
            return new EmailResult(false, NotConfigured);
        }

        var connection = new SmtpConnection(config.Host, config.Port, config.User, config.Password, env.Value.TlsRejectUnauthorized);
        var error = await SendAsync(connection, new EmailMessage(config.FromName, config.FromEmail, to, subject, html, text ?? PlainText(html)),
            "Erro desconhecido ao enviar e-mail.", cancellationToken);
        await LogAsync(to, subject, templateName, error is null, error, cancellationToken);
        return error is null ? EmailResult.Ok : new EmailResult(false, error);
    }

    /// <summary>
    /// <c>testConnection</c>: conecta (tempo limite de 5 s), autentica e envia o e-mail de teste com o remetente "Teste SMTP"; registra em
    /// <c>email_logs</c> (assunto "Teste SMTP", modelo <c>smtp_test</c>).
    /// </summary>
    public async Task<EmailResult> TestConnectionAsync(SmtpTestInput input, CancellationToken cancellationToken = default)
    {
        var connection = new SmtpConnection(input.Host, input.Port, input.User, input.Password, env.Value.TlsRejectUnauthorized, TimeoutMs: 5000);
        var sentAt = clock.Now.ToString("dd/MM/yyyy, HH:mm:ss", CultureInfo.InvariantCulture); // new Date().toLocaleString('pt-BR')
        var message = new EmailMessage("Teste SMTP", string.IsNullOrEmpty(input.FromEmail) ? input.User : input.FromEmail, input.TargetEmail,
            "[Gestão Base Instalada] Teste de configuração SMTP",
            $"<p>E-mail de teste enviado com sucesso. Configuração SMTP funcionando corretamente.</p><p><small>Enviado em: {sentAt}</small></p>",
            "E-mail de teste enviado com sucesso. Configuração SMTP funcionando corretamente.");
        var error = await SendAsync(connection, message, "Falha na conexão SMTP.", cancellationToken);
        await LogAsync(input.TargetEmail, "Teste SMTP", "smtp_test", error is null, error, cancellationToken);
        return error is null ? EmailResult.Ok : new EmailResult(false, error);
    }

    /// <summary>
    /// <c>getStoredPassword</c>: a senha SMTP gravada em <c>system_configs</c> ou, vazia/ausente, a do ambiente (<c>SMTP_PASSWORD</c>) — para o teste
    /// de conexão quando a tela manda a senha mascarada ("********") ou vazia. Erro de leitura = a do ambiente.
    /// </summary>
    public async Task<string> GetStoredPasswordAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await configs.GetAsync("SMTP_PASSWORD", cancellationToken) is { Length: > 0 } saved ? saved : env.Value.Password ?? string.Empty;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return env.Value.Password ?? string.Empty;
        }
    }

    /// <summary><c>sendApprovalRequestEmail</c>: pedido de aprovação para o(s) aprovador(es) (modelo <c>approval_request</c>).</summary>
    public Task<EmailResult> SendApprovalRequestEmailAsync(string approverEmail, string userName, string userEmail, string userLogin,
        string approveLink, string rejectLink, CancellationToken cancellationToken = default) =>
        SendMailAsync(approverEmail, $"[Base Instalada] Aprovar cadastro: {EmailTemplates.SingleLine(userName)}",
            EmailTemplates.ApprovalRequest(userName, userEmail, userLogin, approveLink, rejectLink), "approval_request", cancellationToken: cancellationToken);

    /// <summary><c>sendApprovalNotificationEmail</c>: aviso ao usuário aprovado (<c>approval_notification</c>) ou rejeitado (<c>rejection_notification</c>).</summary>
    public Task<EmailResult> SendApprovalNotificationEmailAsync(string userEmail, string userName, bool approved, string? rejectionReason = null,
        CancellationToken cancellationToken = default) =>
        SendMailAsync(userEmail, approved ? "[Base Instalada] Seu acesso foi aprovado" : "[Base Instalada] Solicitação de acesso rejeitada",
            EmailTemplates.ApprovalNotification(userName, approved, rejectionReason), approved ? "approval_notification" : "rejection_notification",
            cancellationToken: cancellationToken);

    /// <summary><c>sendPasswordResetEmail</c>: link de redefinição de senha (modelo <c>password_reset</c>).</summary>
    public Task<EmailResult> SendPasswordResetEmailAsync(string userEmail, string userName, string resetLink, CancellationToken cancellationToken = default) =>
        SendMailAsync(userEmail, "[Base Instalada] Redefinição de senha", EmailTemplates.PasswordReset(userName, resetLink), "password_reset",
            cancellationToken: cancellationToken);

    /// <summary><c>htmlToPlainText</c> do Node (ver <see cref="EmailTemplates.PlainText"/>).</summary>
    public static string PlainText(string html) => EmailTemplates.PlainText(html);

    private async Task<string?> SendAsync(SmtpConnection connection, EmailMessage message, string unknownError, CancellationToken cancellationToken)
    {
        try
        {
            return await transport.SendAsync(connection, message, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return string.IsNullOrEmpty(ex.Message) ? unknownError : ex.Message;
        }
    }
}
