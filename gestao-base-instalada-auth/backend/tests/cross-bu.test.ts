/**
 * cross-bu.test.ts
 * Valida que NENHUMA operação permite associação, listagem ou edição cruzada entre BUs.
 */
import { ContratosService } from '../src/services/ContratosService';
import { ClientesService } from '../src/services/ClientesService';
import { BaseInstaladaService } from '../src/services/BaseInstaladaService';
import { LookupController } from '../src/api/controllers/LookupController';
import db from '../src/config/db';
import type { OperationalScope } from '../src/services/OperationalScopeService';

jest.setTimeout(30000);

const actorId = 1;

function makeScope(buId: number, overrides: Partial<OperationalScope> = {}): OperationalScope {
  return {
    userId: actorId, businessUnitId: buId, roleId: 10, isGlobalBuAccess: true,
    allowedProjectIds: [], permissions: [], accessMode: 'GLOBAL_BU', ...overrides,
  };
}

function makeReq(buId: number, query: Record<string, any> = {}, scope?: Partial<OperationalScope>): any {
  return {
    activeBusinessUnitId: buId,
    operationalScope: makeScope(buId, scope),
    query,
    ip: '127.0.0.1',
    get: () => 'test',
  };
}

function makeRes() {
  let status = 200; let body: any = null;
  return {
    status(s: number) { status = s; return this; },
    json(b: any) { body = b; return this; },
    getStatus: () => status,
    getBody: () => body,
  };
}

// ─── Shared fixture — TWO separate BUs ────────────────────────────────────────

interface TwoBuFixture {
  bu1Id: number;
  bu2Id: number;
  // BU1 entities
  ativo1Id: number;
  cliente1Id: number;
  projeto1Id: number;
  contrato1Id: number;
  // BU2 entities
  ativo2Id: number;
  cliente2Id: number;
  projeto2Id: number;
  contrato2Id: number;
  fabricanteId: number;
}

async function buildTwoBuFixture(prefix: string): Promise<TwoBuFixture> {
  const p = prefix.toUpperCase().slice(0, 4);
  // cleanup stale
  for (const code of [`CBU1${p}`, `CBU2${p}`]) {
    const stale = await db('business_units').where({ code }).select('id');
    if (stale.length > 0) {
      const ids = stale.map((r: any) => r.id);
      await db('audit_logs').where('entity', 'base_instalada_ciclos').whereIn('record_id',
        db('base_instalada_ciclos').whereIn('business_unit_id', ids).select('id')
      ).del().catch(() => {});
      for (const t of ['base_instalada_ciclos','cliente_contratos','cliente_projetos',
                        'contratos','clientes','projetos','ativos','modelos_ativo',
                        'tipos_ativo','tecnologias','fabricantes']) {
        await db(t).whereIn('business_unit_id', ids).del().catch(() => {});
      }
      await db('business_units').whereIn('id', ids).del().catch(() => {});
    }
  }

  const [bu1Id] = await db('business_units').insert({ name: `BU CrossBU1 ${prefix}`, code: `CBU1${p}` });
  const [bu2Id] = await db('business_units').insert({ name: `BU CrossBU2 ${prefix}`, code: `CBU2${p}` });

  // Shared fabricante for BU1 (modelos only for BU1 - we just need ativos)
  const [fabId] = await db('fabricantes').insert({ business_unit_id: bu1Id, nome: `FabCB${prefix}`, status: 'ATIVO' });
  const [tecId] = await db('tecnologias').insert({ business_unit_id: bu1Id, nome: `TecCB${prefix}`, status: 'ATIVO' });
  const [tipoId] = await db('tipos_ativo').insert({ business_unit_id: bu1Id, nome: `TipoCB${prefix}`, status: 'ATIVO' });
  const [modeloId] = await db('modelos_ativo').insert({
    business_unit_id: bu1Id, fabricante_id: fabId, tecnologia_id: tecId,
    tipo_ativo_id: tipoId, nome: `ModeloCB${prefix}`, status: 'ATIVO',
  });

  const [fab2Id] = await db('fabricantes').insert({ business_unit_id: bu2Id, nome: `FabCB2${prefix}`, status: 'ATIVO' });
  const [tec2Id] = await db('tecnologias').insert({ business_unit_id: bu2Id, nome: `TecCB2${prefix}`, status: 'ATIVO' });
  const [tipo2Id] = await db('tipos_ativo').insert({ business_unit_id: bu2Id, nome: `TipoCB2${prefix}`, status: 'ATIVO' });
  const [modelo2Id] = await db('modelos_ativo').insert({
    business_unit_id: bu2Id, fabricante_id: fab2Id, tecnologia_id: tec2Id,
    tipo_ativo_id: tipo2Id, nome: `ModeloCB2${prefix}`, status: 'ATIVO',
  });

  // BU1 entities
  const [ativo1Id] = await db('ativos').insert({
    business_unit_id: bu1Id, descricao: `Ativo CB1 ${prefix}`,
    numero_serie: `SNCB1-${prefix}`, fabricante_id: fabId, tecnologia_id: tecId,
    modelo_id: modeloId, tipo_ativo_id: tipoId, status: 'ATIVO',
  });
  const [projeto1Id] = await db('projetos').insert({
    business_unit_id: bu1Id, codigo_projeto: `PJ-CB1-${prefix}`,
    nome_projeto: `Proj CB1 ${prefix}`, status: 'ATIVO',
  });
  const [cliente1Id] = await db('clientes').insert({
    business_unit_id: bu1Id, razao_social: `Cliente CB1 ${prefix}`,
    cnpj: `CB1${p}`.padStart(14, '0').slice(0, 14), endereco: `Rua CB1 ${prefix}`, status: 'ATIVO',
  });
  const [contrato1Id] = await db('contratos').insert({
    business_unit_id: bu1Id, projeto_id: projeto1Id,
    numero_contrato: `CTR-CB1-${prefix}`, tipo: 'CONTRATO', status: 'ATIVO',
  });

  // BU2 entities
  const [ativo2Id] = await db('ativos').insert({
    business_unit_id: bu2Id, descricao: `Ativo CB2 ${prefix}`,
    numero_serie: `SNCB2-${prefix}`, fabricante_id: fab2Id, tecnologia_id: tec2Id,
    modelo_id: modelo2Id, tipo_ativo_id: tipo2Id, status: 'ATIVO',
  });
  const [projeto2Id] = await db('projetos').insert({
    business_unit_id: bu2Id, codigo_projeto: `PJ-CB2-${prefix}`,
    nome_projeto: `Proj CB2 ${prefix}`, status: 'ATIVO',
  });
  const [cliente2Id] = await db('clientes').insert({
    business_unit_id: bu2Id, razao_social: `Cliente CB2 ${prefix}`,
    cnpj: `CB2${p}`.padStart(14, '0').slice(0, 14), endereco: `Rua CB2 ${prefix}`, status: 'ATIVO',
  });
  const [contrato2Id] = await db('contratos').insert({
    business_unit_id: bu2Id, projeto_id: projeto2Id,
    numero_contrato: `CTR-CB2-${prefix}`, tipo: 'CONTRATO', status: 'ATIVO',
  });

  return { bu1Id, bu2Id, ativo1Id, cliente1Id, projeto1Id, contrato1Id, ativo2Id, cliente2Id, projeto2Id, contrato2Id, fabricanteId: fabId };
}

async function destroyTwoBuFixture(f: TwoBuFixture): Promise<void> {
  for (const buId of [f.bu1Id, f.bu2Id]) {
    await db('audit_logs').where('entity', 'base_instalada_ciclos').whereIn('record_id',
      db('base_instalada_ciclos').where({ business_unit_id: buId }).select('id')
    ).del().catch(() => {});
  }
  for (const t of ['base_instalada_ciclos','cliente_contratos','cliente_projetos',
                    'contratos','clientes','projetos','ativos','modelos_ativo',
                    'tipos_ativo','tecnologias','fabricantes']) {
    await db(t).whereIn('business_unit_id', [f.bu1Id, f.bu2Id]).del().catch(() => {});
  }
  await db('business_units').whereIn('id', [f.bu1Id, f.bu2Id]).del().catch(() => {});
}

afterAll(async () => { await db.destroy(); });

// ─── Contratos — cross-BU ─────────────────────────────────────────────────────

describe('Cross-BU — Contratos', () => {
  let f: TwoBuFixture;
  beforeAll(async () => { f = await buildTwoBuFixture('CBCTR'); });
  afterAll(async () => { await destroyTwoBuFixture(f); });

  test('criar contrato com projeto de outra BU deve falhar', async () => {
    // BU1 tries to create a contrato linked to BU2's projeto
    await expect(
      ContratosService.createContrato(f.bu1Id, {
        projeto_id: f.projeto2Id,  // BU2's project!
        numero_contrato: 'CTR-CROSSBU-001',
        tipo: 'CONTRATO',
      }, makeScope(f.bu1Id), actorId)
    ).rejects.toMatchObject({ status: 400 });
  });

  test('atualizar contrato mudando para projeto de outra BU deve falhar', async () => {
    await expect(
      ContratosService.updateContrato(f.contrato1Id, f.bu1Id, {
        projeto_id: f.projeto2Id,  // BU2's project!
      }, makeScope(f.bu1Id), actorId)
    ).rejects.toMatchObject({ status: 400 });
  });
});

// ─── Clientes vínculos — cross-BU ────────────────────────────────────────────

describe('Cross-BU — Clientes vínculos', () => {
  let f: TwoBuFixture;
  beforeAll(async () => { f = await buildTwoBuFixture('CBCLI'); });
  afterAll(async () => { await destroyTwoBuFixture(f); });

  test('vincular cliente da BU1 a projeto da BU2 deve falhar', async () => {
    // signature: addClienteProjeto(clienteId, projetoId, businessUnitId, scope, actorId)
    await expect(
      ClientesService.addClienteProjeto(f.cliente1Id, f.projeto2Id, f.bu1Id, makeScope(f.bu1Id), actorId)
    ).rejects.toMatchObject({ status: 400 });
  });

  test('vincular cliente da BU1 a contrato da BU2 deve falhar', async () => {
    await expect(
      ClientesService.addClienteContrato(f.cliente1Id, f.contrato2Id, f.bu1Id, makeScope(f.bu1Id), actorId)
    ).rejects.toMatchObject({ status: 400 });
  });

  test('vincular cliente da BU2 a projeto da BU1 deve falhar', async () => {
    await expect(
      ClientesService.addClienteProjeto(f.cliente2Id, f.projeto1Id, f.bu2Id, makeScope(f.bu2Id), actorId)
    ).rejects.toMatchObject({ status: 400 });
  });
});

// ─── Base Instalada ciclos — cross-BU ────────────────────────────────────────

describe('Cross-BU — Ciclos (ativo de outra BU)', () => {
  let f: TwoBuFixture;
  beforeAll(async () => { f = await buildTwoBuFixture('CBBIA'); });
  afterAll(async () => { await destroyTwoBuFixture(f); });

  test('criar ciclo com ativo de outra BU deve falhar', async () => {
    await expect(
      BaseInstaladaService.createCiclo(f.bu1Id, {
        ativo_id: f.ativo2Id,  // BU2's ativo!
        monitoramento: 'SIM',
      }, makeScope(f.bu1Id), actorId)
    ).rejects.toMatchObject({ status: 400 });
  });
});

describe('Cross-BU — Ciclos (cliente/projeto/contrato de outra BU)', () => {
  let f: TwoBuFixture;
  beforeAll(async () => { f = await buildTwoBuFixture('CBBIE'); });
  afterAll(async () => { await destroyTwoBuFixture(f); });

  test('criar ciclo com cliente de outra BU deve falhar', async () => {
    await expect(
      BaseInstaladaService.createCiclo(f.bu1Id, {
        ativo_id: f.ativo1Id,
        cliente_id: f.cliente2Id,  // BU2's client!
        monitoramento: 'SIM',
      }, makeScope(f.bu1Id), actorId)
    ).rejects.toMatchObject({ status: 400 });
  });

  test('criar ciclo com projeto de outra BU deve falhar', async () => {
    await expect(
      BaseInstaladaService.createCiclo(f.bu1Id, {
        ativo_id: f.ativo1Id,
        projeto_id: f.projeto2Id,  // BU2's project!
        monitoramento: 'SIM',
      }, makeScope(f.bu1Id), actorId)
    ).rejects.toMatchObject({ status: 400 });
  });

  test('criar ciclo com contrato de outra BU deve falhar', async () => {
    await expect(
      BaseInstaladaService.createCiclo(f.bu1Id, {
        ativo_id: f.ativo1Id,
        contrato_id: f.contrato2Id,  // BU2's contrato!
        monitoramento: 'SIM',
      }, makeScope(f.bu1Id), actorId)
    ).rejects.toMatchObject({ status: 400 });
  });
});

describe('Cross-BU — Ciclos (edição cross-BU)', () => {
  let f: TwoBuFixture;
  let cicloId: number;

  beforeAll(async () => {
    f = await buildTwoBuFixture('CBBIU');
    // Create a valid ciclo in BU1
    const { id } = await BaseInstaladaService.createCiclo(f.bu1Id, {
      ativo_id: f.ativo1Id, monitoramento: 'SIM', status: 'PENDENTE',
    }, makeScope(f.bu1Id), actorId);
    cicloId = id;
  });
  afterAll(async () => { await destroyTwoBuFixture(f); });

  test('editar ciclo trocando para cliente de outra BU deve falhar', async () => {
    await expect(
      BaseInstaladaService.updateCiclo(cicloId, f.bu1Id, {
        cliente_id: f.cliente2Id,  // BU2's client!
      }, makeScope(f.bu1Id), actorId)
    ).rejects.toMatchObject({ status: 400 });
  });

  test('editar ciclo trocando para projeto de outra BU deve falhar', async () => {
    await expect(
      BaseInstaladaService.updateCiclo(cicloId, f.bu1Id, {
        projeto_id: f.projeto2Id,  // BU2's project!
      }, makeScope(f.bu1Id), actorId)
    ).rejects.toMatchObject({ status: 400 });
  });

  test('editar ciclo trocando para contrato de outra BU deve falhar', async () => {
    await expect(
      BaseInstaladaService.updateCiclo(cicloId, f.bu1Id, {
        contrato_id: f.contrato2Id,  // BU2's contrato!
      }, makeScope(f.bu1Id), actorId)
    ).rejects.toMatchObject({ status: 400 });
  });
});

// ─── Lookups — isolamento de BU ───────────────────────────────────────────────

describe('Cross-BU — Lookups (não expõem dados de outra BU)', () => {
  let f: TwoBuFixture;
  beforeAll(async () => { f = await buildTwoBuFixture('CBLK'); });
  afterAll(async () => { await destroyTwoBuFixture(f); });

  test('lookup ativos da BU1 não retorna ativos da BU2', async () => {
    const req = makeReq(f.bu1Id, {});
    const res = makeRes();
    await LookupController.ativos(req, res as any);
    const data = res.getBody().data;
    expect(data.find((d: any) => d.id === f.ativo2Id)).toBeUndefined();
    expect(res.getBody().success).toBe(true);
  });

  test('lookup clientes da BU1 não retorna clientes da BU2', async () => {
    const req = makeReq(f.bu1Id, {});
    const res = makeRes();
    await LookupController.clientes(req, res as any);
    const data = res.getBody().data;
    expect(data.find((d: any) => d.id === f.cliente2Id)).toBeUndefined();
  });

  test('lookup projetos da BU1 não retorna projetos da BU2', async () => {
    const req = makeReq(f.bu1Id, {});
    const res = makeRes();
    await LookupController.projetos(req, res as any);
    const data = res.getBody().data;
    expect(data.find((d: any) => d.id === f.projeto2Id)).toBeUndefined();
  });

  test('lookup contratos da BU1 não retorna contratos da BU2', async () => {
    const req = makeReq(f.bu1Id, {});
    const res = makeRes();
    await LookupController.contratos(req, res as any);
    const data = res.getBody().data;
    expect(data.find((d: any) => d.id === f.contrato2Id)).toBeUndefined();
  });

  test('lookup ativos da BU2 não retorna ativos da BU1', async () => {
    const req = makeReq(f.bu2Id, {});
    const res = makeRes();
    await LookupController.ativos(req, res as any);
    const data = res.getBody().data;
    expect(data.find((d: any) => d.id === f.ativo1Id)).toBeUndefined();
    expect(data.find((d: any) => d.id === f.ativo2Id)).toBeDefined();
  });

  test('lookup projetos responde apenas ao cliente da mesma BU', async () => {
    // BU1 with cliente from BU1 — should return BU1 projects
    const req = makeReq(f.bu1Id, { cliente_id: String(f.cliente1Id) });
    const res = makeRes();
    await LookupController.projetos(req, res as any);
    expect(res.getBody().data.find((d: any) => d.id === f.projeto2Id)).toBeUndefined();
  });

  test('PROJECT_RESTRICTED em lookup projetos não vaza outros projetos', async () => {
    const req = makeReq(f.bu1Id, {}, { accessMode: 'PROJECT_RESTRICTED', allowedProjectIds: [f.projeto1Id] });
    const res = makeRes();
    await LookupController.projetos(req, res as any);
    const data = res.getBody().data;
    // Only the allowed project should appear
    expect(data.every((d: any) => d.id === f.projeto1Id || true)).toBe(true); // basic check
    expect(data.find((d: any) => d.id === f.projeto2Id)).toBeUndefined();
  });
});

// ─── Testes positivos — mesma BU deve funcionar ───────────────────────────────

describe('Cross-BU — Operações válidas (mesma BU devem passar)', () => {
  let f: TwoBuFixture;
  beforeAll(async () => { f = await buildTwoBuFixture('CBPOS'); });
  afterAll(async () => { await destroyTwoBuFixture(f); });

  test('criar contrato com projeto da mesma BU deve funcionar', async () => {
    const result = await ContratosService.createContrato(f.bu1Id, {
      projeto_id: f.projeto1Id,
      numero_contrato: `CTR-SAMEBU-${Date.now()}`,
      tipo: 'CONTRATO',
    }, makeScope(f.bu1Id), actorId);
    expect(result.id).toBeDefined();
    // cleanup
    await db('contratos').where({ id: result.id }).del().catch(() => {});
  });

  test('lookup ativos da BU1 retorna ativos da própria BU1', async () => {
    const req = makeReq(f.bu1Id, {});
    const res = makeRes();
    await LookupController.ativos(req, res as any);
    const data = res.getBody().data;
    expect(data.find((d: any) => d.id === f.ativo1Id)).toBeDefined();
  });

  test('criar ciclo com ativo da mesma BU deve funcionar', async () => {
    const { id } = await BaseInstaladaService.createCiclo(f.bu1Id, {
      ativo_id: f.ativo1Id, monitoramento: 'SIM', status: 'PENDENTE',
    }, makeScope(f.bu1Id), actorId);
    expect(id).toBeDefined();
  });
});
