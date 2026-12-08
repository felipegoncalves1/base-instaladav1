/**
 * DashboardService — regra do indicador "Ciclos ativos" (D-15 B, UX-039).
 * Testes sem banco: o knex é substituído por uma cadeia simulada.
 */

const chain: any = {
  where: jest.fn().mockReturnThis(),
  whereNull: jest.fn().mockReturnThis(),
  whereNotNull: jest.fn().mockReturnThis(),
  whereIn: jest.fn().mockReturnThis(),
  whereRaw: jest.fn().mockReturnThis(),
  whereNot: jest.fn().mockReturnThis(),
  select: jest.fn().mockReturnThis(),
  groupBy: jest.fn().mockReturnThis(),
  orderBy: jest.fn().mockReturnThis(),
  leftJoin: jest.fn().mockReturnThis(),
  join: jest.fn().mockReturnThis(),
  limit: jest.fn().mockReturnThis(),
  count: jest.fn().mockReturnThis(),
  first: jest.fn(),
};

jest.mock('../config/db', () => {
  const fn = jest.fn(() => chain);
  (fn as any).raw = jest.fn((sql: string) => sql);
  return fn;
});

import db from '../config/db';
import { DashboardService } from '../services/DashboardService';
import type { OperationalScope } from '../services/OperationalScopeService';

const scope: OperationalScope = {
  userId: 1,
  businessUnitId: 1,
  roleId: 1,
  isGlobalBuAccess: true,
  allowedProjectIds: [],
  permissions: [],
  accessMode: 'GLOBAL_BU',
};

const rawCalls = (): string[] => ((db as any).raw as jest.Mock).mock.calls.map((c: any[]) => String(c[0]));

beforeEach(() => {
  jest.clearAllMocks();
  chain.first.mockReset();
});

describe('DashboardService — Ciclos ativos (D-15 B)', () => {
  it('conta ciclos pelo STATUS ATIVO, não pela situação', async () => {
    chain.first.mockResolvedValue({ count: 0, ciclosAtivos: 1, ciclosEncerrados: 0 });
    await DashboardService.getDashboard(1, scope);

    const sql = rawCalls().find(s => /as ciclosAtivos/.test(s));
    expect(sql).toBeDefined();
    expect(sql).toContain("bic.status = 'ATIVO'");
    expect(sql).not.toContain('bic.situacao');
  });

  it('mantém os indicadores de encerramento e saldo pela situação do ciclo', async () => {
    chain.first.mockResolvedValue({ count: 0 });
    await DashboardService.getDashboard(1, scope);

    const calls = rawCalls();
    expect(calls.find(s => /as ciclosEncerrados/.test(s))).toContain("bic.situacao = 'ENCERRADO'");
    expect(calls.find(s => /as saldoResidualTotal/.test(s))).toContain("bic.situacao = 'ATIVO'");
  });

  it('devolve o valor calculado em kpis.ciclosAtivos', async () => {
    chain.first.mockResolvedValue({ count: 4, ciclosAtivos: '1', ciclosEncerrados: '2' });
    const result = await DashboardService.getDashboard(1, scope);
    expect(result.kpis.ciclosAtivos).toBe(1);
    expect(result.kpis.ciclosEncerrados).toBe(2);
  });
});
