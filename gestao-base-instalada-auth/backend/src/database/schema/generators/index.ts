import fs from 'fs';
import path from 'path';
import { canonicalizeCatalog, normalizeNewlines, writeIfChanged } from '../catalog-io';
import { GENERATED_DIR } from '../paths';
import type { SchemaCatalog } from '../types';
import { DdlScript, DIALECTS, Dialect, lastMigration, renderScriptFile } from './common';
import { generateMssql } from './mssql';
import { generateMysql } from './mysql';
import { generatePostgres } from './postgres';

export * from './common';
export { generateMssql, mssqlColumnType } from './mssql';
export { generateMysql, mysqlColumnType } from './mysql';
export { generatePostgres, postgresColumnType } from './postgres';

const DIALECT_TITLES: Record<Dialect, string> = {
  mysql: 'MySQL 8',
  mssql: 'SQL Server 2016+ (T-SQL)',
  postgres: 'PostgreSQL 12+',
};

/** Gera o DDL do dialeto (o catálogo é canonicalizado antes: ordem estável). */
export function generateDdl(input: SchemaCatalog, dialect: Dialect): DdlScript {
  const catalog = canonicalizeCatalog(input);
  switch (dialect) {
    case 'mysql':
      return generateMysql(catalog);
    case 'mssql':
      return generateMssql(catalog);
    case 'postgres':
      return generatePostgres(catalog);
    default:
      throw new Error(`Dialeto desconhecido: ${String(dialect)}`);
  }
}

function dialectHeader(catalog: SchemaCatalog, dialect: Dialect): string[] {
  const s = catalog.summary;
  const db = catalog.meta.source.database;
  const lines = [
    `Estrutura do banco "${db}" para ${DIALECT_TITLES[dialect]}`,
    'GERADO AUTOMATICAMENTE a partir de backend/src/database/schema/catalog.json.',
    'NAO EDITE A MAO: rode `npm run db:schema:snapshot` (le o banco) ou `npm run db:schema:ddl`.',
    `Tabelas: ${s.tables} | Colunas: ${s.columns} | FKs: ${s.foreignKeys} | Indices: ${s.indexes} (${s.uniqueIndexes} unicos) | CHECKs: ${s.checks}`,
    `Migrations no catalogo: ${s.migrations} (ultima: ${lastMigration(catalog)})`,
    '',
  ];
  if (dialect === 'mssql') {
    lines.push(
      'Criar o banco VAZIO antes (collation recomendada, case/accent-insensitive como o MySQL):',
      '  CREATE DATABASE [base_instalada] COLLATE Latin1_General_CI_AI;',
      'Executar: sqlcmd -S <servidor> -d <banco> -I -b -f 65001 -i mssql.sql  (ou abrir no SSMS)',
      'O script roda numa transacao unica (XACT_ABORT): ou cria tudo ou nada.',
      'Mapeamentos: unsigned removido (int unsigned -> int, bigint unsigned -> bigint, tinyint -> smallint);',
      '  tinyint(1) -> bit; datetime/timestamp -> datetime2; varchar -> nvarchar; text/json -> nvarchar(max);',
      '  blob -> varbinary(max); enum -> nvarchar + CHECK; AUTO_INCREMENT -> IDENTITY(1,1).',
      'UNIQUE com coluna anulavel -> indice unico FILTRADO (WHERE ... IS NOT NULL), mesma semantica do MySQL.',
      'Carga de dados com ids: SET IDENTITY_INSERT [dbo].[t] ON ... OFF; depois DBCC CHECKIDENT (\'dbo.t\', RESEED).',
    );
  } else if (dialect === 'postgres') {
    lines.push(
      'Executar: psql -v ON_ERROR_STOP=1 -d <banco> -f postgres.sql  (transacao unica)',
      'Mapeamentos: unsigned removido; tinyint -> smallint; datetime -> timestamp; timestamp -> timestamptz;',
      '  json -> jsonb; blob -> bytea; enum -> varchar + CHECK; AUTO_INCREMENT -> IDENTITY (BY DEFAULT).',
      'Carga de dados com ids: depois rode setval(pg_get_serial_sequence(\'"t"\', \'id\'), max(id)) em cada tabela.',
    );
  } else {
    lines.push(
      `Criar o banco antes: CREATE DATABASE \`${db}\` CHARACTER SET ${catalog.meta.source.charset ?? 'utf8mb4'} COLLATE ${catalog.meta.source.collation ?? 'utf8mb4_0900_ai_ci'};`,
      'Indices ficam dentro do CREATE TABLE (antes das FKs): o MySQL cria indice automatico com o nome',
      'da FK e um CREATE INDEX posterior com o mesmo nome falharia.',
    );
  }
  return lines;
}

/** Conteúdo exato do arquivo generated/<dialeto>.sql. */
export function renderDdlFile(input: SchemaCatalog, dialect: Dialect): string {
  const catalog = canonicalizeCatalog(input);
  return renderScriptFile(generateDdl(catalog, dialect), dialectHeader(catalog, dialect));
}

export function generatedDdlPath(dialect: Dialect, dir: string = GENERATED_DIR): string {
  return path.join(dir, `${dialect}.sql`);
}

/** Regrava generated/*.sql. Retorna os arquivos que mudaram. */
export function writeGeneratedDdl(catalog: SchemaCatalog, dir: string = GENERATED_DIR): string[] {
  fs.mkdirSync(dir, { recursive: true });
  const changed: string[] = [];
  for (const dialect of DIALECTS) {
    const file = generatedDdlPath(dialect, dir);
    if (writeIfChanged(file, renderDdlFile(catalog, dialect))) changed.push(file);
  }
  return changed;
}

/** Dialetos cujo arquivo gerado está ausente ou desatualizado em relação ao catálogo. */
export function staleGeneratedDdl(catalog: SchemaCatalog, dir: string = GENERATED_DIR): Dialect[] {
  return DIALECTS.filter((dialect) => {
    const file = generatedDdlPath(dialect, dir);
    if (!fs.existsSync(file)) return true;
    return normalizeNewlines(fs.readFileSync(file, 'utf8')) !== renderDdlFile(catalog, dialect);
  });
}
