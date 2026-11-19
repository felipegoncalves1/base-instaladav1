/**
 * aprovacao-dedicada.test.ts
 * Tests for the dedicated approval page endpoints and full-access approval
 */
import db from '../src/config/db';
import { ApprovalService } from '../src/services/ApprovalService';
import { OperationalScopeService } from '../src/services/OperationalScopeService';

jest.setTimeout(30000);

let testBuId: number;
let testBuId2: number;
let testRoleId: number;
let testProjectId: number;
let pendingUserId: number;
let actorId: number;

beforeAll(async () => {
  const actor = await db('users').whereNull('deleted_at').where('status', 'ATIVO').first();
  actorId = actor?.id ?? 1;

  // Cleanup stale
  for (const code of ['APDED1', 'APDED2']) {
    const stale = await db('business_units').where({ code }).select('id');
    if (stale.length) {
      await db('user_project_access').whereIn('business_unit_id', stale.map((r: any) => r.id)).del().catch(() => {});
      await db('user_business_units').whereIn('business_unit_id', stale.map((r: any) => r.id)).del().catch(() => {});
      await db('projetos').whereIn('business_unit_id', stale.map((r: any) => r.id)).del().catch(() => {});
      await db('business_units').whereIn('id', stale.map((r: any) => r.id)).del().catch(() => {});
    }
  }
  await db('users').where('login', 'apded_u1').del().catch(() => {});
  await db('users').where('login', 'apded_mk1').del().catch(() => {});

  const role = await db('roles').whereNull('deleted_at').first();
  testRoleId = role?.id ?? 1;

  [testBuId]  = await db('business_units').insert({ name: 'ApDed BU 1', code: 'APDED1' });
  [testBuId2] = await db('business_units').insert({ name: 'ApDed BU 2', code: 'APDED2' });
  [testProjectId] = await db('projetos').insert({ nome_projeto: 'ApDed Projeto', codigo_projeto: 'APD-001', business_unit_id: testBuId, status: 'ATIVO' });

  [pendingUserId] = await db('users').insert({
    login: 'apded_u1', name: 'ApDed User', email: 'apded_u1@test.com',
    auth_type: 'local', status: 'PENDENTE', password_hash: 'x',
  });
  await db('approval_requests').insert({ user_id: pendingUserId, status: 'PENDENTE' });
});

afterAll(async () => {
  await db('user_project_access').where({ user_id: pendingUserId }).del().catch(() => {});
  await db('user_business_units').where({ user_id: pendingUserId }).del().catch(() => {});
  await db('approval_requests').where({ user_id: pendingUserId }).del().catch(() => {});
  await db('approval_tokens').whereExists(
    db('approval_requests').where('user_id', pendingUserId).whereRaw('approval_requests.id = approval_tokens.request_id').select(1)
  ).del().catch(() => {});
  await db('users').where({ id: pendingUserId }).del().catch(() => {});
  await db('projetos').where({ id: testProjectId }).del().catch(() => {});
  await db('business_units').whereIn('id', [testBuId, testBuId2]).del().catch(() => {});
  await db.destroy();
});

// ─── getPendingDetail ─────────────────────────────────────────────────────────

describe('ApprovalService.getPendingDetail', () => {
  test('retorna detalhes do usuário pendente', async () => {
    const detail = await ApprovalService.getPendingDetail(pendingUserId);
    expect(detail.id).toBe(pendingUserId);
    expect(detail.name).toBe('ApDed User');
    expect(detail.login).toBe('apded_u1');
    expect(detail.status).toBe('PENDENTE');
  });

  test('lança 404 para usuário inexistente', async () => {
    await expect(ApprovalService.getPendingDetail(999999))
      .rejects.toMatchObject({ status: 404 });
  });
});

// ─── approveWithFullAccess — GLOBAL_BU ────────────────────────────────────────

describe('ApprovalService.approveWithFullAccess — GLOBAL_BU', () => {
  let localPendingId: number;

  beforeEach(async () => {
    await db('users').where('login', 'apded_gl1').del().catch(() => {});
    [localPendingId] = await db('users').insert({
      login: 'apded_gl1', name: 'ApDed Global', email: 'apded_gl1@test.com',
      auth_type: 'local', status: 'PENDENTE', password_hash: 'x',
    });
    await db('approval_requests').insert({ user_id: localPendingId, status: 'PENDENTE' });
  });

  afterEach(async () => {
    await db('user_project_access').where({ user_id: localPendingId }).del().catch(() => {});
    await db('user_business_units').where({ user_id: localPendingId }).del().catch(() => {});
    await db('approval_requests').where({ user_id: localPendingId }).del().catch(() => {});
    await db('users').where({ id: localPendingId }).del().catch(() => {});
  });

  test('aprova com GLOBAL_BU e usuário fica ATIVO', async () => {
    await ApprovalService.approveWithFullAccess(
      localPendingId,
      [{ businessUnitId: testBuId, roleId: testRoleId, accessMode: 'GLOBAL_BU', projectIds: [] }],
      actorId
    );

    const user = await db('users').where({ id: localPendingId }).first();
    expect(user.status).toBe('ATIVO');
  });

  test('cria user_business_units após aprovação', async () => {
    await ApprovalService.approveWithFullAccess(
      localPendingId,
      [{ businessUnitId: testBuId, roleId: testRoleId, accessMode: 'GLOBAL_BU', projectIds: [] }],
      actorId
    );

    const ubu = await db('user_business_units')
      .where({ user_id: localPendingId, business_unit_id: testBuId })
      .whereNull('deleted_at').first();
    expect(ubu).toBeDefined();
    expect(ubu.role_id).toBe(testRoleId);
  });

  test('cria user_project_access GLOBAL_BU após aprovação', async () => {
    await ApprovalService.approveWithFullAccess(
      localPendingId,
      [{ businessUnitId: testBuId, roleId: testRoleId, accessMode: 'GLOBAL_BU', projectIds: [] }],
      actorId
    );

    const upa = await db('user_project_access')
      .where({ user_id: localPendingId, business_unit_id: testBuId, access_type: 'GLOBAL_BU', ativo: true })
      .whereNull('deleted_at').first();
    expect(upa).toBeDefined();
  });

  test('rejeita aprovação sem BUs (400)', async () => {
    await expect(ApprovalService.approveWithFullAccess(localPendingId, [], actorId))
      .rejects.toMatchObject({ status: 400 });
  });
});

// ─── approveWithFullAccess — PROJECT_RESTRICTED ───────────────────────────────

describe('ApprovalService.approveWithFullAccess — PROJECT_RESTRICTED', () => {
  let localPendingId: number;

  beforeEach(async () => {
    await db('users').where('login', 'apded_pr1').del().catch(() => {});
    [localPendingId] = await db('users').insert({
      login: 'apded_pr1', name: 'ApDed Restricted', email: 'apded_pr1@test.com',
      auth_type: 'local', status: 'PENDENTE', password_hash: 'x',
    });
    await db('approval_requests').insert({ user_id: localPendingId, status: 'PENDENTE' });
  });

  afterEach(async () => {
    await db('user_project_access').where({ user_id: localPendingId }).del().catch(() => {});
    await db('user_business_units').where({ user_id: localPendingId }).del().catch(() => {});
    await db('approval_requests').where({ user_id: localPendingId }).del().catch(() => {});
    await db('users').where({ id: localPendingId }).del().catch(() => {});
  });

  test('aprova com PROJECT_RESTRICTED e cria acesso ao projeto', async () => {
    await ApprovalService.approveWithFullAccess(
      localPendingId,
      [{ businessUnitId: testBuId, roleId: testRoleId, accessMode: 'PROJECT_RESTRICTED', projectIds: [testProjectId] }],
      actorId
    );

    const upa = await db('user_project_access')
      .where({ user_id: localPendingId, business_unit_id: testBuId, projeto_id: testProjectId, access_type: 'PROJECT_RESTRICTED', ativo: true })
      .whereNull('deleted_at').first();
    expect(upa).toBeDefined();

    // OperationalScope must resolve as PROJECT_RESTRICTED
    const scope = await OperationalScopeService.getUserOperationalScope(localPendingId, testBuId);
    expect(scope.accessMode).toBe('PROJECT_RESTRICTED');
    expect(scope.allowedProjectIds).toContain(testProjectId);
  });

  test('rejeita PROJECT_RESTRICTED sem projetos (400)', async () => {
    await expect(ApprovalService.approveWithFullAccess(
      localPendingId,
      [{ businessUnitId: testBuId, roleId: testRoleId, accessMode: 'PROJECT_RESTRICTED', projectIds: [] }],
      actorId
    )).rejects.toMatchObject({ status: 400 });
  });

  test('rejeita projeto de outra BU (400)', async () => {
    await expect(ApprovalService.approveWithFullAccess(
      localPendingId,
      [{ businessUnitId: testBuId2, roleId: testRoleId, accessMode: 'PROJECT_RESTRICTED', projectIds: [testProjectId] }],
      actorId
    )).rejects.toMatchObject({ status: 400 });
  });
});

// ─── Approval request is marked APROVADO ────────────────────────────────────

describe('ApprovalService — request status after approval', () => {
  test('approval_request fica APROVADO após aprovação', async () => {
    let localPendingId: number;
    [localPendingId] = await db('users').insert({
      login: 'apded_mk1', name: 'ApDed Mark', email: 'apded_mk1@test.com',
      auth_type: 'local', status: 'PENDENTE', password_hash: 'x',
    });
    await db('approval_requests').insert({ user_id: localPendingId, status: 'PENDENTE' });

    await ApprovalService.approveWithFullAccess(
      localPendingId,
      [{ businessUnitId: testBuId, roleId: testRoleId, accessMode: 'GLOBAL_BU', projectIds: [] }],
      actorId
    );

    const req = await db('approval_requests').where({ user_id: localPendingId }).first();
    expect(req.status).toBe('APROVADO');
    expect(req.actioned_by).toBe(actorId);

    // Cleanup
    await db('user_project_access').where({ user_id: localPendingId }).del();
    await db('user_business_units').where({ user_id: localPendingId }).del();
    await db('approval_requests').where({ user_id: localPendingId }).del();
    await db('users').where({ id: localPendingId }).del();
  });
});
