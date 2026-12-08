import type { Knex } from 'knex';

// ─── Concorrência otimista (conflito de edição) ───────────────────────────────
// Cada registro tem `version`. Quem salva manda a versão que abriu; o UPDATE só
// grava se ela ainda for a atual (e soma 1). Se outra pessoa salvou antes:
// 409 CONCURRENCY_CONFLICT → a tela oferece "Recarregar".
// Sem a coluna (migração pendente) ou sem versão no pedido (integrações antigas),
// grava como antes — nada quebra.

export const CONCURRENCY_CODE = 'CONCURRENCY_CONFLICT';
export const CONCURRENCY_MESSAGE =
  'Outra pessoa alterou este registro enquanto você editava. Recarregue para ver a versão atual e refaça suas alterações.';

export class ConcurrencyError extends Error {
  readonly status = 409;
  readonly code = CONCURRENCY_CODE;
  constructor() {
    super(CONCURRENCY_MESSAGE);
    this.name = 'ConcurrencyError';
  }
}

// "Tem a coluna" fica em cache para sempre; "não tem" só por 60 s — se a migration
// for aplicada com o servidor no ar, o controle de versão liga sozinho.
const NEGATIVE_TTL_MS = 60_000;
const hasColumnCache = new Map<string, { exists: boolean; at: number }>();

async function hasVersionColumn(conn: Knex | Knex.Transaction, table: string): Promise<boolean> {
  const cached = hasColumnCache.get(table);
  if (cached && (cached.exists || Date.now() - cached.at < NEGATIVE_TTL_MS)) return cached.exists;
  try {
    const info = await (conn as Knex)(table).columnInfo('version' as any);
    const exists = Boolean(info && Object.keys(info as object).length > 0);
    hasColumnCache.set(table, { exists, at: Date.now() });
    return exists;
  } catch {
    return false; // não guarda: tenta de novo na próxima (ex.: banco fora do ar)
  }
}

/** Só para testes. */
export function resetVersionColumnCache(): void {
  hasColumnCache.clear();
}

/**
 * Acrescenta `version` ao registro lido (as leituras usam listas fechadas de
 * colunas). Sem a coluna, devolve o registro como veio.
 */
export async function attachVersion<T extends { id?: unknown } | null | undefined>(
  conn: Knex | Knex.Transaction,
  table: string,
  row: T,
): Promise<T> {
  if (!row || row.id === undefined || !(await hasVersionColumn(conn, table))) return row;
  try {
    const current = await (conn as Knex)(table).where({ id: row.id as any }).first('version');
    (row as Record<string, unknown>).version = Number(current?.version ?? 0);
  } catch { /* sem versão: a gravação segue sem checagem */ }
  return row;
}

function parseExpected(expected: unknown): number | null {
  if (expected === undefined || expected === null || expected === '') return null;
  const n = Number(expected);
  return Number.isInteger(n) && n >= 0 ? n : null;
}

/**
 * UPDATE com controle de versão. `where` deve identificar o registro (já
 * conferido pelo service: existe e é da BU). `expected` = versão enviada pela tela.
 */
export async function versionedUpdate(
  conn: Knex | Knex.Transaction,
  table: string,
  where: Record<string, unknown>,
  expected: unknown,
  updates: Record<string, unknown>,
): Promise<void> {
  if (!(await hasVersionColumn(conn, table))) {
    await (conn as Knex)(table).where(where).update(updates);
    return;
  }
  const version = parseExpected(expected);
  const bump = { ...updates, version: (conn as Knex).raw('version + 1') };
  if (version === null) {
    await (conn as Knex)(table).where(where).update(bump);
    return;
  }
  const affected = await (conn as Knex)(table).where(where).andWhere('version', version).update(bump);
  if (!affected) throw new ConcurrencyError();
}
