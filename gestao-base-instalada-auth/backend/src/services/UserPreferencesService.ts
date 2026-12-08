import { z } from 'zod';
import db from '../config/db';
import { AuditService } from './AuditService';

// ─── Preferências de interface da conta ──────────────────────────────────────
// Ficam na conta (valem em qualquer navegador): posição do menu, tema e cor do
// menu. Sem linha gravada = padrão. O padrão é o layout de sempre (menu lateral,
// tema claro, verde Techub), para ninguém ver a tela mudar sem ter escolhido.

export const MENU_LAYOUTS = ['side', 'top'] as const;
export const THEMES = ['light', 'dark', 'system'] as const;
export const MENU_COLORS = ['verde', 'grafite', 'azul', 'petroleo'] as const;

export type MenuLayout = (typeof MENU_LAYOUTS)[number];
export type ThemePreference = (typeof THEMES)[number];
export type MenuColor = (typeof MENU_COLORS)[number];

export interface InterfacePreferences {
  menuLayout: MenuLayout;
  theme: ThemePreference;
  menuColor: MenuColor;
}

export const DEFAULT_PREFERENCES: Readonly<InterfacePreferences> = Object.freeze({
  menuLayout: 'side',
  theme: 'light',
  menuColor: 'verde',
});

export class PreferencesError extends Error {
  constructor(message: string, public readonly status: number, public readonly details: unknown[] = []) {
    super(message);
    this.name = 'PreferencesError';
  }
}

const changeSchema = z
  .object({
    menuLayout: z.enum(MENU_LAYOUTS, { errorMap: () => ({ message: 'Posição do menu inválida. Use "side" ou "top".' }) }).optional(),
    theme: z.enum(THEMES, { errorMap: () => ({ message: 'Tema inválido. Use "light", "dark" ou "system".' }) }).optional(),
    menuColor: z.enum(MENU_COLORS, { errorMap: () => ({ message: `Cor do menu inválida. Use ${MENU_COLORS.join(', ')}.` }) }).optional(),
  })
  .strict();

export type InterfacePreferencesChange = Partial<InterfacePreferences>;

/** Valida a alteração (só os campos informados; ao menos um). Erro → PreferencesError 400. */
export function parsePreferencesChange(body: unknown): InterfacePreferencesChange {
  const parsed = changeSchema.safeParse(body ?? {});
  if (!parsed.success) {
    const details = parsed.error.issues.map((issue) => ({
      field: issue.path.join('.') || null,
      message: issue.code === 'unrecognized_keys' ? `Campo não reconhecido: ${(issue as any).keys?.join(', ')}.` : issue.message,
    }));
    throw new PreferencesError(details[0]?.message ?? 'Preferências inválidas.', 400, details);
  }
  const change = Object.fromEntries(
    Object.entries(parsed.data).filter(([, value]) => value !== undefined),
  ) as InterfacePreferencesChange;
  if (Object.keys(change).length === 0) {
    throw new PreferencesError('Informe ao menos uma preferência: menuLayout, theme ou menuColor.', 400);
  }
  return change;
}

const isMember = <T extends string>(list: readonly T[], value: unknown): value is T =>
  typeof value === 'string' && (list as readonly string[]).includes(value);

/** Linha do banco → preferências; valor desconhecido (ex.: cor removida) volta ao padrão. */
export function toPreferences(row: { menu_layout?: unknown; theme?: unknown; menu_color?: unknown } | null | undefined): InterfacePreferences {
  return {
    menuLayout: isMember(MENU_LAYOUTS, row?.menu_layout) ? row!.menu_layout as MenuLayout : DEFAULT_PREFERENCES.menuLayout,
    theme: isMember(THEMES, row?.theme) ? row!.theme as ThemePreference : DEFAULT_PREFERENCES.theme,
    menuColor: isMember(MENU_COLORS, row?.menu_color) ? row!.menu_color as MenuColor : DEFAULT_PREFERENCES.menuColor,
  };
}

/** Tabela ainda não criada (migração pendente). */
export const isMissingTableError = (err: unknown): boolean =>
  (err as { code?: string; errno?: number })?.code === 'ER_NO_SUCH_TABLE' || (err as { errno?: number })?.errno === 1146;

export const PENDING_MIGRATION_MESSAGE =
  'A personalização ainda não está disponível neste ambiente: a atualização do banco de dados está pendente. Avise o suporte.';

interface RequestMeta {
  ip?: string;
  userAgent?: string;
}

export class UserPreferencesService {
  /** Preferências da conta. Sem linha ou sem a tabela (migração pendente): o padrão — o login nunca quebra por isso. */
  public static async get(userId: number): Promise<InterfacePreferences> {
    try {
      const row = await db('user_preferences').where({ user_id: userId }).first();
      return toPreferences(row);
    } catch (err) {
      if (isMissingTableError(err)) return { ...DEFAULT_PREFERENCES };
      throw err;
    }
  }

  /** Grava só o que mudou e devolve as preferências completas. */
  public static async update(userId: number, change: InterfacePreferencesChange, meta: RequestMeta = {}): Promise<InterfacePreferences> {
    const before = await this.get(userId);
    const next: InterfacePreferences = { ...before, ...change };

    try {
      await db('user_preferences')
        .insert({ user_id: userId, menu_layout: next.menuLayout, theme: next.theme, menu_color: next.menuColor })
        .onConflict('user_id')
        .merge({ menu_layout: next.menuLayout, theme: next.theme, menu_color: next.menuColor, updated_at: db.fn.now() });
    } catch (err) {
      if (isMissingTableError(err)) throw new PreferencesError(PENDING_MIGRATION_MESSAGE, 503);
      throw err;
    }

    await AuditService.log({
      actorUserId: userId,
      targetUserId: userId,
      action: 'preferencias_interface_atualizadas',
      entity: 'user_preferences',
      recordId: userId,
      result: 'SUCCESS',
      ipAddress: meta.ip,
      userAgent: meta.userAgent,
      oldValues: before,
      newValues: next,
    });

    return next;
  }
}
