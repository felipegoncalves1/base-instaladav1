// Gerado a partir dos modelos de e-mail do SmtpService do antigo backend Node (os mesmos textos e espaços; Node desligado na B15 parte 2), com os valores digitados pelo usuário
// escapados para HTML — desde 30/11 o Node também escapa (escapeHtml), inclusive os links nos href.
using System.Text;
using Techub.BaseInstalada.Application.Aprovacoes;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Email;

/// <summary>
/// Corpos HTML dos e-mails do SmtpService do Node (aprovação de cadastro, aviso de aprovação/rejeição e redefinição de senha), links e texto puro.
/// Mesmo HTML do Node de 30/11: o que vem do usuário e os links passam por <see cref="Html"/> (o <c>escapeHtml</c>); a validade no texto vem das
/// constantes de <see cref="OneTimeTokens"/>.
/// </summary>
public static partial class EmailTemplates
{
    /// <summary>Escapa para HTML só <c>&amp; &lt; &gt; " '</c> (acentos ficam como estão); texto sem esses caracteres sai igual.</summary>
    public static string Html(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var builder = new StringBuilder(value.Length);
        foreach (var c in value)
            builder.Append(c switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '>' => "&gt;",
                '"' => "&quot;",
                '\'' => "&#39;",
                _ => c.ToString(),
            });
        return builder.ToString();
    }

    /// <summary>
    /// <c>htmlToPlainText</c> do Node de 30/11: tira as tags e desfaz só o escape de <see cref="Html"/> (<c>&amp;lt; &amp;gt; &amp;quot; &amp;#39;</c> e por
    /// último <c>&amp;amp;</c>), para o texto puro sair com o que o usuário digitou.
    /// </summary>
    public static string PlainText(string? html) =>
        TagPattern().Replace(html ?? string.Empty, string.Empty)
            .Replace("&lt;", "<", StringComparison.Ordinal)
            .Replace("&gt;", ">", StringComparison.Ordinal)
            .Replace("&quot;", "\"", StringComparison.Ordinal)
            .Replace("&#39;", "'", StringComparison.Ordinal)
            .Replace("&amp;", "&", StringComparison.Ordinal);

    /// <summary><c>singleLine</c>: o assunto é cabeçalho — cada sequência de quebras de linha (CR/LF) vira um espaço.</summary>
    public static string SingleLine(string? value) => LineBreaks().Replace(value ?? string.Empty, " ");

    /// <summary><c>hoursLabel</c>: "1 hora" / "48 horas" (o texto do e-mail segue a validade real do link).</summary>
    public static string HoursLabel(int hours) => $"{hours} {(hours == 1 ? "hora" : "horas")}";

    /// <summary><c>buildPasswordResetLink</c>: <c>FRONTEND_URL</c> sem as barras finais + <c>/reset-password?token=</c> + token codificado.</summary>
    public static string PasswordResetLink(string token, string frontendBase) =>
        $"{frontendBase}/reset-password?token={NodeCompat.EncodeUriComponent(token)}";

    /// <summary>
    /// <c>buildApprovalLinks</c>: aprovar = página autenticada (<c>/aprovacoes/usuarios?requestId=</c>); rejeitar = página pública do token
    /// (<c>/approve/&lt;token&gt;?action=reject</c>) — só <c>FRONTEND_URL</c> + id/token codificados.
    /// </summary>
    public static (string ApproveLink, string RejectLink) ApprovalLinks(int requestId, string token, string frontendBase) =>
        ($"{frontendBase}/aprovacoes/usuarios?requestId={NodeCompat.EncodeUriComponent(requestId.ToString(System.Globalization.CultureInfo.InvariantCulture))}",
         $"{frontendBase}/approve/{NodeCompat.EncodeUriComponent(token)}?action=reject");

    [System.Text.RegularExpressions.GeneratedRegex("<[^>]*>")]
    private static partial System.Text.RegularExpressions.Regex TagPattern();

    [System.Text.RegularExpressions.GeneratedRegex(@"[\r\n]+")]
    private static partial System.Text.RegularExpressions.Regex LineBreaks();

    public static string ApprovalRequest(string userName, string userEmail, string userLogin, string approveLink, string rejectLink)
    {
        return ("\n" + $"""
<!DOCTYPE html>
<html>
<body style="font-family: Arial, sans-serif; max-width: 600px; margin: 0 auto; padding: 20px;">
  <div style="background: #1a3829; padding: 20px; border-radius: 8px 8px 0 0;">
    <h2 style="color: #fff; margin: 0;">Gestão Base Instalada</h2>
    <p style="color: rgba(255,255,255,0.7); margin: 4px 0 0;">Nova solicitação de cadastro</p>
  </div>
  <div style="border: 1px solid #e5e7eb; border-top: none; border-radius: 0 0 8px 8px; padding: 24px;">
    <h3 style="color: #111827; margin-top: 0;">Aguardando sua aprovação</h3>
    <p style="color: #374151;">O usuário <strong>{Html(userName)}</strong> solicitou acesso ao sistema.</p>
    <table style="width: 100%; background: #f9fafb; border-radius: 6px; padding: 16px; border-collapse: collapse; margin: 16px 0;">
      <tr><td style="color: #6b7280; padding: 4px 0; font-size: 13px;">Nome:</td><td style="color: #111827; font-weight: 600; font-size: 13px;">{Html(userName)}</td></tr>
      <tr><td style="color: #6b7280; padding: 4px 0; font-size: 13px;">E-mail:</td><td style="color: #111827; font-size: 13px;">{Html(userEmail)}</td></tr>
      <tr><td style="color: #6b7280; padding: 4px 0; font-size: 13px;">Login:</td><td style="color: #111827; font-size: 13px;">{Html(userLogin)}</td></tr>
    </table>
    <div style="text-align: center; margin: 24px 0;">
      <a href="{Html(approveLink)}" style="background: #16a34a; color: #fff; padding: 12px 24px; border-radius: 6px; text-decoration: none; font-weight: 600; margin-right: 12px; display: inline-block;">
        ✓ Aprovar
      </a>
      <a href="{Html(rejectLink)}" style="background: #dc2626; color: #fff; padding: 12px 24px; border-radius: 6px; text-decoration: none; font-weight: 600; display: inline-block;">
        ✗ Rejeitar
      </a>
    </div>
    <p style="color: #9ca3af; font-size: 12px;">Este link expirará em {HoursLabel(OneTimeTokens.ApprovalTtlHours)}. Você também pode gerenciar aprovações diretamente no sistema em Configurações → Aprovação de Usuários.</p>
  </div>
</body>
</html>
""").ReplaceLineEndings("\n"); // quebras sempre \n (o template literal do JavaScript normaliza)
    }

    public static string ApprovalNotification(string userName, bool approved, string? rejectionReason)
    {
        if (!approved) return Rejection(userName, rejectionReason);
        return ($"""
<div style="font-family:Arial,sans-serif;max-width:600px;margin:0 auto;padding:20px;">
           <div style="background:#16a34a;padding:16px;border-radius:8px 8px 0 0;">
             <h2 style="color:#fff;margin:0;">Acesso Aprovado!</h2>
           </div>
           <div style="border:1px solid #e5e7eb;border-top:none;border-radius:0 0 8px 8px;padding:24px;">
             <p>Olá, <strong>{Html(userName)}</strong>!</p>
             <p>Seu cadastro no sistema <strong>Gestão Base Instalada</strong> foi <strong>aprovado</strong>.</p>
             <p>Você já pode fazer login com suas credenciais.</p>
           </div>
         </div>
""").ReplaceLineEndings("\n"); // quebras sempre \n (o template literal do JavaScript normaliza)
    }

    public static string Rejection(string? userName, string? rejectionReason)
    {
        var motivo = string.IsNullOrEmpty(rejectionReason) ? string.Empty : $"<p>Motivo: {Html(rejectionReason)}</p>";
        return ($"""
<div style="font-family:Arial,sans-serif;max-width:600px;margin:0 auto;padding:20px;">
           <div style="background:#dc2626;padding:16px;border-radius:8px 8px 0 0;">
             <h2 style="color:#fff;margin:0;">Solicitação Rejeitada</h2>
           </div>
           <div style="border:1px solid #e5e7eb;border-top:none;border-radius:0 0 8px 8px;padding:24px;">
             <p>Olá, <strong>{Html(userName)}</strong>!</p>
             <p>Sua solicitação de acesso ao sistema <strong>Gestão Base Instalada</strong> foi <strong>rejeitada</strong>.</p>
             {motivo}
             <p>Entre em contato com o administrador para mais informações.</p>
           </div>
         </div>
""").ReplaceLineEndings("\n"); // quebras sempre \n (o template literal do JavaScript normaliza)
    }

    public static string PasswordReset(string userName, string resetLink)
    {
        return ("\n" + $"""
<!DOCTYPE html>
<html>
<body style="font-family: Arial, sans-serif; max-width: 600px; margin: 0 auto; padding: 20px;">
  <div style="background: #1a3829; padding: 20px; border-radius: 8px 8px 0 0;">
    <h2 style="color: #fff; margin: 0;">Redefinição de Senha</h2>
  </div>
  <div style="border: 1px solid #e5e7eb; border-top: none; border-radius: 0 0 8px 8px; padding: 24px;">
    <p>Olá, <strong>{Html(userName)}</strong>!</p>
    <p>Recebemos uma solicitação para redefinir a senha da sua conta.</p>
    <div style="text-align: center; margin: 24px 0;">
      <a href="{Html(resetLink)}" style="background: #1a3829; color: #fff; padding: 12px 24px; border-radius: 6px; text-decoration: none; font-weight: 600; display: inline-block;">
        Redefinir Senha
      </a>
    </div>
    <p style="color: #9ca3af; font-size: 12px;">Este link é válido por {HoursLabel(OneTimeTokens.PasswordResetTtlHours)}. Se você não solicitou a redefinição, ignore este e-mail.</p>
  </div>
</body>
</html>
""").ReplaceLineEndings("\n"); // quebras sempre \n (o template literal do JavaScript normaliza)
    }
}
