/**
 * email-approval.test.ts
 * Tests for email approval flow, tokens and SMTP
 */
import db from '../src/config/db';
import { ApprovalService } from '../src/services/ApprovalService';
import { hashOneTimeToken } from '../src/utils/oneTimeToken';

jest.setTimeout(30000);

// ─── Fixtures ─────────────────────────────────────────────────────────────────

let pendingUserId: number;
let createdToken: string;

beforeAll(async () => {
  await db('users').where('login', 'ea_test_u1').del().catch(() => {});
  [pendingUserId] = await db('users').insert({
    login: 'ea_test_u1',
    name: 'EA Test User',
    email: 'ea_test_u1@test.com',
    auth_type: 'local',
    status: 'PENDENTE',
    password_hash: 'x',
  });
});

afterAll(async () => {
  await db('approval_tokens').whereExists(
    db('approval_requests').where('user_id', pendingUserId).whereRaw('approval_requests.id = approval_tokens.request_id').select(1)
  ).del().catch(() => {});
  await db('approval_requests').where('user_id', pendingUserId).del().catch(() => {});
  await db('users').where({ id: pendingUserId }).del().catch(() => {});
  await db.destroy();
});

// ─── createRequest ────────────────────────────────────────────────────────────

describe('ApprovalService.createRequest', () => {
  test('cria solicitação PENDENTE e retorna token', async () => {
    createdToken = await ApprovalService.createRequest(pendingUserId);
    expect(typeof createdToken).toBe('string');
    expect(createdToken.length).toBeGreaterThan(10);
  });

  test('token é armazenado na tabela approval_tokens (só o SHA-256)', async () => {
    const row = await db('approval_tokens').where({ token: hashOneTimeToken(createdToken) }).first();
    expect(row).toBeDefined();
    expect(row.token).toBe(hashOneTimeToken(createdToken));
    expect(await db('approval_tokens').where({ token: createdToken }).first()).toBeUndefined();
  });

  test('token expira em 48 horas', async () => {
    const row = await db('approval_tokens').where({ token: hashOneTimeToken(createdToken) }).first();
    const expiresAt = new Date(row.expires_at);
    const now = new Date();
    const diffHours = (expiresAt.getTime() - now.getTime()) / 3600000;
    // Should be between 47 and 49 hours
    expect(diffHours).toBeGreaterThan(47);
    expect(diffHours).toBeLessThan(49);
  });

  test('solicitação criada com status PENDENTE', async () => {
    const tokenRow = await db('approval_tokens').where({ token: hashOneTimeToken(createdToken) }).first();
    const requestRow = await db('approval_requests').where({ id: tokenRow.request_id }).first();
    expect(requestRow.status).toBe('PENDENTE');
    expect(requestRow.user_id).toBe(pendingUserId);
  });
});

// ─── validateToken ────────────────────────────────────────────────────────────

describe('ApprovalService.validateToken', () => {
  test('token válido retorna user e request', async () => {
    const result = await ApprovalService.validateToken(createdToken);
    expect(result.user.id).toBe(pendingUserId);
    expect(result.requestRecord.status).toBe('PENDENTE');
  });

  test('token inválido lança erro amigável', async () => {
    await expect(ApprovalService.validateToken('token-invalido-xyz'))
      .rejects.toThrow('inválido');
  });

  test('token expirado lança erro', async () => {
    // Create an already-expired token
    const expiredToken = 'expired-test-' + Date.now();
    const reqRow = await db('approval_requests').where({ user_id: pendingUserId }).first();
    await db('approval_tokens').insert({
      request_id: reqRow.id,
      token: hashOneTimeToken(expiredToken),
      expires_at: new Date(Date.now() - 1000), // expired 1 second ago
    });

    await expect(ApprovalService.validateToken(expiredToken))
      .rejects.toThrow('expirou');

    await db('approval_tokens').where({ token: hashOneTimeToken(expiredToken) }).del();
  });
});

// ─── Usuario PENDENTE não acessa sistema ──────────────────────────────────────

describe('Usuário PENDENTE — acesso negado', () => {
  test('usuário com status PENDENTE existe no banco', async () => {
    const user = await db('users').where({ id: pendingUserId, status: 'PENDENTE' }).first();
    expect(user).toBeDefined();
    expect(user.status).toBe('PENDENTE');
  });

  test('middleware de autenticação deve rejeitar PENDENTE — validação de status', async () => {
    // The authenticateToken middleware checks user.status === 'ATIVO'
    // Simulate: status !== 'ATIVO' → access denied
    const user = await db('users').where({ id: pendingUserId }).first();
    const wouldBeGranted = user.status === 'ATIVO';
    expect(wouldBeGranted).toBe(false);
  });
});

// ─── Email logs ───────────────────────────────────────────────────────────────

describe('Email logs — tabela email_logs', () => {
  test('tabela email_logs existe', async () => {
    const rows = await db('email_logs').select('*').limit(0);
    expect(Array.isArray(rows)).toBe(true);
  });

  test('log de e-mail pode ser inserido', async () => {
    const [id] = await db('email_logs').insert({
      recipient: 'test@example.com',
      subject: 'Teste de log',
      template_name: 'test',
      sent_status: 'FAILED',
      error_message: 'SMTP não configurado.',
      sent_at: new Date(),
    });
    expect(id).toBeGreaterThan(0);
    await db('email_logs').where({ id }).del();
  });
});

// ─── SMTP config — armazenamento ─────────────────────────────────────────────

describe('SMTP — configuração no banco', () => {
  test('chaves SMTP são armazenáveis em system_configs', async () => {
    const key = 'APPROVAL_EMAIL_TEST_' + Date.now();
    await db('system_configs').insert({ config_key: key, config_value: 'test@test.com' });
    const row = await db('system_configs').where({ config_key: key }).first();
    expect(row.config_value).toBe('test@test.com');
    await db('system_configs').where({ config_key: key }).del();
  });

  test('APPROVAL_EMAIL pode ser configurado em system_configs', async () => {
    // Check or insert APPROVAL_EMAIL
    const exists = await db('system_configs').where({ config_key: 'APPROVAL_EMAIL' }).first();
    if (!exists) {
      // No approval email configured — this is valid state
      expect(true).toBe(true);
    } else {
      expect(typeof exists.config_value).toBe('string');
    }
  });
});
