/**
 * user-access.test.ts
 * Testa os endpoints GET /v1/admin/users/:userId/access e PUT /v1/admin/users/:userId/access
 * e o lookup GET /v1/admin/projects-by-bu/:buId
 */
import db from '../src/config/db';
import { UserAccessService } from '../src/services/UserAccessService';
import type { EffectivePermission } from '../src/services/UserService';

jest.setTimeout(30000);

// ─── Test fixtures ────────────────────────────────────────────────────────────

let testBuId: number;
let testBuId2: number;
let testRoleId: number;
let testUserId: number;
let testProjetoId: number;
let actorId: number;

beforeAll(async () => {
  // Actor (admin)
  const actor = await db('users').whereNull('deleted_at').where('status', 'ATIVO').first();
  actorId = actor?.id ?? 0;

  // Role
  const role = await db('roles').whereNull('deleted_at').first();
  testRoleId = role?.id ?? 1;

  // Stale cleanup
  for (const code of ['TBUAC1', 'TBUAC2']) {
    const stale = await db('business_units').where({ code }).select('id');
    if (stale.length) {
      await db('user_project_access').whereIn('business_unit_id', stale.map((r: any) => r.id)).del().catch(() => {});
      await db('user_business_units').whereIn('business_unit_id', stale.map((r: any) => r.id)).del().catch(() => {});
      await db('projetos').whereIn('business_unit_id', stale.map((r: any) => r.id)).del().catch(() => {});
      await db('business_units').whereIn('id', stale.map((r: any) => r.id)).del().catch(() => {});
    }
  }
  await db('users').where('login', 'access_test_u1').del().catch(() => {});

  // Create BUs
  [testBuId] = await db('business_units').insert({ name: 'Access Test BU 1', code: 'TBUAC1' });
  [testBuId2] = await db('business_units').insert({ name: 'Access Test BU 2', code: 'TBUAC2' });

  // Create projeto in BU1
  [testProjetoId] = await db('projetos').insert({
    nome_projeto: 'Access Test Projeto',
    codigo_projeto: 'ATP-001',
    business_unit_id: testBuId,
    status: 'ATIVO',
  });

  // Create test user
  [testUserId] = await db('users').insert({
    login: 'access_test_u1', name: 'Access Test User', email: 'access_test_u1@test.com',
    auth_type: 'local', status: 'ATIVO', password_hash: 'x',
  });

  // Bind user to BU1 with GLOBAL_BU
  await db('user_business_units').insert({ user_id: testUserId, business_unit_id: testBuId, role_id: testRoleId });
  await db('user_project_access').insert({
    user_id: testUserId, business_unit_id: testBuId,
    projeto_id: null, access_type: 'GLOBAL_BU', ativo: true,
  });
});

afterAll(async () => {
  await db('user_project_access').where({ user_id: testUserId }).del().catch(() => {});
  await db('user_business_units').where({ user_id: testUserId }).del().catch(() => {});
  await db('audit_logs').where({ target_user_id: testUserId }).del().catch(() => {});
  await db('users').where({ id: testUserId }).del().catch(() => {});
  await db('projetos').where({ id: testProjetoId }).del().catch(() => {});
  await db('business_units').whereIn('id', [testBuId, testBuId2]).del().catch(() => {});
  await db.destroy();
});

// ─── getAccess ────────────────────────────────────────────────────────────────

describe('UserAccessService.getAccess', () => {
  test('retorna user, businessUnits, availableRoles, availableBusinessUnits', async () => {
    const result = await UserAccessService.getAccess(testUserId);
    expect(result.user.id).toBe(testUserId);
    expect(result.user.login).toBe('access_test_u1');
    expect(Array.isArray(result.businessUnits)).toBe(true);
    expect(Array.isArray(result.availableRoles)).toBe(true);
    expect(Array.isArray(result.availableBusinessUnits)).toBe(true);
  });

  test('retorna BU vinculada com accessMode GLOBAL_BU', async () => {
    const result = await UserAccessService.getAccess(testUserId);
    const bu = result.businessUnits.find(b => b.businessUnitId === testBuId);
    expect(bu).toBeDefined();
    expect(bu?.accessMode).toBe('GLOBAL_BU');
    expect(bu?.projectIds).toHaveLength(0);
  });

  test('retorna permissionsSummary para o papel da BU', async () => {
    const result = await UserAccessService.getAccess(testUserId);
    const bu = result.businessUnits.find(b => b.businessUnitId === testBuId);
    expect(Array.isArray(bu?.permissionsSummary)).toBe(true);
    if (bu && bu.permissionsSummary.length > 0) {
      const perm = bu.permissionsSummary[0];
      expect(perm).toHaveProperty('module_name');
      expect(perm).toHaveProperty('can_read');
      expect(perm).toHaveProperty('can_create');
      expect(perm).toHaveProperty('can_update');
      expect(perm).toHaveProperty('can_delete');
    }
  });

  test('retorna 404 para usuário inexistente', async () => {
    await expect(UserAccessService.getAccess(999999))
      .rejects.toMatchObject({ status: 404 });
  });
});

// ─── updateAccess — GLOBAL_BU ────────────────────────────────────────────────

describe('UserAccessService.updateAccess — GLOBAL_BU', () => {
  test('salva GLOBAL_BU sem projetos', async () => {
    await expect(UserAccessService.updateAccess(
      testUserId,
      [{ businessUnitId: testBuId, roleId: testRoleId, accessMode: 'GLOBAL_BU', projectIds: [] }],
      actorId
    )).resolves.toBeUndefined();

    const result = await UserAccessService.getAccess(testUserId);
    const bu = result.businessUnits.find(b => b.businessUnitId === testBuId);
    expect(bu?.accessMode).toBe('GLOBAL_BU');
  });

  test('adiciona segunda BU com GLOBAL_BU', async () => {
    await UserAccessService.updateAccess(
      testUserId,
      [
        { businessUnitId: testBuId, roleId: testRoleId, accessMode: 'GLOBAL_BU', projectIds: [] },
        { businessUnitId: testBuId2, roleId: testRoleId, accessMode: 'GLOBAL_BU', projectIds: [] },
      ],
      actorId
    );
    const result = await UserAccessService.getAccess(testUserId);
    expect(result.businessUnits).toHaveLength(2);
  });

  test('remove BU ao não enviar no payload', async () => {
    await UserAccessService.updateAccess(
      testUserId,
      [{ businessUnitId: testBuId, roleId: testRoleId, accessMode: 'GLOBAL_BU', projectIds: [] }],
      actorId
    );
    const result = await UserAccessService.getAccess(testUserId);
    expect(result.businessUnits).toHaveLength(1);
    expect(result.businessUnits[0].businessUnitId).toBe(testBuId);
  });
});

// ─── updateAccess — PROJECT_RESTRICTED ───────────────────────────────────────

describe('UserAccessService.updateAccess — PROJECT_RESTRICTED', () => {
  test('salva PROJECT_RESTRICTED com projetos válidos', async () => {
    await expect(UserAccessService.updateAccess(
      testUserId,
      [{ businessUnitId: testBuId, roleId: testRoleId, accessMode: 'PROJECT_RESTRICTED', projectIds: [testProjetoId] }],
      actorId
    )).resolves.toBeUndefined();

    const result = await UserAccessService.getAccess(testUserId);
    const bu = result.businessUnits.find(b => b.businessUnitId === testBuId);
    expect(bu?.accessMode).toBe('PROJECT_RESTRICTED');
    expect(bu?.projectIds).toContain(testProjetoId);
  });

  test('troca PROJECT_RESTRICTED para GLOBAL_BU', async () => {
    await UserAccessService.updateAccess(
      testUserId,
      [{ businessUnitId: testBuId, roleId: testRoleId, accessMode: 'GLOBAL_BU', projectIds: [] }],
      actorId
    );
    const result = await UserAccessService.getAccess(testUserId);
    const bu = result.businessUnits.find(b => b.businessUnitId === testBuId);
    expect(bu?.accessMode).toBe('GLOBAL_BU');
    expect(bu?.projectIds).toHaveLength(0);
  });

  test('rejeita PROJECT_RESTRICTED sem projetos (400)', async () => {
    await expect(UserAccessService.updateAccess(
      testUserId,
      [{ businessUnitId: testBuId, roleId: testRoleId, accessMode: 'PROJECT_RESTRICTED', projectIds: [] }],
      actorId
    )).rejects.toMatchObject({ status: 400 });
  });

  test('rejeita projeto de outra BU (cross-BU)', async () => {
    // testProjetoId belongs to testBuId, trying to use it with testBuId2
    await expect(UserAccessService.updateAccess(
      testUserId,
      [{ businessUnitId: testBuId2, roleId: testRoleId, accessMode: 'PROJECT_RESTRICTED', projectIds: [testProjetoId] }],
      actorId
    )).rejects.toMatchObject({ status: 400 });
  });

  test('rejeita BU inexistente (400)', async () => {
    await expect(UserAccessService.updateAccess(
      testUserId,
      [{ businessUnitId: 999999, roleId: testRoleId, accessMode: 'GLOBAL_BU', projectIds: [] }],
      actorId
    )).rejects.toMatchObject({ status: 400 });
  });

  test('rejeita role inexistente (400)', async () => {
    await expect(UserAccessService.updateAccess(
      testUserId,
      [{ businessUnitId: testBuId, roleId: 999999, accessMode: 'GLOBAL_BU', projectIds: [] }],
      actorId
    )).rejects.toMatchObject({ status: 400 });
  });

  test('rejeita BUs duplicadas no payload (400)', async () => {
    await expect(UserAccessService.updateAccess(
      testUserId,
      [
        { businessUnitId: testBuId, roleId: testRoleId, accessMode: 'GLOBAL_BU', projectIds: [] },
        { businessUnitId: testBuId, roleId: testRoleId, accessMode: 'GLOBAL_BU', projectIds: [] },
      ],
      actorId
    )).rejects.toMatchObject({ status: 400 });
  });
});

// ─── updateAccess — papel ─────────────────────────────────────────────────────

describe('UserAccessService.updateAccess — alteração de papel', () => {
  test('atualiza papel da BU', async () => {
    // Find a second role if available
    const roles = await db('roles').whereNull('deleted_at').select('id').limit(2);
    if (roles.length < 2) {
      console.warn('Only one role in DB — skipping role change test');
      return;
    }
    const newRoleId = roles.find((r: any) => r.id !== testRoleId)?.id;
    if (!newRoleId) return;

    await UserAccessService.updateAccess(
      testUserId,
      [{ businessUnitId: testBuId, roleId: newRoleId, accessMode: 'GLOBAL_BU', projectIds: [] }],
      actorId
    );
    const result = await UserAccessService.getAccess(testUserId);
    const bu = result.businessUnits.find(b => b.businessUnitId === testBuId);
    expect(bu?.roleId).toBe(newRoleId);

    // Restore
    await UserAccessService.updateAccess(
      testUserId,
      [{ businessUnitId: testBuId, roleId: testRoleId, accessMode: 'GLOBAL_BU', projectIds: [] }],
      actorId
    );
  });
});

// ─── updateAccess — auditoria ─────────────────────────────────────────────────

describe('UserAccessService.updateAccess — auditoria', () => {
  test('registra audit_log após alteração de escopo', async () => {
    // First set to GLOBAL_BU
    await UserAccessService.updateAccess(
      testUserId,
      [{ businessUnitId: testBuId, roleId: testRoleId, accessMode: 'GLOBAL_BU', projectIds: [] }],
      actorId
    );

    const countBefore = await db('audit_logs')
      .where({ target_user_id: testUserId, action: 'alteracao_escopo_projeto' })
      .count('id as cnt').first() as any;

    // Change to PROJECT_RESTRICTED
    await UserAccessService.updateAccess(
      testUserId,
      [{ businessUnitId: testBuId, roleId: testRoleId, accessMode: 'PROJECT_RESTRICTED', projectIds: [testProjetoId] }],
      actorId
    );

    const countAfter = await db('audit_logs')
      .where({ target_user_id: testUserId, action: 'alteracao_escopo_projeto' })
      .count('id as cnt').first() as any;

    expect(Number(countAfter?.cnt ?? 0)).toBeGreaterThan(Number(countBefore?.cnt ?? 0));
  });

  test('registra audit_log ao remover BU', async () => {
    // Ensure user has BU2
    await UserAccessService.updateAccess(
      testUserId,
      [
        { businessUnitId: testBuId, roleId: testRoleId, accessMode: 'GLOBAL_BU', projectIds: [] },
        { businessUnitId: testBuId2, roleId: testRoleId, accessMode: 'GLOBAL_BU', projectIds: [] },
      ],
      actorId
    );

    const countBefore = await db('audit_logs')
      .where({ target_user_id: testUserId, action: 'remocao_business_unit' })
      .count('id as cnt').first() as any;

    // Remove BU2
    await UserAccessService.updateAccess(
      testUserId,
      [{ businessUnitId: testBuId, roleId: testRoleId, accessMode: 'GLOBAL_BU', projectIds: [] }],
      actorId
    );

    const countAfter = await db('audit_logs')
      .where({ target_user_id: testUserId, action: 'remocao_business_unit' })
      .count('id as cnt').first() as any;

    expect(Number(countAfter?.cnt ?? 0)).toBeGreaterThan(Number(countBefore?.cnt ?? 0));
  });
});

// ─── getProjectsByBu ──────────────────────────────────────────────────────────

describe('UserAccessService.getProjectsByBu', () => {
  test('retorna projetos da BU', async () => {
    const projects = await UserAccessService.getProjectsByBu(testBuId);
    expect(Array.isArray(projects)).toBe(true);
    expect(projects.some((p: any) => p.id === testProjetoId)).toBe(true);
  });

  test('filtra por search term', async () => {
    const results = await UserAccessService.getProjectsByBu(testBuId, 'Access Test');
    expect(results.some((p: any) => p.id === testProjetoId)).toBe(true);

    const noResults = await UserAccessService.getProjectsByBu(testBuId, 'xxxxxyyy_naoexiste');
    expect(noResults).toHaveLength(0);
  });

  test('não retorna projetos de outra BU', async () => {
    const projects = await UserAccessService.getProjectsByBu(testBuId2);
    expect(projects.some((p: any) => p.id === testProjetoId)).toBe(false);
  });

  test('campos retornados incluem id, codigo_projeto, nome_projeto', async () => {
    const projects = await UserAccessService.getProjectsByBu(testBuId);
    if (projects.length > 0) {
      expect(projects[0]).toHaveProperty('id');
      expect(projects[0]).toHaveProperty('codigo_projeto');
      expect(projects[0]).toHaveProperty('nome_projeto');
    }
  });
});

// ─── Middleware de permissão (authorizePermission — integração real) ──────────
// authorizePermission faz consultas DB diretas (user_business_units, role_permissions)
// e NÃO pode ser testado com mock de req. Testamos o comportamento do middleware
// verificando que o endpoint nega acesso quando não há vínculo de BU.

describe('authorizePermission — integração via estado DB', () => {
  const { authorizePermission: authPermFn } = require('../src/api/middlewares/authMiddleware');

  async function callMiddleware(userId: number, buId: number | null, module: string, action: 'read' | 'update') {
    let status = 200; let nextCalled = false;
    const headers: any = {};
    if (buId !== null) headers['x-business-unit-id'] = String(buId);
    const req: any = {
      user: { id: userId, login: `user_${userId}`, email: `u@t.com`, name: 'T', status: 'ATIVO', auth_type: 'local' },
      headers,
      ip: '127.0.0.1', originalUrl: '/test', method: 'GET', get: () => 'test',
    };
    const res: any = { status(s: number) { status = s; return this; }, json() { return this; } };
    const next = () => { nextCalled = true; };
    await authPermFn(module, action)(req, res, next);
    return { blocked: !nextCalled, status };
  }

  test('nega acesso quando usuário não tem vínculo com a BU (403)', async () => {
    // testUserId exists but testBuId2 may not be linked — use a random BU ID
    const fakeBuId = 99997;
    const r = await callMiddleware(testUserId, fakeBuId, 'usuarios', 'read');
    expect(r.blocked).toBe(true);
    expect(r.status).toBe(403);
  });

  test('permite acesso quando usuário tem vínculo com BU e permissão adequada', async () => {
    // testUserId is linked to testBuId with testRoleId
    // Check if role has usuarios.read — if not, skip
    const usuariosPerm = await db('permissions').where({ module_name: 'usuarios' }).first();
    if (!usuariosPerm) { console.warn('permissions.usuarios not found — skip'); return; }
    const rp = await db('role_permissions').where({ role_id: testRoleId, permission_id: usuariosPerm.id }).first();
    if (!rp?.can_read) { console.warn('Role has no usuarios.read — skip'); return; }

    const r = await callMiddleware(testUserId, testBuId, 'usuarios', 'read');
    expect(r.blocked).toBe(false);
  });

  test('nega acesso quando BU não é informada e usuário não é Administrador global', async () => {
    // User with no Administrador role globally — should get 400 (no BU header, no global admin)
    const noAdminUser = await db('users').whereNull('deleted_at').where('status', 'ATIVO')
      .whereNotExists(
        db('user_business_units as ubu')
          .join('roles as r', 'ubu.role_id', 'r.id')
          .where('r.name', 'Administrador')
          .whereRaw('ubu.user_id = users.id')
          .whereNull('ubu.deleted_at')
          .select(1)
      ).first();

    if (!noAdminUser) { console.warn('No non-admin user found — skip'); return; }

    const r = await callMiddleware(noAdminUser.id, null, 'usuarios', 'read');
    expect(r.blocked).toBe(true);
    // Returns 400 (no BU header) or 403 (no permission) — both indicate blocked
    expect([400, 403]).toContain(r.status);
  });
});

// ─── /auth/me — PROJECT_RESTRICTED continua funcionando ──────────────────────

describe('PROJECT_RESTRICTED via OperationalScopeService após updateAccess', () => {
  test('OperationalScopeService resolve PROJECT_RESTRICTED após updateAccess', async () => {
    // Set to PROJECT_RESTRICTED
    await UserAccessService.updateAccess(
      testUserId,
      [{ businessUnitId: testBuId, roleId: testRoleId, accessMode: 'PROJECT_RESTRICTED', projectIds: [testProjetoId] }],
      actorId
    );

    const { OperationalScopeService } = await import('../src/services/OperationalScopeService');
    const scope = await OperationalScopeService.getUserOperationalScope(testUserId, testBuId);
    expect(scope.accessMode).toBe('PROJECT_RESTRICTED');
    expect(scope.allowedProjectIds).toContain(testProjetoId);
    expect(scope.isGlobalBuAccess).toBe(false);

    // Restore to GLOBAL_BU
    await UserAccessService.updateAccess(
      testUserId,
      [{ businessUnitId: testBuId, roleId: testRoleId, accessMode: 'GLOBAL_BU', projectIds: [] }],
      actorId
    );

    const scopeGlobal = await OperationalScopeService.getUserOperationalScope(testUserId, testBuId);
    expect(scopeGlobal.accessMode).toBe('GLOBAL_BU');
    expect(scopeGlobal.isGlobalBuAccess).toBe(true);
  });
});
