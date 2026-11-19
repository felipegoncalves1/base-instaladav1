/**
 * db:diagnostico — Diagnóstico de performance e integridade do banco.
 * Script SOMENTE LEITURA. Não altera dados.
 *
 * Uso: npm --prefix backend run db:diagnostico
 */

import knex from 'knex';
import knexConfig from '../knexfile';
import dotenv from 'dotenv';
import path from 'path';

dotenv.config({ path: path.join(__dirname, '..', '.env') });

const db = knex(knexConfig.development);

// ── helpers ──────────────────────────────────────────────────────────────────

const DIVIDER = '─'.repeat(70);

function header(title: string) {
  console.log(`\n${DIVIDER}`);
  console.log(`  ${title}`);
  console.log(DIVIDER);
}

function ok(msg: string)   { console.log(`  ✅ ${msg}`); }
function warn(msg: string) { console.log(`  ⚠️  ${msg}`); }
function err(msg: string)  { console.log(`  ❌ ${msg}`); }
function info(msg: string) { console.log(`     ${msg}`); }

async function tableExists(table: string): Promise<boolean> {
  return db.schema.hasTable(table);
}

async function indexExists(table: string, indexName: string): Promise<boolean> {
  const [rows] = await db.raw(`SHOW INDEX FROM \`${table}\` WHERE Key_name = ?`, [indexName]);
  return Array.isArray(rows) && rows.length > 0;
}

async function countTable(table: string): Promise<number> {
  const r = await db(table).count('id as c').first();
  return Number((r as any)?.c ?? 0);
}

// ── 1. Tabelas sem índice em business_unit_id ─────────────────────────────────

async function checkBuIndexes() {
  header('1. Tabelas operacionais sem índice em business_unit_id');

  const tables = [
    'clientes', 'projetos', 'cliente_projetos', 'contratos', 'localidades',
    'fabricantes', 'tecnologias', 'tipos_ativo', 'modelos_ativo', 'ativos',
    'base_instalada_ciclos', 'integration_imports', 'escopo_contratado_itens',
    'integration_logs', 'domain_events', 'audit_logs', 'filiais', 'attachments',
  ];

  for (const table of tables) {
    if (!(await tableExists(table))) {
      info(`${table}: tabela não existe (pulando)`);
      continue;
    }
    const hasBu = await db.schema.hasColumn(table, 'business_unit_id');
    if (!hasBu) {
      info(`${table}: não possui coluna business_unit_id`);
      continue;
    }

    const [rows] = await db.raw(
      `SHOW INDEX FROM \`${table}\` WHERE Column_name = 'business_unit_id' AND Seq_in_index = 1`
    );
    if (Array.isArray(rows) && rows.length > 0) {
      ok(`${table} — possui índice em business_unit_id`);
    } else {
      err(`${table} — SEM índice em business_unit_id`);
    }
  }
}

// ── 2. Índices compostos críticos ─────────────────────────────────────────────

async function checkCompositeIndexes() {
  header('2. Índices compostos BU obrigatórios');

  const required: [string, string][] = [
    ['clientes',              'idx_clientes_bu_status'],
    ['clientes',              'idx_clientes_bu_cnpj'],
    ['projetos',              'idx_projetos_bu_status'],
    ['projetos',              'idx_projetos_bu_codigo_projeto'],
    ['cliente_projetos',      'idx_cp_bu_cliente'],
    ['cliente_projetos',      'idx_cp_bu_projeto'],
    ['contratos',             'idx_contratos_bu_status'],
    ['contratos',             'idx_contratos_bu_numero'],
    ['localidades',           'idx_localidades_bu_cliente'],
    ['localidades',           'idx_localidades_bu_status'],
    ['ativos',                'idx_ativos_bu_status'],
    ['ativos',                'idx_ativos_bu_numero_serie'],
    ['base_instalada_ciclos', 'idx_ciclos_bu_status'],
    ['base_instalada_ciclos', 'idx_ciclos_bu_projeto'],
    ['base_instalada_ciclos', 'idx_ciclos_bu_cliente'],
    ['base_instalada_ciclos', 'idx_ciclos_bu_contrato'],
    ['base_instalada_ciclos', 'idx_ciclos_bu_ativo'],
    ['base_instalada_ciclos', 'idx_ciclos_bu_projeto_status'],
    ['base_instalada_ciclos', 'idx_ciclos_bu_ativo_status'],
    ['integration_imports',   'idx_imports_bu'],
    ['integration_logs',      'idx_intlog_bu'],
    ['domain_events',         'idx_de_bu_event_type'],
    ['audit_logs',            'idx_audit_logs_bu_entity'],
    ['audit_logs',            'idx_audit_logs_bu_created_at'],
  ];

  let missing = 0;
  for (const [table, idx] of required) {
    if (!(await tableExists(table))) continue;
    if (await indexExists(table, idx)) {
      ok(`${table}.${idx}`);
    } else {
      err(`${table}.${idx} — AUSENTE`);
      missing++;
    }
  }

  if (missing === 0) {
    ok(`Todos os ${required.length} índices obrigatórios presentes`);
  } else {
    warn(`${missing} índice(s) obrigatório(s) ausentes — execute a migration P3`);
  }
}

// ── 3. Registros órfãos ────────────────────────────────────────────────────────

async function checkOrphans() {
  header('3. Registros órfãos e vínculos inválidos');

  // Contratos sem projeto
  if (await tableExists('contratos') && await tableExists('projetos')) {
    const [r] = await db.raw(`
      SELECT COUNT(*) as c FROM contratos c
      LEFT JOIN projetos p ON p.id = c.projeto_id AND p.deleted_at IS NULL
      WHERE c.deleted_at IS NULL AND p.id IS NULL
    `);
    const n = Number((r as any[])[0]?.c ?? 0);
    n > 0 ? err(`Contratos sem projeto válido: ${n}`) : ok('Contratos — nenhum órfão de projeto');
  }

  // Localidades sem cliente
  if (await tableExists('localidades') && await tableExists('clientes')) {
    const [r] = await db.raw(`
      SELECT COUNT(*) as c FROM localidades l
      LEFT JOIN clientes cl ON cl.id = l.cliente_id AND cl.deleted_at IS NULL
      WHERE l.deleted_at IS NULL AND cl.id IS NULL
    `);
    const n = Number((r as any[])[0]?.c ?? 0);
    n > 0 ? err(`Localidades sem cliente válido: ${n}`) : ok('Localidades — nenhum órfão de cliente');
  }

  // Ciclos sem ativo
  if (await tableExists('base_instalada_ciclos') && await tableExists('ativos')) {
    const [r] = await db.raw(`
      SELECT COUNT(*) as c FROM base_instalada_ciclos bic
      LEFT JOIN ativos a ON a.id = bic.ativo_id AND a.deleted_at IS NULL
      WHERE bic.deleted_at IS NULL AND a.id IS NULL
    `);
    const n = Number((r as any[])[0]?.c ?? 0);
    n > 0 ? err(`Ciclos sem ativo válido: ${n}`) : ok('Ciclos — nenhum órfão de ativo');
  }

  // Ciclos sem projeto (ATIVO/EM_IMPLANTACAO)
  if (await tableExists('base_instalada_ciclos')) {
    const [r] = await db.raw(`
      SELECT COUNT(*) as c FROM base_instalada_ciclos
      WHERE deleted_at IS NULL
        AND situacao = 'ATIVO'
        AND status IN ('ATIVO', 'EM_IMPLANTACAO')
        AND projeto_id IS NULL
    `);
    const n = Number((r as any[])[0]?.c ?? 0);
    n > 0 ? warn(`Ciclos ATIVO/EM_IMPLANTACAO sem projeto: ${n}`) : ok('Ciclos ativos/em_implantacao — todos com projeto');
  }

  // Ciclos sem cliente (ATIVO/EM_IMPLANTACAO)
  if (await tableExists('base_instalada_ciclos')) {
    const [r] = await db.raw(`
      SELECT COUNT(*) as c FROM base_instalada_ciclos
      WHERE deleted_at IS NULL AND situacao = 'ATIVO'
        AND status IN ('ATIVO', 'EM_IMPLANTACAO') AND cliente_id IS NULL
    `);
    const n = Number((r as any[])[0]?.c ?? 0);
    n > 0 ? warn(`Ciclos ATIVO/EM_IMPLANTACAO sem cliente: ${n}`) : ok('Ciclos ativos — todos com cliente');
  }

  // Ciclos sem contrato (ATIVO)
  if (await tableExists('base_instalada_ciclos')) {
    const [r] = await db.raw(`
      SELECT COUNT(*) as c FROM base_instalada_ciclos
      WHERE deleted_at IS NULL AND status = 'ATIVO' AND contrato_id IS NULL
    `);
    const n = Number((r as any[])[0]?.c ?? 0);
    n > 0 ? warn(`Ciclos ATIVO sem contrato: ${n}`) : ok('Ciclos ATIVO — todos com contrato');
  }

  // Ciclos sem localidade (ATIVO/EM_IMPLANTACAO)
  if (await tableExists('base_instalada_ciclos') && await db.schema.hasColumn('base_instalada_ciclos', 'localidade_id')) {
    const [r] = await db.raw(`
      SELECT COUNT(*) as c FROM base_instalada_ciclos
      WHERE deleted_at IS NULL AND situacao = 'ATIVO'
        AND status IN ('ATIVO', 'EM_IMPLANTACAO') AND localidade_id IS NULL
    `);
    const n = Number((r as any[])[0]?.c ?? 0);
    n > 0 ? info(`Ciclos ATIVO/EM_IMPLANTACAO sem localidade: ${n} (pode ser intencional)`) : ok('Ciclos ativos — todos com localidade');
  }
}

// ── 4. Vínculos cross-BU ────────────────────────────────────────────────────────

async function checkCrossBu() {
  header('4. Vínculos cross-BU (ciclos com entidades de outra BU)');

  if (!(await tableExists('base_instalada_ciclos'))) return;

  // Ciclo x Ativo cross-BU
  const [r1] = await db.raw(`
    SELECT COUNT(*) as c FROM base_instalada_ciclos bic
    JOIN ativos a ON a.id = bic.ativo_id
    WHERE bic.deleted_at IS NULL AND bic.business_unit_id <> a.business_unit_id
  `);
  const n1 = Number((r1 as any[])[0]?.c ?? 0);
  n1 > 0 ? err(`Ciclos com ativo de outra BU: ${n1}`) : ok('Ciclos — nenhum ativo de outra BU');

  // Ciclo x Projeto cross-BU
  const [r2] = await db.raw(`
    SELECT COUNT(*) as c FROM base_instalada_ciclos bic
    JOIN projetos p ON p.id = bic.projeto_id
    WHERE bic.deleted_at IS NULL AND p.deleted_at IS NULL
      AND bic.business_unit_id <> p.business_unit_id
  `);
  const n2 = Number((r2 as any[])[0]?.c ?? 0);
  n2 > 0 ? err(`Ciclos com projeto de outra BU: ${n2}`) : ok('Ciclos — nenhum projeto de outra BU');

  // Ciclo x Cliente cross-BU
  const [r3] = await db.raw(`
    SELECT COUNT(*) as c FROM base_instalada_ciclos bic
    JOIN clientes cl ON cl.id = bic.cliente_id
    WHERE bic.deleted_at IS NULL AND cl.deleted_at IS NULL
      AND bic.business_unit_id <> cl.business_unit_id
  `);
  const n3 = Number((r3 as any[])[0]?.c ?? 0);
  n3 > 0 ? err(`Ciclos com cliente de outra BU: ${n3}`) : ok('Ciclos — nenhum cliente de outra BU');

  // Ciclo x Contrato cross-BU
  const [r4] = await db.raw(`
    SELECT COUNT(*) as c FROM base_instalada_ciclos bic
    JOIN contratos co ON co.id = bic.contrato_id
    WHERE bic.deleted_at IS NULL AND co.deleted_at IS NULL
      AND bic.business_unit_id <> co.business_unit_id
  `);
  const n4 = Number((r4 as any[])[0]?.c ?? 0);
  n4 > 0 ? err(`Ciclos com contrato de outra BU: ${n4}`) : ok('Ciclos — nenhum contrato de outra BU');

  // Modelo com fabricante de outra BU
  if (await tableExists('modelos_ativo') && await tableExists('fabricantes')) {
    const [r5] = await db.raw(`
      SELECT COUNT(*) as c FROM modelos_ativo m
      JOIN fabricantes f ON f.id = m.fabricante_id
      WHERE m.deleted_at IS NULL AND f.deleted_at IS NULL
        AND m.business_unit_id <> f.business_unit_id
    `);
    const n5 = Number((r5 as any[])[0]?.c ?? 0);
    n5 > 0 ? err(`Modelos com fabricante de outra BU: ${n5}`) : ok('Modelos — nenhum fabricante de outra BU');
  }
}

// ── 5. Duplicidades por BU ─────────────────────────────────────────────────────

async function checkDuplicates() {
  header('5. Duplicidades que deveriam ser únicas por BU');

  // CNPJ duplicado por BU (em clientes ativos)
  if (await tableExists('clientes')) {
    const [r] = await db.raw(`
      SELECT COUNT(*) as c FROM (
        SELECT business_unit_id, cnpj, COUNT(*) as n
        FROM clientes WHERE deleted_at IS NULL
        GROUP BY business_unit_id, cnpj
        HAVING COUNT(*) > 1
      ) sub
    `);
    const n = Number((r as any[])[0]?.c ?? 0);
    n > 0 ? warn(`CNPJ duplicado na mesma BU: ${n} combinações`) : ok('Clientes — CNPJ único por BU');
  }

  // codigo_projeto duplicado por BU (em projetos ativos)
  if (await tableExists('projetos')) {
    const [r] = await db.raw(`
      SELECT COUNT(*) as c FROM (
        SELECT business_unit_id, codigo_projeto, COUNT(*) as n
        FROM projetos WHERE deleted_at IS NULL
        GROUP BY business_unit_id, codigo_projeto
        HAVING COUNT(*) > 1
      ) sub
    `);
    const n = Number((r as any[])[0]?.c ?? 0);
    n > 0 ? warn(`codigo_projeto duplicado na mesma BU: ${n} combinações`) : ok('Projetos — codigo_projeto único por BU');
  }

  // cliente_projetos duplicado ativo
  if (await tableExists('cliente_projetos')) {
    const [r] = await db.raw(`
      SELECT COUNT(*) as c FROM (
        SELECT business_unit_id, cliente_id, projeto_id, COUNT(*) as n
        FROM cliente_projetos WHERE deleted_at IS NULL AND ativo = 1
        GROUP BY business_unit_id, cliente_id, projeto_id
        HAVING COUNT(*) > 1
      ) sub
    `);
    const n = Number((r as any[])[0]?.c ?? 0);
    n > 0 ? err(`cliente_projetos ativo duplicado na mesma BU: ${n} combinações`) : ok('cliente_projetos — sem duplicidade ativa por BU');
  }

  // número_serie duplicado por BU (ativos ativos)
  if (await tableExists('ativos')) {
    const [r] = await db.raw(`
      SELECT COUNT(*) as c FROM (
        SELECT business_unit_id, numero_serie, COUNT(*) as n
        FROM ativos WHERE deleted_at IS NULL AND numero_serie IS NOT NULL
        GROUP BY business_unit_id, numero_serie
        HAVING COUNT(*) > 1
      ) sub
    `);
    const n = Number((r as any[])[0]?.c ?? 0);
    n > 0 ? warn(`numero_serie duplicado na mesma BU: ${n} combinações`) : ok('Ativos — numero_serie único por BU');
  }
}

// ── 6. Contagem e tamanho das tabelas ─────────────────────────────────────────

async function checkTableSizes() {
  header('6. Contagem de registros por tabela');

  const tables = [
    'clientes', 'projetos', 'contratos', 'cliente_projetos',
    'localidades', 'fabricantes', 'tecnologias', 'tipos_ativo',
    'modelos_ativo', 'ativos', 'base_instalada_ciclos',
    'integration_imports', 'escopo_contratado_itens', 'integration_logs',
    'domain_events', 'audit_logs', 'attachments', 'filiais',
  ];

  for (const table of tables) {
    if (!(await tableExists(table))) continue;
    try {
      const count = await countTable(table);
      const level = count > 50000 ? err : count > 10000 ? warn : ok;
      level(`${table}: ${count.toLocaleString('pt-BR')} registros`);
    } catch {
      info(`${table}: erro ao contar`);
    }
  }
}

// ── 7. Ciclos sem registros de estado esperados ────────────────────────────────

async function checkCicloIntegrity() {
  header('7. Integridade dos ciclos (máquina de estados)');

  if (!(await tableExists('base_instalada_ciclos'))) return;

  // Ciclos com situacao ENCERRADO mas status ainda ATIVO/EM_IMPLANTACAO (inconsistência)
  const [r1] = await db.raw(`
    SELECT COUNT(*) as c FROM base_instalada_ciclos
    WHERE deleted_at IS NULL AND situacao = 'ENCERRADO'
      AND status IN ('ATIVO', 'EM_IMPLANTACAO', 'PENDENTE', 'EM_PROCESSO_DEVOLUCAO')
  `);
  const n1 = Number((r1 as any[])[0]?.c ?? 0);
  n1 > 0 ? err(`Ciclos ENCERRADOS com status incoerente: ${n1}`) : ok('Ciclos — situacao/status coerentes');

  // Ciclos ATIVOS sem nenhuma BU válida
  const [r2] = await db.raw(`
    SELECT COUNT(*) as c FROM base_instalada_ciclos bic
    LEFT JOIN business_units bu ON bu.id = bic.business_unit_id
    WHERE bic.deleted_at IS NULL AND bu.id IS NULL
  `);
  const n2 = Number((r2 as any[])[0]?.c ?? 0);
  n2 > 0 ? err(`Ciclos sem BU válida: ${n2}`) : ok('Ciclos — todos com BU válida');

  // Múltiplos ciclos ATIVOS (situacao=ATIVO) para o mesmo ativo
  const [r3] = await db.raw(`
    SELECT COUNT(*) as c FROM (
      SELECT ativo_id, COUNT(*) as n
      FROM base_instalada_ciclos
      WHERE deleted_at IS NULL AND situacao = 'ATIVO'
      GROUP BY ativo_id HAVING COUNT(*) > 1
    ) sub
  `);
  const n3 = Number((r3 as any[])[0]?.c ?? 0);
  n3 > 0 ? err(`Ativos com múltiplos ciclos ATIVOS (situacao=ATIVO): ${n3}`) : ok('Ciclos — sem múltiplos ciclos ativos por ativo');
}

// ── main ──────────────────────────────────────────────────────────────────────

async function main() {
  console.log('\n╔══════════════════════════════════════════════════════════════════════╗');
  console.log('║     DB:DIAGNOSTICO — Base Instalada (Somente Leitura)               ║');
  console.log('╚══════════════════════════════════════════════════════════════════════╝');

  try {
    await db.raw('SELECT 1');
    ok('Conexão com banco estabelecida');
  } catch (e) {
    err('Não foi possível conectar ao banco');
    console.error(e);
    process.exit(1);
  }

  await checkBuIndexes();
  await checkCompositeIndexes();
  await checkOrphans();
  await checkCrossBu();
  await checkDuplicates();
  await checkTableSizes();
  await checkCicloIntegrity();

  header('Diagnóstico concluído');
  console.log('  Execute "npm --prefix backend run db:performance-report" para relatório completo.\n');

  await db.destroy();
}

main().catch((e) => {
  console.error(e);
  process.exit(1);
});
