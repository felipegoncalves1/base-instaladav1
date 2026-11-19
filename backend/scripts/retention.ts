/**
 * retention — Política de retenção de dados técnicos/auditoria.
 *
 * SEGURANÇA:
 *   - Nunca deleta dados operacionais (clientes, projetos, ativos, ciclos, etc.)
 *   - Nunca usa TRUNCATE
 *   - Nunca desabilita foreign keys
 *   - Requer RETENTION_ENABLED=true + --confirm CONFIRMAR_RETENCAO para aplicar
 *   - Por padrão (dry-run): apenas exibe contagens, zero alterações
 *
 * Uso:
 *   npm --prefix backend run retention:dry-run
 *   npm --prefix backend run retention:apply -- --confirm CONFIRMAR_RETENCAO
 *
 * Variáveis de ambiente (todas opcionais — defaults seguros):
 *   RETENTION_ENABLED=false                   (deve ser true para apply)
 *   RETENTION_BATCH_SIZE=1000
 *   RETENTION_AUDIT_LOGS_DAYS=365
 *   RETENTION_DOMAIN_EVENTS_DAYS=365
 *   RETENTION_INTEGRATION_LOGS_DAYS=180
 *   RETENTION_WEBHOOK_DELIVERIES_DAYS=30
 *   RETENTION_WEBHOOK_ATTEMPTS_DAYS=30
 *   RETENTION_EXPORTS_DAYS=7
 */

import knex from 'knex';
import knexConfig from '../knexfile';
import dotenv from 'dotenv';
import path from 'path';

dotenv.config({ path: path.join(__dirname, '..', '.env') });

const db = knex(knexConfig.development);

// ── Configuração ──────────────────────────────────────────────────────────────

function getBatchSize(): number {
  const val = parseInt(process.env.RETENTION_BATCH_SIZE ?? '', 10);
  return !Number.isNaN(val) && val > 0 ? val : 1000;
}

interface RetentionTarget {
  table: string;
  label: string;
  dateColumn: string;
  envVar: string;
  defaultDays: number;
  optional?: boolean;
}

// Tabelas elegíveis — APENAS dados técnicos/auditoria
// Nunca incluir: users, business_units, roles, permissions, clientes, projetos,
//               contratos, localidades, ativos, base_instalada_ciclos, etc.
// Não incluir: integration_imports, escopo_contratado_itens (rastreabilidade de ciclos)
const RETENTION_TARGETS: RetentionTarget[] = [
  // webhook_delivery_attempts DEVE vir ANTES de webhook_deliveries (FK segurança)
  {
    table: 'webhook_delivery_attempts',
    label: 'Tentativas de entrega webhook',
    dateColumn: 'created_at',
    envVar: 'RETENTION_WEBHOOK_ATTEMPTS_DAYS',
    defaultDays: 30,
    optional: true,
  },
  {
    table: 'webhook_deliveries',
    label: 'Entregas webhook',
    dateColumn: 'created_at',
    envVar: 'RETENTION_WEBHOOK_DELIVERIES_DAYS',
    defaultDays: 30,
    optional: true,
  },
  {
    table: 'dead_letter_events',
    label: 'Dead letter events',
    dateColumn: 'created_at',
    envVar: 'RETENTION_DEAD_LETTER_DAYS',
    defaultDays: 30,
    optional: true,
  },
  {
    table: 'integration_logs',
    label: 'Logs de integração',
    dateColumn: 'created_at',
    envVar: 'RETENTION_INTEGRATION_LOGS_DAYS',
    defaultDays: 180,
    optional: true,
  },
  {
    table: 'domain_events',
    label: 'Eventos de domínio',
    dateColumn: 'created_at',
    envVar: 'RETENTION_DOMAIN_EVENTS_DAYS',
    defaultDays: 365,
  },
  {
    table: 'audit_logs',
    label: 'Logs de auditoria',
    dateColumn: 'created_at',
    envVar: 'RETENTION_AUDIT_LOGS_DAYS',
    defaultDays: 365,
  },
];

function getRetentionDays(target: RetentionTarget): number {
  const val = parseInt(process.env[target.envVar] ?? '', 10);
  if (!Number.isNaN(val) && val > 0) return val;
  return target.defaultDays;
}

function getCutoffDate(days: number): Date {
  const d = new Date();
  d.setDate(d.getDate() - days);
  return d;
}

// ── Lógica exportável (usada pelos testes) ─────────────────────────────────────

export interface RetentionCountResult {
  table: string;
  label: string;
  days: number;
  cutoff: Date;
  eligible: number;
  exists: boolean;
  optional: boolean;
}

export async function getRetentionCounts(
  dbConn: typeof db = db,
): Promise<RetentionCountResult[]> {
  const results: RetentionCountResult[] = [];

  for (const target of RETENTION_TARGETS) {
    const exists = await dbConn.schema.hasTable(target.table);
    if (!exists) {
      results.push({
        table: target.table,
        label: target.label,
        days: getRetentionDays(target),
        cutoff: getCutoffDate(getRetentionDays(target)),
        eligible: 0,
        exists: false,
        optional: target.optional ?? false,
      });
      continue;
    }

    const days = getRetentionDays(target);
    const cutoff = getCutoffDate(days);

    const row = await dbConn(target.table)
      .where(target.dateColumn, '<', cutoff)
      .count('* as c')
      .first();

    results.push({
      table: target.table,
      label: target.label,
      days,
      cutoff,
      eligible: Number((row as any)?.c ?? 0),
      exists: true,
      optional: target.optional ?? false,
    });
  }

  return results;
}

export interface RetentionApplyResult {
  table: string;
  label: string;
  days: number;
  deleted: number;
  batches: number;
  skipped: boolean;
  error?: string;
}

export async function applyRetention(
  dbConn: typeof db = db,
): Promise<RetentionApplyResult[]> {
  const batchSize = getBatchSize();
  const results: RetentionApplyResult[] = [];

  for (const target of RETENTION_TARGETS) {
    const exists = await dbConn.schema.hasTable(target.table);
    if (!exists) {
      results.push({
        table: target.table,
        label: target.label,
        days: getRetentionDays(target),
        deleted: 0,
        batches: 0,
        skipped: true,
      });
      continue;
    }

    const days = getRetentionDays(target);
    const cutoff = getCutoffDate(days);

    let totalDeleted = 0;
    let batches = 0;

    try {
      while (true) {
        const ids = await dbConn(target.table)
          .where(target.dateColumn, '<', cutoff)
          .limit(batchSize)
          .pluck('id');

        if (!ids || ids.length === 0) break;

        const deleted = await dbConn(target.table).whereIn('id', ids).delete();
        totalDeleted += deleted;
        batches++;
      }

      results.push({
        table: target.table,
        label: target.label,
        days,
        deleted: totalDeleted,
        batches,
        skipped: false,
      });
    } catch (err: any) {
      results.push({
        table: target.table,
        label: target.label,
        days,
        deleted: totalDeleted,
        batches,
        skipped: false,
        error: err.message,
      });
      // Registrar erro e continuar para próxima tabela
      console.error(`  ❌  Erro na tabela ${target.table}: ${err.message}`);
    }
  }

  return results;
}

// ── CLI ───────────────────────────────────────────────────────────────────────

const IS_DRY_RUN = process.argv.includes('--dry-run') || !process.argv.includes('--apply');
const CONFIRM_VALUE = (() => {
  const idx = process.argv.indexOf('--confirm');
  return idx !== -1 ? (process.argv[idx + 1] ?? '') : '';
})();
const RETENTION_ENABLED = (process.env.RETENTION_ENABLED ?? 'false').toLowerCase() === 'true';

function formatDate(d: Date): string {
  return d.toISOString().replace('T', ' ').slice(0, 10);
}

async function runDryRun(): Promise<void> {
  const batchSize = getBatchSize();

  console.log('\nRetenção — Dry Run\n');
  console.log(`RETENTION_ENABLED=${RETENTION_ENABLED ? 'true' : 'false'}`);
  console.log(`Batch size: ${batchSize}`);

  const counts = await getRetentionCounts();

  console.log('');
  for (const r of counts) {
    if (!r.exists) {
      if (!r.optional) {
        console.log(`Tabela: ${r.table}`);
        console.log('  (tabela não encontrada)');
        console.log('');
      }
      continue;
    }
    console.log(`Tabela: ${r.table}`);
    console.log(`Retenção: ${r.days} dias`);
    console.log(`Cutoff: ${formatDate(r.cutoff)}`);
    console.log(`Elegíveis: ${r.eligible.toLocaleString('pt-BR')}`);
    console.log('');
  }

  console.log('Nenhum dado foi removido.');
  console.log('');
}

async function runApply(): Promise<void> {
  console.log('\nRetenção — Apply\n');

  if (!RETENTION_ENABLED) {
    console.log('Retenção não aplicada. RETENTION_ENABLED=false no .env');
    console.log('Defina RETENTION_ENABLED=true para habilitar a exclusão.\n');
    process.exit(1);
  }

  if (CONFIRM_VALUE !== 'CONFIRMAR_RETENCAO') {
    console.log('Retenção não aplicada. Use --confirm CONFIRMAR_RETENCAO.\n');
    process.exit(1);
  }

  const batchSize = getBatchSize();
  console.log(`Batch size: ${batchSize}`);
  console.log('Aplicando retenção...\n');

  const results = await applyRetention();

  let totalDeleted = 0;
  let hasErrors = false;

  for (const r of results) {
    if (r.skipped) {
      console.log(`Tabela: ${r.table} — (não encontrada, ignorada)`);
      continue;
    }
    if (r.error) {
      hasErrors = true;
      console.log(`Tabela: ${r.table} — ERRO: ${r.error}`);
      continue;
    }
    totalDeleted += r.deleted;
    console.log(`Tabela: ${r.table}`);
    console.log(`  Removidos: ${r.deleted.toLocaleString('pt-BR')} em ${r.batches} lote(s)`);
  }

  console.log('');
  console.log(`Total removido: ${totalDeleted.toLocaleString('pt-BR')} registro(s)`);

  if (hasErrors) {
    console.error('\n❌  Ocorreram erros em uma ou mais tabelas. Verifique o log acima.\n');
    process.exit(1);
  }

  console.log('\n✅  Retenção aplicada com sucesso.\n');
}

async function main(): Promise<void> {
  try {
    if (IS_DRY_RUN) {
      await runDryRun();
    } else {
      await runApply();
    }
  } finally {
    await db.destroy();
  }
}

// Executar somente quando chamado diretamente (não quando importado por testes)
if (require.main === module) {
  main().catch((e) => {
    console.error('Erro na retenção:', e.message);
    process.exit(1);
  });
}
