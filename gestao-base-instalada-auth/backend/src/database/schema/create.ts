/**
 * npm run db:schema:create -- [--dry-run] [--force] [--allow-stale] [--baseline-knex] [--client=mssql]
 *
 * Cria toda a estrutura do catálogo num banco de destino VAZIO.
 * Destino via variáveis: TARGET_DB_CLIENT (mysql | mssql | postgres),
 * TARGET_DB_HOST, TARGET_DB_PORT, TARGET_DB_USER, TARGET_DB_PASSWORD, TARGET_DB_NAME.
 *
 * - Usa o Knex como camada de conexão/transação e executa, via schema builder
 *   (`schema.raw`), exatamente os comandos de generated/<dialeto>.sql (mesmo
 *   gerador): o que foi revisado no .sql é o que é aplicado.
 * - --dry-run: só imprime o SQL (não conecta; não precisa de driver).
 * - Recusa se o destino já tiver tabelas (salvo --force, que NÃO apaga nada:
 *   apenas pula essa checagem) e se o destino for o próprio banco atual.
 * - Recusa se houver migration na pasta fora do catálogo (salvo --allow-stale).
 * - --baseline-knex: cria knex_migrations/knex_migrations_lock no destino e
 *   marca as migrations do catálogo como aplicadas (útil só se o destino
 *   continuar usando migrations Knex; não use para SQL Server + EF Core).
 * - SQL Server/Postgres: tudo numa transação. MySQL: DDL não é transacional;
 *   se falhar no meio, apague o banco de destino e rode de novo.
 */
import knex, { Knex } from 'knex';
import { loadCatalog } from './catalog-io';
import { loadBackendEnv } from './connection';
import { Dialect, executableStatements, generateDdl } from './generators';
import { migrationsMissingFromCatalog } from './paths';
import type { SchemaCatalog } from './types';

export interface TargetConfig {
  dialect: Dialect;
  host: string;
  port: number;
  user: string;
  password: string;
  database: string;
}

const KNEX_CLIENT: Record<Dialect, { client: string; driver: string; defaultPort: number }> = {
  mysql: { client: 'mysql2', driver: 'mysql2', defaultPort: 3306 },
  mssql: { client: 'mssql', driver: 'tedious', defaultPort: 1433 },
  postgres: { client: 'pg', driver: 'pg', defaultPort: 5432 },
};

export function normalizeClient(value: string | undefined): Dialect | null {
  const v = String(value ?? '').trim().toLowerCase();
  if (['mysql', 'mysql2', 'mariadb'].includes(v)) return 'mysql';
  if (['mssql', 'sqlserver', 'sql-server', 'tedious'].includes(v)) return 'mssql';
  if (['postgres', 'postgresql', 'pg'].includes(v)) return 'postgres';
  return null;
}

function normalizeHost(host: string): string {
  const h = host.trim().toLowerCase();
  return ['localhost', '127.0.0.1', '::1', '0.0.0.0'].includes(h) ? 'localhost' : h;
}

/** true se o destino aponta para o mesmo banco MySQL de origem. */
export function isSameDatabase(
  target: Pick<TargetConfig, 'dialect' | 'host' | 'port' | 'database'>,
  source: { host?: string; port?: number; database?: string },
): boolean {
  if (target.dialect !== 'mysql' || !source.host || !source.database) return false;
  return (
    normalizeHost(target.host) === normalizeHost(source.host) &&
    target.port === (source.port ?? 3306) &&
    target.database.toLowerCase() === source.database.toLowerCase()
  );
}

/** Knex trata "?" como binding em mssql/pg; escapa para manter o literal. */
export function escapeForKnexRaw(sql: string, dialect: Dialect): string {
  return dialect === 'mysql' ? sql : sql.replace(/\?/g, '\\?');
}

function readTarget(argv: string[], requireConnection: boolean): TargetConfig {
  const clientArg = argv.find((a) => a.startsWith('--client='))?.split('=')[1];
  const raw = clientArg ?? process.env.TARGET_DB_CLIENT;
  const dialect = normalizeClient(raw);
  if (!dialect) {
    throw new Error(`TARGET_DB_CLIENT inválido ou ausente ("${raw ?? ''}"). Use mysql, mssql ou postgres.`);
  }
  const env = process.env;
  const config: TargetConfig = {
    dialect,
    host: env.TARGET_DB_HOST ?? '',
    port: Number.parseInt(env.TARGET_DB_PORT || String(KNEX_CLIENT[dialect].defaultPort), 10),
    user: env.TARGET_DB_USER ?? '',
    password: env.TARGET_DB_PASSWORD ?? '',
    database: env.TARGET_DB_NAME ?? '',
  };
  if (requireConnection) {
    const missing = [
      ['TARGET_DB_HOST', config.host],
      ['TARGET_DB_USER', config.user],
      ['TARGET_DB_NAME', config.database],
    ]
      .filter(([, v]) => !v)
      .map(([k]) => k);
    if (missing.length > 0) throw new Error(`Variáveis do destino ausentes: ${missing.join(', ')}.`);
  }
  return config;
}

function requireDriver(dialect: Dialect): void {
  const { driver } = KNEX_CLIENT[dialect];
  try {
    require.resolve(driver);
  } catch {
    throw new Error(
      `Driver "${driver}" não está instalado (necessário para ${dialect}). ` +
        `Instale no backend antes de aplicar: npm install --no-save ${driver}  (o --dry-run não precisa dele).`,
    );
  }
}

function createTargetKnex(config: TargetConfig): Knex {
  const { client } = KNEX_CLIENT[config.dialect];
  const connection: Record<string, unknown> = {
    host: config.host,
    port: config.port,
    user: config.user,
    password: config.password,
    database: config.database,
  };
  if (config.dialect === 'mssql') {
    connection.options = { encrypt: true, trustServerCertificate: process.env.TARGET_DB_TRUST_CERT === 'true' };
  }
  return knex({ client, connection, pool: { min: 0, max: 1 } });
}

function rowsOf(result: unknown): Array<Record<string, unknown>> {
  if (Array.isArray(result)) {
    // mysql2: [rows, fields]; mssql: rows
    return Array.isArray(result[0]) ? (result[0] as Array<Record<string, unknown>>) : (result as Array<Record<string, unknown>>);
  }
  const rows = (result as { rows?: unknown })?.rows;
  return Array.isArray(rows) ? (rows as Array<Record<string, unknown>>) : [];
}

async function countTargetTables(db: Knex, config: TargetConfig): Promise<number> {
  let result: unknown;
  if (config.dialect === 'mysql') {
    result = await db.raw('SELECT COUNT(*) AS n FROM information_schema.TABLES WHERE TABLE_SCHEMA = ?', [config.database]);
  } else if (config.dialect === 'mssql') {
    result = await db.raw('SELECT COUNT(*) AS n FROM sys.tables WHERE is_ms_shipped = 0');
  } else {
    result = await db.raw(
      "SELECT COUNT(*) AS n FROM information_schema.tables WHERE table_schema = current_schema() AND table_type = 'BASE TABLE'",
    );
  }
  return Number(rowsOf(result)[0]?.n ?? 0);
}

/** Comandos do baseline das migrations Knex (schema builder do Knex). */
function baselineBuilders(db: Knex, catalog: SchemaCatalog) {
  const now = new Date();
  return [
    db.schema.createTable('knex_migrations', (t) => {
      t.increments();
      t.string('name');
      t.integer('batch');
      t.timestamp('migration_time');
    }),
    db.schema.createTable('knex_migrations_lock', (t) => {
      t.increments('index').primary();
      t.integer('is_locked');
    }),
    db('knex_migrations_lock').insert({ is_locked: 0 }),
    ...(catalog.migrations.length > 0
      ? [db('knex_migrations').insert(catalog.migrations.map((name) => ({ name, batch: 1, migration_time: now })))]
      : []),
  ];
}

export async function runCreate(argv: string[] = process.argv.slice(2)): Promise<number> {
  loadBackendEnv();
  const dryRun = argv.includes('--dry-run');
  const force = argv.includes('--force');
  const allowStale = argv.includes('--allow-stale');
  const baseline = argv.includes('--baseline-knex');

  const catalog = loadCatalog();
  const target = readTarget(argv, !dryRun);
  const script = generateDdl(catalog, target.dialect);
  const statements = executableStatements(script);

  const pending = migrationsMissingFromCatalog(catalog.migrations);
  if (pending.length > 0) {
    const msg = `catalog.json não inclui ${pending.length} migration(s) da pasta: ${pending.join(', ')}. Rode db:schema:snapshot.`;
    if (!dryRun && !allowStale) {
      console.error(`RECUSADO: ${msg} (ou use --allow-stale)`);
      return 1;
    }
    console.error(`AVISO: ${msg}`);
  }

  if (dryRun) {
    const offline = knex({ client: KNEX_CLIENT[target.dialect].client });
    console.log(`-- dry-run: ${target.dialect}, ${statements.length} comando(s), ${catalog.summary.tables} tabelas`);
    console.log(`-- ${script.warnings.length} aviso(s) de portabilidade (ver generated/${target.dialect}.sql)`);
    for (const sql of statements) console.log(`${sql};\n`);
    if (baseline) {
      console.log('-- baseline das migrations Knex');
      for (const builder of baselineBuilders(offline, catalog)) console.log(`${builder.toString()};`);
    }
    await offline.destroy();
    return 0;
  }

  const sourceEnv = process.env;
  if (
    isSameDatabase(target, {
      host: sourceEnv.DB_HOST,
      port: sourceEnv.DB_PORT ? Number.parseInt(sourceEnv.DB_PORT, 10) : undefined,
      database: sourceEnv.DB_NAME,
    })
  ) {
    console.error('RECUSADO: o destino é o mesmo banco atual (DB_HOST/DB_PORT/DB_NAME). Use um banco novo e vazio.');
    return 1;
  }

  requireDriver(target.dialect);
  const db = createTargetKnex(target);
  try {
    const existing = await countTargetTables(db, target);
    if (existing > 0 && !force) {
      console.error(`RECUSADO: o banco de destino ${target.database} já tem ${existing} tabela(s). Use um banco vazio (ou --force).`);
      return 1;
    }
    console.log(`Aplicando ${statements.length} comando(s) em ${target.dialect}://${target.host}:${target.port}/${target.database} ...`);
    let executed = 0;
    const apply = async (conn: Knex | Knex.Transaction) => {
      for (const sql of statements) {
        try {
          await conn.schema.raw(escapeForKnexRaw(sql, target.dialect));
        } catch (error) {
          throw new Error(`Falha no comando ${executed + 1}/${statements.length}: ${(error as Error).message}\n${sql}`);
        }
        executed += 1;
      }
      if (baseline) {
        for (const builder of baselineBuilders(conn as Knex, catalog)) await builder;
      }
    };
    if (target.dialect === 'mysql') {
      await apply(db);
    } else {
      await db.transaction(async (trx) => apply(trx));
    }
    console.log(`OK: ${executed} comando(s) aplicados; ${catalog.summary.tables} tabelas criadas.${baseline ? ' Baseline Knex gravado.' : ''}`);
    if (script.warnings.length > 0) {
      console.log(`Revise os ${script.warnings.length} aviso(s) de portabilidade no cabeçalho de generated/${target.dialect}.sql.`);
    }
    return 0;
  } catch (error) {
    console.error((error as Error).message);
    if (target.dialect === 'mysql') {
      console.error('MySQL não desfaz DDL: apague e recrie o banco de destino antes de tentar de novo.');
    } else {
      console.error('Transação desfeita: nada foi criado no destino.');
    }
    return 1;
  } finally {
    await db.destroy();
  }
}

if (require.main === module) {
  runCreate()
    .then((code) => {
      process.exitCode = code;
    })
    .catch((error) => {
      console.error(error instanceof Error ? error.message : error);
      process.exitCode = 2;
    });
}
