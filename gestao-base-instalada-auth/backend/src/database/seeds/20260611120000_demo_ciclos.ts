/**
 * 20260611120000_demo_ciclos.ts — DADOS DE DEMONSTRAÇÃO
 *
 * Popula ciclos e equipamentos realistas nos projetos existentes da BU principal.
 * SEGURO: find-or-create, não apaga nada, idempotente.
 *
 * Execute com:
 *   node_modules/.bin/knex --knexfile knexfile.ts seed:run --specific 20260611120000_demo_ciclos.ts
 */
import type { Knex } from 'knex';

async function foc(
  knex: Knex,
  table: string,
  where: Record<string, any>,
  data: Record<string, any> = {},
): Promise<number> {
  const existing = await knex(table).where(where).first();
  if (existing) return existing.id;
  const [id] = await knex(table).insert({ ...where, ...data });
  return id;
}

async function ensureCiclo(knex: Knex, buId: number, codigo: string, dados: Record<string, any>) {
  const ex = await knex('base_instalada_ciclos')
    .where({ ciclo_codigo: codigo, business_unit_id: buId }).first();
  if (ex) return ex.id as number;
  const [id] = await knex('base_instalada_ciclos').insert({
    ciclo_codigo: codigo,
    business_unit_id: buId,
    ...dados,
  });
  return id as number;
}

export async function seed(knex: Knex): Promise<void> {
  console.log('[demo_ciclos] Iniciando seed de demonstração...');

  // ── 1. Encontrar BU principal ───────────────────────────────────────────────
  const bu = await knex('business_units').where({ code: 'TH_MATRIZ' }).whereNull('deleted_at').first();
  if (!bu) {
    console.warn('[demo_ciclos] BU TH_MATRIZ não encontrada. Execute 00_system_seed.ts primeiro.');
    return;
  }
  const buId: number = bu.id;
  console.log(`[demo_ciclos] BU: "${bu.name}" (id=${buId})`);

  // ── 2. Fabricantes ───────────────────────────────────────────────────────────
  const fabNokia    = await foc(knex, 'fabricantes', { business_unit_id: buId, nome: 'Nokia' },    { status: 'ATIVO' });
  const fabEricsson = await foc(knex, 'fabricantes', { business_unit_id: buId, nome: 'Ericsson' }, { status: 'ATIVO' });
  const fabHuawei   = await foc(knex, 'fabricantes', { business_unit_id: buId, nome: 'Huawei' },   { status: 'ATIVO' });
  const fabCisco    = await foc(knex, 'fabricantes', { business_unit_id: buId, nome: 'Cisco' },    { status: 'ATIVO' });
  const fabDatacom  = await foc(knex, 'fabricantes', { business_unit_id: buId, nome: 'Datacom' },  { status: 'ATIVO' });

  // ── 3. Tecnologias ───────────────────────────────────────────────────────────
  const tec4g    = await foc(knex, 'tecnologias', { business_unit_id: buId, nome: '4G/LTE' },         { status: 'ATIVO' });
  const tec5g    = await foc(knex, 'tecnologias', { business_unit_id: buId, nome: '5G NR' },           { status: 'ATIVO' });
  const tecFibra = await foc(knex, 'tecnologias', { business_unit_id: buId, nome: 'Fibra Óptica' },   { status: 'ATIVO' });
  const tecMpls  = await foc(knex, 'tecnologias', { business_unit_id: buId, nome: 'MPLS/SD-WAN' },    { status: 'ATIVO' });
  const tecWifi  = await foc(knex, 'tecnologias', { business_unit_id: buId, nome: 'Wi-Fi 6 / 6E' },  { status: 'ATIVO' });

  // ── 4. Tipos de ativo ─────────────────────────────────────────────────────────
  const tipoRoteador  = await foc(knex, 'tipos_ativo', { business_unit_id: buId, nome: 'Roteador' },     { status: 'ATIVO' });
  const tipoSwitch    = await foc(knex, 'tipos_ativo', { business_unit_id: buId, nome: 'Switch' },        { status: 'ATIVO' });
  const tipoONT       = await foc(knex, 'tipos_ativo', { business_unit_id: buId, nome: 'ONT/CPE' },       { status: 'ATIVO' });
  const tipoAntena    = await foc(knex, 'tipos_ativo', { business_unit_id: buId, nome: 'Antena RRU' },   { status: 'ATIVO' });
  const tipoAP        = await foc(knex, 'tipos_ativo', { business_unit_id: buId, nome: 'Access Point' }, { status: 'ATIVO' });

  // ── 5. Modelos ────────────────────────────────────────────────────────────────
  const modNokia7750  = await foc(knex, 'modelos_ativo', { business_unit_id: buId, fabricante_id: fabNokia,    nome: 'Nokia 7750 SR-12'  }, { tecnologia_id: tec4g,    tipo_ativo_id: tipoRoteador, status: 'ATIVO' });
  const modNokiaAir   = await foc(knex, 'modelos_ativo', { business_unit_id: buId, fabricante_id: fabNokia,    nome: 'Nokia AirScale 5G' }, { tecnologia_id: tec5g,    tipo_ativo_id: tipoAntena,   status: 'ATIVO' });
  const modEriAIR     = await foc(knex, 'modelos_ativo', { business_unit_id: buId, fabricante_id: fabEricsson, nome: 'Ericsson AIR 6449' }, { tecnologia_id: tec5g,    tipo_ativo_id: tipoAntena,   status: 'ATIVO' });
  const modEriSW      = await foc(knex, 'modelos_ativo', { business_unit_id: buId, fabricante_id: fabEricsson, nome: 'Ericsson MINI-LINK' }, { tecnologia_id: tecMpls,  tipo_ativo_id: tipoSwitch,   status: 'ATIVO' });
  const modHuaONT     = await foc(knex, 'modelos_ativo', { business_unit_id: buId, fabricante_id: fabHuawei,  nome: 'Huawei EG8145V5'   }, { tecnologia_id: tecFibra, tipo_ativo_id: tipoONT,      status: 'ATIVO' });
  const modHuaRRU     = await foc(knex, 'modelos_ativo', { business_unit_id: buId, fabricante_id: fabHuawei,  nome: 'Huawei AAU 5614'   }, { tecnologia_id: tec5g,    tipo_ativo_id: tipoAntena,   status: 'ATIVO' });
  const modCiscoASR   = await foc(knex, 'modelos_ativo', { business_unit_id: buId, fabricante_id: fabCisco,   nome: 'Cisco ASR 1001-X'  }, { tecnologia_id: tecMpls,  tipo_ativo_id: tipoRoteador, status: 'ATIVO' });
  const modCiscoAP    = await foc(knex, 'modelos_ativo', { business_unit_id: buId, fabricante_id: fabCisco,   nome: 'Cisco Catalyst AP' }, { tecnologia_id: tecWifi,  tipo_ativo_id: tipoAP,       status: 'ATIVO' });
  const modDatacomOLT = await foc(knex, 'modelos_ativo', { business_unit_id: buId, fabricante_id: fabDatacom, nome: 'Datacom DM991'     }, { tecnologia_id: tecFibra, tipo_ativo_id: tipoSwitch,   status: 'ATIVO' });

  // ── 6. Ativos (20 novos equipamentos) ─────────────────────────────────────────
  type AtivoSpec = { sn: string; descricao: string; fab: number; mod: number; tipo: number; tec: number; patrimonio?: string };
  const ativoSpecs: AtivoSpec[] = [
    { sn: 'SN-DEMO-001', descricao: 'Roteador Nokia 7750 — Node SP-01',   fab: fabNokia,    mod: modNokia7750,  tipo: tipoRoteador, tec: tec4g,    patrimonio: 'PAT-DEMO-001' },
    { sn: 'SN-DEMO-002', descricao: 'Roteador Nokia 7750 — Node SP-02',   fab: fabNokia,    mod: modNokia7750,  tipo: tipoRoteador, tec: tec4g,    patrimonio: 'PAT-DEMO-002' },
    { sn: 'SN-DEMO-003', descricao: 'Antena Nokia AirScale 5G — Setor A', fab: fabNokia,    mod: modNokiaAir,   tipo: tipoAntena,   tec: tec5g,    patrimonio: 'PAT-DEMO-003' },
    { sn: 'SN-DEMO-004', descricao: 'Antena Nokia AirScale 5G — Setor B', fab: fabNokia,    mod: modNokiaAir,   tipo: tipoAntena,   tec: tec5g,    patrimonio: 'PAT-DEMO-004' },
    { sn: 'SN-DEMO-005', descricao: 'Antena Ericsson AIR 6449 — Site RJ', fab: fabEricsson, mod: modEriAIR,     tipo: tipoAntena,   tec: tec5g,    patrimonio: 'PAT-DEMO-005' },
    { sn: 'SN-DEMO-006', descricao: 'Antena Ericsson AIR 6449 — Site BH', fab: fabEricsson, mod: modEriAIR,     tipo: tipoAntena,   tec: tec5g,    patrimonio: 'PAT-DEMO-006' },
    { sn: 'SN-DEMO-007', descricao: 'Switch Ericsson MINI-LINK — Agg-01', fab: fabEricsson, mod: modEriSW,      tipo: tipoSwitch,   tec: tecMpls },
    { sn: 'SN-DEMO-008', descricao: 'ONT Huawei EG8145V5 — Cliente 001',  fab: fabHuawei,   mod: modHuaONT,     tipo: tipoONT,      tec: tecFibra },
    { sn: 'SN-DEMO-009', descricao: 'ONT Huawei EG8145V5 — Cliente 002',  fab: fabHuawei,   mod: modHuaONT,     tipo: tipoONT,      tec: tecFibra },
    { sn: 'SN-DEMO-010', descricao: 'ONT Huawei EG8145V5 — Cliente 003',  fab: fabHuawei,   mod: modHuaONT,     tipo: tipoONT,      tec: tecFibra },
    { sn: 'SN-DEMO-011', descricao: 'Antena Huawei AAU 5614 — Site POA',  fab: fabHuawei,   mod: modHuaRRU,     tipo: tipoAntena,   tec: tec5g,    patrimonio: 'PAT-DEMO-011' },
    { sn: 'SN-DEMO-012', descricao: 'Antena Huawei AAU 5614 — Site CWB',  fab: fabHuawei,   mod: modHuaRRU,     tipo: tipoAntena,   tec: tec5g,    patrimonio: 'PAT-DEMO-012' },
    { sn: 'SN-DEMO-013', descricao: 'Roteador Cisco ASR 1001-X — Core A', fab: fabCisco,    mod: modCiscoASR,   tipo: tipoRoteador, tec: tecMpls,  patrimonio: 'PAT-DEMO-013' },
    { sn: 'SN-DEMO-014', descricao: 'Roteador Cisco ASR 1001-X — Core B', fab: fabCisco,    mod: modCiscoASR,   tipo: tipoRoteador, tec: tecMpls,  patrimonio: 'PAT-DEMO-014' },
    { sn: 'SN-DEMO-015', descricao: 'Access Point Cisco Catalyst — Loja 01', fab: fabCisco, mod: modCiscoAP,    tipo: tipoAP,       tec: tecWifi },
    { sn: 'SN-DEMO-016', descricao: 'Access Point Cisco Catalyst — Loja 02', fab: fabCisco, mod: modCiscoAP,    tipo: tipoAP,       tec: tecWifi },
    { sn: 'SN-DEMO-017', descricao: 'Access Point Cisco Catalyst — Loja 03', fab: fabCisco, mod: modCiscoAP,    tipo: tipoAP,       tec: tecWifi },
    { sn: 'SN-DEMO-018', descricao: 'OLT Datacom DM991 — Central Norte',  fab: fabDatacom,  mod: modDatacomOLT, tipo: tipoSwitch,   tec: tecFibra,  patrimonio: 'PAT-DEMO-018' },
    { sn: 'SN-DEMO-019', descricao: 'OLT Datacom DM991 — Central Sul',    fab: fabDatacom,  mod: modDatacomOLT, tipo: tipoSwitch,   tec: tecFibra,  patrimonio: 'PAT-DEMO-019' },
    { sn: 'SN-DEMO-020', descricao: 'OLT Datacom DM991 — Central Oeste',  fab: fabDatacom,  mod: modDatacomOLT, tipo: tipoSwitch,   tec: tecFibra,  patrimonio: 'PAT-DEMO-020' },
  ];

  const ativoIds: number[] = [];
  for (const a of ativoSpecs) {
    const id = await foc(knex, 'ativos',
      { business_unit_id: buId, numero_serie: a.sn },
      {
        descricao:     a.descricao,
        fabricante_id: a.fab,
        modelo_id:     a.mod,
        tipo_ativo_id: a.tipo,
        tecnologia_id: a.tec,
        patrimonio:    a.patrimonio ?? null,
        status:        'ATIVO',
      });
    ativoIds.push(id);
  }
  console.log(`[demo_ciclos] ${ativoIds.length} ativos criados/verificados.`);

  // ── 7. Carregar projetos ativos da BU ──────────────────────────────────────────
  const projetos = await knex('projetos')
    .where({ business_unit_id: buId })
    .whereNull('deleted_at')
    .whereIn('status', ['ATIVO', 'EM_ANDAMENTO'])
    .orderBy('id', 'asc')
    .limit(8)
    .select('id', 'codigo_projeto', 'nome_projeto');

  if (projetos.length === 0) {
    console.warn('[demo_ciclos] Nenhum projeto ativo encontrado na BU. Crie projetos antes de rodar este seed.');
    return;
  }
  console.log(`[demo_ciclos] Projetos encontrados: ${projetos.map((p: any) => p.codigo_projeto).join(', ')}`);

  // ── 8. Helpers para buscar clientes/contratos por projeto ─────────────────────
  async function getClientesPorProjeto(projetoId: number): Promise<number[]> {
    const rows = await knex('cliente_projetos')
      .where({ business_unit_id: buId, projeto_id: projetoId })
      .whereNull('deleted_at')
      .select('cliente_id');
    return rows.map((r: any) => r.cliente_id);
  }

  async function getContratosPorProjeto(projetoId: number): Promise<number[]> {
    const rows = await knex('contratos')
      .where({ business_unit_id: buId, projeto_id: projetoId })
      .whereNull('deleted_at')
      .whereIn('status', ['ATIVO'])
      .select('id');
    return rows.map((r: any) => r.id);
  }

  // ── 9. Plano de ciclos por projeto ────────────────────────────────────────────
  //
  // Distribui os 20 ativos (ativoIds) entre os projetos, 3-5 ciclos por projeto.
  // Cada projeto recebe ciclos com status variados para demonstrar os KPIs.

  type CicloTemplate = {
    ativoIdx: number;
    status: string;
    situacao: string;
    data_inicio: string;
    data_fim?: string;
    monitoramento: boolean;
    motivo_monitoramento?: string;
    valor_amortizacao?: number;
    saldo_residual?: number;
    parcela_total?: number;
    parcela_atual?: number;
    nf_saida?: string;
    nf_devolucao?: string;
    observacao?: string;
  };

  // Planos: índice começa em 0, referencia ativoIds[]
  const planosPorProjeto: CicloTemplate[][] = [
    // Projeto 1 — 5 ciclos: ATIVO, ATIVO, EM_IMPLANTACAO, PENDENTE, DEVOLVIDO(enc)
    [
      { ativoIdx: 0, status: 'ATIVO',               situacao: 'ATIVO',     data_inicio: '2025-01-10', monitoramento: false, valor_amortizacao: 18500, saldo_residual: 14200, parcela_total: 24, parcela_atual: 6,  nf_saida: 'NF-2025-00010' },
      { ativoIdx: 1, status: 'ATIVO',               situacao: 'ATIVO',     data_inicio: '2025-02-01', monitoramento: true,  motivo_monitoramento: 'Instabilidade detectada no link de uplink', valor_amortizacao: 18500, saldo_residual: 15600, parcela_total: 24, parcela_atual: 4 },
      { ativoIdx: 2, status: 'EM_IMPLANTACAO',       situacao: 'ATIVO',     data_inicio: '2025-05-20', monitoramento: false, valor_amortizacao: 32000, saldo_residual: 31200 },
      { ativoIdx: 3, status: 'PENDENTE',             situacao: 'ATIVO',     data_inicio: '2025-06-05', monitoramento: false, observacao: 'Aguardando agendamento de instalação com cliente' },
      { ativoIdx: 4, status: 'DEVOLVIDO',            situacao: 'ENCERRADO', data_inicio: '2024-03-01', data_fim: '2025-04-30', monitoramento: false, valor_amortizacao: 28000, saldo_residual: 0, nf_devolucao: 'NF-2025-00387' },
    ],
    // Projeto 2 — 4 ciclos: ATIVO, EM_PROCESSO_DEVOLUCAO, ATIVO, PENDENTE
    [
      { ativoIdx: 5,  status: 'ATIVO',               situacao: 'ATIVO',     data_inicio: '2025-01-20', monitoramento: false, valor_amortizacao: 28000, saldo_residual: 21000, parcela_total: 36, parcela_atual: 6 },
      { ativoIdx: 6,  status: 'EM_PROCESSO_DEVOLUCAO', situacao: 'ATIVO',  data_inicio: '2024-10-01', monitoramento: false, valor_amortizacao: 9500,  saldo_residual: 1800,  nf_devolucao: 'NF-2025-00201' },
      { ativoIdx: 7,  status: 'ATIVO',               situacao: 'ATIVO',     data_inicio: '2025-03-15', monitoramento: false, valor_amortizacao: 1200,  saldo_residual: 1050,  parcela_total: 12, parcela_atual: 3 },
      { ativoIdx: 8,  status: 'PENDENTE',             situacao: 'ATIVO',     data_inicio: '2025-06-10', monitoramento: false },
    ],
    // Projeto 3 — 4 ciclos: ATIVO, ATIVO, DEVOLVIDO(enc), EM_IMPLANTACAO
    [
      { ativoIdx: 9,  status: 'ATIVO',               situacao: 'ATIVO',     data_inicio: '2025-02-10', monitoramento: false, valor_amortizacao: 1200,  saldo_residual: 900,   parcela_total: 12, parcela_atual: 4 },
      { ativoIdx: 10, status: 'ATIVO',               situacao: 'ATIVO',     data_inicio: '2025-02-10', monitoramento: true,  motivo_monitoramento: 'Sinal abaixo do limiar esperado', valor_amortizacao: 29000, saldo_residual: 22000 },
      { ativoIdx: 11, status: 'DEVOLVIDO',            situacao: 'ENCERRADO', data_inicio: '2024-01-01', data_fim: '2025-01-31', monitoramento: false, valor_amortizacao: 28000, saldo_residual: 0 },
      { ativoIdx: 12, status: 'EM_IMPLANTACAO',       situacao: 'ATIVO',     data_inicio: '2025-06-01', monitoramento: false, valor_amortizacao: 22000, saldo_residual: 21500 },
    ],
    // Projeto 4 — 4 ciclos: ATIVO, ATIVO, ATIVO, EM_PROCESSO_DEVOLUCAO
    [
      { ativoIdx: 13, status: 'ATIVO',               situacao: 'ATIVO',     data_inicio: '2025-01-05', monitoramento: false, valor_amortizacao: 22000, saldo_residual: 17600, parcela_total: 24, parcela_atual: 5 },
      { ativoIdx: 14, status: 'ATIVO',               situacao: 'ATIVO',     data_inicio: '2025-02-20', monitoramento: false, valor_amortizacao: 4800,  saldo_residual: 4000,  parcela_total: 12, parcela_atual: 4 },
      { ativoIdx: 15, status: 'ATIVO',               situacao: 'ATIVO',     data_inicio: '2025-03-01', monitoramento: false, valor_amortizacao: 4800,  saldo_residual: 3800,  parcela_total: 12, parcela_atual: 3 },
      { ativoIdx: 16, status: 'EM_PROCESSO_DEVOLUCAO', situacao: 'ATIVO',  data_inicio: '2024-08-01', monitoramento: false, valor_amortizacao: 4800,  saldo_residual: 1200,  nf_devolucao: 'NF-2025-00330' },
    ],
    // Projeto 5 — 3 ciclos: ATIVO, PENDENTE, DEVOLVIDO(enc)
    [
      { ativoIdx: 17, status: 'ATIVO',               situacao: 'ATIVO',     data_inicio: '2025-04-01', monitoramento: false, valor_amortizacao: 62000, saldo_residual: 58000, parcela_total: 60, parcela_atual: 2 },
      { ativoIdx: 18, status: 'PENDENTE',             situacao: 'ATIVO',     data_inicio: '2025-06-10', monitoramento: false, observacao: 'Aguardando liberação de ambiente' },
      { ativoIdx: 19, status: 'DEVOLVIDO',            situacao: 'ENCERRADO', data_inicio: '2023-07-01', data_fim: '2024-12-31', monitoramento: false, valor_amortizacao: 62000, saldo_residual: 0 },
    ],
    // Projeto 6 — 3 ciclos: ATIVO, EM_IMPLANTACAO, PENDENTE
    [
      { ativoIdx: 0, status: 'ATIVO',               situacao: 'ATIVO',     data_inicio: '2025-05-15', monitoramento: false, valor_amortizacao: 18500, saldo_residual: 17800 },
      { ativoIdx: 7, status: 'EM_IMPLANTACAO',       situacao: 'ATIVO',     data_inicio: '2025-06-01', monitoramento: false, valor_amortizacao: 1200,  saldo_residual: 1200 },
      { ativoIdx: 14,status: 'PENDENTE',             situacao: 'ATIVO',     data_inicio: '2025-06-10', monitoramento: false },
    ],
    // Projeto 7 — 3 ciclos
    [
      { ativoIdx: 5, status: 'ATIVO',               situacao: 'ATIVO',     data_inicio: '2025-03-01', monitoramento: false, valor_amortizacao: 28000, saldo_residual: 25000, parcela_total: 24, parcela_atual: 3 },
      { ativoIdx: 10,status: 'EM_PROCESSO_DEVOLUCAO', situacao: 'ATIVO',  data_inicio: '2024-11-01', monitoramento: false, valor_amortizacao: 29000, saldo_residual: 5800,  nf_devolucao: 'NF-2025-00412' },
      { ativoIdx: 17,status: 'DEVOLVIDO',            situacao: 'ENCERRADO', data_inicio: '2023-01-01', data_fim: '2024-06-30', monitoramento: false, valor_amortizacao: 62000, saldo_residual: 0 },
    ],
    // Projeto 8 — 3 ciclos
    [
      { ativoIdx: 3, status: 'ATIVO',               situacao: 'ATIVO',     data_inicio: '2025-02-01', monitoramento: false, valor_amortizacao: 32000, saldo_residual: 29000, parcela_total: 36, parcela_atual: 4 },
      { ativoIdx: 11,status: 'PENDENTE',             situacao: 'ATIVO',     data_inicio: '2025-06-05', monitoramento: false },
      { ativoIdx: 18,status: 'EM_IMPLANTACAO',       situacao: 'ATIVO',     data_inicio: '2025-06-08', monitoramento: false, valor_amortizacao: 62000, saldo_residual: 62000 },
    ],
  ];

  // ── 10. Criar ciclos ──────────────────────────────────────────────────────────
  let totalCiclos = 0;

  for (let pi = 0; pi < projetos.length; pi++) {
    const proj = projetos[pi];
    const plano = planosPorProjeto[pi % planosPorProjeto.length];

    const clienteIds = await getClientesPorProjeto(proj.id);
    const contratoIds = await getContratosPorProjeto(proj.id);

    const cliId   = clienteIds[0]   ?? null;
    const ctrId   = contratoIds[0]  ?? null;

    for (let ci = 0; ci < plano.length; ci++) {
      const t = plano[ci];
      const ativoId = ativoIds[t.ativoIdx];
      const seq = String(pi * 10 + ci + 1).padStart(4, '0');
      const codigo = `BI-DEMO-${seq}`;

      await ensureCiclo(knex, buId, codigo, {
        ativo_id:             ativoId,
        cliente_id:           cliId,
        projeto_id:           proj.id,
        contrato_id:          ctrId,
        status:               t.status,
        situacao:             t.situacao,
        monitoramento:        t.monitoramento ? 1 : 0,
        motivo_monitoramento: t.motivo_monitoramento ?? null,
        troca_tecnica:        0,
        data_inicio:          t.data_inicio,
        data_fim:             t.data_fim ?? null,
        valor_amortizacao:    t.valor_amortizacao ?? null,
        saldo_residual:       t.saldo_residual ?? null,
        parcela_total:        t.parcela_total ?? null,
        parcela_atual:        t.parcela_atual ?? null,
        nf_saida:             t.nf_saida ?? null,
        nf_devolucao:         t.nf_devolucao ?? null,
        observacao:           t.observacao ?? null,
      });
      totalCiclos++;
    }

    console.log(`[demo_ciclos]  ✓ ${proj.codigo_projeto} — ${plano.length} ciclos`);
  }

  console.log(`[demo_ciclos] Total: ${totalCiclos} ciclos criados/verificados em ${projetos.length} projetos.`);
  console.log('[demo_ciclos] Done ✓');
}
