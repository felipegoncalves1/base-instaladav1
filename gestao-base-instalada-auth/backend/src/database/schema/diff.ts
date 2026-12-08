import { canonicalizeCatalog, compareText, inlineJson } from './catalog-io';
import { migrationBaseName } from './paths';
import type { CatalogTable, SchemaCatalog } from './types';

/**
 * Compara o catálogo versionado (catalog.json) com o catálogo lido do banco.
 * "onlyInCatalog" = está no catalog.json mas não no banco;
 * "onlyInDatabase" = está no banco mas não no catalog.json (snapshot esquecido
 * ou alteração manual no banco); "different" = existe nos dois, mas difere.
 */

export type DivergenceObject = 'table' | 'column' | 'primaryKey' | 'index' | 'foreignKey' | 'check' | 'table-option' | 'migration';
export type DivergenceChange = 'onlyInCatalog' | 'onlyInDatabase' | 'different';

export interface Divergence {
  object: DivergenceObject;
  change: DivergenceChange;
  table?: string;
  name: string;
  detail?: string;
}

function describeDifferences(expected: Record<string, unknown>, actual: Record<string, unknown>): string {
  const keys = [...new Set([...Object.keys(expected), ...Object.keys(actual)])];
  return keys
    .filter((k) => inlineJson(expected[k]) !== inlineJson(actual[k]))
    .map((k) => `${k}: catalogo=${inlineJson(expected[k] ?? null)} banco=${inlineJson(actual[k] ?? null)}`)
    .join('; ');
}

function compareNamed<T extends { name: string }>(
  object: DivergenceObject,
  table: string,
  expected: T[],
  actual: T[],
  out: Divergence[],
): void {
  const exp = new Map(expected.map((item) => [item.name, item]));
  const act = new Map(actual.map((item) => [item.name, item]));
  for (const [name, item] of exp) {
    const other = act.get(name);
    if (!other) {
      out.push({ object, change: 'onlyInCatalog', table, name });
    } else if (inlineJson(item) !== inlineJson(other)) {
      out.push({
        object,
        change: 'different',
        table,
        name,
        detail: describeDifferences(item as unknown as Record<string, unknown>, other as unknown as Record<string, unknown>),
      });
    }
  }
  for (const name of act.keys()) {
    if (!exp.has(name)) out.push({ object, change: 'onlyInDatabase', table, name });
  }
}

function compareTable(expected: CatalogTable, actual: CatalogTable, out: Divergence[]): void {
  const table = expected.name;
  compareNamed('column', table, expected.columns, actual.columns, out);
  const expOrder = expected.columns.map((c) => c.name).filter((n) => actual.columns.some((c) => c.name === n));
  const actOrder = actual.columns.map((c) => c.name).filter((n) => expected.columns.some((c) => c.name === n));
  if (expOrder.join(',') !== actOrder.join(',')) {
    out.push({ object: 'column', change: 'different', table, name: '(ordem)', detail: `catalogo=${expOrder.join(',')} banco=${actOrder.join(',')}` });
  }
  if (inlineJson(expected.primaryKey) !== inlineJson(actual.primaryKey)) {
    out.push({
      object: 'primaryKey',
      change: 'different',
      table,
      name: 'PRIMARY',
      detail: `catalogo=${inlineJson(expected.primaryKey)} banco=${inlineJson(actual.primaryKey)}`,
    });
  }
  compareNamed('index', table, expected.indexes, actual.indexes, out);
  compareNamed('foreignKey', table, expected.foreignKeys, actual.foreignKeys, out);
  compareNamed('check', table, expected.checks, actual.checks, out);
  const expOptions = { comment: expected.comment, ...(expected.mysql ?? {}) };
  const actOptions = { comment: actual.comment, ...(actual.mysql ?? {}) };
  if (inlineJson(expOptions) !== inlineJson(actOptions)) {
    out.push({ object: 'table-option', change: 'different', table, name: table, detail: describeDifferences(expOptions, actOptions) });
  }
}

export function diffCatalogs(catalogFile: SchemaCatalog, database: SchemaCatalog): Divergence[] {
  const expected = canonicalizeCatalog(catalogFile);
  const actual = canonicalizeCatalog(database);
  const out: Divergence[] = [];
  const exp = new Map(expected.tables.map((t) => [t.name, t]));
  const act = new Map(actual.tables.map((t) => [t.name, t]));
  for (const [name, table] of exp) {
    const other = act.get(name);
    if (!other) out.push({ object: 'table', change: 'onlyInCatalog', table: name, name });
    else compareTable(table, other, out);
  }
  for (const name of act.keys()) {
    if (!exp.has(name)) out.push({ object: 'table', change: 'onlyInDatabase', table: name, name });
  }
  const expMigrations = new Set(expected.migrations.map(migrationBaseName));
  const actMigrations = new Set(actual.migrations.map(migrationBaseName));
  for (const m of [...expMigrations].sort(compareText)) {
    if (!actMigrations.has(m)) out.push({ object: 'migration', change: 'onlyInCatalog', name: m });
  }
  for (const m of [...actMigrations].sort(compareText)) {
    if (!expMigrations.has(m)) out.push({ object: 'migration', change: 'onlyInDatabase', name: m });
  }
  return out;
}

const LABELS: Record<DivergenceObject, string> = {
  table: 'tabela',
  column: 'coluna',
  primaryKey: 'PK',
  index: 'indice',
  foreignKey: 'FK',
  check: 'CHECK',
  'table-option': 'opcoes da tabela',
  migration: 'migration',
};

const CHANGE_LABELS: Record<DivergenceChange, string> = {
  onlyInCatalog: 'so no catalog.json (falta no banco)',
  onlyInDatabase: 'so no banco (falta no catalog.json)',
  different: 'diferente',
};

export function formatDivergence(d: Divergence): string {
  const where = d.table && d.object !== 'table' && d.object !== 'table-option' ? `${d.table}.${d.name}` : d.name;
  return `[${LABELS[d.object]}] ${where}: ${CHANGE_LABELS[d.change]}${d.detail ? ` -> ${d.detail}` : ''}`;
}
