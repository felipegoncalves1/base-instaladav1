/**
 * db:restore — Restauração de banco via mysql CLI.
 *
 * SEGURANÇA:
 *   - Requer --confirm CONFIRMAR_RESTORE (confirmação explícita obrigatória)
 *   - Requer arquivo .sql (validado antes de qualquer operação)
 *   - Senha nunca exposta na linha de comando (uso de MYSQL_PWD no processo filho)
 *   - Operação DESTRUTIVA: substitui dados existentes no banco
 *
 * Uso:
 *   npm --prefix backend run db:restore -- ./backups/base_instalada_20260618_153000.sql --confirm CONFIRMAR_RESTORE
 *   npm --prefix backend run db:restore -- --file ./backups/base_instalada_20260618_153000.sql --confirm CONFIRMAR_RESTORE
 *
 * RECOMENDAÇÕES:
 *   - Faça um backup antes de restaurar: npm --prefix backend run db:backup
 *   - Após o restore, execute as migrations: npm --prefix backend run db:migrate
 */

import { execFileSync, spawnSync } from 'child_process';
import fs from 'fs';
import path from 'path';
import dotenv from 'dotenv';

dotenv.config({ path: path.join(__dirname, '..', '.env') });

// ── Configuração ──────────────────────────────────────────────────────────────

const DB_HOST     = process.env.DB_HOST     || 'localhost';
const DB_PORT     = process.env.DB_PORT     || '3306';
const DB_USER     = process.env.DB_USER     || 'root';
const DB_PASSWORD = process.env.DB_PASSWORD || '';
const DB_NAME     = process.env.DB_NAME     || 'base_instalada_auth';

// ── Arg parsing ───────────────────────────────────────────────────────────────

function getNamedArg(name: string): string | undefined {
  const idx = process.argv.indexOf(`--${name}`);
  if (idx !== -1 && process.argv[idx + 1] && !process.argv[idx + 1].startsWith('--')) {
    return process.argv[idx + 1];
  }
  return undefined;
}

function getConfirm(): string {
  const idx = process.argv.indexOf('--confirm');
  return idx !== -1 ? (process.argv[idx + 1] ?? '') : '';
}

// Aceita arquivo como argumento posicional ou via --file
function resolveFilePath(): string | undefined {
  const namedFile = getNamedArg('file');
  if (namedFile) return namedFile;

  // Primeiro argumento posicional que não seja uma flag
  const positional = process.argv.slice(2).find(a => !a.startsWith('--') && (a.endsWith('.sql') || a.includes('/')));
  return positional;
}

const FILE_ARG    = resolveFilePath();
const CONFIRM_ARG = getConfirm();

// ── Helpers ───────────────────────────────────────────────────────────────────

function checkMysqlClient(): void {
  const result = spawnSync('mysql', ['--version'], { encoding: 'utf8' });
  if (result.error || result.status !== 0) {
    console.error('  ❌  mysql client não encontrado no PATH.');
    console.error('      Instale o MySQL Client Tools e adicione ao PATH.');
    process.exit(1);
  }
}

function validateSqlFile(filePath: string | undefined): string {
  if (!filePath) {
    console.error('  ❌  Arquivo SQL obrigatório.');
    console.error('      Uso: npm --prefix backend run db:restore -- ./backups/arquivo.sql --confirm CONFIRMAR_RESTORE\n');
    process.exit(1);
  }

  const ext = path.extname(filePath).toLowerCase();
  if (ext !== '.sql') {
    console.error(`  ❌  Arquivo inválido: "${filePath}"`);
    console.error('      Apenas arquivos .sql são aceitos.');
    process.exit(1);
  }

  const resolved = path.resolve(filePath);
  if (!fs.existsSync(resolved)) {
    console.error(`  ❌  Arquivo não encontrado: ${resolved}`);
    process.exit(1);
  }

  const stat = fs.statSync(resolved);
  if (!stat.isFile()) {
    console.error(`  ❌  O caminho não é um arquivo: ${resolved}`);
    process.exit(1);
  }

  if (stat.size === 0) {
    console.error(`  ❌  Arquivo vazio: ${resolved}`);
    process.exit(1);
  }

  return resolved;
}

function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
}

// ── Main ──────────────────────────────────────────────────────────────────────

function main(): void {
  console.log('\nRestore — Base Instalada Auth\n');
  console.log('⚠️  OPERAÇÃO DESTRUTIVA: os dados atuais do banco serão substituídos.');
  console.log('   Esta ação não pode ser desfeita.');
  console.log('   Recomendação: faça um backup antes de restaurar.\n');

  // Validação de intenção do usuário vem primeiro
  if (CONFIRM_ARG !== 'CONFIRMAR_RESTORE') {
    console.log('Retenção não aplicada. Use --confirm CONFIRMAR_RESTORE.\n');
    process.exit(1);
  }

  const resolvedFile = validateSqlFile(FILE_ARG);

  // Verifica ferramentas após confirmar intenção e arquivo
  checkMysqlClient();
  const fileSize     = fs.statSync(resolvedFile).size;

  console.log(`Banco:    ${DB_NAME}`);
  console.log(`Host:     ${DB_HOST}:${DB_PORT}`);
  console.log(`Arquivo:  ${resolvedFile}`);
  console.log(`Tamanho:  ${formatBytes(fileSize)}`);
  console.log('');
  console.log('Sugestão pós-restore: execute npm --prefix backend run db:migrate');
  console.log('');

  const args: string[] = [
    `--host=${DB_HOST}`,
    `--port=${DB_PORT}`,
    `--user=${DB_USER}`,
    '--default-character-set=utf8mb4',
    DB_NAME,
  ];

  console.log('Iniciando restauração...');
  const t0 = Date.now();

  try {
    const sqlContent = fs.readFileSync(resolvedFile);

    // MYSQL_PWD passado via env do processo filho — nunca aparece no CLI
    execFileSync('mysql', args, {
      input: sqlContent,
      env: { ...process.env, MYSQL_PWD: DB_PASSWORD },
      maxBuffer: 1024 * 1024 * 1024, // 1 GB
    });

    const elapsed = ((Date.now() - t0) / 1000).toFixed(1);
    console.log(`✅  Restauração concluída em ${elapsed}s`);
    console.log('\nPróximos passos:');
    console.log('  1. Verifique a integridade dos dados');
    console.log('  2. Execute: npm --prefix backend run db:migrate');
    console.log('  3. Reinicie o backend\n');
  } catch (err: any) {
    console.error('❌  Falha na restauração:', err.message || err);
    process.exit(1);
  }
}

main();
