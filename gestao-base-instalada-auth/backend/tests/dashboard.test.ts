import db from '../src/config/db';
import { DashboardService } from '../src/services/DashboardService';
import type { OperationalScope } from '../src/services/OperationalScopeService';

jest.setTimeout(30000);

// ─── Module-level fixture vars ────────────────────────────────────────────────

let buId: number;
let otherBuId: number;
let projetoId: number;
let clienteId: number;
let contratoId: number;
let ativoId: number;
let ativoId2: number;
let ativoId3: number;
let fabricanteId: number;
let tipoId: number;
let cicloAtivoId: number;
let cicloEncerradoId: number;
let cicloDevolucaoId: number;
let cicloSemVinculoId: number;

// ─── Helpers ──────────────────────────────────────────────────────────────────

function makeScope(overrides: Partial<OperationalScope> = {}): OperationalScope {
  return {
    userId: 1,
    businessUnitId: buId,
    roleId: 10,
    isGlobalBuAccess: true,
    allowedProjectIds: [],
    permissions: [],
    accessMode: 'GLOBAL_BU',
    ...overrides,
  };
}

// ─── Setup / Teardown ─────────────────────────────────────────────────────────

beforeAll(async () => {
  // Limpar dados residuais de execuções anteriores
  try {
    const stale = await db('business_units').whereIn('code', ['DSHMAIN', 'DSHOTH']).select('id');
    if (stale.length > 0) {
      const ids = stale.map((r: any) => r.id);
      await db('base_instalada_ciclos').whereIn('business_unit_id', ids).del();
      await db('cliente_contratos').whereIn('business_unit_id', ids).del();
      await db('cliente_projetos').whereIn('business_unit_id', ids).del();
      await db('contratos').whereIn('business_unit_id', ids).del();
      await db('clientes').whereIn('business_unit_id', ids).del();
      await db('projetos').whereIn('business_unit_id', ids).del();
      await db('ativos').whereIn('business_unit_id', ids).del();
      await db('modelos_ativo').whereIn('business_unit_id', ids).del();
      await db('tipos_ativo').whereIn('business_unit_id', ids).del();
      await db('tecnologias').whereIn('business_unit_id', ids).del();
      await db('fabricantes').whereIn('business_unit_id', ids).del();
      await db('business_units').whereIn('id', ids).del();
    }
  } catch { /* ignora erros de limpeza */ }

  // BUs
  [buId] = await db('business_units').insert({
    name: 'BU DSH Main',
    code: 'DSHMAIN',
  });
  [otherBuId] = await db('business_units').insert({
    name: 'BU DSH Other',
    code: 'DSHOTH',
  });

  // Fabricante
  [fabricanteId] = await db('fabricantes').insert({
    business_unit_id: buId,
    nome: 'Fab DSH',
    status: 'ATIVO',
  });

  // Tipo de Ativo
  [tipoId] = await db('tipos_ativo').insert({
    business_unit_id: buId,
    nome: 'Tipo DSH',
    status: 'ATIVO',
  });

  // Tecnologia
  const [tecnologiaId] = await db('tecnologias').insert({
    business_unit_id: buId,
    nome: 'Tec DSH',
    status: 'ATIVO',
  });

  // Modelo
  const [modeloId] = await db('modelos_ativo').insert({
    business_unit_id: buId,
    fabricante_id: fabricanteId,
    tecnologia_id: tecnologiaId,
    tipo_ativo_id: tipoId,
    nome: 'Modelo DSH',
    status: 'ATIVO',
  });

  // Projeto
  [projetoId] = await db('projetos').insert({
    business_unit_id: buId,
    codigo_projeto: 'PJ-DSH-001',
    nome_projeto: 'Projeto DSH',
    status: 'ATIVO',
  });

  // Cliente
  [clienteId] = await db('clientes').insert({
    business_unit_id: buId,
    razao_social: 'Cliente DSH SA',
    cnpj: '00000000000191',
    endereco: 'Rua DSH, 100',
    status: 'ATIVO',
  });

  // Contrato
  [contratoId] = await db('contratos').insert({
    business_unit_id: buId,
    projeto_id: projetoId,
    numero_contrato: 'CTR-DSH-001',
    tipo: 'CONTRATO',
    status: 'ATIVO',
  });

  // Relacionamentos cliente
  await db('cliente_projetos').insert({
    business_unit_id: buId,
    cliente_id: clienteId,
    projeto_id: projetoId,
    ativo: true,
  });
  await db('cliente_contratos').insert({
    business_unit_id: buId,
    cliente_id: clienteId,
    contrato_id: contratoId,
    ativo: true,
  });

  // Ativo 1 - status ATIVO
  [ativoId] = await db('ativos').insert({
    business_unit_id: buId,
    descricao: 'Ativo DSH 1',
    numero_serie: 'SN-DSH-001',
    fabricante_id: fabricanteId,
    tecnologia_id: tecnologiaId,
    modelo_id: modeloId,
    tipo_ativo_id: tipoId,
    status: 'ATIVO',
  });

  // Ativo 2 - status INATIVO (para ciclo sem vínculo)
  [ativoId2] = await db('ativos').insert({
    business_unit_id: buId,
    descricao: 'Ativo DSH 2',
    numero_serie: 'SN-DSH-002',
    fabricante_id: fabricanteId,
    tecnologia_id: tecnologiaId,
    modelo_id: modeloId,
    tipo_ativo_id: tipoId,
    status: 'INATIVO',
  });

  // Ativo 3 - para ciclo de devolução (único ativo ativo por ciclo ativo)
  [ativoId3] = await db('ativos').insert({
    business_unit_id: buId,
    descricao: 'Ativo DSH 3',
    numero_serie: 'SN-DSH-003',
    fabricante_id: fabricanteId,
    tecnologia_id: tecnologiaId,
    modelo_id: modeloId,
    tipo_ativo_id: tipoId,
    status: 'ATIVO',
  });

  // Ciclo 1: situacao ATIVO, ativo1, com cliente/projeto/contrato
  [cicloAtivoId] = await db('base_instalada_ciclos').insert({
    business_unit_id: buId,
    ativo_id: ativoId,
    cliente_id: clienteId,
    projeto_id: projetoId,
    contrato_id: contratoId,
    ciclo_codigo: 'BI-2025-DSH001',
    situacao: 'ATIVO',
    status: 'ATIVO',
    monitoramento: true,
    troca_tecnica: false,
    data_inicio: new Date().toISOString().slice(0, 10),
  });

  // Ciclo 2: situacao ENCERRADO, ativo1, com datas e valores financeiros
  [cicloEncerradoId] = await db('base_instalada_ciclos').insert({
    business_unit_id: buId,
    ativo_id: ativoId,
    cliente_id: clienteId,
    projeto_id: projetoId,
    contrato_id: contratoId,
    ciclo_codigo: 'BI-2025-DSH002',
    situacao: 'ENCERRADO',
    status: 'DEVOLVIDO',
    monitoramento: false,
    troca_tecnica: false,
    data_inicio: '2025-01-01',
    data_fim: '2025-03-31',
    valor_amortizacao: 1000,
    saldo_residual: 500,
  });

  // Ciclo 3: situacao ATIVO, ativo3, com nf_devolucao preenchido
  [cicloDevolucaoId] = await db('base_instalada_ciclos').insert({
    business_unit_id: buId,
    ativo_id: ativoId3,
    cliente_id: clienteId,
    projeto_id: projetoId,
    contrato_id: contratoId,
    ciclo_codigo: 'BI-2025-DSH003',
    situacao: 'ATIVO',
    status: 'ATIVO',
    monitoramento: true,
    troca_tecnica: false,
    nf_devolucao: 'NF-001',
    data_inicio: new Date().toISOString().slice(0, 10),
    valor_amortizacao: 2000,
    saldo_residual: 1500,
  });

  // Ciclo 4: situacao ATIVO, ativo_id = ativoId2, sem cliente/projeto/contrato
  [cicloSemVinculoId] = await db('base_instalada_ciclos').insert({
    business_unit_id: buId,
    ativo_id: ativoId2,
    cliente_id: null,
    projeto_id: null,
    contrato_id: null,
    ciclo_codigo: 'BI-2025-DSH004',
    situacao: 'ATIVO',
    status: 'ATIVO',
    monitoramento: false,
    troca_tecnica: false,
    data_inicio: new Date().toISOString().slice(0, 10),
  });
});

afterAll(async () => {
  await db('base_instalada_ciclos')
    .whereIn('id', [cicloAtivoId, cicloEncerradoId, cicloDevolucaoId, cicloSemVinculoId])
    .del();
  await db('cliente_contratos').where({ business_unit_id: buId }).del();
  await db('cliente_projetos').where({ business_unit_id: buId }).del();
  await db('contratos').whereIn('business_unit_id', [buId, otherBuId]).del();
  await db('clientes').whereIn('business_unit_id', [buId, otherBuId]).del();
  await db('projetos').whereIn('business_unit_id', [buId, otherBuId]).del();
  await db('ativos').whereIn('business_unit_id', [buId, otherBuId]).del();
  await db('modelos_ativo').whereIn('business_unit_id', [buId, otherBuId]).del();
  await db('tipos_ativo').whereIn('business_unit_id', [buId, otherBuId]).del();
  await db('tecnologias').whereIn('business_unit_id', [buId, otherBuId]).del();
  await db('fabricantes').whereIn('business_unit_id', [buId, otherBuId]).del();
  await db('business_units').whereIn('id', [buId, otherBuId]).del();
  await db.destroy();
});

// ─── KPIs básicos ─────────────────────────────────────────────────────────────

describe('DashboardService - KPIs básicos', () => {
  test('retorna KPIs no formato esperado', async () => {
    const result = await DashboardService.getDashboard(buId, makeScope());

    expect(result).toHaveProperty('kpis');
    expect(result.kpis).toMatchObject({
      totalAtivos: expect.any(Number),
      ciclosAtivos: expect.any(Number),
      ciclosEncerrados: expect.any(Number),
      ciclosEmDevolucao: expect.any(Number),
      tempoMedioCicloDias: expect.any(Number),
      valorAmortizacaoTotal: expect.any(Number),
      saldoResidualTotal: expect.any(Number),
      projetosAtivos: expect.any(Number),
      contratosAtivos: expect.any(Number),
      clientesAtivos: expect.any(Number),
    });
  });

  test('calcula ciclosAtivos (>= 3)', async () => {
    // cicloAtivo + cicloDevolucao + cicloSemVinculo = 3 ativos
    const result = await DashboardService.getDashboard(buId, makeScope());
    expect(result.kpis.ciclosAtivos).toBeGreaterThanOrEqual(3);
  });

  test('calcula ciclosEncerrados (>= 1)', async () => {
    const result = await DashboardService.getDashboard(buId, makeScope());
    expect(result.kpis.ciclosEncerrados).toBeGreaterThanOrEqual(1);
  });

  test('calcula ciclosEmDevolucao (>= 1)', async () => {
    // cicloDevolucaoId tem nf_devolucao definido e situacao ATIVO
    const result = await DashboardService.getDashboard(buId, makeScope());
    expect(result.kpis.ciclosEmDevolucao).toBeGreaterThanOrEqual(1);
  });

  test('calcula tempoMedioCicloDias (> 0)', async () => {
    // cicloEncerrado tem data_inicio e data_fim definidos
    const result = await DashboardService.getDashboard(buId, makeScope());
    expect(result.kpis.tempoMedioCicloDias).toBeGreaterThan(0);
  });

  test('calcula valorAmortizacaoTotal (>= 2000)', async () => {
    // cicloDevolucao (ATIVO) tem valor_amortizacao = 2000
    const result = await DashboardService.getDashboard(buId, makeScope());
    expect(result.kpis.valorAmortizacaoTotal).toBeGreaterThanOrEqual(2000);
  });

  test('calcula saldoResidualTotal (>= 1500)', async () => {
    // cicloDevolucao (ATIVO) tem saldo_residual = 1500
    const result = await DashboardService.getDashboard(buId, makeScope());
    expect(result.kpis.saldoResidualTotal).toBeGreaterThanOrEqual(1500);
  });

  test('retorna zero quando BU vazia', async () => {
    const result = await DashboardService.getDashboard(otherBuId, makeScope({ businessUnitId: otherBuId }));

    expect(result.kpis.totalAtivos).toBe(0);
    expect(result.kpis.ciclosAtivos).toBe(0);
    expect(result.kpis.ciclosEncerrados).toBe(0);
    expect(result.kpis.ciclosEmDevolucao).toBe(0);
    expect(result.kpis.valorAmortizacaoTotal).toBe(0);
    expect(result.kpis.saldoResidualTotal).toBe(0);
  });
});

// ─── Escopo BU ────────────────────────────────────────────────────────────────

describe('DashboardService - Escopo BU', () => {
  test('respeita BU (r1.kpis.totalAtivos > r2.kpis.totalAtivos)', async () => {
    const r1 = await DashboardService.getDashboard(buId, makeScope());
    const r2 = await DashboardService.getDashboard(otherBuId, makeScope({ businessUnitId: otherBuId }));

    expect(r1.kpis.totalAtivos).toBeGreaterThan(r2.kpis.totalAtivos);
  });

  test('PROJECT_RESTRICTED com projetos permitidos retorna ciclosAtivos > 0', async () => {
    const restrictedScope = makeScope({
      accessMode: 'PROJECT_RESTRICTED',
      isGlobalBuAccess: false,
      allowedProjectIds: [projetoId],
    });

    const result = await DashboardService.getDashboard(buId, restrictedScope);
    expect(result.kpis.ciclosAtivos).toBeGreaterThan(0);
  });

  test('PROJECT_RESTRICTED sem projetos retorna ciclosAtivos === 0', async () => {
    const restrictedScope = makeScope({
      accessMode: 'PROJECT_RESTRICTED',
      isGlobalBuAccess: false,
      allowedProjectIds: [],
    });

    const result = await DashboardService.getDashboard(buId, restrictedScope);
    expect(result.kpis.ciclosAtivos).toBe(0);
  });
});

// ─── Filtros ──────────────────────────────────────────────────────────────────

describe('DashboardService - Filtros', () => {
  test('filtro por projeto retorna dados', async () => {
    const result = await DashboardService.getDashboard(buId, makeScope(), { projeto_id: projetoId });

    expect(result.kpis.ciclosAtivos).toBeGreaterThan(0);
    expect(result.filtrosAplicados).toMatchObject({ projeto_id: projetoId });
  });

  test('filtro por projeto não permitido em PROJECT_RESTRICTED retorna zeros', async () => {
    const outroProjetoId = 999999;
    const restrictedScope = makeScope({
      accessMode: 'PROJECT_RESTRICTED',
      isGlobalBuAccess: false,
      allowedProjectIds: [projetoId],
    });

    const result = await DashboardService.getDashboard(buId, restrictedScope, { projeto_id: outroProjetoId });

    expect(result.kpis.ciclosAtivos).toBe(0);
    expect(result.kpis.ciclosEncerrados).toBe(0);
  });
});

// ─── Distribuicoes ────────────────────────────────────────────────────────────

describe('DashboardService - Distribuicoes', () => {
  test('retorna distribuicoes no formato correto', async () => {
    const result = await DashboardService.getDashboard(buId, makeScope());

    expect(result).toHaveProperty('distribuicoes');
    expect(result.distribuicoes).toMatchObject({
      ativosPorStatus: expect.any(Array),
      ciclosPorStatus: expect.any(Array),
      ciclosPorStatusOperacional: expect.any(Array),
      ativosPorTipo: expect.any(Array),
      ativosPorFabricante: expect.any(Array),
      ciclosPorProjeto: expect.any(Array),
    });
  });

  test('ativosPorStatus tem items com status e total', async () => {
    const result = await DashboardService.getDashboard(buId, makeScope());

    expect(result.distribuicoes.ativosPorStatus.length).toBeGreaterThan(0);
    for (const item of result.distribuicoes.ativosPorStatus) {
      expect(item).toHaveProperty('status');
      expect(item).toHaveProperty('total');
      expect(typeof item.status).toBe('string');
      expect(typeof item.total).toBe('number');
    }
  });
});

// ─── Alertas ─────────────────────────────────────────────────────────────────

describe('DashboardService - Alertas', () => {
  test('retorna alertas em devolucao (length >= 1)', async () => {
    const result = await DashboardService.getDashboard(buId, makeScope());

    expect(result.alertas.ativosEmDevolucao.length).toBeGreaterThanOrEqual(1);

    const alerta = result.alertas.ativosEmDevolucao[0];
    expect(alerta).toHaveProperty('id');
    expect(alerta).toHaveProperty('ciclo_codigo');
    expect(alerta).toHaveProperty('nf_devolucao');
    expect(alerta.nf_devolucao).toBe('NF-001');
  });

  test('retorna ciclos sem vinculo (length >= 1)', async () => {
    const result = await DashboardService.getDashboard(buId, makeScope());

    expect(result.alertas.ciclosSemVinculoCompleto.length).toBeGreaterThanOrEqual(1);

    const semVinculo = result.alertas.ciclosSemVinculoCompleto.find(
      (c: any) => c.id === cicloSemVinculoId
    );
    expect(semVinculo).toBeDefined();
    expect(semVinculo).toHaveProperty('ciclo_codigo');
    expect(semVinculo).toHaveProperty('ativo_descricao');
  });
});

// ─── Recentes ─────────────────────────────────────────────────────────────────

describe('DashboardService - Recentes', () => {
  test('retorna ciclosRecentes com ciclo_codigo', async () => {
    const result = await DashboardService.getDashboard(buId, makeScope());

    expect(result.recentes.ciclosRecentes.length).toBeGreaterThan(0);

    for (const ciclo of result.recentes.ciclosRecentes) {
      expect(ciclo).toHaveProperty('ciclo_codigo');
      expect(ciclo).toHaveProperty('id');
      expect(ciclo).toHaveProperty('situacao');
    }
  });

  test('retorna ativosRecentes com descricao', async () => {
    const result = await DashboardService.getDashboard(buId, makeScope());

    expect(result.recentes.ativosRecentes.length).toBeGreaterThan(0);

    for (const ativo of result.recentes.ativosRecentes) {
      expect(ativo).toHaveProperty('descricao');
      expect(ativo).toHaveProperty('id');
      expect(ativo).toHaveProperty('status');
    }
  });
});
