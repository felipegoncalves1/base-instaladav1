/**
 * Correções no Node apontadas na etapa 9b da migração para .NET (webhooks: despachante Outbox,
 * assinaturas, entregas e proteção SSRF — itens 93 a 106 de backend-dotnet/docs/portabilidade.md —
 * e as sobras da etapa 8b). Sem banco, sem rede, sem DNS e sem LDAP: o knex é uma cadeia simulada
 * que registra as chamadas (e se foram feitas dentro da transação); DNS, HTTP e ldapjs são dublês.
 */
import { EventEmitter } from 'events';
import { PassThrough } from 'stream';
import dns from 'dns';
import http from 'http';

type Op = 'first' | 'update' | 'insert' | 'del' | 'list';
interface MockCall { table: string; op: Op; payload?: unknown; chain: unknown[][]; inTrx: boolean }

const mockCalls: MockCall[] = [];
const mockEvents: string[] = [];
let mockHandler: (call: MockCall) => unknown = () => undefined;

jest.mock('../config/db', () => {
  const make = (table: string, inTrx: boolean) => {
    const chain: any = { table, calls: [] as unknown[][] };
    const chainable = [
      'where', 'whereIn', 'whereNull', 'whereNot', 'whereRaw', 'whereExists', 'andWhere', 'orWhere',
      'orderBy', 'select', 'limit', 'offset', 'leftJoin', 'clone', 'count', 'groupBy',
    ];
    for (const name of chainable) {
      chain[name] = (...args: unknown[]) => { chain.calls.push([name, ...args]); return chain; };
    }
    const run = (op: Op, payload?: unknown) => {
      const call: MockCall = { table, op, payload, chain: chain.calls, inTrx };
      mockCalls.push(call);
      try {
        return Promise.resolve(mockHandler(call));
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
  const db: any = (table: string) => make(table, false);
  db.transaction = jest.fn(async (cb: (trx: unknown) => unknown) => {
    mockEvents.push('trx:begin');
    const trx: any = (table: string) => make(table, true);
    const result = await cb(trx);
    mockEvents.push('trx:commit');
    return result;
  });
  db.raw = (sql: string, bindings?: unknown[]) => ({ sql, bindings });
  return db;
});

// env lido na hora do uso (getter): cada teste ajusta o que precisa.
const mockEnv: any = {};
jest.mock('../config/env', () => ({ get env() { return mockEnv; } }));

jest.mock('nodemailer', () => ({
  __esModule: true,
  default: { createTransport: () => ({ sendMail: async () => ({}), verify: async () => true }) },
}));

const mockCreateClient = jest.fn();
jest.mock('ldapjs', () => ({
  __esModule: true,
  default: { createClient: (...args: unknown[]) => mockCreateClient(...args) },
}));

import {
  assertSafeTargetUrl,
  classifyTargetAddress,
  createSafeLookup,
  isWebhookTargetError,
  WEBHOOK_TARGET_MESSAGES,
  WebhookTargetError,
} from '../utils/ssrfGuard';
import {
  parseAllowedTargetNetworks,
  parseBoundedInt,
  resolveWebhookTargetPolicy,
  resolveWebhookWorkerSettings,
} from '../config/webhookSettings';
import {
  sendHttpRequest,
  WEBHOOK_SECRET_UNREADABLE_MESSAGE,
  webhookRedirectMessage,
  WebhookHttpClientService,
  WebhookSecretError,
} from '../services/WebhookHttpClientService';
import { WebhookSecretCryptoService } from '../services/WebhookSecretCryptoService';
import { WebhookDeliveryService, WEBHOOK_STUCK_IN_FLIGHT_MESSAGE } from '../services/WebhookDeliveryService';
import { parseFilterConditions, WebhookSubscriptionService } from '../services/WebhookSubscriptionService';
import {
  MAX_EVENT_PROCESSING_FAILURES,
  WEBHOOK_SUBSCRIPTION_INACTIVE_MESSAGE,
  WebhookDispatcherWorker,
} from '../services/WebhookDispatcherWorker';
import { WebhookRetryService } from '../services/WebhookRetryService';
import { WebhookController, WEBHOOK_INTERNAL_ERROR } from '../api/controllers/WebhookController';
import { AuthController } from '../api/controllers/AuthController';
import { ApprovalService } from '../services/ApprovalService';
import { SecurityController } from '../api/controllers/SecurityController';
import { LDAP_URL_INVALID_MESSAGE, LdapService } from '../services/LdapService';
import type { HttpDispatchResult } from '../types/webhook.types';

// ─── Utilitários do teste ────────────────────────────────────────────────────

type Handler = unknown | ((call: MockCall) => unknown);
type Spec = Partial<Record<string, Partial<Record<Op, Handler>>>>;

const DEFAULTS: Record<Op, unknown> = { first: undefined, update: 1, insert: [101], del: 0, list: [] };

function setDb(spec: Spec): void {
  mockHandler = (call) => {
    const entry = spec[call.table]?.[call.op];
    if (entry === undefined) return DEFAULTS[call.op];
    return typeof entry === 'function' ? (entry as (c: MockCall) => unknown)(call) : entry;
  };
}

const writes = (table: string, op?: Op) =>
  mockCalls.filter((c) => c.table === table && (op ? c.op === op : c.op !== 'first' && c.op !== 'list'));
const hasCall = (call: MockCall, name: string, ...args: unknown[]) =>
  call.chain.some((c) => c[0] === name && args.every((arg, i) => JSON.stringify(c[i + 1]) === JSON.stringify(arg)));

/** Executa o callback de um `where(function () { ... })` do knex e devolve as condições. */
function expandWhere(fn: (this: any) => void): unknown[] {
  const calls: unknown[] = [];
  const recorder: any = {};
  for (const name of ['where', 'orWhere', 'andWhere']) {
    recorder[name] = (...args: unknown[]) => {
      calls.push([name, ...args.map((a) => (typeof a === 'function' ? expandWhere(a as any) : a))]);
      return recorder;
    };
  }
  fn.call(recorder);
  return calls;
}

function mockRes() {
  const res: any = { statusCode: 200, body: undefined, headers: {} as Record<string, string>, locals: {} };
  res.status = (code: number) => { res.statusCode = code; return res; };
  res.json = (body: unknown) => { res.body = body; return res; };
  res.setHeader = (name: string, value: string) => { res.headers[name] = value; };
  return res;
}

function mockReq(extra: Record<string, unknown> = {}): any {
  return {
    params: {}, query: {}, body: {}, headers: { 'x-business-unit-id': '1' }, ip: '10.0.0.1',
    method: 'POST', originalUrl: '/api/teste', get: () => 'jest', user: { id: 7 }, ...extra,
  };
}

/** env.ts real, sem carregar o .env do disco (dotenv simulado). */
function loadRealEnvModule(): typeof import('../config/env') {
  let mod: any;
  jest.isolateModules(() => {
    jest.doMock('dotenv', () => ({ __esModule: true, default: { config: () => ({ parsed: {} }) }, config: () => ({ parsed: {} }) }));
    mod = jest.requireActual('../config/env');
  });
  return mod;
}

const BASE_ENV: NodeJS.ProcessEnv = {
  DB_HOST: 'localhost', DB_PORT: '3306', DB_USER: 'u', DB_NAME: 'n',
  JWT_SECRET: 'x', JWT_EXPIRES_IN: '15m', REFRESH_TOKEN_SECRET: 'y', REFRESH_TOKEN_EXPIRES_IN: '7d',
};

// Chave de teste (nunca a do .env): 32 bytes em hex.
const TEST_KEY = 'ab'.repeat(32);
const ENV_KEYS = [
  'WEBHOOK_ALLOW_PRIVATE_TARGETS', 'WEBHOOK_ALLOWED_TARGET_NETWORKS', 'WEBHOOK_ENCRYPTION_KEY',
  'WEBHOOK_WORKER_ENABLED', 'WEBHOOK_WORKER_INTERVAL_MS', 'WEBHOOK_WORKER_BATCH_SIZE', 'WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS',
];

function resetEnv(): void {
  for (const key of ENV_KEYS) delete process.env[key];
  process.env.WEBHOOK_ENCRYPTION_KEY = TEST_KEY;
  for (const key of Object.keys(mockEnv)) delete mockEnv[key];
  Object.assign(mockEnv, {
    app_frontend: { url: 'https://app.exemplo.com.br/' },
    security: { exposePasswordResetToken: false, exposeApprovalToken: false },
    smtp: { host: '', port: 587, user: '', password: '', fromEmail: 'no-reply@x', fromName: 'X', tlsRejectUnauthorized: true },
    ldap: { url: '', baseDn: '', bindDn: '', bindPassword: '', authUsername: 'svc@corp', authPassword: 'auth-env', timeoutMs: 5000, tlsRejectUnauthorized: true, tlsUseSystemCa: false, tlsCaPem: '', tlsServerName: '', tlsSkipHostnameCheck: false },
    app: { env: 'test', isProduction: false, isDevelopmentLike: true },
  });
}

const PUBLIC_URL = 'https://93.184.216.34/hook';

function makeSub(overrides: Record<string, unknown> = {}) {
  return {
    id: 10, business_unit_id: 1, name: 'sub', event_type: 'ciclo.criado', status_filter: null, filter_json: null,
    target_url: PUBLIC_URL, http_method: 'POST', headers_json: null,
    secret_encrypted: WebhookSecretCryptoService.encrypt('s3cr3t'), signature_algorithm: 'HMAC-SHA256',
    is_active: 1, timeout_ms: 10000, max_retries: 5, retry_strategy_json: null, deleted_at: null,
    ...overrides,
  };
}

function makeDelivery(overrides: Record<string, unknown> = {}) {
  return {
    id: 50, subscription_id: 10, business_unit_id: 1, domain_event_id: 9, event_id: 'evt-1', event_type: 'ciclo.criado',
    payload_json: '{"eventId":"evt-1"}', payload_schema_version: '1.0', status: 'PENDING', attempts_count: 0,
    next_retry_at: null, correlation_id: null, idempotency_key: 'evt-1_10',
    ...overrides,
  };
}

function httpResult(overrides: Partial<HttpDispatchResult> = {}): HttpDispatchResult {
  return {
    responseStatus: 202, requestHeadersMasked: {}, responseHeaders: {}, responseBodyTruncated: '',
    durationMs: 5, retryAfterMs: null, errorMessage: null, ...overrides,
  };
}

/** Dublê do `http.request`: devolve um pedido falso e entrega o callback ao teste. */
class FakeClientRequest extends EventEmitter {
  body: string | undefined;
  destroyedWith: unknown = null;
  end(body?: string) { this.body = body; }
  destroy(err?: unknown) {
    this.destroyedWith = err ?? true;
    if (err) setImmediate(() => this.emit('error', err));
    return this;
  }
}

function spyHttpRequest(onRequest: (req: FakeClientRequest, url: URL, options: any, cb: (res: any) => void) => void) {
  const created: Array<{ req: FakeClientRequest; url: URL; options: any }> = [];
  const spy = jest.spyOn(http, 'request').mockImplementation(((url: URL, options: any, cb: (res: any) => void) => {
    const req = new FakeClientRequest();
    created.push({ req, url, options });
    setImmediate(() => onRequest(req, url, options, cb));
    return req as any;
  }) as any);
  return { spy, created };
}

function fakeResponse(statusCode: number, headers: Record<string, string> = {}) {
  const res: any = new PassThrough();
  res.statusCode = statusCode;
  res.headers = headers;
  return res;
}

beforeEach(() => {
  mockCalls.length = 0;
  mockEvents.length = 0;
  setDb({});
  resetEnv();
  mockCreateClient.mockReset();
  jest.restoreAllMocks();
  jest.spyOn(console, 'error').mockImplementation(() => undefined);
  jest.spyOn(console, 'warn').mockImplementation(() => undefined);
  jest.spyOn(console, 'log').mockImplementation(() => undefined);
});

afterAll(() => {
  for (const key of ENV_KEYS) delete process.env[key];
  WebhookDispatcherWorker.stop();
});

// ─── Item 1 (96): destinos internos bloqueados por padrão ─────────────────────

describe('item 1 — SSRF: loopback, redes privadas, CGNAT e IPv6 equivalentes bloqueados por padrão', () => {
  it.each([
    ['127.0.0.1'], ['127.255.0.9'], ['10.1.2.3'], ['172.16.0.1'], ['172.31.255.254'], ['192.168.0.10'], ['100.64.0.1'], ['100.127.255.1'],
    ['::1'], ['fc00::1'], ['fd12:3456::1'], ['fec0::1'], ['::ffff:127.0.0.1'], ['::ffff:7f00:1'], ['::ffff:10.0.0.1'], ['0:0:0:0:0:ffff:c0a8:0101'],
  ])('%s é interno', (ip) => {
    expect(classifyTargetAddress(ip)).toBe('internal');
  });

  it.each([
    ['0.0.0.0'], ['0.1.2.3'], ['169.254.169.254'], ['224.0.0.1'], ['255.255.255.255'], ['::'], ['fe80::1'], ['febf::1'], ['ff02::1'],
    ['::ffff:169.254.169.254'], ['::ffff:a9fe:a9fe'],
  ])('%s é bloqueado sempre', (ip) => {
    expect(classifyTargetAddress(ip)).toBe('never');
  });

  it.each([['8.8.8.8'], ['172.32.0.1'], ['172.15.255.255'], ['100.128.0.1'], ['100.63.255.255'], ['2001:4860:4860::8888'], ['93.184.216.34']])(
    '%s é permitido',
    (ip) => {
      expect(classifyTargetAddress(ip)).toBe('allowed');
    },
  );

  it('WEBHOOK_ALLOW_PRIVATE_TARGETS=true libera os internos, nunca os bloqueados de sempre', () => {
    process.env.WEBHOOK_ALLOW_PRIVATE_TARGETS = 'true';
    expect(classifyTargetAddress('127.0.0.1')).toBe('allowed');
    expect(classifyTargetAddress('::1')).toBe('allowed');
    expect(classifyTargetAddress('169.254.169.254')).toBe('never');
    process.env.WEBHOOK_ALLOW_PRIVATE_TARGETS = 'false';
    expect(classifyTargetAddress('127.0.0.1')).toBe('internal');
  });

  it('WEBHOOK_ALLOWED_TARGET_NETWORKS libera só as redes da lista (IP sozinho = /32)', () => {
    process.env.WEBHOOK_ALLOWED_TARGET_NETWORKS = '10.0.5.0/24; 192.168.1.20 fd00::/8';
    expect(classifyTargetAddress('10.0.5.77')).toBe('allowed');
    expect(classifyTargetAddress('10.0.6.1')).toBe('internal');
    expect(classifyTargetAddress('192.168.1.20')).toBe('allowed');
    expect(classifyTargetAddress('192.168.1.21')).toBe('internal');
    expect(classifyTargetAddress('fd00::5')).toBe('allowed');
    expect(classifyTargetAddress('::ffff:10.0.5.9')).toBe('allowed');
    expect(resolveWebhookTargetPolicy().allowedNetworkList).toEqual(['10.0.5.0/24', '192.168.1.20/32', 'fd00::/8']);
    // a lista não libera link-local/metadados
    process.env.WEBHOOK_ALLOWED_TARGET_NETWORKS = '169.254.0.0/16';
    expect(classifyTargetAddress('169.254.169.254')).toBe('never');
  });

  it('parseAllowedTargetNetworks separa os itens inválidos', () => {
    expect(parseAllowedTargetNetworks('10.0.0.0/8, abc, 10.0.0.0/33, ::1/129, 1.2.3.4/x, ,')).toEqual({
      networks: [{ address: '10.0.0.0', prefix: 8, family: 'ipv4' }],
      invalid: ['abc', '10.0.0.0/33', '::1/129', '1.2.3.4/x'],
    });
  });

  it('URL com IP interno: 400 no campo targetUrl com a mensagem do .NET', async () => {
    const err = await assertSafeTargetUrl('http://[::1]:3000/x').catch((e) => e);
    expect(isWebhookTargetError(err)).toBe(true);
    expect(err).toMatchObject({ status: 400, message: WEBHOOK_TARGET_MESSAGES.ipInterno, details: [{ field: 'targetUrl', message: WEBHOOK_TARGET_MESSAGES.ipInterno }] });
    await expect(assertSafeTargetUrl('http://2130706433/x')).rejects.toThrow(WEBHOOK_TARGET_MESSAGES.ipInterno); // 127.0.0.1 em decimal
  });

  it('nome que resolve para rede privada (DNS dublê): bloqueado; metadados primeiro com a mensagem antiga', async () => {
    const lookup = jest.spyOn(dns.promises, 'lookup');
    lookup.mockResolvedValueOnce([{ address: '93.184.216.34', family: 4 }, { address: '192.168.0.10', family: 4 }] as any);
    await expect(assertSafeTargetUrl('https://interno.exemplo/x')).rejects.toThrow(WEBHOOK_TARGET_MESSAGES.hostInterno('interno.exemplo'));
    lookup.mockResolvedValueOnce([{ address: '10.0.0.1', family: 4 }, { address: '169.254.169.254', family: 4 }] as any);
    await expect(assertSafeTargetUrl('https://meta.exemplo/x')).rejects.toThrow(WEBHOOK_TARGET_MESSAGES.hostBloqueado('meta.exemplo'));
    lookup.mockResolvedValueOnce([{ address: '93.184.216.34', family: 4 }] as any);
    await expect(assertSafeTargetUrl('https://publico.exemplo/x')).resolves.toBeUndefined();
  });

  it('env.ts: rede inválida recusa a subida; as válidas e a liberação ficam na configuração', () => {
    const { validateEnv, EnvValidationError } = loadRealEnvModule();
    expect(() => validateEnv({ ...BASE_ENV, WEBHOOK_ALLOWED_TARGET_NETWORKS: '10.0.0.0/8, rede-x' })).toThrow(EnvValidationError);
    try {
      validateEnv({ ...BASE_ENV, WEBHOOK_ALLOWED_TARGET_NETWORKS: 'rede-x' });
    } catch (err: any) {
      expect(err.issues).toContain('WEBHOOK_ALLOWED_TARGET_NETWORKS: "rede-x" nao e IP nem rede (CIDR).');
    }
    const config = validateEnv({ ...BASE_ENV, WEBHOOK_ALLOW_PRIVATE_TARGETS: 'true', WEBHOOK_ALLOWED_TARGET_NETWORKS: '10.0.5.20' });
    expect(config.webhook.allowPrivateTargets).toBe(true);
    expect(config.webhook.allowedTargetNetworks).toEqual(['10.0.5.20/32']);
    expect(validateEnv({ ...BASE_ENV }).webhook.allowPrivateTargets).toBe(false);
  });
});

// ─── Item 2 (95): redirecionamento e DNS trocado ──────────────────────────────

describe('item 2 — SSRF: sem seguir redirecionamento e conexão só no endereço conferido', () => {
  const baseParams = () => ({
    targetUrl: PUBLIC_URL, httpMethod: 'POST', headersJson: null,
    secretEncrypted: WebhookSecretCryptoService.encrypt('s3cr3t'), signatureAlgorithm: 'HMAC-SHA256', timeoutMs: 5000,
    payloadJson: '{"eventId":"evt-1"}', eventId: 'evt-1', eventType: 'ciclo.criado', schemaVersion: '1.0',
    correlationId: null, idempotencyKey: 'evt-1_10', occurredAt: '2026-11-30T12:00:00.000Z',
  });

  it('lookup seguro: nome que resolve para endereço interno/bloqueado é recusado antes de conectar', (done) => {
    jest.spyOn(dns, 'lookup').mockImplementation(((_h: string, _o: any, cb: any) => cb(null, [{ address: '10.0.0.5', family: 4 }])) as any);
    createSafeLookup()('rebind.exemplo', { all: true }, (err: any) => {
      expect(err).toBeInstanceOf(WebhookTargetError);
      expect(err.message).toBe(WEBHOOK_TARGET_MESSAGES.hostInterno('rebind.exemplo'));
      done();
    });
  });

  it('lookup seguro: endereço permitido volta no formato pedido (all ou endereço + família)', (done) => {
    jest.spyOn(dns, 'lookup').mockImplementation(((_h: string, opts: any, cb: any) => {
      expect(opts.all).toBe(true); // sempre resolve todos para conferir todos
      cb(null, [{ address: '93.184.216.34', family: 4 }]);
    }) as any);
    const lookup = createSafeLookup();
    lookup('publico.exemplo', { all: true }, (err: any, list: any) => {
      expect(err).toBeNull();
      expect(list).toEqual([{ address: '93.184.216.34', family: 4 }]);
      lookup('publico.exemplo', { family: 0 }, (err2: any, address: any, family: any) => {
        expect(err2).toBeNull();
        expect([address, family]).toEqual(['93.184.216.34', 4]);
        done();
      });
    });
  });

  it('3xx não é seguido: uma requisição só, a tentativa falha com o motivo', async () => {
    const transport = jest.spyOn(WebhookHttpClientService, 'transport').mockResolvedValue({
      status: 302, headers: { location: 'http://169.254.169.254/latest/meta-data' }, body: 'moved',
    });
    const result = await WebhookHttpClientService.send(baseParams());
    expect(transport).toHaveBeenCalledTimes(1);
    expect(result.responseStatus).toBe(302);
    expect(result.errorMessage).toBe(webhookRedirectMessage(302));
    expect(WebhookRetryService.isSuccess(result.responseStatus)).toBe(false);
  });

  it('a requisição vai com o lookup seguro, sem agente compartilhado e com Content-Length', async () => {
    const transport = jest.spyOn(WebhookHttpClientService, 'transport').mockResolvedValue({ status: 202, headers: {}, body: '' });
    await WebhookHttpClientService.send({ ...baseParams(), headersJson: JSON.stringify({ Host: 'x', 'Transfer-Encoding': 'chunked', 'X-Api-Key': 'k' }) });
    const request = transport.mock.calls[0][0];
    expect(typeof request.lookup).toBe('function');
    expect(request.method).toBe('POST');
    expect(request.headers['Content-Length']).toBe(String(Buffer.byteLength('{"eventId":"evt-1"}')));
    expect(request.headers['X-Api-Key']).toBe('k');
    expect(request.headers.Host).toBeUndefined();
    expect(request.headers['Transfer-Encoding']).toBeUndefined();
  });

  it('IP literal interno na URL: nada é enviado e nada da resposta é gravado', async () => {
    const transport = jest.spyOn(WebhookHttpClientService, 'transport');
    const result = await WebhookHttpClientService.send({ ...baseParams(), targetUrl: 'http://127.0.0.1:8080/admin' });
    expect(transport).not.toHaveBeenCalled();
    expect(result).toMatchObject({ blockedTarget: true, responseStatus: null, responseBodyTruncated: '', errorMessage: WEBHOOK_TARGET_MESSAGES.ipInterno });
  });

  it('DNS trocado entre a conferência e a conexão: a conexão é recusada no lookup (http.request dublê)', async () => {
    jest.spyOn(dns, 'lookup').mockImplementation(((_h: string, _o: any, cb: any) => cb(null, [{ address: '127.0.0.1', family: 4 }])) as any);
    const { created } = spyHttpRequest((req, url, options) => {
      // o Node chama o lookup do pedido antes de conectar
      options.lookup(url.hostname, { all: true }, (err: any) => { if (err) req.emit('error', err); });
    });
    const result = await WebhookHttpClientService.send({ ...baseParams(), targetUrl: 'http://rebind.exemplo/hook' });
    expect(created).toHaveLength(1);
    expect(created[0].options.agent).toBe(false);
    expect(result).toMatchObject({
      blockedTarget: true, responseStatus: null, responseBodyTruncated: '',
      errorMessage: WEBHOOK_TARGET_MESSAGES.hostInterno('rebind.exemplo'),
    });
  });

  it('sendHttpRequest: 3xx volta como resposta (sem seguir), tempo limite cobre a resposta e o corpo é cortado', async () => {
    const lookup = createSafeLookup();
    spyHttpRequest((_req, _url, _options, cb) => {
      const res = fakeResponse(301, { location: 'http://10.0.0.1/' });
      cb(res);
      res.end('x');
    });
    await expect(sendHttpRequest({ url: new URL('http://publico.exemplo/'), method: 'POST', headers: {}, body: '{}', timeoutMs: 1000, lookup }))
      .resolves.toMatchObject({ status: 301, headers: { location: 'http://10.0.0.1/' }, body: 'x' });

    jest.restoreAllMocks();
    const { created } = spyHttpRequest(() => undefined); // nunca responde
    const err = await sendHttpRequest({ url: new URL('http://lento.exemplo/'), method: 'POST', headers: {}, body: '{}', timeoutMs: 20, lookup }).catch((e) => e);
    expect(err.name).toBe('AbortError');
    expect(created[0].req.destroyedWith).toBe(err);

    jest.restoreAllMocks();
    let response: any;
    spyHttpRequest((_req, _url, _options, cb) => {
      response = fakeResponse(500);
      jest.spyOn(response, 'destroy');
      cb(response);
      response.write(Buffer.alloc(60 * 1024, 'a'));
    });
    const big = await sendHttpRequest({ url: new URL('http://grande.exemplo/'), method: 'POST', headers: {}, body: '{}', timeoutMs: 1000, lookup });
    expect(big.status).toBe(500);
    expect(response.destroy).toHaveBeenCalled();
  });

  it('corpo da resposta continua cortado em 10 KB com a marca', async () => {
    jest.spyOn(WebhookHttpClientService, 'transport').mockResolvedValue({ status: 500, headers: {}, body: 'b'.repeat(20_000) });
    const result = await WebhookHttpClientService.send(baseParams());
    expect(result.responseBodyTruncated).toBe('b'.repeat(10 * 1024) + '...[truncated]');
  });

  it('falha de rede continua "fetch failed"; GET com corpo continua o erro do fetch', async () => {
    jest.spyOn(WebhookHttpClientService, 'transport').mockRejectedValue(Object.assign(new Error('connect ECONNREFUSED 93.184.216.34:443'), { code: 'ECONNREFUSED' }));
    expect((await WebhookHttpClientService.send(baseParams())).errorMessage).toBe('fetch failed');
    expect((await WebhookHttpClientService.send({ ...baseParams(), httpMethod: 'get' })).errorMessage).toBe('Request with GET/HEAD method cannot have body.');
  });
});

// ─── Item 3 (93): reserva atômica ─────────────────────────────────────────────

describe('item 3 — reserva atômica da entrega (mesmo protocolo do .NET)', () => {
  it('markInFlight: UPDATE condicional (PENDING ou RETRY_SCHEDULED vencida) + linhas afetadas', async () => {
    const now = new Date('2026-11-30T15:00:00Z');
    setDb({ webhook_deliveries: { update: 1 } });
    await expect(WebhookDeliveryService.markInFlight(50, now)).resolves.toBe(true);
    const update = writes('webhook_deliveries', 'update')[0];
    expect(update.payload).toEqual({ status: 'IN_FLIGHT', updated_at: now });
    expect(hasCall(update, 'where', { id: 50 })).toBe(true);
    const condition = update.chain.find((c) => c[0] === 'andWhere')![1] as any;
    expect(expandWhere(condition)).toEqual([
      ['where', { status: 'PENDING' }],
      ['orWhere', [['where', { status: 'RETRY_SCHEDULED' }], ['andWhere', 'next_retry_at', '<=', now]]],
    ]);

    setDb({ webhook_deliveries: { update: 0 } });
    await expect(WebhookDeliveryService.markInFlight(50, now)).resolves.toBe(false);
  });

  it('dois despachantes com o mesmo retrato: só um reserva e envia', async () => {
    const row = makeDelivery({ status: 'PENDING' });
    setDb({
      webhook_deliveries: {
        list: () => [{ ...row }],
        first: () => ({ ...row }),
        update: (call: MockCall) => {
          const payload = call.payload as any;
          if (payload.status === 'IN_FLIGHT') {
            if (row.status !== 'PENDING') return 0;
            row.status = 'IN_FLIGHT';
            return 1;
          }
          row.status = payload.status;
          return 1;
        },
      },
      webhook_subscriptions: { first: makeSub() },
    });
    const send = jest.spyOn(WebhookHttpClientService, 'send').mockResolvedValue(httpResult({ responseStatus: 202 }));

    const [a, b] = await Promise.all([
      WebhookDispatcherWorker.dispatchPendingDeliveries(20),
      WebhookDispatcherWorker.dispatchPendingDeliveries(20),
    ]);

    expect(send).toHaveBeenCalledTimes(1);
    expect(a + b).toBe(1);
    expect(writes('webhook_delivery_attempts', 'insert')).toHaveLength(1);
    expect(row.status).toBe('DELIVERED');
  });

  it('reserva perdida: nada é lido, enviado nem gravado', async () => {
    setDb({ webhook_deliveries: { update: 0 } });
    const send = jest.spyOn(WebhookHttpClientService, 'send');
    await expect(WebhookDispatcherWorker.dispatchDelivery(makeDelivery())).resolves.toBe(false);
    expect(send).not.toHaveBeenCalled();
    expect(mockCalls.filter((c) => c.table === 'webhook_subscriptions')).toHaveLength(0);
  });
});

// ─── Item 4 (94): entrega presa em IN_FLIGHT ──────────────────────────────────

describe('item 4 — entrega presa em IN_FLIGHT volta para RETRY_SCHEDULED', () => {
  it('recoverStuckInFlight: IN_FLIGHT reservada antes do limite → RETRY_SCHEDULED vencida agora', async () => {
    const now = new Date('2026-11-30T15:00:00Z');
    const cutoff = new Date(now.getTime() - 600_000);
    setDb({ webhook_deliveries: { update: 3 } });
    await expect(WebhookDeliveryService.recoverStuckInFlight(cutoff, now)).resolves.toBe(3);
    const update = writes('webhook_deliveries', 'update')[0];
    expect(hasCall(update, 'where', { status: 'IN_FLIGHT' })).toBe(true);
    expect(hasCall(update, 'andWhere', 'updated_at', '<', cutoff)).toBe(true);
    expect(update.payload).toEqual({ status: 'RETRY_SCHEDULED', next_retry_at: now, last_error: WEBHOOK_STUCK_IN_FLIGHT_MESSAGE, updated_at: now });
  });

  it('cada ciclo recupera com WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS (padrão 10 min; mínimo 1 min)', async () => {
    const recover = jest.spyOn(WebhookDeliveryService, 'recoverStuckInFlight').mockResolvedValue(0);
    jest.spyOn(WebhookDispatcherWorker, 'processNewEvents').mockResolvedValue(0);
    jest.spyOn(WebhookDispatcherWorker, 'dispatchPendingDeliveries').mockResolvedValue(0);

    const before = Date.now();
    await WebhookDispatcherWorker.runCycle();
    let [cutoff, now] = recover.mock.calls[0];
    expect(now!.getTime() - cutoff.getTime()).toBe(600_000);
    expect(now!.getTime()).toBeGreaterThanOrEqual(before);

    process.env.WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS = '120000';
    await WebhookDispatcherWorker.runCycle();
    [cutoff, now] = recover.mock.calls[1];
    expect(now!.getTime() - cutoff.getTime()).toBe(120_000);

    process.env.WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS = '5';
    await WebhookDispatcherWorker.runCycle();
    [cutoff, now] = recover.mock.calls[2];
    expect(now!.getTime() - cutoff.getTime()).toBe(60_000);
  });

  it('falha na recuperação não impede as fases A e B', async () => {
    jest.spyOn(WebhookDeliveryService, 'recoverStuckInFlight').mockRejectedValue(new Error('lock wait timeout'));
    const phaseA = jest.spyOn(WebhookDispatcherWorker, 'processNewEvents').mockResolvedValue(0);
    const phaseB = jest.spyOn(WebhookDispatcherWorker, 'dispatchPendingDeliveries').mockResolvedValue(0);
    await WebhookDispatcherWorker.runCycle();
    expect(phaseA).toHaveBeenCalled();
    expect(phaseB).toHaveBeenCalled();
  });
});

// ─── Item 5 (104): qualquer 2xx é sucesso ─────────────────────────────────────

describe('item 5 — 200–299 (e 409) contam como entregue', () => {
  it.each([[200], [201], [202], [204], [299], [409]])('%i é sucesso', (status) => {
    expect(WebhookRetryService.isSuccess(status)).toBe(true);
    expect(WebhookRetryService.shouldRetry(status, 1, 5)).toBe(false);
  });

  it.each([[199], [300], [302], [404], [500], [null]])('%s não é sucesso', (status) => {
    expect(WebhookRetryService.isSuccess(status as number | null)).toBe(false);
  });

  it('despachante: receptor que responde 200 marca DELIVERED (antes reenviava até DEAD_LETTER)', async () => {
    setDb({ webhook_deliveries: { update: 1, first: makeDelivery() }, webhook_subscriptions: { first: makeSub() } });
    jest.spyOn(WebhookHttpClientService, 'send').mockResolvedValue(httpResult({ responseStatus: 200 }));
    await WebhookDispatcherWorker.dispatchDelivery(makeDelivery());
    const final = writes('webhook_deliveries', 'update').at(-1)!;
    expect(final.payload).toMatchObject({ status: 'DELIVERED', attempts_count: 1, last_error: null });
  });
});

// ─── Item 6 (101): filter_json "null" e evento que sempre falha ───────────────

describe('item 6 — filter_json "null" não trava; evento que sempre falha não bloqueia o lote', () => {
  it('parseFilterConditions: só objeto filtra; null/lista/número = sem filtro; texto com objeto é lido', () => {
    expect(parseFilterConditions('null')).toBeNull();
    expect(parseFilterConditions('[1,2]')).toBeNull();
    expect(parseFilterConditions('42')).toBeNull();
    expect(parseFilterConditions('"abc"')).toBeNull();
    expect(parseFilterConditions('{mal formado')).toBeNull();
    expect(parseFilterConditions('  ')).toBeNull();
    expect(parseFilterConditions('{"projetoId":1}')).toEqual({ projetoId: 1 });
    expect(parseFilterConditions(JSON.stringify('{"projetoId":1}'))).toEqual({ projetoId: 1 });
  });

  it('resolveForDispatch com filter_json "null": não lança e a assinatura recebe o evento', async () => {
    setDb({ webhook_subscriptions: { list: [makeSub({ filter_json: 'null' })] } });
    await expect(WebhookSubscriptionService.resolveForDispatch('ciclo.criado', 1, { projetoId: 1 })).resolves.toHaveLength(1);
  });

  it(`evento que sempre falha: depois de ${MAX_EVENT_PROCESSING_FAILURES} falhas seguidas vira ERROR e os outros seguem`, async () => {
    const events = [
      { id: 9001, event_id: 'evt-ruim', event_type: 'ciclo.criado', business_unit_id: 1, payload_json: '{"eventId":"evt-ruim","data":{}}', correlation_id: null, schema_version: '1.0' },
      { id: 9002, event_id: 'evt-bom', event_type: 'ciclo.criado', business_unit_id: 1, payload_json: '{"eventId":"evt-bom","data":{}}', correlation_id: null, schema_version: '1.0' },
    ];
    setDb({ domain_events: { list: events } });
    // o primeiro evento de cada lote lança sempre; o segundo funciona
    let call = 0;
    jest.spyOn(WebhookSubscriptionService, 'resolveForDispatch').mockImplementation(async () => {
      call += 1;
      if (call % 2 === 1) throw new Error('falha permanente no evento');
      return [];
    });

    for (let cycle = 1; cycle < MAX_EVENT_PROCESSING_FAILURES; cycle += 1) {
      await WebhookDispatcherWorker.processNewEvents(20);
    }
    const errorWrites = () => writes('domain_events', 'update').filter((c) => (c.payload as any).status === 'ERROR');
    expect(errorWrites()).toHaveLength(0);
    // o evento bom foi processado em todos os ciclos
    expect(writes('domain_events', 'update').filter((c) => hasCall(c, 'where', { id: 9002 }))).toHaveLength(MAX_EVENT_PROCESSING_FAILURES - 1);

    await WebhookDispatcherWorker.processNewEvents(20);
    expect(errorWrites()).toHaveLength(1);
    const marked = errorWrites()[0];
    expect(hasCall(marked, 'where', { id: 9001 })).toBe(true);
    expect(marked.payload).toMatchObject({ status: 'ERROR', processed_at: expect.any(Date) });
    expect((marked.payload as any).error_message).toContain('falha permanente no evento');
  });
});

// ─── Item 7 (102): variáveis do despachante ───────────────────────────────────

describe('item 7 — intervalo e lote com mínimo/máximo e padrão quando inválidos', () => {
  it('parseBoundedInt', () => {
    expect(parseBoundedInt(undefined, 5000, 1000, 10_000)).toBe(5000);
    expect(parseBoundedInt('', 5000, 1000, 10_000)).toBe(5000);
    expect(parseBoundedInt('abc', 5000, 1000, 10_000)).toBe(5000);
    expect(parseBoundedInt('0', 5000, 1000, 10_000)).toBe(5000);
    expect(parseBoundedInt('-3', 5000, 1000, 10_000)).toBe(5000);
    expect(parseBoundedInt('1e3', 5000, 1000, 10_000)).toBe(5000);
    expect(parseBoundedInt('0x10', 5000, 1000, 10_000)).toBe(5000);
    expect(parseBoundedInt(' 2500 ', 5000, 1000, 10_000)).toBe(2500);
    expect(parseBoundedInt('10', 5000, 1000, 10_000)).toBe(1000);
    expect(parseBoundedInt('99999999', 5000, 1000, 10_000)).toBe(10_000);
  });

  it('resolveWebhookWorkerSettings: padrões 5000/20/600000 e limites', () => {
    expect(resolveWebhookWorkerSettings({})).toEqual({ enabled: false, intervalMs: 5000, batchSize: 20, inFlightTimeoutMs: 600_000 });
    expect(resolveWebhookWorkerSettings({ WEBHOOK_WORKER_ENABLED: 'true', WEBHOOK_WORKER_INTERVAL_MS: 'NaN', WEBHOOK_WORKER_BATCH_SIZE: 'x' }))
      .toMatchObject({ enabled: true, intervalMs: 5000, batchSize: 20 });
    expect(resolveWebhookWorkerSettings({ WEBHOOK_WORKER_INTERVAL_MS: '1', WEBHOOK_WORKER_BATCH_SIZE: '100000' }))
      .toMatchObject({ intervalMs: 1000, batchSize: 500 });
  });

  it('start(): intervalo inválido usa 5000 ms (antes setInterval com NaN = 1 ms)', () => {
    const setIntervalSpy = jest.spyOn(global, 'setInterval');
    process.env.WEBHOOK_WORKER_ENABLED = 'true';
    process.env.WEBHOOK_WORKER_INTERVAL_MS = 'abc';
    WebhookDispatcherWorker.start();
    expect(setIntervalSpy).toHaveBeenCalledWith(expect.any(Function), 5000);
    WebhookDispatcherWorker.stop();
  });

  it('runCycle(): lote inválido usa 20 (antes .limit(NaN) = sem limite)', async () => {
    process.env.WEBHOOK_WORKER_BATCH_SIZE = 'muitos';
    jest.spyOn(WebhookDeliveryService, 'recoverStuckInFlight').mockResolvedValue(0);
    const phaseA = jest.spyOn(WebhookDispatcherWorker, 'processNewEvents').mockResolvedValue(0);
    const phaseB = jest.spyOn(WebhookDispatcherWorker, 'dispatchPendingDeliveries').mockResolvedValue(0);
    await WebhookDispatcherWorker.runCycle();
    expect(phaseA).toHaveBeenCalledWith(20);
    expect(phaseB).toHaveBeenCalledWith(20);
  });

  it('env.ts: valor inválido não derruba a subida e vira o padrão/limite', () => {
    const { validateEnv } = loadRealEnvModule();
    const config = validateEnv({ ...BASE_ENV, WEBHOOK_WORKER_INTERVAL_MS: 'abc', WEBHOOK_WORKER_BATCH_SIZE: '0', WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS: '1' });
    expect(config.webhook).toMatchObject({ workerIntervalMs: 5000, workerBatchSize: 20, workerInFlightTimeoutMs: 60_000 });
  });
});

// ─── Item 8 (103): segredo que não decifra ────────────────────────────────────

describe('item 8 — segredo que não decifra: letra morta na hora, sem novas tentativas', () => {
  it('send() lança WebhookSecretError (chave ausente ou segredo corrompido) sem chamar o transporte', async () => {
    const transport = jest.spyOn(WebhookHttpClientService, 'transport');
    const params = {
      targetUrl: PUBLIC_URL, httpMethod: 'POST', headersJson: null, secretEncrypted: 'corrompido', signatureAlgorithm: 'HMAC-SHA256',
      timeoutMs: 1000, payloadJson: '{}', eventId: 'e', eventType: 't', schemaVersion: '1.0', correlationId: null, idempotencyKey: 'k', occurredAt: 'x',
    };
    await expect(WebhookHttpClientService.send(params)).rejects.toBeInstanceOf(WebhookSecretError);
    const encrypted = WebhookSecretCryptoService.encrypt('s3cr3t');
    delete process.env.WEBHOOK_ENCRYPTION_KEY;
    await expect(WebhookHttpClientService.send({ ...params, secretEncrypted: encrypted })).rejects.toThrow(WEBHOOK_SECRET_UNREADABLE_MESSAGE);
    expect(transport).not.toHaveBeenCalled();
  });

  it('despachante: DEAD_LETTER com o motivo, sem tentativa registrada e sem reagendar', async () => {
    setDb({ webhook_deliveries: { update: 1, first: makeDelivery({ attempts_count: 2 }) }, webhook_subscriptions: { first: makeSub({ secret_encrypted: 'a:b:c' }) } });
    const transport = jest.spyOn(WebhookHttpClientService, 'transport');
    await WebhookDispatcherWorker.dispatchDelivery(makeDelivery());
    expect(transport).not.toHaveBeenCalled();
    expect(writes('webhook_delivery_attempts')).toHaveLength(0);
    const final = writes('webhook_deliveries', 'update').at(-1)!;
    expect(final.payload).toEqual({ status: 'DEAD_LETTER', attempts_count: 2, last_error: WEBHOOK_SECRET_UNREADABLE_MESSAGE });
  });
});

// ─── Item 9 (105): assinatura inativa ─────────────────────────────────────────

describe('item 9 — assinatura inativa não entrega o que estava na fila', () => {
  it('cancela com o motivo e não envia', async () => {
    setDb({ webhook_deliveries: { update: 1, first: makeDelivery() }, webhook_subscriptions: { first: makeSub({ is_active: 0 }) } });
    const send = jest.spyOn(WebhookHttpClientService, 'send');
    await expect(WebhookDispatcherWorker.dispatchDelivery(makeDelivery())).resolves.toBe(true);
    expect(send).not.toHaveBeenCalled();
    expect(writes('webhook_delivery_attempts')).toHaveLength(0);
    expect(writes('webhook_deliveries', 'update').at(-1)!.payload).toEqual({
      status: 'CANCELED', attempts_count: 0, last_error: WEBHOOK_SUBSCRIPTION_INACTIVE_MESSAGE,
    });
  });

  it('destino bloqueado na conexão (DNS trocado): FAILED definitivo, tentativa registrada sem resposta', async () => {
    setDb({ webhook_deliveries: { update: 1, first: makeDelivery() }, webhook_subscriptions: { first: makeSub() } });
    jest.spyOn(WebhookHttpClientService, 'send').mockResolvedValue(httpResult({
      responseStatus: null, blockedTarget: true, errorMessage: WEBHOOK_TARGET_MESSAGES.hostInterno('x'),
    }));
    await WebhookDispatcherWorker.dispatchDelivery(makeDelivery());
    const attempt = writes('webhook_delivery_attempts', 'insert')[0].payload as any;
    expect(attempt).toMatchObject({ response_status: null, response_body_truncated: null, error_message: WEBHOOK_TARGET_MESSAGES.hostInterno('x') });
    expect(writes('webhook_deliveries', 'update').at(-1)!.payload).toEqual({
      status: 'FAILED', attempts_count: 1, last_error: WEBHOOK_TARGET_MESSAGES.hostInterno('x'),
    });
  });
});

// ─── Item 10 (106): reprocessar zera as tentativas ────────────────────────────

describe('item 10 — reprocessar zera a contagem de tentativas', () => {
  it('DEAD_LETTER → PENDING com attempts_count 0, condicional à situação', async () => {
    setDb({ webhook_deliveries: { first: { id: 50, business_unit_id: 1, status: 'DEAD_LETTER', attempts_count: 5 }, update: 1 } });
    await expect(WebhookDeliveryService.reprocess(50, 1)).resolves.toBe(true);
    const update = writes('webhook_deliveries', 'update')[0];
    expect(update.payload).toMatchObject({ status: 'PENDING', attempts_count: 0, next_retry_at: null, last_error: null });
    expect(hasCall(update, 'whereIn', 'status', ['FAILED', 'DEAD_LETTER'])).toBe(true);
    expect(hasCall(update, 'where', { id: 50, business_unit_id: 1 })).toBe(true);
  });

  it('a situação mudou entre a leitura e a gravação (0 linhas) → false (a rota responde 404)', async () => {
    setDb({ webhook_deliveries: { first: { id: 50, business_unit_id: 1, status: 'FAILED' }, update: 0 } });
    await expect(WebhookDeliveryService.reprocess(50, 1)).resolves.toBe(false);
  });

  it('o histórico de tentativas sai na ordem de gravação (a numeração recomeça depois do reprocessamento)', async () => {
    setDb({ webhook_deliveries: { first: { id: 50, business_unit_id: 1 } }, webhook_delivery_attempts: { list: [] } });
    await WebhookDeliveryService.getById(50, 1);
    const attempts = mockCalls.find((c) => c.table === 'webhook_delivery_attempts')!;
    expect(hasCall(attempts, 'orderBy', 'id', 'asc')).toBe(true);
  });

  it('depois do reprocessamento a entrega tem todas as max_retries de novo', async () => {
    setDb({ webhook_deliveries: { update: 1, first: makeDelivery({ attempts_count: 0 }) }, webhook_subscriptions: { first: makeSub({ max_retries: 5 }) } });
    jest.spyOn(WebhookHttpClientService, 'send').mockResolvedValue(httpResult({ responseStatus: 500 }));
    await WebhookDispatcherWorker.dispatchDelivery(makeDelivery({ attempts_count: 5 })); // retrato velho (antes do reprocessar)
    expect((writes('webhook_delivery_attempts', 'insert')[0].payload as any).attempt_number).toBe(1);
    expect(writes('webhook_deliveries', 'update').at(-1)!.payload).toMatchObject({ status: 'RETRY_SCHEDULED', attempts_count: 1 });
  });
});

// ─── Item 11 (100): targetUrl vazio na alteração ──────────────────────────────

describe('item 11 — alteração com targetUrl vazio/null ou name null: 400 no campo', () => {
  const existing = { id: 5, business_unit_id: 1, name: 'sub', target_url: PUBLIC_URL, is_active: 1, secret_encrypted: 'x' };

  it.each([[''], ['   '], [null], [123]])('targetUrl %p → 400 no campo targetUrl, nada gravado', async (targetUrl) => {
    setDb({ webhook_subscriptions: { first: existing } });
    const res = mockRes();
    await WebhookController.updateSubscription(mockReq({ params: { id: '5' }, body: { targetUrl } }), res);
    expect(res.statusCode).toBe(400);
    expect(res.body.error.details).toEqual([{ field: 'targetUrl', message: 'targetUrl é obrigatório.' }]);
    expect(writes('webhook_subscriptions', 'update')).toHaveLength(0);
  });

  it('name null → 400 no campo name (antes o erro do banco em 500)', async () => {
    setDb({ webhook_subscriptions: { first: existing } });
    const res = mockRes();
    await WebhookController.updateSubscription(mockReq({ params: { id: '5' }, body: { name: null } }), res);
    expect(res.statusCode).toBe(400);
    expect(res.body.error.details).toEqual([{ field: 'name', message: 'name é obrigatório.' }]);
  });

  it('sem targetUrl no corpo a URL gravada não é conferida nem trocada', async () => {
    setDb({ webhook_subscriptions: { first: existing } });
    const res = mockRes();
    await WebhookController.updateSubscription(mockReq({ params: { id: '5' }, body: { description: 'nova' } }), res);
    expect(res.statusCode).toBe(200);
    expect(writes('webhook_subscriptions', 'update')[0].payload).not.toHaveProperty('target_url');
  });
});

// ─── Item 12 (97, 98): status pelo erro e sem texto técnico ───────────────────

describe('item 12 — status pelo erro do service e sem texto técnico; sucesso no formato atual', () => {
  const createBody = { name: 'Hook', eventType: 'ciclo.criado', secret: 's3cr3t' };

  it('link-local/metadados na inclusão: 400 no campo targetUrl (antes 500)', async () => {
    const res = mockRes();
    await WebhookController.createSubscription(mockReq({ body: { ...createBody, targetUrl: 'http://169.254.169.254/latest' } }), res);
    expect(res.statusCode).toBe(400);
    expect(res.body.error).toEqual({
      code: 'VALIDATION_ERROR', message: WEBHOOK_TARGET_MESSAGES.ipBloqueado,
      details: [{ field: 'targetUrl', message: WEBHOOK_TARGET_MESSAGES.ipBloqueado }],
    });
    expect(writes('webhook_subscriptions')).toHaveLength(0);
  });

  it.each([
    ['ftp://x/y', WEBHOOK_TARGET_MESSAGES.protocoloInvalido],
    ['sem-esquema', WEBHOOK_TARGET_MESSAGES.urlInvalida],
  ])('alteração com %s: 400 no campo targetUrl', async (targetUrl, message) => {
    setDb({ webhook_subscriptions: { first: { id: 5, business_unit_id: 1 } } });
    const res = mockRes();
    await WebhookController.updateSubscription(mockReq({ params: { id: '5' }, body: { targetUrl } }), res);
    expect(res.statusCode).toBe(400);
    expect(res.body.error.details).toEqual([{ field: 'targetUrl', message }]);
    expect(writes('webhook_subscriptions', 'update')).toHaveLength(0);
  });

  it('erro do banco: 500 com a mensagem genérica, sem o texto do driver', async () => {
    setDb({ webhook_subscriptions: { first: () => { throw Object.assign(new Error("Table 'x.webhook_subscriptions' doesn't exist"), { code: 'ER_NO_SUCH_TABLE', sqlMessage: 'x' }); } } });
    const res = mockRes();
    await WebhookController.listSubscriptions(mockReq(), res);
    expect(res.statusCode).toBe(500);
    expect(res.body.message).toBe(WEBHOOK_INTERNAL_ERROR);
    expect(JSON.stringify(res.body)).not.toContain('ER_NO_SUCH_TABLE');
    expect(JSON.stringify(res.body)).not.toContain("doesn't exist");
  });

  it('erro inesperado (não do driver): também a mensagem genérica', async () => {
    jest.spyOn(WebhookDeliveryService, 'countByStatus').mockRejectedValue(new TypeError("Cannot read properties of undefined (reading 'cnt')"));
    const res = mockRes();
    await WebhookController.getHealth(mockReq(), res);
    expect(res.statusCode).toBe(500);
    expect(res.body.message).toBe(WEBHOOK_INTERNAL_ERROR);
  });

  it('chave de cifra ausente (configuração): 500 com a mensagem da chave, como antes', async () => {
    delete process.env.WEBHOOK_ENCRYPTION_KEY;
    const res = mockRes();
    await WebhookController.createSubscription(mockReq({ body: { ...createBody, targetUrl: PUBLIC_URL } }), res);
    expect(res.statusCode).toBe(500);
    expect(res.body.message).toBe('[WebhookSecretCrypto] WEBHOOK_ENCRYPTION_KEY is not set');
  });

  it('sucesso inalterado: inclusão 201 { success, data } e listagem pelo sendSuccess', async () => {
    setDb({ webhook_subscriptions: { insert: [77], first: { id: 77, name: 'Hook', secret_encrypted: 'x' } } });
    const res = mockRes();
    await WebhookController.createSubscription(mockReq({ body: { ...createBody, targetUrl: PUBLIC_URL } }), res);
    expect(res.statusCode).toBe(201);
    expect(res.body).toEqual({ success: true, data: { id: 77, name: 'Hook', secret_masked: '****' } });

    setDb({ webhook_subscriptions: { first: { cnt: 0 }, list: [] } });
    const list = mockRes();
    await WebhookController.listSubscriptions(mockReq(), list);
    expect(list.statusCode).toBe(200);
    expect(list.body).toMatchObject({ success: true, message: 'Success', data: { data: [], total: 0, page: 1, pageSize: 20 } });
  });
});

// ─── Item 13 (70): cadastro público numa transação ────────────────────────────

describe('item 13 — cadastro público: usuário, solicitação + token e trilha numa transação', () => {
  const body = { name: 'Ana', email: 'ana@x.com', login: 'ana', auth_type: 'ad' };

  it('tudo dentro da transação; e-mail aos aprovadores só depois do commit', async () => {
    setDb({ users: { insert: [31] }, approval_requests: { insert: [21] } });
    const notify = jest.spyOn(ApprovalService, 'notifyApprovers').mockImplementation(async () => { mockEvents.push('email'); });
    const res = mockRes();
    await AuthController.register(mockReq({ body }), res);
    expect(res.statusCode).toBe(201);
    expect(res.body.data.userId).toBe(31);
    const all = mockCalls.filter((c) => c.op !== 'first' && c.op !== 'list');
    expect(all.map((c) => `${c.table}:${c.op}`)).toEqual(['users:insert', 'approval_requests:insert', 'approval_tokens:insert', 'audit_logs:insert']);
    expect(all.every((c) => c.inTrx)).toBe(true);
    expect((writes('approval_tokens', 'insert')[0].payload as any).request_id).toBe(21);
    expect(mockEvents).toEqual(['trx:begin', 'trx:commit', 'email']);
    expect(notify).toHaveBeenCalledWith(31, expect.any(String), 21);
  });

  it('falha no meio (token): nada fica gravado e nenhum e-mail sai', async () => {
    setDb({
      users: { insert: [31] }, approval_requests: { insert: [21] },
      approval_tokens: { insert: () => { throw Object.assign(new Error('Deadlock found'), { code: 'ER_LOCK_DEADLOCK', sqlMessage: 'x' }); } },
    });
    const notify = jest.spyOn(ApprovalService, 'notifyApprovers');
    const res = mockRes();
    await AuthController.register(mockReq({ body }), res);
    expect(mockEvents).toEqual(['trx:begin']); // sem commit: a transação desfaz o usuário e a solicitação
    expect(notify).not.toHaveBeenCalled();
    expect(res.statusCode).toBe(400);
    expect(res.body.message).toBe('Erro ao solicitar cadastro.');
  });
});

// ─── Item 14 (71, 72): aprovação recusa perfil ou BU excluídos ────────────────

describe('item 14 — aprovação recusa perfil ou BU excluídos (400 no campo)', () => {
  const UUID = '0f8fad5b-d9cb-469f-a165-70867728950e';
  const FUTURE = () => new Date(Date.now() + 30 * 60 * 1000);
  const linkDb = (extra: Spec = {}) => setDb({
    approval_tokens: { first: { id: 11, request_id: 21, used_at: null, expires_at: FUTURE() }, update: 1 },
    approval_requests: { first: { id: 21, status: 'PENDENTE', user_id: 31 }, update: 1 },
    users: { first: { id: 31, name: 'Ana', email: 'ana@x.com', status: 'PENDENTE' }, update: 1 },
    roles: { first: { id: 2 } },
    business_units: { first: { id: 3 } },
    ...extra,
  });

  it('link: perfil excluído → 400 no campo role_id, nada gravado; a consulta ignora excluídos', async () => {
    linkDb({ roles: { first: undefined } });
    await expect(ApprovalService.approve(UUID, 2, 3, null)).rejects.toMatchObject({
      status: 400, message: 'Papel não encontrado.', details: [{ field: 'role_id', message: 'Papel não encontrado.' }],
    });
    expect(hasCall(mockCalls.find((c) => c.table === 'roles')!, 'whereNull', 'deleted_at')).toBe(true);
    expect(mockCalls.filter((c) => c.op !== 'first')).toHaveLength(0);
    expect(mockEvents).toEqual([]);
  });

  it('link: BU excluída → 400 no campo business_unit_id', async () => {
    linkDb({ business_units: { first: undefined } });
    await expect(ApprovalService.approve(UUID, 2, 3, null)).rejects.toMatchObject({
      status: 400, details: [{ field: 'business_unit_id', message: 'Business Unit não encontrada.' }],
    });
    expect(hasCall(mockCalls.find((c) => c.table === 'business_units')!, 'whereNull', 'deleted_at')).toBe(true);
    expect(writes('users')).toHaveLength(0);
  });

  it('administrativa: perfil excluído → 400 no campo role_id (antes aceito)', async () => {
    linkDb({ roles: { first: undefined } });
    await expect(ApprovalService.adminApprove(31, 2, 3, 1)).rejects.toMatchObject({
      status: 400, details: [{ field: 'role_id', message: 'Papel não encontrado.' }],
    });
    expect(hasCall(mockCalls.find((c) => c.table === 'roles')!, 'whereNull', 'deleted_at')).toBe(true);
    expect(mockEvents).toEqual([]);
  });

  it('controller do link: o erro sai no campo pelo sendServiceError', async () => {
    linkDb({ roles: { first: undefined } });
    const { ApprovalController } = await import('../api/controllers/ApprovalController');
    const res = mockRes();
    await ApprovalController.approve(mockReq({ params: { token: UUID }, body: { role_id: '2', business_unit_id: '3' } }), res);
    expect(res.statusCode).toBe(400);
    expect(res.body.error.details).toEqual([{ field: 'role_id', message: 'Papel não encontrado.' }]);
  });
});

// ─── Item 15 (75): leitura da senha forte ─────────────────────────────────────

describe('item 15 — GET de segurança lê a senha forte como a troca de senha (só "false" desliga)', () => {
  it.each([['true', true], ['1', true], ['TRUE', true], ['false', false]])('ENFORCE_STRONG_PASSWORD=%s → %s', async (value, expected) => {
    setDb({ system_configs: { list: [{ config_key: 'ENFORCE_STRONG_PASSWORD', config_value: value }] } });
    const res = mockRes();
    await SecurityController.get(mockReq(), res);
    expect(res.body.data.enforce_strong_password).toBe(expected);
  });

  it('sem configuração gravada: ligada', async () => {
    setDb({ system_configs: { list: [] } });
    const res = mockRes();
    await SecurityController.get(mockReq(), res);
    expect(res.body.data.enforce_strong_password).toBe(true);
  });
});

// ─── Item 16 (80): URL LDAP inválida ──────────────────────────────────────────

describe('item 16 — URL LDAP inválida não lança fora do try: erro de regra claro', () => {
  const ldapConfigRows = [
    { config_key: 'LDAP_URL', config_value: 'ldap//sem-esquema' },
    { config_key: 'LDAP_BASE_DN', config_value: 'DC=corp,DC=local' },
    { config_key: 'LDAP_AUTH_USERNAME', config_value: 'svc@corp' },
    { config_key: 'LDAP_AUTH_PASSWORD', config_value: 'pw' },
  ];

  beforeEach(() => {
    mockCreateClient.mockImplementation(() => { throw new TypeError('ldap//sem-esquema is an invalid LDAP url'); });
  });

  it('teste de conexão: { success: false } com a mensagem de regra (sem o texto do ldapjs)', async () => {
    await expect(LdapService.testConnection({ url: 'ldap//sem-esquema', authUsername: 'svc', authPassword: 'pw' } as any))
      .resolves.toEqual({ success: false, error: LDAP_URL_INVALID_MESSAGE });
  });

  it('login AD: falha de conexão com a mensagem de regra (antes o erro do ldapjs subia)', async () => {
    setDb({ system_configs: { list: ldapConfigRows } });
    await expect(LdapService.authenticateAdUser('ana', 'x')).resolves.toMatchObject({
      success: false, stage: 'connect', code: 'LDAP_CONNECTION_ERROR', message: LDAP_URL_INVALID_MESSAGE,
    });
  });

  it('check-ad: 400 com a mensagem de regra (não "usuário não encontrado" nem o texto do ldapjs)', async () => {
    setDb({ system_configs: { list: ldapConfigRows }, users: { first: undefined } });
    await expect(LdapService.findUser('ana')).rejects.toMatchObject({ status: 400, code: 'LDAP_URL_INVALID', message: LDAP_URL_INVALID_MESSAGE });
    const res = mockRes();
    await AuthController.checkAd(mockReq({ body: { login: 'ana' } }), res);
    expect(res.statusCode).toBe(400);
    expect(res.body.message).toBe(LDAP_URL_INVALID_MESSAGE);
    expect(JSON.stringify(res.body)).not.toContain('invalid LDAP url');
  });
});
