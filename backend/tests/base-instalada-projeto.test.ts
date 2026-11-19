/**
 * base-instalada-projeto.test.ts
 * Tests for the dedicated project overview endpoint
 */
import db from '../src/config/db';
import { BaseInstaladaService } from '../src/services/BaseInstaladaService';
import { OperationalScopeService } from '../src/services/OperationalScopeService';

jest.setTimeout(30000);

// ─── Fixtures ─────────────────────────────────────────────────────────────────

let testBuId: number;
let testBuOtherId: number;
let testProjetoId: number;
let testProjetoOtherId: number;
let testUserId: number;
let testUserRestrictedId: number;
let roleId: number;

beforeAll(async () => {
  // Cleanup
  for (const code of ['BIPJ_TST1', 'BIPJ_TST2']) {
    const stale = await db('business_units').where({ code }).select('id');
    if (stale.length) {
      await db('user_project_access').whereIn('business_unit_id', stale.map((r: any) => r.id)).del().catch(() => {});
      await db('user_business_units').whereIn('business_unit_id', stale.map((r: any) => r.id)).del().catch(() => {});
      await db('base_instalada_ciclos').whereIn('projeto_id',
        await db('projetos').whereIn('business_unit_id', stale.map((r: any) => r.id)).select('id').then(r => r.map((x: any) => x.id))
      ).del().catch(() => {});
      await db('projetos').whereIn('business_unit_id', stale.map((r: any) => r.id)).del().catch(() => {});
      await db('business_units').whereIn('id', stale.map((r: any) => r.id)).del().catch(() => {});
    }
  }
  await db('users').whereIn('login', ['bipj_u1', 'bipj_u2']).del().catch(() => {});

  const role = await db('roles').whereNull('deleted_at').first();
  roleId = role?.id ?? 1;

  [testBuId]      = await db('business_units').insert({ name: 'BI Proj Test BU 1', code: 'BIPJ_TST1' });
  [testBuOtherId] = await db('business_units').insert({ name: 'BI Proj Test BU 2', code: 'BIPJ_TST2' });

  [testProjetoId]      = await db('projetos').insert({ nome_projeto: 'Proj BI Test', codigo_projeto: 'BIPT-001', business_unit_id: testBuId, status: 'ATIVO' });
  [testProjetoOtherId] = await db('projetos').insert({ nome_projeto: 'Proj BI Other', codigo_projeto: 'BIPT-002', business_unit_id: testBuOtherId, status: 'ATIVO' });

  [testUserId] = await db('users').insert({ login: 'bipj_u1', name: 'BI Proj User', email: 'bipj1@t.com', auth_type: 'local', status: 'ATIVO', password_hash: 'x' });
  await db('user_business_units').insert({ user_id: testUserId, business_unit_id: testBuId, role_id: roleId });
  await db('user_project_access').insert({ user_id: testUserId, business_unit_id: testBuId, projeto_id: null, access_type: 'GLOBAL_BU', ativo: true });

  [testUserRestrictedId] = await db('users').insert({ login: 'bipj_u2', name: 'BI Proj Restricted', email: 'bipj2@t.com', auth_type: 'local', status: 'ATIVO', password_hash: 'x' });
  await db('user_business_units').insert({ user_id: testUserRestrictedId, business_unit_id: testBuId, role_id: roleId });
  await db('user_project_access').insert({ user_id: testUserRestrictedId, business_unit_id: testBuId, projeto_id: testProjetoId, access_type: 'PROJECT_RESTRICTED', ativo: true });
});

afterAll(async () => {
  await db('user_project_access').whereIn('user_id', [testUserId, testUserRestrictedId]).del().catch(() => {});
  await db('user_business_units').whereIn('user_id', [testUserId, testUserRestrictedId]).del().catch(() => {});
  await db('users').whereIn('id', [testUserId, testUserRestrictedId]).del().catch(() => {});
  await db('projetos').whereIn('id', [testProjetoId, testProjetoOtherId]).del().catch(() => {});
  await db('business_units').whereIn('id', [testBuId, testBuOtherId]).del().catch(() => {});
  await db.destroy();
});

// ─── getProjectOverview ───────────────────────────────────────────────────────

describe('BaseInstaladaService.getProjectOverview', () => {
  test('retorna projeto com summary para projeto existente', async () => {
    const scope = await OperationalScopeService.getUserOperationalScope(testUserId, testBuId);
    const result = await BaseInstaladaService.getProjectOverview(testProjetoId, testBuId, scope);

    expect(result.project.id).toBe(testProjetoId);
    expect(result.project.codigo_projeto).toBe('BIPT-001');
    expect(result.project.nome_projeto).toBe('Proj BI Test');
    expect(result.project.status).toBe('ATIVO');
    expect(result.summary).toBeDefined();
    expect(typeof result.summary.totalAtivos).toBe('number');
    expect(typeof result.summary.ciclosAtivos).toBe('number');
    expect(typeof result.summary.clientes).toBe('number');
    expect(typeof result.summary.contratos).toBe('number');
  });

  test('retorna summary zerado para projeto sem ciclos', async () => {
    const scope = await OperationalScopeService.getUserOperationalScope(testUserId, testBuId);
    const result = await BaseInstaladaService.getProjectOverview(testProjetoId, testBuId, scope);

    expect(result.summary.totalAtivos).toBe(0);
    expect(result.summary.totalCiclos).toBe(0);
    expect(result.summary.ciclosAtivos).toBe(0);
  });

  test('rejeita projeto de outra BU (404)', async () => {
    const scope = await OperationalScopeService.getUserOperationalScope(testUserId, testBuId);
    await expect(
      BaseInstaladaService.getProjectOverview(testProjetoOtherId, testBuId, scope)
    ).rejects.toMatchObject({ status: 404 });
  });

  test('rejeita projeto inexistente (404)', async () => {
    const scope = await OperationalScopeService.getUserOperationalScope(testUserId, testBuId);
    await expect(
      BaseInstaladaService.getProjectOverview(999999, testBuId, scope)
    ).rejects.toMatchObject({ status: 404 });
  });

  test('PROJECT_RESTRICTED: permite acesso a projeto autorizado', async () => {
    const scope = await OperationalScopeService.getUserOperationalScope(testUserRestrictedId, testBuId);
    expect(scope.accessMode).toBe('PROJECT_RESTRICTED');
    expect(scope.allowedProjectIds).toContain(testProjetoId);

    const result = await BaseInstaladaService.getProjectOverview(testProjetoId, testBuId, scope);
    expect(result.project.id).toBe(testProjetoId);
  });

  test('PROJECT_RESTRICTED: rejeita acesso a projeto não autorizado (403)', async () => {
    const scope = await OperationalScopeService.getUserOperationalScope(testUserRestrictedId, testBuId);

    // Create another project in same BU that user doesn't have access to
    const [otherProjId] = await db('projetos').insert({
      nome_projeto: 'Proj Blocked', codigo_projeto: 'BIPT-BLK', business_unit_id: testBuId, status: 'ATIVO',
    });

    try {
      await expect(
        BaseInstaladaService.getProjectOverview(otherProjId, testBuId, scope)
      ).rejects.toMatchObject({ status: 403 });
    } finally {
      await db('projetos').where({ id: otherProjId }).del();
    }
  });

  test('summary conta apenas dados do projeto', async () => {
    // Create another project with a ciclo in same BU
    const [otherProjId] = await db('projetos').insert({
      nome_projeto: 'Proj Outro', codigo_projeto: 'BIPT-OTR', business_unit_id: testBuId, status: 'ATIVO',
    });

    // Insert ativo for the ciclo
    const [ativoId] = await db('ativos').insert({ descricao: 'Ativo Test BI', business_unit_id: testBuId, status: 'ATIVO' });

    // Ciclo in otherProjId
    await db('base_instalada_ciclos').insert({
      ciclo_codigo: 'BIPT-TEST-001',
      business_unit_id: testBuId,
      ativo_id: ativoId,
      projeto_id: otherProjId,
      status: 'ATIVO',
      situacao: 'ATIVO',
      monitoramento: false,
      troca_tecnica: false,
      data_inicio: '2026-01-01',
    });

    try {
      const scope = await OperationalScopeService.getUserOperationalScope(testUserId, testBuId);

      // Overview for testProjetoId should not include ciclo from otherProjId
      const result = await BaseInstaladaService.getProjectOverview(testProjetoId, testBuId, scope);
      expect(result.summary.totalCiclos).toBe(0);  // testProjetoId has no ciclos

      // Overview for otherProjId should have 1 ciclo
      const resultOther = await BaseInstaladaService.getProjectOverview(otherProjId, testBuId, scope);
      expect(resultOther.summary.totalCiclos).toBe(1);
      expect(resultOther.summary.ciclosAtivos).toBe(1);
    } finally {
      await db('base_instalada_ciclos').where('ciclo_codigo', 'BIPT-TEST-001').del().catch(() => {});
      await db('ativos').where({ id: ativoId }).del().catch(() => {});
      await db('projetos').where({ id: otherProjId }).del().catch(() => {});
    }
  });

  test('cross-BU: não retorna projeto de outra BU mesmo com mesmo ID lógico', async () => {
    const scope = await OperationalScopeService.getUserOperationalScope(testUserId, testBuId);
    // testProjetoOtherId belongs to testBuOtherId, querying with testBuId should 404
    await expect(
      BaseInstaladaService.getProjectOverview(testProjetoOtherId, testBuId, scope)
    ).rejects.toMatchObject({ status: 404 });
  });
});
