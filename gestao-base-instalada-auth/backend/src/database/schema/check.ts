/**
 * npm run db:schema:check
 *
 * Compara o banco atual (somente leitura) com catalog.json e lista as
 * divergências: tabela/coluna/índice/FK/CHECK a mais, a menos ou diferente,
 * migrations, migrations da pasta fora do catálogo e generated/*.sql
 * desatualizados. Sai com código 1 se houver divergência (2 = erro).
 */
import { loadCatalog } from './catalog-io';
import { createSourceKnex, describeConnectionError, readSourceDbConfig } from './connection';
import { diffCatalogs, formatDivergence } from './diff';
import { staleGeneratedDdl } from './generators';
import { introspectMySql } from './introspect';
import { migrationsMissingFromCatalog } from './paths';
import type { SchemaCatalog } from './types';

export async function runCheck(): Promise<number> {
  const catalogFile = loadCatalog();
  const config = readSourceDbConfig();
  const db = createSourceKnex(config);
  let live: SchemaCatalog;
  try {
    ({ catalog: live } = await introspectMySql(db, { database: config.database }));
  } catch (error) {
    console.error(describeConnectionError(error, config));
    return 2;
  } finally {
    await db.destroy();
  }

  const problems: string[] = diffCatalogs(catalogFile, live).map(formatDivergence);
  for (const file of migrationsMissingFromCatalog(catalogFile.migrations)) {
    problems.push(`[migration] ${file}: existe na pasta mas nao esta no catalog.json (aplique e rode db:schema:snapshot)`);
  }
  for (const dialect of staleGeneratedDdl(catalogFile)) {
    problems.push(`[ddl] generated/${dialect}.sql desatualizado em relacao ao catalog.json (rode db:schema:ddl)`);
  }

  if (problems.length === 0) {
    console.log(
      `OK: banco ${config.database} confere com catalog.json (${catalogFile.summary.tables} tabelas, ${catalogFile.summary.migrations} migrations).`,
    );
    return 0;
  }
  console.error(`${problems.length} divergência(s) entre o banco ${config.database} e catalog.json:`);
  for (const line of problems) console.error(`  - ${line}`);
  console.error('\nSe a mudança no banco é intencional (migration aplicada), rode "npm run db:schema:snapshot" e versione.');
  return 1;
}

if (require.main === module) {
  runCheck()
    .then((code) => {
      process.exitCode = code;
    })
    .catch((error) => {
      console.error(error instanceof Error ? error.message : error);
      process.exitCode = 2;
    });
}
