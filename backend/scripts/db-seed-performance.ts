/**
 * db:seed-performance — Geração de massa controlada para testes de performance.
 *
 * NUNCA executar em produção. Use apenas em ambientes locais ou homologação.
 *
 * Uso:
 *   npm --prefix backend run db:seed-performance
 *   npm --prefix backend run db:seed-performance -- --clientes 100 --projetos 500 --ativos 10000 --ciclos 50000
 *
 * Parâmetros (com defaults seguros para ambiente local):
 *   --clientes  <n>   Número de clientes a criar  (default: 50)
 *   --projetos  <n>   Número de projetos a criar  (default: 100)
 *   --ativos    <n>   Número de ativos a criar    (default: 1000)
 *   --ciclos    <n>   Número de ciclos a criar    (default: 5000)
 *   --bu-id     <id>  Business Unit alvo          (default: 1)
 *   --dry-run         Não insere, apenas exibe o plano
 */

import knex from 'knex';
import knexConfig from '../knexfile';
import dotenv from 'dotenv';
import path from 'path';

dotenv.config({ path: path.join(__dirname, '..', '.env') });

const db = knex(knexConfig.development);

// ── Arg parsing ───────────────────────────────────────────────────────────────

function getArg(name: string, fallback: number): number {
  const idx = process.argv.indexOf(`--${name}`);
  if (idx !== -1 && process.argv[idx + 1]) return parseInt(process.argv[idx + 1], 10);
  return fallback;
}

const NUM_CLIENTES = getArg('clientes', 50);
const NUM_PROJETOS = getArg('projetos', 100);
const NUM_ATIVOS   = getArg('ativos', 1000);
const NUM_CICLOS   = getArg('ciclos', 5000);
const BU_ID        = getArg('bu-id', 1);
const DRY_RUN      = process.argv.includes('--dry-run');

// ── Helpers ───────────────────────────────────────────────────────────────────

let seqCounter = 1;
function seq() { return seqCounter++; }
function rnd(max: number) { return Math.floor(Math.abs(Math.sin(seqCounter * 13.7) * 1e9) % max); }
function rndFrom<T>(arr: T[]): T { return arr[rnd(arr.length)]; }

function pad(n: number, len = 6) { return String(n).padStart(len, '0'); }

function chunkArray<T>(arr: T[], size: number): T[][] {
  const chunks: T[][] = [];
  for (let i = 0; i < arr.length; i += size) chunks.push(arr.slice(i, i + size));
  return chunks;
}

// ── Guard: verificar ambiente ─────────────────────────────────────────────────

async function guardEnv() {
  const nodeEnv = process.env.NODE_ENV ?? 'development';
  if (nodeEnv === 'production') {
    console.error('❌  SEGURANÇA: db:seed-performance NUNCA deve ser executado em produção!');
    process.exit(1);
  }

  // Tentar detectar produção pelo DB host
  const dbHost = process.env.DB_HOST ?? '';
  const productionPatterns = ['prod', 'prd', 'live'];
  if (productionPatterns.some(p => dbHost.toLowerCase().includes(p))) {
    console.error(`❌  Host de banco parece produção (${dbHost}). Abortando.`);
    process.exit(1);
  }

  // Verificar BU existe
  const bu = await db('business_units').where('id', BU_ID).first();
  if (!bu) {
    console.error(`❌  Business Unit id=${BU_ID} não encontrada.`);
    process.exit(1);
  }
  console.log(`✅  Ambiente: ${nodeEnv} | DB: ${dbHost} | BU: ${(bu as any).name ?? BU_ID}`);
}

// ── Seed fabricantes base ─────────────────────────────────────────────────────

async function ensureCadastrosBase() {
  // Verificar se já existe fabricante/tecnologia/tipo_ativo para a BU
  const fabCount = await db('fabricantes').where({ business_unit_id: BU_ID }).whereNull('deleted_at').count('id as c').first();
  if (Number((fabCount as any)?.c ?? 0) === 0) {
    await db('fabricantes').insert([
      { business_unit_id: BU_ID, nome: 'Fabricante PERF-A', status: 'ATIVO' },
      { business_unit_id: BU_ID, nome: 'Fabricante PERF-B', status: 'ATIVO' },
    ]);
    console.log('  ✅ Fabricantes base criados');
  }

  const tecCount = await db('tecnologias').where({ business_unit_id: BU_ID }).whereNull('deleted_at').count('id as c').first();
  if (Number((tecCount as any)?.c ?? 0) === 0) {
    await db('tecnologias').insert([
      { business_unit_id: BU_ID, nome: 'Tecnologia PERF-A', status: 'ATIVO' },
      { business_unit_id: BU_ID, nome: 'Tecnologia PERF-B', status: 'ATIVO' },
    ]);
    console.log('  ✅ Tecnologias base criadas');
  }

  const tipoCount = await db('tipos_ativo').where({ business_unit_id: BU_ID }).whereNull('deleted_at').count('id as c').first();
  if (Number((tipoCount as any)?.c ?? 0) === 0) {
    await db('tipos_ativo').insert([
      { business_unit_id: BU_ID, nome: 'Tipo PERF-A', status: 'ATIVO' },
      { business_unit_id: BU_ID, nome: 'Tipo PERF-B', status: 'ATIVO' },
    ]);
    console.log('  ✅ Tipos de ativo base criados');
  }
}

// ── Seeding ───────────────────────────────────────────────────────────────────

async function seedClientes(): Promise<number[]> {
  console.log(`\n  Criando ${NUM_CLIENTES} clientes...`);
  const ids: number[] = [];
  const BATCH = 200;
  const statuses = ['ATIVO', 'INATIVO'];

  for (let i = 0; i < NUM_CLIENTES; i += BATCH) {
    const chunk = Math.min(BATCH, NUM_CLIENTES - i);
    const rows = Array.from({ length: chunk }, (_, j) => {
      const n = i + j + 1;
      seq();
      return {
        business_unit_id: BU_ID,
        razao_social:     `Cliente Performance ${pad(n)}`,
        nome_fantasia:    `CP-${pad(n)}`,
        cnpj:             `${pad(n, 14)}`,
        endereco:         `Rua Performance ${n}, 100`,
        codigo_terceiros: `CPT-${pad(n)}`,
        status:           n % 10 === 0 ? 'INATIVO' : 'ATIVO',
        created_at:       new Date(),
        updated_at:       new Date(),
      };
    });

    if (!DRY_RUN) {
      const inserted = await db('clientes').insert(rows);
      // Get the inserted IDs
      const startId = Number(inserted[0]);
      for (let k = 0; k < rows.length; k++) ids.push(startId + k);
    } else {
      console.log(`    [DRY-RUN] Inseriria ${rows.length} clientes`);
    }
  }

  if (!DRY_RUN) {
    const dbIds = await db('clientes').where({ business_unit_id: BU_ID }).whereNull('deleted_at').orderBy('id', 'desc').limit(NUM_CLIENTES).pluck('id');
    return dbIds as number[];
  }
  return [1];
}

async function seedProjetos(): Promise<number[]> {
  console.log(`  Criando ${NUM_PROJETOS} projetos...`);
  const ids: number[] = [];
  const BATCH = 200;
  const statuses = ['ATIVO', 'INATIVO', 'PAUSADO', 'ENCERRADO'];

  for (let i = 0; i < NUM_PROJETOS; i += BATCH) {
    const chunk = Math.min(BATCH, NUM_PROJETOS - i);
    const rows = Array.from({ length: chunk }, (_, j) => {
      const n = i + j + 1;
      seq();
      return {
        business_unit_id: BU_ID,
        codigo_projeto:   `PROJ-PERF-${pad(n)}`,
        nome_projeto:     `Projeto Performance ${pad(n)}`,
        segmento:         n % 3 === 0 ? 'Telecom' : 'TI',
        data_inicio:      '2024-01-01',
        status:           n % 20 === 0 ? 'ENCERRADO' : 'ATIVO',
        created_at:       new Date(),
        updated_at:       new Date(),
      };
    });

    if (!DRY_RUN) {
      await db('projetos').insert(rows);
    } else {
      console.log(`    [DRY-RUN] Inseriria ${rows.length} projetos`);
    }
  }

  if (!DRY_RUN) {
    const dbIds = await db('projetos').where({ business_unit_id: BU_ID }).whereNull('deleted_at').orderBy('id', 'desc').limit(NUM_PROJETOS).pluck('id');
    return dbIds as number[];
  }
  return [1];
}

async function seedAtivos(fabricanteIds: number[], modeloIds: number[]): Promise<number[]> {
  console.log(`  Criando ${NUM_ATIVOS} ativos...`);
  const BATCH = 500;
  const statuses = ['ATIVO', 'INATIVO', 'EM_MANUTENCAO', 'DESCARTADO'];

  for (let i = 0; i < NUM_ATIVOS; i += BATCH) {
    const chunk = Math.min(BATCH, NUM_ATIVOS - i);
    const rows = Array.from({ length: chunk }, (_, j) => {
      const n = i + j + 1;
      seq();
      return {
        business_unit_id: BU_ID,
        descricao:         `Ativo Performance ${pad(n)}`,
        numero_serie:      `NS-PERF-${pad(n, 10)}`,
        patrimonio:        n % 2 === 0 ? `PAT-PERF-${pad(n, 8)}` : null,
        fabricante_id:     fabricanteIds.length > 0 ? fabricanteIds[rnd(fabricanteIds.length)] : null,
        modelo_id:         modeloIds.length > 0 ? modeloIds[rnd(modeloIds.length)] : null,
        status:            n % 15 === 0 ? 'EM_MANUTENCAO' : 'ATIVO',
        created_at:        new Date(),
        updated_at:        new Date(),
      };
    });

    if (!DRY_RUN) {
      await db('ativos').insert(rows);
    } else {
      console.log(`    [DRY-RUN] Inseriria ${rows.length} ativos`);
    }

    if ((i + BATCH) % 2000 === 0 || i + BATCH >= NUM_ATIVOS) {
      console.log(`    ${Math.min(i + BATCH, NUM_ATIVOS).toLocaleString('pt-BR')} / ${NUM_ATIVOS.toLocaleString('pt-BR')} ativos...`);
    }
  }

  if (!DRY_RUN) {
    const dbIds = await db('ativos').where({ business_unit_id: BU_ID }).whereNull('deleted_at').orderBy('id', 'desc').limit(NUM_ATIVOS).pluck('id');
    return dbIds as number[];
  }
  return [1];
}

async function seedCiclos(ativoIds: number[], clienteIds: number[], projetoIds: number[]): Promise<void> {
  console.log(`  Criando ${NUM_CICLOS} ciclos...`);
  const BATCH = 500;
  const statuses = ['PENDENTE', 'EM_IMPLANTACAO', 'ATIVO', 'EM_PROCESSO_DEVOLUCAO', 'DEVOLVIDO', 'CANCELADO'];

  let cicloCounter = await db('base_instalada_ciclos').count('id as c').first().then(r => Number((r as any)?.c ?? 0));

  for (let i = 0; i < NUM_CICLOS; i += BATCH) {
    const chunk = Math.min(BATCH, NUM_CICLOS - i);
    const rows = Array.from({ length: chunk }, (_, j) => {
      const n = i + j + 1;
      cicloCounter++;
      seq();
      const status = statuses[rnd(statuses.length)];
      const ativoId = ativoIds[rnd(ativoIds.length)];
      const clienteId = clienteIds.length > 0 ? clienteIds[rnd(clienteIds.length)] : null;
      const projetoId = projetoIds.length > 0 ? projetoIds[rnd(projetoIds.length)] : null;
      const situacao = ['DEVOLVIDO', 'CANCELADO'].includes(status) ? 'ENCERRADO' : 'ATIVO';

      return {
        business_unit_id: BU_ID,
        ciclo_codigo:     `CIC-PERF-${pad(cicloCounter, 10)}`,
        ativo_id:         ativoId,
        cliente_id:       clienteId,
        projeto_id:       projetoId,
        status,
        situacao,
        monitoramento:    0,
        motivo_monitoramento: 'OUTRO',
        troca_tecnica:    0,
        data_inicio:      '2024-01-01',
        created_at:       new Date(),
        updated_at:       new Date(),
      };
    });

    if (!DRY_RUN) {
      await db('base_instalada_ciclos').insert(rows);
    } else {
      console.log(`    [DRY-RUN] Inseriria ${rows.length} ciclos`);
    }

    if ((i + BATCH) % 5000 === 0 || i + BATCH >= NUM_CICLOS) {
      console.log(`    ${Math.min(i + BATCH, NUM_CICLOS).toLocaleString('pt-BR')} / ${NUM_CICLOS.toLocaleString('pt-BR')} ciclos...`);
    }
  }
}

// ── main ──────────────────────────────────────────────────────────────────────

async function main() {
  console.log('\n╔══════════════════════════════════════════════════════════════════════╗');
  console.log('║     DB:SEED-PERFORMANCE — Base Instalada (APENAS DEV/HOMOLOGAÇÃO)   ║');
  console.log('╚══════════════════════════════════════════════════════════════════════╝');

  console.log(`\n  Plano de execução:`);
  console.log(`    Business Unit: ${BU_ID}`);
  console.log(`    Clientes:      ${NUM_CLIENTES.toLocaleString('pt-BR')}`);
  console.log(`    Projetos:      ${NUM_PROJETOS.toLocaleString('pt-BR')}`);
  console.log(`    Ativos:        ${NUM_ATIVOS.toLocaleString('pt-BR')}`);
  console.log(`    Ciclos:        ${NUM_CICLOS.toLocaleString('pt-BR')}`);
  console.log(`    Modo:          ${DRY_RUN ? 'DRY-RUN (sem inserção)' : 'EXECUÇÃO REAL'}`);

  if (DRY_RUN) {
    console.log('\n  Modo dry-run ativado. Nenhum dado será inserido.\n');
  }

  await guardEnv();
  await ensureCadastrosBase();

  // Buscar IDs existentes de fabricantes e modelos
  const fabricanteIds = await db('fabricantes').where({ business_unit_id: BU_ID }).whereNull('deleted_at').pluck('id') as number[];
  const modeloIds = await db('modelos_ativo').where({ business_unit_id: BU_ID }).whereNull('deleted_at').pluck('id') as number[];

  const t0 = Date.now();

  const clienteIds = await seedClientes();
  const projetoIds = await seedProjetos();
  const ativoIds = await seedAtivos(fabricanteIds, modeloIds);
  await seedCiclos(ativoIds, clienteIds, projetoIds);

  const elapsed = ((Date.now() - t0) / 1000).toFixed(1);

  console.log(`\n  ✅ Massa de performance criada em ${elapsed}s`);
  if (!DRY_RUN) {
    const total = await db('base_instalada_ciclos').where({ business_unit_id: BU_ID }).count('id as c').first();
    console.log(`  Total de ciclos na BU ${BU_ID}: ${Number((total as any)?.c ?? 0).toLocaleString('pt-BR')}`);
  }
  console.log('');

  await db.destroy();
}

main().catch((e) => {
  console.error(e);
  process.exit(1);
});
