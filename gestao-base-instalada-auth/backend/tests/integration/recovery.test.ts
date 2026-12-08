import db from '../../src/config/db';
import bcrypt from 'bcrypt';
import crypto from 'crypto';
import { AuthService } from '../../src/services/AuthService';
import { AuthController } from '../../src/api/controllers/AuthController';
import { hashOneTimeToken } from '../../src/utils/oneTimeToken';

jest.setTimeout(30000);

describe('Password Recovery and Reset Integration Tests', () => {
  const testLogin = 'test_recovery_user';
  const testEmail = 'test_recovery@tecnoset.com.br';
  const initialPassword = 'initial_password_123';
  const newPassword = 'New_password_xyz_456!';
  let testUserId: number;

  const mockRes = () => {
    const res: any = {
      statusCode: 200,
      payload: null,
      status(code: number) {
        this.statusCode = code;
        return this;
      },
      json(body: any) {
        this.payload = body;
        return this;
      }
    };

    return res;
  };

  beforeAll(async () => {
    await db('users').where({ login: testLogin }).del();

    const salt = await bcrypt.genSalt(10);
    const passwordHash = await bcrypt.hash(initialPassword, salt);

    const [id] = await db('users').insert({
      name: 'Test Recovery User',
      email: testEmail,
      login: testLogin,
      password_hash: passwordHash,
      auth_type: 'local',
      status: 'ATIVO'
    });
    testUserId = id;
  });

  afterAll(async () => {
    await db('refresh_tokens').where({ user_id: testUserId }).del();
    await db('password_reset_tokens').where({ user_id: testUserId }).del();
    await db('users').where({ id: testUserId }).del();
    await db.destroy();
  });

  it('should process forgot-password without returning reset token in payload', async () => {
    const req: any = {
      body: { email: testEmail },
      ip: '127.0.0.1',
      originalUrl: '/api/auth/forgot-password',
      method: 'POST',
      get: (_name: string) => 'jest'
    };
    const res = mockRes();

    await AuthController.forgotPassword(req, res);

    expect(res.statusCode).toBe(200);
    expect(res.payload.success).toBe(true);
    expect(res.payload.data).toBeNull();
    expect(res.payload.message).toContain('Se o e-mail estiver cadastrado');

    const tokenRecord = await db('password_reset_tokens')
      .where({ user_id: testUserId })
      .orderBy('id', 'desc')
      .first();

    expect(tokenRecord).toBeDefined();
    // Só o SHA-256 do token fica no banco.
    expect(tokenRecord.token).toMatch(/^[0-9a-f]{64}$/);
  });

  it('should reset password with a valid token', async () => {
    const token = crypto.randomUUID();
    const expiresAt = new Date(Date.now() + 60 * 60 * 1000);

    await db('password_reset_tokens').insert({
      user_id: testUserId,
      token: hashOneTimeToken(token),
      expires_at: expiresAt
    });

    const req: any = {
      body: { token, new_password: newPassword },
      ip: '127.0.0.1',
      originalUrl: '/api/auth/reset-password',
      method: 'POST',
      get: (_name: string) => 'jest'
    };
    const res = mockRes();

    await AuthController.resetPassword(req, res);

    expect(res.statusCode).toBe(200);
    expect(res.payload.success).toBe(true);

    const updatedUser = await db('users').where({ id: testUserId }).first();
    const match = await bcrypt.compare(newPassword, updatedUser.password_hash);
    expect(match).toBe(true);

    const usedToken = await db('password_reset_tokens').where({ token: hashOneTimeToken(token) }).first();
    expect(usedToken.used_at).not.toBeNull();

    const loginResult = await AuthService.login(testLogin, newPassword);
    expect((loginResult as any).accessToken).toBeDefined();
  }, 15000);

  it('should reject reset with invalid token', async () => {
    const req: any = {
      body: { token: 'token-invalido', new_password: 'NovaSenha123!' },
      ip: '127.0.0.1',
      originalUrl: '/api/auth/reset-password',
      method: 'POST',
      get: (_name: string) => 'jest'
    };
    const res = mockRes();

    await AuthController.resetPassword(req, res);

    expect(res.statusCode).toBe(400);
    expect(res.payload.success).toBe(false);
    expect(res.payload.message).toContain('Token inválido');
  });
});
