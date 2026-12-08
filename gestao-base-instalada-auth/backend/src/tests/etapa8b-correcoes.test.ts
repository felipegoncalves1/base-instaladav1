/**
 * Correções no Node apontadas na etapa 8b da migração para .NET (cadastro público,
 * recuperação de senha, aprovações e configurações SMTP/segurança/LDAP — itens 62 a 80
 * de backend-dotnet/docs/portabilidade.md). Sem banco: o knex é uma cadeia simulada que
 * registra as chamadas (e se foram feitas dentro da transação) e responde por tabela/operação.
 */
import crypto from 'crypto';

type Op = 'first' | 'update' | 'insert' | 'del' | 'list';
interface MockCall { table: string; op: Op; payload?: unknown; chain: unknown[][]; inTrx: boolean }

const mockCalls: MockCall[] = [];
const mockEvents: string[] = [];
let mockHandler: (call: MockCall) => unknown = () => undefined;

jest.mock('../config/db', () => {
  const make = (table: string, inTrx: boolean) => {
    const chain: any = { table, calls: [] as unknown[][] };
    const chainable = ['where', 'whereIn', 'whereNull', 'whereNot', 'whereRaw', 'whereExists', 'andWhere', 'orWhere', 'orderBy', 'select', 'limit', 'leftJoin'];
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

const mockCreateTransport = jest.fn();
jest.mock('nodemailer', () => ({
  __esModule: true,
  default: { createTransport: (...args: unknown[]) => mockCreateTransport(...args) },
}));

import {
  approvalNotificationEmail,
  approvalRequestEmail,
  buildApprovalLinks,
  buildEmailLogRow,
  buildPasswordResetLink,
  escapeHtml,
  htmlToPlainText,
  passwordResetEmail,
  SmtpService,
  smtpTlsRejectUnauthorized,
} from '../services/SmtpService';
import {
  APPROVAL_TOKEN_TTL_HOURS,
  hashOneTimeToken,
  oneTimeTokenLookupValues,
  PASSWORD_RESET_TOKEN_TTL_HOURS,
} from '../utils/oneTimeToken';
import { AuthController, buildCheckAdResponse } from '../api/controllers/AuthController';
import { ApprovalController } from '../api/controllers/ApprovalController';
import { ApprovalService, APPROVAL_VIA_LINK } from '../services/ApprovalService';
import { PasswordChangeService } from '../services/PasswordChangeService';
import { LdapService } from '../services/LdapService';
import { SmtpController } from '../api/controllers/SmtpController';
import { LdapController, readConfigBoolean } from '../api/controllers/LdapController';
import { SecurityController } from '../api/controllers/SecurityController';
import { originalNameUtf8 } from '../api/controllers/AttachmentsController';
import { publicAuthRateLimitKey, rateLimitMiddleware } from '../api/middlewares/httpSecurity';
import { isUsableSubmittedSecret, MASKED_SECRET_PLACEHOLDER } from '../utils/sensitiveData';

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
const auditRows = () => writes('audit_logs', 'insert').map((c) => c.payload as Record<string, any>);
const hasCall = (call: MockCall, name: string, ...args: unknown[]) =>
  call.chain.some((c) => c[0] === name && args.every((arg, i) => JSON.stringify(c[i + 1]) === JSON.stringify(arg)));

function mockRes() {
  const res: any = { statusCode: 200, body: undefined, headers: {} as Record<string, string>, locals: {} };
  res.status = (code: number) => { res.statusCode = code; return res; };
  res.json = (body: unknown) => { res.body = body; return res; };
  res.setHeader = (name: string, value: string) => { res.headers[name] = value; };
  return res;
}

function mockReq(extra: Record<string, unknown> = {}): any {
  return { params: {}, query: {}, body: {}, ip: '10.0.0.1', method: 'POST', originalUrl: '/api/teste', get: () => 'jest', ...extra };
}

const FUTURE = () => new Date(Date.now() + 30 * 60 * 1000);
const UUID = '0f8fad5b-d9cb-469f-a165-70867728950e';

function resetEnv(): void {
  for (const key of Object.keys(mockEnv)) delete mockEnv[key];
  Object.assign(mockEnv, {
    app_frontend: { url: 'https://app.exemplo.com.br/' },
    security: { exposePasswordResetToken: false, exposeApprovalToken: false },
    smtp: { host: '', port: 587, user: '', password: 'senha-env', fromEmail: 'no-reply@x', fromName: 'X', tlsRejectUnauthorized: true },
    ldap: { url: '', baseDn: '', bindDn: 'cn=bind', bindPassword: 'bind-env', authUsername: 'svc@corp', authPassword: 'auth-env', timeoutMs: 5000, tlsRejectUnauthorized: true, tlsUseSystemCa: false, tlsCaPem: '', tlsServerName: '', tlsSkipHostnameCheck: false },
    http: { rateLimitEnabled: true, rateLimitMax: 300, rateLimitWindowMs: 60000, authRateLimitMax: 2, authRateLimitWindowMs: 60000 },
    jwt: { secret: 'teste', refreshSecret: 'teste-refresh', expiresIn: '15m', refreshExpiresIn: '7d' },
    app: { env: 'test', isProduction: false, isDevelopmentLike: true },
  });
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

beforeEach(() => {
  mockCalls.length = 0;
  mockEvents.length = 0;
  setDb({});
  resetEnv();
  mockCreateTransport.mockReset();
  jest.restoreAllMocks();
  jest.spyOn(console, 'error').mockImplementation(() => undefined);
  jest.spyOn(console, 'warn').mockImplementation(() => undefined);
});

// ─── Item 1 (63): HTML do usuário nos e-mails ────────────────────────────────

describe('item 1 — e-mails escapam o que vem do usuário', () => {
  const malicioso = '<a href="https://golpe">Aprovar</a> & \'x\'';

  it('escapeHtml: & < > " \' (acentos ficam como estão)', () => {
    expect(escapeHtml(malicioso)).toBe('&lt;a href=&quot;https://golpe&quot;&gt;Aprovar&lt;/a&gt; &amp; &#39;x&#39;');
    expect(escapeHtml('João Ação')).toBe('João Ação');
    expect(escapeHtml(null)).toBe('');
    expect(htmlToPlainText(`<p>${escapeHtml(malicioso)}</p>`)).toBe(malicioso);
  });

  it('pedido de aprovação: nome, e-mail e login escapados; o texto puro sai com o que foi digitado', () => {
    const email = approvalRequestEmail({
      userName: malicioso,
      userEmail: 'a"b@x.com',
      userLogin: '<script>',
      approveLink: 'https://app/aprovacoes/usuarios?requestId=1&x=2',
      rejectLink: 'https://app/approve/abc?action=reject',
    });
    expect(email.html).not.toContain('<a href="https://golpe">');
    expect(email.html).toContain('<strong>&lt;a href=&quot;https://golpe&quot;&gt;Aprovar&lt;/a&gt; &amp; &#39;x&#39;</strong>');
    expect(email.html).toContain('a&quot;b@x.com');
    expect(email.html).toContain('&lt;script&gt;');
    expect(email.html).toContain('href="https://app/aprovacoes/usuarios?requestId=1&amp;x=2"');
    expect(email.text).toContain(malicioso);
    expect(email.text).not.toContain('&lt;');
    expect(email.templateName).toBe('approval_request');
  });

  it('assunto sem quebra de linha (cabeçalho)', () => {
    const email = approvalRequestEmail({ userName: 'Ana\r\nBcc: x@y', userEmail: '', userLogin: '', approveLink: '', rejectLink: '' });
    expect(email.subject).toBe('[Base Instalada] Aprovar cadastro: Ana Bcc: x@y');
  });

  it('aviso de rejeição: nome e motivo escapados', () => {
    const email = approvalNotificationEmail({ userName: '<b>Ana</b>', approved: false, rejectionReason: '<img src=x onerror=alert(1)>' });
    expect(email.html).toContain('Olá, <strong>&lt;b&gt;Ana&lt;/b&gt;</strong>!');
    expect(email.html).toContain('<p>Motivo: &lt;img src=x onerror=alert(1)&gt;</p>');
    expect(email.templateName).toBe('rejection_notification');
    expect(email.subject).toBe('[Base Instalada] Solicitação de acesso rejeitada');
    expect(approvalNotificationEmail({ userName: 'Ana', approved: true }).templateName).toBe('approval_notification');
  });

  it('redefinição: nome escapado e link escapado no href', () => {
    const email = passwordResetEmail({ userName: '"Ana"', resetLink: 'https://app/reset-password?token=a&b' });
    expect(email.html).toContain('Olá, <strong>&quot;Ana&quot;</strong>!');
    expect(email.html).toContain('href="https://app/reset-password?token=a&amp;b"');
  });

  it('links só de FRONTEND_URL + token codificado', () => {
    expect(buildPasswordResetLink('a b/c?d', 'https://app')).toBe('https://app/reset-password?token=a%20b%2Fc%3Fd');
    expect(buildPasswordResetLink(UUID)).toBe(`https://app.exemplo.com.br/reset-password?token=${UUID}`);
    expect(buildApprovalLinks(9, 'x/../y"', 'https://app')).toEqual({
      approveLink: 'https://app/aprovacoes/usuarios?requestId=9',
      rejectLink: 'https://app/approve/x%2F..%2Fy%22?action=reject',
    });
  });

  it('sendMail manda o texto puro sem as entidades do escape', async () => {
    setDb({ system_configs: { list: [{ config_key: 'SMTP_HOST', config_value: 'smtp.local' }] } });
    const sendMail = jest.fn().mockResolvedValue({});
    mockCreateTransport.mockReturnValue({ sendMail });
    await SmtpService.sendApprovalNotificationEmail({ userEmail: 'a@x', userName: 'Ana & Bia', approved: true });
    expect(sendMail.mock.calls[0][0].html).toContain('Ana &amp; Bia');
    expect(sendMail.mock.calls[0][0].text).toContain('Ana & Bia');
  });
});

// ─── Item 2 (64): TLS do SMTP ────────────────────────────────────────────────

describe('item 2 — certificado do SMTP validado (SMTP_TLS_REJECT_UNAUTHORIZED)', () => {
  it('env.ts: padrão true; "false" desliga', () => {
    const { validateEnv } = loadRealEnvModule();
    expect(validateEnv({ ...BASE_ENV }).smtp.tlsRejectUnauthorized).toBe(true);
    expect(validateEnv({ ...BASE_ENV, SMTP_TLS_REJECT_UNAUTHORIZED: 'false' }).smtp.tlsRejectUnauthorized).toBe(false);
    expect(validateEnv({ ...BASE_ENV, SMTP_TLS_REJECT_UNAUTHORIZED: 'true' }).smtp.tlsRejectUnauthorized).toBe(true);
  });

  it('envio e teste de conexão usam a configuração (antes sempre rejectUnauthorized: false)', async () => {
    setDb({ system_configs: { list: [{ config_key: 'SMTP_HOST', config_value: 'smtp.local' }] } });
    const transport = { sendMail: jest.fn().mockResolvedValue({}), verify: jest.fn().mockResolvedValue(true) };
    mockCreateTransport.mockReturnValue(transport);

    await SmtpService.sendMail({ to: 'a@x', subject: 's', html: '<p>x</p>' });
    expect(mockCreateTransport.mock.calls[0][0].tls).toEqual({ rejectUnauthorized: true });

    mockEnv.smtp.tlsRejectUnauthorized = false;
    expect(smtpTlsRejectUnauthorized()).toBe(false);
    await SmtpService.testConnection({ host: 'h', port: 587, user: '', password: '', fromEmail: 'f@x', targetEmail: 't@x' });
    expect(mockCreateTransport.mock.calls[1][0].tls).toEqual({ rejectUnauthorized: false });
  });
});

// ─── Itens 3 e 4 (66): redefinição de senha ──────────────────────────────────

describe('itens 3 e 4 — redefinição de senha: política, uso único atômico, sessões e hash do token', () => {
  const tokenRow = (extra: Record<string, unknown> = {}) => ({ id: 50, user_id: 7, token: hashOneTimeToken(UUID), used_at: null, expires_at: FUTURE(), ...extra });

  beforeEach(() => {
    jest.spyOn(PasswordChangeService, 'hashPassword').mockResolvedValue('$2b$hash');
  });

  it('senha fora da política: 400 no campo "password", nada gravado', async () => {
    setDb({ password_reset_tokens: { first: tokenRow() } });
    const res = mockRes();
    await AuthController.resetPassword(mockReq({ body: { token: UUID, new_password: '1' } }), res);
    expect(res.statusCode).toBe(400);
    expect(res.body.error.code).toBe('PASSWORD_POLICY');
    expect(res.body.error.details).toEqual([{ field: 'password', message: expect.stringContaining('A nova senha precisa ter') }]);
    expect(writes('users')).toHaveLength(0);
    expect(writes('password_reset_tokens')).toHaveLength(0);
  });

  it('sucesso: token gasto com WHERE used_at IS NULL, senha + must_change_password=false e sessões revogadas numa transação', async () => {
    setDb({ password_reset_tokens: { first: tokenRow(), update: 1 }, refresh_tokens: { del: 3 } });
    const res = mockRes();
    await AuthController.resetPassword(mockReq({ body: { token: UUID, new_password: 'Nova@Senha1' } }), res);

    expect(res.statusCode).toBe(200);
    expect(res.body.message).toBe('Senha redefinida com sucesso!');

    const consume = writes('password_reset_tokens', 'update')[0];
    expect(consume.inTrx).toBe(true);
    expect(hasCall(consume, 'where', { id: 50 })).toBe(true);
    expect(hasCall(consume, 'whereNull', 'used_at')).toBe(true);

    const userUpdate = writes('users', 'update')[0];
    expect(userUpdate.inTrx).toBe(true);
    expect(userUpdate.payload).toEqual({ password_hash: '$2b$hash', must_change_password: false });

    const revoke = writes('refresh_tokens', 'del')[0];
    expect(revoke.inTrx).toBe(true);
    expect(hasCall(revoke, 'where', { user_id: 7 })).toBe(true);

    const audit = auditRows().find((r) => r.action === 'redefinicao_senha')!;
    expect(JSON.parse(audit.new_values)).toEqual({ must_change_password: false, sessoes_encerradas: 3 });
  });

  it('corrida: outra requisição gastou o token antes (0 linhas) → 400 e a senha não é gravada', async () => {
    setDb({ password_reset_tokens: { first: tokenRow(), update: 0 } });
    const res = mockRes();
    await AuthController.resetPassword(mockReq({ body: { token: UUID, new_password: 'Nova@Senha1' } }), res);
    expect(res.statusCode).toBe(400);
    expect(res.body.message).toBe('Token inválido ou já utilizado.');
    expect(writes('users')).toHaveLength(0);
    expect(writes('refresh_tokens')).toHaveLength(0);
  });

  it('procura pelo hash; o texto puro só entra quando o valor tem formato UUID (linha antiga)', async () => {
    expect(oneTimeTokenLookupValues(UUID)).toEqual([hashOneTimeToken(UUID), UUID]);
    expect(oneTimeTokenLookupValues('qualquer-coisa')).toEqual([hashOneTimeToken('qualquer-coisa')]);
    expect(oneTimeTokenLookupValues('  ')).toEqual([]);
    expect(oneTimeTokenLookupValues(123)).toEqual([]);
    expect(hashOneTimeToken('x')).toBe(crypto.createHash('sha256').update('x', 'utf8').digest('hex'));
    expect(hashOneTimeToken('x')).toMatch(/^[0-9a-f]{64}$/);

    // O hash gravado no banco, usado como "token", não é aceito.
    setDb({ password_reset_tokens: { first: undefined } });
    const res = mockRes();
    await AuthController.resetPassword(mockReq({ body: { token: hashOneTimeToken(UUID), new_password: 'Nova@Senha1' } }), res);
    const lookup = mockCalls.find((c) => c.table === 'password_reset_tokens' && c.op === 'first')!;
    expect(hasCall(lookup, 'whereIn', 'token', [hashOneTimeToken(hashOneTimeToken(UUID))])).toBe(true);
    expect(res.statusCode).toBe(400);
    expect(res.body.message).toBe('Token inválido ou já utilizado.');
  });

  it('token e senha precisam ser texto', async () => {
    const res = mockRes();
    await AuthController.resetPassword(mockReq({ body: { token: UUID, new_password: 12345678 } }), res);
    expect(res.statusCode).toBe(400);
    expect(res.body.message).toBe('Token e nova senha são obrigatórios.');
  });

  it('esqueci a senha grava o SHA-256 e manda o token no link', async () => {
    setDb({ users: { first: { id: 7, email: 'ana@x.com', name: 'Ana', auth_type: 'local' } } });
    const send = jest.spyOn(SmtpService, 'sendPasswordResetEmail').mockResolvedValue({ success: true });
    const res = mockRes();
    await AuthController.forgotPassword(mockReq({ body: { email: 'ana@x.com' } }), res);

    const insert = writes('password_reset_tokens', 'insert')[0].payload as Record<string, any>;
    expect(insert.token).toMatch(/^[0-9a-f]{64}$/);
    const link = send.mock.calls[0][0].resetLink;
    const raw = decodeURIComponent(link.split('token=')[1]);
    expect(link.startsWith('https://app.exemplo.com.br/reset-password?token=')).toBe(true);
    expect(hashOneTimeToken(raw)).toBe(insert.token);
    const ttlMs = new Date(insert.expires_at).getTime() - Date.now();
    expect(ttlMs).toBeGreaterThan((PASSWORD_RESET_TOKEN_TTL_HOURS * 60 - 1) * 60 * 1000);
    expect(ttlMs).toBeLessThanOrEqual(PASSWORD_RESET_TOKEN_TTL_HOURS * 60 * 60 * 1000);
  });

  it('aprovação: grava o SHA-256, devolve o token e o valida pelo hash', async () => {
    setDb({ approval_requests: { insert: [21] }, system_configs: { first: undefined } });
    const token = await ApprovalService.createRequest(31);
    const insert = writes('approval_tokens', 'insert')[0];
    expect(insert.inTrx).toBe(true);
    expect((insert.payload as any).token).toBe(hashOneTimeToken(token));
    expect((insert.payload as any).request_id).toBe(21);

    mockCalls.length = 0;
    setDb({
      approval_tokens: { first: { id: 11, request_id: 21, used_at: null, expires_at: FUTURE() } },
      approval_requests: { first: { id: 21, status: 'PENDENTE', user_id: 31 } },
      users: { first: { id: 31 } },
    });
    await ApprovalService.validateToken(token);
    const lookup = mockCalls.find((c) => c.table === 'approval_tokens' && c.op === 'first')!;
    expect(hasCall(lookup, 'whereIn', 'token', [hashOneTimeToken(token), token])).toBe(true);
  });
});

// ─── Item 5 (69): check-ad público ───────────────────────────────────────────

describe('item 5 — check-ad devolve só o que o formulário usa', () => {
  it('sem UPN, DN, enabled/locked nem aliases', async () => {
    jest.spyOn(LdapService, 'findUser').mockResolvedValue({
      name: 'Ana Souza', login: 'ana', email: 'ana@corp', department: 'TI', title: 'Analista',
      userPrincipalName: 'ana@corp.local', dn: 'CN=Ana,OU=TI,DC=corp', enabled: true, locked: false, manager: 'CN=Chefe',
    } as any);
    const res = mockRes();
    await AuthController.checkAd(mockReq({ body: { login: 'ana' } }), res);
    expect(res.statusCode).toBe(200);
    expect(res.body.data).toEqual({ existsInAd: true, fullName: 'Ana Souza', username: 'ana', email: 'ana@corp', department: 'TI', position: 'Analista' });
    expect(buildCheckAdResponse({})).toEqual({ existsInAd: true, fullName: '', username: '', email: '', department: '', position: '' });
  });
});

// ─── Item 6 (68): esqueci a senha não revela conta AD ─────────────────────────

describe('item 6 — esqueci a senha: mesma resposta para e-mail inexistente, conta AD e conta local', () => {
  const answer = async (user: unknown) => {
    mockCalls.length = 0;
    setDb({ users: { first: user } });
    const res = mockRes();
    await AuthController.forgotPassword(mockReq({ body: { email: 'x@corp' } }), res);
    return { status: res.statusCode, success: res.body.success, message: res.body.message, data: res.body.data };
  };

  it('AD responde 200 com a mensagem genérica (antes 400 "Usuários de Active Directory...")', async () => {
    jest.spyOn(SmtpService, 'sendPasswordResetEmail').mockResolvedValue({ success: false, error: 'SMTP não configurado.' });
    const inexistente = await answer(undefined);
    const ad = await answer({ id: 5, email: 'x@corp', name: 'X', auth_type: 'ad' });
    expect(writes('password_reset_tokens', 'insert')).toHaveLength(0);
    const local = await answer({ id: 7, email: 'x@corp', name: 'X', auth_type: 'local' });
    expect(inexistente).toEqual({ status: 200, success: true, message: 'Se o e-mail estiver cadastrado, um link de redefinição será enviado.', data: null });
    expect(ad).toEqual(inexistente);
    expect(local).toEqual(inexistente);
  });
});

// ─── Item 7 (69): limite nas rotas públicas de autenticação ───────────────────

describe('item 7 — limite de requisições nas rotas públicas de autenticação', () => {
  const call = (path: string, ip: string) => {
    const res = mockRes();
    const next = jest.fn();
    rateLimitMiddleware({ path, ip, method: 'POST', socket: {} } as any, res, next);
    return { res, next };
  };

  it('rotas cobertas (sem o token do link na chave; maiúsculas e barra final como o Express)', () => {
    expect(publicAuthRateLimitKey('/api/auth/login')).toBe('auth-login');
    expect(publicAuthRateLimitKey('/API/Auth/Login/')).toBe('auth-login');
    expect(publicAuthRateLimitKey('/api/auth/login/change-password')).toBe('auth-login-change-password');
    // Renovação de sessão fica fora do limite estrito (NAT/proxy: muitos usuários, um IP).
    expect(publicAuthRateLimitKey('/api/auth/refresh')).toBeNull();
    expect(publicAuthRateLimitKey('/api/v1/auth/refresh')).toBeNull();
    expect(publicAuthRateLimitKey('/api/auth/register')).toBe('auth-register');
    expect(publicAuthRateLimitKey('/api/auth/forgot-password')).toBe('auth-forgot-password');
    expect(publicAuthRateLimitKey('/api/auth/reset-password')).toBe('auth-reset-password');
    expect(publicAuthRateLimitKey('/api/auth/check-ad')).toBe('auth-check-ad');
    expect(publicAuthRateLimitKey(`/api/approval/validate/${UUID}`)).toBe('approval-validate');
    expect(publicAuthRateLimitKey('/api/approval/approve/abc')).toBe('approval-approve');
    expect(publicAuthRateLimitKey('/api/approval/reject/abc')).toBe('approval-reject');
    expect(publicAuthRateLimitKey('/api/auth/me')).toBeNull();
    expect(publicAuthRateLimitKey('/api/v1/ativos')).toBeNull();
  });

  it('estoura no limite estrito com 429 no formato atual; token diferente não abre balde novo', () => {
    expect(call('/api/auth/login', '1.1.1.1').next).toHaveBeenCalled();
    expect(call('/api/auth/login', '1.1.1.1').next).toHaveBeenCalled();
    const third = call('/api/auth/login', '1.1.1.1');
    expect(third.next).not.toHaveBeenCalled();
    expect(third.res.statusCode).toBe(429);
    expect(third.res.body.error.code).toBe('RATE_LIMIT_EXCEEDED');
    expect(third.res.body.message).toBe('Limite de requisições excedido. Tente novamente em instantes.');
    expect(Number(third.res.headers['Retry-After'])).toBeGreaterThanOrEqual(1);

    // Outra rota pública tem o próprio balde; outro IP também.
    expect(call('/api/auth/register', '1.1.1.1').next).toHaveBeenCalled();
    expect(call('/api/auth/login', '2.2.2.2').next).toHaveBeenCalled();

    expect(call('/api/approval/validate/token-1', '3.3.3.3').next).toHaveBeenCalled();
    expect(call('/api/approval/validate/token-2', '3.3.3.3').next).toHaveBeenCalled();
    expect(call('/api/approval/validate/token-3', '3.3.3.3').res.statusCode).toBe(429);
  });

  it('o limite geral de /api/v1 continua o mesmo; RATE_LIMIT_ENABLED=false desliga os dois', () => {
    for (let i = 0; i < 5; i += 1) expect(call('/api/v1/ativos', '4.4.4.4').next).toHaveBeenCalled();
    expect(call('/api/auth/me', '4.4.4.4').next).toHaveBeenCalled();
    mockEnv.http.rateLimitEnabled = false;
    for (let i = 0; i < 5; i += 1) expect(call('/api/auth/login', '5.5.5.5').next).toHaveBeenCalled();
  });

  it('env.ts: AUTH_RATE_LIMIT_MAX / AUTH_RATE_LIMIT_WINDOW_MS (padrão 20 por 60 s)', () => {
    const { validateEnv } = loadRealEnvModule();
    expect(validateEnv({ ...BASE_ENV }).http).toMatchObject({ authRateLimitMax: 20, authRateLimitWindowMs: 60000, rateLimitMax: 300 });
    expect(validateEnv({ ...BASE_ENV, AUTH_RATE_LIMIT_MAX: '5', AUTH_RATE_LIMIT_WINDOW_MS: '900000' }).http)
      .toMatchObject({ authRateLimitMax: 5, authRateLimitWindowMs: 900000 });
  });
});

// ─── Itens 8, 10 e 12 (65, 70, 73): aprovação/rejeição pelo link ──────────────

describe('itens 8, 10 e 12 — link de aprovação: sem autor fixo, numa transação, aviso de rejeição', () => {
  const linkDb = (extra: Spec = {}) => setDb({
    approval_tokens: { first: { id: 11, request_id: 21, used_at: null, expires_at: FUTURE() }, update: 1 },
    approval_requests: { first: { id: 21, status: 'PENDENTE', user_id: 31 }, update: 1 },
    users: { first: { id: 31, name: 'Ana', email: 'ana@x.com' } },
    // etapa 9b (item 14): o link confere perfil e BU (não excluídos) antes de gravar
    roles: { first: { id: 2 } },
    business_units: { first: { id: 3 } },
    ...extra,
  });

  it('controller passa autor nulo (antes 1, "primeiro admin")', async () => {
    const approve = jest.spyOn(ApprovalService, 'approve').mockResolvedValue();
    const reject = jest.spyOn(ApprovalService, 'reject').mockResolvedValue();
    await ApprovalController.approve(mockReq({ params: { token: UUID }, body: { role_id: '2', business_unit_id: '3' } }), mockRes());
    await ApprovalController.reject(mockReq({ params: { token: UUID }, body: { rejection_reason: 'Duplicado' } }), mockRes());
    expect(approve).toHaveBeenCalledWith(UUID, 2, 3, null, '10.0.0.1', 'jest');
    expect(reject).toHaveBeenCalledWith(UUID, 'Duplicado', null, '10.0.0.1', 'jest');
  });

  it('aprovação: tudo dentro da transação; trilha sem autor e com via "link"; token gasto com used_at IS NULL', async () => {
    linkDb();
    await ApprovalService.approve(UUID, 2, 3, null, '10.0.0.9', 'ua');
    const all = mockCalls.filter((c) => c.op !== 'first' && c.op !== 'list');
    expect(all.map((c) => `${c.table}:${c.op}`)).toEqual([
      'approval_tokens:update', 'users:update', 'approval_requests:update', 'user_business_units:insert', 'audit_logs:insert',
    ]);
    expect(all.every((c) => c.inTrx)).toBe(true);
    expect(hasCall(all[0], 'whereNull', 'used_at')).toBe(true);
    expect((writes('approval_requests', 'update')[0].payload as any).actioned_by).toBeNull();
    expect(hasCall(writes('approval_requests', 'update')[0], 'where', { id: 21, status: 'PENDENTE' })).toBe(true);
    const audit = auditRows()[0];
    expect(audit.actor_user_id).toBeNull();
    expect(JSON.parse(audit.new_values)).toEqual({ status: 'APROVADO', roleId: 2, buId: 3, via: APPROVAL_VIA_LINK });
  });

  it('aprovação: falha no vínculo propaga (a transação desfaz tudo); id inválido nem chega a gravar', async () => {
    linkDb({ user_business_units: { insert: () => { throw Object.assign(new Error('fk'), { code: 'ER_NO_REFERENCED_ROW_2' }); } } });
    await expect(ApprovalService.approve(UUID, 2, 3, null)).rejects.toThrow('fk');
    expect(mockEvents).toEqual(['trx:begin']);

    mockCalls.length = 0;
    linkDb();
    await expect(ApprovalService.approve(UUID, Number.NaN, 3, null)).rejects.toMatchObject({ message: 'Erro ao aprovar usuário.', status: 400 });
    expect(mockCalls.filter((c) => c.op !== 'first')).toHaveLength(0);
  });

  it('aprovação: token já gasto por outra requisição (0 linhas) → "já foi utilizado", nada mais gravado', async () => {
    linkDb({ approval_tokens: { first: { id: 11, request_id: 21, used_at: null, expires_at: FUTURE() }, update: 0 } });
    await expect(ApprovalService.approve(UUID, 2, 3, null)).rejects.toThrow('Este link de aprovação já foi utilizado.');
    expect(writes('users')).toHaveLength(0);
    expect(writes('user_business_units')).toHaveLength(0);
  });

  it('rejeição: transação e, só depois do commit, o aviso ao usuário (best-effort)', async () => {
    linkDb();
    const notify = jest.spyOn(SmtpService, 'sendApprovalNotificationEmail').mockImplementation(async () => {
      mockEvents.push('email');
      return { success: true };
    });
    await ApprovalService.reject(UUID, 'Cadastro duplicado', null);
    expect(mockEvents).toEqual(['trx:begin', 'trx:commit', 'email']);
    expect(notify).toHaveBeenCalledWith({ userEmail: 'ana@x.com', userName: 'Ana', approved: false, rejectionReason: 'Cadastro duplicado' });
    const all = mockCalls.filter((c) => c.op !== 'first' && c.op !== 'list');
    expect(all.every((c) => c.inTrx)).toBe(true);
    expect(JSON.parse(auditRows()[0].new_values)).toEqual({ status: 'REJEITADO', reason: 'Cadastro duplicado', via: APPROVAL_VIA_LINK });
    expect(auditRows()[0].actor_user_id).toBeNull();
  });

  it('rejeição: falha na gravação não manda e-mail; falha no e-mail não desfaz a rejeição', async () => {
    linkDb({ users: { first: { id: 31, name: 'Ana', email: 'ana@x.com' }, update: () => { throw new Error('Data too long'); } } });
    const notify = jest.spyOn(SmtpService, 'sendApprovalNotificationEmail').mockResolvedValue({ success: true });
    await expect(ApprovalService.reject(UUID, 'x'.repeat(300), null)).rejects.toThrow();
    expect(notify).not.toHaveBeenCalled();

    mockCalls.length = 0;
    linkDb();
    notify.mockRejectedValue(new Error('smtp fora'));
    await expect(ApprovalService.reject(UUID, 'Duplicado', null)).resolves.toBeUndefined();
  });
});

// ─── Itens 9, 10 e 12 (70, 71, 73): aprovação/rejeição administrativa ─────────

describe('itens 9, 10 e 12 — aprovação/rejeição administrativa', () => {
  const adminDb = (ubuFirst: unknown, extra: Spec = {}) => setDb({
    users: { first: { id: 31, name: 'Ana', email: 'ana@x.com', status: 'PENDENTE', auth_type: 'local' }, update: 1 },
    roles: { first: { id: 2 } },
    business_units: { first: { id: 3 } },
    user_business_units: { first: ubuFirst },
    ...extra,
  });

  it('vínculo da BU excluído: cria um vínculo ativo e não mexe no excluído', async () => {
    adminDb(undefined);
    await ApprovalService.adminApprove(31, 2, 3, 1);
    const lookup = mockCalls.find((c) => c.table === 'user_business_units' && c.op === 'first')!;
    expect(hasCall(lookup, 'whereNull', 'deleted_at')).toBe(true);
    expect(writes('user_business_units', 'update')).toHaveLength(0);
    expect(writes('user_business_units', 'insert')[0].payload).toEqual({ user_id: 31, business_unit_id: 3, role_id: 2 });
  });

  it('vínculo ativo existente: troca o perfil só nessa linha (pelo id)', async () => {
    adminDb({ id: 77 });
    await ApprovalService.adminApprove(31, 2, 3, 1);
    const update = writes('user_business_units', 'update')[0];
    expect(hasCall(update, 'where', { id: 77 })).toBe(true);
    expect(update.payload).toEqual({ role_id: 2 });
    expect(writes('user_business_units', 'insert')).toHaveLength(0);
  });

  it('aprovação numa transação (usuário, solicitações, vínculo e trilha); evento depois do commit', async () => {
    adminDb(undefined);
    await ApprovalService.adminApprove(31, 2, 3, 1);
    const insideTrx = mockCalls.filter((c) => c.inTrx && c.op !== 'first').map((c) => `${c.table}:${c.op}`);
    expect(insideTrx).toEqual(['users:update', 'approval_requests:update', 'user_business_units:insert', 'audit_logs:insert']);
    expect(writes('domain_events', 'insert')[0].inTrx).toBe(false);
    expect(auditRows()[0]).toMatchObject({ actor_user_id: 1, action: 'admin_aprovacao_usuario' });
  });

  it('aprovação: outro administrador agiu antes (0 linhas ao ativar) → 404 e nada mais gravado', async () => {
    adminDb(undefined, { users: { first: { id: 31, status: 'PENDENTE' }, update: 0 } });
    await expect(ApprovalService.adminApprove(31, 2, 3, 1)).rejects.toMatchObject({ status: 404 });
    expect(writes('user_business_units')).toHaveLength(0);
    expect(writes('audit_logs')).toHaveLength(0);
  });

  it('rejeição numa transação e aviso ao usuário depois do commit (falha no e-mail não quebra)', async () => {
    adminDb(undefined);
    const notify = jest.spyOn(SmtpService, 'sendApprovalNotificationEmail').mockImplementation(async () => {
      mockEvents.push('email');
      throw new Error('smtp fora');
    });
    await expect(ApprovalService.adminReject(31, 'Não autorizado', 1)).resolves.toBeUndefined();
    const insideTrx = mockCalls.filter((c) => c.inTrx && c.op !== 'first').map((c) => `${c.table}:${c.op}`);
    expect(insideTrx).toEqual(['users:update', 'approval_requests:update', 'audit_logs:insert']);
    expect(mockEvents).toEqual(['trx:begin', 'trx:commit', 'email']);
    expect(notify).toHaveBeenCalledWith({ userEmail: 'ana@x.com', userName: 'Ana', approved: false, rejectionReason: 'Não autorizado' });
  });
});

// ─── Item 11 (67): validade no texto do e-mail ───────────────────────────────

describe('item 11 — texto do e-mail com a validade real', () => {
  it('redefinição diz 1 hora (antes "2 horas"); aprovação diz 48 horas', () => {
    expect(PASSWORD_RESET_TOKEN_TTL_HOURS).toBe(1);
    expect(APPROVAL_TOKEN_TTL_HOURS).toBe(48);
    const reset = passwordResetEmail({ userName: 'Ana', resetLink: 'https://app' });
    expect(reset.html).toContain('Este link é válido por 1 hora.');
    expect(reset.html).not.toContain('2 horas');
    const approval = approvalRequestEmail({ userName: 'Ana', userEmail: '', userLogin: '', approveLink: '', rejectLink: '' });
    expect(approval.html).toContain('Este link expirará em 48 horas.');
  });
});

// ─── Item 13 (74): teste de SMTP e de LDAP com a senha gravada ────────────────

describe('item 13 — teste de SMTP/LDAP com senha mascarada ou vazia usa a gravada', () => {
  it('isUsableSubmittedSecret', () => {
    expect(isUsableSubmittedSecret('abc')).toBe(true);
    expect(isUsableSubmittedSecret(MASKED_SECRET_PLACEHOLDER)).toBe(false);
    expect(isUsableSubmittedSecret('')).toBe(false);
    expect(isUsableSubmittedSecret(undefined)).toBe(false);
    expect(isUsableSubmittedSecret(123)).toBe(false);
  });

  const smtpBody = (password: unknown) => ({ smtp_host: 'smtp.local', smtp_port: 587, smtp_user: 'u', smtp_password: password, smtp_from_email: 'f@x', target_email: 't@x' });

  it('SMTP: "********" e vazio → senha gravada; digitada → a digitada', async () => {
    const test = jest.spyOn(SmtpService, 'testConnection').mockResolvedValue({ success: true });
    setDb({ system_configs: { first: { config_key: 'SMTP_PASSWORD', config_value: 'gravada' } } });

    await SmtpController.test(mockReq({ body: smtpBody('********') }), mockRes());
    await SmtpController.test(mockReq({ body: smtpBody('') }), mockRes());
    await SmtpController.test(mockReq({ body: smtpBody('nova') }), mockRes());
    expect(test.mock.calls.map((c) => c[0].password)).toEqual(['gravada', 'gravada', 'nova']);

    setDb({ system_configs: { first: undefined } });
    await SmtpController.test(mockReq({ body: smtpBody('********') }), mockRes());
    expect(test.mock.calls[3][0].password).toBe('senha-env');
  });

  const ldapBody = (password: unknown) => ({ ldap_url: 'ldaps://ad', ldap_auth_username: 'svc@corp', ldap_auth_password: password });

  it('LDAP: "********" → senha gravada (antes testava com o texto "********")', async () => {
    const test = jest.spyOn(LdapService, 'testConnection').mockResolvedValue({ success: true });
    setDb({ system_configs: { list: [{ config_key: 'LDAP_AUTH_PASSWORD', config_value: 'gravada-ad' }] } });

    await LdapController.test(mockReq({ body: ldapBody('********') }), mockRes());
    await LdapController.test(mockReq({ body: ldapBody('digitada') }), mockRes());
    expect(test.mock.calls.map((c) => c[0].authPassword)).toEqual(['gravada-ad', 'digitada']);

    setDb({ system_configs: { list: [{ config_key: 'LDAP_BIND_PASSWORD', config_value: 'bind-db' }] } });
    await LdapController.test(mockReq({ body: ldapBody('') }), mockRes());
    expect(test.mock.calls[2][0].authPassword).toBe('bind-db');
  });

  it('LDAP: sem senha em lugar nenhum → 400 com a mensagem de obrigatórios', async () => {
    const test = jest.spyOn(LdapService, 'testConnection').mockResolvedValue({ success: true });
    mockEnv.ldap.authPassword = '';
    setDb({ system_configs: { list: [] } });
    const res = mockRes();
    await LdapController.test(mockReq({ body: ldapBody('********') }), res);
    expect(res.statusCode).toBe(400);
    expect(res.body.message).toBe('URL, usuario e senha LDAP sao obrigatorios para o teste.');
    expect(test).not.toHaveBeenCalled();
  });
});

// ─── Item 14 (75): ação da trilha das configurações de segurança ──────────────

describe('item 14 — trilha das configurações de segurança', () => {
  it('grava alteracao_configuracao_seguranca (antes alteracao_papel_permissao)', async () => {
    setDb({ system_configs: { first: { id: 1 } } });
    const res = mockRes();
    await SecurityController.update(mockReq({ user: { id: 9 }, body: { jwt_expiration_minutes: 15, session_inactivity_minutes: 30, enforce_strong_password: true } }), res);
    expect(res.statusCode).toBe(200);
    expect(auditRows()[0]).toMatchObject({ action: 'alteracao_configuracao_seguranca', entity: 'system_configs', actor_user_id: 9 });
  });
});

// ─── Item 15 (76): booleanos do LDAP na tela ─────────────────────────────────

describe('item 15 — leitura dos booleanos do LDAP', () => {
  it('"0", "false", "no", "off" e vazio valem falso', () => {
    for (const value of ['0', 'false', 'FALSE', 'no', 'off', ' Off ', '', null, undefined]) expect(readConfigBoolean(value)).toBe(false);
    for (const value of ['1', 'true', 'TRUE', 'yes', 'on']) expect(readConfigBoolean(value)).toBe(true);
  });

  it('GET /settings/ldap usa a leitura nova', async () => {
    setDb({ system_configs: { list: [
      { config_key: 'LDAP_ENFORCE_PRECHECK', config_value: '0' },
      { config_key: 'LDAP_TLS_REJECT_UNAUTHORIZED', config_value: 'off' },
      { config_key: 'LDAP_TLS_USE_SYSTEM_CA', config_value: '1' },
    ] } });
    const res = mockRes();
    await LdapController.get(mockReq(), res);
    expect(res.body.data).toMatchObject({ ldap_enforce_precheck: false, ldap_tls_reject_unauthorized: false, ldap_tls_use_system_ca: true });
  });
});

// ─── Item 16 (76): conta de consulta do ambiente ─────────────────────────────

describe('item 16 — conta de consulta do LDAP vinda do ambiente', () => {
  it('sem nada no banco: LDAP_AUTH_USERNAME/LDAP_AUTH_PASSWORD (antes só LDAP_BIND_*)', async () => {
    setDb({ system_configs: { list: [] } });
    const config = await (LdapService as any).getLdapConfig();
    expect(config.authUsername).toBe('svc@corp');
    expect(config.authPassword).toBe('auth-env');
  });

  it('o banco continua tendo prioridade', async () => {
    setDb({ system_configs: { list: [{ config_key: 'LDAP_BIND_DN', config_value: 'cn=db' }, { config_key: 'LDAP_BIND_PASSWORD', config_value: 'pw-db' }] } });
    const config = await (LdapService as any).getLdapConfig();
    expect(config.authUsername).toBe('cn=db');
    expect(config.authPassword).toBe('pw-db');
  });
});

// ─── Item 17 (78): assunto do email_logs ─────────────────────────────────────

describe('item 17 — email_logs cortado nos tamanhos das colunas', () => {
  it('assunto e destinatário até 150, modelo até 50, erro até 500', () => {
    const row = buildEmailLogRow('a'.repeat(200), 's'.repeat(300), 't'.repeat(80), 'FAILED', 'e'.repeat(900));
    expect((row.subject as string).length).toBe(150);
    expect((row.recipient as string).length).toBe(150);
    expect((row.template_name as string).length).toBe(50);
    expect((row.error_message as string).length).toBe(500);
    expect(buildEmailLogRow('a@x', 'Assunto', 'generic', 'SUCCESS')).toMatchObject({ subject: 'Assunto', error_message: null });
  });

  it('o envio grava o assunto cortado (antes o insert falhava e o registro sumia)', async () => {
    setDb({ system_configs: { list: [] } });
    mockEnv.smtp.host = '';
    await SmtpService.sendApprovalRequestEmail({ approverEmail: 'ap@x', userName: 'N'.repeat(200), userEmail: '', userLogin: '', approveLink: '', rejectLink: '' });
    const log = writes('email_logs', 'insert')[0].payload as Record<string, any>;
    expect(log.subject.length).toBe(150);
    expect(log.subject.startsWith('[Base Instalada] Aprovar cadastro: NNN')).toBe(true);
  });
});

// ─── Item 18 (79): nome do anexo já em UTF-8 ─────────────────────────────────

describe('item 18 — nome do anexo: só converte o que veio em latin1', () => {
  it('nome do multer (latin1) é convertido; nome já decodificado fica como veio', () => {
    expect(originalNameUtf8(Buffer.from('Relatório.pdf', 'utf8').toString('latin1'))).toBe('Relatório.pdf');
    expect(originalNameUtf8('Relatório.pdf')).toBe('Relatório.pdf');
    expect(originalNameUtf8('Ação São João.pdf')).toBe('Ação São João.pdf');
    expect(originalNameUtf8('Relatório – 2026 €.pdf')).toBe('Relatório – 2026 €.pdf');
    expect(originalNameUtf8('nota.xml')).toBe('nota.xml');
  });
});
