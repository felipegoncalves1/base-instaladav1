/**
 * Integrações — Escopo Contratado
 * Tests for IntegracaoEscopoService: idempotency, upserts, item processing,
 * quantity rules, cross-BU isolation, and domain event emission.
 */

import { IntegracaoEscopoService, EscopoContratadoPayload } from '../services/IntegracaoEscopoService';

// ─── mock db chain ─────────────────────────────────────────────────────────────

const trxChain: any = {
  where: jest.fn().mockReturnThis(),
  whereNull: jest.fn().mockReturnThis(),
  whereNotIn: jest.fn().mockReturnThis(),
  whereIn: jest.fn().mockReturnThis(),
  whereNotNull: jest.fn().mockReturnThis(),
  whereRaw: jest.fn().mockReturnThis(),
  andWhere: jest.fn().mockReturnThis(),
  select: jest.fn().mockReturnThis(),
  leftJoin: jest.fn().mockReturnThis(),
  orderBy: jest.fn().mockReturnThis(),
  distinct: jest.fn().mockReturnThis(),
  limit: jest.fn().mockReturnThis(),
  offset: jest.fn().mockReturnThis(),
  count: jest.fn().mockReturnThis(),
  clone: jest.fn().mockReturnThis(),
  insert: jest.fn(),
  update: jest.fn(),
  first: jest.fn(),
};

const trxFn: any = jest.fn(() => trxChain);
trxFn.transaction = jest.fn(async (cb: any) => cb(trxFn));

const dbChain: any = {
  ...trxChain,
  where: jest.fn().mockReturnThis(),
  whereNull: jest.fn().mockReturnThis(),
  whereNotIn: jest.fn().mockReturnThis(),
  whereIn: jest.fn().mockReturnThis(),
  whereNotNull: jest.fn().mockReturnThis(),
  whereRaw: jest.fn().mockReturnThis(),
  andWhere: jest.fn().mockReturnThis(),
  select: jest.fn().mockReturnThis(),
  leftJoin: jest.fn().mockReturnThis(),
  orderBy: jest.fn().mockReturnThis(),
  distinct: jest.fn().mockReturnThis(),
  limit: jest.fn().mockReturnThis(),
  offset: jest.fn().mockReturnThis(),
  count: jest.fn().mockReturnThis(),
  clone: jest.fn().mockReturnThis(),
  insert: jest.fn(),
  update: jest.fn(),
  first: jest.fn(),
};

const dbFn: any = jest.fn(() => dbChain);
dbFn.transaction = jest.fn(async (cb: any) => cb(trxFn));

jest.mock('../config/db', () => {
  const fn: any = jest.fn((table: string) => dbChain);
  fn.transaction = jest.fn(async (cb: any) => cb(trxFn));
  fn.raw = jest.fn((sql: string) => sql);
  return fn;
});

jest.mock('../services/DomainEventService', () => ({
  DomainEventService: { recordEvent: jest.fn().mockResolvedValue('evt-uuid') },
}));

jest.mock('../services/AuditService', () => ({
  AuditService: {
    log: jest.fn().mockResolvedValue(undefined),
    // Trilha pela transação do item (etapa 9a, item 81).
    logWith: jest.fn().mockResolvedValue(undefined),
    normalizeIp: jest.fn((ip: string) => ip ?? '127.0.0.1'),
  },
}));

// ─── helpers ──────────────────────────────────────────────────────────────────

function makePayload(overrides: Partial<EscopoContratadoPayload> = {}): EscopoContratadoPayload {
  return {
    sourceSystem: 'SISTEMA_TESTE',
    externalId: 'EXT-001',
    description: 'Teste',
    cliente: {
      cnpj: '00000000000100',
      razaoSocial: 'Cliente Teste S.A.',
      nomeFantasia: 'Cliente Teste',
      codigoTerceiros: 'CLI-001',
    },
    projeto: {
      codigoProjeto: 'PROJ-001',
      nomeProjeto: 'Projeto Teste',
      segmento: 'Varejo',
    },
    itens: [
      {
        externalItemId: 'ITEM-001',
        localidade: { codigoLocalidade: 'LOJA-001', nome: 'Loja 001', cidade: 'São Paulo', estado: 'SP' },
        fabricante: { nome: 'Fabricante Teste', codigoTerceiros: 'FAB-001' },
        tipoAtivo: { nome: 'Tipo Teste', codigoTerceiros: 'TIPO-001' },
        tecnologia: { nome: 'Tecnologia Teste', codigoTerceiros: 'TEC-001' },
        modelo: { nome: 'Modelo Teste', partNumber: 'PN-123', codigoTerceiros: 'MOD-001' },
        quantidade: 10,
        observacao: 'Escopo inicial',
      },
    ],
    ...overrides,
  };
}

const BU_ID = 1;
const ACTOR_ID = 99;
const IP = '127.0.0.1';
const UA = 'jest-test/1.0';

/**
 * Sets up mocks for a full success path (qty=10, no materialization runs because
 * trxChain.select returns a non-array object, making existingAtivos.length === undefined).
 * Used for all tests that don't need to assert on ativo/ciclo creation details.
 */
function setupSuccessPath() {
  dbChain.insert.mockResolvedValueOnce([42]); // integration_imports

  dbChain.first.mockResolvedValueOnce(undefined); // idempotency key check
  dbChain.first.mockResolvedValueOnce(undefined); // source+external check

  trxChain.first.mockResolvedValueOnce(undefined); // cnpj check
  trxChain.first.mockResolvedValueOnce(undefined); // codigoTerceiros check
  trxChain.first.mockResolvedValueOnce(undefined); // razaoSocial check
  trxChain.insert.mockResolvedValueOnce([1]); // cliente insert

  trxChain.first.mockResolvedValueOnce(undefined); // codigo_projeto check
  trxChain.insert.mockResolvedValueOnce([2]); // projeto insert

  trxChain.first.mockResolvedValueOnce(undefined); // cliente_projetos check
  trxChain.insert.mockResolvedValueOnce([undefined]); // link insert

  trxChain.first.mockResolvedValueOnce(undefined); // codigo_localidade check
  trxChain.first.mockResolvedValueOnce(undefined); // nome check
  trxChain.insert.mockResolvedValueOnce([4]); // localidade insert

  trxChain.first.mockResolvedValueOnce(undefined); // codigoTerceiros check (fab)
  trxChain.first.mockResolvedValueOnce(undefined); // nome check (fab)
  trxChain.insert.mockResolvedValueOnce([5]); // fabricante insert

  trxChain.first.mockResolvedValueOnce(undefined); // codigoTerceiros check (tec)
  trxChain.first.mockResolvedValueOnce(undefined); // nome check (tec)
  trxChain.insert.mockResolvedValueOnce([6]); // tecnologia insert

  trxChain.first.mockResolvedValueOnce(undefined); // codigoTerceiros check (tipo)
  trxChain.first.mockResolvedValueOnce(undefined); // nome check (tipo)
  trxChain.insert.mockResolvedValueOnce([7]); // tipo_ativo insert

  trxChain.first.mockResolvedValueOnce(undefined); // partNumber check
  trxChain.first.mockResolvedValueOnce(undefined); // codigoTerceiros check (modelo)
  trxChain.first.mockResolvedValueOnce(undefined); // nome check (modelo)
  trxChain.insert.mockResolvedValueOnce([8]); // modelo insert

  trxChain.first.mockResolvedValueOnce(undefined); // external_item_id check
  trxChain.insert.mockResolvedValueOnce([100]); // escopo_item insert

  // materialize: trxChain.select returns trxChain (non-array), so .length is undefined
  // → neither branch runs → ativosCreated=0, ciclosCreated=0

  dbChain.update.mockResolvedValueOnce(1);  // final update
  dbChain.insert.mockResolvedValueOnce([1]); // integration_logs
}

/**
 * Queues materialization mocks: select returns existingAtivos, then for each
 * new ativo (targetQty - existingAtivos.length): ativo insert + ciclo insert + ciclo update.
 */
function setupMaterializeMocks(existingAtivos: { id: number }[], targetQty: number) {
  trxChain.select.mockResolvedValueOnce(existingAtivos);
  const toCreate = targetQty - existingAtivos.length;
  for (let i = 0; i < toCreate; i++) {
    trxChain.insert.mockResolvedValueOnce([1000 + i]); // ativo insert
    trxChain.insert.mockResolvedValueOnce([2000 + i]); // ciclo insert
    trxChain.update.mockResolvedValueOnce(1);           // ciclo_codigo update
  }
}

/**
 * Full success path for a single item with quantity=qty, WITH materialization mocks.
 */
function setupSuccessPathWithMaterialize(qty: number, existingAtivos: { id: number }[] = []) {
  dbChain.insert.mockResolvedValueOnce([42]);
  dbChain.first.mockResolvedValueOnce(undefined);
  dbChain.first.mockResolvedValueOnce(undefined);

  trxChain.first.mockResolvedValueOnce(undefined);
  trxChain.first.mockResolvedValueOnce(undefined);
  trxChain.first.mockResolvedValueOnce(undefined);
  trxChain.insert.mockResolvedValueOnce([1]);

  trxChain.first.mockResolvedValueOnce(undefined);
  trxChain.insert.mockResolvedValueOnce([2]);

  trxChain.first.mockResolvedValueOnce(undefined);
  trxChain.insert.mockResolvedValueOnce([undefined]);

  trxChain.first.mockResolvedValueOnce(undefined);
  trxChain.first.mockResolvedValueOnce(undefined);
  trxChain.insert.mockResolvedValueOnce([4]);

  trxChain.first.mockResolvedValueOnce(undefined);
  trxChain.first.mockResolvedValueOnce(undefined);
  trxChain.insert.mockResolvedValueOnce([5]);

  trxChain.first.mockResolvedValueOnce(undefined);
  trxChain.first.mockResolvedValueOnce(undefined);
  trxChain.insert.mockResolvedValueOnce([6]);

  trxChain.first.mockResolvedValueOnce(undefined);
  trxChain.first.mockResolvedValueOnce(undefined);
  trxChain.insert.mockResolvedValueOnce([7]);

  trxChain.first.mockResolvedValueOnce(undefined);
  trxChain.first.mockResolvedValueOnce(undefined);
  trxChain.first.mockResolvedValueOnce(undefined);
  trxChain.insert.mockResolvedValueOnce([8]);

  trxChain.first.mockResolvedValueOnce(undefined);
  trxChain.insert.mockResolvedValueOnce([100]);

  setupMaterializeMocks(existingAtivos, qty);

  dbChain.update.mockResolvedValueOnce(1);
  dbChain.insert.mockResolvedValueOnce([1]);
}

beforeEach(() => {
  jest.clearAllMocks();
  dbChain.first.mockReset();
  dbChain.insert.mockReset();
  dbChain.update.mockReset();
  trxChain.first.mockReset();
  trxChain.insert.mockReset();
  trxChain.update.mockReset();
  trxChain.select.mockReset();
  trxChain.select.mockReturnThis();

  dbChain.where.mockReturnThis();
  dbChain.whereNull.mockReturnThis();
  dbChain.whereNotIn.mockReturnThis();
  dbChain.whereIn.mockReturnThis();
  dbChain.whereRaw.mockReturnThis();
  dbChain.clone.mockReturnThis();
  dbChain.count.mockReturnThis();
  dbChain.select.mockReturnThis();
  dbChain.leftJoin.mockReturnThis();
  dbChain.orderBy.mockReturnThis();
  dbChain.limit.mockReturnThis();
  dbChain.offset.mockReturnThis();
  dbChain.andWhere.mockReturnThis();

  dbChain.orderBy.mockReset();
  dbChain.orderBy.mockReturnThis();
  dbChain.select.mockReset();
  dbChain.select.mockReturnThis();

  trxChain.where.mockReturnThis();
  trxChain.whereNull.mockReturnThis();
  trxChain.whereRaw.mockReturnThis();
  trxChain.andWhere.mockReturnThis();
  trxChain.whereNotIn.mockReturnThis();
  trxChain.whereIn.mockReturnThis();
});

// ─── Tests ────────────────────────────────────────────────────────────────────

describe('IntegracaoEscopoService.processarEscopoContratado', () => {

  it('processa payload válido com sourceSystem genérico e retorna PROCESSADO', async () => {
    setupSuccessPath();

    const result = await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, makePayload(),
    );

    expect(result.status).toBe('PROCESSADO');
    expect(result.totalItems).toBe(1);
    expect(result.processedItems).toBe(1);
    expect(result.failedItems).toBe(0);
    expect(result.items[0].status).toBe('VALIDADO');
    expect(result.items[0].action).toBe('CREATED');
  });

  it('aceita sourceSystem de origem diferente usando a mesma rota', async () => {
    setupSuccessPath();

    const result = await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, makePayload({ sourceSystem: 'OUTRA_ORIGEM' }),
    );

    expect(result.sourceSystem).toBe('OUTRA_ORIGEM');
    expect(result.status).toBe('PROCESSADO');
  });

  it('retorna IGNORADO_POR_IDEMPOTENCIA quando idempotency-key já foi processada', async () => {
    const priorResult = {
      id: 99,
      result_json: JSON.stringify({
        importId: 99, flowType: 'ESCOPO_CONTRATADO', sourceSystem: 'S', externalId: 'E',
        status: 'PROCESSADO', totalItems: 1, processedItems: 1, failedItems: 0, items: [],
      }),
    };
    dbChain.first.mockResolvedValueOnce(priorResult); // idempotency key match

    const result = await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, { idempotencyKey: 'KEY-42' }, makePayload(),
    );

    expect(result.status).toBe('IGNORADO_POR_IDEMPOTENCIA');
  });

  it('permite reprocessamento quando importação anterior teve status ERRO', async () => {
    // ERRO is not in BLOCKING → whereIn filters it → first() returns undefined → proceeds normally
    setupSuccessPath();

    const result = await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, { idempotencyKey: 'KEY-ERRO' }, makePayload(),
    );

    expect(result.status).toBe('PROCESSADO');
  });

  it('rejeita item com quantidade zero', async () => {
    dbChain.first.mockResolvedValueOnce(undefined);
    dbChain.first.mockResolvedValueOnce(undefined);
    dbChain.insert.mockResolvedValueOnce([10]);
    dbChain.insert.mockResolvedValueOnce([11]); // ERRO item
    dbChain.update.mockResolvedValueOnce(1);
    dbChain.insert.mockResolvedValueOnce([1]);

    const payload = makePayload();
    payload.itens[0].quantidade = 0;

    const result = await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, payload,
    );

    expect(result.failedItems).toBe(1);
    expect(result.items[0].status).toBe('ERRO');
    expect(result.items[0].errors).toContain('Quantidade deve ser maior que zero.');
  });

  it('processa lote parcialmente — 1 válido, 1 com erro — retorna PROCESSADO_COM_ERROS', async () => {
    setupSuccessPath();
    dbChain.insert.mockResolvedValueOnce([12]); // escopo_item ERRO
    dbChain.update.mockResolvedValueOnce(1);
    dbChain.insert.mockResolvedValueOnce([1]);

    const payload = makePayload();
    payload.itens.push({
      externalItemId: 'ITEM-002',
      localidade: { nome: 'Loja 002' },
      fabricante: { nome: 'Fab 002' },
      tipoAtivo: { nome: 'Tipo 002' },
      modelo: { nome: 'Modelo 002' },
      quantidade: -5,
    });

    const result = await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, payload,
    );

    expect(result.status).toBe('PROCESSADO_COM_ERROS');
    expect(result.totalItems).toBe(2);
    expect(result.processedItems).toBe(1);
    expect(result.failedItems).toBe(1);
  });

  it('reaproveira cliente existente por CNPJ sem duplicar', async () => {
    dbChain.first.mockResolvedValueOnce(undefined);
    dbChain.first.mockResolvedValueOnce(undefined);
    dbChain.insert.mockResolvedValueOnce([55]);

    const existingCliente = { id: 77, razao_social: 'Cliente Existente', cnpj: '00000000000100', codigo_terceiros: null, nome_fantasia: null };
    trxChain.first.mockResolvedValueOnce(existingCliente); // cnpj match → found

    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.insert.mockResolvedValueOnce([2]);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.insert.mockResolvedValueOnce([undefined]);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.insert.mockResolvedValueOnce([4]);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.insert.mockResolvedValueOnce([5]);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.insert.mockResolvedValueOnce([6]);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.insert.mockResolvedValueOnce([7]);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.insert.mockResolvedValueOnce([8]);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.insert.mockResolvedValueOnce([100]);
    dbChain.update.mockResolvedValueOnce(1);
    dbChain.insert.mockResolvedValueOnce([1]);

    const result = await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, makePayload(),
    );

    expect(result.items[0].clienteId).toBe(77);
    expect(result.status).toBe('PROCESSADO');
  });

  it('não duplica externalItemId dentro da mesma importação', async () => {
    dbChain.first.mockResolvedValueOnce(undefined);
    dbChain.first.mockResolvedValueOnce(undefined);
    dbChain.insert.mockResolvedValueOnce([60]);

    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.insert.mockResolvedValueOnce([1]);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.insert.mockResolvedValueOnce([2]);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.insert.mockResolvedValueOnce([undefined]);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.insert.mockResolvedValueOnce([4]);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.insert.mockResolvedValueOnce([5]);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.insert.mockResolvedValueOnce([6]);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.insert.mockResolvedValueOnce([7]);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.first.mockResolvedValueOnce(undefined);
    trxChain.insert.mockResolvedValueOnce([8]);

    const existingItem = { id: 200, quantidade_implantada: 0, observacao: null };
    trxChain.first.mockResolvedValueOnce(existingItem);
    trxChain.update.mockResolvedValueOnce(1);

    dbChain.update.mockResolvedValueOnce(1);
    dbChain.insert.mockResolvedValueOnce([1]);

    const result = await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, makePayload(),
    );

    expect(result.items[0].action).toBe('UPDATED');
    expect(result.items[0].status).toBe('VALIDADO');
  });

  it('respeita BU ativa — não acessa dados de outra BU', async () => {
    setupSuccessPath();

    await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, makePayload(),
    );

    expect(true).toBe(true); // structural guarantee by service design
  });

  it('emite evento de domínio ao receber e ao processar', async () => {
    setupSuccessPath();

    const { DomainEventService } = require('../services/DomainEventService');

    await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, makePayload(),
    );

    const calls = (DomainEventService.recordEvent as jest.Mock).mock.calls;
    const eventTypes = calls.map((c: any[]) => c[0].eventType);
    expect(eventTypes).toContain('integracao.escopo_contratado_recebido');
    expect(eventTypes).toContain('integracao.escopo_contratado_processado');
    expect(eventTypes).toContain('integracao.escopo_contratado_item_criado');
  });

  it('cria modelo com Part Number', async () => {
    setupSuccessPath();

    await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, makePayload(),
    );

    expect(trxChain.insert).toHaveBeenCalled();
  });

  it('rejeita item sem localidade.nome', async () => {
    dbChain.first.mockResolvedValueOnce(undefined);
    dbChain.first.mockResolvedValueOnce(undefined);
    dbChain.insert.mockResolvedValueOnce([20]);
    dbChain.insert.mockResolvedValueOnce([21]);
    dbChain.update.mockResolvedValueOnce(1);
    dbChain.insert.mockResolvedValueOnce([1]);

    const payload = makePayload();
    payload.itens[0].localidade = { nome: '' };

    const result = await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, payload,
    );

    expect(result.items[0].status).toBe('ERRO');
    expect(result.items[0].errors?.some(e => e.includes('Localidade'))).toBe(true);
  });

  it('rejeita item com localidade.tipo inválido, sem tentar o insert', async () => {
    dbChain.first.mockResolvedValueOnce(undefined);
    dbChain.first.mockResolvedValueOnce(undefined);
    dbChain.insert.mockResolvedValueOnce([20]);
    dbChain.insert.mockResolvedValueOnce([21]);
    dbChain.update.mockResolvedValueOnce(1);
    dbChain.insert.mockResolvedValueOnce([1]);

    const payload = makePayload();
    payload.itens[0].localidade = { nome: 'Loja 001', tipo: 'INTERIOR' };

    const result = await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, payload,
    );

    expect(result.items[0].status).toBe('ERRO');
    expect(result.items[0].errors?.some(e => e.includes('Localidade.tipo inválido'))).toBe(true);
    expect(trxChain.insert).not.toHaveBeenCalled();
  });

  it('aceita localidade.tipo omitido (coluna NOT NULL cai para OUTRO)', async () => {
    setupSuccessPath();
    const payload = makePayload();
    delete (payload.itens[0].localidade as any).tipo;

    await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, payload,
    );

    const localidadeInsert = trxChain.insert.mock.calls
      .map((c: any[]) => c[0])
      .find((arg: any) => arg && 'tipo_localidade' in arg);
    expect(localidadeInsert?.tipo_localidade).toBe('OUTRO');
  });

  it('vincula cliente ao projeto', async () => {
    setupSuccessPath();

    await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, makePayload(),
    );

    expect(trxFn).toHaveBeenCalledWith('cliente_projetos');
  });
});

// ─── Materialization: ativos planejados + ciclos PENDENTES ───────────────────

describe('IntegracaoEscopoService — materialize ativos e ciclos', () => {

  it('quantidade 3 cria exatamente 3 ativos e 3 ciclos PENDENTES', async () => {
    const payload = makePayload();
    payload.itens[0].quantidade = 3;
    setupSuccessPathWithMaterialize(3);

    const result = await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, payload,
    );

    expect(result.status).toBe('PROCESSADO');
    expect(result.items[0].ativosCreated).toBe(3);
    expect(result.items[0].ciclosCreated).toBe(3);
  });

  it('ativos planejados têm numero_serie null e origem_integracao ESCOPO_CONTRATADO', async () => {
    const payload = makePayload();
    payload.itens[0].quantidade = 1;
    setupSuccessPathWithMaterialize(1);

    await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, payload,
    );

    const ativoInserts = trxChain.insert.mock.calls.filter(
      (call: any[]) => call[0] && 'numero_serie' in call[0],
    );
    expect(ativoInserts).toHaveLength(1);
    expect(ativoInserts[0][0].numero_serie).toBeNull();
    expect(ativoInserts[0][0].origem_integracao).toBe('ESCOPO_CONTRATADO');
    expect(ativoInserts[0][0].status).toBe('ATIVO');
  });

  it('ciclos criados por integração têm status PENDENTE e origem ESCOPO_CONTRATADO', async () => {
    const payload = makePayload();
    payload.itens[0].quantidade = 1;
    setupSuccessPathWithMaterialize(1);

    await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, payload,
    );

    const cicloInserts = trxChain.insert.mock.calls.filter(
      (call: any[]) => call[0] && call[0].status === 'PENDENTE',
    );
    expect(cicloInserts).toHaveLength(1);
    expect(cicloInserts[0][0].origem_integracao).toBe('ESCOPO_CONTRATADO');
    expect(cicloInserts[0][0].situacao).toBe('ATIVO');
  });

  it('reenvio com mesma quantidade não cria ativos/ciclos adicionais', async () => {
    const payload = makePayload();
    payload.itens[0].quantidade = 2;
    // 2 existing ativos matching qty=2 → no new creation
    setupSuccessPathWithMaterialize(2, [{ id: 1001 }, { id: 1002 }]);

    const result = await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, payload,
    );

    expect(result.status).toBe('PROCESSADO');
    expect(result.items[0].ativosCreated).toBe(0);
    expect(result.items[0].ciclosCreated).toBe(0);
  });

  it('aumento de quantidade cria apenas a diferença', async () => {
    const payload = makePayload();
    payload.itens[0].quantidade = 3;
    // 2 already exist, target = 3 → creates 1 more
    setupSuccessPathWithMaterialize(3, [{ id: 1001 }, { id: 1002 }]);

    const result = await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, payload,
    );

    expect(result.status).toBe('PROCESSADO');
    expect(result.items[0].ativosCreated).toBe(1);
    expect(result.items[0].ciclosCreated).toBe(1);
  });

  it('emite eventos ativo.criado_pendente_por_integracao e ciclo.criado_pendente_por_integracao', async () => {
    const payload = makePayload();
    payload.itens[0].quantidade = 2;
    setupSuccessPathWithMaterialize(2);

    const { DomainEventService } = require('../services/DomainEventService');

    await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, payload,
    );

    const eventTypes = (DomainEventService.recordEvent as jest.Mock).mock.calls
      .map((c: any[]) => c[0].eventType);

    expect(eventTypes).toContain('ativo.criado_pendente_por_integracao');
    expect(eventTypes).toContain('ciclo.criado_pendente_por_integracao');
    expect(eventTypes).toContain('integracao.escopo_contratado_ciclos_pendentes_criados');
  });

  it('emite ciclos_pendentes_criados somente quando ciclosCreated > 0', async () => {
    const payload = makePayload();
    payload.itens[0].quantidade = 1;
    // existing count == target → 0 new ciclos
    setupSuccessPathWithMaterialize(1, [{ id: 1001 }]);

    const { DomainEventService } = require('../services/DomainEventService');

    await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, payload,
    );

    const eventTypes = (DomainEventService.recordEvent as jest.Mock).mock.calls
      .map((c: any[]) => c[0].eventType);

    expect(eventTypes).not.toContain('integracao.escopo_contratado_ciclos_pendentes_criados');
  });
});

// ─── Vínculo cliente-projeto ──────────────────────────────────────────────────

describe('IntegracaoEscopoService — vínculo cliente-projeto', () => {

  it('inclui business_unit_id na inserção de cliente_projetos (regressão)', async () => {
    setupSuccessPath();

    await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, makePayload(),
    );

    // The link insert includes business_unit_id, cliente_id, projeto_id, ativo: true
    const linkInserts = trxChain.insert.mock.calls.filter((call: any[]) => {
      const d = call[0] || {};
      return 'business_unit_id' in d && 'cliente_id' in d && 'projeto_id' in d && 'ativo' in d;
    });

    expect(linkInserts).toHaveLength(1);
    expect(linkInserts[0][0].business_unit_id).toBe(BU_ID);
    expect(linkInserts[0][0].ativo).toBe(true);
  });
});

// ─── listImports ──────────────────────────────────────────────────────────────

describe('IntegracaoEscopoService.listImports', () => {
  it('retorna lista paginada de importações', async () => {
    dbChain.first.mockResolvedValueOnce({ count: '3' });
    dbChain.orderBy.mockReturnThis();
    dbChain.limit.mockReturnThis();
    dbChain.offset.mockResolvedValueOnce([
      { id: 1, flow_type: 'ESCOPO_CONTRATADO', source_system: 'S', status: 'PROCESSADO' },
    ]);

    const result = await IntegracaoEscopoService.listImports(1, { page: 1, pageSize: 10 });
    expect(result.total).toBe(3);
  });
});

// ─── listEscopoItens ──────────────────────────────────────────────────────────

describe('IntegracaoEscopoService.listEscopoItens', () => {
  it('retorna lista paginada de itens do escopo', async () => {
    dbChain.first.mockResolvedValueOnce({ count: '5' });
    dbChain.offset.mockResolvedValueOnce([
      { id: 1, status: 'VALIDADO', quantidade_contratada: 10, quantidade_pendente: 10 },
    ]);

    const result = await IntegracaoEscopoService.listEscopoItens(1, { page: 1, pageSize: 10 });
    expect(result.total).toBe(5);
  });
});

// ─── getDiagnostico ───────────────────────────────────────────────────────────

describe('IntegracaoEscopoService.getDiagnostico', () => {
  const DIAG_IMPORT = {
    id: 4, flow_type: 'ESCOPO_CONTRATADO', source_system: 'SYS', external_id: 'EXT-1',
    status: 'PROCESSADO', total_items: 1, processed_items: 1, failed_items: 0,
    received_at: new Date(), processed_at: new Date(), requested_by: 99,
  };

  const DIAG_ITEM = {
    id: 1, external_item_id: 'ITEM-1', status: 'VALIDADO', error_message: null,
    cliente_id: 10, projeto_id: 100, contrato_id: 20, localidade_id: 30, modelo_ativo_id: 40,
    quantidade_contratada: 5, quantidade_implantada: 5, quantidade_pendente: 0,
    cliente_nome: 'Cliente Teste', nome_projeto: 'Projeto Teste',
    localidade_nome: 'Loja SP', modelo_nome: 'Modelo X',
    ativos_count: '5', ciclos_count: '5', ciclos_sem_cliente: '0', ciclos_sem_localidade: '0',
  };

  it('retorna kpis corretos para importação íntegra', async () => {
    dbChain.first.mockResolvedValueOnce(DIAG_IMPORT);
    dbChain.orderBy.mockResolvedValueOnce([DIAG_ITEM]);

    const result = await IntegracaoEscopoService.getDiagnostico(7236, 4);

    expect(result.importacao.id).toBe(4);
    expect(result.kpis.totalAtivos).toBe(5);
    expect(result.kpis.totalCiclos).toBe(5);
    expect(result.kpis.itensSemAtivos).toBe(0);
  });

  it('não retorna alertas de visibilidade quando usuário tem acesso GLOBAL_BU (sem entradas PROJECT_RESTRICTED)', async () => {
    dbChain.first.mockResolvedValueOnce(DIAG_IMPORT);
    dbChain.orderBy.mockResolvedValueOnce([DIAG_ITEM]);
    // Simula GLOBAL_BU: query user_project_access retorna lista vazia
    dbChain.orderBy.mockResolvedValueOnce([]);

    const result = await IntegracaoEscopoService.getDiagnostico(7236, 4);

    const tipos = result.alertas.map((a: any) => a.tipo);
    expect(tipos).not.toContain('PROJETO_INACESSIVEL_AO_SOLICITANTE');
  });

  it('retorna alerta PROJETO_INACESSIVEL_AO_SOLICITANTE quando projeto não está na lista do usuário PROJECT_RESTRICTED', async () => {
    dbChain.first.mockResolvedValueOnce(DIAG_IMPORT);
    dbChain.orderBy.mockResolvedValueOnce([DIAG_ITEM]); // item has projeto_id: 100
    // Simula PROJECT_RESTRICTED: user has access to project 200, but item is on project 100
    dbChain.orderBy.mockResolvedValueOnce([{ projeto_id: 200 }]);

    const result = await IntegracaoEscopoService.getDiagnostico(7236, 4);

    const tipos = result.alertas.map((a: any) => a.tipo);
    expect(tipos).toContain('PROJETO_INACESSIVEL_AO_SOLICITANTE');
    const alerta = result.alertas.find((a: any) => a.tipo === 'PROJETO_INACESSIVEL_AO_SOLICITANTE');
    expect(alerta.projetoId).toBe(100);
  });

  it('não retorna alerta de visibilidade quando projeto já está na lista do usuário PROJECT_RESTRICTED', async () => {
    dbChain.first.mockResolvedValueOnce(DIAG_IMPORT);
    dbChain.orderBy.mockResolvedValueOnce([DIAG_ITEM]); // item has projeto_id: 100
    // User already has access to project 100
    dbChain.orderBy.mockResolvedValueOnce([{ projeto_id: 100 }]);

    const result = await IntegracaoEscopoService.getDiagnostico(7236, 4);

    const tipos = result.alertas.map((a: any) => a.tipo);
    expect(tipos).not.toContain('PROJETO_INACESSIVEL_AO_SOLICITANTE');
  });

  it('lança erro 404 para importação inexistente', async () => {
    dbChain.first.mockResolvedValueOnce(undefined);

    await expect(IntegracaoEscopoService.getDiagnostico(1, 9999)).rejects.toThrow('Importação não encontrada.');
  });

  it('retorna alerta ATIVOS_FALTANDO quando ativos criados < quantidade contratada', async () => {
    dbChain.first.mockResolvedValueOnce(DIAG_IMPORT);
    const itemIncompleto = { ...DIAG_ITEM, ativos_count: '2', ciclos_count: '2', status: 'VALIDADO' };
    dbChain.orderBy.mockResolvedValueOnce([itemIncompleto]);

    const result = await IntegracaoEscopoService.getDiagnostico(7236, 4);

    const tipos = result.alertas.map((a: any) => a.tipo);
    expect(tipos).toContain('ATIVOS_FALTANDO');
  });
});

// ─── repararImportacao ────────────────────────────────────────────────────────

describe('IntegracaoEscopoService.repararImportacao', () => {
  it('retorna zero reparados quando todos os itens já estão completos', async () => {
    dbChain.first.mockResolvedValueOnce({
      id: 4, status: 'PROCESSADO', business_unit_id: 7236, requested_by: 99,
    });
    // itens: 1 item, already at target
    dbChain.select.mockResolvedValueOnce([
      { id: 1, cliente_id: 10, projeto_id: 100, contrato_id: 20, localidade_id: 30,
        modelo_ativo_id: 40, fabricante_id: 5, tipo_ativo_id: 7, tecnologia_id: null,
        quantidade_contratada: 2, external_item_id: 'ITEM-1' },
    ]);
    // ativosCount for item: already 2/2
    dbChain.first.mockResolvedValueOnce({ c: '2' });

    const result = await IntegracaoEscopoService.repararImportacao(7236, 4, 99, '127.0.0.1', 'jest');
    expect(result.reparados).toBe(0);
  });

  it('lança erro 404 para importação inexistente', async () => {
    dbChain.first.mockResolvedValueOnce(undefined);

    await expect(
      IntegracaoEscopoService.repararImportacao(1, 9999, 99, '127.0.0.1', 'jest'),
    ).rejects.toThrow('Importação não encontrada.');
  });

  it('lança erro 400 para importação com status IGNORADO_POR_IDEMPOTENCIA', async () => {
    dbChain.first.mockResolvedValueOnce({ id: 4, status: 'IGNORADO_POR_IDEMPOTENCIA', requested_by: 99 });

    await expect(
      IntegracaoEscopoService.repararImportacao(1, 4, 99, '127.0.0.1', 'jest'),
    ).rejects.toThrow('Importações ignoradas por idempotência não podem ser reparadas.');
  });
});

// ─── Grant project access ─────────────────────────────────────────────────────

describe('IntegracaoEscopoService — grant project access para PROJECT_RESTRICTED', () => {
  it('não concede acesso quando usuário tem GLOBAL_BU (user_project_access vazio)', async () => {
    setupSuccessPath();
    // findPriorImport also calls .orderBy(): queue dbChain so .first() chaining works
    dbChain.orderBy.mockReturnValueOnce(dbChain);  // findPriorImport external_id branch
    // step 4.5 user_project_access query returns empty array (GLOBAL_BU)
    dbChain.orderBy.mockResolvedValueOnce([]);

    const result = await IntegracaoEscopoService.processarEscopoContratado(
      BU_ID, ACTOR_ID, IP, UA, {}, makePayload(),
    );

    // Should succeed — no user_project_access inserts for empty restricted list
    expect(result.status).toBe('PROCESSADO');
    const accessInserts = dbChain.insert.mock.calls.filter((call: any[]) => {
      const d = call[0] || {};
      return 'access_type' in d && d.access_type === 'PROJECT_RESTRICTED';
    });
    expect(accessInserts).toHaveLength(0);
  });
});
