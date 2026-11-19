/**
 * db:performance-report — Relatório detalhado de performance e indexação.
 * Script SOMENTE LEITURA. Não altera dados.
 *
 * Uso: npm --prefix backend run db:performance-report
 */

import knex from 'knex';
import knexConfig from '../knexfile';
import dotenv from 'dotenv';
import path from 'path';

dotenv.config({ path: path.join(__dirname, '..', '.env') });

const db = knex(knexConfig.development);

// ── helpers ──────────────────────────────────────────────────────────────────

const DIVIDER = '═'.repeat(72);
const SEP     = '─'.repeat(72);

function section(title: string) {
  console.log(`\n${DIVIDER}`);
  console.log(`  ${title}`);
  console.log(DIVIDER);
}

function sub(title: string) {
  console.log(`\n${SEP}`);
  console.log(`  ${title}`);
  console.log(SEP);
}

function row(label: string, value: string | number) {
  const lbl = String(label).padEnd(36);
  console.log(`  ${lbl} ${value}`);
}

async function tableExists(table: string): Promise<boolean> {
  return db.schema.hasTable(table);
}

// ── 1. Resumo de tabelas e registros ─────────────────────────────────────────

interface TableSummary {
  name: string;
  rows: number;
  dataLengthKb: number;
  indexLengthKb: number;
}

async function getTableStats(): Promise<TableSummary[]> {
  const [rows] = await db.raw(`
    SELECT
      TABLE_NAME as name,
      TABLE_ROWS as approxRows,
      ROUND(DATA_LENGTH / 1024, 1) as dataKb,
      ROUND(INDEX_LENGTH / 1024, 1) as indexKb
    FROM information_schema.TABLES
    WHERE TABLE_SCHEMA = DATABASE()
      AND TABLE_TYPE = 'BASE TABLE'
    ORDER BY TABLE_ROWS DESC
  `);
  return (rows as any[]).map((r) => ({
    name: r.name,
    rows: Number(r.approxRows ?? 0),
    dataLengthKb: Number(r.dataKb ?? 0),
    indexLengthKb: Number(r.indexKb ?? 0),
  }));
}

async function reportTableSizes() {
  section('1. Tabelas — tamanho aproximado e índices');
  const stats = await getTableStats();
  const operacional = [
    'clientes', 'projetos', 'contratos', 'cliente_projetos', 'localidades',
    'fabricantes', 'tecnologias', 'tipos_ativo', 'modelos_ativo', 'ativos',
    'base_instalada_ciclos', 'integration_imports', 'escopo_contratado_itens',
    'integration_logs', 'domain_events', 'audit_logs', 'attachments', 'filiais',
    'ciclo_status_history',
  ];
  const ops = stats.filter(s => operacional.includes(s.name));

  console.log('');
  console.log(`  ${'Tabela'.padEnd(36)} ${'Linhas'.padStart(10)} ${'Dados (KB)'.padStart(12)} ${'Índices (KB)'.padStart(14)}`);
  console.log(`  ${'-'.repeat(72)}`);

  for (const s of ops) {
    const linhas  = s.rows.toLocaleString('pt-BR').padStart(10);
    const data    = s.dataLengthKb.toLocaleString('pt-BR').padStart(12);
    const indexes = s.indexLengthKb.toLocaleString('pt-BR').padStart(14);
    const flag    = s.rows > 50000 ? ' ⚠️' : '';
    console.log(`  ${s.name.padEnd(36)} ${linhas} ${data} ${indexes}${flag}`);
  }

  const other = stats.filter(s => !operacional.includes(s.name));
  if (other.length > 0) {
    console.log(`\n  [Outras tabelas]`);
    for (const s of other) {
      const linhas = s.rows.toLocaleString('pt-BR').padStart(10);
      console.log(`  ${s.name.padEnd(36)} ${linhas}`);
    }
  }
}

// ── 2. Índices por tabela ─────────────────────────────────────────────────────

async function getIndexes(table: string): Promise<{ name: string; cols: string; unique: boolean }[]> {
  const [rows] = await db.raw(`SHOW INDEX FROM \`${table}\``);
  const map = new Map<string, { cols: string[]; unique: boolean }>();
  for (const r of (rows as any[])) {
    if (!map.has(r.Key_name)) map.set(r.Key_name, { cols: [], unique: r.Non_unique === 0 });
    map.get(r.Key_name)!.cols.push(r.Column_name);
  }
  return Array.from(map.entries()).map(([name, v]) => ({
    name,
    cols: v.cols.join(', '),
    unique: v.unique,
  }));
}

async function reportIndexes() {
  section('2. Índices existentes por tabela operacional');

  const tables = [
    'clientes', 'projetos', 'contratos', 'cliente_projetos', 'localidades',
    'fabricantes', 'tecnologias', 'tipos_ativo', 'modelos_ativo', 'ativos',
    'base_instalada_ciclos', 'integration_imports', 'escopo_contratado_itens',
    'integration_logs', 'domain_events', 'audit_logs',
  ];

  for (const table of tables) {
    if (!(await tableExists(table))) continue;
    sub(table);
    const idxs = await getIndexes(table);
    for (const idx of idxs) {
      const type = idx.unique ? 'UNIQUE' : 'INDEX';
      const flag = idx.name.includes('_bu_') || idx.name.includes('_bu,') ? ' ⭐' : '';
      console.log(`  [${type}] ${idx.name}${flag}`);
      console.log(`          colunas: ${idx.cols}`);
    }
  }
}

// ── 3. Índices esperados ausentes ─────────────────────────────────────────────

interface ExpectedIndex { table: string; name: string; cols: string; reason: string }

const EXPECTED_INDEXES: ExpectedIndex[] = [
  // base_instalada_ciclos — os mais críticos
  { table: 'base_instalada_ciclos', name: 'idx_ciclos_bu_status',          cols: 'business_unit_id, status',              reason: 'Listagem por BU + status' },
  { table: 'base_instalada_ciclos', name: 'idx_ciclos_bu_projeto',         cols: 'business_unit_id, projeto_id',          reason: 'Listagem por projeto' },
  { table: 'base_instalada_ciclos', name: 'idx_ciclos_bu_cliente',         cols: 'business_unit_id, cliente_id',          reason: 'Listagem por cliente' },
  { table: 'base_instalada_ciclos', name: 'idx_ciclos_bu_contrato',        cols: 'business_unit_id, contrato_id',         reason: 'Dossiê de contrato' },
  { table: 'base_instalada_ciclos', name: 'idx_ciclos_bu_ativo',           cols: 'business_unit_id, ativo_id',            reason: 'Dossiê de ativo' },
  { table: 'base_instalada_ciclos', name: 'idx_ciclos_bu_projeto_status',  cols: 'business_unit_id, projeto_id, status',  reason: 'Dashboard por projeto' },
  { table: 'base_instalada_ciclos', name: 'idx_ciclos_bu_ativo_status',    cols: 'business_unit_id, ativo_id, status',    reason: 'Verificação de ciclo ativo' },
  { table: 'base_instalada_ciclos', name: 'idx_ciclos_bu_cliente_status',  cols: 'business_unit_id, cliente_id, status',  reason: 'Filtro cliente+status' },
  { table: 'base_instalada_ciclos', name: 'idx_ciclos_bu_contrato_status', cols: 'business_unit_id, contrato_id, status', reason: 'Filtro contrato+status' },
  { table: 'base_instalada_ciclos', name: 'idx_ciclos_bu_data_inicio',     cols: 'business_unit_id, data_inicio',         reason: 'Filtro por período' },
  { table: 'base_instalada_ciclos', name: 'idx_ciclos_bu_localidade',      cols: 'business_unit_id, localidade_id',       reason: 'Filtro por localidade' },
  // ativos
  { table: 'ativos', name: 'idx_ativos_bu_status',           cols: 'business_unit_id, status',         reason: 'Listagem por status' },
  { table: 'ativos', name: 'idx_ativos_bu_numero_serie',     cols: 'business_unit_id, numero_serie',   reason: 'Busca por serial' },
  { table: 'ativos', name: 'idx_ativos_bu_modelo',           cols: 'business_unit_id, modelo_id',      reason: 'Filtro por modelo' },
  // clientes
  { table: 'clientes', name: 'idx_clientes_bu_status',       cols: 'business_unit_id, status',         reason: 'Listagem por status' },
  { table: 'clientes', name: 'idx_clientes_bu_cnpj',         cols: 'business_unit_id, cnpj',           reason: 'Busca por CNPJ' },
  // projetos
  { table: 'projetos', name: 'idx_projetos_bu_status',       cols: 'business_unit_id, status',         reason: 'Listagem por status' },
  { table: 'projetos', name: 'idx_projetos_bu_codigo_projeto',cols: 'business_unit_id, codigo_projeto', reason: 'Busca por código' },
  // contratos
  { table: 'contratos', name: 'idx_contratos_bu_status',     cols: 'business_unit_id, status',         reason: 'Listagem por status' },
  { table: 'contratos', name: 'idx_contratos_bu_numero',     cols: 'business_unit_id, numero_contrato',reason: 'Busca por número' },
  { table: 'contratos', name: 'idx_contratos_bu_projeto',    cols: 'business_unit_id, projeto_id',     reason: 'Dossiê de projeto' },
  // localidades
  { table: 'localidades', name: 'idx_localidades_bu_cliente',cols: 'business_unit_id, cliente_id',     reason: 'Listagem por cliente' },
  { table: 'localidades', name: 'idx_localidades_bu_status', cols: 'business_unit_id, status',         reason: 'Listagem por status' },
  // audit_logs
  { table: 'audit_logs', name: 'idx_audit_logs_bu_entity',      cols: 'business_unit_id, entity',        reason: 'Auditoria por entidade' },
  { table: 'audit_logs', name: 'idx_audit_logs_bu_created_at',  cols: 'business_unit_id, created_at',    reason: 'Auditoria por período' },
  { table: 'audit_logs', name: 'idx_audit_logs_bu_user',        cols: 'business_unit_id, actor_user_id', reason: 'Auditoria por usuário' },
  // domain_events
  { table: 'domain_events', name: 'idx_de_bu_event_type',    cols: 'business_unit_id, event_type',     reason: 'Eventos por tipo' },
  { table: 'domain_events', name: 'idx_de_bu_created_at',    cols: 'business_unit_id, created_at',     reason: 'Eventos por período' },
  // integration
  { table: 'integration_imports', name: 'idx_imports_bu',          cols: 'business_unit_id',             reason: 'Listagem por BU' },
  { table: 'integration_imports', name: 'idx_imports_bu_created_at',cols:'business_unit_id, created_at', reason: 'Listagem por período' },
  { table: 'integration_logs',    name: 'idx_intlog_bu',           cols: 'business_unit_id',             reason: 'Logs por BU' },
];

async function reportMissingIndexes() {
  section('3. Índices esperados ausentes');

  const missing: ExpectedIndex[] = [];
  const present: ExpectedIndex[] = [];

  for (const ei of EXPECTED_INDEXES) {
    if (!(await tableExists(ei.table))) continue;
    const [rows] = await db.raw(`SHOW INDEX FROM \`${ei.table}\` WHERE Key_name = ?`, [ei.name]);
    if (Array.isArray(rows) && rows.length > 0) {
      present.push(ei);
    } else {
      missing.push(ei);
    }
  }

  if (missing.length === 0) {
    console.log('\n  ✅ Todos os índices esperados estão presentes!\n');
  } else {
    console.log(`\n  ❌ ${missing.length} índice(s) ausente(s):\n`);
    for (const m of missing) {
      console.log(`  ❌ [${m.table}] ${m.name}`);
      console.log(`       colunas: ${m.cols}`);
      console.log(`       motivo:  ${m.reason}`);
    }

    console.log(`\n  -- SQL para criar os índices ausentes --`);
    for (const m of missing) {
      console.log(`  CREATE INDEX \`${m.name}\` ON \`${m.table}\` (\`${m.cols.replace(/, /g, '`, `')}\`);`);
    }
  }

  console.log(`\n  ✅ ${present.length} índice(s) esperado(s) presentes.`);
}

// ── 4. Análise EXPLAIN das queries críticas ───────────────────────────────────

async function explainQuery(label: string, sql: string, bindings: any[] = []) {
  try {
    const [rows] = await db.raw(`EXPLAIN ${sql}`, bindings);
    const r = (rows as any[])[0];
    const usesIdx = r?.key ? `usa índice: ${r.key}` : 'FULL SCAN (sem índice!)';
    const rowsEst = r?.rows ? `~${Number(r.rows).toLocaleString('pt-BR')} linhas` : '';
    const flag = !r?.key ? ' ❌' : '';
    console.log(`  ${flag} [${label}]`);
    console.log(`        ${usesIdx} | ${rowsEst} | type=${r?.type}`);
    if (r?.Extra) console.log(`        extra: ${r.Extra}`);
  } catch (e: any) {
    console.log(`  ⚠️  [${label}] erro no EXPLAIN: ${e.message}`);
  }
}

async function reportCriticalQueries() {
  section('4. EXPLAIN das queries críticas');

  // Pegar primeira BU disponível para os EXPLAINs
  const buRow = await db('business_units').select('id').first();
  const buId = (buRow as any)?.id ?? 1;

  console.log(`  (usando business_unit_id=${buId} como exemplo)\n`);

  await explainQuery(
    'Listagem Base Instalada (BU+status)',
    'SELECT * FROM base_instalada_ciclos WHERE business_unit_id = ? AND deleted_at IS NULL LIMIT 20',
    [buId]
  );

  await explainQuery(
    'Ciclos por projeto (BU+projeto)',
    'SELECT * FROM base_instalada_ciclos WHERE business_unit_id = ? AND projeto_id = 1 AND deleted_at IS NULL LIMIT 20',
    [buId]
  );

  await explainQuery(
    'Ciclos por ativo (BU+ativo)',
    'SELECT * FROM base_instalada_ciclos WHERE business_unit_id = ? AND ativo_id = 1 AND deleted_at IS NULL LIMIT 20',
    [buId]
  );

  await explainQuery(
    'Dashboard: ciclos por status (BU+status)',
    'SELECT status, COUNT(*) FROM base_instalada_ciclos WHERE business_unit_id = ? AND deleted_at IS NULL GROUP BY status',
    [buId]
  );

  await explainQuery(
    'Ativos por BU',
    'SELECT * FROM ativos WHERE business_unit_id = ? AND deleted_at IS NULL LIMIT 20',
    [buId]
  );

  await explainQuery(
    'Clientes por BU+status',
    'SELECT * FROM clientes WHERE business_unit_id = ? AND status = ? AND deleted_at IS NULL LIMIT 20',
    [buId, 'ATIVO']
  );

  await explainQuery(
    'Contratos por BU+projeto',
    'SELECT * FROM contratos WHERE business_unit_id = ? AND projeto_id = 1 AND deleted_at IS NULL LIMIT 20',
    [buId]
  );

  await explainQuery(
    'Audit logs por BU+entidade',
    'SELECT * FROM audit_logs WHERE business_unit_id = ? AND entity = ? ORDER BY created_at DESC LIMIT 20',
    [buId, 'base_instalada_ciclos']
  );

  await explainQuery(
    'Domain events por BU+tipo',
    'SELECT * FROM domain_events WHERE business_unit_id = ? AND event_type = ? ORDER BY created_at DESC LIMIT 20',
    [buId, 'ciclo.status_alterado']
  );

  if (await tableExists('integration_imports')) {
    await explainQuery(
      'Integration imports por BU',
      'SELECT * FROM integration_imports WHERE business_unit_id = ? ORDER BY created_at DESC LIMIT 20',
      [buId]
    );
  }
}

// ── 5. Tabelas sem paginação (potencial full-scan) ─────────────────────────────

async function reportPaginationRisk() {
  section('5. Risco de paginação — tabelas grandes');

  const tables = [
    'base_instalada_ciclos', 'ativos', 'audit_logs', 'domain_events',
    'integration_logs', 'escopo_contratado_itens',
  ];

  console.log('  Regra: max_limit=100 em listagens, paginação obrigatória.\n');

  for (const table of tables) {
    if (!(await tableExists(table))) continue;
    try {
      const [r] = await db.raw(`SELECT COUNT(*) as c FROM \`${table}\` WHERE deleted_at IS NULL OR deleted_at IS NOT NULL`);
      const n = Number((r as any[])[0]?.c ?? 0);
      if (n > 10000) {
        console.log(`  ⚠️  ${table}: ${n.toLocaleString('pt-BR')} registros — paginação crítica`);
      } else {
        console.log(`  ✅ ${table}: ${n.toLocaleString('pt-BR')} registros`);
      }
    } catch {
      console.log(`  ?  ${table}: erro ao contar`);
    }
  }
}

// ── 6. Recomendações ──────────────────────────────────────────────────────────

async function reportRecommendations() {
  section('6. Recomendações e boas práticas');

  console.log(`
  1. SEMPRE filtrar por business_unit_id em toda query operacional.
  2. SEMPRE usar paginação (LIMIT/OFFSET) — default: 20, max: 100.
  3. Evitar SELECT * em listagens pesadas — selecionar apenas colunas necessárias.
  4. Usar EXPLAIN antes de criar novas queries em tabelas grandes.
  5. Não criar índice em campo de baixa cardinalidade (ex: status com 2 valores) sem BU.
  6. Índices compostos (bu, campo) são mais eficientes que índices isolados para queries BU-scoped.
  7. Ao criar nova migration com índice: usar addIndexIfMissing (idempotente).
  8. Ao adicionar nova tabela com business_unit_id: criar índice (bu) e (bu, status) na migration.
  9. Queries de dossiê (ativo/contrato): garantir index em (bu, ativo_id) e (bu, contrato_id).
  10. Evitar N+1: usar JOINs ou Promise.all para consultas paralelas independentes.
  `);
}

// ── main ──────────────────────────────────────────────────────────────────────

async function main() {
  console.log('\n╔══════════════════════════════════════════════════════════════════════╗');
  console.log('║     DB:PERFORMANCE-REPORT — Base Instalada (Somente Leitura)        ║');
  console.log('╚══════════════════════════════════════════════════════════════════════╝');

  try {
    await db.raw('SELECT 1');
  } catch (e) {
    console.error('Não foi possível conectar ao banco.');
    process.exit(1);
  }

  await reportTableSizes();
  await reportIndexes();
  await reportMissingIndexes();
  await reportCriticalQueries();
  await reportPaginationRisk();
  await reportRecommendations();

  section('Relatório concluído');
  console.log('  Para aplicar índices ausentes: npm --prefix backend run db:migrate\n');

  await db.destroy();
}

main().catch((e) => {
  console.error(e);
  process.exit(1);
});
