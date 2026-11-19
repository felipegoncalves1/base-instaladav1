/**
 * localidades.test.ts
 * Tests for LocalidadesService — CRUD, validations, BU isolation, PROJECT_RESTRICTED
 */
import db from '../src/config/db';
import { LocalidadesService } from '../src/services/LocalidadesService';
import { OperationalScopeService } from '../src/services/OperationalScopeService';

jest.setTimeout(30000);

// ─── Fixtures ─────────────────────────────────────────────────────────────────

let buId: number, buOtherId: number;
let clienteId: number, clienteOtherId: number;
let userId: number, userRestrictedId: number, actorId: number;
let projetoId: number;

beforeAll(async () => {
  const actor = await db('users').whereNull('deleted_at').where('status', 'ATIVO').first();
  actorId = actor?.id ?? 1;

  for (const code of ['LOC_BU1', 'LOC_BU2']) {
    const stale = await db('business_units').where({ code }).select('id');
    if (stale.length) {
      const ids = stale.map((r: any) => r.id);
      await db('localidades').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('base_instalada_ciclos').whereIn('business_unit_id', ids).whereNotNull('localidade_id').update({ localidade_id: null }).catch(() => {});
      await db('user_project_access').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('user_business_units').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('projetos').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('clientes').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('business_units').whereIn('id', ids).del().catch(() => {});
    }
  }
  await db('users').whereIn('login', ['loc_u1', 'loc_u2']).del().catch(() => {});

  [buId]      = await db('business_units').insert({ name: 'Loc BU 1', code: 'LOC_BU1' });
  [buOtherId] = await db('business_units').insert({ name: 'Loc BU 2', code: 'LOC_BU2' });

  [clienteId]      = await db('clientes').insert({ business_unit_id: buId, razao_social: 'Cliente Loc 1', cnpj: '11111111000191', endereco: 'Rua A', status: 'ATIVO' });
  [clienteOtherId] = await db('clientes').insert({ business_unit_id: buOtherId, razao_social: 'Cliente Loc 2', cnpj: '22222222000192', endereco: 'Rua B', status: 'ATIVO' });

  [projetoId] = await db('projetos').insert({ nome_projeto: 'Proj Loc', codigo_projeto: 'PLOC-001', business_unit_id: buId, status: 'ATIVO' });
  await db('cliente_projetos').insert({ cliente_id: clienteId, projeto_id: projetoId, business_unit_id: buId, ativo: true });

  const role = await db('roles').whereNull('deleted_at').first();
  const roleId = role?.id ?? 1;

  [userId] = await db('users').insert({ login: 'loc_u1', name: 'Loc User', email: 'loc_u1@t.com', auth_type: 'local', status: 'ATIVO', password_hash: 'x' });
  await db('user_business_units').insert({ user_id: userId, business_unit_id: buId, role_id: roleId });
  await db('user_project_access').insert({ user_id: userId, business_unit_id: buId, projeto_id: null, access_type: 'GLOBAL_BU', ativo: true });

  [userRestrictedId] = await db('users').insert({ login: 'loc_u2', name: 'Loc Restricted', email: 'loc_u2@t.com', auth_type: 'local', status: 'ATIVO', password_hash: 'x' });
  await db('user_business_units').insert({ user_id: userRestrictedId, business_unit_id: buId, role_id: roleId });
  await db('user_project_access').insert({ user_id: userRestrictedId, business_unit_id: buId, projeto_id: projetoId, access_type: 'PROJECT_RESTRICTED', ativo: true });
});

afterAll(async () => {
  await db('localidades').where({ business_unit_id: buId }).del().catch(() => {});
  await db('localidades').where({ business_unit_id: buOtherId }).del().catch(() => {});
  await db('user_project_access').whereIn('user_id', [userId, userRestrictedId]).del().catch(() => {});
  await db('user_business_units').whereIn('user_id', [userId, userRestrictedId]).del().catch(() => {});
  await db('users').whereIn('id', [userId, userRestrictedId]).del().catch(() => {});
  await db('cliente_projetos').where({ projeto_id: projetoId }).del().catch(() => {});
  await db('projetos').where({ id: projetoId }).del().catch(() => {});
  await db('clientes').whereIn('id', [clienteId, clienteOtherId]).del().catch(() => {});
  await db('business_units').whereIn('id', [buId, buOtherId]).del().catch(() => {});
  await db.destroy();
});

// ─── createLocalidade ─────────────────────────────────────────────────────────

describe('LocalidadesService.createLocalidade', () => {
  afterEach(() => db('localidades').where({ business_unit_id: buId }).del().catch(() => {}));

  test('cria localidade com cliente da mesma BU', async () => {
    const result = await LocalidadesService.createLocalidade(buId, {
      cliente_id: clienteId, nome: 'Loja Centro', tipo_localidade: 'LOJA',
      cidade: 'São Paulo', estado: 'SP', cep: '01310100',
    }, actorId);
    expect(result.id).toBeGreaterThan(0);
    const row = await db('localidades').where({ id: result.id }).first();
    expect(row.nome).toBe('Loja Centro');
    expect(row.status).toBe('ATIVO');
  });

  test('rejeita localidade com cliente de outra BU', async () => {
    await expect(LocalidadesService.createLocalidade(buId, {
      cliente_id: clienteOtherId, nome: 'Filial', tipo_localidade: 'FILIAL',
    }, actorId)).rejects.toMatchObject({ status: 400 });
  });

  test('rejeita duplicidade de codigo_localidade por cliente', async () => {
    await LocalidadesService.createLocalidade(buId, {
      cliente_id: clienteId, nome: 'Loja 1', codigo_localidade: 'COD-001',
    }, actorId);
    await expect(LocalidadesService.createLocalidade(buId, {
      cliente_id: clienteId, nome: 'Loja 2', codigo_localidade: 'COD-001',
    }, actorId)).rejects.toMatchObject({ status: 409 });
  });

  test('rejeita sem nome', async () => {
    await expect(LocalidadesService.createLocalidade(buId, {
      cliente_id: clienteId, nome: '',
    }, actorId)).rejects.toMatchObject({ status: 400 });
  });
});

// ─── listLocalidades ──────────────────────────────────────────────────────────

describe('LocalidadesService.listLocalidades', () => {
  let locId: number;
  beforeAll(async () => {
    const r = await LocalidadesService.createLocalidade(buId, {
      cliente_id: clienteId, nome: 'CD Guarulhos', tipo_localidade: 'CD',
      cidade: 'Guarulhos', estado: 'SP',
    }, actorId);
    locId = r.id;
  });
  afterAll(() => db('localidades').where({ id: locId }).del().catch(() => {}));

  test('lista localidades por BU (GLOBAL_BU)', async () => {
    const scope = await OperationalScopeService.getUserOperationalScope(userId, buId);
    const result = await LocalidadesService.listLocalidades(buId, scope, {});
    expect(result.data.some((l: any) => l.id === locId)).toBe(true);
  });

  test('PROJECT_RESTRICTED: mostra localidades de clientes dos projetos autorizados', async () => {
    const scope = await OperationalScopeService.getUserOperationalScope(userRestrictedId, buId);
    expect(scope.accessMode).toBe('PROJECT_RESTRICTED');
    const result = await LocalidadesService.listLocalidades(buId, scope, {});
    expect(result.data.some((l: any) => l.id === locId)).toBe(true);
  });

  test('não vaza localidades de outra BU', async () => {
    const scope = await OperationalScopeService.getUserOperationalScope(userId, buId);
    const result = await LocalidadesService.listLocalidades(buId, scope, {});
    const otherBuLocs = result.data.filter((l: any) => l.business_unit_id === buOtherId);
    expect(otherBuLocs.length).toBe(0);
  });

  test('filtra por cliente_id', async () => {
    const scope = await OperationalScopeService.getUserOperationalScope(userId, buId);
    const result = await LocalidadesService.listLocalidades(buId, scope, { cliente_id: clienteId });
    expect(result.data.every((l: any) => l.cliente_id === clienteId)).toBe(true);
  });
});

// ─── updateLocalidade ─────────────────────────────────────────────────────────

describe('LocalidadesService.updateLocalidade', () => {
  let locId: number;
  beforeAll(async () => {
    const r = await LocalidadesService.createLocalidade(buId, { cliente_id: clienteId, nome: 'Loja Atualizar' }, actorId);
    locId = r.id;
  });
  afterAll(() => db('localidades').where({ id: locId }).del().catch(() => {}));

  test('atualiza campos', async () => {
    await LocalidadesService.updateLocalidade(locId, buId, { nome: 'Loja Atualizada', status: 'INATIVO' }, actorId);
    const row = await db('localidades').where({ id: locId }).first();
    expect(row.nome).toBe('Loja Atualizada');
    expect(row.status).toBe('INATIVO');
  });

  test('lança 404 para localidade de outra BU', async () => {
    await expect(LocalidadesService.updateLocalidade(locId, buOtherId, { nome: 'X' }, actorId))
      .rejects.toMatchObject({ status: 404 });
  });
});

// ─── validateForCiclo ─────────────────────────────────────────────────────────

describe('LocalidadesService.validateForCiclo', () => {
  let locId: number;
  beforeAll(async () => {
    const r = await LocalidadesService.createLocalidade(buId, { cliente_id: clienteId, nome: 'Loc Ciclo Validate', status: 'ATIVO' }, actorId);
    locId = r.id;
  });
  afterAll(() => db('localidades').where({ id: locId }).del().catch(() => {}));

  test('passa para localidade válida', async () => {
    await expect(LocalidadesService.validateForCiclo(locId, buId, clienteId)).resolves.toBeUndefined();
  });

  test('rejeita localidade de outra BU', async () => {
    await expect(LocalidadesService.validateForCiclo(locId, buOtherId, clienteId))
      .rejects.toMatchObject({ status: 400 });
  });

  test('rejeita localidade de outro cliente', async () => {
    const otherCliente = await db('clientes').insert({ business_unit_id: buId, razao_social: 'Outro', cnpj: '99999999000199', endereco: 'X', status: 'ATIVO' }).then(([id]) => id);
    try {
      await expect(LocalidadesService.validateForCiclo(locId, buId, otherCliente))
        .rejects.toMatchObject({ status: 400 });
    } finally {
      await db('clientes').where({ id: otherCliente }).del();
    }
  });

  test('rejeita localidade inativa', async () => {
    await db('localidades').where({ id: locId }).update({ status: 'INATIVO' });
    await expect(LocalidadesService.validateForCiclo(locId, buId, clienteId))
      .rejects.toMatchObject({ status: 400 });
    await db('localidades').where({ id: locId }).update({ status: 'ATIVO' });
  });
});
