import db from '../config/db';
import { isMissingTableError, PENDING_MIGRATION_MESSAGE, PreferencesError } from './UserPreferencesService';

// ─── Preferências de listas na conta ──────────────────────────────────────────
// 1) Tabela: colunas ocultas + densidade, por tabela (table_key).
// 2) Filtros salvos: por tela (screen_key), com nome único (sem acento/caixa) e
//    no máximo um "padrão da tela". Limites: 20 por tela, 200 por conta.
// Sem as tabelas (migração pendente): leitura devolve vazio; gravação → 503.

export const DENSITIES = ['comfortable', 'compact'] as const;
export type Density = (typeof DENSITIES)[number];

export interface TablePreference {
  hiddenColumns: string[];
  density: Density;
}

export interface SavedFilter {
  id: number;
  screenKey: string;
  name: string;
  query: string;
  isDefault: boolean;
}

export const SAVED_FILTERS_PER_SCREEN = 20;
export const SAVED_FILTERS_PER_ACCOUNT = 200;
const KEY_RE = /^[a-z0-9][a-z0-9-]{0,59}$/;
const COLUMN_RE = /^[A-Za-z0-9_.-]{1,60}$/;
const MAX_HIDDEN = 50;
const MAX_QUERY = 2000;

const fieldErr = (field: string, message: string) => new PreferencesError(message, 400, [{ field, message }]);

/** Nome comparável: sem acento, minúsculo, espaços simples. */
export function nameKey(name: string): string {
  return name.normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase().replace(/\s+/g, ' ').trim().slice(0, 60);
}

export function parseKey(value: unknown, field: string): string {
  if (typeof value !== 'string' || !KEY_RE.test(value)) throw fieldErr(field, 'Identificador inválido: use letras minúsculas, números e hífen (até 60).');
  return value;
}

export function parseTablePreference(body: unknown): TablePreference {
  const b = (body ?? {}) as { hiddenColumns?: unknown; density?: unknown };
  if (!Array.isArray(b.hiddenColumns)) throw fieldErr('hiddenColumns', 'Informe a lista de colunas ocultas.');
  const hidden = [...new Set(b.hiddenColumns)];
  if (hidden.length > MAX_HIDDEN || hidden.some(c => typeof c !== 'string' || !COLUMN_RE.test(c))) {
    throw fieldErr('hiddenColumns', 'Lista de colunas ocultas inválida.');
  }
  if (b.density !== undefined && !(DENSITIES as readonly unknown[]).includes(b.density)) {
    throw fieldErr('density', 'Densidade inválida. Use "comfortable" ou "compact".');
  }
  return { hiddenColumns: hidden as string[], density: (b.density as Density | undefined) ?? 'comfortable' };
}

export function parseSavedFilterInput(body: unknown, partial = false): { name?: string; query?: string; isDefault?: boolean } {
  const b = (body ?? {}) as { name?: unknown; query?: unknown; isDefault?: unknown };
  const out: { name?: string; query?: string; isDefault?: boolean } = {};
  if (b.name !== undefined || !partial) {
    const name = typeof b.name === 'string' ? b.name.replace(/\s+/g, ' ').trim() : '';
    if (!name) throw fieldErr('name', 'Informe o nome do filtro.');
    if (name.length > 60) throw fieldErr('name', 'O nome do filtro deve ter no máximo 60 caracteres.');
    out.name = name;
  }
  if (b.query !== undefined || !partial) {
    const query = typeof b.query === 'string' ? b.query.replace(/^\?/, '') : '';
    if (query.length > MAX_QUERY) throw fieldErr('query', 'Filtro grande demais para salvar.');
    out.query = query;
  }
  if (b.isDefault !== undefined) {
    if (typeof b.isDefault !== 'boolean') throw fieldErr('isDefault', 'Valor inválido para "padrão da tela".');
    out.isDefault = b.isDefault;
  }
  return out;
}

function parseHidden(raw: unknown): string[] {
  try {
    const list = typeof raw === 'string' ? JSON.parse(raw) : raw;
    return Array.isArray(list) ? list.filter((c): c is string => typeof c === 'string') : [];
  } catch {
    return [];
  }
}

const toSavedFilter = (row: any): SavedFilter => ({
  id: Number(row.id),
  screenKey: row.screen_key,
  name: row.name,
  query: row.query ?? '',
  isDefault: Boolean(row.is_default),
});

async function guarded<T>(work: () => Promise<T>, onMissing: () => T | never): Promise<T> {
  try {
    return await work();
  } catch (err) {
    if (isMissingTableError(err)) return onMissing();
    throw err;
  }
}

const pending = (): never => { throw new PreferencesError(PENDING_MIGRATION_MESSAGE, 503); };

export class ListPreferencesService {
  // ── Tabelas ────────────────────────────────────────────────────────────────

  static async getTablePreferences(userId: number): Promise<Record<string, TablePreference>> {
    return guarded(async () => {
      const rows = await db('user_table_preferences').where({ user_id: userId });
      return Object.fromEntries(rows.map((r: any) => [r.table_key, {
        hiddenColumns: parseHidden(r.hidden_columns),
        density: (DENSITIES as readonly string[]).includes(r.density) ? r.density : 'comfortable',
      }]));
    }, () => ({}));
  }

  static async saveTablePreference(userId: number, tableKey: string, pref: TablePreference): Promise<TablePreference> {
    return guarded(async () => {
      const row = { user_id: userId, table_key: tableKey, hidden_columns: JSON.stringify(pref.hiddenColumns), density: pref.density };
      await db('user_table_preferences')
        .insert(row)
        .onConflict(['user_id', 'table_key'])
        .merge({ hidden_columns: row.hidden_columns, density: row.density, updated_at: db.fn.now() });
      return pref;
    }, pending);
  }

  // ── Filtros salvos ─────────────────────────────────────────────────────────

  static async listSavedFilters(userId: number, screenKey?: string): Promise<SavedFilter[]> {
    return guarded(async () => {
      const q = db('user_saved_filters').where({ user_id: userId });
      if (screenKey) q.andWhere({ screen_key: screenKey });
      const rows = await q.orderBy([{ column: 'screen_key' }, { column: 'name' }]);
      return rows.map(toSavedFilter);
    }, () => []);
  }

  static async createSavedFilter(userId: number, screenKey: string, input: { name: string; query: string; isDefault?: boolean }): Promise<SavedFilter> {
    return guarded(() => db.transaction(async trx => {
      const key = nameKey(input.name);
      const [{ total }] = await trx('user_saved_filters').where({ user_id: userId }).count({ total: '*' });
      if (Number(total) >= SAVED_FILTERS_PER_ACCOUNT) throw new PreferencesError(`Limite de ${SAVED_FILTERS_PER_ACCOUNT} filtros salvos na conta. Exclua algum para salvar outro.`, 409);
      const [{ onScreen }] = await trx('user_saved_filters').where({ user_id: userId, screen_key: screenKey }).count({ onScreen: '*' });
      if (Number(onScreen) >= SAVED_FILTERS_PER_SCREEN) throw new PreferencesError(`Limite de ${SAVED_FILTERS_PER_SCREEN} filtros salvos nesta tela. Exclua algum para salvar outro.`, 409);
      const dup = await trx('user_saved_filters').where({ user_id: userId, screen_key: screenKey, name_key: key }).first();
      if (dup) throw new PreferencesError('Já existe um filtro com este nome nesta tela.', 409, [{ field: 'name', message: 'Já existe um filtro com este nome nesta tela.' }]);
      if (input.isDefault) await trx('user_saved_filters').where({ user_id: userId, screen_key: screenKey }).update({ is_default: false });
      const [id] = await trx('user_saved_filters').insert({
        user_id: userId, screen_key: screenKey, name: input.name, name_key: key, query: input.query, is_default: Boolean(input.isDefault),
      });
      return { id: Number(id), screenKey, name: input.name, query: input.query, isDefault: Boolean(input.isDefault) };
    }), pending);
  }

  static async updateSavedFilter(userId: number, id: number, change: { name?: string; query?: string; isDefault?: boolean }): Promise<SavedFilter> {
    return guarded(() => db.transaction(async trx => {
      const row = await trx('user_saved_filters').where({ id, user_id: userId }).first();
      if (!row) throw new PreferencesError('Filtro salvo não encontrado.', 404);
      const update: Record<string, unknown> = { updated_at: trx.fn.now() };
      if (change.name !== undefined) {
        const key = nameKey(change.name);
        const dup = await trx('user_saved_filters').where({ user_id: userId, screen_key: row.screen_key, name_key: key }).whereNot({ id }).first();
        if (dup) throw new PreferencesError('Já existe um filtro com este nome nesta tela.', 409, [{ field: 'name', message: 'Já existe um filtro com este nome nesta tela.' }]);
        update.name = change.name;
        update.name_key = key;
      }
      if (change.query !== undefined) update.query = change.query;
      if (change.isDefault !== undefined) {
        if (change.isDefault) await trx('user_saved_filters').where({ user_id: userId, screen_key: row.screen_key }).update({ is_default: false });
        update.is_default = change.isDefault;
      }
      await trx('user_saved_filters').where({ id, user_id: userId }).update(update);
      return toSavedFilter(await trx('user_saved_filters').where({ id }).first());
    }), pending);
  }

  static async deleteSavedFilter(userId: number, id: number): Promise<void> {
    return guarded(async () => {
      const deleted = await db('user_saved_filters').where({ id, user_id: userId }).del();
      if (!deleted) throw new PreferencesError('Filtro salvo não encontrado.', 404);
    }, pending);
  }
}
