/**
 * diagnose-cross-bu.ts
 *
 * Diagnoses Business Unit integrity across all operational tables.
 *
 * Usage:
 *   npx ts-node scripts/diagnose-cross-bu.ts
 *
 * Reports:
 *  - Ciclos where related entities (cliente / projeto / contrato / localidade / ativo) belong to a different BU
 *  - Cliente_projetos with cross-BU (cliente.bu != record.bu OR projeto.bu != record.bu)
 *  - Audit_logs with null business_unit_id on operational actions (post-migration)
 */

import dotenv from 'dotenv';
import path from 'path';

dotenv.config({ path: path.join(__dirname, '../.env') });

import db from '../src/config/db';

// ── Helpers ───────────────────────────────────────────────────────────────────

function header(title: string) {
  const bar = '─'.repeat(70);
  console.log(`\n${bar}`);
  console.log(`  ${title}`);
  console.log(bar);
}

function ok(msg: string) { console.log(`  ✓ ${msg}`); }
function warn(msg: string) { console.log(`  ⚠  ${msg}`); }
function info(msg: string) { console.log(`  ℹ  ${msg}`); }

// ── Queries ───────────────────────────────────────────────────────────────────

async function diagnose() {
  console.log('\nDiagnóstico de Business Unit — Relatório de Integridade');
  console.log(`Gerado em: ${new Date().toISOString()}`);

  // ── 1. Tables without any BU set (sanity check — all should be 0) ──────────

  header('1. Registros sem business_unit_id (deve ser 0 para NOT NULL)');

  const tablesCheck: Array<{ table: string; alias: string }> = [
    { table: 'clientes',             alias: 'Clientes'             },
    { table: 'projetos',             alias: 'Projetos'             },
    { table: 'contratos',            alias: 'Contratos'            },
    { table: 'cliente_projetos',     alias: 'Cliente-Projetos'     },
    { table: 'localidades',          alias: 'Localidades'          },
    { table: 'fabricantes',          alias: 'Fabricantes'          },
    { table: 'tecnologias',          alias: 'Tecnologias'          },
    { table: 'tipos_ativo',          alias: 'Tipos de Ativo'       },
    { table: 'modelos_ativo',        alias: 'Modelos de Ativo'     },
    { table: 'ativos',               alias: 'Ativos'               },
    { table: 'base_instalada_ciclos',alias: 'Ciclos'               },
    { table: 'integration_imports',  alias: 'Integration Imports'  },
    { table: 'escopo_contratado_itens', alias: 'Escopo Contratado' },
  ];

  for (const { table, alias } of tablesCheck) {
    try {
      const [row] = await db.raw(
        `SELECT COUNT(*) AS cnt FROM \`${table}\` WHERE business_unit_id IS NULL`
      );
      const cnt = Number(row[0]?.cnt ?? 0);
      if (cnt === 0) {
        ok(`${alias}: nenhum registro sem BU`);
      } else {
        warn(`${alias}: ${cnt} registro(s) sem business_unit_id`);
      }
    } catch (e: any) {
      info(`${alias}: não foi possível verificar — ${e.message}`);
    }
  }

  // ── 2. Audit logs com business_unit_id null em ações operacionais ──────────

  header('2. Audit logs operacionais sem business_unit_id (pós-migração)');

  const OPERATIONAL_ACTIONS = [
    'criacao_cliente', 'edicao_cliente', 'inativacao_cliente',
    'vinculo_cliente_projeto', 'remocao_vinculo_cliente_projeto',
    'vinculo_cliente_contrato', 'remocao_vinculo_cliente_contrato',
    'criacao_projeto', 'edicao_projeto', 'cancelamento_projeto',
    'vinculo_projeto_cliente', 'remocao_vinculo_projeto_cliente',
    'criacao_contrato', 'edicao_contrato', 'cancelamento_contrato',
    'criacao_localidade', 'edicao_localidade', 'exclusao_localidade',
    'criacao_ativo', 'edicao_ativo', 'baixa_ativo',
    'criacao_ciclo', 'edicao_ciclo', 'encerramento_ciclo',
    'cancelamento_ciclo', 'transicao_status_ciclo',
    'criacao_filial', 'edicao_filial', 'remocao_filial',
  ];

  try {
    const hasColumn = await db.schema.hasColumn('audit_logs', 'business_unit_id');
    if (!hasColumn) {
      warn('Coluna business_unit_id ainda não existe em audit_logs — execute a migration primeiro.');
    } else {
      const rows = await db('audit_logs')
        .whereIn('action', OPERATIONAL_ACTIONS)
        .whereNull('business_unit_id')
        .count('id as cnt')
        .first() as any;

      const cnt = Number(rows?.cnt ?? 0);
      if (cnt === 0) {
        ok('Todos os audit logs operacionais possuem business_unit_id');
      } else {
        warn(`${cnt} audit log(s) operacional(is) sem business_unit_id (gerados antes da migração — normal)`);
      }
    }
  } catch (e: any) {
    info(`audit_logs: ${e.message}`);
  }

  // ── 3. Ciclos com cross-BU em cliente ─────────────────────────────────────

  header('3. Ciclos com cliente de BU diferente (violação cross-BU)');

  try {
    const rows = await db.raw(`
      SELECT bic.id AS ciclo_id, bic.ciclo_codigo,
             bic.business_unit_id AS ciclo_bu,
             c.business_unit_id   AS cliente_bu,
             bic.cliente_id
      FROM base_instalada_ciclos bic
      JOIN clientes c ON c.id = bic.cliente_id
      WHERE bic.deleted_at IS NULL
        AND bic.cliente_id IS NOT NULL
        AND bic.business_unit_id != c.business_unit_id
      LIMIT 200
    `);
    const data: any[] = rows[0];
    if (data.length === 0) {
      ok('Nenhum ciclo com cliente cross-BU');
    } else {
      warn(`${data.length} ciclo(s) com cliente de BU diferente:`);
      data.forEach(r => console.log(
        `    ciclo_id=${r.ciclo_id} (${r.ciclo_codigo}) | ciclo_bu=${r.ciclo_bu} | cliente_id=${r.cliente_id} | cliente_bu=${r.cliente_bu}`
      ));
    }
  } catch (e: any) {
    info(`Verificação ciclo×cliente: ${e.message}`);
  }

  // ── 4. Ciclos com cross-BU em projeto ─────────────────────────────────────

  header('4. Ciclos com projeto de BU diferente (violação cross-BU)');

  try {
    const rows = await db.raw(`
      SELECT bic.id AS ciclo_id, bic.ciclo_codigo,
             bic.business_unit_id AS ciclo_bu,
             p.business_unit_id   AS projeto_bu,
             bic.projeto_id
      FROM base_instalada_ciclos bic
      JOIN projetos p ON p.id = bic.projeto_id
      WHERE bic.deleted_at IS NULL
        AND bic.projeto_id IS NOT NULL
        AND bic.business_unit_id != p.business_unit_id
      LIMIT 200
    `);
    const data: any[] = rows[0];
    if (data.length === 0) {
      ok('Nenhum ciclo com projeto cross-BU');
    } else {
      warn(`${data.length} ciclo(s) com projeto de BU diferente:`);
      data.forEach(r => console.log(
        `    ciclo_id=${r.ciclo_id} (${r.ciclo_codigo}) | ciclo_bu=${r.ciclo_bu} | projeto_id=${r.projeto_id} | projeto_bu=${r.projeto_bu}`
      ));
    }
  } catch (e: any) {
    info(`Verificação ciclo×projeto: ${e.message}`);
  }

  // ── 5. Ciclos com cross-BU em contrato ────────────────────────────────────

  header('5. Ciclos com contrato de BU diferente (violação cross-BU)');

  try {
    const rows = await db.raw(`
      SELECT bic.id AS ciclo_id, bic.ciclo_codigo,
             bic.business_unit_id AS ciclo_bu,
             c.business_unit_id   AS contrato_bu,
             bic.contrato_id
      FROM base_instalada_ciclos bic
      JOIN contratos c ON c.id = bic.contrato_id
      WHERE bic.deleted_at IS NULL
        AND bic.contrato_id IS NOT NULL
        AND bic.business_unit_id != c.business_unit_id
      LIMIT 200
    `);
    const data: any[] = rows[0];
    if (data.length === 0) {
      ok('Nenhum ciclo com contrato cross-BU');
    } else {
      warn(`${data.length} ciclo(s) com contrato de BU diferente:`);
      data.forEach(r => console.log(
        `    ciclo_id=${r.ciclo_id} | ciclo_bu=${r.ciclo_bu} | contrato_id=${r.contrato_id} | contrato_bu=${r.contrato_bu}`
      ));
    }
  } catch (e: any) {
    info(`Verificação ciclo×contrato: ${e.message}`);
  }

  // ── 6. Ciclos com cross-BU em localidade ──────────────────────────────────

  header('6. Ciclos com localidade de BU diferente (violação cross-BU)');

  try {
    const rows = await db.raw(`
      SELECT bic.id AS ciclo_id, bic.ciclo_codigo,
             bic.business_unit_id AS ciclo_bu,
             l.business_unit_id   AS localidade_bu,
             bic.localidade_id
      FROM base_instalada_ciclos bic
      JOIN localidades l ON l.id = bic.localidade_id
      WHERE bic.deleted_at IS NULL
        AND bic.localidade_id IS NOT NULL
        AND bic.business_unit_id != l.business_unit_id
      LIMIT 200
    `);
    const data: any[] = rows[0];
    if (data.length === 0) {
      ok('Nenhum ciclo com localidade cross-BU');
    } else {
      warn(`${data.length} ciclo(s) com localidade de BU diferente:`);
      data.forEach(r => console.log(
        `    ciclo_id=${r.ciclo_id} | ciclo_bu=${r.ciclo_bu} | localidade_id=${r.localidade_id} | localidade_bu=${r.localidade_bu}`
      ));
    }
  } catch (e: any) {
    info(`Verificação ciclo×localidade: ${e.message}`);
  }

  // ── 7. Ciclos com cross-BU em ativo ───────────────────────────────────────

  header('7. Ciclos com ativo de BU diferente (violação cross-BU)');

  try {
    const rows = await db.raw(`
      SELECT bic.id AS ciclo_id, bic.ciclo_codigo,
             bic.business_unit_id AS ciclo_bu,
             a.business_unit_id   AS ativo_bu,
             bic.ativo_id
      FROM base_instalada_ciclos bic
      JOIN ativos a ON a.id = bic.ativo_id
      WHERE bic.deleted_at IS NULL
        AND bic.business_unit_id != a.business_unit_id
      LIMIT 200
    `);
    const data: any[] = rows[0];
    if (data.length === 0) {
      ok('Nenhum ciclo com ativo cross-BU');
    } else {
      warn(`${data.length} ciclo(s) com ativo de BU diferente:`);
      data.forEach(r => console.log(
        `    ciclo_id=${r.ciclo_id} | ciclo_bu=${r.ciclo_bu} | ativo_id=${r.ativo_id} | ativo_bu=${r.ativo_bu}`
      ));
    }
  } catch (e: any) {
    info(`Verificação ciclo×ativo: ${e.message}`);
  }

  // ── 8. Cliente-Projetos com cross-BU ──────────────────────────────────────

  header('8. Cliente-Projetos com cross-BU');

  try {
    const rows = await db.raw(`
      SELECT cp.id,
             cp.business_unit_id AS registro_bu,
             c.business_unit_id  AS cliente_bu,
             p.business_unit_id  AS projeto_bu,
             cp.cliente_id, cp.projeto_id
      FROM cliente_projetos cp
      JOIN clientes c  ON c.id  = cp.cliente_id
      JOIN projetos p  ON p.id  = cp.projeto_id
      WHERE cp.deleted_at IS NULL
        AND (
          cp.business_unit_id != c.business_unit_id
          OR cp.business_unit_id != p.business_unit_id
        )
      LIMIT 200
    `);
    const data: any[] = rows[0];
    if (data.length === 0) {
      ok('Nenhum vínculo cliente-projeto cross-BU');
    } else {
      warn(`${data.length} vínculo(s) cliente-projeto cross-BU:`);
      data.forEach(r => console.log(
        `    id=${r.id} | registro_bu=${r.registro_bu} | cliente_bu=${r.cliente_bu} | projeto_bu=${r.projeto_bu}`
      ));
    }
  } catch (e: any) {
    info(`Verificação cliente_projetos: ${e.message}`);
  }

  // ── 9. Localidades com cliente de BU diferente ────────────────────────────

  header('9. Localidades com cliente de BU diferente');

  try {
    const rows = await db.raw(`
      SELECT l.id, l.nome, l.business_unit_id AS localidade_bu,
             c.business_unit_id AS cliente_bu, l.cliente_id
      FROM localidades l
      JOIN clientes c ON c.id = l.cliente_id
      WHERE l.deleted_at IS NULL
        AND l.business_unit_id != c.business_unit_id
      LIMIT 200
    `);
    const data: any[] = rows[0];
    if (data.length === 0) {
      ok('Nenhuma localidade com cliente cross-BU');
    } else {
      warn(`${data.length} localidade(s) com cliente de BU diferente:`);
      data.forEach(r => console.log(
        `    localidade_id=${r.id} (${r.nome}) | loc_bu=${r.localidade_bu} | cliente_bu=${r.cliente_bu}`
      ));
    }
  } catch (e: any) {
    info(`Verificação localidade×cliente: ${e.message}`);
  }

  // ── Summary ────────────────────────────────────────────────────────────────

  header('Resumo');
  info('Execute com --dry-run ao rodar sanear-cross-bu.ts para ver o plano de correção.');
  info('Execute com --confirm ao rodar sanear-cross-bu.ts para aplicar as correções.');

  console.log('');
}

diagnose()
  .then(() => process.exit(0))
  .catch(err => { console.error(err); process.exit(1); });
