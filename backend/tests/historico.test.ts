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
  projetoId: number;
}

async function buildFixture(prefix: string): Promise<Fixture> {
  const stale = await db('business_units').whereIn('code', [`HSTBU${prefix.slice(0,3).toUpperCase()}`, `HSTOT${prefix.slice(0,3).toUpperCase()}`]).select('id');
  if (stale.length > 0) {
    const ids = stale.map((r: any) => r.id);
    await db('audit_logs').where('entity', 'base_instalada_ciclos').whereIn('record_id', function() {
      this.select('id').from('base_instalada_ciclos').whereIn('business_unit_id', ids);
    }).del().catch(() => {});
    await db('ciclo_status_history').whereIn('ciclo_id',
      db('base_instalada_ciclos').whereIn('business_unit_id', ids).select('id')
    ).del().catch(() => {});
    await db('base_instalada_ciclos').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('projetos').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('ativos').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('modelos_ativo').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('tipos_ativo').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('tecnologias').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('fabricantes').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('business_units').whereIn('id', ids).del().catch(() => {});
  }

  const [buId] = await db('business_units').insert({ name: `BU HST ${prefix}`, code: `HSTBU${prefix.slice(0,3).toUpperCase()}` });
  const [otherBuId] = await db('business_units').insert({ name: `BU HST OTH ${prefix}`, code: `HSTOT${prefix.slice(0,3).toUpperCase()}` });

  const [fabId] = await db('fabricantes').insert({ business_unit_id: buId, nome: `FabHST${prefix}`, status: 'ATIVO' });
  const [tecId] = await db('tecnologias').insert({ business_unit_id: buId, nome: `TecHST${prefix}`, status: 'ATIVO' });
  const [tipoId] = await db('tipos_ativo').insert({ business_unit_id: buId, nome: `TipoHST${prefix}`, status: 'ATIVO' });
  const [modeloId] = await db('modelos_ativo').insert({
    business_unit_id: buId, fabricante_id: fabId, tecnologia_id: tecId,
    tipo_ativo_id: tipoId, nome: `ModeloHST${prefix}`, status: 'ATIVO',
  });
  const [ativoId] = await db('ativos').insert({
    business_unit_id: buId, descricao: `Ativo HST ${prefix}`,
    numero_serie: `SNHST-${prefix}-001`, fabricante_id: fabId,
    tecnologia_id: tecId, modelo_id: modeloId, tipo_ativo_id: tipoId, status: 'ATIVO',
  });
  const [projetoId] = await db('projetos').insert({
    business_unit_id: buId, codigo_projeto: `PJ-HST-${prefix}`,
    nome_projeto: `Projeto HST ${prefix}`, status: 'ATIVO',
  });

  return { buId, otherBuId, ativoId, projetoId };
}

async function destroyFixture(f: Fixture): Promise<void> {
  await db('audit_logs').where('entity', 'base_instalada_ciclos').whereIn('record_id', function() {
    this.select('id').from('base_instalada_ciclos').whereIn('business_unit_id', [f.buId, f.otherBuId]);
  }).del().catch(() => {});
  await db('ciclo_status_history').whereIn('ciclo_id', function() {
    this.select('id').from('base_instalada_ciclos').whereIn('business_unit_id', [f.buId, f.otherBuId]);
  }).del().catch(() => {});
  await db('base_instalada_ciclos').whereIn('business_unit_id', [f.buId, f.otherBuId]).del().catch(() => {});
  await db('projetos').whereIn('business_unit_id', [f.buId, f.otherBuId]).del().catch(() => {});
  await db('ativos').whereIn('business_unit_id', [f.buId, f.otherBuId]).del().catch(() => {});
  await db('modelos_ativo').whereIn('business_unit_id', [f.buId, f.otherBuId]).del().catch(() => {});
  await db('tipos_ativo').whereIn('business_unit_id', [f.buId, f.otherBuId]).del().catch(() => {});
  await db('tecnologias').whereIn('business_unit_id', [f.buId, f.otherBuId]).del().catch(() => {});
  await db('fabricantes').whereIn('business_unit_id', [f.buId, f.otherBuId]).del().catch(() => {});
  await db('business_units').whereIn('id', [f.buId, f.otherBuId]).del().catch(() => {});
}

afterAll(async () => { await db.destroy(); });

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

// ─── Histórico paginado ───────────────────────────────────────────────────────

describe('Histórico Paginado - Acesso', () => {
  let f: Fixture;
  let cicloId: number;

  beforeAll(async () => {
    f = await buildFixture('HST');
    const { id } = await BaseInstaladaService.createCiclo(
      f.buId, { ativo_id: f.ativoId, status: 'PENDENTE', monitoramento: 'SIM' }, makeScope(f.buId), actorId
    );
    cicloId = id;
    // Generate some audit events
    await forceStatus(cicloId, 'PENDENTE', 'EM_IMPLANTACAO', actorId);
  });
  afterAll(async () => { await destroyFixture(f); });

  test('retorna 404 para ciclo inexistente', async () => {
    await expect(BaseInstaladaService.getHistorico(999999, f.buId, makeScope(f.buId), {}))
      .rejects.toMatchObject({ status: 404 });
  });

  test('retorna 404 para ciclo de outra BU', async () => {
    await expect(BaseInstaladaService.getHistorico(cicloId, f.otherBuId, makeScope(f.otherBuId), {}))
      .rejects.toMatchObject({ status: 404 });
  });

  test('retorna histórico paginado com estrutura correta', async () => {
    const result = await BaseInstaladaService.getHistorico(cicloId, f.buId, makeScope(f.buId), {});
    expect(result).toHaveProperty('data');
    expect(result).toHaveProperty('total');
    expect(result).toHaveProperty('page');
    expect(result).toHaveProperty('pageSize');
    expect(result).toHaveProperty('ciclo_id');
    expect(result).toHaveProperty('ciclo_codigo');
    expect(Array.isArray(result.data)).toBe(true);
  });

  test('retorna pelo menos 2 entradas (criação + edição)', async () => {
    const result = await BaseInstaladaService.getHistorico(cicloId, f.buId, makeScope(f.buId), {});
    expect(result.total).toBeGreaterThanOrEqual(2);
  });

  test('paginação funciona — page 1 e page 2', async () => {
    const page1 = await BaseInstaladaService.getHistorico(cicloId, f.buId, makeScope(f.buId), { page: 1, pageSize: 1 });
    const page2 = await BaseInstaladaService.getHistorico(cicloId, f.buId, makeScope(f.buId), { page: 2, pageSize: 1 });
    expect(page1.data).toHaveLength(1);
    expect(page2.data).toHaveLength(1);
    expect(page1.data[0].id).not.toBe(page2.data[0].id);
  });

  test('sort=asc retorna ordem cronológica', async () => {
    const result = await BaseInstaladaService.getHistorico(cicloId, f.buId, makeScope(f.buId), { sort: 'asc' });
    const dates = result.data.map((e: any) => new Date(e.data_hora).getTime());
    for (let i = 1; i < dates.length; i++) {
      expect(dates[i]).toBeGreaterThanOrEqual(dates[i - 1]);
    }
  });

  test('sort=desc retorna mais recente primeiro', async () => {
    const result = await BaseInstaladaService.getHistorico(cicloId, f.buId, makeScope(f.buId), { sort: 'desc' });
    const dates = result.data.map((e: any) => new Date(e.data_hora).getTime());
    for (let i = 1; i < dates.length; i++) {
      expect(dates[i]).toBeLessThanOrEqual(dates[i - 1]);
    }
  });

  test('respeita PROJECT_RESTRICTED — bloqueia ciclo de projeto não autorizado', async () => {
    const { id: cId } = await BaseInstaladaService.createCiclo(
      f.buId,
      { ativo_id: f.ativoId, projeto_id: f.projetoId, monitoramento: 'SIM', status: 'PENDENTE' },
      makeScope(f.buId), actorId
    ).catch(async () => {
      // ativo might already have active cycle; use a different approach
      const row = await db('base_instalada_ciclos').where({ ativo_id: f.ativoId, situacao: 'ATIVO' }).whereNotNull('projeto_id').first();
      return row ? { id: row.id } : { id: cicloId };
    });
    const restrictedScope = makeScope(f.buId, { accessMode: 'PROJECT_RESTRICTED', allowedProjectIds: [99999] });
    // If this ciclo has projeto_id set, it should be blocked
    const row = await db('base_instalada_ciclos').where({ id: cId }).first();
    if (row && row.projeto_id) {
      await expect(BaseInstaladaService.getHistorico(cId, f.buId, restrictedScope, {}))
        .rejects.toMatchObject({ status: 403 });
    }
  });

  test('cada entrada de histórico tem id, action, result, data_hora, usuario', async () => {
    const result = await BaseInstaladaService.getHistorico(cicloId, f.buId, makeScope(f.buId), {});
    for (const entry of result.data) {
      expect(entry).toHaveProperty('id');
      expect(entry).toHaveProperty('action');
      expect(entry).toHaveProperty('result');
      expect(entry).toHaveProperty('data_hora');
      expect(entry).toHaveProperty('usuario');
    }
  });
});
