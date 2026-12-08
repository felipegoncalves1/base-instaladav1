/**
 * BaseInstaladaService — regras sem banco (db mockado):
 * D-14 (motivo de monitoramento "USB" e mensagem legível) e
 * D-15 ("Ciclos ativos" da visão do projeto conta pelo status).
 */

import db from '../config/db';
import { BaseInstaladaService } from '../services/BaseInstaladaService';

const chain: any = {
  where: jest.fn().mockReturnThis(),
  whereNull: jest.fn().mockReturnThis(),
  whereIn: jest.fn().mockReturnThis(),
  select: jest.fn().mockReturnThis(),
  leftJoin: jest.fn().mockReturnThis(),
  count: jest.fn().mockReturnThis(),
  first: jest.fn(),
};

jest.mock('../config/db', () => {
  const fn = jest.fn(() => chain);
  (fn as any).raw = jest.fn((sql: string) => sql);
  return fn;
});

jest.mock('../services/AuditService', () => ({
  AuditService: { log: jest.fn().mockResolvedValue(undefined) },
}));

const scope = { isGlobalBuAccess: true, allowedProjectIds: [], accessMode: 'GLOBAL_BU' } as any;

beforeEach(() => {
  chain.first.mockReset();
  jest.clearAllMocks();
});

describe('BaseInstaladaService.createCiclo — motivo de monitoramento (D-14)', () => {
  it('exige o motivo quando o monitoramento é "Não", com mensagem sem código', async () => {
    await expect(
      BaseInstaladaService.createCiclo(1, { ativo_id: 10, monitoramento: 'NAO' } as any, scope, 1),
    ).rejects.toMatchObject({ status: 400, message: 'Informe o motivo quando o monitoramento for “Não”.' });
    expect(chain.first).not.toHaveBeenCalled();
  });

  it('rejeita o valor legado "UBS"', async () => {
    await expect(
      BaseInstaladaService.createCiclo(1, { ativo_id: 10, monitoramento: 'NAO', motivo_monitoramento: 'UBS' } as any, scope, 1),
    ).rejects.toMatchObject({ status: 400, message: 'Motivo de monitoramento inválido. Use: USB, REDE, NAO_COMUNICAVEL, OUTRO.' });
  });

  it('aceita "USB" e segue para a validação do ativo', async () => {
    chain.first.mockResolvedValueOnce(undefined); // ativo inexistente
    await expect(
      BaseInstaladaService.createCiclo(1, { ativo_id: 10, monitoramento: 'NAO', motivo_monitoramento: 'USB' } as any, scope, 1),
    ).rejects.toMatchObject({ message: 'Ativo não encontrado ou não pertence à Business Unit ativa.' });
    expect(db).toHaveBeenCalledWith('ativos');
  });
});

describe('BaseInstaladaService.getProjectOverview — Ciclos ativos (D-15)', () => {
  it('conta "Ciclos ativos" pelo status Ativo, não pela situação', async () => {
    chain.first
      .mockResolvedValueOnce({ id: 5, codigo_projeto: 'P-5', nome_projeto: 'Projeto 5', status: 'ATIVO', business_unit_id: 1 })
      .mockResolvedValueOnce({
        total_ativos: 3, total_ciclos: 6, ciclos_ativos: 2, pendentes: 1, em_implantacao: 1,
        em_devolucao: 0, devolvidos: 1, sem_monitoramento: 0,
      })
      .mockResolvedValueOnce({ cnt: 1 })
      .mockResolvedValueOnce({ cnt: 2 });

    const result = await BaseInstaladaService.getProjectOverview(5, 1, scope);

    expect(result.summary).toMatchObject({ ciclosAtivos: 2, pendentes: 1, clientes: 1, contratos: 2 });
    const rawSql = (db.raw as unknown as jest.Mock).mock.calls.map(call => String(call[0]));
    const ciclosAtivosSql = rawSql.find(sql => sql.includes('AS ciclos_ativos'));
    expect(ciclosAtivosSql).toMatch(/c\.status = 'ATIVO'/);
    expect(ciclosAtivosSql).not.toMatch(/situacao/);
  });

  it('projeto de outra BU devolve 404', async () => {
    chain.first.mockResolvedValueOnce(undefined);
    await expect(BaseInstaladaService.getProjectOverview(99, 1, scope)).rejects.toMatchObject({ status: 404 });
  });
});
