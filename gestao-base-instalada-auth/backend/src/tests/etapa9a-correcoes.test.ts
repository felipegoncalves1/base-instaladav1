/**
 * Correções no Node apontadas na etapa 9a da migração para .NET (integração de escopo
 * contratado, sincronização do login AD e limite geral de requisições — itens 81 a 92
 * de backend-dotnet/docs/portabilidade.md; o 85 só foi relatado). Sem banco: o knex é
 * uma cadeia simulada que registra as chamadas, diz se vieram de uma transação e só
 * "grava" as escritas da transação quando ela confirma (desfeita, somem).
 */

type Op = 'first' | 'update' | 'insert' | 'del' | 'list';
interface MockCall { table: string; op: Op; payload?: any; chain: any[][]; trx: number | null }

const mockCalls: MockCall[] = [];
const mockCommitted: MockCall[] = [];
let mockHandler: (call: MockCall) => unknown = () => undefined;
let mockTrxSeq = 0;

jest.mock('../config/db', () => {
  const CHAINABLE = [
    'where', 'andWhere', 'andWhereNot', 'whereNot', 'whereIn', 'whereNotIn', 'whereNull', 'whereNotNull',
    'whereRaw', 'whereExists', 'whereNotExists', 'orWhere', 'orWhereNull', 'orderBy', 'select', 'limit',
    'offset', 'leftJoin', 'join', 'count', 'distinct', 'from',
  ];
  // Callback de grupo/subconsulta (where(fn), whereIn(col, fn), whereNotExists(fn)) roda
  // num construtor próprio; o que ele chamou fica registrado em { nested: [...] }.
  const makeBuilder = (calls: any[][]): any => {
    const builder: any = { calls };
    for (const name of CHAINABLE) {
      builder[name] = (...args: unknown[]) => {
        const recorded = args.map((arg) => {
          if (typeof arg !== 'function') return arg;
          const sub = makeBuilder([]);
          (arg as (this: unknown, b: unknown) => void).call(sub, sub);
          return { nested: sub.calls };
        });
        calls.push([name, ...recorded]);
        return builder;
      };
    }
    return builder;
  };
  const make = (table: string, state: { id: number; pending: any[] } | null) => {
    const chain = makeBuilder([]);
    chain.clone = () => chain;
    const run = (op: Op, payload?: unknown) => {
      const call = { table, op, payload, chain: chain.calls, trx: state ? state.id : null };
      mockCalls.push(call);
      try {
        const result = mockHandler(call);
        if (op !== 'first' && op !== 'list') (state ? state.pending : mockCommitted).push(call);
        return Promise.resolve(result);
      } catch (err) {
        return Promise.reject(err);
      }
    };
    chain.first = (...args: unknown[]) => { chain.calls.push(['first', ...args]); return run('first'); };
    chain.update = (payload: unknown) => run('update', payload);
    chain.insert = (payload: unknown) => run('insert', payload);
    chain.del = () => run('del');
    chain.then = (resolve: any, reject: any) => run('list').then(resolve, reject);
    return chain;
  };
  const db: any = (table: string) => make(table, null);
  db.raw = (sql: string, bindings?: unknown[]) => ({ sql, bindings });
  db.transaction = jest.fn(async (cb: (trx: unknown) => unknown) => {
    const state = { id: ++mockTrxSeq, pending: [] as any[] };
    const trx: any = (table: string) => make(table, state);
    trx.raw = db.raw;
    const result = await cb(trx); // exceção = rollback: as escritas pendentes somem
    mockCommitted.push(...state.pending);
    return result;
  });
  return db;
});

// env lido na hora do uso (getter): cada teste ajusta o que precisa.
const mockEnv: any = {};
jest.mock('../config/env', () => ({ get env() { return mockEnv; } }));

jest.mock('../services/EntitySnapshotService', () => ({
  EntitySnapshotService: {
    getAtivoSnapshot: jest.fn(async (id: number) => ({ ativoId: id })),
    getCicloSnapshot: jest.fn(async (id: number) => ({ cicloId: id })),
  },
}));

jest.mock('../services/LdapService', () => ({ LdapService: { authenticateAdUser: jest.fn() } }));

import {
  buildStoredResult,
  EscopoContratadoPayload,
  httpStatusForImportStatus,
  IMPORT_ACCESS_DENIED,
  IntegracaoEscopoService,
  ITEM_UNEXPECTED_ERROR,
  itemFailureMessage,
  ProcessResult,
  resolveIntegracaoPagination,
  restoreStoredIdentifiers,
} from '../services/IntegracaoEscopoService';
import {
  INTEGRATION_SCOPE_ERROR_CODE,
  INTEGRATION_SCOPE_ERROR_MESSAGE,
  integrationFailureResponse,
  IntegracoesController,
} from '../api/controllers/IntegracoesController';
import { DomainEventService } from '../services/DomainEventService';
import { AuthService } from '../services/AuthService';
import { AuthController } from '../api/controllers/AuthController';
import { LdapService } from '../services/LdapService';
import { AppError } from '../api/errors/AppError';
import { generalRateLimitRoute, publicAuthRateLimitKey, rateLimitMiddleware } from '../api/middlewares/httpSecurity';
import { sanitizePayload } from '../utils/sensitiveData';
import type { OperationalScope } from '../services/OperationalScopeService';

// ─── Utilitários do teste ────────────────────────────────────────────────────

type Handler = unknown | ((call: MockCall) => unknown);
type Spec = Partial<Record<string, Partial<Record<Op, Handler>>>>;

let mockNextId = 1000;

function setDb(spec: Spec): void {
  mockHandler = (call) => {
    const entry = spec[call.table]?.[call.op];
    if (entry === undefined) {
      if (call.op === 'insert') return [mockNextId++];
      if (call.op === 'update') return 1;
      if (call.op === 'del') return 0;
      if (call.op === 'list') return [];
      return undefined;
    }
    return typeof entry === 'function' ? (entry as (c: MockCall) => unknown)(call) : entry;
  };
}

const hasCall = (chain: any[][], name: string, ...args: unknown[]) =>
  chain.some((c) => c[0] === name && args.every((arg, i) => JSON.stringify(c[i + 1]) === JSON.stringify(arg)));

/** Todas as chamadas do construtor, incluindo as de grupos/subconsultas. */
const flatten = (chain: any[][]): any[][] => chain.flatMap((c) => [
  c,
  ...c.slice(1).flatMap((arg: any) => (arg && typeof arg === 'object' && Array.isArray(arg.nested) ? flatten(arg.nested) : [])),
]);

const committed = (table: string, op: Op = 'insert') => mockCommitted.filter((c) => c.table === table && c.op === op);
const attempted = (table: string, op: Op = 'insert') => mockCalls.filter((c) => c.table === table && c.op === op);
const committedEvents = () => committed('domain_events').map((c) => c.payload);
const committedAudit = () => committed('audit_logs').map((c) => c.payload);

function mockRes() {
  const res: any = { statusCode: 200, body: undefined, headers: {} as Record<string, string>, locals: {} };
  res.status = (code: number) => { res.statusCode = code; return res; };
  res.json = (body: unknown) => { res.body = body; return res; };
  res.setHeader = (name: string, value: string) => { res.headers[name] = value; };
  return res;
}

function resetEnv(): void {
  for (const key of Object.keys(mockEnv)) delete mockEnv[key];
  Object.assign(mockEnv, {
    app: { env: 'test', isProduction: false, isDevelopmentLike: true },
    jwt: { secret: 'teste', refreshSecret: 'teste-refresh', expiresIn: '15m', refreshExpiresIn: '7d' },
    http: { rateLimitEnabled: true, rateLimitMax: 3, rateLimitWindowMs: 60000, authRateLimitMax: 2, authRateLimitWindowMs: 60000 },
  });
}

const BU = 1;
const ACTOR = 99;

function makePayload(item: Record<string, unknown> = {}, overrides: Partial<EscopoContratadoPayload> = {}): EscopoContratadoPayload {
  return {
    sourceSystem: 'TECNOSET',
    externalId: 'LOTE-1',
    cliente: { cnpj: '11222333000181', razaoSocial: 'Cliente X' },
    projeto: { codigoProjeto: 'P-1', nomeProjeto: 'Projeto 1' },
    itens: [{
      externalItemId: 'IT-1',
      localidade: { nome: 'Loja 1' },
      fabricante: { nome: 'Fab' },
      tipoAtivo: { nome: 'Tipo' },
      modelo: { nome: 'Mod' },
      quantidade: 1,
      ...item,
    } as any],
    ...overrides,
  };
}

const process = (payload: EscopoContratadoPayload, headers: { idempotencyKey?: string } = {}) =>
  IntegracaoEscopoService.processarEscopoContratado(BU, ACTOR, '10.0.0.1', 'jest', headers, payload);

const restricted = (allowedProjectIds: number[]): OperationalScope => ({
  userId: 5, businessUnitId: BU, roleId: 2, isGlobalBuAccess: false, allowedProjectIds, permissions: [], accessMode: 'PROJECT_RESTRICTED',
});
const global: OperationalScope = {
  userId: 5, businessUnitId: BU, roleId: 2, isGlobalBuAccess: true, allowedProjectIds: [], permissions: [], accessMode: 'GLOBAL_BU',
};

const driverError = () => Object.assign(new Error("Table 'base.base_instalada_ciclos' doesn't exist"), {
  code: 'ER_NO_SUCH_TABLE', errno: 1146, sqlState: '42S02', sqlMessage: "Table 'base.base_instalada_ciclos' doesn't exist",
});

beforeEach(() => {
  mockCalls.length = 0;
  mockCommitted.length = 0;
  mockNextId = 1000;
  setDb({});
  resetEnv();
  jest.restoreAllMocks();
  jest.spyOn(console, 'error').mockImplementation(() => undefined);
  jest.spyOn(console, 'warn').mockImplementation(() => undefined);
});

// ─── Item 81: trilha e eventos na transação do item ──────────────────────────

describe('item 81 — trilha e eventos gravados pela transação do item', () => {
  it('DomainEventService.recordEvent: com trx grava (e resolve BU/autor) pela transação; sem trx, pelo db', async () => {
    const db = require('../config/db');
    await db.transaction(async (trx: unknown) => {
      await DomainEventService.recordEvent({ eventType: 'ciclo.cancelado', aggregateType: 'ciclo', aggregateId: 1, businessUnitId: BU, actorUserId: ACTOR }, trx as any);
    });
    await DomainEventService.recordEvent({ eventType: 'ciclo.cancelado', aggregateType: 'ciclo', aggregateId: 2, businessUnitId: BU });
    const inserts = attempted('domain_events');
    expect(inserts).toHaveLength(2);
    expect(inserts[0].trx).not.toBeNull();
    expect(inserts[1].trx).toBeNull();
    expect(mockCalls.filter((c) => c.table === 'business_units')[0].trx).not.toBeNull();
    expect(mockCalls.filter((c) => c.table === 'users')[0].trx).not.toBeNull();
  });

  it('item processado: trilha e eventos do item saem pela transação e só aparecem após o commit', async () => {
    const result = await process(makePayload());
    expect(result.status).toBe('PROCESSADO');

    const itemEvents = [
      'integracao.escopo_contratado_item_criado',
      'integracao.escopo_contratado_ciclos_pendentes_criados',
      'ativo.criado_pendente_por_integracao',
      'ciclo.criado_pendente_por_integracao',
    ];
    for (const type of itemEvents) {
      const call = committed('domain_events').find((c) => c.payload.event_type === type);
      expect(call).toBeDefined();
      expect(call!.trx).not.toBeNull();
    }
    for (const action of ['criacao_cliente_integracao', 'criacao_projeto_integracao', 'criacao_localidade_integracao',
      'criacao_fabricante_integracao', 'criacao_tipo_ativo_integracao', 'criacao_modelo_integracao',
      'criacao_ativo_integracao', 'criacao_ciclo_integracao']) {
      const call = committed('audit_logs').find((c) => c.payload.action === action);
      expect(call).toBeDefined();
      expect(call!.trx).not.toBeNull();
    }
    // Recebimento e processamento da importação continuam fora da transação do item.
    expect(committed('domain_events').find((c) => c.payload.event_type === 'integracao.escopo_contratado_recebido')!.trx).toBeNull();
  });

  it('item desfeito (falha no ciclo): não sobra evento nem trilha de registro inexistente', async () => {
    setDb({ base_instalada_ciclos: { insert: () => { throw driverError(); } } });
    const result = await process(makePayload());

    expect(result.status).toBe('ERRO');
    expect(result.items[0]).toEqual({ externalItemId: 'IT-1', status: 'ERRO', action: 'REJECTED', errors: [ITEM_UNEXPECTED_ERROR] });

    // O evento do ativo chegou a ser gravado na transação, mas foi desfeito com ela.
    expect(attempted('domain_events').some((c) => c.payload.event_type === 'ativo.criado_pendente_por_integracao')).toBe(true);
    const types = committedEvents().map((e: any) => e.event_type);
    expect(types).not.toContain('ativo.criado_pendente_por_integracao');
    expect(types).not.toContain('ciclo.criado_pendente_por_integracao');
    expect(types).not.toContain('integracao.escopo_contratado_item_criado');
    expect(types).toContain('integracao.escopo_contratado_processado_com_erros');
    const actions = committedAudit().map((a: any) => a.action);
    expect(actions).not.toContain('criacao_ativo_integracao');
    expect(actions).not.toContain('criacao_cliente_integracao');
    expect(committed('ativos')).toHaveLength(0);
  });
});

// ─── Item 82: reenvio de importação PROCESSADO_COM_ERROS ─────────────────────

describe('item 82 — reenvio não recria o que já tinha dado certo', () => {
  const isPriorBatchLookup = (call: MockCall) => hasCall(call.chain, 'where', 'ei.status', 'VALIDADO');

  it('item VALIDADO de importação anterior do mesmo lote: atualiza (UPDATED) sem novo item, ativo ou ciclo', async () => {
    setDb({
      // Na importação atual não há o item; a procura no lote (alias "ei") acha o VALIDADO anterior.
      'escopo_contratado_itens as ei': {
        first: (call: MockCall) => (isPriorBatchLookup(call) ? { id: 500, integration_import_id: 7, quantidade_implantada: 0, observacao: null } : undefined),
      },
      ativos: { list: [{ id: 900 }] },
    });
    const result = await process(makePayload({ quantidade: 1 }), { idempotencyKey: 'KEY-1' });

    expect(result.status).toBe('PROCESSADO');
    expect(result.items[0]).toMatchObject({ status: 'VALIDADO', action: 'UPDATED', ativosCreated: 0, ciclosCreated: 0 });
    expect(committed('escopo_contratado_itens')).toHaveLength(0);
    expect(committed('escopo_contratado_itens', 'update')[0].chain).toEqual(expect.arrayContaining([['where', { id: 500 }]]));
    // Item 107: o item passa para a importação atual (era a 7).
    const movido = committed('escopo_contratado_itens', 'update')[0].payload;
    expect(movido.integration_import_id).toEqual(expect.any(Number));
    expect(movido.integration_import_id).not.toBe(7);
    expect(committed('ativos')).toHaveLength(0);
    expect(committed('base_instalada_ciclos')).toHaveLength(0);
    expect(committedEvents().map((e: any) => e.event_type)).toContain('integracao.escopo_contratado_item_atualizado');

    // Procura: mesmo id externo, só VALIDADO, fora da importação atual, no mesmo lote (origem+id do lote ou chave).
    const lookup = mockCalls.find((c) => c.table === 'escopo_contratado_itens as ei' && c.op === 'first')!;
    const calls = flatten(lookup.chain);
    expect(hasCall(calls, 'where', 'ei.external_item_id', 'IT-1')).toBe(true);
    expect(hasCall(calls, 'where', 'ei.business_unit_id', BU)).toBe(true);
    expect(calls.some((c) => c[0] === 'where' && c[1] === 'ei.integration_import_id' && c[2] === '<>')).toBe(true);
    expect(hasCall(calls, 'whereNull', 'ei.deleted_at')).toBe(true);
    expect(hasCall(calls, 'where', 'ii.source_system', 'TECNOSET')).toBe(true);
    expect(hasCall(calls, 'where', 'ii.external_id', 'LOTE-1')).toBe(true);
    expect(hasCall(calls, 'orWhere', 'ii.idempotency_key', 'KEY-1')).toBe(true);
    expect(hasCall(calls, 'whereNull', 'ii.deleted_at')).toBe(true);
  });

  it('item que falhou antes (sem VALIDADO anterior) é processado de novo normalmente', async () => {
    const result = await process(makePayload({ quantidade: 2 }));
    expect(result.items[0]).toMatchObject({ action: 'CREATED', ativosCreated: 2, ciclosCreated: 2 });
    expect(committed('escopo_contratado_itens')).toHaveLength(1);
    expect(committed('ativos')).toHaveLength(2);
  });

  it('sem id do lote nem chave de idempotência: só confere a importação atual (como antes)', async () => {
    await process(makePayload({}, { externalId: undefined }));
    const lookups = mockCalls.filter((c) => c.table.startsWith('escopo_contratado_itens') && c.op === 'first');
    expect(lookups).toHaveLength(1);
    expect(lookups[0].chain[0][1]).toMatchObject({ external_item_id: 'IT-1' });
  });
});

// ─── Item 83: erro inesperado sem texto do driver ────────────────────────────

describe('item 83 — erro inesperado responde a mensagem padrão', () => {
  it('integrationFailureResponse: driver/5xx/sem status → 500 padrão; regra 4xx mantém mensagem', () => {
    expect(integrationFailureResponse(driverError())).toEqual({ status: 500, message: INTEGRATION_SCOPE_ERROR_MESSAGE, code: INTEGRATION_SCOPE_ERROR_CODE });
    expect(integrationFailureResponse(new TypeError("Cannot read properties of undefined (reading 'x')"))).toEqual({ status: 500, message: INTEGRATION_SCOPE_ERROR_MESSAGE, code: INTEGRATION_SCOPE_ERROR_CODE });
    expect(integrationFailureResponse(Object.assign(new Error('falha'), { status: 503 }))).toMatchObject({ status: 500, message: INTEGRATION_SCOPE_ERROR_MESSAGE });
    expect(integrationFailureResponse(Object.assign(new Error('Regra violada.'), { status: 409 }))).toEqual({ status: 409, message: 'Regra violada.', code: INTEGRATION_SCOPE_ERROR_CODE });
    expect(integrationFailureResponse(Object.assign(new Error('Lote duplicado.'), { status: 409, code: 'LOTE_DUPLICADO' }))).toEqual({ status: 409, message: 'Lote duplicado.', code: 'LOTE_DUPLICADO' });
    expect(integrationFailureResponse(Object.assign(driverError(), { status: 400 }))).toMatchObject({ status: 500, message: INTEGRATION_SCOPE_ERROR_MESSAGE });
  });

  it('itemFailureMessage: erro de regra mantém o texto; driver vira a mensagem padrão', () => {
    expect(itemFailureMessage(Object.assign(new Error('Cliente.razaoSocial é obrigatório para criar um novo cliente.'), { status: 400 })))
      .toBe('Cliente.razaoSocial é obrigatório para criar um novo cliente.');
    expect(itemFailureMessage(driverError())).toBe(ITEM_UNEXPECTED_ERROR);
    expect(itemFailureMessage('texto')).toBe(ITEM_UNEXPECTED_ERROR);
  });

  it('rota: 500 sem o texto/código do driver; o log técnico guarda o status real e o detalhe', async () => {
    jest.spyOn(IntegracaoEscopoService, 'processarEscopoContratado').mockRejectedValue(driverError());
    const res = mockRes();
    await IntegracoesController.receberEscopoContratado({
      headers: { 'x-business-unit-id': String(BU) }, user: { id: ACTOR }, ip: '10.0.0.1', socket: {}, body: makePayload(),
    } as any, res);
    expect(res.statusCode).toBe(500);
    expect(res.body.success).toBe(false);
    expect(res.body.error).toEqual({ code: INTEGRATION_SCOPE_ERROR_CODE, message: INTEGRATION_SCOPE_ERROR_MESSAGE, details: [] });
    expect(JSON.stringify(res.body)).not.toContain('ER_NO_SUCH_TABLE');
    const log = committed('integration_logs')[0].payload;
    expect(log.http_status).toBe(500);
    expect(log.error_message).toContain("doesn't exist");
  });
});

// ─── Item 84: http_status real no integration_logs ───────────────────────────

describe('item 84 — integration_logs.http_status com o status da resposta', () => {
  it('httpStatusForImportStatus: o mesmo mapa da resposta', () => {
    expect(httpStatusForImportStatus('PROCESSADO')).toBe(201);
    expect(httpStatusForImportStatus('PROCESSADO_COM_ERROS')).toBe(207);
    expect(httpStatusForImportStatus('ERRO')).toBe(422);
    expect(httpStatusForImportStatus('IGNORADO_POR_IDEMPOTENCIA')).toBe(200);
  });

  it.each([
    ['PROCESSADO', [{ quantidade: 1 }], 201],
    ['ERRO', [{ quantidade: 0 }], 422],
    ['PROCESSADO_COM_ERROS', [{ quantidade: 1 }, { quantidade: 0, externalItemId: 'IT-2' }], 207],
  ])('%s → log com %p itens grava http_status %p', async (status, itens, httpStatus) => {
    const base = makePayload();
    const payload = { ...base, itens: (itens as any[]).map((overrides) => ({ ...base.itens[0], ...overrides })) };
    const result = await process(payload);
    expect(result.status).toBe(status);
    expect(committed('integration_logs')[0].payload.http_status).toBe(httpStatus);
  });

  it('a rota responde o mesmo status que vai para o log', async () => {
    jest.spyOn(IntegracaoEscopoService, 'processarEscopoContratado').mockResolvedValue({
      importId: 1, flowType: 'ESCOPO_CONTRATADO', sourceSystem: 'S', externalId: null, status: 'PROCESSADO_COM_ERROS',
      totalItems: 2, processedItems: 1, failedItems: 1, items: [],
    });
    const res = mockRes();
    await IntegracoesController.receberEscopoContratado({
      headers: { 'x-business-unit-id': String(BU) }, user: { id: ACTOR }, ip: '10.0.0.1', socket: {}, body: makePayload(),
    } as any, res);
    expect(res.statusCode).toBe(207);
    expect(res.body.success).toBe(true); // item 85: envelope mantido (só relatado)
  });
});

// ─── Item 86: reenvio idempotente devolve o resultado da primeira resposta ───

describe('item 86 — reenvio idempotente sem a versão mascarada', () => {
  const original: ProcessResult = {
    importId: 50, flowType: 'ESCOPO_CONTRATADO', sourceSystem: 'TECNOSET', externalId: '1234567890', status: 'PROCESSADO',
    totalItems: 2, processedItems: 2, failedItems: 0,
    items: [
      { externalItemId: '12345678901', status: 'VALIDADO', action: 'CREATED', clienteId: 1, projetoId: 2, ativosCreated: 1, ciclosCreated: 1 },
      { externalItemId: 'IT-2', status: 'VALIDADO', action: 'CREATED', clienteId: 1, projetoId: 2, ativosCreated: 1, ciclosCreated: 1 },
    ],
  };

  it('o sanitizePayload estragava ids numéricos (telefone/CPF): por isso o reenvio respondia diferente', () => {
    const masked = sanitizePayload(original);
    expect(masked.externalId).toBe('********90');
    expect(masked.items[0].externalItemId).toBe('*********01');
  });

  it('buildStoredResult: guarda os identificadores sem máscara e mascara o resto como antes', () => {
    const withEmail: ProcessResult = { ...original, items: [{ ...original.items[0], errors: ['contato joao.silva@empresa.com'] }] };
    const stored = buildStoredResult(withEmail);
    expect(stored.externalId).toBe('1234567890');
    expect(stored.sourceSystem).toBe('TECNOSET');
    expect(stored.items[0].externalItemId).toBe('12345678901');
    expect(stored.items[0].errors![0]).not.toContain('joao.silva@empresa.com');
    expect(Object.keys(stored)).toEqual(Object.keys(withEmail));
  });

  it('restoreStoredIdentifiers: recupera das colunas sem máscara; ambíguo fica como está', () => {
    const restored = restoreStoredIdentifiers(sanitizePayload(original), {
      sourceSystem: 'TECNOSET', externalId: '1234567890', externalItemIds: ['12345678901', 'IT-2'],
    });
    expect(restored).toEqual(original);

    const ambiguous = restoreStoredIdentifiers(sanitizePayload(original), {
      sourceSystem: 'TECNOSET', externalId: '1234567890', externalItemIds: ['12345678901', '99999999901'],
    });
    expect(ambiguous.items[0].externalItemId).toBe('*********01');
  });

  it('reenvio de importação antiga (result_json mascarado): responde os ids da primeira resposta', async () => {
    setDb({
      integration_imports: {
        first: { id: 50, status: 'PROCESSADO', source_system: 'TECNOSET', external_id: '1234567890', result_json: JSON.stringify(sanitizePayload(original)) },
      },
      escopo_contratado_itens: { list: [{ external_item_id: '12345678901' }, { external_item_id: 'IT-2' }] },
    });
    const result = await process(makePayload({}, { externalId: '1234567890' }), { idempotencyKey: 'KEY-50' });
    expect(result).toEqual({ ...original, status: 'IGNORADO_POR_IDEMPOTENCIA' });
    expect(committed('integration_imports')).toHaveLength(0);
  });

  it('importação nova grava o result_json com os ids sem máscara (o reenvio devolve igual)', async () => {
    const result = await process(makePayload({ externalItemId: '12345678901' }, { externalId: '1234567890' }));
    const stored = JSON.parse(committed('integration_imports', 'update')[0].payload.result_json);
    expect(stored.externalId).toBe('1234567890');
    expect(stored.items[0].externalItemId).toBe('12345678901');
    expect(stored).toEqual(JSON.parse(JSON.stringify(result)));
  });
});

// ─── Item 87: paginação com NaN/≤0 ───────────────────────────────────────────

describe('item 87 — paginação das consultas da integração', () => {
  it('resolveIntegracaoPagination: NaN, zero e negativo → padrão; teto 100', () => {
    expect(resolveIntegracaoPagination(NaN, NaN)).toEqual({ page: 1, pageSize: 20, offset: 0 });
    expect(resolveIntegracaoPagination(undefined, undefined)).toEqual({ page: 1, pageSize: 20, offset: 0 });
    expect(resolveIntegracaoPagination(0, -1)).toEqual({ page: 1, pageSize: 20, offset: 0 });
    expect(resolveIntegracaoPagination(-3, 0)).toEqual({ page: 1, pageSize: 20, offset: 0 });
    expect(resolveIntegracaoPagination(3, 1000)).toEqual({ page: 3, pageSize: 100, offset: 200 });
    expect(resolveIntegracaoPagination(2.9, 10.5)).toEqual({ page: 2, pageSize: 10, offset: 10 });
    expect(resolveIntegracaoPagination(Infinity, 1e30)).toEqual({ page: 1, pageSize: 20, offset: 0 });
  });

  it('listImports e listEscopoItens: page=x ecoa 1 e pageSize=x limita a 20 (antes null e lista inteira)', async () => {
    setDb({ integration_imports: { first: { count: '0' } }, 'escopo_contratado_itens as ei': { first: { count: '0' } } });
    const imports = await IntegracaoEscopoService.listImports(BU, { page: Number('x'), pageSize: Number('x') });
    expect(imports).toMatchObject({ page: 1, pageSize: 20, total: 0 });
    const itens = await IntegracaoEscopoService.listEscopoItens(BU, { page: -1, pageSize: -5 });
    expect(itens).toMatchObject({ page: 1, pageSize: 20 });
    const listCalls = mockCalls.filter((c) => c.op === 'list');
    for (const call of listCalls) {
      expect(hasCall(call.chain, 'limit', 20)).toBe(true);
      expect(hasCall(call.chain, 'offset', 0)).toBe(true);
    }
  });
});

// ─── Item 88: excedente cancelado com trilha e evento ────────────────────────

describe('item 88 — cancelamento do excedente com trilha e evento', () => {
  it('reenvio com quantidade menor: cancelamento_ciclo + exclusão do ativo + ciclo.cancelado, pela transação', async () => {
    setDb({
      escopo_contratado_itens: { first: { id: 300, integration_import_id: 1000, quantidade_implantada: 0, observacao: null } },
      ativos: { list: [{ id: 1 }, { id: 2 }, { id: 3 }] },
      base_instalada_ciclos: {
        first: (call: MockCall) => {
          const where = call.chain.find((c) => c[0] === 'where' && c[1] && typeof c[1] === 'object' && 'ativo_id' in c[1]);
          const ativoId = where ? where[1].ativo_id : 0;
          return { id: 70 + ativoId, ativo_id: ativoId, status: 'PENDENTE', situacao: 'ATIVO', cliente_id: 5, projeto_id: 9, contrato_id: null, localidade_id: 4 };
        },
      },
    });
    const result = await process(makePayload({ quantidade: 1 }));
    expect(result.items[0].action).toBe('UPDATED');

    const cancels = committed('base_instalada_ciclos', 'update').filter((c) => c.payload.status === 'CANCELADO');
    expect(cancels).toHaveLength(2);
    expect(cancels[0].payload.motivo_cancelamento).toBe('Quantidade reduzida de 3 para 1 por reenvio de integração');

    const cancelAudit = committed('audit_logs').filter((c) => c.payload.action === 'cancelamento_ciclo');
    expect(cancelAudit.map((c) => c.payload.record_id)).toEqual([72, 73]);
    expect(cancelAudit.every((c) => c.trx !== null)).toBe(true);
    expect(JSON.parse(cancelAudit[0].payload.old_values)).toEqual({ status: 'PENDENTE', situacao: 'ATIVO' });
    expect(JSON.parse(cancelAudit[0].payload.new_values)).toMatchObject({ status: 'CANCELADO', situacao: 'ENCERRADO', origem: 'integracao' });

    const ativoAudit = committed('audit_logs').filter((c) => c.payload.action === 'exclusao_ativo_integracao');
    expect(ativoAudit.map((c) => c.payload.record_id)).toEqual([2, 3]);

    const events = committed('domain_events').filter((c) => c.payload.event_type === 'ciclo.cancelado');
    expect(events).toHaveLength(2);
    expect(events.every((c) => c.trx !== null)).toBe(true);
    expect(events[0].payload).toMatchObject({ aggregate_id: 72, ciclo_id: 72, ativo_id: 2, projeto_id: 9, cliente_id: 5, localidade_id: 4, business_unit_id: BU });
    expect(JSON.parse(events[0].payload.payload_json).data).toMatchObject({ cicloId: 72, statusAnterior: 'PENDENTE', ativoExcluido: true, escopoItemId: 300 });
  });
});

// ─── Item 89: reparo com eventos e modelo da BU ──────────────────────────────

describe('item 89 — reparo grava os eventos e usa só o modelo da BU', () => {
  const ITEM = {
    id: 10, cliente_id: 5, projeto_id: 9, localidade_id: 4, modelo_ativo_id: 40, contrato_id: null, fabricante_id: 2,
    tipo_ativo_id: 3, tecnologia_id: null, quantidade_contratada: 2, external_item_id: 'IT-1', status: 'ERRO',
  };
  const spec = (modelo: unknown): Spec => ({
    'integration_imports as ii': { first: { id: 4, status: 'PROCESSADO_COM_ERROS', requested_by: null } },
    escopo_contratado_itens: { list: [ITEM] },
    ativos: { first: { c: '0' } },
    modelos_ativo: { first: modelo },
  });

  it('cria ativos e ciclos com os eventos *.criado_pendente_por_integracao pela transação', async () => {
    setDb(spec((call: MockCall) => (hasCall(call.chain, 'where', { id: 40, business_unit_id: BU }) && hasCall(call.chain, 'whereNull', 'deleted_at') ? { id: 40, nome: 'Mod' } : undefined)));
    const result = await IntegracaoEscopoService.repararImportacao(BU, 4, ACTOR, '10.0.0.1', 'jest');
    expect(result).toMatchObject({ importId: 4, reparados: 1, erros: [] });

    const events = committed('domain_events');
    const count = (type: string) => events.filter((c) => c.payload.event_type === type).length;
    expect(count('ativo.criado_pendente_por_integracao')).toBe(2);
    expect(count('ciclo.criado_pendente_por_integracao')).toBe(2);
    expect(count('integracao.escopo_contratado_ciclos_pendentes_criados')).toBe(1);
    expect(events.every((c) => c.trx !== null)).toBe(true);
    expect(JSON.parse(events[0].payload.payload_json).data).toMatchObject({ escopoItemId: 10, importId: 4, reparo: true });
    expect(committed('audit_logs').filter((c) => c.trx !== null).map((c) => c.payload.action))
      .toEqual(['criacao_ativo_integracao', 'criacao_ciclo_integracao', 'criacao_ativo_integracao', 'criacao_ciclo_integracao']);
  });

  it('modelo de outra BU (ou excluído) não serve: item não é reparado e nada fica gravado', async () => {
    setDb(spec(undefined));
    const result = await IntegracaoEscopoService.repararImportacao(BU, 4, ACTOR, '10.0.0.1', 'jest');
    expect(result).toMatchObject({ reparados: 0, erros: ['Item IT-1: Modelo 40 não encontrado'] });
    expect(committed('ativos')).toHaveLength(0);
    expect(committed('domain_events')).toHaveLength(0);
  });

  it('falha técnica no reparo: mensagem padrão (sem texto do driver)', async () => {
    setDb({ ...spec({ id: 40, nome: 'Mod' }), base_instalada_ciclos: { insert: () => { throw driverError(); } } });
    const result = await IntegracaoEscopoService.repararImportacao(BU, 4, ACTOR, '10.0.0.1', 'jest');
    expect(result.erros).toEqual(['Item IT-1: Erro inesperado no reparo do item.']);
  });
});

// ─── Item 90: escopo por projeto nas consultas ───────────────────────────────

describe('item 90 — consultas da integração com o escopo por projeto', () => {
  it('listImports: sem projeto liberado → nada (sem consultar); com liberados → só importações sem item de outro projeto', async () => {
    expect(await IntegracaoEscopoService.listImports(BU, {}, restricted([]))).toEqual({ data: [], total: 0, page: 1, pageSize: 20 });
    expect(mockCalls).toHaveLength(0);

    setDb({ integration_imports: { first: { count: '1' } } });
    await IntegracaoEscopoService.listImports(BU, {}, restricted([9, 12]));
    const calls = flatten(mockCalls.find((c) => c.op === 'list')!.chain);
    const notExists = calls.find((c) => c[0] === 'whereNotExists');
    expect(notExists).toBeDefined();
    const sub = flatten(notExists![1].nested);
    expect(hasCall(sub, 'from', 'escopo_contratado_itens as esc')).toBe(true);
    expect(hasCall(sub, 'whereRaw', 'esc.integration_import_id = ??', ['ii.id'])).toBe(true);
    expect(hasCall(sub, 'whereNotNull', 'esc.projeto_id')).toBe(true);
    expect(hasCall(sub, 'whereNotIn', 'esc.projeto_id', [9, 12])).toBe(true);
  });

  it('listImports com acesso à BU inteira: sem filtro de projeto (como antes)', async () => {
    setDb({ integration_imports: { first: { count: '1' } } });
    await IntegracaoEscopoService.listImports(BU, {}, global);
    expect(flatten(mockCalls.find((c) => c.op === 'list')!.chain).some((c) => c[0] === 'whereNotExists')).toBe(false);
  });

  it('listEscopoItens: projeto liberado, ou sem projeto de importação visível; sem liberado → nada', async () => {
    expect(await IntegracaoEscopoService.listEscopoItens(BU, {}, restricted([]))).toMatchObject({ data: [], total: 0 });
    setDb({ 'escopo_contratado_itens as ei': { first: { count: '0' } } });
    await IntegracaoEscopoService.listEscopoItens(BU, {}, restricted([9]));
    const chain = mockCalls.find((c) => c.op === 'list')!.chain;
    const group = chain.find((c) => c[0] === 'where' && c[1] && c[1].nested);
    expect(group).toBeDefined();
    const inner = group![1].nested;
    expect(hasCall(inner, 'whereIn', 'ei.projeto_id', [9])).toBe(true);
    const orGroup = flatten(inner).filter((c) => c[0] === 'orWhere')[0];
    const orCalls = flatten(orGroup[1].nested);
    expect(hasCall(orCalls, 'whereNull', 'ei.projeto_id')).toBe(true);
    expect(hasCall(orCalls, 'whereRaw', 'esc.integration_import_id = ??', ['ei.integration_import_id'])).toBe(true);
  });

  it('getImport/getDiagnostico: 403 com item de projeto não liberado ou sem projeto liberado; liberado → ok', async () => {
    const record = { id: 4, status: 'PROCESSADO', requested_by: null };
    setDb({ 'integration_imports as ii': { first: record }, escopo_contratado_itens: { first: { id: 1 } } });
    await expect(IntegracaoEscopoService.getImport(BU, 4, restricted([9]))).rejects.toMatchObject({ status: 403, message: IMPORT_ACCESS_DENIED });
    const check = mockCalls.find((c) => c.table === 'escopo_contratado_itens' && c.op === 'first')!;
    expect(hasCall(check.chain, 'whereNotIn', 'projeto_id', [9])).toBe(true);
    expect(hasCall(check.chain, 'whereNotNull', 'projeto_id')).toBe(true);
    await expect(IntegracaoEscopoService.getDiagnostico(BU, 4, restricted([9]))).rejects.toMatchObject({ status: 403 });
    await expect(IntegracaoEscopoService.getImport(BU, 4, restricted([]))).rejects.toMatchObject({ status: 403 });

    setDb({ 'integration_imports as ii': { first: record }, escopo_contratado_itens: { first: undefined } });
    await expect(IntegracaoEscopoService.getImport(BU, 4, restricted([9]))).resolves.toEqual(record);
    await expect(IntegracaoEscopoService.getImport(BU, 4, global)).resolves.toEqual(record);
  });

  it('as rotas de consulta passam o escopo do usuário ao service', async () => {
    const scope = restricted([9]);
    const listImports = jest.spyOn(IntegracaoEscopoService, 'listImports').mockResolvedValue({ data: [] });
    const listItens = jest.spyOn(IntegracaoEscopoService, 'listEscopoItens').mockResolvedValue({ data: [] });
    const getImport = jest.spyOn(IntegracaoEscopoService, 'getImport').mockResolvedValue({ id: 4 });
    const getDiag = jest.spyOn(IntegracaoEscopoService, 'getDiagnostico').mockResolvedValue({});
    const req = (extra: Record<string, unknown> = {}) => ({ headers: { 'x-business-unit-id': String(BU) }, query: {}, params: { id: '4' }, operationalScope: scope, ...extra }) as any;
    await IntegracoesController.listImports(req(), mockRes());
    await IntegracoesController.listEscopoItens(req(), mockRes());
    await IntegracoesController.getImport(req(), mockRes());
    await IntegracoesController.getDiagnostico(req(), mockRes());
    expect(listImports.mock.calls[0][2]).toBe(scope);
    expect(listItens.mock.calls[0][2]).toBe(scope);
    expect(getImport.mock.calls[0][2]).toBe(scope);
    expect(getDiag.mock.calls[0][2]).toBe(scope);
  });
});

// ─── Item 91: sincronização do login AD sem conta duplicada ──────────────────

describe('item 91 — login AD sincroniza o cadastro existente', () => {
  it('resolveAdAccount: login do AD → e-mail → conta do login; outra conta = ambíguo', () => {
    const local = { id: 7 };
    expect(AuthService.resolveAdAccount([{ id: 7 }], [], local)).toMatchObject({ kind: 'existing', matchedBy: 'login', user: { id: 7 } });
    expect(AuthService.resolveAdAccount([], [{ id: 7 }], local)).toMatchObject({ kind: 'existing', matchedBy: 'email' });
    expect(AuthService.resolveAdAccount([], [], local)).toMatchObject({ kind: 'existing', matchedBy: 'local', user: { id: 7 } });
    expect(AuthService.resolveAdAccount([{ id: 8 }], [], local)).toEqual({ kind: 'ambiguous', userIds: [7, 8] });
    expect(AuthService.resolveAdAccount([], [{ id: 8 }], local)).toEqual({ kind: 'ambiguous', userIds: [7, 8] });
    expect(AuthService.resolveAdAccount([{ id: 8 }, { id: 9 }], [], null)).toEqual({ kind: 'ambiguous', userIds: [8, 9] });
    // Achou pelo login: o e-mail nem é considerado.
    expect(AuthService.resolveAdAccount([{ id: 7 }], [{ id: 8 }], local)).toMatchObject({ kind: 'existing', matchedBy: 'login' });
    expect(AuthService.resolveAdAccount([], [], null)).toEqual({ kind: 'create' });
  });

  const LOCAL = { id: 7, name: 'J Silva', login: 'jsilva', email: 'jsilva@empresa.com', auth_type: 'ad', status: 'ATIVO', position: null, department: null, deleted_at: null };
  const AD_USER = { login: 'joao.silva', email: 'joao.silva@empresa.com', name: 'João Silva', department: 'TI', title: 'Analista' };

  function setupAd(options: { byLogin?: any[]; byEmail?: any[]; taken?: (field: string, value: string) => unknown; adUser?: Record<string, unknown> } = {}) {
    (LdapService.authenticateAdUser as jest.Mock).mockResolvedValue({ success: true, user: { ...AD_USER, ...(options.adUser ?? {}) } });
    setDb({
      users: {
        first: (call: MockCall) => {
          const byField = call.chain.find((c) => c[0] === 'where' && (c[1] === 'email' || c[1] === 'login'));
          if (byField) return options.taken ? options.taken(byField[1], byField[2]) : undefined;
          return LOCAL;
        },
        list: (call: MockCall) => {
          const raw = call.chain.find((c) => c[0] === 'whereRaw');
          if (raw && String(raw[1]).includes('LOWER(login)')) return options.byLogin ?? [];
          if (raw && String(raw[1]).includes('LOWER(email)')) return options.byEmail ?? [];
          return [];
        },
      },
    });
  }

  it('cadastro local com outro login e e-mail ("jsilva" × "joao.silva"): sincroniza a mesma conta, sem criar PENDENTE', async () => {
    setupAd();
    const session = await AuthService.login('jsilva', 'Senha@123', '10.0.0.1', 'jest');
    expect(session.user.id).toBe(7);
    expect(attempted('users')).toHaveLength(0); // nenhuma conta nova
    const update = committed('users', 'update');
    expect(update).toHaveLength(1);
    expect(update[0].chain).toEqual(expect.arrayContaining([['where', { id: 7 }]]));
    // Achada só pelo que a pessoa digitou: mantém login e e-mail (são o que ela usa para entrar).
    expect(update[0].payload).toEqual({ name: 'João Silva', auth_type: 'ad', position: 'Analista', department: 'TI' });
    const audit = committed('audit_logs').find((c) => c.payload.action === 'atualizacao_usuario_ad_sync')!;
    expect(audit.trx).not.toBeNull();
    expect(JSON.parse(audit.payload.new_values)).toMatchObject({ matched_by: 'local', ad_login: 'joao.silva' });
    // Procura sem diferenciar maiúsculas e só entre contas não excluídas.
    const byLogin = mockCalls.find((c) => c.table === 'users' && c.op === 'list')!;
    expect(hasCall(byLogin.chain, 'whereNull', 'deleted_at')).toBe(true);
    expect(hasCall(byLogin.chain, 'whereRaw', 'LOWER(login) = LOWER(?)', ['joao.silva'])).toBe(true);
  });

  it('login do AD aponta para OUTRA conta (ex.: PENDENTE duplicada antiga): recusa 409 clara, sem gravar nada', async () => {
    setupAd({ byLogin: [{ id: 8, login: 'joao.silva', email: 'joao.silva@empresa.com', status: 'PENDENTE' }] });
    const error = await AuthService.login('jsilva', 'Senha@123', '10.0.0.1', 'jest').catch((err) => err);
    expect(error).toBeInstanceOf(AppError);
    expect(error).toMatchObject({ code: 'AD_ACCOUNT_AMBIGUOUS', status: 409, message: AuthService.AD_ACCOUNT_AMBIGUOUS_MESSAGE });
    expect(committed('users', 'update')).toHaveLength(0);
    expect(attempted('users')).toHaveLength(0);
    expect(attempted('refresh_tokens')).toHaveLength(0);
    const audit = committed('audit_logs').find((c) => c.payload.action === 'falha_login_ad')!;
    expect(JSON.parse(audit.payload.old_values)).toMatchObject({ code: 'AD_ACCOUNT_AMBIGUOUS', candidateUserIds: [7, 8] });
  });

  it('achada pelo login do AD: alinha o e-mail se livre — conta excluída com o e-mail conta como ocupado', async () => {
    setupAd({
      adUser: { login: 'jsilva', email: 'j.silva@empresa.com' },
      byLogin: [LOCAL],
      taken: (field) => (field === 'email' ? { id: 3 } : undefined), // e-mail de conta excluída
    });
    await AuthService.login('jsilva', 'Senha@123');
    const update = committed('users', 'update')[0];
    expect(update.payload).toEqual({ name: 'João Silva', auth_type: 'ad', position: 'Analista', department: 'TI' });
    const conflict = mockCalls.find((c) => c.table === 'users' && c.op === 'first' && hasCall(c.chain, 'where', 'email', 'j.silva@empresa.com'))!;
    expect(hasCall(conflict.chain, 'whereNull', 'deleted_at')).toBe(false);
    expect(hasCall(conflict.chain, 'andWhereNot', { id: 7 })).toBe(true);
  });

  it('achada pelo e-mail do AD: alinha o login com o AD quando livre (como antes)', async () => {
    setupAd({ adUser: { email: 'jsilva@empresa.com' }, byEmail: [LOCAL] });
    await AuthService.login('jsilva', 'Senha@123');
    expect(committed('users', 'update')[0].payload).toEqual({ name: 'João Silva', auth_type: 'ad', position: 'Analista', department: 'TI', login: 'joao.silva' });
  });

  it('rota: a recusa por cadastro ambíguo responde 409 com a mensagem (antes "Credenciais inválidas.")', async () => {
    jest.spyOn(AuthService, 'login').mockRejectedValue(new AppError(AuthService.AD_ACCOUNT_AMBIGUOUS_MESSAGE, { code: 'AD_ACCOUNT_AMBIGUOUS', status: 409 }));
    const res = mockRes();
    await AuthController.login({ body: { login: 'jsilva', password: 'x' }, ip: '10.0.0.1', get: () => 'jest' } as any, res);
    expect(res.statusCode).toBe(409);
    expect(res.body.error.code).toBe('AD_ACCOUNT_AMBIGUOUS');
    expect(res.body.message).toBe(AuthService.AD_ACCOUNT_AMBIGUOUS_MESSAGE);
  });
});

// ─── Item 92: balde do limite geral por rota ─────────────────────────────────

describe('item 92 — limite geral de /api/v1 por rota normalizada', () => {
  const call = (path: string, ip: string) => {
    const res = mockRes();
    const next = jest.fn();
    rateLimitMiddleware({ path, ip, method: 'GET', socket: {} } as any, res, next);
    return { res, next };
  };

  it('generalRateLimitRoute: minúsculas, sem barra final, ids numéricos viram :id; health e fora de /api/v1 → null', () => {
    expect(generalRateLimitRoute('/api/v1/ativos/123')).toBe('/api/v1/ativos/:id');
    expect(generalRateLimitRoute('/API/V1/Ativos/123/')).toBe('/api/v1/ativos/:id');
    expect(generalRateLimitRoute('/api/v1/base-instalada/12/attachments/34')).toBe('/api/v1/base-instalada/:id/attachments/:id');
    expect(generalRateLimitRoute('/api/v1/ativos')).toBe('/api/v1/ativos');
    expect(generalRateLimitRoute('/api/v1/ativos/abc')).toBe('/api/v1/ativos/abc');
    expect(generalRateLimitRoute('/api/v1/health')).toBeNull();
    expect(generalRateLimitRoute('/API/V1/HEALTH/')).toBeNull();
    expect(generalRateLimitRoute('/api/auth/me')).toBeNull();
    expect(generalRateLimitRoute('/api/v1/auth/refresh')).toBe('/api/v1/auth/refresh');
  });

  it('varredura de ids (e caixa diferente) conta no mesmo balde; outra rota e outro IP têm o próprio', () => {
    expect(call('/api/v1/ativos/1', '9.9.9.1').next).toHaveBeenCalled();
    expect(call('/api/v1/ativos/2', '9.9.9.1').next).toHaveBeenCalled();
    expect(call('/API/V1/ATIVOS/3/', '9.9.9.1').next).toHaveBeenCalled();
    const fourth = call('/api/v1/ativos/4', '9.9.9.1');
    expect(fourth.next).not.toHaveBeenCalled();
    expect(fourth.res.statusCode).toBe(429);
    expect(fourth.res.body.error.code).toBe('RATE_LIMIT_EXCEEDED');
    expect(call('/api/v1/clientes/1', '9.9.9.1').next).toHaveBeenCalled();
    expect(call('/api/v1/ativos/5', '9.9.9.2').next).toHaveBeenCalled();
  });

  it('health segue livre; rotas públicas e renovação de sessão como antes', () => {
    for (let i = 0; i < 6; i += 1) expect(call('/API/V1/health/', '9.9.9.3').next).toHaveBeenCalled();
    // Renovação de sessão: fora do limite estrito (auth = 2), no geral (3).
    expect(publicAuthRateLimitKey('/api/v1/auth/refresh')).toBeNull();
    for (let i = 0; i < 3; i += 1) expect(call('/api/v1/auth/refresh', '9.9.9.4').next).toHaveBeenCalled();
    expect(call('/api/v1/auth/refresh', '9.9.9.4').res.statusCode).toBe(429);
    // Login: limite estrito inalterado.
    expect(call('/api/auth/login', '9.9.9.5').next).toHaveBeenCalled();
    expect(call('/api/auth/login', '9.9.9.5').next).toHaveBeenCalled();
    expect(call('/api/auth/login', '9.9.9.5').res.statusCode).toBe(429);
  });
});
