import fs from 'fs';
import { CATALOG_PATH } from './paths';
import {
  CATALOG_FORMAT_VERSION,
  CatalogCheck,
  CatalogColumn,
  CatalogForeignKey,
  CatalogIndex,
  CatalogSummary,
  CatalogTable,
  ColumnDefault,
  GeneratedColumn,
  NonNullCondition,
  SchemaCatalog,
} from './types';

/** Comparação de strings independente de locale (determinística em qualquer máquina). */
export function compareText(a: string, b: string): number {
  return a < b ? -1 : a > b ? 1 : 0;
}

function byName<T extends { name: string }>(a: T, b: T): number {
  return compareText(a.name, b.name);
}

// ── Canonicalização: chaves em ordem fixa, listas ordenadas ─────────────────

function canonDefault(value: ColumnDefault | null | undefined): ColumnDefault | null {
  if (!value) return null;
  switch (value.kind) {
    case 'currentTimestamp':
      return { kind: 'currentTimestamp' };
    case 'boolean':
      return { kind: 'boolean', value: value.value };
    case 'number':
      return { kind: 'number', value: String(value.value) };
    case 'string':
      return { kind: 'string', value: value.value };
    case 'expression':
      return { kind: 'expression', value: value.value };
    default:
      return value;
  }
}

function canonCondition(cond: NonNullCondition): NonNullCondition {
  const out: NonNullCondition = { column: cond.column, op: cond.op };
  if (cond.op === 'eq') out.value = cond.value;
  return out;
}

function canonGenerated(gen: GeneratedColumn): GeneratedColumn {
  const out: GeneratedColumn = { stored: gen.stored, expression: gen.expression };
  if (gen.nonNullWhen && gen.nonNullWhen.length > 0) {
    out.nonNullWhen = gen.nonNullWhen.map(canonCondition);
    out.value = gen.value;
  }
  return out;
}

export function canonColumn(col: CatalogColumn): CatalogColumn {
  const out: Partial<CatalogColumn> = { name: col.name, type: col.type };
  if (col.length !== undefined) out.length = col.length;
  if (col.precision !== undefined) out.precision = col.precision;
  if (col.scale !== undefined) out.scale = col.scale;
  if (col.values !== undefined) out.values = [...col.values];
  out.unsigned = Boolean(col.unsigned);
  out.nullable = Boolean(col.nullable);
  out.default = canonDefault(col.default);
  out.autoIncrement = Boolean(col.autoIncrement);
  if (col.onUpdate) out.onUpdate = col.onUpdate;
  if (col.generated) out.generated = canonGenerated(col.generated);
  out.comment = col.comment ? col.comment : null;
  out.nativeType = col.nativeType;
  return out as CatalogColumn;
}

export function canonIndex(idx: CatalogIndex): CatalogIndex {
  const out: CatalogIndex = { name: idx.name, unique: Boolean(idx.unique), columns: [...idx.columns] };
  if (idx.prefixLengths && Object.keys(idx.prefixLengths).length > 0) {
    const prefix: Record<string, number> = {};
    for (const column of idx.columns) {
      if (idx.prefixLengths[column] !== undefined) prefix[column] = idx.prefixLengths[column];
    }
    out.prefixLengths = prefix;
  }
  if (idx.descending && idx.descending.length > 0) {
    out.descending = idx.columns.filter((c) => idx.descending!.includes(c));
  }
  if (idx.type) out.type = idx.type;
  return out;
}

export function canonForeignKey(fk: CatalogForeignKey): CatalogForeignKey {
  return {
    name: fk.name,
    columns: [...fk.columns],
    referencedTable: fk.referencedTable,
    referencedColumns: [...fk.referencedColumns],
    onDelete: fk.onDelete,
    onUpdate: fk.onUpdate,
  };
}

export function canonCheck(check: CatalogCheck): CatalogCheck {
  const out: CatalogCheck = { name: check.name, expression: check.expression };
  if (check.enforced === false) out.enforced = false;
  return out;
}

export function canonTable(table: CatalogTable): CatalogTable {
  const out: CatalogTable = {
    name: table.name,
    comment: table.comment ? table.comment : null,
    primaryKey: table.primaryKey && table.primaryKey.length > 0 ? [...table.primaryKey] : null,
    columns: table.columns.map(canonColumn),
    indexes: table.indexes.map(canonIndex).sort(byName),
    foreignKeys: table.foreignKeys.map(canonForeignKey).sort(byName),
    checks: table.checks.map(canonCheck).sort(byName),
  };
  if (table.mysql) {
    out.mysql = { engine: table.mysql.engine ?? null, collation: table.mysql.collation ?? null };
  }
  return out;
}

export function computeSummary(tables: CatalogTable[], migrations: string[]): CatalogSummary {
  let columns = 0;
  let foreignKeys = 0;
  let indexes = 0;
  let uniqueIndexes = 0;
  let checks = 0;
  for (const table of tables) {
    columns += table.columns.length;
    foreignKeys += table.foreignKeys.length;
    indexes += table.indexes.length;
    uniqueIndexes += table.indexes.filter((idx) => idx.unique).length;
    checks += table.checks.length;
  }
  return {
    tables: tables.length,
    columns,
    foreignKeys,
    indexes,
    uniqueIndexes,
    checks,
    migrations: migrations.length,
  };
}

export function canonicalizeCatalog(catalog: SchemaCatalog): SchemaCatalog {
  const tables = catalog.tables.map(canonTable).sort(byName);
  const migrations = [...catalog.migrations].sort(compareText);
  return {
    formatVersion: catalog.formatVersion ?? CATALOG_FORMAT_VERSION,
    meta: {
      generatedAt: catalog.meta.generatedAt,
      generatedBy: catalog.meta.generatedBy,
      source: {
        client: catalog.meta.source.client,
        serverVersion: catalog.meta.source.serverVersion,
        database: catalog.meta.source.database,
        charset: catalog.meta.source.charset ?? null,
        collation: catalog.meta.source.collation ?? null,
      },
    },
    summary: computeSummary(tables, migrations),
    migrations,
    tables,
  };
}

// ── Serialização legível em diff ────────────────────────────────────────────

/** JSON numa linha só, com espaço após ":" e ",". */
export function inlineJson(value: unknown): string {
  if (value === null || typeof value !== 'object') return JSON.stringify(value);
  if (Array.isArray(value)) return `[${value.map(inlineJson).join(', ')}]`;
  const entries = Object.entries(value as Record<string, unknown>).filter(([, v]) => v !== undefined);
  return `{${entries.map(([k, v]) => `${JSON.stringify(k)}: ${inlineJson(v)}`).join(', ')}}`;
}

function inlineList(items: unknown[], indent: string): string {
  if (items.length === 0) return '[]';
  return `[\n${items.map((item) => `${indent}  ${inlineJson(item)}`).join(',\n')}\n${indent}]`;
}

/**
 * Serializa o catálogo de forma determinística: um objeto por linha para
 * colunas, índices, FKs, CHECKs e migrations — cada mudança de schema vira
 * uma linha alterada no diff.
 */
export function serializeCatalog(input: SchemaCatalog): string {
  const catalog = canonicalizeCatalog(input);
  const lines: string[] = [];
  lines.push('{');
  lines.push(`  "formatVersion": ${catalog.formatVersion},`);
  lines.push('  "meta": {');
  lines.push(`    "generatedAt": ${JSON.stringify(catalog.meta.generatedAt)},`);
  lines.push(`    "generatedBy": ${JSON.stringify(catalog.meta.generatedBy)},`);
  lines.push(`    "source": ${inlineJson(catalog.meta.source)}`);
  lines.push('  },');
  lines.push(`  "summary": ${inlineJson(catalog.summary)},`);
  lines.push(`  "migrations": ${inlineList(catalog.migrations, '  ')},`);
  if (catalog.tables.length === 0) {
    lines.push('  "tables": []');
  } else {
    lines.push('  "tables": [');
    catalog.tables.forEach((table, index) => {
      const t = '    ';
      const body: string[] = [];
      body.push(`${t}  "name": ${JSON.stringify(table.name)}`);
      body.push(`${t}  "comment": ${JSON.stringify(table.comment)}`);
      if (table.mysql) body.push(`${t}  "mysql": ${inlineJson(table.mysql)}`);
      body.push(`${t}  "primaryKey": ${inlineJson(table.primaryKey)}`);
      body.push(`${t}  "columns": ${inlineList(table.columns, `${t}  `)}`);
      body.push(`${t}  "indexes": ${inlineList(table.indexes, `${t}  `)}`);
      body.push(`${t}  "foreignKeys": ${inlineList(table.foreignKeys, `${t}  `)}`);
      body.push(`${t}  "checks": ${inlineList(table.checks, `${t}  `)}`);
      lines.push(`${t}{`);
      lines.push(body.join(',\n'));
      lines.push(`${t}}${index < catalog.tables.length - 1 ? ',' : ''}`);
    });
    lines.push('  ]');
  }
  lines.push('}');
  return `${lines.join('\n')}\n`;
}

export function parseCatalog(text: string): SchemaCatalog {
  const parsed = JSON.parse(text) as SchemaCatalog;
  if (!parsed || typeof parsed !== 'object' || !Array.isArray(parsed.tables) || !Array.isArray(parsed.migrations)) {
    throw new Error('catalog.json inválido: esperado objeto com "tables" e "migrations".');
  }
  if (parsed.formatVersion !== CATALOG_FORMAT_VERSION) {
    throw new Error(
      `catalog.json com formatVersion=${parsed.formatVersion}; este código entende a versão ${CATALOG_FORMAT_VERSION}.`,
    );
  }
  return canonicalizeCatalog(parsed);
}

export function loadCatalog(filePath: string = CATALOG_PATH): SchemaCatalog {
  if (!fs.existsSync(filePath)) {
    throw new Error(`Catálogo não encontrado em ${filePath}. Rode "npm run db:schema:snapshot".`);
  }
  return parseCatalog(fs.readFileSync(filePath, 'utf8'));
}

/** Mesmo conteúdo estrutural, ignorando a data de geração. */
export function sameCatalogContent(a: SchemaCatalog, b: SchemaCatalog): boolean {
  const strip = (c: SchemaCatalog) => serializeCatalog({ ...c, meta: { ...c.meta, generatedAt: '' } });
  return strip(a) === strip(b);
}

/** Normaliza quebras de linha (proteção contra autocrlf no Windows). */
export function normalizeNewlines(text: string): string {
  return text.replace(/\r\n/g, '\n');
}

/** Escreve só se o conteúdo mudou. Retorna true quando gravou. */
export function writeIfChanged(filePath: string, content: string): boolean {
  if (fs.existsSync(filePath) && normalizeNewlines(fs.readFileSync(filePath, 'utf8')) === content) {
    return false;
  }
  fs.writeFileSync(filePath, content, 'utf8');
  return true;
}
