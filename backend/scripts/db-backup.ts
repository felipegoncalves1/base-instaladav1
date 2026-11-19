/**
 * db:backup — Geração de backup via mysqldump.
 *
 * SEGURANÇA:
 *   - Senha nunca exposta na linha de comando (uso de MYSQL_PWD no processo filho)
 *   - Arquivo salvo em backups/base_instalada_YYYYMMDD_HHmmss.sql
 *   - backups/ está no .gitignore — nunca versionar backups
 *
 * Uso:
 *   npm --prefix backend run db:backup
 *   npm --prefix backend run db:backup -- --tables integration_logs domain_events
 *   npm --prefix backend run db:backup -- --out /caminho/alternativo
 *
 * Parâmetros:
 *   --tables <t1> <t2>...  Tabelas específicas (padrão: backup completo)
 *   --no-data              Apenas estrutura, sem dados
 *   --out <dir>            Diretório de saída (padrão: backups/ na raiz do projeto)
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

const TABLES_IDX = process.argv.indexOf('--tables');
const TABLES: string[] = TABLES_IDX !== -1
  ? process.argv.slice(TABLES_IDX + 1).filter(a => !a.startsWith('--'))
  : [];

const NO_DATA = process.argv.includes('--no-data');

const OUT_IDX  = process.argv.indexOf('--out');
const OUT_DIR: string | undefined = OUT_IDX !== -1
  ? process.argv[OUT_IDX + 1]
  : undefined;

// ── Helpers ───────────────────────────────────────────────────────────────────

function pad2(n: number): string {
  return String(n).padStart(2, '0');
}

function buildTimestamp(): string {
  const d = new Date();
  const YYYY = d.getFullYear();
  const MM   = pad2(d.getMonth() + 1);
  const DD   = pad2(d.getDate());
  const hh   = pad2(d.getHours());
  const mm   = pad2(d.getMinutes());
  const ss   = pad2(d.getSeconds());
  return `${YYYY}${MM}${DD}_${hh}${mm}${ss}`;
}

function ensureBackupsDir(dir: string): void {
  if (!fs.existsSync(dir)) {
    fs.mkdirSync(dir, { recursive: true });
    console.log(`Diretório criado: ${dir}`);
  }
}

function checkMysqldump(): void {
  const result = spawnSync('mysqldump', ['--version'], { encoding: 'utf8' });
  if (result.error || result.status !== 0) {
    console.error('❌  mysqldump não encontrado no PATH.');
    console.error('    Instale o MySQL Client Tools e adicione ao PATH.');
    process.exit(1);
  }
}

function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
}

// ── Main ──────────────────────────────────────────────────────────────────────

function main(): void {
  console.log('\nBackup iniciado...');

  checkMysqldump();

  const projectRoot = path.join(__dirname, '..', '..');
  const backupsDir  = OUT_DIR ? path.resolve(OUT_DIR) : path.join(projectRoot, 'backups');
  ensureBackupsDir(backupsDir);

  const timestamp = buildTimestamp();
  const tableSuffix = TABLES.length > 0 ? `_${TABLES.join('-')}` : '';
  const filename  = `base_instalada_${timestamp}${tableSuffix}.sql`;
  const filepath  = path.join(backupsDir, filename);

  console.log(`Banco:    ${DB_NAME}`);
  console.log(`Arquivo:  ${filepath}`);
  if (TABLES.length > 0) console.log(`Tabelas:  ${TABLES.join(', ')}`);
  if (NO_DATA) console.log(`Modo:     estrutura apenas (--no-data)`);

  const args: string[] = [
    `--host=${DB_HOST}`,
    `--port=${DB_PORT}`,
    `--user=${DB_USER}`,
    '--single-transaction',
    '--routines',
    '--triggers',
    '--set-gtid-purged=OFF',
    '--default-character-set=utf8mb4',
  ];

  if (NO_DATA) {
    args.push('--no-data');
  }

  args.push(DB_NAME);

  if (TABLES.length > 0) {
    args.push(...TABLES);
  }

  try {
    // MYSQL_PWD passado via env do processo filho — nunca aparece no CLI
    const output = execFileSync('mysqldump', args, {
      env: { ...process.env, MYSQL_PWD: DB_PASSWORD },
      maxBuffer: 1024 * 1024 * 1024, // 1 GB
    });

    fs.writeFileSync(filepath, output);

    const size = fs.statSync(filepath).size;
    console.log(`\nBackup concluído com sucesso.`);
    console.log(`Tamanho: ${formatBytes(size)}\n`);
  } catch (err: any) {
    console.error('❌  Falha no mysqldump:', err.message || err);
    if (fs.existsSync(filepath)) fs.unlinkSync(filepath);
    process.exit(1);
  }
}

main();
