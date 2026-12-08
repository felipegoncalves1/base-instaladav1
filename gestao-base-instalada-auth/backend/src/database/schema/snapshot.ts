/**
 * npm run db:schema:snapshot
 *
 * Lê o MySQL atual (SOMENTE LEITURA: information_schema + knex_migrations),
 * grava catalog.json e regenera generated/{mysql,mssql,postgres}.sql.
 * Se a estrutura não mudou, os arquivos não são tocados (generatedAt mantido).
 */
import fs from 'fs';
import path from 'path';
import { loadCatalog, sameCatalogContent, serializeCatalog, writeIfChanged } from './catalog-io';
import { createSourceKnex, describeConnectionError, readSourceDbConfig } from './connection';
import { DIALECTS, generateDdl, writeGeneratedDdl } from './generators';
import { introspectMySql } from './introspect';
import { BACKEND_DIR, CATALOG_PATH, migrationsMissingFromCatalog } from './paths';
import type { SchemaCatalog } from './types';

const rel = (file: string) => path.relative(BACKEND_DIR, file).replace(/\\/g, '/');

export async function runSnapshot(): Promise<number> {
  const config = readSourceDbConfig();
  const db = createSourceKnex(config);
  let catalog: SchemaCatalog;
  let warnings: string[];
  try {
    ({ catalog, warnings } = await introspectMySql(db, { database: config.database }));
  } catch (error) {
    console.error(describeConnectionError(error, config));
    return 2;
  } finally {
    await db.destroy();
  }

  if (fs.existsSync(CATALOG_PATH)) {
    try {
      const previous = loadCatalog(CATALOG_PATH);
      if (sameCatalogContent(previous, catalog)) {
        catalog = { ...catalog, meta: { ...catalog.meta, generatedAt: previous.meta.generatedAt } };
      }
    } catch (error) {
      console.warn(`catalog.json anterior ilegível (${(error as Error).message}); será sobrescrito.`);
    }
  }

  const wroteCatalog = writeIfChanged(CATALOG_PATH, serializeCatalog(catalog));
  const changedDdl = writeGeneratedDdl(catalog);
  const s = catalog.summary;

  console.log(`Banco lido: ${config.database} (MySQL ${catalog.meta.source.serverVersion})`);
  console.log(
    `Catálogo: ${s.tables} tabelas, ${s.columns} colunas, ${s.foreignKeys} FKs, ${s.indexes} índices (${s.uniqueIndexes} únicos), ${s.checks} CHECKs, ${s.migrations} migrations.`,
  );
  console.log(`${rel(CATALOG_PATH)}: ${wroteCatalog ? 'ATUALIZADO' : 'sem mudanças'}`);
  for (const dialect of DIALECTS) {
    const file = changedDdl.find((f) => f.endsWith(`${dialect}.sql`));
    const ddlWarnings = generateDdl(catalog, dialect).warnings.length;
    console.log(
      `generated/${dialect}.sql: ${file ? 'ATUALIZADO' : 'sem mudanças'}${ddlWarnings ? ` (${ddlWarnings} aviso(s) de portabilidade no cabeçalho)` : ''}`,
    );
  }
  for (const warning of warnings) console.warn(`AVISO: ${warning}`);

  const pending = migrationsMissingFromCatalog(catalog.migrations);
  if (pending.length > 0) {
    console.warn('\nATENÇÃO: migrations na pasta que NÃO estão aplicadas neste banco:');
    for (const file of pending) console.warn(`  - ${file}`);
    console.warn('Rode "npm run db:migrate" e depois "npm run db:schema:snapshot" (o teste schema-catalog reprova até lá).');
  }
  if (wroteCatalog || changedDdl.length > 0) {
    console.log('\nRevise e versione catalog.json e generated/*.sql junto com a migration.');
  }
  return 0;
}

if (require.main === module) {
  runSnapshot()
    .then((code) => {
      process.exitCode = code;
    })
    .catch((error) => {
      console.error(error instanceof Error ? error.message : error);
      process.exitCode = 2;
    });
}
