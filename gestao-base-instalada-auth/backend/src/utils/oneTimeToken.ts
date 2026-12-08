import crypto from 'crypto';

// ─── Tokens de uso único enviados por e-mail ─────────────────────────────────
// Redefinição de senha (password_reset_tokens) e aprovação de cadastro (approval_tokens).
// O link leva o token (crypto.randomUUID()); o banco guarda só o SHA-256 em hex (64
// caracteres, cabe no varchar(255) das colunas `token`). Quem lê o banco (ou um backup)
// não consegue usar o valor gravado: a busca é sempre pelo hash do que veio no link.
// Linhas antigas, gravadas em texto puro (UUID), continuam valendo até expirarem.

/** Validade do link de redefinição de senha. */
export const PASSWORD_RESET_TOKEN_TTL_HOURS = 1;
/** Validade do link de aprovação de cadastro. */
export const APPROVAL_TOKEN_TTL_HOURS = 48;

const UUID_PATTERN = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** SHA-256 (hex minúsculo) do token, como fica gravado na coluna `token`. */
export function hashOneTimeToken(token: string): string {
  return crypto.createHash('sha256').update(String(token), 'utf8').digest('hex');
}

/** Token com o formato dos gravados em texto puro antes da correção (UUID). */
export function isLegacyPlainToken(token: string): boolean {
  return UUID_PATTERN.test(String(token));
}

/**
 * Valores a procurar na coluna `token`: o hash do que veio no link e, se o valor tiver o
 * formato UUID, o próprio texto (linha antiga, ainda em texto puro). Vazio = nada a procurar.
 */
export function oneTimeTokenLookupValues(token: unknown): string[] {
  const value = typeof token === 'string' ? token.trim() : '';
  if (!value) return [];
  const values = [hashOneTimeToken(value)];
  if (isLegacyPlainToken(value)) values.push(value);
  return values;
}

/** Novo token: o texto vai no link; o hash vai para o banco. */
export function generateOneTimeToken(): { token: string; tokenHash: string } {
  const token = crypto.randomUUID();
  return { token, tokenHash: hashOneTimeToken(token) };
}

/** Data de expiração a partir de agora. */
export function expiresInHours(hours: number, now: Date = new Date()): Date {
  return new Date(now.getTime() + hours * 60 * 60 * 1000);
}
