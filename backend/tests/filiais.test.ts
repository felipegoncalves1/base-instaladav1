/**
 * filiais.test.ts
 * Tests for FiliaisService — CRUD, validations, BU isolation
 */
import db from '../src/config/db';
import { FiliaisService } from '../src/services/FiliaisService';

jest.setTimeout(30000);

// ─── Fixtures ─────────────────────────────────────────────────────────────────

let buId: number, buOtherId: number, actorId: number;

beforeAll(async () => {
  const actor = await db('users').whereNull('deleted_at').where('status', 'ATIVO').first();
  actorId = actor?.id ?? 1;

  for (const code of ['FIL_BU1', 'FIL_BU2']) {
    const stale = await db('business_units').where({ code }).select('id');
    if (stale.length) {
      const ids = stale.map((r: any) => r.id);
      await db('filiais').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('business_units').whereIn('id', ids).del().catch(() => {});
    }
  }

  [buId]      = await db('business_units').insert({ name: 'Fil BU 1', code: 'FIL_BU1' });
  [buOtherId] = await db('business_units').insert({ name: 'Fil BU 2', code: 'FIL_BU2' });
});

afterAll(async () => {
  await db('filiais').whereIn('business_unit_id', [buId, buOtherId]).del().catch(() => {});
  await db('business_units').whereIn('id', [buId, buOtherId]).del().catch(() => {});
  await db.destroy();
});

// ─── create ───────────────────────────────────────────────────────────────────

describe('FiliaisService.create', () => {
  afterEach(() => db('filiais').where({ business_unit_id: buId }).del().catch(() => {}));

  test('cria filial com campos obrigatórios', async () => {
    const result = await FiliaisService.create(buId, actorId, { codigo: 'SP01', nome: 'Filial SP' });
    expect(result.id).toBeGreaterThan(0);
    expect(result.codigo).toBe('SP01');
    expect(result.nome).toBe('Filial SP');
    expect(result.status).toBe('ATIVO');
  });

  test('cria filial com todos os campos opcionais', async () => {
    const result = await FiliaisService.create(buId, actorId, {
      codigo: 'RJ01', nome: 'Filial RJ',
      codigo_terceiros: 'ERP-123', cnpj: '12.345.678/0001-99',
      inscricao_estadual: '12345678', cidade: 'Rio de Janeiro', estado: 'RJ',
      status: 'ATIVO',
    });
    expect(result.cidade).toBe('Rio de Janeiro');
    expect(result.estado).toBe('RJ');
  });

  test('rejeita codigo vazio', async () => {
    await expect(FiliaisService.create(buId, actorId, { codigo: '', nome: 'X' }))
      .rejects.toMatchObject({ status: 400 });
  });

  test('rejeita nome vazio', async () => {
    await expect(FiliaisService.create(buId, actorId, { codigo: 'X01', nome: '' }))
      .rejects.toMatchObject({ status: 400 });
  });

  test('rejeita estado com mais de 2 caracteres', async () => {
    await expect(FiliaisService.create(buId, actorId, { codigo: 'X02', nome: 'X', estado: 'SPP' }))
      .rejects.toMatchObject({ status: 400 });
  });

  test('rejeita codigo duplicado na mesma BU', async () => {
    await FiliaisService.create(buId, actorId, { codigo: 'DUP', nome: 'Primeira' });
    await expect(FiliaisService.create(buId, actorId, { codigo: 'DUP', nome: 'Segunda' }))
      .rejects.toMatchObject({ status: 409 });
  });

  test('permite mesmo codigo em BUs diferentes', async () => {
    await FiliaisService.create(buId, actorId, { codigo: 'SHARE', nome: 'Bu1' });
    const other = await FiliaisService.create(buOtherId, actorId, { codigo: 'SHARE', nome: 'Bu2' });
    expect(other.id).toBeGreaterThan(0);
    await db('filiais').where({ business_unit_id: buOtherId }).del().catch(() => {});
  });
});

// ─── getById / BU isolation ───────────────────────────────────────────────────

describe('FiliaisService.getById', () => {
  let filialId: number;

  beforeAll(async () => {
    const f = await FiliaisService.create(buId, actorId, { codigo: 'GET01', nome: 'Get Test' });
    filialId = f.id;
  });

  afterAll(() => db('filiais').where({ business_unit_id: buId }).del().catch(() => {}));

  test('retorna filial da BU correta', async () => {
    const result = await FiliaisService.getById(filialId, buId);
    expect(result.codigo).toBe('GET01');
  });

  test('rejeita acesso de outra BU', async () => {
    await expect(FiliaisService.getById(filialId, buOtherId))
      .rejects.toMatchObject({ status: 404 });
  });
});

// ─── list ─────────────────────────────────────────────────────────────────────

describe('FiliaisService.list', () => {
  beforeAll(async () => {
    await FiliaisService.create(buId, actorId, { codigo: 'L01', nome: 'Lista SP', cidade: 'São Paulo', estado: 'SP', status: 'ATIVO' });
    await FiliaisService.create(buId, actorId, { codigo: 'L02', nome: 'Lista RJ', cidade: 'Rio', estado: 'RJ', status: 'INATIVO' });
    await FiliaisService.create(buOtherId, actorId, { codigo: 'L03', nome: 'Other BU' });
  });

  afterAll(() => db('filiais').whereIn('business_unit_id', [buId, buOtherId]).del().catch(() => {}));

  test('lista apenas registros da BU ativa', async () => {
    const result = await FiliaisService.list(buId, {});
    const codes = result.data.map((r: any) => r.codigo);
    expect(codes).toContain('L01');
    expect(codes).toContain('L02');
    expect(codes).not.toContain('L03');
  });

  test('filtra por status', async () => {
    const result = await FiliaisService.list(buId, { status: 'INATIVO' });
    expect(result.data.every((r: any) => r.status === 'INATIVO')).toBe(true);
  });

  test('filtra por estado', async () => {
    const result = await FiliaisService.list(buId, { estado: 'SP' });
    expect(result.data.every((r: any) => r.estado === 'SP')).toBe(true);
  });

  test('pesquisa por codigo', async () => {
    const result = await FiliaisService.list(buId, { search: 'L01' });
    expect(result.data.some((r: any) => r.codigo === 'L01')).toBe(true);
  });

  test('retorna paginação correta', async () => {
    const result = await FiliaisService.list(buId, { page: 1, pageSize: 1 });
    expect(result.data.length).toBe(1);
    expect(result.total).toBeGreaterThanOrEqual(2);
    expect(result.page).toBe(1);
    expect(result.pageSize).toBe(1);
  });
});

// ─── update ───────────────────────────────────────────────────────────────────

describe('FiliaisService.update', () => {
  let filialId: number;

  beforeEach(async () => {
    const f = await FiliaisService.create(buId, actorId, { codigo: 'UPD01', nome: 'Original' });
    filialId = f.id;
  });

  afterEach(() => db('filiais').where({ business_unit_id: buId }).del().catch(() => {}));

  test('atualiza nome', async () => {
    const result = await FiliaisService.update(filialId, buId, actorId, { nome: 'Atualizado' });
    expect(result.nome).toBe('Atualizado');
  });

  test('atualiza status para INATIVO', async () => {
    const result = await FiliaisService.update(filialId, buId, actorId, { status: 'INATIVO' });
    expect(result.status).toBe('INATIVO');
  });

  test('rejeita status inválido', async () => {
    await expect(FiliaisService.update(filialId, buId, actorId, { status: 'INVALIDO' }))
      .rejects.toMatchObject({ status: 400 });
  });

  test('rejeita codigo duplicado', async () => {
    await FiliaisService.create(buId, actorId, { codigo: 'EXIST', nome: 'Existente' });
    await expect(FiliaisService.update(filialId, buId, actorId, { codigo: 'EXIST' }))
      .rejects.toMatchObject({ status: 409 });
  });
});

// ─── remove ───────────────────────────────────────────────────────────────────

describe('FiliaisService.remove', () => {
  afterEach(() => db('filiais').where({ business_unit_id: buId }).del().catch(() => {}));

  test('remove (soft delete) filial sem ciclos', async () => {
    const f = await FiliaisService.create(buId, actorId, { codigo: 'DEL01', nome: 'Para deletar' });
    await FiliaisService.remove(f.id, buId, actorId);
    await expect(FiliaisService.getById(f.id, buId)).rejects.toMatchObject({ status: 404 });
  });

  test('não apareece na listagem após remoção', async () => {
    const f = await FiliaisService.create(buId, actorId, { codigo: 'DEL02', nome: 'Para deletar 2' });
    await FiliaisService.remove(f.id, buId, actorId);
    const list = await FiliaisService.list(buId, {});
    expect(list.data.find((r: any) => r.id === f.id)).toBeUndefined();
  });
});

// ─── lookup ───────────────────────────────────────────────────────────────────

describe('FiliaisService.lookup', () => {
  beforeAll(async () => {
    await FiliaisService.create(buId, actorId, { codigo: 'LKP01', nome: 'Lookup Ativo', status: 'ATIVO' });
    await FiliaisService.create(buId, actorId, { codigo: 'LKP02', nome: 'Lookup Inativo', status: 'INATIVO' });
  });

  afterAll(() => db('filiais').where({ business_unit_id: buId }).del().catch(() => {}));

  test('retorna apenas filiais ativas', async () => {
    const result = await FiliaisService.lookup(buId);
    expect(result.some((r: any) => r.codigo === 'LKP01')).toBe(true);
    expect(result.some((r: any) => r.codigo === 'LKP02')).toBe(false);
  });

  test('filtra por busca', async () => {
    const result = await FiliaisService.lookup(buId, 'LKP01');
    expect(result.length).toBeGreaterThanOrEqual(1);
    expect(result.every((r: any) => r.codigo.includes('LKP01') || r.nome.includes('LKP01'))).toBe(true);
  });

  test('não retorna filiais de outra BU', async () => {
    await FiliaisService.create(buOtherId, actorId, { codigo: 'LKP03', nome: 'Other BU' });
    const result = await FiliaisService.lookup(buId);
    expect(result.some((r: any) => r.codigo === 'LKP03')).toBe(false);
    await db('filiais').where({ business_unit_id: buOtherId }).del().catch(() => {});
  });
});

// ─── validateForCiclo ─────────────────────────────────────────────────────────

describe('FiliaisService.validateForCiclo', () => {
  let ativaId: number, inativaId: number;

  beforeAll(async () => {
    const a = await FiliaisService.create(buId, actorId, { codigo: 'VAL01', nome: 'Ativa', status: 'ATIVO' });
    const i = await FiliaisService.create(buId, actorId, { codigo: 'VAL02', nome: 'Inativa', status: 'INATIVO' });
    ativaId = a.id;
    inativaId = i.id;
  });

  afterAll(() => db('filiais').where({ business_unit_id: buId }).del().catch(() => {}));

  test('valida filial ativa da BU correta', async () => {
    await expect(FiliaisService.validateForCiclo(ativaId, buId)).resolves.toBeUndefined();
  });

  test('rejeita filial inativa', async () => {
    await expect(FiliaisService.validateForCiclo(inativaId, buId)).rejects.toMatchObject({ status: 400 });
  });

  test('rejeita filial de outra BU', async () => {
    await expect(FiliaisService.validateForCiclo(ativaId, buOtherId)).rejects.toMatchObject({ status: 400 });
  });

  test('rejeita ID inexistente', async () => {
    await expect(FiliaisService.validateForCiclo(999999, buId)).rejects.toMatchObject({ status: 400 });
  });
});
