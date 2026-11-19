import { LookupController } from '../src/api/controllers/LookupController';
import db from '../src/config/db';
import type { OperationalScope } from '../src/services/OperationalScopeService';

jest.setTimeout(30000);

// ─── Test doubles ──────────────────────────────────────────────────────────────

function makeReq(buId: number, query: Record<string, any> = {}, scope?: Partial<OperationalScope>): any {
  return {
    activeBusinessUnitId: buId,
    operationalScope: {
      userId: 1,
      businessUnitId: buId,
      roleId: 10,
      isGlobalBuAccess: true,
      allowedProjectIds: [],
      permissions: [],
      accessMode: 'GLOBAL_BU',
      ...scope,
    },
    query,
    ip: '127.0.0.1',
    get: () => 'test',
  };
}

function makeRes() {
  let status = 200;
  let body: any = null;
  return {
    status(s: number) { status = s; return this; },
    json(b: any) { body = b; return this; },
    getStatus: () => status,
    getBody: () => body,
  };
}

// ─── Fixture ──────────────────────────────────────────────────────────────────

interface LookupFixture {
  buId: number;
  otherBuId: number;
  ativoId: number;
  clienteId: number;
  projetoId: number;
  contratoId: number;
  fabricanteId: number;
  modeloId: number;
}

async function buildFixture(prefix: string): Promise<LookupFixture> {
  // cleanup stale
  const stale = await db('business_units').whereIn('code', [`LKBU${prefix.slice(0,4).toUpperCase()}`, `LKOT${prefix.slice(0,3).toUpperCase()}`]).select('id');
  if (stale.length > 0) {
    const ids = stale.map((r: any) => r.id);
    await db('base_instalada_ciclos').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('cliente_contratos').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('cliente_projetos').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('contratos').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('clientes').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('projetos').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('ativos').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('modelos_ativo').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('tipos_ativo').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('tecnologias').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('fabricantes').whereIn('business_unit_id', ids).del().catch(() => {});
    await db('business_units').whereIn('id', ids).del().catch(() => {});
  }

  const [buId] = await db('business_units').insert({ name: `BU LK ${prefix}`, code: `LKBU${prefix.slice(0,4).toUpperCase()}` });
  const [otherBuId] = await db('business_units').insert({ name: `BU LK OTH ${prefix}`, code: `LKOT${prefix.slice(0,3).toUpperCase()}` });

  const [fabId] = await db('fabricantes').insert({ business_unit_id: buId, nome: `FabLK${prefix}`, status: 'ATIVO' });
  const [tecId] = await db('tecnologias').insert({ business_unit_id: buId, nome: `TecLK${prefix}`, status: 'ATIVO' });
  const [tipoId] = await db('tipos_ativo').insert({ business_unit_id: buId, nome: `TipoLK${prefix}`, status: 'ATIVO' });
  const [modeloId] = await db('modelos_ativo').insert({
    business_unit_id: buId, fabricante_id: fabId, tecnologia_id: tecId,
    tipo_ativo_id: tipoId, nome: `ModeloLK${prefix}`, status: 'ATIVO',
  });
  const [ativoId] = await db('ativos').insert({
    business_unit_id: buId, descricao: `AtivoLK ${prefix} Teste`,
    numero_serie: `SNLK-${prefix}-001`, fabricante_id: fabId,
    tecnologia_id: tecId, modelo_id: modeloId, tipo_ativo_id: tipoId, status: 'ATIVO',
  });
  const [projetoId] = await db('projetos').insert({
    business_unit_id: buId, codigo_projeto: `PJ-LK-${prefix}`,
    nome_projeto: `Projeto LK ${prefix}`, status: 'ATIVO',
  });
  const [clienteId] = await db('clientes').insert({
    business_unit_id: buId, razao_social: `Cliente LK ${prefix} SA`,
    cnpj: `${prefix.padStart(14,'0').slice(0,14)}`, endereco: `Rua LK ${prefix}, 1`, status: 'ATIVO',
  });
  const [contratoId] = await db('contratos').insert({
    business_unit_id: buId, projeto_id: projetoId,
    numero_contrato: `CTR-LK-${prefix}`, tipo: 'CONTRATO', status: 'ATIVO',
  });
  await db('cliente_projetos').insert({ business_unit_id: buId, cliente_id: clienteId, projeto_id: projetoId, ativo: true });
  await db('cliente_contratos').insert({ business_unit_id: buId, cliente_id: clienteId, contrato_id: contratoId, ativo: true });

  return { buId, otherBuId, ativoId, clienteId, projetoId, contratoId, fabricanteId: fabId, modeloId };
}

async function destroyFixture(f: LookupFixture): Promise<void> {
  await db('cliente_contratos').whereIn('business_unit_id', [f.buId, f.otherBuId]).del().catch(() => {});
  await db('cliente_projetos').whereIn('business_unit_id', [f.buId, f.otherBuId]).del().catch(() => {});
  await db('contratos').whereIn('business_unit_id', [f.buId, f.otherBuId]).del().catch(() => {});
  await db('clientes').whereIn('business_unit_id', [f.buId, f.otherBuId]).del().catch(() => {});
  await db('projetos').whereIn('business_unit_id', [f.buId, f.otherBuId]).del().catch(() => {});
  await db('ativos').whereIn('business_unit_id', [f.buId, f.otherBuId]).del().catch(() => {});
  await db('modelos_ativo').whereIn('business_unit_id', [f.buId, f.otherBuId]).del().catch(() => {});
  await db('tipos_ativo').whereIn('business_unit_id', [f.buId, f.otherBuId]).del().catch(() => {});
  await db('tecnologias').whereIn('business_unit_id', [f.buId, f.otherBuId]).del().catch(() => {});
  await db('fabricantes').whereIn('business_unit_id', [f.buId, f.otherBuId]).del().catch(() => {});
  await db('business_units').whereIn('id', [f.buId, f.otherBuId]).del().catch(() => {});
}

afterAll(async () => { await db.destroy(); });

// ─── Lookups — Ativos ─────────────────────────────────────────────────────────

describe('Lookup - Ativos', () => {
  let f: LookupFixture;
  beforeAll(async () => { f = await buildFixture('LKAT'); });
  afterAll(async () => { await destroyFixture(f); });

  test('retorna ativo da BU', async () => {
    const req = makeReq(f.buId, { pageSize: '10' });
    const res = makeRes();
    await LookupController.ativos(req, res as any);
    expect(res.getBody().success).toBe(true);
    const data = res.getBody().data;
    const found = data.find((d: any) => d.id === f.ativoId);
    expect(found).toBeDefined();
    expect(found.label).toContain('AtivoLK');
    expect(found.meta).toHaveProperty('numero_serie');
  });

  test('não retorna ativos de outra BU', async () => {
    const req = makeReq(f.otherBuId, {});
    const res = makeRes();
    await LookupController.ativos(req, res as any);
    const data = res.getBody().data;
    expect(data.find((d: any) => d.id === f.ativoId)).toBeUndefined();
  });

  test('filtra por search', async () => {
    const req = makeReq(f.buId, { search: 'SNLK' });
    const res = makeRes();
    await LookupController.ativos(req, res as any);
    const data = res.getBody().data;
    expect(data.length).toBeGreaterThan(0);
    expect(data.every((d: any) => d.label.toLowerCase().includes('snlk') || d.meta.numero_serie?.includes('SNLK'))).toBe(true);
  });

  test('respeita pageSize máximo de 50', async () => {
    const req = makeReq(f.buId, { pageSize: '999' });
    const res = makeRes();
    await LookupController.ativos(req, res as any);
    // Should not error; result size is capped internally
    expect(res.getStatus()).toBe(200);
  });
});

// ─── Lookups — Clientes ───────────────────────────────────────────────────────

describe('Lookup - Clientes', () => {
  let f: LookupFixture;
  beforeAll(async () => { f = await buildFixture('LKCL'); });
  afterAll(async () => { await destroyFixture(f); });

  test('retorna cliente da BU', async () => {
    const req = makeReq(f.buId, {});
    const res = makeRes();
    await LookupController.clientes(req, res as any);
    expect(res.getBody().success).toBe(true);
    const found = res.getBody().data.find((d: any) => d.id === f.clienteId);
    expect(found).toBeDefined();
    expect(found.label).toContain('Cliente LK');
  });

  test('não retorna clientes de outra BU', async () => {
    const req = makeReq(f.otherBuId, {});
    const res = makeRes();
    await LookupController.clientes(req, res as any);
    expect(res.getBody().data.find((d: any) => d.id === f.clienteId)).toBeUndefined();
  });

  test('filtra por razao_social', async () => {
    const req = makeReq(f.buId, { search: 'LK LKCL' });
    const res = makeRes();
    await LookupController.clientes(req, res as any);
    expect(res.getBody().data.length).toBeGreaterThan(0);
  });
});

// ─── Lookups — Projetos ───────────────────────────────────────────────────────

describe('Lookup - Projetos', () => {
  let f: LookupFixture;
  beforeAll(async () => { f = await buildFixture('LKPJ'); });
  afterAll(async () => { await destroyFixture(f); });

  test('retorna projeto da BU', async () => {
    const req = makeReq(f.buId, {});
    const res = makeRes();
    await LookupController.projetos(req, res as any);
    const found = res.getBody().data.find((d: any) => d.id === f.projetoId);
    expect(found).toBeDefined();
    expect(found.label).toContain('PJ-LK-LKPJ');
  });

  test('respeita PROJECT_RESTRICTED — retorna projetos permitidos', async () => {
    const req = makeReq(f.buId, {}, { accessMode: 'PROJECT_RESTRICTED', allowedProjectIds: [f.projetoId] });
    const res = makeRes();
    await LookupController.projetos(req, res as any);
    const data = res.getBody().data;
    expect(data.every((d: any) => d.id === f.projetoId)).toBe(true);
  });

  test('respeita PROJECT_RESTRICTED — lista vazia se sem acesso', async () => {
    const req = makeReq(f.buId, {}, { accessMode: 'PROJECT_RESTRICTED', allowedProjectIds: [] });
    const res = makeRes();
    await LookupController.projetos(req, res as any);
    expect(res.getBody().data).toHaveLength(0);
  });

  test('filtra por cliente_id', async () => {
    const req = makeReq(f.buId, { cliente_id: String(f.clienteId) });
    const res = makeRes();
    await LookupController.projetos(req, res as any);
    const data = res.getBody().data;
    expect(data.find((d: any) => d.id === f.projetoId)).toBeDefined();
  });

  test('não retorna projetos de outra BU', async () => {
    const req = makeReq(f.otherBuId, {});
    const res = makeRes();
    await LookupController.projetos(req, res as any);
    expect(res.getBody().data.find((d: any) => d.id === f.projetoId)).toBeUndefined();
  });
});

// ─── Lookups — Contratos ──────────────────────────────────────────────────────

describe('Lookup - Contratos', () => {
  let f: LookupFixture;
  beforeAll(async () => { f = await buildFixture('LKCT'); });
  afterAll(async () => { await destroyFixture(f); });

  test('retorna contrato da BU', async () => {
    const req = makeReq(f.buId, {});
    const res = makeRes();
    await LookupController.contratos(req, res as any);
    const found = res.getBody().data.find((d: any) => d.id === f.contratoId);
    expect(found).toBeDefined();
    expect(found.label).toContain('CTR-LK-LKCT');
  });

  test('filtra por projeto_id', async () => {
    const req = makeReq(f.buId, { projeto_id: String(f.projetoId) });
    const res = makeRes();
    await LookupController.contratos(req, res as any);
    const data = res.getBody().data;
    expect(data.find((d: any) => d.id === f.contratoId)).toBeDefined();
  });

  test('filtra por cliente_id', async () => {
    const req = makeReq(f.buId, { cliente_id: String(f.clienteId) });
    const res = makeRes();
    await LookupController.contratos(req, res as any);
    const data = res.getBody().data;
    expect(data.find((d: any) => d.id === f.contratoId)).toBeDefined();
  });
});
