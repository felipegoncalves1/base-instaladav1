import { ProjetosService } from '../src/services/ProjetosService';
import db from '../src/config/db';

jest.setTimeout(30000);

// ─── shared state ─────────────────────────────────────────────────────────────

let buId: number;
let otherBuId: number;
const actorId = 1;

afterAll(async () => {
  await db.destroy();
});

// ─── helpers ──────────────────────────────────────────────────────────────────

async function seedBase(): Promise<void> {
  const [b1] = await db('business_units').insert({ name: 'BU Projetos Teste', code: 'PJTST1' });
  const [b2] = await db('business_units').insert({ name: 'BU Projetos Outra', code: 'PJTST2' });
  buId = b1;
  otherBuId = b2;
}

async function cleanBase(): Promise<void> {
  await db('projetos').whereIn('business_unit_id', [buId, otherBuId]).del();
  await db('business_units').whereIn('id', [buId, otherBuId]).del();
}

function basePayload(overrides: Record<string, any> = {}) {
  return {
    codigo_projeto: 'PROJ-001',
    nome_projeto: 'Projeto Teste',
    ...overrides
  };
}

// ─── CRIAÇÃO ──────────────────────────────────────────────────────────────────

describe('Projetos - Criação', () => {
  beforeAll(async () => { await seedBase(); });
  afterAll(async () => { await cleanBase(); });

  test('cria projeto com sucesso', async () => {
    const result = await ProjetosService.createProjeto(buId, basePayload({ codigo_projeto: 'PROJ-CREATE-1' }), actorId);
    expect(result).toHaveProperty('id');
    expect(result.id).toBeGreaterThan(0);
  });

  test('cria projeto com todos os campos opcionais', async () => {
    const result = await ProjetosService.createProjeto(buId, basePayload({
      codigo_projeto: 'PROJ-FULL-1',
      nome_projeto: 'Projeto Completo',
      descricao: 'Descrição do projeto',
      segmento: 'Telecom',
      data_inicio: '2026-01-01',
      data_fim: '2026-12-31',
      status: 'ATIVO'
    }), actorId);
    expect(result.id).toBeGreaterThan(0);
  });

  test('falha se codigo_projeto não informado', async () => {
    await expect(
      ProjetosService.createProjeto(buId, basePayload({ codigo_projeto: '' }), actorId)
    ).rejects.toMatchObject({ message: 'Código do projeto é obrigatório.' });
  });

  test('falha se nome_projeto não informado', async () => {
    await expect(
      ProjetosService.createProjeto(buId, basePayload({ codigo_projeto: 'PROJ-NONAME', nome_projeto: '' }), actorId)
    ).rejects.toMatchObject({ message: 'Nome do projeto é obrigatório.' });
  });

  test('falha se codigo_projeto duplicado na mesma BU', async () => {
    await ProjetosService.createProjeto(buId, basePayload({ codigo_projeto: 'PROJ-DUP-001' }), actorId);
    await expect(
      ProjetosService.createProjeto(buId, basePayload({ codigo_projeto: 'PROJ-DUP-001' }), actorId)
    ).rejects.toMatchObject({ message: 'Código do projeto já cadastrado nesta Business Unit.' });
  });

  test('permite mesmo codigo_projeto em BU diferente', async () => {
    await ProjetosService.createProjeto(buId, basePayload({ codigo_projeto: 'PROJ-CROSS-001' }), actorId);
    const result = await ProjetosService.createProjeto(otherBuId, basePayload({ codigo_projeto: 'PROJ-CROSS-001' }), actorId);
    expect(result.id).toBeGreaterThan(0);
  });

  test('falha se data_fim anterior a data_inicio', async () => {
    await expect(
      ProjetosService.createProjeto(buId, basePayload({
        codigo_projeto: 'PROJ-DATE-ERR',
        data_inicio: '2026-12-31',
        data_fim: '2026-01-01'
      }), actorId)
    ).rejects.toMatchObject({ message: 'Data de fim deve ser maior ou igual à data de início.' });
  });

  test('aceita data_fim igual a data_inicio', async () => {
    const result = await ProjetosService.createProjeto(buId, basePayload({
      codigo_projeto: 'PROJ-SAMEDATE',
      data_inicio: '2026-06-01',
      data_fim: '2026-06-01'
    }), actorId);
    expect(result.id).toBeGreaterThan(0);
  });
});

// ─── LISTAGEM ─────────────────────────────────────────────────────────────────

describe('Projetos - Listagem', () => {
  let localBuId: number;

  beforeAll(async () => {
    const [b] = await db('business_units').insert({ name: 'BU Projetos List', code: 'PJLST1' });
    localBuId = b;

    await db('projetos').insert([
      { business_unit_id: localBuId, codigo_projeto: 'LST-001', nome_projeto: 'Projeto Alpha', segmento: 'Telecom', status: 'ATIVO', data_inicio: '2026-01-01' },
      { business_unit_id: localBuId, codigo_projeto: 'LST-002', nome_projeto: 'Projeto Beta', segmento: 'Energia', status: 'INATIVO', data_inicio: '2026-02-01' },
      { business_unit_id: localBuId, codigo_projeto: 'LST-003', nome_projeto: 'Projeto Gamma', segmento: 'Telecom', status: 'CONCLUIDO', descricao: 'busca aqui', data_inicio: '2026-03-01', data_fim: '2026-06-30' }
    ]);
  });

  afterAll(async () => {
    await db('projetos').where('business_unit_id', localBuId).del();
    await db('business_units').where('id', localBuId).del();
  });

  test('lista projetos apenas da BU ativa', async () => {
    const [otherB] = await db('business_units').insert({ name: 'BU Other PjList', code: 'PJLST9' });
    const resultSelf = await ProjetosService.listProjetos(localBuId, {});
    const resultOther = await ProjetosService.listProjetos(otherB, {});
    expect(resultSelf.total).toBeGreaterThanOrEqual(3);
    expect(resultOther.total).toBe(0);
    await db('business_units').where('id', otherB).del();
  });

  test('filtra por status', async () => {
    const result = await ProjetosService.listProjetos(localBuId, { status: 'INATIVO' });
    expect(result.data.every((r: any) => r.status === 'INATIVO')).toBe(true);
  });

  test('filtra por segmento', async () => {
    const result = await ProjetosService.listProjetos(localBuId, { segmento: 'Telecom' });
    expect(result.data.length).toBeGreaterThanOrEqual(2);
    expect(result.data.every((r: any) => r.segmento === 'Telecom')).toBe(true);
  });

  test('busca por codigo_projeto', async () => {
    const result = await ProjetosService.listProjetos(localBuId, { search: 'LST-002' });
    expect(result.data.some((r: any) => r.codigo_projeto === 'LST-002')).toBe(true);
  });

  test('busca por nome_projeto', async () => {
    const result = await ProjetosService.listProjetos(localBuId, { search: 'Alpha' });
    expect(result.data.some((r: any) => r.nome_projeto === 'Projeto Alpha')).toBe(true);
  });

  test('busca por descricao', async () => {
    const result = await ProjetosService.listProjetos(localBuId, { search: 'busca aqui' });
    expect(result.data.some((r: any) => r.nome_projeto === 'Projeto Gamma')).toBe(true);
  });

  test('retorna campos esperados', async () => {
    const result = await ProjetosService.listProjetos(localBuId, {});
    const first = result.data[0];
    expect(first).toHaveProperty('id');
    expect(first).toHaveProperty('codigo_projeto');
    expect(first).toHaveProperty('nome_projeto');
    expect(first).toHaveProperty('status');
    expect(first).toHaveProperty('created_at');
  });
});

// ─── EDIÇÃO ───────────────────────────────────────────────────────────────────

describe('Projetos - Edição', () => {
  let localBuId: number;

  beforeAll(async () => {
    const [b] = await db('business_units').insert({ name: 'BU Projetos Edit', code: 'PJEDT1' });
    localBuId = b;
  });

  afterAll(async () => {
    await db('projetos').where('business_unit_id', localBuId).del();
    await db('business_units').where('id', localBuId).del();
  });

  test('edita projeto com sucesso', async () => {
    const { id } = await ProjetosService.createProjeto(localBuId, { codigo_projeto: 'EDIT-001', nome_projeto: 'Before' }, actorId);
    await ProjetosService.updateProjeto(id, localBuId, { nome_projeto: 'After' }, actorId);
    const updated = await ProjetosService.getProjetoById(id, localBuId);
    expect(updated.nome_projeto).toBe('After');
  });

  test('impede editar projeto de outra BU', async () => {
    const [otherB] = await db('business_units').insert({ name: 'BU Other PjEdit', code: 'PJEDT9' });
    const { id } = await ProjetosService.createProjeto(localBuId, { codigo_projeto: 'EDIT-CROSS', nome_projeto: 'Own' }, actorId);
    await expect(
      ProjetosService.updateProjeto(id, otherB, { nome_projeto: 'Hack' }, actorId)
    ).rejects.toMatchObject({ message: 'Projeto não encontrado.' });
    await db('business_units').where('id', otherB).del();
  });

  test('falha se data_fim anterior a data_inicio na edição', async () => {
    const { id } = await ProjetosService.createProjeto(localBuId, {
      codigo_projeto: 'EDIT-DATES',
      nome_projeto: 'Date Test',
      data_inicio: '2026-06-01'
    }, actorId);
    await expect(
      ProjetosService.updateProjeto(id, localBuId, { data_fim: '2026-01-01' }, actorId)
    ).rejects.toMatchObject({ message: 'Data de fim deve ser maior ou igual à data de início.' });
  });

  test('falha se codigo duplicado ao editar', async () => {
    await ProjetosService.createProjeto(localBuId, { codigo_projeto: 'EDIT-DUP-A', nome_projeto: 'A' }, actorId);
    const { id } = await ProjetosService.createProjeto(localBuId, { codigo_projeto: 'EDIT-DUP-B', nome_projeto: 'B' }, actorId);
    await expect(
      ProjetosService.updateProjeto(id, localBuId, { codigo_projeto: 'EDIT-DUP-A' }, actorId)
    ).rejects.toMatchObject({ message: 'Código do projeto já cadastrado nesta Business Unit.' });
  });
});

// ─── CANCELAMENTO ─────────────────────────────────────────────────────────────

describe('Projetos - Cancelamento', () => {
  let localBuId: number;

  beforeAll(async () => {
    const [b] = await db('business_units').insert({ name: 'BU Projetos Del', code: 'PJDLT1' });
    localBuId = b;
  });

  afterAll(async () => {
    await db('projetos').where('business_unit_id', localBuId).del();
    await db('business_units').where('id', localBuId).del();
  });

  test('cancela projeto (soft delete)', async () => {
    const { id } = await ProjetosService.createProjeto(localBuId, { codigo_projeto: 'DEL-001', nome_projeto: 'ToDelete' }, actorId);
    await ProjetosService.deleteProjeto(id, localBuId, actorId);
    await expect(
      ProjetosService.getProjetoById(id, localBuId)
    ).rejects.toMatchObject({ message: 'Projeto não encontrado.' });
  });

  test('registro permanece no banco após soft delete com status CANCELADO', async () => {
    const { id } = await ProjetosService.createProjeto(localBuId, { codigo_projeto: 'DEL-002', nome_projeto: 'SoftCheck' }, actorId);
    await ProjetosService.deleteProjeto(id, localBuId, actorId);
    const raw = await db('projetos').where('id', id).first();
    expect(raw.deleted_at).not.toBeNull();
    expect(raw.status).toBe('CANCELADO');
  });

  test('impede cancelar projeto de outra BU', async () => {
    const [otherB] = await db('business_units').insert({ name: 'BU Other PjDel', code: 'PJDLT9' });
    const { id } = await ProjetosService.createProjeto(localBuId, { codigo_projeto: 'DEL-CROSS', nome_projeto: 'CrossDel' }, actorId);
    await expect(
      ProjetosService.deleteProjeto(id, otherB, actorId)
    ).rejects.toMatchObject({ message: 'Projeto não encontrado.' });
    await db('business_units').where('id', otherB).del();
  });

  test('permite recriar projeto com mesmo codigo após soft delete', async () => {
    const { id } = await ProjetosService.createProjeto(localBuId, { codigo_projeto: 'DEL-REUSE', nome_projeto: 'Original' }, actorId);
    await ProjetosService.deleteProjeto(id, localBuId, actorId);
    const result = await ProjetosService.createProjeto(localBuId, { codigo_projeto: 'DEL-REUSE', nome_projeto: 'Recreated' }, actorId);
    expect(result.id).toBeGreaterThan(0);
    expect(result.id).not.toBe(id);
  });
});
