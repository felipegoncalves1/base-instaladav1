import { compareText } from '../catalog-io';
import { translateMysqlExpression } from '../expressions';
import type { CatalogColumn, CatalogIndex, CatalogTable, NonNullCondition, SchemaCatalog } from '../types';
import {
  DdlScript,
  DdlStatement,
  findTable,
  fkKey,
  foreignKeyWarnings,
  limitIdentifier,
  planSqlServerCascades,
  referencedColumnSets,
  sortTablesTopologically,
  sqlRule,
} from './common';

/**
 * Gerador de DDL para SQL Server (2016+).
 *
 * Decisões de mapeamento (ver README):
 * - unsigned não existe: int unsigned -> int, bigint unsigned -> bigint
 *   (mesma função dos dois lados de cada FK, então os tipos sempre batem);
 *   tinyint com sinal -> smallint (tinyint do SQL Server é 0..255);
 *   smallint unsigned -> int.
 * - AUTO_INCREMENT -> IDENTITY(1,1); boolean/tinyint(1) -> bit;
 *   datetime/timestamp(p) -> datetime2(p); varchar(n) -> nvarchar(n);
 *   text/longtext/json -> nvarchar(max) (json com CHECK ISJSON);
 *   blob -> varbinary(max); enum -> nvarchar(n) + CHECK IN (...); uuid -> uniqueidentifier.
 * - DEFAULT CURRENT_TIMESTAMP -> SYSDATETIME(); ON UPDATE CURRENT_TIMESTAMP
 *   não existe (comentário no script; a aplicação/EF deve preencher).
 * - UNIQUE com coluna anulável -> índice único FILTRADO (WHERE col IS NOT NULL),
 *   preservando a semântica do MySQL (vários NULL permitidos). Colunas geradas
 *   do tipo CASE WHEN ... THEN 1 ELSE NULL END são trocadas pelo filtro
 *   equivalente (SQL Server não aceita coluna computada no filtro).
 * - Cascatas que o SQL Server recusa (ciclos / múltiplos caminhos) viram
 *   NO ACTION com aviso; RESTRICT vira NO ACTION.
 */

export const MSSQL_SCHEMA = 'dbo';
const MAX_IDENT = 128;

export const quoteMssqlIdent = (name: string): string => `[${name.replace(/]/g, ']]')}]`;
export const quoteMssqlString = (value: string): string => `N'${value.replace(/'/g, "''")}'`;
const qualified = (table: string) => `${quoteMssqlIdent(MSSQL_SCHEMA)}.${quoteMssqlIdent(table)}`;

export interface MssqlOptions {
  /** Adiciona CHECK (ISJSON(col) = 1) nas colunas json. Padrão: true. */
  jsonCheck?: boolean;
}

/** Tipo SQL Server para a coluna. */
export function mssqlColumnType(col: CatalogColumn): string {
  switch (col.type) {
    case 'boolean':
      return 'bit';
    case 'tinyint':
      return col.unsigned ? 'tinyint' : 'smallint';
    case 'smallint':
      return col.unsigned ? 'int' : 'smallint';
    case 'mediumint':
    case 'integer':
      return 'int';
    case 'bigint':
      return 'bigint';
    case 'decimal':
      return `decimal(${Math.min(col.precision ?? 18, 38)},${Math.min(col.scale ?? 0, 38)})`;
    case 'float':
      return 'real';
    case 'double':
      return 'float';
    case 'bit':
      return (col.length ?? 1) === 1 ? 'bit' : `binary(${Math.ceil((col.length ?? 1) / 8)})`;
    case 'char':
      return (col.length ?? 1) <= 4000 ? `nchar(${col.length ?? 1})` : 'nvarchar(max)';
    case 'string':
      return (col.length ?? 255) <= 4000 ? `nvarchar(${col.length ?? 255})` : 'nvarchar(max)';
    case 'uuid':
      return 'uniqueidentifier';
    case 'enum':
      return `nvarchar(${Math.max(1, ...(col.values ?? []).map((v) => v.length))})`;
    case 'set': {
      const total = (col.values ?? []).reduce((sum, v) => sum + v.length + 1, 0);
      return total <= 4000 ? `nvarchar(${Math.max(1, total)})` : 'nvarchar(max)';
    }
    case 'date':
      return 'date';
    case 'datetime':
    case 'timestamp':
      return `datetime2(${col.precision ?? 0})`;
    case 'time':
      return `time(${col.precision ?? 0})`;
    case 'year':
      return 'smallint';
    case 'binary':
      return `binary(${col.length ?? 1})`;
    case 'varbinary':
      return (col.length ?? 1) <= 8000 ? `varbinary(${col.length ?? 1})` : 'varbinary(max)';
    case 'tinyblob':
      return 'varbinary(255)';
    case 'blob':
    case 'mediumblob':
    case 'longblob':
      return 'varbinary(max)';
    case 'tinytext':
    case 'text':
    case 'mediumtext':
    case 'longtext':
    case 'json':
    case 'unknown':
    default:
      return 'nvarchar(max)';
  }
}

/** Bytes aproximados que a coluna ocupa numa chave de índice. */
function keyBytes(mssqlType: string): number {
  const m = /^(\w+)(?:\((\d+|max)(?:,\d+)?\))?$/.exec(mssqlType);
  if (!m) return 8;
  const [, base, size] = m;
  const n = size && size !== 'max' ? Number(size) : 0;
  switch (base) {
    case 'nvarchar':
    case 'nchar':
      return n * 2;
    case 'varbinary':
    case 'binary':
      return n;
    case 'bit':
    case 'tinyint':
      return 1;
    case 'smallint':
      return 2;
    case 'int':
    case 'real':
      return 4;
    case 'date':
      return 3;
    case 'time':
      return 5;
    case 'uniqueidentifier':
      return 16;
    case 'decimal':
      return 17;
    default:
      return 8;
  }
}

const isMaxType = (type: string) => /\(max\)$/.test(type);

function renderCondition(table: CatalogTable, cond: NonNullCondition): string {
  const ident = quoteMssqlIdent(cond.column);
  if (cond.op === 'isNull') return `${ident} IS NULL`;
  if (cond.op === 'isNotNull') return `${ident} IS NOT NULL`;
  const literal = typeof cond.value === 'number' ? String(cond.value) : quoteMssqlString(String(cond.value ?? ''));
  return `${ident} = ${literal}`;
}

/** Usa funções no estilo nome( — expressões assim precisam de revisão manual. */
function usesFunctions(expression: string): boolean {
  const withoutStrings = expression.replace(/'(?:[^']|'')*'/g, "''");
  return /\b(?!in\b|and\b|or\b|not\b|is\b|when\b|then\b|else\b|case\b)[a-z_][a-z0-9_]*\s*\(/i.test(withoutStrings);
}

export function generateMssql(catalog: SchemaCatalog, options: MssqlOptions = {}): DdlScript {
  const jsonCheck = options.jsonCheck !== false;
  const { order, cycles } = sortTablesTopologically(catalog.tables);
  const cascadePlan = planSqlServerCascades(catalog.tables);
  const refSets = referencedColumnSets(catalog.tables);
  const warnings: string[] = [...foreignKeyWarnings(catalog.tables)];
  if (cycles.length > 0) warnings.push(`Ciclo de FKs entre tabelas: ${cycles.join(', ')} (ordem alfabetica usada).`);

  const statements: DdlStatement[] = [
    ...[
      'SET ANSI_NULLS ON',
      'SET QUOTED_IDENTIFIER ON',
      'SET ANSI_PADDING ON',
      'SET ANSI_WARNINGS ON',
      'SET ARITHABORT ON',
      'SET CONCAT_NULL_YIELDS_NULL ON',
      'SET NUMERIC_ROUNDABORT OFF',
    ].map((sql): DdlStatement => ({ section: 'preamble', sql, fileOnly: true })),
    { section: 'preamble', sql: 'GO', fileOnly: true, terminator: '' },
    { section: 'preamble', sql: 'SET XACT_ABORT ON', fileOnly: true },
    { section: 'preamble', sql: 'BEGIN TRANSACTION', fileOnly: true },
  ];

  // ── Tabelas ───────────────────────────────────────────────────────────────
  for (const name of order) {
    const table = findTable(catalog, name)!;
    const entries: Array<{ text: string; comment?: string }> = [];

    for (const col of table.columns) {
      const type = mssqlColumnType(col);
      if (col.type === 'unknown') warnings.push(`${name}.${col.name}: tipo MySQL "${col.nativeType}" sem mapeamento; usado nvarchar(max).`);
      if (col.type === 'set') warnings.push(`${name}.${col.name}: SET do MySQL vira nvarchar sem CHECK.`);
      if (col.type === 'decimal' && (col.precision ?? 0) > 38) warnings.push(`${name}.${col.name}: decimal(${col.precision}) reduzido para 38 digitos.`);

      if (col.generated) {
        let expression: string;
        if (col.generated.nonNullWhen) {
          const value =
            typeof col.generated.value === 'number' ? String(col.generated.value) : quoteMssqlString(String(col.generated.value ?? ''));
          expression = `CASE WHEN ${col.generated.nonNullWhen.map((c) => renderCondition(table, c)).join(' AND ')} THEN CAST(${value} AS ${type}) ELSE NULL END`;
        } else {
          expression = translateMysqlExpression(col.generated.expression, quoteMssqlIdent, quoteMssqlString);
          warnings.push(`${name}.${col.name}: expressao da coluna gerada traduzida automaticamente; revisar.`);
        }
        let text = `${quoteMssqlIdent(col.name)} AS (${expression})`;
        if (col.generated.stored) text += col.nullable ? ' PERSISTED' : ' PERSISTED NOT NULL';
        entries.push({ text, comment: col.generated.stored ? undefined : 'VIRTUAL no MySQL: coluna computada nao persistida' });
        continue;
      }

      let text = `${quoteMssqlIdent(col.name)} ${type}`;
      if (col.autoIncrement) text += ' IDENTITY(1,1)';
      text += col.nullable ? ' NULL' : ' NOT NULL';
      let comment: string | undefined;
      if (col.default && !col.autoIncrement) {
        let value: string | null = null;
        switch (col.default.kind) {
          case 'string':
            value = quoteMssqlString(col.default.value);
            break;
          case 'number':
            value = col.default.value;
            break;
          case 'boolean':
            value = col.default.value ? '1' : '0';
            break;
          case 'currentTimestamp':
            value = col.type === 'date' ? 'CAST(SYSDATETIME() AS date)' : 'SYSDATETIME()';
            break;
          case 'expression': {
            const expr = col.default.value.toLowerCase().replace(/\s+/g, '');
            if (expr === 'uuid()') value = col.type === 'uuid' ? 'NEWID()' : 'LOWER(CONVERT(nvarchar(36), NEWID()))';
            else if (expr === 'curdate()' || expr === 'current_date' || expr === 'current_date()') value = 'CAST(SYSDATETIME() AS date)';
            else {
              warnings.push(`${name}.${col.name}: DEFAULT (${col.default.value}) do MySQL sem traducao; omitido.`);
              comment = `DEFAULT do MySQL omitido: (${col.default.value})`;
            }
            break;
          }
          default:
            break;
        }
        if (value !== null) {
          text += ` CONSTRAINT ${quoteMssqlIdent(limitIdentifier(`DF_${name}_${col.name}`, MAX_IDENT))} DEFAULT (${value})`;
        }
      }
      if (col.onUpdate === 'currentTimestamp') {
        comment = 'MySQL ON UPDATE CURRENT_TIMESTAMP: sem equivalente; a aplicacao/EF deve preencher';
        warnings.push(`${name}.${col.name}: ON UPDATE CURRENT_TIMESTAMP nao existe no SQL Server; preencher na aplicacao/EF.`);
      }
      entries.push({ text, comment });
    }

    if (table.primaryKey) {
      entries.push({
        text: `CONSTRAINT ${quoteMssqlIdent(limitIdentifier(`PK_${name}`, MAX_IDENT))} PRIMARY KEY CLUSTERED (${table.primaryKey.map(quoteMssqlIdent).join(', ')})`,
      });
    } else {
      warnings.push(`${name}: tabela sem PRIMARY KEY (EF Core exige chave).`);
    }
    for (const col of table.columns) {
      if (col.type === 'enum' && !col.generated) {
        entries.push({
          text: `CONSTRAINT ${quoteMssqlIdent(limitIdentifier(`CK_${name}_${col.name}`, MAX_IDENT))} CHECK (${quoteMssqlIdent(col.name)} IN (${(col.values ?? []).map(quoteMssqlString).join(', ')}))`,
        });
      }
      if (col.type === 'json' && jsonCheck && !col.generated) {
        entries.push({
          text: `CONSTRAINT ${quoteMssqlIdent(limitIdentifier(`CK_${name}_${col.name}_json`, MAX_IDENT))} CHECK (ISJSON(${quoteMssqlIdent(col.name)}) = 1)`,
        });
      }
    }
    for (const check of table.checks) {
      if (check.enforced === false) {
        warnings.push(`${name}.${check.name}: CHECK NOT ENFORCED no MySQL; omitido.`);
        continue;
      }
      if (usesFunctions(check.expression)) warnings.push(`${name}.${check.name}: CHECK usa funcao MySQL; revisar a traducao.`);
      entries.push({
        text: `CONSTRAINT ${quoteMssqlIdent(limitIdentifier(check.name, MAX_IDENT))} CHECK (${translateMysqlExpression(check.expression, quoteMssqlIdent, quoteMssqlString)})`,
      });
    }

    const body = entries
      .map((entry, index) => {
        const comma = index < entries.length - 1 ? ',' : '';
        return `    ${entry.text}${comma}${entry.comment ? ` -- ${entry.comment}` : ''}`;
      })
      .join('\n');
    statements.push({ section: 'tables', table: name, sql: `CREATE TABLE ${qualified(name)} (\n${body}\n)` });
  }

  // ── Chaves estrangeiras ──────────────────────────────────────────────────
  for (const name of order) {
    const table = findTable(catalog, name)!;
    for (const fk of table.foreignKeys) {
      const plan = cascadePlan.get(fkKey(name, fk.name))!;
      const notes: string[] = [];
      for (const d of plan.downgrades) {
        notes.push(
          `AVISO: ${sqlRule(d.rule)} ${d.from} do MySQL rebaixado para NO ACTION (${d.reason}).`,
          '       O SQL Server recusa ciclos/multiplos caminhos de cascata: a aplicacao deve tratar essa cascata.',
        );
        warnings.push(`FK ${name}.${fk.name}: ${sqlRule(d.rule)} ${d.from} rebaixado para NO ACTION (${d.reason}).`);
      }
      const parent = findTable(catalog, fk.referencedTable);
      fk.columns.forEach((column, i) => {
        const childCol = table.columns.find((c) => c.name === column);
        const parentCol = parent?.columns.find((c) => c.name === fk.referencedColumns[i]);
        if (childCol && parentCol && mssqlColumnType(childCol) !== mssqlColumnType(parentCol)) {
          warnings.push(
            `FK ${name}.${fk.name}: tipos diferentes (${column} ${mssqlColumnType(childCol)} x ${fk.referencedTable}.${parentCol.name} ${mssqlColumnType(parentCol)}).`,
          );
        }
      });
      statements.push({
        section: 'foreignKeys',
        table: name,
        notes,
        sql:
          `ALTER TABLE ${qualified(name)} ADD CONSTRAINT ${quoteMssqlIdent(limitIdentifier(fk.name, MAX_IDENT))} ` +
          `FOREIGN KEY (${fk.columns.map(quoteMssqlIdent).join(', ')}) ` +
          `REFERENCES ${qualified(fk.referencedTable)} (${fk.referencedColumns.map(quoteMssqlIdent).join(', ')}) ` +
          `ON DELETE ${plan.onDelete} ON UPDATE ${plan.onUpdate}`,
      });
    }
  }

  // ── Índices ──────────────────────────────────────────────────────────────
  for (const name of order) {
    const table = findTable(catalog, name)!;
    const colByName = new Map(table.columns.map((c) => [c.name, c]));
    for (const idx of table.indexes) {
      const statement = mssqlIndexStatement(table, idx, colByName, refSets.get(name), warnings);
      statements.push(statement);
    }
  }

  // ── Comentários (MS_Description, lido pelo EF Core scaffold) ─────────────
  for (const name of order) {
    const table = findTable(catalog, name)!;
    const base = `@name = N'MS_Description', @value = %VALUE%, @level0type = N'SCHEMA', @level0name = ${quoteMssqlString(MSSQL_SCHEMA)}, @level1type = N'TABLE', @level1name = ${quoteMssqlString(name)}`;
    if (table.comment) {
      statements.push({
        section: 'comments',
        table: name,
        sql: `EXEC sys.sp_addextendedproperty ${base.replace('%VALUE%', quoteMssqlString(table.comment))}`,
      });
    }
    for (const col of table.columns) {
      if (!col.comment) continue;
      statements.push({
        section: 'comments',
        table: name,
        sql: `EXEC sys.sp_addextendedproperty ${base.replace('%VALUE%', quoteMssqlString(col.comment))}, @level2type = N'COLUMN', @level2name = ${quoteMssqlString(col.name)}`,
      });
    }
  }

  statements.push({ section: 'epilogue', sql: 'COMMIT TRANSACTION', fileOnly: true });
  return { dialect: 'mssql', statements, warnings, tableOrder: order };
}

function mssqlIndexStatement(
  table: CatalogTable,
  idx: CatalogIndex,
  colByName: Map<string, CatalogColumn>,
  referencedSets: Set<string> | undefined,
  warnings: string[],
): DdlStatement {
  const name = table.name;
  const skip = (reason: string): DdlStatement => {
    warnings.push(`Indice ${name}.${idx.name} omitido: ${reason}.`);
    return { section: 'indexes', table: name, sql: '', notes: [`AVISO: indice ${idx.name} omitido: ${reason}.`] };
  };
  if (idx.type) return skip(`${idx.type.toUpperCase()} do MySQL nao tem equivalente direto`);
  if (idx.columns.some((c) => c.startsWith('('))) return skip('indice funcional (expressao) do MySQL');
  for (const column of idx.columns) {
    const col = colByName.get(column);
    if (!col) return skip(`coluna ${column} inexistente`);
    if (isMaxType(mssqlColumnType(col))) {
      return skip(`coluna ${column} vira ${mssqlColumnType(col)} e nao pode ser chave de indice`);
    }
  }

  const notes: string[] = [];
  let keyColumns = [...idx.columns];
  const filter: string[] = [];
  const addFilter = (term: string) => {
    if (!filter.includes(term)) filter.push(term);
  };

  if (idx.unique) {
    const nullable = idx.columns.filter((c) => colByName.get(c)!.nullable);
    const referenced = referencedSets?.has([...idx.columns].sort(compareText).join(',')) ?? false;
    if (nullable.length > 0 && referenced) {
      warnings.push(
        `Indice ${name}.${idx.name}: UNIQUE com coluna anulavel referenciado por FK; criado SEM filtro (SQL Server aceita um unico NULL).`,
      );
      notes.push('AVISO: referenciado por FK, nao pode ser filtrado; SQL Server aceita um unico NULL nesta chave.');
    } else if (nullable.length > 0) {
      for (const column of nullable) {
        const col = colByName.get(column)!;
        if (!col.generated) {
          addFilter(`${quoteMssqlIdent(column)} IS NOT NULL`);
          continue;
        }
        const conditions = col.generated.nonNullWhen;
        const condOnComputed = conditions?.some((c) => colByName.get(c.column)?.generated);
        if (!conditions || condOnComputed) {
          warnings.push(
            `Indice ${name}.${idx.name}: coluna gerada ${column} nao pode virar filtro; revisar unicidade com NULL.`,
          );
          notes.push(`AVISO: ${column} e coluna computada sem forma simples; unicidade com NULL difere do MySQL.`);
          continue;
        }
        for (const cond of conditions) addFilter(renderCondition(table, cond));
        if (keyColumns.length > 1) {
          keyColumns = keyColumns.filter((c) => c !== column);
          notes.push(`${column} (coluna gerada no MySQL) substituida pelo filtro equivalente.`);
        }
      }
    }
  }

  if (idx.prefixLengths) {
    const desc = Object.entries(idx.prefixLengths).map(([c, n]) => `${c}(${n})`).join(', ');
    notes.push(`MySQL usa prefixo ${desc}; aqui o indice cobre a coluna inteira.`);
    if (idx.unique) warnings.push(`Indice ${name}.${idx.name}: UNIQUE com prefixo no MySQL vira UNIQUE na coluna inteira.`);
  }
  const bytes = keyColumns.reduce((sum, c) => sum + keyBytes(mssqlColumnType(colByName.get(c)!)), 0);
  if (bytes > 1700) {
    notes.push(`AVISO: chave pode chegar a ${bytes} bytes (> 1700): valores muito longos falham no INSERT/UPDATE.`);
    warnings.push(`Indice ${name}.${idx.name}: chave de ate ${bytes} bytes excede 1700 do SQL Server.`);
  }

  const columnsSql = keyColumns
    .map((c) => `${quoteMssqlIdent(c)}${idx.descending?.includes(c) ? ' DESC' : ''}`)
    .join(', ');
  const where = filter.length > 0 ? ` WHERE ${filter.join(' AND ')}` : '';
  return {
    section: 'indexes',
    table: name,
    notes,
    sql: `CREATE ${idx.unique ? 'UNIQUE ' : ''}NONCLUSTERED INDEX ${quoteMssqlIdent(limitIdentifier(idx.name, MAX_IDENT))} ON ${qualified(name)} (${columnsSql})${where}`,
  };
}
