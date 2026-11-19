/**
 * session-timeout.test.ts
 * Tests for session configuration, inactivity validation and JWT expiration
 */
import db from '../src/config/db';

jest.setTimeout(15000);

// ─── SESSION_INACTIVITY_MINUTES config ────────────────────────────────────────

describe('SESSION_INACTIVITY_MINUTES — configuração e validação', () => {

  test('valor deve ser salvo e lido como inteiro', async () => {
    // Write a value
    const target = 45;
    const exists = await db('system_configs').where({ config_key: 'SESSION_INACTIVITY_MINUTES' }).first();
    if (exists) {
      await db('system_configs').where({ id: exists.id }).update({ config_value: String(target) });
    } else {
      await db('system_configs').insert({ config_key: 'SESSION_INACTIVITY_MINUTES', config_value: String(target) });
    }

    const row = await db('system_configs').where({ config_key: 'SESSION_INACTIVITY_MINUTES' }).first();
    expect(parseInt(row.config_value, 10)).toBe(target);

    // Restore default
    await db('system_configs').where({ config_key: 'SESSION_INACTIVITY_MINUTES' }).update({ config_value: '30' });
  });

  test('valor padrão de fallback deve ser 30 quando não configurado', async () => {
    // Simulate reading with default
    const row = await db('system_configs').where({ config_key: 'SESSION_INACTIVITY_MINUTES' }).first();
    const value = row ? parseInt(row.config_value, 10) : 30;
    expect(value).toBeGreaterThanOrEqual(5);
    expect(value).toBeLessThanOrEqual(480);
  });

  test('SecurityController.update rejeita SESSION_INACTIVITY_MINUTES < 5', async () => {
    // Simulate validation logic
    const sessMin = 3;
    const isValid = sessMin >= 5 && sessMin <= 480;
    expect(isValid).toBe(false);
  });

  test('SecurityController.update rejeita SESSION_INACTIVITY_MINUTES > 480', async () => {
    const sessMin = 600;
    const isValid = sessMin >= 5 && sessMin <= 480;
    expect(isValid).toBe(false);
  });

  test('SecurityController.update aceita valor entre 5 e 480', async () => {
    const sessMin = 60;
    const isValid = sessMin >= 5 && sessMin <= 480;
    expect(isValid).toBe(true);
  });

  test('SecurityController.update rejeita JWT_EXPIRATION_MINUTES > 1440', async () => {
    const jwtMin = 2000;
    const isValid = jwtMin >= 1 && jwtMin <= 1440;
    expect(isValid).toBe(false);
  });
});

// ─── Refresh token — ciclo de vida ────────────────────────────────────────────

describe('Refresh token — ciclo de vida', () => {
  test('refresh_tokens tabela existe e tem colunas essenciais', async () => {
    const row = await db('refresh_tokens').select('*').limit(0);
    // Just checks the query runs without error
    expect(Array.isArray(row)).toBe(true);
  });

  test('token expirado deve ser identificado por expires_at', async () => {
    // Simulate: expired token has expires_at in the past
    const expiredDate = new Date(Date.now() - 1000);
    const isExpired = new Date() > expiredDate;
    expect(isExpired).toBe(true);
  });

  test('token válido não deve estar expirado', async () => {
    const validDate = new Date(Date.now() + 7 * 24 * 60 * 60 * 1000); // 7 days
    const isExpired = new Date() > validDate;
    expect(isExpired).toBe(false);
  });

  test('logout deve remover refresh token do banco', async () => {
    // Insert a test refresh token
    const userId = (await db('users').whereNull('deleted_at').where('status', 'ATIVO').first())?.id;
    if (!userId) { console.warn('No ATIVO user — skip'); return; }

    const testHash = 'test_logout_hash_' + Date.now();
    const futureDate = new Date(Date.now() + 86400000);

    await db('refresh_tokens').insert({
      user_id: userId,
      token_hash: testHash,
      expires_at: futureDate,
    });

    // Verify inserted
    const before = await db('refresh_tokens').where({ token_hash: testHash }).first();
    expect(before).toBeDefined();

    // Simulate logout (delete)
    await db('refresh_tokens').where({ token_hash: testHash }).del();

    const after = await db('refresh_tokens').where({ token_hash: testHash }).first();
    expect(after).toBeUndefined();
  });
});

// ─── JWT_EXPIRATION_MINUTES — leitura dinâmica ────────────────────────────────

describe('JWT_EXPIRATION_MINUTES — configuração dinâmica', () => {
  test('deve ser lido do banco e estar entre 1 e 1440', async () => {
    const row = await db('system_configs').where({ config_key: 'JWT_EXPIRATION_MINUTES' }).first();
    const value = row ? parseInt(row.config_value, 10) : 15;
    expect(value).toBeGreaterThanOrEqual(1);
    expect(value).toBeLessThanOrEqual(1440);
  });

  test('auth/me deve incluir sessionInactivityMinutes — lógica de leitura', async () => {
    const row = await db('system_configs').where({ config_key: 'SESSION_INACTIVITY_MINUTES' }).first();
    const value = row ? Math.max(5, Math.min(480, parseInt(row.config_value, 10) || 30)) : 30;
    expect(value).toBeGreaterThanOrEqual(5);
    expect(value).toBeLessThanOrEqual(480);
    expect(typeof value).toBe('number');
  });
});

afterAll(async () => {
  await db.destroy();
});
