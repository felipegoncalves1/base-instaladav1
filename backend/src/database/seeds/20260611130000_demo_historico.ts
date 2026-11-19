/**
 * 20260611130000_demo_historico.ts — HISTÓRICO DE CICLOS POR ATIVO
 *
 * Cria histórico realista para os ativos SN-DEMO-001..020 criados pelo seed anterior.
 * Inclui cenários de:
 *   A) 1 ciclo  — ativo simples sem histórico
 *   B) 2 ciclos — 1 encerrado + 1 ativo (sem troca)
 *   C) 3 ciclos — 2 encerrados + 1 ativo (sem troca)
 *   D) Troca técnica em andamento
 *   E) Troca técnica concluída (original encerrado, substituto ativo)
 *   F) Cancelamento antecipado → reactivação
 *
 * SEGURO: find-or-create por ciclo_codigo, não apaga nada.
 */
import type { Knex } from 'knex';

// ─── Helpers ──────────────────────────────────────────────────────────────────

async function foc(
  knex: Knex,
  table: string,
  where: Record<string, any>,
  data: Record<string, any> = {},
): Promise<number> {
  const ex = await knex(table).where(where).first();
  if (ex) return ex.id;
  const [id] = await knex(table).insert({ ...where, ...data });
  return id;
}

async function cicloExists(knex: Knex, buId: number, codigo: string): Promise<boolean> {
  const ex = await knex('base_instalada_ciclos')
    .where({ ciclo_codigo: codigo, business_unit_id: buId }).first();
  return !!ex;
}

async function createCiclo(
  knex: Knex,
  buId: number,
  codigo: string,
  dados: Record<string, any>,
): Promise<number> {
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

async function getCicloId(knex: Knex, buId: number, codigo: string): Promise<number | null> {
  const row = await knex('base_instalada_ciclos')
    .where({ ciclo_codigo: codigo, business_unit_id: buId }).first();
  return row?.id ?? null;
}

async function getAtivoId(knex: Knex, buId: number, sn: string): Promise<number | null> {
  const row = await knex('ativos').where({ business_unit_id: buId, numero_serie: sn }).first();
  return row?.id ?? null;
}

// ─── Seed ─────────────────────────────────────────────────────────────────────

export async function seed(knex: Knex): Promise<void> {
  console.log('[demo_historico] Iniciando seed de histórico de ciclos...');

  // ── BU ────────────────────────────────────────────────────────────────────
  const bu = await knex('business_units').where({ code: 'TH_MATRIZ' }).whereNull('deleted_at').first();
  if (!bu) { console.warn('[demo_historico] BU TH_MATRIZ não encontrada.'); return; }
  const buId: number = bu.id;

  // ── Clientes ─────────────────────────────────────────────────────────────
  const cliTeleBR  = await knex('clientes').where({ business_unit_id: buId, cnpj: '11111111000101' }).first();
  const cliConecta = await knex('clientes').where({ business_unit_id: buId, cnpj: '22222222000102' }).first();
  const cliNetMob  = await knex('clientes').where({ business_unit_id: buId, cnpj: '33333333000103' }).first();

  if (!cliTeleBR || !cliConecta || !cliNetMob) {
    console.warn('[demo_historico] Clientes sample não encontrados — execute 20260529100000_sample_operational_data.ts antes.');
    return;
  }

  const cli1 = cliTeleBR.id;
  const cli2 = cliConecta.id;
  const cli3 = cliNetMob.id;

  // ── Contratos ─────────────────────────────────────────────────────────────
  const ctr = async (num: string): Promise<number | null> => {
    const r = await knex('contratos').where({ business_unit_id: buId, numero_contrato: num }).first();
    return r?.id ?? null;
  };
  const ctr1 = await ctr('CTR-SAMPLE-001');
  const ctr2 = await ctr('CTR-SAMPLE-002');
  const ctr3 = await ctr('CTR-SAMPLE-003');
  const ctr4 = await ctr('CTR-SAMPLE-004');

  // ── Projetos ─────────────────────────────────────────────────────────────
  const proj = async (cod: string): Promise<number | null> => {
    const r = await knex('projetos').where({ business_unit_id: buId, codigo_projeto: cod }).first();
    return r?.id ?? null;
  };
  const proj1 = await proj('PJ-SAMPLE-001');
  const proj2 = await proj('PJ-SAMPLE-002');
  const proj3 = await proj('PJ-SAMPLE-003');

  // ── Localidades ───────────────────────────────────────────────────────────
  const loc = async (codigo: string, clienteId: number): Promise<number | null> => {
    const r = await knex('localidades')
      .where({ business_unit_id: buId, cliente_id: clienteId, codigo_localidade: codigo })
      .first();
    return r?.id ?? null;
  };
  const locTB1 = await loc('TB-001', cli1);
  const locTB2 = await loc('TB-002', cli1);
  const locTB3 = await loc('TB-003', cli1);
  const locCF1 = await loc('CF-001', cli2);
  const locCF2 = await loc('CF-002', cli2);
  const locNM1 = await loc('NM-001', cli3);
  const locNM2 = await loc('NM-002', cli3);

  // ── Ativos SN-DEMO ────────────────────────────────────────────────────────
  const a = async (sn: string) => getAtivoId(knex, buId, sn);
  const [
    a001, a002, a003, a004, a005,
    a006, a007, a008, a009, a010,
    a011, a012, a013, a014, a015,
    a016, a017, a018, a019, a020,
  ] = await Promise.all([
    a('SN-DEMO-001'), a('SN-DEMO-002'), a('SN-DEMO-003'), a('SN-DEMO-004'), a('SN-DEMO-005'),
    a('SN-DEMO-006'), a('SN-DEMO-007'), a('SN-DEMO-008'), a('SN-DEMO-009'), a('SN-DEMO-010'),
    a('SN-DEMO-011'), a('SN-DEMO-012'), a('SN-DEMO-013'), a('SN-DEMO-014'), a('SN-DEMO-015'),
    a('SN-DEMO-016'), a('SN-DEMO-017'), a('SN-DEMO-018'), a('SN-DEMO-019'), a('SN-DEMO-020'),
  ]);

  if (!a001) { console.warn('[demo_historico] Ativos SN-DEMO não encontrados — execute 20260611120000_demo_ciclos.ts antes.'); return; }

  let total = 0;
  const C = async (codigo: string, dados: Record<string, any>) => {
    const id = await createCiclo(knex, buId, codigo, dados);
    total++;
    return id;
  };

  // ╔══════════════════════════════════════════════════════════════════════════╗
  // ║  GRUPO B: 2 ciclos — 1 encerrado histórico + 1 atual (sem troca)       ║
  // ╚══════════════════════════════════════════════════════════════════════════╝

  // B-1) SN-DEMO-001 · Roteador Nokia 7750 · anterior em TeleBR → agora em 000030002 (BI-DEMO-0001)
  await C('BI-HIST-001', {
    ativo_id: a001, cliente_id: cli1, projeto_id: proj1, contrato_id: ctr1,
    localidade_id: locTB1,
    status: 'DEVOLVIDO', situacao: 'ENCERRADO',
    monitoramento: 0, troca_tecnica: 0,
    data_inicio: '2022-03-01', data_fim: '2024-12-31',
    id_pricing: 'NOKIA-7750-CL1-2022',
    nf_saida: 'NF-2022-00145', nf_saida_serie: '001',
    nf_devolucao: 'NF-2024-02983',
    valor_amortizacao: 18500.00, saldo_residual: 0,
    parcela_total: 36, parcela_atual: 36,
    observacao: 'Ciclo encerrado após fim do contrato de 3 anos.',
  });
  console.log('[demo_historico] B-1: SN-DEMO-001 (2 ciclos)');

  // B-2) SN-DEMO-006 · Nokia AirScale 5G · anterior em TeleBR → agora em PJ-SAMPLE-001 (BI-DEMO-0011)
  await C('BI-HIST-006', {
    ativo_id: a006, cliente_id: cli1, projeto_id: proj1, contrato_id: ctr1,
    localidade_id: locTB2,
    status: 'DEVOLVIDO', situacao: 'ENCERRADO',
    monitoramento: 1, motivo_monitoramento: 'Interferência identificada durante operação',
    troca_tecnica: 0,
    data_inicio: '2021-01-01', data_fim: '2024-06-30',
    id_pricing: 'NOKIA-AIR-CL1-2021',
    nf_saida: 'NF-2021-00312', nf_saida_serie: '001',
    nf_devolucao: 'NF-2024-01401',
    valor_amortizacao: 32000.00, saldo_residual: 0,
    parcela_total: 42, parcela_atual: 42,
  });
  console.log('[demo_historico] B-2: SN-DEMO-006 (2 ciclos)');

  // B-3) SN-DEMO-008 · ONT Huawei EG8145 · anterior inativo em NetMob → agora ativo em PJ-SAMPLE-001 (BI-DEMO-0013)
  await C('BI-HIST-008', {
    ativo_id: a008, cliente_id: cli3, projeto_id: proj3, contrato_id: ctr3,
    localidade_id: locNM1,
    status: 'INATIVO', situacao: 'ENCERRADO',
    monitoramento: 0, troca_tecnica: 0,
    data_inicio: '2022-11-01', data_fim: '2024-11-30',
    id_pricing: 'HW-ONT-CL3-2022',
    nf_saida: 'NF-2022-00891',
    valor_amortizacao: 1200.00, saldo_residual: 0,
    parcela_total: 24, parcela_atual: 24,
    observacao: 'Equipamento marcado como inativo por descontinuação do ponto de presença.',
  });
  console.log('[demo_historico] B-3: SN-DEMO-008 (2 ciclos)');

  // B-4) SN-DEMO-013 · Cisco ASR 1001-X · anterior em TeleBR → agora EM_IMPLANTACAO em PJ-SAMPLE-002 (BI-DEMO-0031)
  await C('BI-HIST-013', {
    ativo_id: a013, cliente_id: cli1, projeto_id: proj1, contrato_id: ctr4,
    localidade_id: locTB3,
    status: 'DEVOLVIDO', situacao: 'ENCERRADO',
    monitoramento: 0, troca_tecnica: 0,
    data_inicio: '2021-06-01', data_fim: '2024-08-31',
    id_pricing: 'CISCO-ASR-CL1-2021',
    nf_saida: 'NF-2021-00517', nf_saida_serie: '001',
    nf_devolucao: 'NF-2024-01755',
    valor_amortizacao: 22000.00, saldo_residual: 0,
    parcela_total: 38, parcela_atual: 38,
  });
  console.log('[demo_historico] B-4: SN-DEMO-013 (2 ciclos)');

  // B-5) SN-DEMO-015 · Cisco Catalyst AP · anterior em NetMob → agora ativo em PJ-SAMPLE-003 (BI-DEMO-0032)
  await C('BI-HIST-015', {
    ativo_id: a015, cliente_id: cli3, projeto_id: proj3, contrato_id: ctr3,
    localidade_id: locNM2,
    status: 'DEVOLVIDO', situacao: 'ENCERRADO',
    monitoramento: 0, troca_tecnica: 0,
    data_inicio: '2022-05-01', data_fim: '2024-10-31',
    id_pricing: 'CISCO-AP-CL3-2022',
    nf_saida: 'NF-2022-00650',
    nf_devolucao: 'NF-2024-02200',
    valor_amortizacao: 4800.00, saldo_residual: 0,
    parcela_total: 30, parcela_atual: 30,
  });
  console.log('[demo_historico] B-5: SN-DEMO-015 (2 ciclos)');

  // ╔══════════════════════════════════════════════════════════════════════════╗
  // ║  GRUPO C: 3 ciclos — 2 encerrados + 1 atual (sem troca)                ║
  // ╚══════════════════════════════════════════════════════════════════════════╝

  // C-1) SN-DEMO-002 · Roteador Nokia 7750 · 2 históricos + ATIVO monitorado atual (BI-DEMO-0002)
  await C('BI-HIST-002A', {
    ativo_id: a002, cliente_id: cli1, projeto_id: proj1, contrato_id: ctr1,
    localidade_id: locTB1,
    status: 'CANCELADO', situacao: 'ENCERRADO',
    monitoramento: 0, troca_tecnica: 0,
    data_inicio: '2020-03-01', data_fim: '2020-09-30',
    id_pricing: 'NOKIA-7750-CL1-2020A',
    nf_saida: 'NF-2020-00089',
    valor_amortizacao: 18500.00, saldo_residual: 12800.00,
    parcela_total: 36, parcela_atual: 7,
    observacao: 'Contrato cancelado antecipadamente a pedido do cliente por mudança de fornecedor. Saldo residual devolvido.',
  });
  await C('BI-HIST-002B', {
    ativo_id: a002, cliente_id: cli2, projeto_id: proj2, contrato_id: ctr2,
    localidade_id: locCF1,
    status: 'DEVOLVIDO', situacao: 'ENCERRADO',
    monitoramento: 0, troca_tecnica: 0,
    data_inicio: '2021-01-01', data_fim: '2024-12-31',
    id_pricing: 'NOKIA-7750-CL2-2021',
    nf_saida: 'NF-2021-00041', nf_saida_serie: '001',
    nf_devolucao: 'NF-2024-02990',
    valor_amortizacao: 18500.00, saldo_residual: 0,
    parcela_total: 48, parcela_atual: 48,
  });
  console.log('[demo_historico] C-1: SN-DEMO-002 (3 ciclos)');

  // C-2) SN-DEMO-010 · ONT Huawei · cancelamento + devolução + ATIVO atual (BI-DEMO-0021)
  await C('BI-HIST-010A', {
    ativo_id: a010, cliente_id: cli3, projeto_id: proj3, contrato_id: ctr3,
    localidade_id: locNM1,
    status: 'CANCELADO', situacao: 'ENCERRADO',
    monitoramento: 0, troca_tecnica: 0,
    data_inicio: '2021-06-01', data_fim: '2021-10-31',
    id_pricing: 'HW-ONT-CL3-2021',
    nf_saida: 'NF-2021-00714',
    valor_amortizacao: 1200.00, saldo_residual: 950.00,
    parcela_total: 12, parcela_atual: 5,
    observacao: 'Cancelado por falha no ativamento na localidade do cliente. Equipamento retornou ao estoque.',
  });
  await C('BI-HIST-010B', {
    ativo_id: a010, cliente_id: cli1, projeto_id: proj1, contrato_id: ctr4,
    localidade_id: locTB3,
    status: 'DEVOLVIDO', situacao: 'ENCERRADO',
    monitoramento: 0, troca_tecnica: 0,
    data_inicio: '2022-01-01', data_fim: '2024-12-31',
    id_pricing: 'HW-ONT-CL1-2022',
    nf_saida: 'NF-2022-00023',
    nf_devolucao: 'NF-2024-03001',
    valor_amortizacao: 1200.00, saldo_residual: 0,
    parcela_total: 36, parcela_atual: 36,
  });
  console.log('[demo_historico] C-2: SN-DEMO-010 (3 ciclos)');

  // C-3) SN-DEMO-016 · Cisco Catalyst AP · 2 históricos + ATIVO atual (BI-DEMO-0033)
  await C('BI-HIST-016A', {
    ativo_id: a016, cliente_id: cli2, projeto_id: proj2, contrato_id: ctr2,
    localidade_id: locCF2,
    status: 'DEVOLVIDO', situacao: 'ENCERRADO',
    monitoramento: 0, troca_tecnica: 0,
    data_inicio: '2020-06-01', data_fim: '2021-12-31',
    id_pricing: 'CISCO-AP-CL2-2020',
    nf_saida: 'NF-2020-00301',
    nf_devolucao: 'NF-2021-02100',
    valor_amortizacao: 4800.00, saldo_residual: 0,
    parcela_total: 18, parcela_atual: 18,
  });
  await C('BI-HIST-016B', {
    ativo_id: a016, cliente_id: cli1, projeto_id: proj1, contrato_id: ctr1,
    localidade_id: locTB1,
    status: 'INATIVO', situacao: 'ENCERRADO',
    monitoramento: 1, motivo_monitoramento: 'Cobertura Wi-Fi abaixo do SLA contratado',
    troca_tecnica: 0,
    data_inicio: '2022-03-01', data_fim: '2024-08-31',
    id_pricing: 'CISCO-AP-CL1-2022',
    nf_saida: 'NF-2022-00500',
    valor_amortizacao: 4800.00, saldo_residual: 0,
    parcela_total: 30, parcela_atual: 30,
    observacao: 'Removido por upgrade do parque de APs no cliente. Não houve devolução formal — inativado administrativamente.',
  });
  console.log('[demo_historico] C-3: SN-DEMO-016 (3 ciclos)');

  // C-4) SN-DEMO-011 · Huawei AAU 5614 · 2 históricos + ATIVO monitorado atual (BI-DEMO-0022)
  await C('BI-HIST-011A', {
    ativo_id: a011, cliente_id: cli1, projeto_id: proj1, contrato_id: ctr1,
    localidade_id: locTB2,
    status: 'DEVOLVIDO', situacao: 'ENCERRADO',
    monitoramento: 0, troca_tecnica: 0,
    data_inicio: '2020-06-01', data_fim: '2021-12-31',
    id_pricing: 'HW-AAU-CL1-2020',
    nf_saida: 'NF-2020-00555',
    nf_devolucao: 'NF-2021-02200',
    valor_amortizacao: 29000.00, saldo_residual: 0,
    parcela_total: 18, parcela_atual: 18,
  });
  await C('BI-HIST-011B', {
    ativo_id: a011, cliente_id: cli2, projeto_id: proj2, contrato_id: ctr2,
    localidade_id: locCF1,
    status: 'DEVOLVIDO', situacao: 'ENCERRADO',
    monitoramento: 0, troca_tecnica: 0,
    data_inicio: '2022-01-15', data_fim: '2024-12-31',
    id_pricing: 'HW-AAU-CL2-2022',
    nf_saida: 'NF-2022-00101', nf_saida_serie: '001',
    nf_devolucao: 'NF-2024-03100',
    valor_amortizacao: 29000.00, saldo_residual: 0,
    parcela_total: 36, parcela_atual: 36,
  });
  console.log('[demo_historico] C-4: SN-DEMO-011 (3 ciclos)');

  // ╔══════════════════════════════════════════════════════════════════════════╗
  // ║  GRUPO F: Cancelamento → reativação em outro cliente                   ║
  // ╚══════════════════════════════════════════════════════════════════════════╝

  // F-1) SN-DEMO-007 · Switch Ericsson · cancelado → devolvido → EM_PROCESSO_DEVOLUCAO atual (BI-DEMO-0012)
  await C('BI-HIST-007A', {
    ativo_id: a007, cliente_id: cli1, projeto_id: proj1, contrato_id: ctr1,
    localidade_id: locTB1,
    status: 'CANCELADO', situacao: 'ENCERRADO',
    monitoramento: 0, troca_tecnica: 0,
    data_inicio: '2020-01-01', data_fim: '2020-06-30',
    id_pricing: 'ERI-SW-CL1-2020',
    nf_saida: 'NF-2020-00011',
    valor_amortizacao: 9500.00, saldo_residual: 7200.00,
    parcela_total: 24, parcela_atual: 6,
    observacao: 'Cancelado por insolvência do cliente em 2020.',
  });
  await C('BI-HIST-007B', {
    ativo_id: a007, cliente_id: cli3, projeto_id: proj3, contrato_id: ctr3,
    localidade_id: locNM2,
    status: 'DEVOLVIDO', situacao: 'ENCERRADO',
    monitoramento: 0, troca_tecnica: 0,
    data_inicio: '2020-09-01', data_fim: '2024-09-30',
    id_pricing: 'ERI-SW-CL3-2020',
    nf_saida: 'NF-2020-00899',
    nf_devolucao: 'NF-2024-02150',
    valor_amortizacao: 9500.00, saldo_residual: 0,
    parcela_total: 48, parcela_atual: 48,
  });
  console.log('[demo_historico] F-1: SN-DEMO-007 (3 ciclos: cancelado + devolvido + em_devolucao)');

  // F-2) SN-DEMO-009 · ONT Huawei · cancelado → pendente atual (BI-DEMO-0014)
  await C('BI-HIST-009', {
    ativo_id: a009, cliente_id: cli2, projeto_id: proj2, contrato_id: ctr2,
    localidade_id: locCF2,
    status: 'CANCELADO', situacao: 'ENCERRADO',
    monitoramento: 0, troca_tecnica: 0,
    data_inicio: '2024-01-01', data_fim: '2024-03-31',
    id_pricing: 'HW-ONT-CL2-2024',
    nf_saida: 'NF-2024-00125',
    valor_amortizacao: 1200.00, saldo_residual: 1050.00,
    parcela_total: 12, parcela_atual: 3,
    observacao: 'Cancelamento por falha de ativação na central — aguardando redistribuição.',
  });
  console.log('[demo_historico] F-2: SN-DEMO-009 (2 ciclos: cancelado + pendente)');

  // ╔══════════════════════════════════════════════════════════════════════════╗
  // ║  GRUPO D: Troca técnica EM ANDAMENTO (substituto em implantação)        ║
  // ╚══════════════════════════════════════════════════════════════════════════╝
  //
  // Cenário D: SN-DEMO-018 (OLT Datacom Central Norte) está substituindo
  //            SN-DEMO-014 (Cisco ASR Core-A), cujo ciclo BI-DEMO-0031 está ATIVO.
  //
  // Lógica: o novo equipamento OLT é colocado para substituir o ASR na mesma
  // localidade/cliente. O ciclo original ainda ativo — a troca não concluiu.
  // ─────────────────────────────────────────────────────────────────────────

  const idCicloOrigD = await getCicloId(knex, buId, 'BI-DEMO-0031');
  if (idCicloOrigD && a018) {
    // Primeiro adiciona histórico para SN-DEMO-018 (uma implantação anterior)
    await C('BI-HIST-018', {
      ativo_id: a018, cliente_id: cli3, projeto_id: proj3, contrato_id: ctr3,
      localidade_id: locNM2,
      status: 'DEVOLVIDO', situacao: 'ENCERRADO',
      monitoramento: 0, troca_tecnica: 0,
      data_inicio: '2022-04-01', data_fim: '2024-11-30',
      id_pricing: 'DC-OLT-CL3-2022',
      nf_saida: 'NF-2022-00730',
      nf_devolucao: 'NF-2024-02600',
      valor_amortizacao: 62000.00, saldo_residual: 0,
      parcela_total: 30, parcela_atual: 30,
    });

    // Ciclo de troca técnica em andamento
    await C('TT-DEMO-001', {
      ativo_id: a018,
      cliente_id: cli3,
      projeto_id: proj3,
      contrato_id: ctr3,
      localidade_id: locNM1,
      status: 'EM_IMPLANTACAO',
      situacao: 'ATIVO',
      monitoramento: 0,
      troca_tecnica: 1,
      ciclo_substituto_id: idCicloOrigD,
      data_inicio: '2025-06-10',
      id_pricing: 'DC-OLT-CL3-2025-TT',
      valor_amortizacao: 62000.00,
      saldo_residual: 62000.00,
      parcela_total: 60,
      parcela_atual: 0,
      observacao: 'Substituição do roteador Cisco ASR por OLT Datacom. Instalação em curso — previsão conclusão 2025-07-15.',
    });
    console.log(`[demo_historico] D: SN-DEMO-018 → troca técnica de BI-DEMO-0031 (SN-DEMO-014) em andamento`);
  } else {
    console.warn('[demo_historico] D: BI-DEMO-0031 ou a018 não encontrado — pulando troca técnica em andamento');
  }

  // ╔══════════════════════════════════════════════════════════════════════════╗
  // ║  GRUPO E: Troca técnica CONCLUÍDA (original encerrado, substituto ativo)║
  // ╚══════════════════════════════════════════════════════════════════════════╝
  //
  // Cenário E1: SN-DEMO-020 (OLT Datacom Central Oeste) substituiu SN-DEMO-019
  //             (OLT Datacom Central Sul). O original (SN-DEMO-019) foi devolvido
  //             após a troca. O substituto (SN-DEMO-020) está ativo.
  //
  // Histórico de SN-DEMO-019:
  //   1. BI-HIST-019A — primeira implantação (DEVOLVIDO enc)
  //   2. BI-HIST-019-ORIG — segunda implantação, SUBSTITUÍDA via troca técnica (DEVOLVIDO enc)
  // Histórico de SN-DEMO-020:
  //   1. BI-HIST-020 — implantação anterior (DEVOLVIDO enc)
  //   2. TT-DEMO-002 — substituto da troca técnica (ATIVO)
  // ─────────────────────────────────────────────────────────────────────────

  if (a019 && a020) {
    // Histórico SN-DEMO-019: 1ª implantação (antes da que foi substituída)
    await C('BI-HIST-019A', {
      ativo_id: a019, cliente_id: cli1, projeto_id: proj1, contrato_id: ctr1,
      localidade_id: locTB3,
      status: 'DEVOLVIDO', situacao: 'ENCERRADO',
      monitoramento: 0, troca_tecnica: 0,
      data_inicio: '2021-01-01', data_fim: '2022-09-30',
      id_pricing: 'DC-OLT-CL1-2021',
      nf_saida: 'NF-2021-00800',
      nf_devolucao: 'NF-2022-01900',
      valor_amortizacao: 62000.00, saldo_residual: 0,
      parcela_total: 24, parcela_atual: 21,
    });

    // SN-DEMO-019: 2ª implantação — esta que foi SUBSTITUÍDA via troca
    const idOrigE = await C('BI-HIST-019-ORIG', {
      ativo_id: a019, cliente_id: cli2, projeto_id: proj2, contrato_id: ctr2,
      localidade_id: locCF1,
      status: 'DEVOLVIDO', situacao: 'ENCERRADO',
      monitoramento: 1, motivo_monitoramento: 'Falhas recorrentes de uplink — aguardando substituição',
      troca_tecnica: 0,
      data_inicio: '2023-01-01', data_fim: '2025-05-31',
      id_pricing: 'DC-OLT-CL2-2023',
      nf_saida: 'NF-2023-00050',
      nf_devolucao: 'NF-2025-01100',
      valor_amortizacao: 62000.00, saldo_residual: 0,
      parcela_total: 30, parcela_atual: 29,
      observacao: 'Substituído por troca técnica em jun/2025 devido a falhas de uplink. Devolvido após instalação do substituto.',
    });

    // Histórico SN-DEMO-020: 1ª implantação (antes de assumir papel de substituto)
    await C('BI-HIST-020', {
      ativo_id: a020, cliente_id: cli3, projeto_id: proj3, contrato_id: ctr3,
      localidade_id: locNM2,
      status: 'DEVOLVIDO', situacao: 'ENCERRADO',
      monitoramento: 0, troca_tecnica: 0,
      data_inicio: '2020-01-01', data_fim: '2022-12-31',
      id_pricing: 'DC-OLT-CL3-2020',
      nf_saida: 'NF-2020-00030',
      nf_devolucao: 'NF-2022-03000',
      valor_amortizacao: 62000.00, saldo_residual: 0,
      parcela_total: 36, parcela_atual: 36,
    });

    // SN-DEMO-020: ciclo ativo como SUBSTITUTO (troca técnica concluída)
    await C('TT-DEMO-002', {
      ativo_id: a020,
      cliente_id: cli2,
      projeto_id: proj2,
      contrato_id: ctr2,
      localidade_id: locCF1,
      status: 'ATIVO',
      situacao: 'ATIVO',
      monitoramento: 0,
      troca_tecnica: 1,
      ciclo_substituto_id: idOrigE,
      data_inicio: '2025-06-01',
      id_pricing: 'DC-OLT-CL2-2025-TT',
      numero_serial_logico: 'OLT-CF1-OESTE-01',
      valor_amortizacao: 62000.00,
      saldo_residual: 61600.00,
      parcela_total: 60,
      parcela_atual: 1,
      observacao: 'Substituto após troca técnica do DC DM991 central sul. Em operação desde jun/2025.',
    });

    console.log(`[demo_historico] E1: SN-DEMO-019 (3 ciclos: 2 enc + 1 enc[orig troca])`);
    console.log(`[demo_historico] E1: SN-DEMO-020 (2 ciclos: 1 enc + 1 ativo[troca concluída])`);
  }

  // ╔══════════════════════════════════════════════════════════════════════════╗
  // ║  GRUPO E2: Troca técnica com cadeia — substituto também é trocado       ║
  // ╚══════════════════════════════════════════════════════════════════════════╝
  //
  // Cenário E2: SN-DEMO-003 (Nokia AirScale 5G — Setor A) foi implantado,
  //             depois substituído por SN-DEMO-004 (Nokia AirScale 5G — Setor B).
  //             SN-DEMO-003 ficou encerrado.
  //             SN-DEMO-004 foi então substituído por SN-DEMO-005 (que continua no
  //             estado atual já criado pelo seed anterior — DEVOLVIDO enc em BI-DEMO-0005).
  //             A "cadeia" mostra 3 gerações do mesmo ponto de implantação.
  //
  // SN-DEMO-003: BI-HIST-003 (DEVOLVIDO enc, 1ª geração)
  // SN-DEMO-004: BI-HIST-004 (DEVOLVIDO enc, 2ª geração, troca_tecnica→substituiu 003)
  //              + BI-DEMO-0004 já existe (PENDENTE, 3ª reativação na 000030002)
  // SN-DEMO-005: BI-DEMO-0005 já existe (DEVOLVIDO enc, 3ª geração troca)
  // ─────────────────────────────────────────────────────────────────────────

  if (a003 && a004 && a005) {
    // SN-DEMO-003: 1ª geração — implantado em TeleBR, devolvido
    const idCadeia1 = await C('BI-HIST-003', {
      ativo_id: a003, cliente_id: cli1, projeto_id: proj1, contrato_id: ctr1,
      localidade_id: locTB2,
      status: 'DEVOLVIDO', situacao: 'ENCERRADO',
      monitoramento: 0, troca_tecnica: 0,
      data_inicio: '2022-05-01', data_fim: '2024-04-30',
      id_pricing: 'NOKIA-AIR-CL1-2022',
      nf_saida: 'NF-2022-00401',
      nf_devolucao: 'NF-2024-00900',
      valor_amortizacao: 32000.00, saldo_residual: 0,
      parcela_total: 24, parcela_atual: 24,
    });

    // SN-DEMO-004: 2ª geração — substitui SN-DEMO-003 via troca técnica, depois devolvido
    const idCadeia2 = await C('BI-HIST-004-TT', {
      ativo_id: a004, cliente_id: cli1, projeto_id: proj1, contrato_id: ctr1,
      localidade_id: locTB2,
      status: 'DEVOLVIDO', situacao: 'ENCERRADO',
      monitoramento: 1, motivo_monitoramento: 'Degradação de sinal após upgrade de firmware',
      troca_tecnica: 1,
      ciclo_substituto_id: idCadeia1,
      data_inicio: '2024-05-01', data_fim: '2025-04-30',
      id_pricing: 'NOKIA-AIR-CL1-2024-TT',
      nf_saida: 'NF-2024-01000',
      nf_devolucao: 'NF-2025-00900',
      valor_amortizacao: 32000.00, saldo_residual: 0,
      parcela_total: 12, parcela_atual: 12,
      observacao: 'Substituto da 1ª geração. Devolvido após nova troca por SN-DEMO-005.',
    });

    // SN-DEMO-005: BI-DEMO-0005 já existe (DEVOLVIDO enc em 000030002)
    // Vamos atualizar o ciclo existente para marcar troca_tecnica e ciclo_substituto_id
    const cidBiDemo5 = await getCicloId(knex, buId, 'BI-DEMO-0005');
    if (cidBiDemo5) {
      await knex('base_instalada_ciclos').where({ id: cidBiDemo5 }).update({
        troca_tecnica: 1,
        ciclo_substituto_id: idCadeia2,
        observacao: '3ª geração — substituto da troca técnica de SN-DEMO-004. Devolvido ao fim do projeto 000030002.',
      });
      console.log(`[demo_historico] E2: Cadeia 3 gerações SN-DEMO-003→004→005 configurada`);
    }
  }

  // ╔══════════════════════════════════════════════════════════════════════════╗
  // ║  GRUPO EXTRA: SN-DEMO-017 · Datacom DM991 · 2 históricos              ║
  // ╚══════════════════════════════════════════════════════════════════════════╝

  if (a017) {
    await C('BI-HIST-017A', {
      ativo_id: a017, cliente_id: cli3, projeto_id: proj3, contrato_id: ctr3,
      localidade_id: locNM1,
      status: 'DEVOLVIDO', situacao: 'ENCERRADO',
      monitoramento: 0, troca_tecnica: 0,
      data_inicio: '2021-07-01', data_fim: '2022-12-31',
      id_pricing: 'ERI-RRU-CL3-2021',
      nf_saida: 'NF-2021-01200',
      nf_devolucao: 'NF-2022-02800',
      valor_amortizacao: 28000.00, saldo_residual: 0,
      parcela_total: 18, parcela_atual: 18,
    });
    await C('BI-HIST-017B', {
      ativo_id: a017, cliente_id: cli2, projeto_id: proj2, contrato_id: ctr2,
      localidade_id: locCF2,
      status: 'DEVOLVIDO', situacao: 'ENCERRADO',
      monitoramento: 0, troca_tecnica: 0,
      data_inicio: '2023-03-01', data_fim: '2024-12-31',
      id_pricing: 'ERI-RRU-CL2-2023',
      nf_saida: 'NF-2023-00305',
      nf_devolucao: 'NF-2024-03200',
      valor_amortizacao: 28000.00, saldo_residual: 0,
      parcela_total: 24, parcela_atual: 22,
    });
    console.log('[demo_historico] EXTRA: SN-DEMO-017 (3 ciclos: 2 enc + 1 em_devolucao)');
  }

  // ╔══════════════════════════════════════════════════════════════════════════╗
  // ║  Auto-vincular localidades aos novos ciclos ATIVOS sem localidade       ║
  // ╚══════════════════════════════════════════════════════════════════════════╝
  const semLoc = await knex('base_instalada_ciclos as bic')
    .where({ 'bic.business_unit_id': buId, 'bic.situacao': 'ATIVO' })
    .whereNull('bic.deleted_at')
    .whereNull('bic.localidade_id')
    .whereNotNull('bic.cliente_id')
    .whereNot('bic.ciclo_codigo', 'like', 'BI-SAMPLE-%')
    .select('bic.id', 'bic.ciclo_codigo', 'bic.cliente_id');

  let autoVinc = 0;
  for (const c of semLoc) {
    const l = await knex('localidades')
      .where({ business_unit_id: buId, cliente_id: c.cliente_id, status: 'ATIVO' })
      .whereNull('deleted_at')
      .first();
    if (l) {
      await knex('base_instalada_ciclos').where({ id: c.id }).update({ localidade_id: l.id });
      autoVinc++;
    }
  }
  if (autoVinc) console.log(`[demo_historico] Auto-vinculadas localidades em ${autoVinc} ciclos`);

  console.log(`\n[demo_historico] ✓ ${total} ciclos históricos criados/verificados`);
  console.log('[demo_historico] Resumo de cenários:');
  console.log('  Grupo B (2 ciclos):  SN-DEMO-001, 006, 008, 013, 015');
  console.log('  Grupo C (3 ciclos):  SN-DEMO-002, 010, 011, 016');
  console.log('  Grupo F (cancelam.): SN-DEMO-007, 009');
  console.log('  Grupo D (TT andam.): SN-DEMO-018 → substitui SN-DEMO-014');
  console.log('  Grupo E1 (TT concl.): SN-DEMO-020 → substituiu SN-DEMO-019');
  console.log('  Grupo E2 (cadeia 3):  SN-DEMO-003 → 004 → 005');
  console.log('  Extra (3 ciclos):    SN-DEMO-017');
  console.log('[demo_historico] Done ✓');
}
