import dotenv from 'dotenv';
import knex, { Knex } from 'knex';
import path from 'path';
import { BACKEND_DIR } from './paths';

/**
 * Conexão com o banco ATUAL (origem). Lê DB_HOST/DB_PORT/DB_USER/DB_PASSWORD/
 * DB_NAME do ambiente (carregando backend/.env, como o knexfile). Não usa
 * src/config/env.ts para não exigir JWT/SMTP etc. só para ler o schema.
 */

export interface DbConfig {
  host: string;
  port: number;
  user: string;
  password: string;
  database: string;
}

let envLoaded = false;
export function loadBackendEnv(): void {
  if (envLoaded) return;
  dotenv.config({ path: path.join(BACKEND_DIR, '.env') });
  envLoaded = true;
}

export function readSourceDbConfig(env: NodeJS.ProcessEnv = process.env): DbConfig {
  loadBackendEnv();
  const missing = ['DB_HOST', 'DB_USER', 'DB_NAME'].filter((key) => !env[key]);
  if (missing.length > 0) {
    throw new Error(`Variáveis do banco atual ausentes: ${missing.join(', ')} (configure o backend/.env).`);
  }
  return {
    host: String(env.DB_HOST),
    port: Number.parseInt(env.DB_PORT || '3306', 10),
    user: String(env.DB_USER),
    password: env.DB_PASSWORD || '',
    database: String(env.DB_NAME),
  };
}

export function createSourceKnex(config: DbConfig): Knex {
  return knex({
    client: 'mysql2',
    connection: {
      host: config.host,
      port: config.port,
      user: config.user,
      password: config.password,
      database: config.database,
      charset: 'utf8mb4',
      connectTimeout: 15000,
    },
    pool: { min: 0, max: 2 },
  });
}

/** Mensagem amigável para falhas de conexão (VPN, credenciais...). */
export function describeConnectionError(error: unknown, config: Pick<DbConfig, 'host' | 'port' | 'database'>): string {
  const err = error as { code?: string; message?: string };
  const code = err?.code ? ` [${err.code}]` : '';
  const hint = ['ETIMEDOUT', 'ECONNREFUSED', 'ENOTFOUND', 'EHOSTUNREACH', 'PROTOCOL_CONNECTION_LOST'].includes(err?.code ?? '')
    ? ' Verifique VPN/rede e se o MySQL está no ar.'
    : err?.code === 'ER_ACCESS_DENIED_ERROR'
      ? ' Verifique usuário/senha no backend/.env.'
      : '';
  return `Não foi possível ler o banco ${config.database} em ${config.host}:${config.port}${code}: ${err?.message ?? String(error)}.${hint}`;
}
