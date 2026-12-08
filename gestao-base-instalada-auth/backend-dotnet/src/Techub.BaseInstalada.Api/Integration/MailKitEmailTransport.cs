using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using Techub.BaseInstalada.Application.Email;

namespace Techub.BaseInstalada.Api.Integration;

/// <summary>
/// Envio SMTP com o MailKit (MIT) — o <c>nodemailer.createTransport(...).sendMail(...)</c> do Node: TLS direto na porta 465, STARTTLS quando o
/// servidor oferecer nas outras, autenticação só com usuário, destinatários separados por vírgula. Diferença de segurança (ADR-023): o
/// certificado do servidor é validado, a não ser que <c>SMTP_TLS_REJECT_UNAUTHORIZED=false</c> (o Node nunca valida:
/// <c>tls: { rejectUnauthorized: false }</c>). As mensagens de erro são as do MailKit (não as do nodemailer).
/// </summary>
public sealed class MailKitEmailTransport(ILogger<MailKitEmailTransport> logger) : IEmailTransport
{
    public async Task<string?> SendAsync(SmtpConnection connection, EmailMessage message, CancellationToken cancellationToken = default)
    {
        try
        {
            var mime = new MimeMessage();
            mime.From.Add(new MailboxAddress(message.FromName, message.FromAddress));
            mime.To.AddRange(InternetAddressList.Parse(message.To));
            mime.Subject = message.Subject;
            mime.Body = new BodyBuilder { HtmlBody = message.Html, TextBody = message.Text }.ToMessageBody();

            using var client = new SmtpClient();
            if (connection.TimeoutMs is { } timeout) client.Timeout = timeout;
            if (!connection.RejectUnauthorized) client.ServerCertificateValidationCallback = (_, _, _, _) => true;
            await client.ConnectAsync(connection.Host, connection.EffectivePort,
                connection.Secure ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTlsWhenAvailable, cancellationToken);
            if (!string.IsNullOrEmpty(connection.User)) await client.AuthenticateAsync(connection.User, connection.Password, cancellationToken);
            await client.SendAsync(mime, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Falha no envio SMTP para {Host}:{Port} ({Error}).", connection.Host, connection.EffectivePort, ex.GetType().Name);
            return string.IsNullOrEmpty(ex.Message) ? "Erro desconhecido ao enviar e-mail." : ex.Message;
        }
    }
}
