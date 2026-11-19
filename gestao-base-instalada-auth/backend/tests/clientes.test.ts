import { ClientesService } from '../src/services/ClientesService';
import db from '../src/config/db';
import type { OperationalScope } from '../src/services/OperationalScopeService';

jest.setTimeout(30000);

// ─── shared state ─────────────────────────────────────────────────────────────

let buId: number;
let otherBuId: number;
let projetoId: number;
let otherProjetoId: number;
let contratoId: number;
let otherContratoId: number;
const actorId = 1;

afterAll(async () => {
  await db.destroy();
});

// ─── helpers ──────────────────────────────────────────────────────────────────

function makeScope(overrides: Partial<OperationalScope> = {}): OperationalScope {
  return {
    userId: actorId,
    businessUnitId: buId,
    roleId: 10,
    isGlobalBuAccess: true,
    allowedProjectIds: [],
    permissions: [],
    accessMode: 'GLOBAL_BU',
    ...overrides
  };
}

function baseCnpj(suffix = '001'): string {
  return `1234567800${suffix.padStart(4, '0')}`;
}

function basePayload(overrides: Record<string, any> = {}) {
  return {
    razao_social: 'Empresa Teste SA',
    cnpj: baseCnpj(String(Math.floor(Math.random() * 9000) + 1000)),
    endereco: 'Rua Teste, 123',
    ...overrides
  };
}

async function seedBase(): Promise<void> {
  const [b1] = await db('business_units').insert({ name: 'BU Clientes Teste', code: `CLT${Date.now()}` });
  const [b2] = await db('business_units').insert({ name: 'BU Clientes Outra', code: `CLO${Date.now()}` });
  buId = b1;
  otherBuId = b2;

  const [p1] = await db('projetos').insert({
    business_unit_id: buId,
    codigo_projeto: `PROJ-CLT-${Date.now()}`,
    nome_projeto: 'Projeto para Clientes',
    status: 'ATIVO'
  });
  projetoId = p1;

  const [p2] = await db('projetos').insert({
    business_unit_id: otherBuId,
    codigo_projeto: `PROJ-CLO-${Date.now()}`,
    nome_projeto: 'Projeto Outra BU',
    status: 'ATIVO'
  });
  otherProjetoId = p2;

  const [c1] = await db('contratos').insert({
    business_unit_id: buId,
    projeto_id: projetoId,
    numero_contrato: `CTR-CLT-${Date.now()}`,
    tipo: 'CONTRATO',
    status: 'ATIVO'
  });
  contratoId = c1;

  const [c2] = await db('contratos').insert({
    business_unit_id: otherBuId,
    projeto_id: otherProjetoId,
    numero_contrato: `CTR-CLO-${Date.now()}`,
    tipo: 'CONTRATO',
    status: 'ATIVO'
  });
  otherContratoId = c2;
}

async function cleanBase(): Promise<void> {
  await db('cliente_contratos').whereIn('business_unit_id', [buId, otherBuId]).del();
  await db('cliente_projetos').whereIn('business_unit_id', [buId, otherBuId]).del();
  await db('clientes').whereIn('business_unit_id', [buId, otherBuId]).del();
  await db('contratos').whereIn('id', [contratoId, otherContratoId]).del();
  await db('projetos').whereIn('id', [projetoId, otherProjetoId]).del();
  await db('business_units').whereIn('id', [buId, otherBuId]).del();
}

// ─── CRIAÇÃO ──────────────────────────────────────────────────────────────────

describe('Clientes - Criação', () => {
  beforeAll(async () => { await seedBase(); });
  afterAll(async () => { await cleanBase(); });

  test('cria cliente com sucesso', async () => {
    const result = await ClientesService.createCliente(
      buId, basePayload({ cnpj: '12345678000101' }), makeScope(), actorId
    );
    expect(result).toHaveProperty('id');
    expect(result.id).toBeGreaterThan(0);
  });

  test('cria cliente com status ATIVO por padrão', async () => {
    const result = await ClientesService.createCliente(
      buId, basePayload({ cnpj: '12345678000102', endereco: 'Rua B, 200' }), makeScope(), actorId
    );
    const row = await db('clientes').where({ id: result.id }).first();
    expect(row.status).toBe('ATIVO');
  });

  test('falha se razão social não informada', async () => {
    await expect(
      ClientesService.createCliente(buId, { ...basePayload({ cnpj: '12345678000103' }), razao_social: '' }, makeScope(), actorId)
    ).rejects.toMatchObject({ message: 'Razão social é obrigatória.' });
  });

  test('falha se CNPJ não informado', async () => {
    await expect(
      ClientesService.createCliente(buId, { razao_social: 'Empresa X', cnpj: '', endereco: 'Rua X' }, makeScope(), actorId)
    ).rejects.toMatchObject({ message: 'CNPJ é obrigatório.' });
  });

  test('falha se CNPJ com formato inválido', async () => {
    await expect(
      ClientesService.createCliente(buId, basePayload({ cnpj: '12345' }), makeScope(), actorId)
    ).rejects.toMatchObject({ message: 'CNPJ inválido. Informe 14 dígitos numéricos.' });
  });

  test('falha se endereço não informado', async () => {
    await expect(
      ClientesService.createCliente(buId, { razao_social: 'Empresa X', cnpj: '12345678000104', endereco: '' }, makeScope(), actorId)
    ).rejects.toMatchObject({ message: 'Endereço é obrigatório.' });
  });

  test('falha se CNPJ+endereço duplicado na mesma BU', async () => {
    await ClientesService.createCliente(buId, { razao_social: 'Empresa DUP', cnpj: '11111111000195', endereco: 'Rua Dup, 1' }, makeScope(), actorId);
    await expect(
      ClientesService.createCliente(buId, { razao_social: 'Empresa DUP2', cnpj: '11111111000195', endereco: 'Rua Dup, 1' }, makeScope(), actorId)
    ).rejects.toMatchObject({ message: 'CNPJ e endereço já cadastrados para esta Business Unit.' });
  });

  test('permite mesmo CNPJ+endereço em BU diferente', async () => {
    await ClientesService.createCliente(buId, { razao_social: 'Empresa Multi', cnpj: '22222222000100', endereco: 'Rua Multi, 1' }, makeScope(), actorId);
    const result = await ClientesService.createCliente(otherBuId, { razao_social: 'Empresa Multi Other', cnpj: '22222222000100', endereco: 'Rua Multi, 1' }, makeScope({ businessUnitId: otherBuId }), actorId);
    expect(result.id).toBeGreaterThan(0);
  });

  test('aceita CNPJ formatado com pontos/traços', async () => {
    const result = await ClientesService.createCliente(
      buId, basePayload({ cnpj: '33.333.333/0001-09', endereco: 'Rua Formatada, 1' }), makeScope(), actorId
    );
    const row = await db('clientes').where({ id: result.id }).first();
    expect(row.cnpj).toBe('33333333000109');
  });
});

// ─── LISTAGEM ────────────────────────────────────────────────────────────────

describe('Clientes - Listagem', () => {
  let localBuId: number;
  let localBuId2: number;

  beforeAll(async () => {
    const [b1] = await db('business_units').insert({ name: 'BU Clientes List', code: `CLLST${Date.now()}` });
    const [b2] = await db('business_units').insert({ name: 'BU Clientes List2', code: `CLLST2${Date.now()}` });
    localBuId = b1;
    localBuId2 = b2;

    await db('clientes').insert([
      { business_unit_id: localBuId, razao_social: 'Alpha Corp', nome_fantasia: 'Alpha', cnpj: '44444444000100', endereco: 'Rua A, 1', status: 'ATIVO' },
      { business_unit_id: localBuId, razao_social: 'Beta SA', nome_fantasia: 'Beta', cnpj: '55555555000100', endereco: 'Rua B, 1', status: 'INATIVO' },
      { business_unit_id: localBuId, razao_social: 'Gamma Ltda', cnpj: '66666666000100', endereco: 'Rua C, 1', status: 'ATIVO', codigo_terceiros: 'COD-GAMMA' },
      { business_unit_id: localBuId2, razao_social: 'Delta Outra BU', cnpj: '77777777000100', endereco: 'Rua D, 1', status: 'ATIVO' },
    ]);
  });

  afterAll(async () => {
    await db('clientes').whereIn('business_unit_id', [localBuId, localBuId2]).del();
    await db('business_units').whereIn('id', [localBuId, localBuId2]).del();
  });

  const localScope = () => makeScope({ businessUnitId: localBuId });

  test('lista apenas clientes da BU ativa', async () => {
    const result = await ClientesService.listClientes(localBuId, localScope(), {});
    expect(result.total).toBe(3);
    result.data.forEach((c: any) => expect(c.business_unit_id).toBe(localBuId));
  });

  test('filtrar por status ATIVO', async () => {
    const result = await ClientesService.listClientes(localBuId, localScope(), { status: 'ATIVO' });
    expect(result.total).toBe(2);
    result.data.forEach((c: any) => expect(c.status).toBe('ATIVO'));
  });

  test('busca por razão social', async () => {
    const result = await ClientesService.listClientes(localBuId, localScope(), { search: 'Alpha' });
    expect(result.total).toBe(1);
    expect(result.data[0].razao_social).toBe('Alpha Corp');
  });

  test('busca por CNPJ', async () => {
    const result = await ClientesService.listClientes(localBuId, localScope(), { cnpj: '55555555000100' });
    expect(result.total).toBe(1);
    expect(result.data[0].razao_social).toBe('Beta SA');
  });

  test('busca por código de terceiros', async () => {
    const result = await ClientesService.listClientes(localBuId, localScope(), { codigo_terceiros: 'COD-GAMMA' });
    expect(result.total).toBe(1);
    expect(result.data[0].razao_social).toBe('Gamma Ltda');
  });
});

// ─── EDIÇÃO ───────────────────────────────────────────────────────────────────

describe('Clientes - Edição', () => {
  let localBuId: number;
  let clienteId: number;

  beforeAll(async () => {
    const [b] = await db('business_units').insert({ name: 'BU Clientes Edit', code: `CLED${Date.now()}` });
    localBuId = b;
    const [c] = await db('clientes').insert({
      business_unit_id: localBuId,
      razao_social: 'Empresa Edit Inicial',
      cnpj: '88888888000100',
      endereco: 'Rua Edit, 1',
      status: 'ATIVO'
    });
    clienteId = c;
  });

  afterAll(async () => {
    await db('clientes').where({ business_unit_id: localBuId }).del();
    await db('business_units').where({ id: localBuId }).del();
  });

  const localScope = () => makeScope({ businessUnitId: localBuId });

  test('edita cliente com sucesso', async () => {
    await ClientesService.updateCliente(clienteId, localBuId, { nome_fantasia: 'Edit Fantasy' }, localScope(), actorId);
    const row = await db('clientes').where({ id: clienteId }).first();
    expect(row.nome_fantasia).toBe('Edit Fantasy');
  });

  test('falha ao editar cliente de outra BU', async () => {
    const [otherB] = await db('business_units').insert({ name: 'BU Edit Outra', code: `CLEDIT2${Date.now()}` });
    const [otherC] = await db('clientes').insert({
      business_unit_id: otherB,
      razao_social: 'Empresa Outra',
      cnpj: '99999999000100',
      endereco: 'Rua Outra, 1',
      status: 'ATIVO'
    });

    await expect(
      ClientesService.updateCliente(otherC, localBuId, { nome_fantasia: 'Hack' }, localScope(), actorId)
    ).rejects.toMatchObject({ message: 'Cliente não encontrado.' });

    await db('clientes').where({ id: otherC }).del();
    await db('business_units').where({ id: otherB }).del();
  });

  test('inativa cliente via updateCliente', async () => {
    await ClientesService.updateCliente(clienteId, localBuId, { status: 'INATIVO' }, localScope(), actorId);
    const row = await db('clientes').where({ id: clienteId }).first();
    expect(row.status).toBe('INATIVO');
  });

  test('reativa cliente via updateCliente', async () => {
    await ClientesService.updateCliente(clienteId, localBuId, { status: 'ATIVO' }, localScope(), actorId);
    const row = await db('clientes').where({ id: clienteId }).first();
    expect(row.status).toBe('ATIVO');
  });
});

// ─── VÍNCULOS PROJETOS ────────────────────────────────────────────────────────

describe('Clientes - Vínculos Projetos', () => {
  let localBuId: number;
  let localProjetoId: number;
  let localClienteId: number;

  beforeAll(async () => {
    const [b] = await db('business_units').insert({ name: 'BU Vinc Proj', code: `CLVP${Date.now()}` });
    localBuId = b;
    const [p] = await db('projetos').insert({
      business_unit_id: localBuId,
      codigo_projeto: `PJ-VP-${Date.now()}`,
      nome_projeto: 'Projeto Vínculo',
      status: 'ATIVO'
    });
    localProjetoId = p;
    const [c] = await db('clientes').insert({
      business_unit_id: localBuId,
      razao_social: 'Cliente Vínculo Proj',
      cnpj: '12121212000100',
      endereco: 'Rua VP, 1',
      status: 'ATIVO'
    });
    localClienteId = c;
  });

  afterAll(async () => {
    await db('cliente_projetos').where({ business_unit_id: localBuId }).del();
    await db('clientes').where({ business_unit_id: localBuId }).del();
    await db('projetos').where({ id: localProjetoId }).del();
    await db('business_units').where({ id: localBuId }).del();
  });

  const localScope = () => makeScope({ businessUnitId: localBuId });

  test('vincula cliente a projeto da mesma BU', async () => {
    await ClientesService.addClienteProjeto(localClienteId, localProjetoId, localBuId, localScope(), actorId);
    const links = await ClientesService.listClienteProjetos(localClienteId, localBuId, localScope());
    expect(links.length).toBe(1);
    expect(Number(links[0].projeto_id)).toBe(localProjetoId);
  });

  test('impedir duplicar vínculo cliente-projeto ativo', async () => {
    await expect(
      ClientesService.addClienteProjeto(localClienteId, localProjetoId, localBuId, localScope(), actorId)
    ).rejects.toMatchObject({ message: 'Vínculo cliente-projeto já existe.' });
  });

  test('impedir vincular projeto de outra BU', async () => {
    await expect(
      ClientesService.addClienteProjeto(localClienteId, otherProjetoId, localBuId, localScope(), actorId)
    ).rejects.toMatchObject({ message: 'Projeto não encontrado ou não pertence à Business Unit ativa.' });
  });

  test('respeita escopo PROJECT_RESTRICTED ao vincular projeto', async () => {
    const [pExtra] = await db('projetos').insert({
      business_unit_id: localBuId,
      codigo_projeto: `PJ-RESTR-${Date.now()}`,
      nome_projeto: 'Projeto Restrito',
      status: 'ATIVO'
    });
    const restrictedScope: OperationalScope = {
      userId: actorId, businessUnitId: localBuId, roleId: 11,
      isGlobalBuAccess: false, allowedProjectIds: [999999],
      permissions: [], accessMode: 'PROJECT_RESTRICTED'
    };

    await expect(
      ClientesService.addClienteProjeto(localClienteId, pExtra, localBuId, restrictedScope, actorId)
    ).rejects.toMatchObject({ message: 'Acesso não autorizado ao projeto informado.' });

    await db('projetos').where({ id: pExtra }).del();
  });

  test('remove vínculo cliente-projeto', async () => {
    await ClientesService.removeClienteProjeto(localClienteId, localProjetoId, localBuId, localScope(), actorId);
    const links = await ClientesService.listClienteProjetos(localClienteId, localBuId, localScope());
    expect(links.length).toBe(0);
  });
});

// ─── VÍNCULOS CONTRATOS ───────────────────────────────────────────────────────

describe('Clientes - Vínculos Contratos', () => {
  let localBuId: number;
  let localProjetoId: number;
  let localContratoId: number;
  let localClienteId: number;

  beforeAll(async () => {
    const [b] = await db('business_units').insert({ name: 'BU Vinc Contr', code: `CLVC${Date.now()}` });
    localBuId = b;
    const [p] = await db('projetos').insert({
      business_unit_id: localBuId,
      codigo_projeto: `PJ-VC-${Date.now()}`,
      nome_projeto: 'Projeto Vínculo Contrato',
      status: 'ATIVO'
    });
    localProjetoId = p;
    const [ct] = await db('contratos').insert({
      business_unit_id: localBuId,
      projeto_id: localProjetoId,
      numero_contrato: `CTR-VC-${Date.now()}`,
      tipo: 'CONTRATO',
      status: 'ATIVO'
    });
    localContratoId = ct;
    const [c] = await db('clientes').insert({
      business_unit_id: localBuId,
      razao_social: 'Cliente Vínculo Contr',
      cnpj: '13131313000100',
      endereco: 'Rua VC, 1',
      status: 'ATIVO'
    });
    localClienteId = c;
  });

  afterAll(async () => {
    await db('cliente_contratos').where({ business_unit_id: localBuId }).del();
    await db('clientes').where({ business_unit_id: localBuId }).del();
    await db('contratos').where({ id: localContratoId }).del();
    await db('projetos').where({ id: localProjetoId }).del();
    await db('business_units').where({ id: localBuId }).del();
  });

  const localScope = () => makeScope({ businessUnitId: localBuId });

  test('vincula cliente a contrato da mesma BU', async () => {
    await ClientesService.addClienteContrato(localClienteId, localContratoId, localBuId, localScope(), actorId);
    const links = await ClientesService.listClienteContratos(localClienteId, localBuId, localScope());
    expect(links.length).toBe(1);
    expect(Number(links[0].contrato_id)).toBe(localContratoId);
  });

  test('impedir duplicar vínculo cliente-contrato ativo', async () => {
    await expect(
      ClientesService.addClienteContrato(localClienteId, localContratoId, localBuId, localScope(), actorId)
    ).rejects.toMatchObject({ message: 'Vínculo cliente-contrato já existe.' });
  });

  test('impedir vincular contrato de outra BU', async () => {
    await expect(
      ClientesService.addClienteContrato(localClienteId, otherContratoId, localBuId, localScope(), actorId)
    ).rejects.toMatchObject({ message: 'Contrato não encontrado ou não pertence à Business Unit ativa.' });
  });

  test('respeita escopo PROJECT_RESTRICTED ao vincular contrato', async () => {
    const restrictedScope: OperationalScope = {
      userId: actorId, businessUnitId: localBuId, roleId: 11,
      isGlobalBuAccess: false, allowedProjectIds: [999999],
      permissions: [], accessMode: 'PROJECT_RESTRICTED'
    };

    const [ctExtra] = await db('contratos').insert({
      business_unit_id: localBuId,
      projeto_id: localProjetoId,
      numero_contrato: `CTR-VC-EX-${Date.now()}`,
      tipo: 'CONTRATO',
      status: 'ATIVO'
    });

    await expect(
      ClientesService.addClienteContrato(localClienteId, ctExtra, localBuId, restrictedScope, actorId)
    ).rejects.toMatchObject({ message: 'Acesso não autorizado ao contrato informado.' });

    await db('contratos').where({ id: ctExtra }).del();
  });

  test('remove vínculo cliente-contrato', async () => {
    await ClientesService.removeClienteContrato(localClienteId, localContratoId, localBuId, localScope(), actorId);
    const links = await ClientesService.listClienteContratos(localClienteId, localBuId, localScope());
    expect(links.length).toBe(0);
  });
});

// ─── INATIVAÇÃO ───────────────────────────────────────────────────────────────

describe('Clientes - Inativação', () => {
  let localBuId: number;

  beforeAll(async () => {
    const [b] = await db('business_units').insert({ name: 'BU Clientes Del', code: `CLDE${Date.now()}` });
    localBuId = b;
  });

  afterAll(async () => {
    await db('clientes').where({ business_unit_id: localBuId }).del();
    await db('business_units').where({ id: localBuId }).del();
  });

  const localScope = () => makeScope({ businessUnitId: localBuId });

  test('inativa cliente (soft delete)', async () => {
    const [c] = await db('clientes').insert({
      business_unit_id: localBuId,
      razao_social: 'Empresa Inativa',
      cnpj: '14141414000100',
      endereco: 'Rua Inativa, 1',
      status: 'ATIVO'
    });
    await ClientesService.deleteCliente(c, localBuId, localScope(), actorId);
    const raw = await db('clientes').where({ id: c }).first();
    expect(raw.status).toBe('INATIVO');
    expect(raw.deleted_at).not.toBeNull();
  });

  test('não encontra cliente já inativado', async () => {
    const [c] = await db('clientes').insert({
      business_unit_id: localBuId,
      razao_social: 'Empresa Dupla Del',
      cnpj: '15151515000100',
      endereco: 'Rua DD, 1',
      status: 'ATIVO'
    });
    await ClientesService.deleteCliente(c, localBuId, localScope(), actorId);
    await expect(
      ClientesService.deleteCliente(c, localBuId, localScope(), actorId)
    ).rejects.toMatchObject({ message: 'Cliente não encontrado.' });
  });

  test('permite reutilizar CNPJ+endereço após inativação', async () => {
    const [c] = await db('clientes').insert({
      business_unit_id: localBuId,
      razao_social: 'Empresa Reuse',
      cnpj: '16161616000100',
      endereco: 'Rua Reuse, 1',
      status: 'ATIVO'
    });
    await ClientesService.deleteCliente(c, localBuId, localScope(), actorId);
    const result = await ClientesService.createCliente(
      localBuId,
      { razao_social: 'Empresa Reuse 2', cnpj: '16161616000100', endereco: 'Rua Reuse, 1' },
      localScope(),
      actorId
    );
    expect(result.id).toBeGreaterThan(0);
  });
});
