import { z } from 'zod';
import { CHANGE_PASSWORD_TEXTS as T } from './profileTexts';

// ─── Política de senha da conta local ────────────────────────────────────────
// Espelha a do servidor (PasswordChangeService): segue "Exigir senha forte" em
// Configurações → Segurança. O servidor confere de novo; aqui é para mostrar as
// regras enquanto a pessoa digita e evitar idas e voltas.

export interface PasswordPolicy {
  /** true: maiúscula, minúscula, número e caractere especial; false: letra e número. */
  strong: boolean;
  minLength: number;
  maxLength: number;
}

export const DEFAULT_PASSWORD_POLICY: Readonly<PasswordPolicy> = Object.freeze({ strong: true, minLength: 8, maxLength: 64 });

const positiveInt = (value: unknown, fallback: number) =>
  typeof value === 'number' && Number.isInteger(value) && value > 0 ? value : fallback;

/** Política vinda da API (ou ausente) → política completa; sem dado, a forte (padrão). */
export function normalizePasswordPolicy(raw: unknown): PasswordPolicy {
  const source = (raw && typeof raw === 'object' ? raw : {}) as Partial<Record<keyof PasswordPolicy, unknown>>;
  return {
    strong: source.strong !== false,
    minLength: positiveInt(source.minLength, DEFAULT_PASSWORD_POLICY.minLength),
    maxLength: positiveInt(source.maxLength, DEFAULT_PASSWORD_POLICY.maxLength),
  };
}

/** Política enviada nos detalhes do login recusado com PASSWORD_CHANGE_REQUIRED. */
export function policyFromApiDetails(details: unknown[]): PasswordPolicy {
  const item = details.find((d) => d && typeof d === 'object' && 'passwordPolicy' in d) as { passwordPolicy?: unknown } | undefined;
  return normalizePasswordPolicy(item?.passwordPolicy);
}

export interface PasswordRule {
  id: string;
  /** Item da lista (ex.: "Uma letra maiúscula"). */
  label: string;
  /** Trecho para a mensagem de erro (ex.: "uma letra maiúscula"). */
  phrase: string;
  test: (value: string) => boolean;
}

const UPPERCASE = /\p{Lu}/u;
const LOWERCASE = /\p{Ll}/u;
const LETTER = /\p{L}/u;
const DIGIT = /\p{Nd}/u;
/** Qualquer caractere que não seja letra, número ou espaço (ex.: ! @ # $ % _ -). */
const SPECIAL = /[^\p{L}\p{N}\s]/u;

const rule = (id: string, phrase: string, test: (value: string) => boolean): PasswordRule => ({
  id,
  phrase,
  label: phrase.charAt(0).toUpperCase() + phrase.slice(1),
  test,
});

const length = (value: string) => [...value].length;

/**
 * Regras exibidas e conferidas. Com `currentPassword` (quando já se conhece a senha
 * atual), inclui "Diferente da senha atual".
 */
export function passwordRules(policy: PasswordPolicy, currentPassword?: string): PasswordRule[] {
  const rules: PasswordRule[] = [rule('tamanho', `pelo menos ${policy.minLength} caracteres`, (v) => length(v) >= policy.minLength)];
  if (policy.strong) {
    rules.push(
      rule('maiuscula', 'uma letra maiúscula', (v) => UPPERCASE.test(v)),
      rule('minuscula', 'uma letra minúscula', (v) => LOWERCASE.test(v)),
      rule('numero', 'um número', (v) => DIGIT.test(v)),
      rule('especial', 'um caractere especial (ex.: ! @ # $ %)', (v) => SPECIAL.test(v)),
    );
  } else {
    rules.push(rule('letra', 'uma letra', (v) => LETTER.test(v)), rule('numero', 'um número', (v) => DIGIT.test(v)));
  }
  if (currentPassword !== undefined) {
    rules.push({
      id: 'diferente',
      phrase: 'ser diferente da senha atual',
      label: 'Diferente da senha atual',
      test: (v) => v.length > 0 && v !== currentPassword,
    });
  }
  return rules;
}

const joinPt = (items: string[]) =>
  items.length <= 1 ? items.join('') : `${items.slice(0, -1).join(', ')} e ${items[items.length - 1]}`;

/** Mensagem do que falta na nova senha (null = atende). Mesmo texto do servidor. */
export function newPasswordIssue(value: string, policy: PasswordPolicy, currentPassword?: string): string | null {
  if (!value) return T.requiredNew;
  if (length(value) > policy.maxLength) return T.tooLong(policy.maxLength);
  const missing = passwordRules(policy).filter((r) => !r.test(value)).map((r) => r.phrase);
  if (missing.length > 0) return `A nova senha precisa ter ${joinPt(missing)}.`;
  if (currentPassword && value === currentPassword) return T.sameAsCurrent;
  return null;
}

interface NewPasswordValues {
  newPassword: string;
  confirmPassword: string;
}

function refineNewPassword(values: NewPasswordValues, ctx: z.RefinementCtx, policy: PasswordPolicy, currentPassword?: string) {
  const issue = newPasswordIssue(values.newPassword, policy, currentPassword);
  if (issue) ctx.addIssue({ code: 'custom', path: ['newPassword'], message: issue });
  if (!values.confirmPassword) {
    ctx.addIssue({ code: 'custom', path: ['confirmPassword'], message: T.requiredConfirm });
  } else if (values.newPassword && values.confirmPassword !== values.newPassword) {
    ctx.addIssue({ code: 'custom', path: ['confirmPassword'], message: T.mismatch });
  }
}

/** Janela "Alterar senha": senha atual, nova e confirmação. */
export function changePasswordSchema(policy: PasswordPolicy) {
  return z
    .object({ currentPassword: z.string(), newPassword: z.string(), confirmPassword: z.string() })
    .superRefine((values, ctx) => {
      if (!values.currentPassword) ctx.addIssue({ code: 'custom', path: ['currentPassword'], message: T.requiredCurrent });
      refineNewPassword(values, ctx, policy, values.currentPassword || undefined);
    });
}

/** Etapa "Defina sua nova senha" do primeiro acesso (a senha provisória já veio do login). */
export function requiredPasswordSchema(policy: PasswordPolicy, currentPassword: string) {
  return z
    .object({ newPassword: z.string(), confirmPassword: z.string() })
    .superRefine((values, ctx) => refineNewPassword(values, ctx, policy, currentPassword));
}
