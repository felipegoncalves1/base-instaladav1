import { ContratosService } from '../src/services/ContratosService';
import db from '../src/config/db';
import type { OperationalScope } from '../src/services/OperationalScopeService';

jest.setTimeout(30000);

// ─── shared state ─────────────────────────────────────────────────────────────

let buId: number;
let otherBuId: number;
let projetoId: number;
let otherProjetoId: number;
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

async function seedBase(): Promise<void> {
  const [b1] = await db('business_units').insert({ name: 'BU Contratos Teste', code: 'CTST1' });
  const [b2] = await db('business_units').insert({ name: 'BU Contratos Outra', code: 'CTST2' });
  buId = b1;
  otherBuId = b2;

  const [p1] = await db('projetos').insert({
    business_unit_id: buId,
    codigo_projeto: 'PROJ-CTR-001',
    nome_projeto: 'Projeto para Contratos',
    status: 'ATIVO'
  });
  projetoId = p1;

  const [p2] = await db('projetos').insert({
    business_unit_id: otherBuId,
    codigo_projeto: 'PROJ-CTR-002',
    nome_projeto: 'Projeto Outra BU',
    status: 'ATIVO'
  });
  otherProjetoId = p2;
}

async function cleanBase(): Promise<void> {
  await db('contratos').whereIn('business_unit_id', [buId, otherBuId]).del();
  await db('projetos').whereIn('id', [projetoId, otherProjetoId]).del();
  await db('business_units').whereIn('id', [buId, otherBuId]).del();
}

function basePayload(overrides: Record<string, any> = {}) {
  return {
    projeto_id: projetoId,
    numero_contrato: 'CTR-001',
    tipo: 'CONTRATO',
    ...overrides
  };
}

// ─── CRIAÇÃO ──────────────────────────────────────────────────────────────────

describe('Contratos - Criação', () => {
  beforeAll(async () => { await seedBase(); });
  afterAll(async () => { await cleanBase(); });

  test('cria contrato com sucesso', async () => {
    const result = await ContratosService.createContrato(buId, basePayload({ numero_contrato: 'CTR-CREATE-1' }), makeScope(), actorId);
    expect(result).toHaveProperty('id');
    expect(result.id).toBeGreaterThan(0);
  });

  test('cria aditivo com sucesso', async () => {
    const result = await ContratosService.createContrato(buId, basePayload({
      numero_contrato: 'ADT-CREATE-1',
      tipo: 'ADITIVO',
      descricao: 'Aditivo de prazo'
    }), makeScope(), actorId);
    expect(result.id).toBeGreaterThan(0);
  });

  test('falha se projeto_id não informado', async () => {
    await expect(
      ContratosService.createContrato(buId, { projeto_id: 0, numero_contrato: 'CTR-X', tipo: 'CONTRATO' }, makeScope(), actorId)
    ).rejects.toMatchObject({ message: 'Projeto é obrigatório.' });
  });

  test('falha se numero_contrato não informado', async () => {
    await expect(
      ContratosService.createContrato(buId, basePayload({ numero_contrato: '' }), makeScope(), actorId)
    ).rejects.toMatchObject({ message: 'Número do contrato é obrigatório.' });
  });

  test('falha se tipo inválido', async () => {
    await expect(
      ContratosService.createContrato(buId, basePayload({ numero_contrato: 'CTR-TIPO', tipo: 'INVALIDO' }), makeScope(), actorId)
    ).rejects.toMatchObject({ message: expect.stringContaining('Tipo inválido') });
  });

  test('falha se projeto não existe', async () => {
    await expect(
      ContratosService.createContrato(buId, basePayload({ numero_contrato: 'CTR-NP', projeto_id: 999999 }), makeScope(), actorId)
    ).rejects.toMatchObject({ message: 'Projeto não encontrado ou não pertence à Business Unit ativa.' });
  });

  test('falha se projeto pertence a outra BU', async () => {
    await expect(
      ContratosService.createContrato(buId, basePayload({ numero_contrato: 'CTR-XBUS', projeto_id: otherProjetoId }), makeScope(), actorId)
    ).rejects.toMatchObject({ message: 'Projeto não encontrado ou não pertence à Business Unit ativa.' });
  });

  test('falha se numero_contrato duplicado no mesmo projeto/BU', async () => {
    await ContratosService.createContrato(buId, basePayload({ numero_contrato: 'CTR-DUP-001' }), makeScope(), actorId);
    await expect(
      ContratosService.createContrato(buId, basePayload({ numero_contrato: 'CTR-DUP-001' }), makeScope(), actorId)
    ).rejects.toMatchObject({ message: 'Número do contrato já cadastrado neste projeto.' });
  });

  test('permite mesmo numero_contrato em outro projeto da mesma BU', async () => {
    const [p3] = await db('projetos').insert({
      business_unit_id: buId,
      codigo_projeto: 'PROJ-CTR-003',
      nome_projeto: 'Projeto Adicional',
      status: 'ATIVO'
    });
    await ContratosService.createContrato(buId, basePayload({ numero_contrato: 'CTR-SAME' }), makeScope(), actorId);
    const result = await ContratosService.createContrato(buId, basePayload({ numero_contrato: 'CTR-SAME', projeto_id: p3 }), makeScope(), actorId);
    expect(result.id).toBeGreaterThan(0);
    await db('contratos').where({ projeto_id: p3 }).del();
    await db('projetos').where({ id: p3 }).del();
  });

  test('data_fim menor que data_inicio deve falhar', async () => {
    await expect(
      ContratosService.createContrato(buId, basePayload({
        numero_contrato: 'CTR-DATES',
        data_inicio: '2026-12-31',
        data_fim: '2026-01-01'
      }), makeScope(), actorId)
    ).rejects.toMatchObject({ message: 'Data de fim deve ser maior ou igual à data de início.' });
  });
});

// ─── LISTAGEM ────────────────────────────────────────────────────────────────

describe('Contratos - Listagem', () => {
  let localBuId: number;
  let localBuId2: number;
  let localProjetoId: number;
  let localProjetoId2: number;

  beforeAll(async () => {
    const [b1] = await db('business_units').insert({ name: 'BU Contratos List', code: 'CTLST1' });
    const [b2] = await db('business_units').insert({ name: 'BU Contratos List2', code: 'CTLST2' });
    localBuId = b1;
    localBuId2 = b2;

    const [p1] = await db('projetos').insert({ business_unit_id: localBuId, codigo_projeto: 'PJ-LST-1', nome_projeto: 'Proj Lista', status: 'ATIVO' });
    const [p2] = await db('projetos').insert({ business_unit_id: localBuId2, codigo_projeto: 'PJ-LST-2', nome_projeto: 'Proj Lista 2', status: 'ATIVO' });
    localProjetoId = p1;
    localProjetoId2 = p2;

    await db('contratos').insert([
      { business_unit_id: localBuId, projeto_id: localProjetoId, numero_contrato: 'CTR-LST-001', tipo: 'CONTRATO', status: 'ATIVO' },
      { business_unit_id: localBuId, projeto_id: localProjetoId, numero_contrato: 'CTR-LST-002', tipo: 'ADITIVO', status: 'INATIVO' },
      { business_unit_id: localBuId, projeto_id: localProjetoId, numero_contrato: 'CTR-LST-003', tipo: 'CONTRATO', status: 'ENCERRADO' },
      { business_unit_id: localBuId2, projeto_id: localProjetoId2, numero_contrato: 'CTR-LST-OUTRA', tipo: 'CONTRATO', status: 'ATIVO' },
    ]);
  });

  afterAll(async () => {
    await db('contratos').whereIn('business_unit_id', [localBuId, localBuId2]).del();
    await db('projetos').whereIn('id', [localProjetoId, localProjetoId2]).del();
    await db('business_units').whereIn('id', [localBuId, localBuId2]).del();
  });

  const localScope = () => makeScope({ businessUnitId: localBuId });

  test('lista apenas contratos da BU ativa', async () => {
    const result = await ContratosService.listContratos(localBuId, localScope(), {});
    expect(result.total).toBe(3);
    result.data.forEach((c: any) => expect(c.business_unit_id).toBe(localBuId));
  });

  test('filtrar por status', async () => {
    const result = await ContratosService.listContratos(localBuId, localScope(), { status: 'INATIVO' });
    expect(result.total).toBe(1);
    expect(result.data[0].numero_contrato).toBe('CTR-LST-002');
  });

  test('filtrar por tipo', async () => {
    const result = await ContratosService.listContratos(localBuId, localScope(), { tipo: 'ADITIVO' });
    expect(result.total).toBe(1);
    expect(result.data[0].tipo).toBe('ADITIVO');
  });

  test('filtrar por projeto_id', async () => {
    const result = await ContratosService.listContratos(localBuId, localScope(), { projeto_id: localProjetoId });
    expect(result.total).toBe(3);
  });

  test('busca por numero_contrato', async () => {
    const result = await ContratosService.listContratos(localBuId, localScope(), { search: 'CTR-LST-001' });
    expect(result.total).toBe(1);
    expect(result.data[0].numero_contrato).toBe('CTR-LST-001');
  });

  test('retorna projeto_codigo e projeto_nome no resultado', async () => {
    const result = await ContratosService.listContratos(localBuId, localScope(), {});
    expect(result.data[0]).toHaveProperty('projeto_codigo');
    expect(result.data[0]).toHaveProperty('projeto_nome');
  });

  test('lista respeitando escopo PROJECT_RESTRICTED', async () => {
    const [pExtra] = await db('projetos').insert({ business_unit_id: localBuId, codigo_projeto: 'PJ-RESTR', nome_projeto: 'Proj Restrito', status: 'ATIVO' });
    await db('contratos').insert({ business_unit_id: localBuId, projeto_id: pExtra, numero_contrato: 'CTR-RESTR', tipo: 'CONTRATO', status: 'ATIVO' });

    const restrictedScope: OperationalScope = {
      userId: actorId, businessUnitId: localBuId, roleId: 11,
      isGlobalBuAccess: false, allowedProjectIds: [pExtra],
      permissions: [], accessMode: 'PROJECT_RESTRICTED'
    };

    const result = await ContratosService.listContratos(localBuId, restrictedScope, {});
    expect(result.total).toBe(1);
    expect(result.data[0].numero_contrato).toBe('CTR-RESTR');

    await db('contratos').where({ projeto_id: pExtra }).del();
    await db('projetos').where({ id: pExtra }).del();
  });
});

// ─── EDIÇÃO ───────────────────────────────────────────────────────────────────

describe('Contratos - Edição', () => {
  let localBuId: number;
  let localProjetoId: number;
  let contratoId: number;

  beforeAll(async () => {
    const [b] = await db('business_units').insert({ name: 'BU Contratos Edit', code: 'CTEDIT' });
    localBuId = b;
    const [p] = await db('projetos').insert({ business_unit_id: localBuId, codigo_projeto: 'PJ-EDIT', nome_projeto: 'Proj Edit', status: 'ATIVO' });
    localProjetoId = p;
    const [c] = await db('contratos').insert({ business_unit_id: localBuId, projeto_id: localProjetoId, numero_contrato: 'CTR-EDIT-001', tipo: 'CONTRATO', status: 'ATIVO' });
    contratoId = c;
  });

  afterAll(async () => {
    await db('contratos').where({ business_unit_id: localBuId }).del();
    await db('projetos').where({ id: localProjetoId }).del();
    await db('business_units').where({ id: localBuId }).del();
  });

  const localScope = () => makeScope({ businessUnitId: localBuId });

  test('edita contrato com sucesso', async () => {
    await ContratosService.updateContrato(contratoId, localBuId, { descricao: 'Desc atualizada' }, localScope(), actorId);
    const row = await db('contratos').where({ id: contratoId }).first();
    expect(row.descricao).toBe('Desc atualizada');
  });

  test('falha ao editar contrato de outra BU', async () => {
    const [otherB] = await db('business_units').insert({ name: 'BU Edit Outra', code: 'CTEDOUT' });
    const [otherP] = await db('projetos').insert({ business_unit_id: otherB, codigo_projeto: 'PJ-EDO', nome_projeto: 'Proj Outra', status: 'ATIVO' });
    const [otherC] = await db('contratos').insert({ business_unit_id: otherB, projeto_id: otherP, numero_contrato: 'CTR-OUTRO', tipo: 'CONTRATO', status: 'ATIVO' });

    await expect(
      ContratosService.updateContrato(otherC, localBuId, { descricao: 'hack' }, localScope(), actorId)
    ).rejects.toMatchObject({ message: 'Contrato não encontrado.' });

    await db('contratos').where({ id: otherC }).del();
    await db('projetos').where({ id: otherP }).del();
    await db('business_units').where({ id: otherB }).del();
  });

  test('falha se data_fim menor que data_inicio na edição', async () => {
    await db('contratos').where({ id: contratoId }).update({ data_inicio: '2026-06-01', data_fim: null });

    await expect(
      ContratosService.updateContrato(contratoId, localBuId, { data_fim: '2026-01-01' }, localScope(), actorId)
    ).rejects.toMatchObject({ message: 'Data de fim deve ser maior ou igual à data de início.' });
  });

  test('falha ao editar contrato fora do escopo PROJECT_RESTRICTED', async () => {
    const restrictedScope: OperationalScope = {
      userId: actorId, businessUnitId: localBuId, roleId: 11,
      isGlobalBuAccess: false, allowedProjectIds: [999999],
      permissions: [], accessMode: 'PROJECT_RESTRICTED'
    };

    await expect(
      ContratosService.updateContrato(contratoId, localBuId, { descricao: 'Desc' }, restrictedScope, actorId)
    ).rejects.toMatchObject({ message: 'Acesso não autorizado a este contrato.' });
  });
});

// ─── CANCELAMENTO ─────────────────────────────────────────────────────────────

describe('Contratos - Cancelamento', () => {
  let localBuId: number;
  let localProjetoId: number;

  beforeAll(async () => {
    const [b] = await db('business_units').insert({ name: 'BU Contratos Del', code: 'CTDEL' });
    localBuId = b;
    const [p] = await db('projetos').insert({ business_unit_id: localBuId, codigo_projeto: 'PJ-DEL', nome_projeto: 'Proj Del', status: 'ATIVO' });
    localProjetoId = p;
  });

  afterAll(async () => {
    await db('contratos').where({ business_unit_id: localBuId }).del();
    await db('projetos').where({ id: localProjetoId }).del();
    await db('business_units').where({ id: localBuId }).del();
  });

  const localScope = () => makeScope({ businessUnitId: localBuId });

  test('cancela contrato (soft delete)', async () => {
    const [c] = await db('contratos').insert({ business_unit_id: localBuId, projeto_id: localProjetoId, numero_contrato: 'CTR-CANCEL-1', tipo: 'CONTRATO', status: 'ATIVO' });
    await ContratosService.deleteContrato(c, localBuId, localScope(), actorId);
    const raw = await db('contratos').where({ id: c }).first();
    expect(raw.status).toBe('CANCELADO');
    expect(raw.deleted_at).not.toBeNull();
  });

  test('não encontra contrato já cancelado', async () => {
    const [c] = await db('contratos').insert({ business_unit_id: localBuId, projeto_id: localProjetoId, numero_contrato: 'CTR-CANCEL-2', tipo: 'CONTRATO', status: 'ATIVO' });
    await ContratosService.deleteContrato(c, localBuId, localScope(), actorId);
    await expect(
      ContratosService.deleteContrato(c, localBuId, localScope(), actorId)
    ).rejects.toMatchObject({ message: 'Contrato não encontrado.' });
  });

  test('permite reutilizar numero_contrato após cancelamento', async () => {
    const [c] = await db('contratos').insert({ business_unit_id: localBuId, projeto_id: localProjetoId, numero_contrato: 'CTR-REUSE', tipo: 'CONTRATO', status: 'ATIVO' });
    await ContratosService.deleteContrato(c, localBuId, localScope(), actorId);
    const result = await ContratosService.createContrato(localBuId, { projeto_id: localProjetoId, numero_contrato: 'CTR-REUSE', tipo: 'CONTRATO' }, localScope(), actorId);
    expect(result.id).toBeGreaterThan(0);
  });

  test('negar acesso sem permissão de projeto (PROJECT_RESTRICTED)', async () => {
    const [c] = await db('contratos').insert({ business_unit_id: localBuId, projeto_id: localProjetoId, numero_contrato: 'CTR-DENY', tipo: 'CONTRATO', status: 'ATIVO' });
    const restrictedScope: OperationalScope = {
      userId: actorId, businessUnitId: localBuId, roleId: 11,
      isGlobalBuAccess: false, allowedProjectIds: [999999],
      permissions: [], accessMode: 'PROJECT_RESTRICTED'
    };

    await expect(
      ContratosService.deleteContrato(c, localBuId, restrictedScope, actorId)
    ).rejects.toMatchObject({ message: 'Acesso não autorizado a este contrato.' });
  });
});
