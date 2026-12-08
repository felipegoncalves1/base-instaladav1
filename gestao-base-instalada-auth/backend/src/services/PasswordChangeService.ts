import bcrypt from 'bcrypt';
import db from '../config/db';
import { AppError } from '../api/errors/AppError';
import { AuditService } from './AuditService';

// ─── Troca de senha da conta local ───────────────────────────────────────────
// Usada pela troca voluntária (PUT /auth/me/password) e pela obrigatória do
// primeiro acesso (POST /auth/login/change-password). Contas de rede (AD) não
// têm senha local: a senha delas é trocada no Windows/AD.
// Nunca registrar senha (nem hash) em log ou auditoria.

/**
 * Política de senha. Segue a configuração já existente em Configurações →
 * Segurança (system_configs.ENFORCE_STRONG_PASSWORD, padrão ligada), a mesma
 * usada na criação de usuário pelo administrador:
 *  - forte (strong = true): 8+ caracteres, maiúscula, minúscula, número e caractere especial;
 *  - básica (strong = false): 8+ caracteres com letra e número.
 * Em ambas: até 64 caracteres (o bcrypt só considera os primeiros 72 bytes) e diferente da atual.
 */
export interface PasswordPolicy {
  strong: boolean;
  minLength: number;
  maxLength: number;
}

export const PASSWORD_MIN_LENGTH = 8;
export const PASSWORD_MAX_LENGTH = 64;
const BCRYPT_MAX_BYTES = 72;
const BCRYPT_ROUNDS = 12;

export const STRONG_PASSWORD_POLICY: Readonly<PasswordPolicy> = Object.freeze({
  strong: true,
  minLength: PASSWORD_MIN_LENGTH,
  maxLength: PASSWORD_MAX_LENGTH,
});

export const AD_PASSWORD_MESSAGE = 'A senha da conta de rede é trocada no Windows/AD.';
export const CURRENT_PASSWORD_INVALID_MESSAGE = 'A senha atual está incorreta.';
export const SAME_PASSWORD_MESSAGE = 'A nova senha deve ser diferente da atual.';

interface PolicyRule {
  /** Trecho para "A nova senha precisa ter ...". */
  label: string;
  test: (value: string) => boolean;
}

const UPPERCASE = /\p{Lu}/u;
const LOWERCASE = /\p{Ll}/u;
const LETTER = /\p{L}/u;
const DIGIT = /\p{Nd}/u;
/** Qualquer caractere que não seja letra, número ou espaço (ex.: ! @ # $ % _ -). */
const SPECIAL = /[^\p{L}\p{N}\s]/u;

function policyRules(policy: PasswordPolicy): PolicyRule[] {
  const length: PolicyRule = {
    label: `pelo menos ${policy.minLength} caracteres`,
    test: (v) => [...v].length >= policy.minLength,
  };
  if (!policy.strong) {
    return [
      length,
      { label: 'uma letra', test: (v) => LETTER.test(v) },
      { label: 'um número', test: (v) => DIGIT.test(v) },
    ];
  }
  return [
    length,
    { label: 'uma letra maiúscula', test: (v) => UPPERCASE.test(v) },
    { label: 'uma letra minúscula', test: (v) => LOWERCASE.test(v) },
    { label: 'um número', test: (v) => DIGIT.test(v) },
    { label: 'um caractere especial (ex.: ! @ # $ %)', test: (v) => SPECIAL.test(v) },
  ];
}

const joinPt = (items: string[]): string =>
  items.length <= 1 ? items.join('') : `${items.slice(0, -1).join(', ')} e ${items[items.length - 1]}`;

/**
 * Confere a senha com a política. Devolve a mensagem do que falta (null = atende).
 * `subject`: início da mensagem ("A nova senha" na troca; "A senha" no cadastro pelo administrador).
 */
export function checkPasswordPolicy(
  password: string,
  policy: PasswordPolicy = STRONG_PASSWORD_POLICY,
  subject = 'A nova senha',
): string | null {
  const value = String(password ?? '');
  if ([...value].length > policy.maxLength || Buffer.byteLength(value, 'utf8') > BCRYPT_MAX_BYTES) {
    return `${subject} pode ter no máximo ${policy.maxLength} caracteres.`;
  }
  const missing = policyRules(policy).filter((rule) => !rule.test(value)).map((rule) => rule.label);
  return missing.length > 0 ? `${subject} precisa ter ${joinPt(missing)}.` : null;
}

/** Valor do banco (boolean, 0/1 ou ausente quando a migração ainda não rodou) → boolean. */
export const isFlagSet = (value: unknown): boolean => value === true || Number(value) === 1;

/** A conta tem senha local (as contas de rede autenticam no AD). */
export const isLocalAccount = (user: { auth_type?: unknown } | null | undefined): boolean => user?.auth_type === 'local';

/** Coluna ainda não criada (migração pendente). */
export const isMissingColumnError = (err: unknown): boolean =>
  (err as { code?: string })?.code === 'ER_BAD_FIELD_ERROR' || (err as { errno?: number })?.errno === 1054;

export type PasswordChangeOrigin = 'voluntaria' | 'primeiro_acesso';

export interface PasswordChangeInput {
  currentPassword: unknown;
  newPassword: unknown;
}

export interface PasswordChangeContext {
  origin: PasswordChangeOrigin;
  ip?: string;
  userAgent?: string;
}

interface UserRow {
  id: number;
  auth_type?: string;
  password_hash?: string | null;
  must_change_password?: unknown;
}

type FieldIssue = { field: string; message: string; code: string };

function validationError(issues: FieldIssue[]): AppError {
  const code = issues.length === 1 ? issues[0].code : 'VALIDATION_ERROR';
  return new AppError(issues[0].message, {
    code,
    status: 400,
    details: issues.map(({ field, message }) => ({ field, message })),
  });
}

export class PasswordChangeService {
  /** Política vigente. Sem a configuração (ou com erro de leitura): a forte, que é o padrão. */
  public static async getPolicy(): Promise<PasswordPolicy> {
    try {
      const config = await db('system_configs').where({ config_key: 'ENFORCE_STRONG_PASSWORD' }).first();
      const strong = config ? String(config.config_value) !== 'false' : true;
      return { ...STRONG_PASSWORD_POLICY, strong };
    } catch {
      return { ...STRONG_PASSWORD_POLICY };
    }
  }

  /**
   * Marca a conta para trocar a senha no próximo login (senha provisória definida pelo
   * administrador). Sem a coluna (migração pendente) não marca e devolve false: o cadastro
   * continua funcionando, só não exige a troca.
   */
  public static async markMustChangePassword(userId: number, trx?: any): Promise<boolean> {
    // Dentro da transação do cadastro: no MySQL o erro de coluna desfaz só o comando, não a transação.
    const query = trx || db;
    try {
      await query('users').where({ id: userId }).update({ must_change_password: true });
      return true;
    } catch (err) {
      if (isMissingColumnError(err)) {
        console.warn('[PasswordChangeService] Coluna users.must_change_password ausente (migração pendente): troca obrigatória não marcada.');
        return false;
      }
      throw err;
    }
  }

  /** Hash bcrypt da nova senha (mesmo custo em toda gravação de senha). */
  public static async hashPassword(password: string): Promise<string> {
    return bcrypt.hash(password, await bcrypt.genSalt(BCRYPT_ROUNDS));
  }

  /**
   * Grava o novo hash, zera must_change_password e revoga todos os refresh tokens da conta,
   * com a transação informada. Usada pela troca de senha e pela redefinição pelo link.
   * Devolve quantas sessões foram encerradas.
   */
  public static async storeNewPassword(trx: any, userId: number, passwordHash: string): Promise<number> {
    try {
      await trx('users').where({ id: userId }).update({ password_hash: passwordHash, must_change_password: false });
    } catch (err) {
      // Migração pendente: sem a coluna nenhuma conta pode estar marcada; grava só a senha.
      if (!isMissingColumnError(err)) throw err;
      await trx('users').where({ id: userId }).update({ password_hash: passwordHash });
    }
    const deleted = await trx('refresh_tokens').where({ user_id: userId }).del();
    return Number(deleted) || 0;
  }

  /**
   * Troca a senha de uma conta local: confere a atual, aplica a política, grava o novo
   * hash, zera must_change_password e revoga todos os refresh tokens da conta (quem
   * chamou recebe uma sessão nova em seguida). Audita sucesso e recusas, sem senha.
   * Devolve quantas sessões (refresh tokens) foram encerradas.
   */
  public static async changePassword(
    user: UserRow,
    input: PasswordChangeInput,
    ctx: PasswordChangeContext,
  ): Promise<{ revokedSessions: number }> {
    const audit = (action: string, result: 'SUCCESS' | 'ERROR', values: Record<string, unknown>) =>
      AuditService.log({
        actorUserId: user.id,
        targetUserId: user.id,
        action,
        entity: 'users',
        recordId: user.id,
        result,
        ipAddress: ctx.ip,
        userAgent: ctx.userAgent,
        ...(result === 'SUCCESS' ? { newValues: values } : { oldValues: values }),
      });

    if (!isLocalAccount(user)) {
      await audit('troca_senha_recusada', 'ERROR', { origem: ctx.origin, reason: 'Conta de rede (AD) não tem senha local.' });
      throw new AppError(AD_PASSWORD_MESSAGE, { code: 'PASSWORD_CHANGE_NOT_ALLOWED', status: 403 });
    }

    const currentPassword = typeof input.currentPassword === 'string' ? input.currentPassword : '';
    const newPassword = typeof input.newPassword === 'string' ? input.newPassword : '';

    const missing: FieldIssue[] = [];
    if (!currentPassword) missing.push({ field: 'currentPassword', message: 'Informe a senha atual.', code: 'VALIDATION_ERROR' });
    if (!newPassword) missing.push({ field: 'newPassword', message: 'Informe a nova senha.', code: 'VALIDATION_ERROR' });
    if (missing.length > 0) throw validationError(missing);

    const issues: FieldIssue[] = [];
    const currentMatches = await bcrypt.compare(currentPassword, user.password_hash || '');
    if (!currentMatches) {
      await audit('troca_senha_falha', 'ERROR', { origem: ctx.origin, reason: 'Senha atual incorreta.' });
      issues.push({ field: 'currentPassword', message: CURRENT_PASSWORD_INVALID_MESSAGE, code: 'CURRENT_PASSWORD_INVALID' });
    }

    const policyMessage = checkPasswordPolicy(newPassword, await this.getPolicy());
    if (policyMessage) {
      issues.push({ field: 'newPassword', message: policyMessage, code: 'PASSWORD_POLICY' });
    } else if (currentMatches && (await bcrypt.compare(newPassword, user.password_hash || ''))) {
      issues.push({ field: 'newPassword', message: SAME_PASSWORD_MESSAGE, code: 'PASSWORD_REUSED' });
    }
    if (issues.length > 0) throw validationError(issues);

    const passwordHash = await this.hashPassword(newPassword);

    const revokedSessions = await db.transaction(async (trx: any) => this.storeNewPassword(trx, user.id, passwordHash));

    await audit('troca_senha', 'SUCCESS', {
      origem: ctx.origin,
      troca_obrigatoria: isFlagSet(user.must_change_password),
      sessoes_encerradas: revokedSessions,
    });

    return { revokedSessions };
  }
}
