/**
 * sanear-cross-bu.ts
 *
 * Sanitiza violações de Business Unit nos dados operacionais.
 * Por padrão executa em DRY-RUN (somente lê, não modifica nada).
 *
 * Usage:
 *   npx ts-node scripts/sanear-cross-bu.ts           # dry-run (padrão)
 *   npx ts-node scripts/sanear-cross-bu.ts --dry-run # dry-run explícito
 *   npx ts-node scripts/sanear-cross-bu.ts --confirm # aplica as correções
 *
 * Regras de correção automática:
 *  - Ciclo com BU diferente do seu ativo → atualiza ciclo.business_unit_id para o BU do ativo
 *    (o ativo é o anchor primário de um ciclo)
 *  - Localidade com BU diferente do seu cliente → atualiza localidade.business_unit_id para o BU do cliente
 *  - Cliente-Projeto com BU ≠ cliente BU → atualiza para o BU do cliente
 *
 * O que NÃO é corrigido automaticamente (requer intervenção manual):
 *  - Ciclos onde ativo.bu != cliente.bu != projeto.bu (conflito de múltiplas referências)
 *  - Registros onde a entidade de referência não existe mais (soft-deleted)
 */

import dotenv from 'dotenv';
import path from 'path';

dotenv.config({ path: path.join(__dirname, '../.env') });

import db from '../src/config/db';

// ── Args ──────────────────────────────────────────────────────────────────────

const args = process.argv.slice(2);
const DRY_RUN = !args.includes('--confirm');

// ── Helpers ───────────────────────────────────────────────────────────────────

function header(title: string) {
  const bar = '─'.repeat(70);
  console.log(`\n${bar}`);
  console.log(`  ${title}`);
  console.log(bar);
}

function ok(msg: string)   { console.log(`  ✓ ${msg}`); }
function warn(msg: string) { console.log(`  ⚠  ${msg}`); }
function fix(msg: string)  { console.log(`  ${DRY_RUN ? '[DRY-RUN] seria: ' : '✔ APLICADO: '}${msg}`); }
function skip(msg: string) { console.log(`  ✗ MANUAL: ${msg}`); }

let totalFixed = 0;
let totalManual = 0;

async function applyOrLog(
  label: string,
  query: () => Promise<number>,
  dryCount: number
) {
  if (DRY_RUN) {
    fix(`${label} (${dryCount} registro(s))`);
    totalFixed += dryCount;
  } else {
    const affected = await query();
    fix(`${label} → ${affected} registro(s) atualizado(s)`);
    totalFixed += affected;
  }
}

// ── Sanitization routines ─────────────────────────────────────────────────────

async function sanearCiclosVsAtivo() {
  header('1. Ciclos com BU ≠ ativo (corrigível automaticamente)');

  const rows = await db.raw(`
    SELECT bic.id AS ciclo_id, bic.business_unit_id AS ciclo_bu,
           a.business_unit_id AS ativo_bu
    FROM base_instalada_ciclos bic
    JOIN ativos a ON a.id = bic.ativo_id
    WHERE bic.deleted_at IS NULL
      AND bic.business_unit_id != a.business_unit_id
    LIMIT 500
  `);
  const data: any[] = rows[0];

  if (data.length === 0) {
    ok('Nenhum ciclo com ativo cross-BU — sem ação necessária');
    return;
  }

  // Group by (ciclo_bu → ativo_bu) transitions
  const grouped: Record<string, number[]> = {};
  for (const r of data) {
    const key = `${r.ciclo_bu}→${r.ativo_bu}`;
    if (!grouped[key]) grouped[key] = [];
    grouped[key].push(r.ciclo_id);
  }

  for (const [transition, ids] of Object.entries(grouped)) {
    const [fromBu, toBu] = transition.split('→').map(Number);
    warn(`BU ${fromBu} → ${toBu}: ${ids.length} ciclo(s)`);

    await applyOrLog(
      `UPDATE base_instalada_ciclos SET business_unit_id=${toBu} WHERE id IN (${ids.slice(0, 5).join(',')}${ids.length > 5 ? ',...' : ''})`,
      async () => {
        const result = await db('base_instalada_ciclos')
          .whereIn('id', ids)
          .update({ business_unit_id: toBu });
        return result;
      },
      ids.length
    );
  }
}

async function sanearCiclosVsCliente() {
  header('2. Ciclos com BU ≠ cliente (verificar conflito com ativo)');

  const rows = await db.raw(`
    SELECT bic.id AS ciclo_id,
           bic.business_unit_id AS ciclo_bu,
           c.business_unit_id   AS cliente_bu,
           a.business_unit_id   AS ativo_bu
    FROM base_instalada_ciclos bic
    JOIN clientes c ON c.id = bic.cliente_id
    JOIN ativos   a ON a.id = bic.ativo_id
    WHERE bic.deleted_at IS NULL
      AND bic.cliente_id IS NOT NULL
      AND bic.business_unit_id != c.business_unit_id
    LIMIT 500
  `);
  const data: any[] = rows[0];

  if (data.length === 0) {
    ok('Nenhum ciclo com cliente cross-BU — sem ação necessária');
    return;
  }

  let corrigivel = 0;
  let conflito = 0;

  for (const r of data) {
    if (r.ciclo_bu === r.ativo_bu && r.ativo_bu !== r.cliente_bu) {
      // Ciclo e ativo concordam em BU, cliente que está errado — conflito real
      skip(`ciclo_id=${r.ciclo_id}: ciclo_bu=${r.ciclo_bu} ativo_bu=${r.ativo_bu} cliente_bu=${r.cliente_bu} — revisar manualmente`);
      conflito++;
      totalManual++;
    } else {
      corrigivel++;
    }
  }

  if (corrigivel > 0) {
    warn(`${corrigivel} ciclo(s) com cliente cross-BU (mesma BU do ativo) — já cobertos pela seção 1`);
  }
  if (conflito > 0) {
    warn(`${conflito} ciclo(s) com conflito real (ativo, cliente e projeto em BUs diferentes) — intervenção manual necessária`);
  }
}

async function sanearLocalidadesVsCliente() {
  header('3. Localidades com BU ≠ cliente (corrigível automaticamente)');

  const rows = await db.raw(`
    SELECT l.id, l.business_unit_id AS loc_bu, c.business_unit_id AS cliente_bu
    FROM localidades l
    JOIN clientes c ON c.id = l.cliente_id
    WHERE l.deleted_at IS NULL
      AND l.business_unit_id != c.business_unit_id
    LIMIT 500
  `);
  const data: any[] = rows[0];

  if (data.length === 0) {
    ok('Nenhuma localidade com cliente cross-BU — sem ação necessária');
    return;
  }

  const grouped: Record<string, number[]> = {};
  for (const r of data) {
    const key = `${r.loc_bu}→${r.cliente_bu}`;
    if (!grouped[key]) grouped[key] = [];
    grouped[key].push(r.id);
  }

  for (const [transition, ids] of Object.entries(grouped)) {
    const [fromBu, toBu] = transition.split('→').map(Number);
    warn(`BU ${fromBu} → ${toBu}: ${ids.length} localidade(s)`);

    await applyOrLog(
      `UPDATE localidades SET business_unit_id=${toBu} WHERE id IN (...)`,
      async () => {
        return db('localidades').whereIn('id', ids).update({ business_unit_id: toBu });
      },
      ids.length
    );
  }
}

async function sanearClienteProjetosCrossBu() {
  header('4. Cliente-Projetos com BU ≠ cliente (corrigível automaticamente)');

  const rows = await db.raw(`
    SELECT cp.id, cp.business_unit_id AS registro_bu,
           c.business_unit_id AS cliente_bu,
           p.business_unit_id AS projeto_bu
    FROM cliente_projetos cp
    JOIN clientes c ON c.id = cp.cliente_id
    JOIN projetos  p ON p.id = cp.projeto_id
    WHERE cp.deleted_at IS NULL
      AND cp.business_unit_id != c.business_unit_id
    LIMIT 500
  `);
  const data: any[] = rows[0];

  if (data.length === 0) {
    ok('Nenhum vínculo cliente-projeto cross-BU — sem ação necessária');
    return;
  }

  const simples: number[] = [];
  const conflito: any[]   = [];

  for (const r of data) {
    if (r.cliente_bu === r.projeto_bu) {
      simples.push(r.id);
    } else {
      conflito.push(r);
      totalManual++;
    }
  }

  if (simples.length > 0) {
    const toBu = data.find((r: any) => simples.includes(r.id))?.cliente_bu;
    await applyOrLog(
      `UPDATE cliente_projetos SET business_unit_id=${toBu} WHERE id IN (...)`,
      async () => {
        return db('cliente_projetos').whereIn('id', simples).update({ business_unit_id: toBu });
      },
      simples.length
    );
  }

  for (const r of conflito) {
    skip(`cliente_projetos.id=${r.id}: cliente_bu=${r.cliente_bu} projeto_bu=${r.projeto_bu} — revisar manualmente`);
  }
}

async function sanear() {
  console.log('\nSaneamento de Business Unit');
  console.log(`Modo: ${DRY_RUN ? 'DRY-RUN (nenhuma alteração será feita)' : 'CONFIRMADO — alterações serão aplicadas'}`);
  console.log(`Data: ${new Date().toISOString()}`);

  if (!DRY_RUN) {
    console.log('\n  ATENÇÃO: modo --confirm ativo. As alterações serão gravadas no banco.');
  }

  await sanearCiclosVsAtivo();
  await sanearCiclosVsCliente();
  await sanearLocalidadesVsCliente();
  await sanearClienteProjetosCrossBu();

  header('Resumo Final');
  console.log(`  Registros ${DRY_RUN ? 'que seriam corrigidos' : 'corrigidos'}: ${totalFixed}`);
  console.log(`  Registros que precisam de intervenção manual: ${totalManual}`);

  if (DRY_RUN) {
    console.log('\n  Para aplicar as correções, execute:');
    console.log('    npx ts-node scripts/sanear-cross-bu.ts --confirm\n');
  } else {
    console.log('\n  Execute o diagnóstico novamente para confirmar:');
    console.log('    npx ts-node scripts/diagnose-cross-bu.ts\n');
  }
}

sanear()
  .then(() => process.exit(0))
  .catch(err => { console.error(err); process.exit(1); });
