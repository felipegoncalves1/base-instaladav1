/**
 * P2-C3: Cadastros Auxiliares — codigo_terceiros + part_number + tecnologia opcional
 */

import { CadastrosAuxService } from '../services/CadastrosAuxService';

// ─── mock db chain ────────────────────────────────────────────────────────────

const chain: any = {
  where: jest.fn().mockReturnThis(),
  whereNull: jest.fn().mockReturnThis(),
  whereNot: jest.fn().mockReturnThis(),
  whereIn: jest.fn().mockReturnThis(),
  andWhere: jest.fn().mockReturnThis(),
  select: jest.fn().mockReturnThis(),
  leftJoin: jest.fn().mockReturnThis(),
  orderBy: jest.fn().mockReturnThis(),
  limit: jest.fn().mockReturnThis(),
  offset: jest.fn().mockReturnThis(),
  count: jest.fn().mockReturnThis(),
  modify: jest.fn().mockReturnThis(),
  clone: jest.fn().mockReturnThis(),
  insert: jest.fn(),
  update: jest.fn(),
  first: jest.fn(),
  then: jest.fn(),
};

jest.mock('../config/db', () => {
  const fn = jest.fn(() => chain);
  (fn as any).raw = jest.fn((sql: string) => sql);
  return fn;
});

jest.mock('../services/DomainEventService', () => ({
  DomainEventService: { recordEvent: jest.fn().mockResolvedValue(undefined) },
}));

jest.mock('../services/AuditService', () => ({
  AuditService: { log: jest.fn().mockResolvedValue(undefined) },
}));

beforeEach(() => {
  chain.first.mockReset();
  chain.insert.mockReset();
  chain.update.mockReset();
  jest.clearAllMocks();
});

// ─── createFabricante with codigo_terceiros ───────────────────────────────────

describe('CadastrosAuxService — createFabricante with codigo_terceiros', () => {
  it('inserts codigo_terceiros in record', async () => {
    chain.first
      .mockResolvedValueOnce(undefined)  // no duplicate nome
      .mockResolvedValueOnce({ id: 10, business_unit_id: 1, nome: 'Ericsson', codigo_terceiros: 'ERC-123', status: 'ATIVO', created_at: '2026-01-01', updated_at: '2026-01-01' });
    chain.insert.mockResolvedValueOnce([10]);

    const result = await CadastrosAuxService.createFabricante(1, 'Ericsson', 'ERC-123', 1);
    expect(result.id).toBe(10);
    expect(chain.insert).toHaveBeenCalledWith(
      expect.objectContaining({ nome: 'Ericsson', codigo_terceiros: 'ERC-123' })
    );
  });

  it('inserts null when codigo_terceiros is not provided', async () => {
    chain.first
      .mockResolvedValueOnce(undefined)
      .mockResolvedValueOnce({ id: 11, business_unit_id: 1, nome: 'Huawei', codigo_terceiros: null, status: 'ATIVO', created_at: '2026-01-01', updated_at: '2026-01-01' });
    chain.insert.mockResolvedValueOnce([11]);

    await CadastrosAuxService.createFabricante(1, 'Huawei', undefined, 1);
    expect(chain.insert).toHaveBeenCalledWith(
      expect.objectContaining({ nome: 'Huawei', codigo_terceiros: null })
    );
  });
});

// ─── createModeloAtivo with part_number and optional tecnologia ───────────────

describe('CadastrosAuxService — createModeloAtivo with part_number + nullable tecnologia', () => {
  it('throws 400 when tecnologia_id provided but not found', async () => {
    chain.first
      .mockResolvedValueOnce({ id: 1, status: 'ATIVO' }) // fabricante ok
      .mockResolvedValueOnce(undefined);                  // tecnologia NOT found

    await expect(
      CadastrosAuxService.createModeloAtivo(1, {
        fabricante_id: 1,
        tecnologia_id: 99,
        tipo_ativo_id: 2,
        nome: 'Roteador Y',
      }, 1)
    ).rejects.toMatchObject({ status: 400 });
  });

  it('does NOT validate tecnologia when tecnologia_id is null', async () => {
    chain.first
      .mockResolvedValueOnce({ id: 1, status: 'ATIVO' }) // fabricante ok
      // skip tecnologia validation when null
      .mockResolvedValueOnce({ id: 2, status: 'ATIVO' }) // tipo_ativo ok
      .mockResolvedValueOnce(undefined)                  // no duplicate nome
      .mockResolvedValueOnce({ id: 10, business_unit_id: 1, nome: 'Roteador X', fabricante_id: 1, tecnologia_id: null, tipo_ativo_id: 2, part_number: 'RT-001', codigo_terceiros: 'EXT', status: 'ATIVO', descricao: null, created_at: '2026-01-01', updated_at: '2026-01-01' });
    chain.insert.mockResolvedValueOnce([10]);

    const result = await CadastrosAuxService.createModeloAtivo(1, {
      fabricante_id: 1,
      tecnologia_id: null,
      tipo_ativo_id: 2,
      nome: 'Roteador X',
      part_number: 'RT-001',
      codigo_terceiros: 'EXT',
    }, 1);
    expect(result.id).toBe(10);
    expect(chain.insert).toHaveBeenCalledWith(
      expect.objectContaining({ part_number: 'RT-001', codigo_terceiros: 'EXT', tecnologia_id: null })
    );
  });
});

// ─── updateModeloAtivo emits domain events ────────────────────────────────────

describe('CadastrosAuxService — updateModeloAtivo domain events', () => {
  it('emits modelo_ativo.part_number_alterado when part_number changes', async () => {
    const { DomainEventService } = jest.requireMock('../services/DomainEventService');

    chain.first
      .mockResolvedValueOnce({ id: 5, business_unit_id: 1, nome: 'M', fabricante_id: 1, tecnologia_id: 1, tipo_ativo_id: 1, part_number: 'OLD-001', codigo_terceiros: null, status: 'ATIVO', descricao: null })
      .mockResolvedValueOnce(undefined); // no duplicate nome
    chain.update.mockResolvedValueOnce(1);

    await CadastrosAuxService.updateModeloAtivo(5, 1, { part_number: 'NEW-999' }, 1);

    expect(DomainEventService.recordEvent).toHaveBeenCalledWith(
      expect.objectContaining({ eventType: 'modelo_ativo.part_number_alterado' })
    );
  });

  it('emits modelo_ativo.codigo_terceiros_alterado when codigo_terceiros changes', async () => {
    const { DomainEventService } = jest.requireMock('../services/DomainEventService');

    chain.first
      .mockResolvedValueOnce({ id: 5, business_unit_id: 1, nome: 'M', fabricante_id: 1, tecnologia_id: 1, tipo_ativo_id: 1, part_number: null, codigo_terceiros: null, status: 'ATIVO', descricao: null })
      .mockResolvedValueOnce(undefined);
    chain.update.mockResolvedValueOnce(1);

    await CadastrosAuxService.updateModeloAtivo(5, 1, { codigo_terceiros: 'EXT-NEW' }, 1);

    expect(DomainEventService.recordEvent).toHaveBeenCalledWith(
      expect.objectContaining({ eventType: 'modelo_ativo.codigo_terceiros_alterado' })
    );
  });

  it('does NOT emit part_number_alterado when part_number is unchanged', async () => {
    const { DomainEventService } = jest.requireMock('../services/DomainEventService');

    chain.first
      .mockResolvedValueOnce({ id: 5, business_unit_id: 1, nome: 'M', fabricante_id: 1, tecnologia_id: 1, tipo_ativo_id: 1, part_number: 'SAME', codigo_terceiros: null, status: 'ATIVO', descricao: null })
      .mockResolvedValueOnce(undefined);
    chain.update.mockResolvedValueOnce(1);

    await CadastrosAuxService.updateModeloAtivo(5, 1, { part_number: 'SAME' }, 1);

    const calls = DomainEventService.recordEvent.mock.calls;
    const partEvt = calls.find((c: any[]) => c[0]?.eventType === 'modelo_ativo.part_number_alterado');
    expect(partEvt).toBeUndefined();
  });
});
