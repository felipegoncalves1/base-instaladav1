import { BaseInstaladaService } from '../src/services/BaseInstaladaService';
import db from '../src/config/db';
import type { OperationalScope } from '../src/services/OperationalScopeService';

jest.setTimeout(30000);

const actorId = 1;

function makeScope(buId: number, overrides: Partial<OperationalScope> = {}): OperationalScope {
  return {
    userId: actorId,
    businessUnitId: buId,
    roleId: 10,
    isGlobalBuAccess: true,
    allowedProjectIds: [],
    permissions: [],
    accessMode: 'GLOBAL_BU',
    ...overrides,
  };
}

interface Fixture {
  buId: number;
  otherBuId: number;
  ativoId: number;
  ativo2Id: number;
  ativo3Id: number;
  clienteId: number;
  projetoId: number;
  contratoId: number;
}

async function buildFixture(prefix: string): Promise<Fixture> {
  const stale = await db('business_units').whereIn('code', [`TLBU${prefix.slice(0,4).toUpperCase()}`, `TLOT${prefix.slice(0,3).toUpperCase()}`]).select('id');
  if (stale.length > 0) {
    const ids = stale.map((r: any) => r.id);
    await db('audit_logs').where('entity', 'base_instalada_ciclos').whereIn('record_id',
      db('base_instalada_ciclos').whereIn('business_unit_id', ids).select('id')
    ).del().catch(() => {});
    await db('ciclo_status_history').whereIn('ciclo_id',
      db('base_instalada_ciclos').whereIn('business_unit_id', ids).select('id')
    ).del().catch(() => {});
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

  const [buId] = await db('business_units').insert({ name: `BU TL ${prefix}`, code: `TLBU${prefix.slice(0,4).toUpperCase()}` });
  const [otherBuId] = await db('business_units').insert({ name: `BU TL OTH ${prefix}`, code: `TLOT${prefix.slice(0,3).toUpperCase()}` });

  const [fabId] = await db('fabricantes').insert({ business_unit_id: buId, nome: `FabTL${prefix}`, status: 'ATIVO' });
  const [tecId] = await db('tecnologias').insert({ business_unit_id: buId, nome: `TecTL${prefix}`, status: 'ATIVO' });
  const [tipoId] = await db('tipos_ativo').insert({ business_unit_id: buId, nome: `TipoTL${prefix}`, status: 'ATIVO' });
  const [modeloId] = await db('modelos_ativo').insert({
    business_unit_id: buId, fabricante_id: fabId, tecnologia_id: tecId,
    tipo_ativo_id: tipoId, nome: `ModeloTL${prefix}`, status: 'ATIVO',
  });
  const [ativoId] = await db('ativos').insert({
    business_unit_id: buId, descricao: `Ativo TL ${prefix}`,
    numero_serie: `SNTL-${prefix}-001`, fabricante_id: fabId,
    tecnologia_id: tecId, modelo_id: modeloId, tipo_ativo_id: tipoId, status: 'ATIVO',
  });
  const [ativo2Id] = await db('ativos').insert({
    business_unit_id: buId, descricao: `Ativo TL2 ${prefix}`,
    numero_serie: `SNTL-${prefix}-002`, fabricante_id: fabId,
    tecnologia_id: tecId, modelo_id: modeloId, tipo_ativo_id: tipoId, status: 'ATIVO',
  });
  const [ativo3Id] = await db('ativos').insert({
    business_unit_id: buId, descricao: `Ativo TL3 ${prefix}`,
    numero_serie: `SNTL-${prefix}-003`, fabricante_id: fabId,
    tecnologia_id: tecId, modelo_id: modeloId, tipo_ativo_id: tipoId, status: 'ATIVO',
  });

  const [projetoId] = await db('projetos').insert({
    business_unit_id: buId, codigo_projeto: `PJ-TL-${prefix}`,
    nome_projeto: `Projeto TL ${prefix}`, status: 'ATIVO',
  });
  const [clienteId] = await db('clientes').insert({
    business_unit_id: buId, razao_social: `Cliente TL ${prefix} SA`,
    cnpj: `${prefix.padStart(14, '0').slice(0, 14)}`, endereco: `Rua TL ${prefix}, 1`, status: 'ATIVO',
  });
  const [contratoId] = await db('contratos').insert({
    business_unit_id: buId, projeto_id: projetoId,
    numero_contrato: `CTR-TL-${prefix}`, tipo: 'CONTRATO', status: 'ATIVO',
  });
  await db('cliente_projetos').insert({ business_unit_id: buId, cliente_id: clienteId, projeto_id: projetoId, ativo: true });
  await db('cliente_contratos').insert({ business_unit_id: buId, cliente_id: clienteId, contrato_id: contratoId, ativo: true });

  return { buId, otherBuId, ativoId, ativo2Id, ativo3Id, clienteId, projetoId, contratoId };
}

// ─── Test helper: force status change without state machine (setup only) ──────

async function forceStatus(cicloId: number, fromStatus: string, toStatus: string, actorId: number): Promise<void> {
  await db('base_instalada_ciclos').where('id', cicloId).update({
    status: toStatus,
    situacao: ['CANCELADO', 'ENCERRADO', 'INATIVO'].includes(toStatus) ? 'ENCERRADO' : 'ATIVO',
  });
  await db('audit_logs').insert({
    actor_user_id: actorId,
    action: 'edicao_ciclo',
    entity: 'base_instalada_ciclos',
    record_id: cicloId,
    result: 'SUCCESS',
    old_values: JSON.stringify({ status: fromStatus }),
    new_values: JSON.stringify({ status: toStatus }),
  });
}

async function destroyFixture(f: Fixture): Promise<void> {
  await db('audit_logs').where('entity', 'base_instalada_ciclos').whereIn('record_id', function() {
    this.select('id').from('base_instalada_ciclos').whereIn('business_unit_id', [f.buId, f.otherBuId]);
  }).del().catch(() => {});
  await db('ciclo_status_history').whereIn('ciclo_id', function() {
    this.select('id').from('base_instalada_ciclos').whereIn('business_unit_id', [f.buId, f.otherBuId]);
  }).del().catch(() => {});
  await db('base_instalada_ciclos').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('cliente_contratos').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('cliente_projetos').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('contratos').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('clientes').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('projetos').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('ativos').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('modelos_ativo').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('tipos_ativo').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('tecnologias').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('fabricantes').whereIn('business_unit_id', [f.buId, f.otherBuId]).del();
  await db('business_units').whereIn('id', [f.buId, f.otherBuId]).del();
}

afterAll(async () => { await db.destroy(); });

// â”€â”€â”€ Acesso e validaÃ§Ã£o â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

describe('Timeline - Acesso e validaÃ§Ã£o', () => {
  let f: Fixture;
  let cicloId: number;

  beforeAll(async () => {
    f = await buildFixture('TLAC');
    const { id } = await BaseInstaladaService.createCiclo(f.buId, { ativo_id: f.ativoId, monitoramento: 'SIM' }, makeScope(f.buId), actorId);
    cicloId = id;
  });
  afterAll(async () => { await destroyFixture(f); });

  test('retorna 404 para ciclo inexistente', async () => {
    await expect(BaseInstaladaService.getTimeline(999999, f.buId, makeScope(f.buId)))
      .rejects.toMatchObject({ status: 404 });
  });

  test('retorna 404 para ciclo de outra BU', async () => {
    await expect(BaseInstaladaService.getTimeline(cicloId, f.otherBuId, makeScope(f.otherBuId)))
      .rejects.toMatchObject({ status: 404 });
  });

  test('bloqueia PROJECT_RESTRICTED sem acesso ao projeto do ciclo', async () => {
    const { id: cId } = await BaseInstaladaService.createCiclo(
      f.buId,
      { ativo_id: f.ativo2Id, cliente_id: f.clienteId, projeto_id: f.projetoId, contrato_id: f.contratoId, status: 'EM_IMPLANTACAO', monitoramento: 'SIM' },
      makeScope(f.buId), actorId
    );
    const restrictedScope = makeScope(f.buId, { accessMode: 'PROJECT_RESTRICTED', allowedProjectIds: [99999] });
    await expect(BaseInstaladaService.getTimeline(cId, f.buId, restrictedScope))
      .rejects.toMatchObject({ status: 403 });
  });

  test('permite PROJECT_RESTRICTED com projeto autorizado', async () => {
    const { id: cId } = await BaseInstaladaService.createCiclo(
      f.buId,
      { ativo_id: f.ativo3Id, cliente_id: f.clienteId, projeto_id: f.projetoId, contrato_id: f.contratoId, status: 'EM_IMPLANTACAO', monitoramento: 'SIM' },
      makeScope(f.buId), actorId
    );
    const authorizedScope = makeScope(f.buId, { accessMode: 'PROJECT_RESTRICTED', allowedProjectIds: [f.projetoId] });
    const result = await BaseInstaladaService.getTimeline(cId, f.buId, authorizedScope);
    expect(result.ciclo.id).toBe(cId);
  });
});

// â”€â”€â”€ Estrutura bÃ¡sica â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

describe('Timeline - Estrutura bÃ¡sica', () => {
  let f: Fixture;
  let cicloId: number;

  beforeAll(async () => {
    f = await buildFixture('TLST');
    const { id } = await BaseInstaladaService.createCiclo(
      f.buId, { ativo_id: f.ativoId, monitoramento: 'SIM' }, makeScope(f.buId), actorId
    );
    cicloId = id;
  });
  afterAll(async () => { await destroyFixture(f); });

  test('retorna objeto com ciclo, timeline e resumo', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    expect(result).toHaveProperty('ciclo');
    expect(result).toHaveProperty('timeline');
    expect(result).toHaveProperty('resumo');
    expect(result.ciclo.id).toBe(cicloId);
    expect(result.ciclo.ciclo_codigo).toMatch(/^BI-/);
  });

  test('ciclo bÃ¡sico tem status_atual e situacao', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    expect(result.ciclo.status_atual).toBeDefined();
    expect(result.ciclo.situacao).toBeDefined();
  });

  test('nÃ£o expÃµe campos sensÃ­veis', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    const json = JSON.stringify(result);
    expect(json).not.toContain('password');
    expect(json).not.toContain('token');
    expect(json).not.toContain('password_hash');
  });
});

// â”€â”€â”€ Timeline com eventos â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

describe('Timeline - Eventos', () => {
  let f: Fixture;
  let cicloId: number;

  beforeAll(async () => {
    f = await buildFixture('TLEV');
    const { id } = await BaseInstaladaService.createCiclo(
      f.buId, { ativo_id: f.ativoId, status: 'PENDENTE', monitoramento: 'SIM' }, makeScope(f.buId), actorId
    );
    cicloId = id;
    await forceStatus(cicloId, 'PENDENTE', 'EM_IMPLANTACAO', actorId);
    await forceStatus(cicloId, 'EM_IMPLANTACAO', 'ATIVO', actorId);
  });
  afterAll(async () => { await destroyFixture(f); });

  test('retorna pelo menos 3 eventos (criaÃ§Ã£o + 2 status)', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    expect(result.timeline.length).toBeGreaterThanOrEqual(3);
  });

  test('primeiro evento Ã© CRIACAO', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    expect(result.timeline[0].tipo).toBe('CRIACAO');
    expect(result.timeline[0].status_novo).toBe('PENDENTE');
  });

  test('timeline estÃ¡ ordenada cronologicamente', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    const dates = result.timeline.map((e: any) => new Date(e.data_hora).getTime());
    for (let i = 1; i < dates.length; i++) {
      expect(dates[i]).toBeGreaterThanOrEqual(dates[i - 1]);
    }
  });

  test('evento de ALTERACAO_STATUS PENDENTE â†’ EM_IMPLANTACAO existe', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    const statusChange = result.timeline.find((e: any) =>
      e.tipo === 'ALTERACAO_STATUS' && e.status_anterior === 'PENDENTE' && e.status_novo === 'EM_IMPLANTACAO'
    );
    expect(statusChange).toBeDefined();
  });

  test('evento de ALTERACAO_STATUS tem duracao_status_anterior calculada', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    const statusChange = result.timeline.find((e: any) => e.tipo === 'ALTERACAO_STATUS');
    expect(statusChange?.duracao_status_anterior).not.toBeNull();
    expect(statusChange?.duracao_status_anterior).toHaveProperty('dias');
    expect(statusChange?.duracao_status_anterior).toHaveProperty('horas');
    expect(statusChange?.duracao_status_anterior).toHaveProperty('texto');
  });

  test('evento de ALTERACAO_STATUS EM_IMPLANTACAO â†’ ATIVO existe', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    const ev = result.timeline.find((e: any) =>
      e.tipo === 'ALTERACAO_STATUS' && e.status_anterior === 'EM_IMPLANTACAO' && e.status_novo === 'ATIVO'
    );
    expect(ev).toBeDefined();
  });

  test('cada evento tem id, tipo, titulo, data_hora e usuario', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    for (const ev of result.timeline) {
      expect(ev.id).toBeDefined();
      expect(ev.tipo).toBeDefined();
      expect(ev.titulo).toBeDefined();
      expect(ev.data_hora).toBeDefined();
      expect(ev.usuario).toBeDefined();
    }
  });
});

// â”€â”€â”€ Resumo e duraÃ§Ã£o â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

describe('Timeline - Resumo', () => {
  let f: Fixture;
  let cicloId: number;

  beforeAll(async () => {
    f = await buildFixture('TLRS');
    const { id } = await BaseInstaladaService.createCiclo(
      f.buId, { ativo_id: f.ativoId, status: 'PENDENTE', monitoramento: 'SIM' }, makeScope(f.buId), actorId
    );
    cicloId = id;
    await forceStatus(cicloId, 'PENDENTE', 'EM_IMPLANTACAO', actorId);
    await forceStatus(cicloId, 'EM_IMPLANTACAO', 'ATIVO', actorId);
  });
  afterAll(async () => { await destroyFixture(f); });

  test('resumo tem duracao_total e duracao_por_status', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    expect(result.resumo).toHaveProperty('duracao_total');
    expect(result.resumo).toHaveProperty('duracao_por_status');
    expect(Array.isArray(result.resumo.duracao_por_status)).toBe(true);
  });

  test('status atual em aberto quando ciclo estÃ¡ ATIVO', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    const ativoEntry = result.resumo.duracao_por_status.find((d: any) => d.status === 'ATIVO');
    expect(ativoEntry).toBeDefined();
    expect(ativoEntry?.em_aberto).toBe(true);
  });

  test('duracao_total tem texto formatado', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    expect(result.resumo.duracao_total?.texto).toBeDefined();
    expect(typeof result.resumo.duracao_total?.texto).toBe('string');
  });
});

// â”€â”€â”€ Encerramento â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

describe('Timeline - Encerramento', () => {
  let f: Fixture;
  let cicloId: number;

  beforeAll(async () => {
    f = await buildFixture('TLEN');
    const { id } = await BaseInstaladaService.createCiclo(
      f.buId, { ativo_id: f.ativoId, status: 'PENDENTE', monitoramento: 'SIM' }, makeScope(f.buId), actorId
    );
    cicloId = id;
    await forceStatus(cicloId, 'PENDENTE', 'ATIVO', actorId);
    await BaseInstaladaService.encerrarCiclo(cicloId, f.buId, {
      statusFinal: 'DEVOLVIDO',
      motivoEncerramento: 'Contrato expirado',
      observacao: 'Devolvido ao fornecedor',
      nf_devolucao: 'NF-TEST-001',
    }, makeScope(f.buId), actorId);
  });
  afterAll(async () => { await destroyFixture(f); });

  test('timeline contÃ©m evento de ENCERRAMENTO', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    const ev = result.timeline.find((e: any) => e.tipo === 'ENCERRAMENTO');
    expect(ev).toBeDefined();
    expect(ev?.status_novo).toBe('DEVOLVIDO');
  });

  test('evento ENCERRAMENTO tem motivo nos metadados', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    const ev = result.timeline.find((e: any) => e.tipo === 'ENCERRAMENTO');
    expect(ev?.metadados?.motivo).toBe('Contrato expirado');
  });

  test('ciclo encerrado nÃ£o tem status em aberto no resumo', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    const abertos = result.resumo.duracao_por_status.filter((d: any) => d.em_aberto);
    expect(abertos).toHaveLength(0);
  });
});

// â”€â”€â”€ Fallback sem auditoria â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

describe('Timeline - Fallback', () => {
  let f: Fixture;
  let cicloId: number;

  beforeAll(async () => {
    f = await buildFixture('TLFB');
    const { id } = await BaseInstaladaService.createCiclo(
      f.buId, { ativo_id: f.ativoId, monitoramento: 'SIM' }, makeScope(f.buId), actorId
    );
    cicloId = id;
    // Delete all audit logs for this ciclo to simulate missing audit
    await db('audit_logs').where('entity', 'base_instalada_ciclos').where('record_id', cicloId).del();
  });
  afterAll(async () => { await destroyFixture(f); });

  test('retorna limitacao quando nÃ£o hÃ¡ auditoria', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    expect(result.timeline).toHaveLength(0);
    expect(result.limitacao).toBeDefined();
    expect(typeof result.limitacao).toBe('string');
  });

  test('ainda retorna ciclo mesmo sem auditoria', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    expect(result.ciclo.id).toBe(cicloId);
  });
});

// ─── Períodos por status ──────────────────────────────────────────────────────

describe('Timeline - Períodos por status', () => {
  let f: Fixture;
  let cicloId: number;
  let cicloEncId: number;
  let cicloFinId: number;

  beforeAll(async () => {
    f = await buildFixture('TLPR');
    // Ciclo com PENDENTE → EM_IMPLANTACAO → ATIVO (em aberto)
    const { id } = await BaseInstaladaService.createCiclo(
      f.buId, { ativo_id: f.ativoId, status: 'PENDENTE', monitoramento: 'SIM' }, makeScope(f.buId), actorId
    );
    cicloId = id;
    await forceStatus(cicloId, 'PENDENTE', 'EM_IMPLANTACAO', actorId);
    await forceStatus(cicloId, 'EM_IMPLANTACAO', 'ATIVO', actorId);

    // Ciclo encerrado
    const { id: eId } = await BaseInstaladaService.createCiclo(
      f.buId, { ativo_id: f.ativo2Id, status: 'PENDENTE', monitoramento: 'SIM' }, makeScope(f.buId), actorId
    );
    cicloEncId = eId;
    await forceStatus(cicloEncId, 'PENDENTE', 'ATIVO', actorId);
    await BaseInstaladaService.encerrarCiclo(cicloEncId, f.buId, {
      statusFinal: 'DEVOLVIDO', motivoEncerramento: 'Contrato expirado', observacao: 'OK',
    }, makeScope(f.buId), actorId);

    // Ciclo com alteração financeira (não deve criar novo período)
    const { id: fId } = await BaseInstaladaService.createCiclo(
      f.buId, { ativo_id: f.ativo3Id, status: 'PENDENTE', monitoramento: 'SIM' }, makeScope(f.buId), actorId
    );
    cicloFinId = fId;
    await BaseInstaladaService.updateCiclo(cicloFinId, f.buId, { valor_amortizacao: 1500 }, makeScope(f.buId), actorId);
  });
  afterAll(async () => { await destroyFixture(f); });

  test('periodos_status é retornado no resumo', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    expect(result.resumo).toHaveProperty('periodos_status');
    expect(Array.isArray(result.resumo.periodos_status)).toBe(true);
  });

  test('periodos_status tem 3 entradas para PENDENTE → EM_IMPLANTACAO → ATIVO', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    expect(result.resumo.periodos_status.length).toBe(3);
  });

  test('PENDENTE inicia na criação e tem fim quando mudou para EM_IMPLANTACAO', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    const pendente = result.resumo.periodos_status.find((p: any) => p.status === 'PENDENTE');
    expect(pendente).toBeDefined();
    expect(pendente.inicio).toBeDefined();
    expect(pendente.fim).not.toBeNull();
    expect(pendente.vigente).toBe(false);
    expect(pendente.inicio_formatado).toMatch(/\d{2}\/\d{2}\/\d{4} \d{2}:\d{2}/);
    expect(pendente.fim_formatado).toMatch(/\d{2}\/\d{2}\/\d{4} \d{2}:\d{2}/);
  });

  test('EM_IMPLANTACAO inicia no mesmo horário em que PENDENTE terminou', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    const pendente = result.resumo.periodos_status.find((p: any) => p.status === 'PENDENTE');
    const emImpl = result.resumo.periodos_status.find((p: any) => p.status === 'EM_IMPLANTACAO');
    expect(pendente).toBeDefined();
    expect(emImpl).toBeDefined();
    expect(emImpl.inicio).toBe(pendente.fim);
  });

  test('ATIVO está vigente: fim = null e fim_formatado = "Vigente"', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    const ativo = result.resumo.periodos_status.find((p: any) => p.status === 'ATIVO');
    expect(ativo).toBeDefined();
    expect(ativo.fim).toBeNull();
    expect(ativo.vigente).toBe(true);
    expect(ativo.fim_formatado).toBe('Vigente');
  });

  test('início formatado no padrão dd/mm/aaaa hh:mm', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    for (const p of result.resumo.periodos_status) {
      expect(p.inicio_formatado).toMatch(/^\d{2}\/\d{2}\/\d{4} \d{2}:\d{2}$/);
    }
  });

  test('ciclo encerrado tem todos os períodos com fim preenchido', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloEncId, f.buId, makeScope(f.buId));
    const abertos = result.resumo.periodos_status.filter((p: any) => p.vigente);
    expect(abertos).toHaveLength(0);
    for (const p of result.resumo.periodos_status) {
      expect(p.fim).not.toBeNull();
      expect(p.fim_formatado).toMatch(/\d{2}\/\d{2}\/\d{4} \d{2}:\d{2}/);
    }
  });

  test('alteração financeira não cria novo período de status', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloFinId, f.buId, makeScope(f.buId));
    // Only PENDENTE (no status change happened, just financial update)
    const statusNames = result.resumo.periodos_status.map((p: any) => p.status);
    expect(statusNames).toEqual(['PENDENTE']);
  });

  test('duracao_por_status ainda presente para compatibilidade', async () => {
    const result = await BaseInstaladaService.getTimeline(cicloId, f.buId, makeScope(f.buId));
    expect(result.resumo.duracao_por_status).toBeDefined();
    expect(Array.isArray(result.resumo.duracao_por_status)).toBe(true);
  });
});


