import nodemailer from 'nodemailer';
import db from '../config/db';
import { env } from '../config/env';
import { APPROVAL_TOKEN_TTL_HOURS, PASSWORD_RESET_TOKEN_TTL_HOURS } from '../utils/oneTimeToken';

// ─── Types ────────────────────────────────────────────────────────────────────

interface SmtpConfig {
  host: string;
  port: number;
  user: string;
  password: string;
  fromEmail: string;
  fromName: string;
}

export interface SendMailOptions {
  to: string;
  subject: string;
  html: string;
  text?: string;
  templateName?: string;
}

export interface SendMailResult {
  success: boolean;
  error?: string;
}

// ─── Funções puras (modelos, links e limites) ─────────────────────────────────

/**
 * Escapa para HTML `& < > " '` (acentos ficam como estão). Todo dado vindo do usuário
 * (nome, e-mail, login, motivo) e os links passam por aqui antes de entrar no corpo HTML:
 * antes, um cadastro público com nome `<a href="https://golpe">Aprovar</a>` chegava ao
 * aprovador como link dentro do e-mail oficial. Mesmo escape do .NET (EmailTemplates.Html).
 */
export function escapeHtml(value: unknown): string {
  if (value === undefined || value === null) return '';
  return String(value)
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;');
}

/**
 * Texto puro a partir do HTML: tira as tags (como antes) e desfaz o escape acima, para o
 * texto sair com o que o usuário digitou (igual ao .NET: HtmlDecode do HTML sem as tags).
 */
export function htmlToPlainText(html: string): string {
  return String(html ?? '')
    .replace(/<[^>]*>/g, '')
    .replace(/&lt;/g, '<')
    .replace(/&gt;/g, '>')
    .replace(/&quot;/g, '"')
    .replace(/&#39;/g, "'")
    .replace(/&amp;/g, '&');
}

/** Valor numa linha só (o assunto do e-mail é cabeçalho: sem quebra de linha). */
function singleLine(value: unknown): string {
  return String(value ?? '').replace(/[\r\n]+/g, ' ');
}

/** "1 hora" / "48 horas" (texto dos e-mails derivado da validade real do link). */
export function hoursLabel(hours: number): string {
  return `${hours} ${hours === 1 ? 'hora' : 'horas'}`;
}

/** Tamanhos das colunas de email_logs (backend/src/database/schema/catalog.json). */
export const EMAIL_LOG_LIMITS = Object.freeze({ recipient: 150, subject: 150, templateName: 50, errorMessage: 500 });

const cut = (value: unknown, max: number): string => String(value ?? '').substring(0, max);

/**
 * Linha de email_logs com cada texto cortado no tamanho da coluna (antes o assunto ia até
 * 255 numa coluna de 150 e o insert falhava em silêncio — o registro sumia).
 */
export function buildEmailLogRow(
  to: string,
  subject: string,
  templateName: string,
  status: 'SUCCESS' | 'FAILED',
  errorMessage?: string,
): Record<string, unknown> {
  return {
    recipient: cut(to, EMAIL_LOG_LIMITS.recipient),
    subject: cut(subject, EMAIL_LOG_LIMITS.subject),
    template_name: cut(templateName, EMAIL_LOG_LIMITS.templateName),
    sent_status: status,
    error_message: errorMessage ? errorMessage.substring(0, EMAIL_LOG_LIMITS.errorMessage) : null,
    sent_at: new Date(),
  };
}

/**
 * Validação do certificado do servidor SMTP: SMTP_TLS_REJECT_UNAUTHORIZED (padrão true).
 * Antes era sempre `rejectUnauthorized: false` — um intermediário na rede lia a senha do
 * SMTP e os links de redefinição. `false` volta ao comportamento antigo (certificado próprio).
 */
export function smtpTlsRejectUnauthorized(): boolean {
  return env.smtp?.tlsRejectUnauthorized !== false;
}

/** FRONTEND_URL sem a barra final: única origem dos links enviados por e-mail. */
export function frontendBaseUrl(): string {
  return String(env.app_frontend?.url || '').replace(/\/+$/, '');
}

/** Link de redefinição de senha: FRONTEND_URL + token codificado. */
export function buildPasswordResetLink(token: string, baseUrl: string = frontendBaseUrl()): string {
  return `${baseUrl}/reset-password?token=${encodeURIComponent(token)}`;
}

/**
 * Links do e-mail de aprovação: o principal leva à página autenticada de aprovação; o de
 * rejeição, à página pública do token. Só FRONTEND_URL + id/token codificados.
 */
export function buildApprovalLinks(
  requestId: number,
  token: string,
  baseUrl: string = frontendBaseUrl(),
): { approveLink: string; rejectLink: string } {
  return {
    approveLink: `${baseUrl}/aprovacoes/usuarios?requestId=${encodeURIComponent(String(requestId))}`,
    rejectLink: `${baseUrl}/approve/${encodeURIComponent(token)}?action=reject`,
  };
}

export interface EmailContent {
  subject: string;
  html: string;
  text: string;
  templateName: string;
}

function emailContent(subject: string, html: string, templateName: string): EmailContent {
  return { subject, html, text: htmlToPlainText(html), templateName };
}

export function approvalRequestEmail(options: {
  userName: string;
  userEmail: string;
  userLogin: string;
  approveLink: string;
  rejectLink: string;
}): EmailContent {
  const userName = escapeHtml(options.userName);
  const html = `
<!DOCTYPE html>
<html>
<body style="font-family: Arial, sans-serif; max-width: 600px; margin: 0 auto; padding: 20px;">
  <div style="background: #1a3829; padding: 20px; border-radius: 8px 8px 0 0;">
    <h2 style="color: #fff; margin: 0;">Gestão Base Instalada</h2>
    <p style="color: rgba(255,255,255,0.7); margin: 4px 0 0;">Nova solicitação de cadastro</p>
  </div>
  <div style="border: 1px solid #e5e7eb; border-top: none; border-radius: 0 0 8px 8px; padding: 24px;">
    <h3 style="color: #111827; margin-top: 0;">Aguardando sua aprovação</h3>
    <p style="color: #374151;">O usuário <strong>${userName}</strong> solicitou acesso ao sistema.</p>
    <table style="width: 100%; background: #f9fafb; border-radius: 6px; padding: 16px; border-collapse: collapse; margin: 16px 0;">
      <tr><td style="color: #6b7280; padding: 4px 0; font-size: 13px;">Nome:</td><td style="color: #111827; font-weight: 600; font-size: 13px;">${userName}</td></tr>
      <tr><td style="color: #6b7280; padding: 4px 0; font-size: 13px;">E-mail:</td><td style="color: #111827; font-size: 13px;">${escapeHtml(options.userEmail)}</td></tr>
      <tr><td style="color: #6b7280; padding: 4px 0; font-size: 13px;">Login:</td><td style="color: #111827; font-size: 13px;">${escapeHtml(options.userLogin)}</td></tr>
    </table>
    <div style="text-align: center; margin: 24px 0;">
      <a href="${escapeHtml(options.approveLink)}" style="background: #16a34a; color: #fff; padding: 12px 24px; border-radius: 6px; text-decoration: none; font-weight: 600; margin-right: 12px; display: inline-block;">
        ✓ Aprovar
      </a>
      <a href="${escapeHtml(options.rejectLink)}" style="background: #dc2626; color: #fff; padding: 12px 24px; border-radius: 6px; text-decoration: none; font-weight: 600; display: inline-block;">
        ✗ Rejeitar
      </a>
    </div>
    <p style="color: #9ca3af; font-size: 12px;">Este link expirará em ${hoursLabel(APPROVAL_TOKEN_TTL_HOURS)}. Você também pode gerenciar aprovações diretamente no sistema em Configurações → Aprovação de Usuários.</p>
  </div>
</body>
</html>`;

  return emailContent(`[Base Instalada] Aprovar cadastro: ${singleLine(options.userName)}`, html, 'approval_request');
}

export function approvalNotificationEmail(options: {
  userName: string;
  approved: boolean;
  rejectionReason?: string | null;
}): EmailContent {
  const userName = escapeHtml(options.userName);
  const html = options.approved
    ? `<div style="font-family:Arial,sans-serif;max-width:600px;margin:0 auto;padding:20px;">
           <div style="background:#16a34a;padding:16px;border-radius:8px 8px 0 0;">
             <h2 style="color:#fff;margin:0;">Acesso Aprovado!</h2>
           </div>
           <div style="border:1px solid #e5e7eb;border-top:none;border-radius:0 0 8px 8px;padding:24px;">
             <p>Olá, <strong>${userName}</strong>!</p>
             <p>Seu cadastro no sistema <strong>Gestão Base Instalada</strong> foi <strong>aprovado</strong>.</p>
             <p>Você já pode fazer login com suas credenciais.</p>
           </div>
         </div>`
    : `<div style="font-family:Arial,sans-serif;max-width:600px;margin:0 auto;padding:20px;">
           <div style="background:#dc2626;padding:16px;border-radius:8px 8px 0 0;">
             <h2 style="color:#fff;margin:0;">Solicitação Rejeitada</h2>
           </div>
           <div style="border:1px solid #e5e7eb;border-top:none;border-radius:0 0 8px 8px;padding:24px;">
             <p>Olá, <strong>${userName}</strong>!</p>
             <p>Sua solicitação de acesso ao sistema <strong>Gestão Base Instalada</strong> foi <strong>rejeitada</strong>.</p>
             ${options.rejectionReason ? `<p>Motivo: ${escapeHtml(options.rejectionReason)}</p>` : ''}
             <p>Entre em contato com o administrador para mais informações.</p>
           </div>
         </div>`;

  return options.approved
    ? emailContent('[Base Instalada] Seu acesso foi aprovado', html, 'approval_notification')
    : emailContent('[Base Instalada] Solicitação de acesso rejeitada', html, 'rejection_notification');
}

export function passwordResetEmail(options: { userName: string; resetLink: string }): EmailContent {
  const html = `
<!DOCTYPE html>
<html>
<body style="font-family: Arial, sans-serif; max-width: 600px; margin: 0 auto; padding: 20px;">
  <div style="background: #1a3829; padding: 20px; border-radius: 8px 8px 0 0;">
    <h2 style="color: #fff; margin: 0;">Redefinição de Senha</h2>
  </div>
  <div style="border: 1px solid #e5e7eb; border-top: none; border-radius: 0 0 8px 8px; padding: 24px;">
    <p>Olá, <strong>${escapeHtml(options.userName)}</strong>!</p>
    <p>Recebemos uma solicitação para redefinir a senha da sua conta.</p>
    <div style="text-align: center; margin: 24px 0;">
      <a href="${escapeHtml(options.resetLink)}" style="background: #1a3829; color: #fff; padding: 12px 24px; border-radius: 6px; text-decoration: none; font-weight: 600; display: inline-block;">
        Redefinir Senha
      </a>
    </div>
    <p style="color: #9ca3af; font-size: 12px;">Este link é válido por ${hoursLabel(PASSWORD_RESET_TOKEN_TTL_HOURS)}. Se você não solicitou a redefinição, ignore este e-mail.</p>
  </div>
</body>
</html>`;

  return emailContent('[Base Instalada] Redefinição de senha', html, 'password_reset');
}

// ─── SmtpService ──────────────────────────────────────────────────────────────

export class SmtpService {

  // Reads SMTP config from system_configs (DB), falls back to env
  private static async getConfig(): Promise<SmtpConfig | null> {
    try {
      const configs = await db('system_configs')
        .whereIn('config_key', ['SMTP_HOST', 'SMTP_PORT', 'SMTP_USER', 'SMTP_PASSWORD', 'SMTP_FROM_EMAIL', 'SMTP_FROM_NAME'])
        .select('config_key', 'config_value');

      const map: Record<string, string> = {};
      configs.forEach((c: any) => { map[c.config_key] = c.config_value; });

      // Prefer DB config; fall back to env
      const host     = map.SMTP_HOST      || env.smtp.host;
      const port     = parseInt(map.SMTP_PORT || String(env.smtp.port), 10);
      const user     = map.SMTP_USER      || env.smtp.user;
      const password = map.SMTP_PASSWORD  || env.smtp.password;
      const fromEmail = map.SMTP_FROM_EMAIL || env.smtp.fromEmail;
      const fromName  = map.SMTP_FROM_NAME  || env.smtp.fromName;

      if (!host) return null;
      return { host, port, user, password, fromEmail, fromName };
    } catch {
      return null;
    }
  }

  /**
   * Senha SMTP gravada (system_configs, com a reserva do ambiente, como no envio), para o
   * teste de conexão quando a tela manda a senha mascarada ("********") ou vazia.
   */
  public static async getStoredPassword(): Promise<string> {
    try {
      const row = await db('system_configs').where({ config_key: 'SMTP_PASSWORD' }).first();
      return String(row?.config_value || env.smtp?.password || '');
    } catch {
      return String(env.smtp?.password || '');
    }
  }

  // Log email attempt to email_logs table
  private static async logEmail(
    to: string,
    subject: string,
    templateName: string,
    status: 'SUCCESS' | 'FAILED',
    errorMessage?: string
  ): Promise<void> {
    try {
      await db('email_logs').insert(buildEmailLogRow(to, subject, templateName, status, errorMessage));
    } catch {
      // Log failure is non-critical — don't throw
    }
  }

  // Core send method
  public static async sendMail(options: SendMailOptions): Promise<SendMailResult> {
    const template = options.templateName ?? 'generic';
    const config = await this.getConfig();

    if (!config || !config.host) {
      await this.logEmail(options.to, options.subject, template, 'FAILED', 'SMTP não configurado.');
      return { success: false, error: 'SMTP não configurado. Configure em Configurações → E-mail/SMTP.' };
    }

    try {
      const transporter = nodemailer.createTransport({
        host: config.host,
        port: config.port,
        secure: config.port === 465,
        auth: config.user ? { user: config.user, pass: config.password } : undefined,
        tls: { rejectUnauthorized: smtpTlsRejectUnauthorized() },
      });

      await transporter.sendMail({
        from: `"${config.fromName}" <${config.fromEmail}>`,
        to: options.to,
        subject: options.subject,
        html: options.html,
        text: options.text ?? htmlToPlainText(options.html),
      });

      await this.logEmail(options.to, options.subject, template, 'SUCCESS');
      return { success: true };
    } catch (err: any) {
      const msg = err.message ?? 'Erro desconhecido ao enviar e-mail.';
      await this.logEmail(options.to, options.subject, template, 'FAILED', msg);
      return { success: false, error: msg };
    }
  }

  // Test SMTP connectivity (verifies connection without sending)
  public static async testConnection(options: {
    host: string; port: number; user: string; password: string;
    fromEmail: string; targetEmail: string;
  }): Promise<SendMailResult> {
    try {
      const transporter = nodemailer.createTransport({
        host: options.host,
        port: options.port,
        secure: options.port === 465,
        auth: options.user ? { user: options.user, pass: options.password } : undefined,
        tls: { rejectUnauthorized: smtpTlsRejectUnauthorized() },
        connectionTimeout: 5000,
        greetingTimeout: 5000,
      });

      // verify() checks authentication and server reachability
      await transporter.verify();

      // Send test email
      await transporter.sendMail({
        from: `"Teste SMTP" <${options.fromEmail || options.user}>`,
        to: options.targetEmail,
        subject: '[Gestão Base Instalada] Teste de configuração SMTP',
        html: `<p>E-mail de teste enviado com sucesso. Configuração SMTP funcionando corretamente.</p><p><small>Enviado em: ${new Date().toLocaleString('pt-BR')}</small></p>`,
        text: 'E-mail de teste enviado com sucesso. Configuração SMTP funcionando corretamente.',
      });

      await this.logEmail(options.targetEmail, 'Teste SMTP', 'smtp_test', 'SUCCESS');
      return { success: true };
    } catch (err: any) {
      const msg = err.message ?? 'Falha na conexão SMTP.';
      await this.logEmail(options.targetEmail, 'Teste SMTP', 'smtp_test', 'FAILED', msg);
      return { success: false, error: msg };
    }
  }

  // ── Email templates ────────────────────────────────────────────────────────

  public static async sendApprovalRequestEmail(options: {
    approverEmail: string;
    userName: string;
    userEmail: string;
    userLogin: string;
    approveLink: string;
    rejectLink: string;
  }): Promise<SendMailResult> {
    return this.sendMail({ to: options.approverEmail, ...approvalRequestEmail(options) });
  }

  public static async sendApprovalNotificationEmail(options: {
    userEmail: string;
    userName: string;
    approved: boolean;
    rejectionReason?: string;
  }): Promise<SendMailResult> {
    return this.sendMail({ to: options.userEmail, ...approvalNotificationEmail(options) });
  }

  public static async sendPasswordResetEmail(options: {
    userEmail: string;
    userName: string;
    resetLink: string;
  }): Promise<SendMailResult> {
    return this.sendMail({ to: options.userEmail, ...passwordResetEmail(options) });
  }
}
