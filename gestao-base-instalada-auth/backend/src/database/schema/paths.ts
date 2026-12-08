import fs from 'fs';
import path from 'path';

/**
 * Caminhos usados pelo módulo de schema. Resolve a partir de __dirname para
 * funcionar tanto via ts-node (src/database/schema) quanto compilado
 * (dist/database/schema): nos dois casos, 3 níveis acima é a pasta backend.
 */
export const BACKEND_DIR = path.resolve(__dirname, '..', '..', '..');
export const SCHEMA_DIR = path.join(BACKEND_DIR, 'src', 'database', 'schema');
export const CATALOG_PATH = path.join(SCHEMA_DIR, 'catalog.json');
export const GENERATED_DIR = path.join(SCHEMA_DIR, 'generated');
export const MIGRATIONS_DIR = path.join(BACKEND_DIR, 'src', 'database', 'migrations');

/** Nome lógico de uma migration (sem extensão), para comparar .ts com .js. */
export function migrationBaseName(fileName: string): string {
  return fileName.replace(/\.(ts|js|cjs|mjs)$/i, '');
}

/** Arquivos de migration presentes no repositório (ordenados). */
export function listMigrationFiles(dir: string = MIGRATIONS_DIR): string[] {
  return fs
    .readdirSync(dir)
    .filter((file) => /\.(ts|js|cjs|mjs)$/i.test(file) && !file.endsWith('.d.ts'))
    .sort((a, b) => (a < b ? -1 : a > b ? 1 : 0));
}

/**
 * Migrations que existem na pasta mas não constam do catálogo
 * (= migration nova sem `npm run db:schema:snapshot`).
 */
export function migrationsMissingFromCatalog(catalogMigrations: string[], dir: string = MIGRATIONS_DIR): string[] {
  const known = new Set(catalogMigrations.map(migrationBaseName));
  return listMigrationFiles(dir).filter((file) => !known.has(migrationBaseName(file)));
}
