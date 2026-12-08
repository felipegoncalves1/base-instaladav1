/**
 * npm run db:schema:ddl            -> regenera generated/*.sql a partir de catalog.json (sem banco)
 * npm run db:schema:ddl -- --check -> só confere; sai 1 se algum arquivo estiver desatualizado
 */
import { loadCatalog } from './catalog-io';
import { DIALECTS, generateDdl, staleGeneratedDdl, writeGeneratedDdl } from './generators';

export function runDdl(argv: string[] = process.argv.slice(2)): number {
  const catalog = loadCatalog();
  if (argv.includes('--check')) {
    const stale = staleGeneratedDdl(catalog);
    if (stale.length === 0) {
      console.log('OK: generated/*.sql conferem com catalog.json.');
      return 0;
    }
    console.error(`Desatualizados: ${stale.map((d) => `generated/${d}.sql`).join(', ')}. Rode "npm run db:schema:ddl".`);
    return 1;
  }
  const changed = writeGeneratedDdl(catalog);
  for (const dialect of DIALECTS) {
    const script = generateDdl(catalog, dialect);
    const updated = changed.some((file) => file.endsWith(`${dialect}.sql`));
    console.log(`generated/${dialect}.sql: ${updated ? 'ATUALIZADO' : 'sem mudanças'} (${script.warnings.length} aviso(s))`);
    for (const warning of script.warnings) console.log(`    - ${warning}`);
  }
  return 0;
}

if (require.main === module) {
  try {
    process.exitCode = runDdl();
  } catch (error) {
    console.error(error instanceof Error ? error.message : error);
    process.exitCode = 2;
  }
}
