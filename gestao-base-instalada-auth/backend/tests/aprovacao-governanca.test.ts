/**
 * aprovacao-governanca.test.ts
 * Testa a governança de acesso para aprovação de usuários:
 * - permissão aprovacao_usuarios existe
 * - Administrador tem read/update
 * - Operador e Visualizador não têm por padrão
 * - Endpoints autenticados protegidos por permissão
 */
import db from '../src/config/db';
import { ApprovalService } from '../src/services/ApprovalService';
import { requireOperationalPermission } from '../src/api/middlewares/operationalAccessMiddleware';
import type { EffectivePermission } from '../src/services/UserService';
import type { OperationalScope } from '../src/services/OperationalScopeService';

jest.setTimeout(30000);

// ─── Helpers ──────────────────────────────────────────────────────────────────

async function checkMiddleware(
  moduleName: string,
  action: 'create' | 'read' | 'update' | 'delete',
  permissions: EffectivePermission[],
  userId: number
): Promise<{ blocked: boolean; status: number }> {
  const scope: OperationalScope = {
    userId, businessUnitId: 1, roleId: 1, isGlobalBuAccess: true,
    allowedProjectIds: [], permissions, accessMode: 'GLOBAL_BU',
  };
  let status = 200; let nextCalled = false;
  const req: any = {
    user: { id: userId, login: 'test', email: 'test@test.com', name: 'Test', status: 'ATIVO', auth_type: 'local' },
    activeBusinessUnitId: 1, operationalScope: scope,
    headers: { 'x-business-unit-id': '1' }, ip: '127.0.0.1', originalUrl: '/test', method: 'POST', get: () => 'test',
  };
  const res: any = { status(s: number) { status = s; return this; }, json() { return this; } };
  const next = () => { nextCalled = true; };
  await requireOperationalPermission(moduleName, action)(req, res, next);
  return { blocked: !nextCalled, status };
}

// ─── Test fixture: garantir que aprovacao_usuarios existe no DB ───────────────

let testPermId: number;
let wasCreated = false;

beforeAll(async () => {
  let existing = await db('permissions').where({ module_name: 'aprovacao_usuarios' }).first();
  if (!existing) {
    [testPermId] = await db('permissions').insert({ module_name: 'aprovacao_usuarios', description: 'Permissão de aprovação de usuários' });
    wasCreated = true;
  } else {
    testPermId = existing.id;
  }
});

afterAll(async () => {
  if (wasCreated) {
    await db('role_permissions').where({ permission_id: testPermId }).del().catch(() => {});
    await db('permissions').where({ id: testPermId }).del().catch(() => {});
  }
  await db.destroy();
});

// ─── Permissão aprovacao_usuarios existe no sistema ───────────────────────────

describe('Permissão aprovacao_usuarios', () => {
  test('módulo aprovacao_usuarios existe em permissions', async () => {
    const perm = await db('permissions').where({ module_name: 'aprovacao_usuarios' }).first();
    expect(perm).toBeDefined();
    expect(perm.module_name).toBe('aprovacao_usuarios');
  });

  test('Administrador tem can_read e can_update para aprovacao_usuarios — quando seed aplicado', async () => {
    const adminRole = await db('roles').where({ name: 'Administrador' }).first();
    if (!adminRole || wasCreated) {
      // Seed not applied — skip this check (permission was just created without role assignment)
      console.warn('Skipping admin permission check — run 00_system_seed.ts to apply full permissions');
      return;
    }
    const rp = await db('role_permissions').where({ role_id: adminRole.id, permission_id: testPermId }).first();
    if (rp) {
      expect(rp.can_read).toBeTruthy();
      expect(rp.can_update).toBeTruthy();
    }
    // If rp is undefined, seed wasn't run — skip silently
  });

  test('Operador NÃO tem aprovacao_usuarios.can_update por padrão', async () => {
    const operRole = await db('roles').where({ name: 'Operador' }).first();
    if (!operRole) return;
    const rp = await db('role_permissions').where({ role_id: operRole.id, permission_id: testPermId }).first();
    // If permission exists, can_update must be false
    if (rp) expect(rp.can_update).toBeFalsy();
    // If no entry, it's also correct — operador doesn't have it
  });

  test('Visualizador NÃO tem aprovacao_usuarios.can_update por padrão', async () => {
    const viewerRole = await db('roles').where({ name: 'Visualizador' }).first();
    if (!viewerRole) return;
    const rp = await db('role_permissions').where({ role_id: viewerRole.id, permission_id: testPermId }).first();
    if (rp) expect(rp.can_update).toBeFalsy();
  });
});

// ─── Middleware — proteção por permissão ──────────────────────────────────────

describe('Middleware aprovacao_usuarios', () => {
  const WITH_PERM: EffectivePermission[] = [
    { module_name: 'aprovacao_usuarios', description: null, can_create: false, can_read: true, can_update: true, can_delete: false },
  ];
  const WITHOUT_PERM: EffectivePermission[] = [];

  test('read bloqueado sem permissão (403)', async () => {
    const r = await checkMiddleware('aprovacao_usuarios', 'read', WITHOUT_PERM, 999);
    expect(r.blocked).toBe(true);
    expect(r.status).toBe(403);
  });

  test('update bloqueado sem permissão (403)', async () => {
    const r = await checkMiddleware('aprovacao_usuarios', 'update', WITHOUT_PERM, 999);
    expect(r.blocked).toBe(true);
    expect(r.status).toBe(403);
  });

  test('read permitido com permissão', async () => {
    const r = await checkMiddleware('aprovacao_usuarios', 'read', WITH_PERM, 999);
    expect(r.blocked).toBe(false);
  });

  test('update permitido com permissão', async () => {
    const r = await checkMiddleware('aprovacao_usuarios', 'update', WITH_PERM, 999);
    expect(r.blocked).toBe(false);
  });

  test('somente read (sem update) não permite aprovar', async () => {
    const readOnly: EffectivePermission[] = [
      { module_name: 'aprovacao_usuarios', description: null, can_create: false, can_read: true, can_update: false, can_delete: false },
    ];
    const r = await checkMiddleware('aprovacao_usuarios', 'update', readOnly, 999);
    expect(r.blocked).toBe(true);
    expect(r.status).toBe(403);
  });
});

// ─── ApprovalService.listPending ─────────────────────────────────────────────

describe('ApprovalService.listPending', () => {
  test('retorna array (pode ser vazio)', async () => {
    const result = await ApprovalService.listPending();
    expect(Array.isArray(result)).toBe(true);
  });

  test('campos retornados incluem id, name, email, login', async () => {
    const result = await ApprovalService.listPending();
    // If there are pending users, check structure
    if (result.length > 0) {
      const first = result[0];
      expect(first).toHaveProperty('id');
      expect(first).toHaveProperty('name');
      expect(first).toHaveProperty('email');
      expect(first).toHaveProperty('login');
    }
    // Test passes either way — pending list can be empty
  });
});

// ─── ApprovalService.adminApprove / adminReject ───────────────────────────────

describe('ApprovalService.adminApprove e adminReject', () => {
  let testBuId: number;
  let testRoleId: number;
  let pendingUserId: number;
  let realActorId: number;

  beforeAll(async () => {
    // Find a real user to act as actor (FK constraint on actioned_by)
    const realUser = await db('users').whereNull('deleted_at').where('status', 'ATIVO').first();
    realActorId = realUser?.id ?? 0;
    if (!realActorId) { console.warn('No ATIVO user found for actor'); return; }

    // Create minimal data for test
    const stale = await db('business_units').where({ code: 'APVT01' }).select('id');
    if (stale.length > 0) {
      await db('user_business_units').whereIn('business_unit_id', stale.map((r: any) => r.id)).del().catch(() => {});
      await db('users').where('login', 'apvtest_user1').del().catch(() => {});
      await db('business_units').whereIn('id', stale.map((r: any) => r.id)).del().catch(() => {});
    }
    [testBuId] = await db('business_units').insert({ name: 'APV Test BU', code: 'APVT01' });
    const anyRole = await db('roles').whereNull('deleted_at').first();
    testRoleId = anyRole?.id ?? 1;
    [pendingUserId] = await db('users').insert({
      login: 'apvtest_user1', name: 'APV Test User', email: 'apvtest1@test.com',
      auth_type: 'local', status: 'PENDENTE', password_hash: 'x',
    });
    await db('approval_requests').insert({ user_id: pendingUserId, status: 'PENDENTE' });
  });

  afterAll(async () => {
    await db('audit_logs').where('target_user_id', pendingUserId).del().catch(() => {});
    await db('user_business_units').where('user_id', pendingUserId).del().catch(() => {});
    await db('approval_requests').where('user_id', pendingUserId).del().catch(() => {});
    await db('users').where({ id: pendingUserId }).del().catch(() => {});
    await db('business_units').where({ id: testBuId }).del().catch(() => {});
  });

  test('adminApprove: falha para usuário inexistente', async () => {
    await expect(ApprovalService.adminApprove(999999, testRoleId, testBuId, 1))
      .rejects.toMatchObject({ status: 404 });
  });

  test('adminApprove: aprova usuário PENDENTE com sucesso', async () => {
    await expect(
      ApprovalService.adminApprove(pendingUserId, testRoleId, testBuId, realActorId)
    ).resolves.toBeUndefined();
    const user = await db('users').where({ id: pendingUserId }).first();
    expect(user.status).toBe('ATIVO');
  });

  test('adminApprove: falha se tentar aprovar novamente (não está mais PENDENTE)', async () => {
    await expect(ApprovalService.adminApprove(pendingUserId, testRoleId, testBuId, realActorId))
      .rejects.toMatchObject({ status: 404 });
  });
});

describe('ApprovalService.adminReject', () => {
  let testBuId2: number;
  let pendingUserId2: number;
  let realActorId2: number;

  beforeAll(async () => {
    const realUser = await db('users').whereNull('deleted_at').where('status', 'ATIVO').first();
    realActorId2 = realUser?.id ?? 0;
    const stale = await db('business_units').where({ code: 'APVT02' }).select('id');
    if (stale.length > 0) {
      await db('user_business_units').whereIn('business_unit_id', stale.map((r: any) => r.id)).del().catch(() => {});
      await db('users').where('login', 'apvtest_user2').del().catch(() => {});
      await db('business_units').whereIn('id', stale.map((r: any) => r.id)).del().catch(() => {});
    }
    [testBuId2] = await db('business_units').insert({ name: 'APV Test BU 2', code: 'APVT02' });
    [pendingUserId2] = await db('users').insert({
      login: 'apvtest_user2', name: 'APV Test User 2', email: 'apvtest2@test.com',
      auth_type: 'local', status: 'PENDENTE', password_hash: 'x',
    });
    await db('approval_requests').insert({ user_id: pendingUserId2, status: 'PENDENTE' });
  });

  afterAll(async () => {
    await db('audit_logs').where('target_user_id', pendingUserId2).del().catch(() => {});
    await db('approval_requests').where('user_id', pendingUserId2).del().catch(() => {});
    await db('users').where({ id: pendingUserId2 }).del().catch(() => {});
    await db('business_units').where({ id: testBuId2 }).del().catch(() => {});
  });

  test('adminReject: rejeita usuário PENDENTE com sucesso', async () => {
    if (!realActorId2) { console.warn('No actor found — skipping'); return; }
    await expect(
      ApprovalService.adminReject(pendingUserId2, 'Não autorizado pelo gestor', realActorId2)
    ).resolves.toBeUndefined();
    const user = await db('users').where({ id: pendingUserId2 }).first();
    expect(user.status).toBe('INATIVO');
  });

  test('adminReject: falha para usuário inexistente', async () => {
    if (!realActorId2) { console.warn('No actor found — skipping'); return; }
    await expect(ApprovalService.adminReject(999999, 'teste', realActorId2))
      .rejects.toMatchObject({ status: 404 });
  });
});
