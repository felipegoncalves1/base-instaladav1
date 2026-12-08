import type { Knex } from 'knex';
import { canonicalizeCatalog, compareText } from './catalog-io';
import { normalizeMysqlExpression, parseNonNullWhen } from './expressions';
import {
  CATALOG_FORMAT_VERSION,
  CatalogCheck,
  CatalogColumn,
  CatalogForeignKey,
  CatalogIndex,
  CatalogTable,
  ColumnDefault,
  EXCLUDED_TABLES,
  PortableType,
  ReferentialAction,
  SchemaCatalog,
} from './types';

/**
 * Introspecção SOMENTE LEITURA do MySQL atual.
 * Executa apenas SELECT em information_schema, em knex_migrations e
 * SELECT VERSION(). Não grava nada no banco.
 */

export interface IntrospectOptions {
  /** Nome do banco (schema) a ler. */
  database: string;
  /** Texto gravado em meta.generatedBy. */
  generatedBy?: string;
  /** Data fixa (testes). */
  now?: Date;
}

export interface IntrospectResult {
  catalog: SchemaCatalog;
  warnings: string[];
}

type Row = Record<string, unknown>;

async function select(db: Knex, sql: string, bindings: readonly unknown[] = []): Promise<Row[]> {
  const result = await db.raw(sql, bindings as Knex.RawBinding[]);
  // mysql2 devolve [rows, fields]
  const rows = Array.isArray(result) ? result[0] : result;
  return Array.isArray(rows) ? (rows as Row[]) : [];
}

const str = (value: unknown): string => (value === null || value === undefined ? '' : String(value));
const num = (value: unknown): number | undefined =>
  value === null || value === undefined || value === '' ? undefined : Number(value);

/** Lê os valores de enum('a','b') / set('a','b') a partir do COLUMN_TYPE. */
export function parseEnumValues(columnType: string): string[] {
  const start = columnType.indexOf('(');
  const end = columnType.lastIndexOf(')');
  if (start < 0 || end < start) return [];
  const body = columnType.slice(start + 1, end);
  const values: string[] = [];
  let i = 0;
  while (i < body.length) {
    if (body[i] !== "'") {
      i += 1;
      continue;
    }
    let j = i + 1;
    let value = '';
    while (j < body.length) {
      if (body[j] === '\\' && j + 1 < body.length) {
        value += body[j + 1];
        j += 2;
        continue;
      }
      if (body[j] === "'") {
        if (body[j + 1] === "'") {
          value += "'";
          j += 2;
          continue;
        }
        break;
      }
      value += body[j];
      j += 1;
    }
    values.push(value);
    i = j + 1;
  }
  return values;
}

export interface MysqlColumnRow {
  dataType: string;
  columnType: string;
  charLength?: number;
  numericPrecision?: number;
  numericScale?: number;
  datetimePrecision?: number;
}

/** Converte o tipo MySQL para o tipo portável do catálogo. */
export function mysqlTypeToPortable(row: MysqlColumnRow): Pick<
  CatalogColumn,
  'type' | 'length' | 'precision' | 'scale' | 'values' | 'unsigned'
> {
  const dataType = row.dataType.toLowerCase();
  const columnType = row.columnType.toLowerCase();
  const unsigned = /\bunsigned\b/.test(columnType);
  const paren = /\(\s*(\d+)\s*(?:,\s*(\d+)\s*)?\)/.exec(columnType);
  const simple = (type: PortableType) => ({ type, unsigned });
  switch (dataType) {
    case 'tinyint':
      return columnType.startsWith('tinyint(1)') ? simple('boolean') : simple('tinyint');
    case 'bool':
    case 'boolean':
      return simple('boolean');
    case 'smallint':
      return simple('smallint');
    case 'mediumint':
      return simple('mediumint');
    case 'int':
    case 'integer':
      return simple('integer');
    case 'bigint':
      return simple('bigint');
    case 'decimal':
    case 'numeric':
      return { type: 'decimal', precision: row.numericPrecision ?? 10, scale: row.numericScale ?? 0, unsigned };
    case 'float':
    case 'double':
    case 'real': {
      const type: PortableType = dataType === 'float' ? 'float' : 'double';
      if (paren && paren[2] !== undefined) {
        return { type, precision: Number(paren[1]), scale: Number(paren[2]), unsigned };
      }
      return { type, unsigned };
    }
    case 'bit':
      return { type: 'bit', length: row.numericPrecision ?? (paren ? Number(paren[1]) : 1), unsigned: false };
    case 'char':
      if (row.charLength === 36) return { type: 'uuid', unsigned: false };
      return { type: 'char', length: row.charLength ?? 1, unsigned: false };
    case 'varchar':
      return { type: 'string', length: row.charLength ?? 255, unsigned: false };
    case 'tinytext':
    case 'text':
    case 'mediumtext':
    case 'longtext':
    case 'json':
    case 'date':
    case 'year':
    case 'tinyblob':
    case 'blob':
    case 'mediumblob':
    case 'longblob':
      return { type: dataType as PortableType, unsigned: false };
    case 'enum':
    case 'set':
      return { type: dataType as PortableType, values: parseEnumValues(row.columnType), unsigned: false };
    case 'datetime':
    case 'timestamp':
    case 'time':
      return { type: dataType as PortableType, precision: row.datetimePrecision ?? 0, unsigned: false };
    case 'binary':
    case 'varbinary':
      return {
        type: dataType as PortableType,
        length: row.charLength ?? (paren ? Number(paren[1]) : 1),
        unsigned: false,
      };
    default:
      return { type: 'unknown', unsigned };
  }
}

const NUMERIC_TYPES = new Set<PortableType>([
  'tinyint',
  'smallint',
  'mediumint',
  'integer',
  'bigint',
  'decimal',
  'float',
  'double',
  'year',
]);

/**
 * Interpreta COLUMN_DEFAULT + EXTRA (MySQL 8; com suporte básico ao formato
 * do MariaDB, que devolve literais entre aspas e `current_timestamp()`).
 */
export function parseMysqlDefault(
  rawDefault: string | null,
  extra: string,
  type: PortableType,
  isMariaDb = false,
): ColumnDefault | null {
  if (rawDefault === null || rawDefault === undefined) return null;
  let value = String(rawDefault);
  let isExpression = /DEFAULT_GENERATED/i.test(extra);

  if (isMariaDb) {
    if (value.toUpperCase() === 'NULL') return null;
    if (value.startsWith("'") && value.endsWith("'") && value.length >= 2) {
      value = value.slice(1, -1).replace(/''/g, "'").replace(/\\\\/g, '\\');
    } else if (!/^-?\d+(\.\d+)?$/.test(value)) {
      isExpression = true;
    }
  }

  const tsMatch = /^(current_timestamp|now|localtimestamp|localtime)(\s*\(\s*\d*\s*\))?$/i.exec(value.trim());
  if (tsMatch && (isExpression || ['datetime', 'timestamp'].includes(type))) {
    return { kind: 'currentTimestamp' };
  }
  if (isExpression) {
    let expression = normalizeMysqlExpression(value);
    if (expression.startsWith('(') && expression.endsWith(')')) expression = expression.slice(1, -1).trim();
    return { kind: 'expression', value: expression };
  }
  if (type === 'boolean') return { kind: 'boolean', value: value !== '0' && value.toLowerCase() !== 'false' };
  if (type === 'bit') return { kind: 'expression', value };
  if (NUMERIC_TYPES.has(type)) return { kind: 'number', value };
  return { kind: 'string', value };
}

function normalizeRule(rule: unknown): ReferentialAction {
  const value = str(rule).toUpperCase().replace(/\s+/g, ' ').trim();
  if (value === 'CASCADE' || value === 'SET NULL' || value === 'SET DEFAULT' || value === 'RESTRICT') return value;
  return 'NO ACTION';
}

/** Lê o banco MySQL e monta o catálogo canônico. */
export async function introspectMySql(db: Knex, options: IntrospectOptions): Promise<IntrospectResult> {
  const warnings: string[] = [];
  const schema = options.database;
  const excluded = new Set(EXCLUDED_TABLES);

  const [versionRow] = await select(db, 'SELECT VERSION() AS version');
  const serverVersion = str(versionRow?.version);
  const isMariaDb = /mariadb/i.test(serverVersion);

  const [schemaRow] = await select(
    db,
    `SELECT DEFAULT_CHARACTER_SET_NAME AS charset, DEFAULT_COLLATION_NAME AS collation
       FROM information_schema.SCHEMATA WHERE SCHEMA_NAME = ?`,
    [schema],
  );
  if (!schemaRow) throw new Error(`Banco "${schema}" não encontrado no servidor.`);

  const tableRows = await select(
    db,
    `SELECT TABLE_NAME AS table_name, TABLE_TYPE AS table_type, ENGINE AS engine,
            TABLE_COLLATION AS collation, TABLE_COMMENT AS comment
       FROM information_schema.TABLES
      WHERE TABLE_SCHEMA = ?
      ORDER BY TABLE_NAME`,
    [schema],
  );
  const views = tableRows.filter((r) => str(r.table_type) !== 'BASE TABLE').map((r) => str(r.table_name));
  if (views.length > 0) {
    warnings.push(`Views não são versionadas no catálogo (recriar à mão): ${views.join(', ')}`);
  }

  const tables = new Map<string, CatalogTable>();
  for (const row of tableRows) {
    const name = str(row.table_name);
    if (str(row.table_type) !== 'BASE TABLE' || excluded.has(name)) continue;
    tables.set(name, {
      name,
      comment: str(row.comment) || null,
      primaryKey: null,
      columns: [],
      indexes: [],
      foreignKeys: [],
      checks: [],
      mysql: { engine: str(row.engine) || null, collation: str(row.collation) || null },
    });
  }

  const columnRows = await select(
    db,
    `SELECT TABLE_NAME AS table_name, COLUMN_NAME AS column_name, ORDINAL_POSITION AS ordinal,
            COLUMN_DEFAULT AS column_default, IS_NULLABLE AS is_nullable, DATA_TYPE AS data_type,
            COLUMN_TYPE AS column_type, CHARACTER_MAXIMUM_LENGTH AS char_length,
            NUMERIC_PRECISION AS numeric_precision, NUMERIC_SCALE AS numeric_scale,
            DATETIME_PRECISION AS datetime_precision, COLLATION_NAME AS collation, EXTRA AS extra,
            COLUMN_COMMENT AS comment, GENERATION_EXPRESSION AS generation_expression
       FROM information_schema.COLUMNS
      WHERE TABLE_SCHEMA = ?
      ORDER BY TABLE_NAME, ORDINAL_POSITION`,
    [schema],
  );
  for (const row of columnRows) {
    const table = tables.get(str(row.table_name));
    if (!table) continue;
    const extra = str(row.extra);
    const portable = mysqlTypeToPortable({
      dataType: str(row.data_type),
      columnType: str(row.column_type),
      charLength: num(row.char_length),
      numericPrecision: num(row.numeric_precision),
      numericScale: num(row.numeric_scale),
      datetimePrecision: num(row.datetime_precision),
    });
    if (portable.type === 'unknown') {
      warnings.push(`${table.name}.${str(row.column_name)}: tipo "${str(row.column_type)}" sem mapeamento portável.`);
    }
    if (/zerofill/i.test(str(row.column_type))) {
      warnings.push(`${table.name}.${str(row.column_name)}: ZEROFILL não é portável (ignorado fora do MySQL).`);
    }
    const tableCollation = table.mysql?.collation ?? null;
    if (row.collation && tableCollation && str(row.collation) !== tableCollation) {
      warnings.push(
        `${table.name}.${str(row.column_name)}: collation própria (${str(row.collation)}) diferente da tabela; não versionada.`,
      );
    }
    const column: CatalogColumn = {
      name: str(row.column_name),
      ...portable,
      nullable: str(row.is_nullable).toUpperCase() === 'YES',
      default: null,
      autoIncrement: /auto_increment/i.test(extra),
      comment: str(row.comment) || null,
      nativeType: str(row.column_type),
    };
    const generationExpression = str(row.generation_expression);
    if (/\b(STORED|VIRTUAL) GENERATED\b/i.test(extra) && generationExpression) {
      const expression = normalizeMysqlExpression(generationExpression);
      const parsed = parseNonNullWhen(expression);
      column.generated = { stored: /STORED/i.test(extra), expression, ...(parsed ?? {}) };
    } else {
      column.default = parseMysqlDefault(
        row.column_default === null || row.column_default === undefined ? null : str(row.column_default),
        extra,
        portable.type,
        isMariaDb,
      );
    }
    if (/on update current_timestamp/i.test(extra)) column.onUpdate = 'currentTimestamp';
    table.columns.push(column);
  }

  let statRows: Row[];
  const statSql = (withExpression: boolean) => `
    SELECT TABLE_NAME AS table_name, INDEX_NAME AS index_name, NON_UNIQUE AS non_unique,
           SEQ_IN_INDEX AS seq, COLUMN_NAME AS column_name, SUB_PART AS sub_part,
           INDEX_TYPE AS index_type, COLLATION AS collation
           ${withExpression ? ', EXPRESSION AS expression' : ''}
      FROM information_schema.STATISTICS
     WHERE TABLE_SCHEMA = ?
     ORDER BY TABLE_NAME, INDEX_NAME, SEQ_IN_INDEX`;
  try {
    statRows = await select(db, statSql(true), [schema]);
  } catch {
    statRows = await select(db, statSql(false), [schema]); // MySQL < 8.0.13 / MariaDB
  }
  const indexMap = new Map<string, { table: CatalogTable; index: CatalogIndex; isPrimary: boolean }>();
  for (const row of statRows) {
    const table = tables.get(str(row.table_name));
    if (!table) continue;
    const indexName = str(row.index_name);
    const key = `${table.name}\u0000${indexName}`;
    let entry = indexMap.get(key);
    if (!entry) {
      const indexType = str(row.index_type).toUpperCase();
      const index: CatalogIndex = { name: indexName, unique: Number(row.non_unique) === 0, columns: [] };
      if (indexType === 'FULLTEXT') index.type = 'fulltext';
      if (indexType === 'SPATIAL') index.type = 'spatial';
      entry = { table, index, isPrimary: indexName === 'PRIMARY' };
      indexMap.set(key, entry);
    }
    const expression = row.expression ? normalizeMysqlExpression(str(row.expression)) : '';
    const columnName = row.column_name ? str(row.column_name) : `(${expression})`;
    entry.index.columns.push(columnName);
    const subPart = num(row.sub_part);
    if (subPart !== undefined) {
      entry.index.prefixLengths = { ...(entry.index.prefixLengths ?? {}), [columnName]: subPart };
    }
    if (str(row.collation).toUpperCase() === 'D') {
      entry.index.descending = [...(entry.index.descending ?? []), columnName];
    }
  }
  for (const { table, index, isPrimary } of indexMap.values()) {
    if (isPrimary) table.primaryKey = index.columns;
    else table.indexes.push(index);
  }

  const fkRows = await select(
    db,
    `SELECT k.TABLE_NAME AS table_name, k.CONSTRAINT_NAME AS constraint_name, k.COLUMN_NAME AS column_name,
            k.ORDINAL_POSITION AS ordinal, k.REFERENCED_TABLE_NAME AS referenced_table,
            k.REFERENCED_COLUMN_NAME AS referenced_column, r.DELETE_RULE AS delete_rule,
            r.UPDATE_RULE AS update_rule
       FROM information_schema.KEY_COLUMN_USAGE k
       JOIN information_schema.REFERENTIAL_CONSTRAINTS r
         ON r.CONSTRAINT_SCHEMA = k.CONSTRAINT_SCHEMA
        AND r.CONSTRAINT_NAME = k.CONSTRAINT_NAME
        AND r.TABLE_NAME = k.TABLE_NAME
      WHERE k.TABLE_SCHEMA = ? AND k.REFERENCED_TABLE_NAME IS NOT NULL
      ORDER BY k.TABLE_NAME, k.CONSTRAINT_NAME, k.ORDINAL_POSITION`,
    [schema],
  );
  const fkMap = new Map<string, { table: CatalogTable; fk: CatalogForeignKey }>();
  for (const row of fkRows) {
    const table = tables.get(str(row.table_name));
    if (!table) continue;
    const key = `${table.name}\u0000${str(row.constraint_name)}`;
    let entry = fkMap.get(key);
    if (!entry) {
      entry = {
        table,
        fk: {
          name: str(row.constraint_name),
          columns: [],
          referencedTable: str(row.referenced_table),
          referencedColumns: [],
          onDelete: normalizeRule(row.delete_rule),
          onUpdate: normalizeRule(row.update_rule),
        },
      };
      fkMap.set(key, entry);
    }
    entry.fk.columns.push(str(row.column_name));
    entry.fk.referencedColumns.push(str(row.referenced_column));
  }
  for (const { table, fk } of fkMap.values()) {
    if (!tables.has(fk.referencedTable)) {
      warnings.push(`${table.name}.${fk.name}: referencia tabela fora do catálogo (${fk.referencedTable}).`);
    }
    table.foreignKeys.push(fk);
  }

  try {
    const checkRows = await select(
      db,
      `SELECT tc.TABLE_NAME AS table_name, cc.CONSTRAINT_NAME AS constraint_name,
              cc.CHECK_CLAUSE AS check_clause, tc.ENFORCED AS enforced
         FROM information_schema.TABLE_CONSTRAINTS tc
         JOIN information_schema.CHECK_CONSTRAINTS cc
           ON cc.CONSTRAINT_SCHEMA = tc.CONSTRAINT_SCHEMA
          AND cc.CONSTRAINT_NAME = tc.CONSTRAINT_NAME
        WHERE tc.TABLE_SCHEMA = ? AND tc.CONSTRAINT_TYPE = 'CHECK'
        ORDER BY tc.TABLE_NAME, cc.CONSTRAINT_NAME`,
      [schema],
    );
    for (const row of checkRows) {
      const table = tables.get(str(row.table_name));
      if (!table) continue;
      const check: CatalogCheck = {
        name: str(row.constraint_name),
        expression: normalizeMysqlExpression(str(row.check_clause)),
      };
      if (str(row.enforced).toUpperCase() === 'NO') check.enforced = false;
      table.checks.push(check);
    }
  } catch (error) {
    warnings.push(`CHECK constraints não lidas (${(error as Error).message}).`);
  }

  let migrations: string[] = [];
  try {
    const rows = await select(db, 'SELECT name FROM knex_migrations ORDER BY name');
    migrations = rows.map((row) => str(row.name)).sort(compareText);
  } catch {
    warnings.push('Tabela knex_migrations não encontrada: lista de migrations ficará vazia.');
  }

  for (const table of tables.values()) {
    if (!table.primaryKey) warnings.push(`${table.name}: tabela sem PRIMARY KEY.`);
  }

  const catalog = canonicalizeCatalog({
    formatVersion: CATALOG_FORMAT_VERSION,
    meta: {
      generatedAt: (options.now ?? new Date()).toISOString(),
      generatedBy: options.generatedBy ?? 'npm run db:schema:snapshot',
      source: {
        client: 'mysql',
        serverVersion,
        database: schema,
        charset: str(schemaRow.charset) || null,
        collation: str(schemaRow.collation) || null,
      },
    },
    summary: { tables: 0, columns: 0, foreignKeys: 0, indexes: 0, uniqueIndexes: 0, checks: 0, migrations: 0 },
    migrations,
    tables: [...tables.values()],
  });

  return { catalog, warnings };
}
