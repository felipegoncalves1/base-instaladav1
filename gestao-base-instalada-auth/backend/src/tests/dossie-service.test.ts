/**
 * DossieService — indicadores do resumo (D-15).
 * "Ciclos ativos" conta só o STATUS ATIVO; "ciclo atual" continua sendo o
 * ciclo não encerrado (situação ATIVO, qualquer status).
 */

import { DossieService } from '../services/DossieService';

// ─── mock db chain ────────────────────────────────────────────────────────────
// Cada `await` sobre a cadeia consome o próximo resultado de `awaitQueue`;
// `.first()` consome `firstQueue`.

const awaitQueue: any[] = [];
const firstQueue: any[] = [];
const rawCalls: string[] = [];

const chain: any = {};
for (const m of ['where', 'whereNull', 'whereIn', 'whereRaw', 'select', 'leftJoin', 'join', 'orderBy', 'limit']) {
  chain[m] = jest.fn(() => chain);
}
chain.first = jest.fn(() => Promise.resolve(firstQueue.shift()));
chain.then = (resolve: (v: any) => any, reject?: (e: any) => any) =>
  Promise.resolve(awaitQueue.shift()).then(resolve, reject);

jest.mock('../config/db', () => {
  const fn: any = jest.fn(() => chain);
  fn.raw = jest.fn((sql: string) => { rawCalls.push(sql); return sql; });
  return fn;
});

jest.mock('../services/AttachmentsService', () => ({
  AttachmentsService: { countByEntity: jest.fn().mockResolvedValue({}) },
}));

const GLOBAL_SCOPE: any = { isGlobalBuAccess: true, allowedProjectIds: [] };

beforeEach(() => {
  awaitQueue.length = 0;
  firstQueue.length = 0;
  rawCalls.length = 0;
});

describe('DossieService.getContratoDossie — ciclos ativos (D-15)', () => {
  it('conta ciclos ativos pelo status ATIVO, não pela situação', async () => {
    firstQueue.push({ id: 30, numero_contrato: 'CTR-1', projeto_id: 20, data_fim: null });
    awaitQueue.push(
      [],                                                         // ciclos vinculados
      [{ total_ciclos: 5, ciclos_ativos: 2, em_implantacao: 1, em_devolucao: 0, devolvidos: 1, clientes: 1, localidades: 1 }],
      [],                                                         // eventos
      [],                                                         // auditoria
    );

    const result = await DossieService.getContratoDossie(30, 1, GLOBAL_SCOPE);

    const ativosSql = rawCalls.find(sql => /AS ciclos_ativos/.test(sql)) ?? '';
    expect(ativosSql).toMatch(/bic\.status\s*=\s*'ATIVO'/);
    expect(ativosSql).not.toMatch(/situacao/);
    expect(result.summary.ciclosAtivos).toBe(2);
    expect(result.summary.totalCiclos).toBe(5);
  });
});

describe('DossieService.getAtivoDossie — resumo', () => {
  const ciclos = [
    { id: 3, status: 'PENDENTE',  situacao: 'ATIVO',     cliente_id: null, projeto_id: null, contrato_id: null, localidade_id: null, cliente_nome: 'Cliente Atual' },
    { id: 2, status: 'ATIVO',     situacao: 'ENCERRADO', cliente_id: null, projeto_id: null, contrato_id: null, localidade_id: null },
    { id: 1, status: 'DEVOLVIDO', situacao: 'ENCERRADO', cliente_id: null, projeto_id: null, contrato_id: null, localidade_id: null },
  ];

  function arrange() {
    firstQueue.push(
      { id: 42, descricao: 'Notebook', status: 'ATIVO' },          // ativo
      { ultima_movimentacao: '2026-05-01T10:00:00Z' },            // stats
    );
    awaitQueue.push(ciclos, [], []);                              // ciclos, eventos, auditoria
  }

  it('ciclosAtivos conta só o status ATIVO', async () => {
    arrange();
    const result = await DossieService.getAtivoDossie(42, 1, GLOBAL_SCOPE);
    expect(result.summary.ciclosAtivos).toBe(1);
    expect(result.summary.totalCiclos).toBe(3);
  });

  it('ciclo atual continua sendo o ciclo com situação ATIVO (qualquer status)', async () => {
    arrange();
    const result = await DossieService.getAtivoDossie(42, 1, GLOBAL_SCOPE);
    expect(result.cicloAtual.id).toBe(3);
    expect(result.summary.statusOperacionalAtual).toBe('PENDENTE');
    expect(result.summary.clienteAtual).toBe('Cliente Atual');
  });

  it('seleciona status operacional e motivo do monitoramento dos ciclos', async () => {
    arrange();
    await DossieService.getAtivoDossie(42, 1, GLOBAL_SCOPE);
    const selected = chain.select.mock.calls.flat();
    expect(selected).toContain('bic.status_operacional');
    expect(selected).toContain('bic.motivo_monitoramento');
  });
});
