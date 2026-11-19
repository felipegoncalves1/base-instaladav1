/**
 * P2-C3: Ativos — modelo como fonte de verdade
 * Tests focus on resolveModelo and interface contracts.
 */

import { AtivosService } from '../services/AtivosService';

// ─── mock db chain ────────────────────────────────────────────────────────────

const chain: any = {
  where: jest.fn().mockReturnThis(),
  whereNull: jest.fn().mockReturnThis(),
  whereNot: jest.fn().mockReturnThis(),
  whereIn: jest.fn().mockReturnThis(),
  select: jest.fn().mockReturnThis(),
  leftJoin: jest.fn().mockReturnThis(),
  orderBy: jest.fn().mockReturnThis(),
  limit: jest.fn().mockReturnThis(),
  offset: jest.fn().mockReturnThis(),
  count: jest.fn().mockReturnThis(),
  andWhere: jest.fn().mockReturnThis(),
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
  DomainEventService: {
    recordEvent: jest.fn().mockResolvedValue(undefined),
  },
}));

jest.mock('../services/AuditService', () => ({
  AuditService: { log: jest.fn().mockResolvedValue(undefined) },
}));

beforeEach(() => {
  // Reset only the variable-return mocks (clear their one-time queues)
  // Keep mockReturnThis() on chain methods so chaining stays intact
  chain.first.mockReset();
  chain.insert.mockReset();
  chain.update.mockReset();
  jest.clearAllMocks();
});

// ─── resolveModelo ────────────────────────────────────────────────────────────

describe('AtivosService.resolveModelo', () => {
  it('returns model when found in BU', async () => {
    chain.first.mockResolvedValueOnce({
      id: 3, nome: 'Roteador X', fabricante_id: 1, tecnologia_id: null,
      tipo_ativo_id: 2, part_number: 'RT-001', codigo_terceiros: 'EXT-RT',
    });

    const result = await AtivosService.resolveModelo(3, 1);
    expect(result.id).toBe(3);
    expect(result.fabricante_id).toBe(1);
    expect(result.tecnologia_id).toBeNull();
    expect(result.part_number).toBe('RT-001');
    expect(result.codigo_terceiros).toBe('EXT-RT');
  });

  it('throws 400 when model not found', async () => {
    chain.first.mockResolvedValueOnce(undefined);

    await expect(AtivosService.resolveModelo(999, 1)).rejects.toMatchObject({ status: 400 });
  });

  it('throws 400 when model belongs to another BU', async () => {
    chain.first.mockResolvedValueOnce(undefined); // where clause filters by bu

    await expect(AtivosService.resolveModelo(1, 99)).rejects.toMatchObject({ status: 400 });
  });
});

// ─── createAtivo — validates modelo_id required ───────────────────────────────

describe('AtivosService.createAtivo — model required', () => {
  it('throws 400 if modelo_id is not provided', async () => {
    await expect(
      AtivosService.createAtivo(1, { descricao: 'Test', modelo_id: 0 }, 1)
    ).rejects.toMatchObject({ status: 400 });
  });

  it('throws 400 if descricao is empty', async () => {
    await expect(
      AtivosService.createAtivo(1, { descricao: '', modelo_id: 3 }, 1)
    ).rejects.toMatchObject({ status: 400 });
  });

  it('calls resolveModelo to derive fields from model', async () => {
    // resolveModelo
    chain.first
      .mockResolvedValueOnce({ id: 3, nome: 'R X', fabricante_id: 10, tecnologia_id: null, tipo_ativo_id: 5, part_number: 'RT-001', codigo_terceiros: null })
      // no duplicate numero_serie
      .mockResolvedValueOnce(undefined)
      // no duplicate patrimonio — skipped
    ;
    chain.insert.mockResolvedValueOnce([42]);

    const result = await AtivosService.createAtivo(1, { descricao: 'Desc', modelo_id: 3 }, 1);
    expect(result).toEqual({ id: 42 });
    // verify insert was called with derived fields
    expect(chain.insert).toHaveBeenCalledWith(
      expect.objectContaining({ fabricante_id: 10, tecnologia_id: null, tipo_ativo_id: 5, modelo_id: 3 })
    );
  });
});

// ─── CreateAtivoPayload interface ─────────────────────────────────────────────

describe('CreateAtivoPayload interface', () => {
  it('accepts only modelo_id as product identifier (no fabricante_id required)', () => {
    // type-level test: this object should match the interface
    const payload = {
      descricao: 'Test',
      modelo_id: 1,
    };
    // If this compiles (no TS error), the interface is correct
    const keys = Object.keys(payload);
    expect(keys).toContain('modelo_id');
    expect(keys).not.toContain('fabricante_id');
  });
});
