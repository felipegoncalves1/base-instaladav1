import { ApprovalService } from '../../src/services/ApprovalService';
import db from '../../src/config/db';

describe('ApprovalService Integration Tests', () => {
  const testLogin = 'test_approval_user';
  const testEmail = 'test_approval@tecnoset.com.br';
  let testUserId: number;
  let adminUserId: number;
  let roleId: number;
  let buId: number;

  beforeAll(async () => {
    // 1. Fetch default Admin User
    const admin = await db('users').where({ login: 'admin' }).first();
    adminUserId = admin.id;

    // 2. Fetch standard Role and BU
    const role = await db('roles').where({ name: 'Operador' }).first();
    roleId = role.id;

    const bu = await db('business_units').where({ code: 'TH_MATRIZ' }).first();
    buId = bu.id;

    // 3. Clean up and create test user
    await db('users').where({ login: testLogin }).del();
    const [id] = await db('users').insert({
      name: 'Test Approval User',
      email: testEmail,
      login: testLogin,
      auth_type: 'local',
      status: 'PENDENTE'
    });
    testUserId = id;
  });

  afterAll(async () => {
    // Clean up
    await db('user_business_units').where({ user_id: testUserId }).del();
    await db('approval_tokens').whereIn('request_id', function() {
      this.select('id').from('approval_requests').where({ user_id: testUserId });
    }).del();
    await db('approval_requests').where({ user_id: testUserId }).del();
    await db('users').where({ id: testUserId }).del();
    await db.destroy(); // Close connection
  });

  it('should successfully create, validate, and approve a user request', async () => {
    // Create approval request and token
    const token = await ApprovalService.createRequest(testUserId);
    expect(token).toBeDefined();

    // Validate token
    const validation = await ApprovalService.validateToken(token);
    expect(validation).toBeDefined();
    expect(validation.user.id).toBe(testUserId);
    expect(validation.requestRecord.status).toBe('PENDENTE');

    // Approve user
    await ApprovalService.approve(token, roleId, buId, adminUserId);

    // Verify user is now ATIVO in DB
    const updatedUser = await db('users').where({ id: testUserId }).first();
    expect(updatedUser.status).toBe('ATIVO');

    // Verify Business Unit mapping is created
    const buMap = await db('user_business_units').where({ user_id: testUserId }).first();
    expect(buMap).toBeDefined();
    expect(buMap.business_unit_id).toBe(buId);
    expect(buMap.role_id).toBe(roleId);
  }, 15000);

  it('should successfully reject a user request', async () => {
    // Create new pending user
    const rejectLogin = 'test_reject_user';
    await db('users').where({ login: rejectLogin }).del();

    const [rejUserId] = await db('users').insert({
      name: 'Test Reject User',
      email: 'test_reject@tecnoset.com.br',
      login: rejectLogin,
      auth_type: 'local',
      status: 'PENDENTE'
    });

    const token = await ApprovalService.createRequest(rejUserId);
    expect(token).toBeDefined();

    // Reject user
    await ApprovalService.reject(token, 'Incorreto', adminUserId);

    // Verify user is now INATIVO
    const updatedUser = await db('users').where({ id: rejUserId }).first();
    expect(updatedUser.status).toBe('INATIVO');

    // Clean up
    await db('approval_tokens').whereIn('request_id', function() {
      this.select('id').from('approval_requests').where({ user_id: rejUserId });
    }).del();
    await db('approval_requests').where({ user_id: rejUserId }).del();
    await db('users').where({ id: rejUserId }).del();
  }, 15000);
});
