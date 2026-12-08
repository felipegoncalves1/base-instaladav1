namespace Techub.BaseInstalada.Application.Email;

/// <summary>
/// Reserva de SMTP das variáveis de ambiente, com os mesmos nomes e padrões do <c>env.ts</c> do Node (<c>SMTP_HOST</c>, <c>SMTP_PORT</c> — padrão
/// 587 —, <c>SMTP_USER</c>, <c>SMTP_PASSWORD</c>, <c>SMTP_FROM_EMAIL</c> — padrão <c>no-reply@tecnoset.com.br</c> —, <c>SMTP_FROM_NAME</c> —
/// padrão "Gestao Base Instalada"). O que estiver em <c>system_configs</c> prevalece. <see cref="TlsRejectUnauthorized"/> é só do .NET
/// (<c>SMTP_TLS_REJECT_UNAUTHORIZED</c>, padrão <c>true</c>): o Node nunca valida o certificado do servidor (ADR-023).
/// </summary>
public sealed class SmtpEnvOptions
{
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public string User { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromEmail { get; set; } = "no-reply@tecnoset.com.br";
    public string FromName { get; set; } = "Gestao Base Instalada";
    public bool TlsRejectUnauthorized { get; set; } = true;
}

/// <summary>
/// Conexão SMTP (as opções do <c>nodemailer.createTransport</c> do Node): <see cref="Port"/> nulo = o NaN do <c>parseInt</c> (o nodemailer usa
/// 587); TLS direto só na porta 465 (<c>secure: port === 465</c>), STARTTLS quando o servidor oferecer nas outras; autenticação só com
/// usuário; <see cref="TimeoutMs"/> nulo = os tempos padrão do cliente (o teste de conexão usa 5 s, como o Node).
/// </summary>
public sealed record SmtpConnection(string Host, int? Port, string User, string Password, bool RejectUnauthorized, int? TimeoutMs = null)
{
    /// <summary>Porta usada na conexão (NaN/0 = 587, como o nodemailer).</summary>
    public int EffectivePort => Port is > 0 ? Port.Value : 587;

    /// <summary>TLS direto (<c>secure: config.port === 465</c>).</summary>
    public bool Secure => Port == 465;
}

/// <summary>Mensagem a enviar: remetente (nome e endereço), destinatário(s) — lista separada por vírgula, como o nodemailer aceita —, assunto e corpos.</summary>
public sealed record EmailMessage(string FromName, string FromAddress, string To, string Subject, string Html, string Text);

/// <summary>Envio de e-mail por SMTP (a Api implementa com MailKit). Nos testes, um dublê grava as mensagens — nenhum teste envia e-mail.</summary>
public interface IEmailTransport
{
    /// <summary>Conecta, autentica (se houver usuário), envia e desconecta. Devolve nulo no sucesso ou a mensagem de erro do cliente SMTP.</summary>
    Task<string?> SendAsync(SmtpConnection connection, EmailMessage message, CancellationToken cancellationToken = default);
}

/// <summary>Registro de <c>email_logs</c> (o <c>logEmail</c> do SmtpService do Node).</summary>
public sealed record EmailLogEntry(string Recipient, string Subject, string TemplateName, string SentStatus, string? ErrorMessage, DateTime SentAt);

/// <summary>Gravação de <c>email_logs</c> num contexto próprio; nunca lança (falha de log não é crítica, como no Node).</summary>
public interface IEmailLogRepository
{
    Task AddAsync(EmailLogEntry entry, CancellationToken cancellationToken = default);
}

/// <summary>Resultado de um envio (<c>SendMailResult</c> do Node): sucesso ou a mensagem de erro.</summary>
public sealed record EmailResult(bool Success, string? Error = null)
{
    public static EmailResult Ok { get; } = new(true);
}
