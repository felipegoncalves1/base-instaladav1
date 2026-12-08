import type { CatalogColumn, CatalogIndex, CatalogTable, ColumnDefault, SchemaCatalog } from '../types';
import { DdlScript, DdlStatement, findTable, foreignKeyWarnings, sortTablesTopologically } from './common';

/**
 * Gerador de DDL para MySQL 8 (recria o banco atual).
 * Diferença de ordem em relação aos outros dialetos: os índices vão DENTRO do
 * CREATE TABLE (como no SHOW CREATE TABLE) e, portanto, antes das FKs. Se o
 * índice fosse criado depois, o MySQL já teria criado automaticamente um
 * índice com o nome da FK e o CREATE INDEX falharia com "Duplicate key name".
 */

export const quoteMysqlIdent = (name: string): string => `\`${name.replace(/`/g, '``')}\``;
export const quoteMysqlString = (value: string): string =>
  `'${value.replace(/\\/g, '\\\\').replace(/'/g, "''")}'`;

/** Tipo MySQL a partir do tipo portável. Deve reproduzir `nativeType`. */
export function mysqlColumnType(col: CatalogColumn): string {
  const unsigned = col.unsigned ? ' unsigned' : '';
  const fsp = (base: string) => (col.precision ? `${base}(${col.precision})` : base);
  switch (col.type) {
    case 'boolean':
      return `tinyint(1)${unsigned}`;
    case 'tinyint':
    case 'smallint':
    case 'mediumint':
    case 'bigint':
      return `${col.type}${unsigned}`;
    case 'integer':
      return `int${unsigned}`;
    case 'decimal':
      return `decimal(${col.precision ?? 10},${col.scale ?? 0})${unsigned}`;
    case 'float':
    case 'double':
      return col.precision !== undefined
        ? `${col.type}(${col.precision},${col.scale ?? 0})${unsigned}`
        : `${col.type}${unsigned}`;
    case 'bit':
      return `bit(${col.length ?? 1})`;
    case 'char':
      return `char(${col.length ?? 1})`;
    case 'string':
      return `varchar(${col.length ?? 255})`;
    case 'uuid':
      return 'char(36)';
    case 'enum':
    case 'set':
      return `${col.type}(${(col.values ?? []).map(quoteMysqlString).join(',')})`;
    case 'datetime':
    case 'timestamp':
    case 'time':
      return fsp(col.type);
    case 'binary':
    case 'varbinary':
      return `${col.type}(${col.length ?? 1})`;
    case 'unknown':
      return col.nativeType;
    default:
      return col.type; // tinytext, text, mediumtext, longtext, json, date, year, *blob
  }
}

function mysqlDefault(col: CatalogColumn, value: ColumnDefault): string {
  switch (value.kind) {
    case 'string':
      return quoteMysqlString(value.value);
    case 'number':
      return value.value;
    case 'boolean':
      return value.value ? '1' : '0';
    case 'currentTimestamp':
      return col.precision ? `CURRENT_TIMESTAMP(${col.precision})` : 'CURRENT_TIMESTAMP';
    case 'expression':
      return `(${value.value})`;
    default:
      return 'NULL';
  }
}

function columnDefinition(col: CatalogColumn): string {
  const parts = [`${quoteMysqlIdent(col.name)} ${mysqlColumnType(col)}`];
  if (col.generated) {
    parts.push(`GENERATED ALWAYS AS (${col.generated.expression}) ${col.generated.stored ? 'STORED' : 'VIRTUAL'}`);
    if (!col.nullable) parts.push('NOT NULL');
  } else {
    parts.push(col.nullable ? 'NULL' : 'NOT NULL');
    if (col.default) parts.push(`DEFAULT ${mysqlDefault(col, col.default)}`);
    if (col.autoIncrement) parts.push('AUTO_INCREMENT');
    if (col.onUpdate === 'currentTimestamp') {
      parts.push(col.precision ? `ON UPDATE CURRENT_TIMESTAMP(${col.precision})` : 'ON UPDATE CURRENT_TIMESTAMP');
    }
  }
  if (col.comment) parts.push(`COMMENT ${quoteMysqlString(col.comment)}`);
  return parts.join(' ');
}

function indexColumns(idx: CatalogIndex): string {
  return idx.columns
    .map((column) => {
      if (column.startsWith('(')) return column; // parte funcional
      const prefix = idx.prefixLengths?.[column];
      const desc = idx.descending?.includes(column) ? ' DESC' : '';
      return `${quoteMysqlIdent(column)}${prefix ? `(${prefix})` : ''}${desc}`;
    })
    .join(', ');
}

function indexDefinition(idx: CatalogIndex): string {
  const kind = idx.type === 'fulltext' ? 'FULLTEXT KEY' : idx.type === 'spatial' ? 'SPATIAL KEY' : idx.unique ? 'UNIQUE KEY' : 'KEY';
  return `${kind} ${quoteMysqlIdent(idx.name)} (${indexColumns(idx)})`;
}

function createTable(table: CatalogTable): string {
  const lines: string[] = table.columns.map(columnDefinition);
  if (table.primaryKey) lines.push(`PRIMARY KEY (${table.primaryKey.map(quoteMysqlIdent).join(', ')})`);
  for (const idx of table.indexes) lines.push(indexDefinition(idx));
  for (const check of table.checks) {
    lines.push(
      `CONSTRAINT ${quoteMysqlIdent(check.name)} CHECK (${check.expression})${check.enforced === false ? ' NOT ENFORCED' : ''}`,
    );
  }
  const collation = table.mysql?.collation ?? null;
  const charset = collation ? collation.split('_')[0] : null;
  const options = [`ENGINE=${table.mysql?.engine ?? 'InnoDB'}`];
  if (charset) options.push(`DEFAULT CHARSET=${charset}`);
  if (collation) options.push(`COLLATE=${collation}`);
  if (table.comment) options.push(`COMMENT=${quoteMysqlString(table.comment)}`);
  return `CREATE TABLE ${quoteMysqlIdent(table.name)} (\n  ${lines.join(',\n  ')}\n) ${options.join(' ')}`;
}

export function generateMysql(catalog: SchemaCatalog): DdlScript {
  const { order, cycles } = sortTablesTopologically(catalog.tables);
  const warnings: string[] = [...foreignKeyWarnings(catalog.tables)];
  if (cycles.length > 0) warnings.push(`Ciclo de FKs entre tabelas: ${cycles.join(', ')} (FKs sao criadas no fim, sem impacto).`);
  const statements: DdlStatement[] = [{ section: 'preamble', sql: 'SET NAMES utf8mb4', fileOnly: true }];

  for (const name of order) {
    const table = findTable(catalog, name)!;
    statements.push({ section: 'tables', sql: createTable(table), table: name });
  }
  for (const name of order) {
    const table = findTable(catalog, name)!;
    for (const fk of table.foreignKeys) {
      statements.push({
        section: 'foreignKeys',
        table: name,
        sql:
          `ALTER TABLE ${quoteMysqlIdent(name)} ADD CONSTRAINT ${quoteMysqlIdent(fk.name)} ` +
          `FOREIGN KEY (${fk.columns.map(quoteMysqlIdent).join(', ')}) ` +
          `REFERENCES ${quoteMysqlIdent(fk.referencedTable)} (${fk.referencedColumns.map(quoteMysqlIdent).join(', ')}) ` +
          `ON DELETE ${fk.onDelete} ON UPDATE ${fk.onUpdate}`,
      });
    }
  }
  return { dialect: 'mysql', statements, warnings, tableOrder: order };
}
