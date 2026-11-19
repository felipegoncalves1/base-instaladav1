import { AuthController } from '../../src/api/controllers/AuthController';
import db from '../../src/config/db';
import { AuthService } from '../../src/services/AuthService';
import { UserService } from '../../src/services/UserService';
import bcrypt from 'bcrypt';
import { env } from '../../src/config/env';
import jwt from 'jsonwebtoken';

jest.setTimeout(30000);

describe('AuthService Integration Tests', () => {
  const testLogin = 'test_integration_user';
  const testEmail = 'test_integration@tecnoset.com.br';
  const testPassword = 'my_super_secret_password_123';
  let testUserId: number;
  let adminRoleId: number;
  let viewerRoleId: number;
  let firstBusinessUnitId: number;
  let secondBusinessUnitId: number;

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
    await db('business_units').whereIn('code', ['BU_AUTH_TEST_1', 'BU_AUTH_TEST_2']).del();

    const salt = await bcrypt.genSalt(10);
    const passwordHash = await bcrypt.hash(testPassword, salt);

    const [id] = await db('users').insert({
      name: 'Test User Integration',
      email: testEmail,
      login: testLogin,
      password_hash: passwordHash,
      auth_type: 'local',
      status: 'ATIVO'
    });
    testUserId = id;

    const adminRole = await db('roles').where({ name: 'Administrador' }).first();
    const viewerRole = await db('roles').where({ name: 'Visualizador' }).first();
    adminRoleId = adminRole.id;
    viewerRoleId = viewerRole.id;

    const [bu1Id] = await db('business_units').insert({
      name: 'BU Teste Auth 1',
      code: 'BU_AUTH_TEST_1'
    });
    firstBusinessUnitId = bu1Id;

    const [bu2Id] = await db('business_units').insert({
      name: 'BU Teste Auth 2',
      code: 'BU_AUTH_TEST_2'
    });
    secondBusinessUnitId = bu2Id;
  });

  beforeEach(async () => {
    await db('refresh_tokens').where({ user_id: testUserId }).del();
    await db('user_business_units').where({ user_id: testUserId }).del();
  });

  afterAll(async () => {
    await db('user_business_units').where({ user_id: testUserId }).del();
    await db('refresh_tokens').where({ user_id: testUserId }).del();
    await db('users').where({ id: testUserId }).del();
    await db('business_units').whereIn('id', [firstBusinessUnitId, secondBusinessUnitId]).del();
    await db.destroy();
  });

  it('should successfully log in a local user with correct credentials', async () => {
    const result = (await AuthService.login(testLogin, testPassword)) as any;

    expect(result).toBeDefined();
    expect(result.accessToken).toBeDefined();
    expect(result.refreshToken).toBeDefined();
    expect(result.expiresIn).toBeGreaterThan(0);
    expect(result.user.login).toBe(testLogin);
    expect(result.user.email).toBe(testEmail);
  });

  it('should refresh session with token rotation and revoke previous refresh token', async () => {
    const session = (await AuthService.login(testLogin, testPassword)) as any;

    const refreshed = await AuthService.refresh(session.refreshToken);
    expect(refreshed.accessToken).toBeDefined();
    expect(refreshed.refreshToken).toBeDefined();
    expect(refreshed.refreshToken).not.toBe(session.refreshToken);

    await expect(AuthService.refresh(session.refreshToken)).rejects.toThrow('Refresh token revogado ou já utilizado.');
  }, 15000);

  it('should reject invalid refresh token', async () => {
    await expect(AuthService.refresh('token_invalido')).rejects.toThrow('Refresh token inválido.');
  });

  it('should reject expired refresh token', async () => {
    const shortToken = jwt.sign({ userId: testUserId }, env.jwt.refreshSecret, { expiresIn: '1s' });
    const hash = await bcrypt.hash(shortToken, await bcrypt.genSalt(10));

    await db('refresh_tokens').insert({
      user_id: testUserId,
      token_hash: hash,
      expires_at: new Date(Date.now() + 1000),
      ip_address: '127.0.0.1',
      user_agent: 'jest'
    });

    await new Promise((resolve) => setTimeout(resolve, 1300));

    await expect(AuthService.refresh(shortToken)).rejects.toThrow('Refresh token expirado.');
  });

  it('should revoke refresh token on logout', async () => {
    const session = (await AuthService.login(testLogin, testPassword)) as any;
    await AuthService.logout(session.refreshToken);

    await expect(AuthService.refresh(session.refreshToken)).rejects.toThrow('Refresh token revogado ou já utilizado.');
  }, 15000);

  it('should fail to log in with an incorrect password', async () => {
    await expect(AuthService.login(testLogin, 'wrong_password')).rejects.toThrow('Credenciais inválidas.');
  });

  it('should handle mock AD logins for non-existent users and throw USER_LOGIN_NOT_FOUND', async () => {
    const adLogin = 'new_ad_user_test';
    await db('users').where({ login: adLogin }).del();

    await expect(AuthService.login(adLogin, 'ldap_password_123')).rejects.toThrow('USER_LOGIN_NOT_FOUND');

    const createdUser = await db('users').where({ login: adLogin }).first();
    expect(createdUser).toBeUndefined();
  });

  it('should return /auth/me compatible context without sensitive fields and auto-define active BU when only one exists', async () => {
    await db('user_business_units').insert({
      user_id: testUserId,
      business_unit_id: firstBusinessUnitId,
      role_id: adminRoleId
    });

    const req: any = {
      user: {
        id: testUserId,
        login: testLogin
      },
      headers: {},
      ip: '127.0.0.1',
      get: (_name: string) => 'jest'
    };
    const res = mockRes();

    await AuthController.me(req, res);

    expect(res.statusCode).toBe(200);
    expect(res.payload.success).toBe(true);
    expect(res.payload.data.password_hash).toBeUndefined();
    expect(res.payload.data.refreshToken).toBeUndefined();
    expect(res.payload.data.activeBusinessUnit.business_unit_id).toBe(firstBusinessUnitId);
    expect(res.payload.data.selectionMode).toBe('automatic');
    expect(res.payload.data.permissions.length).toBeGreaterThan(0);
    expect(res.payload.data.accessMode).toBe('GLOBAL_BU');
    expect(res.payload.data.allowedProjectIds).toEqual([]);
    expect(Array.isArray(res.payload.data.projects)).toBe(true);
    expect(res.payload.data.projects).toHaveLength(0);
  });

  it('should require explicit BU selection when user has multiple business units and none is active in request context', async () => {
    await db('user_business_units').insert([
      {
        user_id: testUserId,
        business_unit_id: firstBusinessUnitId,
        role_id: adminRoleId
      },
      {
        user_id: testUserId,
        business_unit_id: secondBusinessUnitId,
        role_id: viewerRoleId
      }
    ]);

    const details = await UserService.getUserDetails(testUserId);

    expect(details.activeBusinessUnit).toBeNull();
    expect(details.requiresBusinessUnitSelection).toBe(true);
    expect(details.permissions).toEqual([]);
  });

  it('should select an authorized active BU and recalculate effective permissions for that role', async () => {
    await db('user_business_units').insert([
      {
        user_id: testUserId,
        business_unit_id: firstBusinessUnitId,
        role_id: adminRoleId
      },
      {
        user_id: testUserId,
        business_unit_id: secondBusinessUnitId,
        role_id: viewerRoleId
      }
    ]);

    const details = await UserService.selectActiveBusinessUnit(
      testUserId,
      secondBusinessUnitId,
      testUserId,
      '127.0.0.1',
      'jest'
    );

    expect(details.activeBusinessUnit?.business_unit_id).toBe(secondBusinessUnitId);
    expect(details.selectionMode).toBe('manual');
    expect(details.role?.name).toBe('Visualizador');
    expect(details.accessMode).toBe('GLOBAL_BU');
    expect(details.allowedProjectIds).toEqual([]);
    expect(details.permissions.some((permission) => permission.can_read)).toBe(true);
    expect(details.permissions.every((permission) => permission.can_create === false)).toBe(true);
  });

  it('should reject selection of an unauthorized business unit with controlled error', async () => {
    await expect(
      UserService.selectActiveBusinessUnit(testUserId, 999999, testUserId, '127.0.0.1', 'jest')
    ).rejects.toMatchObject({ code: 'BUSINESS_UNIT_NOT_FOUND' });

    await expect(
      UserService.selectActiveBusinessUnit(testUserId, firstBusinessUnitId, testUserId, '127.0.0.1', 'jest')
    ).rejects.toMatchObject({ code: 'BUSINESS_UNIT_NOT_AUTHORIZED' });
  });

  it('should return 403 in the active BU endpoint when the user selects an unauthorized BU', async () => {
    const req: any = {
      user: {
        id: testUserId,
        login: testLogin
      },
      body: {
        businessUnitId: firstBusinessUnitId
      },
      ip: '127.0.0.1',
      get: (_name: string) => 'jest'
    };
    const res = mockRes();

    await AuthController.selectActiveBusinessUnit(req, res);

    expect(res.statusCode).toBe(403);
    expect(res.payload.success).toBe(false);
    expect(res.payload.message).toBe('Acesso não autorizado para esta Business Unit.');
  });
});
