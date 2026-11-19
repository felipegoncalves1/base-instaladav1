import path from 'path';
import db from '../../src/config/db';
import { seed as seedOperationalPermissions } from '../../src/database/seeds/20260528180000_operational_permissions_seed';
import {
  OperationalScopeError,
  OperationalScopeService
} from '../../src/services/OperationalScopeService';
import {
  applyBusinessUnitScope,
  applyProjectScope
} from '../../src/services/OperationalQueryScopes';
import { OperationalValidationService } from '../../src/services/OperationalValidationService';
import {
  requireActiveBusinessUnit,
  requireOperationalPermission
} from '../../src/api/middlewares/operationalAccessMiddleware';

jest.setTimeout(60000);

describe('Operational scope foundation', () => {
  const suffix = String(Date.now()).slice(-6);

  let adminRoleId: number;
  let limitedRoleId: number;
  let clientesPermissionId: number;

  let globalCompatUserId: number;
  let globalExplicitUserId: number;
  let restrictedUserId: number;
  let noAssignmentUserId: number;
  let limitedUserId: number;

  let businessUnitId: number;
  let secondaryBusinessUnitId: number;

  let clienteId: number;
  let deletedClienteId: number;
  let foreignClienteId: number;

  let projetoId: number;
  let projeto2Id: number;
  let secondaryProjetoId: number;

  let contratoId: number;
  let contrato2Id: number;

  let fabricanteId: number;
  let tecnologiaId: number;
  let tipoAtivoId: number;
  let modeloAtivoId: number;
  let ativoId: number;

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
    const migrationsDir = path.join(__dirname, '../../src/database/migrations');
    await db.migrate.latest({ directory: migrationsDir });
    await seedOperationalPermissions(db);

    const adminRole = await db('roles').where({ name: 'Administrador', deleted_at: null }).first();
    const clientesPermission = await db('permissions').where({ module_name: 'clientes', deleted_at: null }).first();

    adminRoleId = adminRole.id;
    clientesPermissionId = clientesPermission.id;

    const roleName = `Role Scope ${suffix}`;
    const existingLimitedRole = await db('roles').where({ name: roleName }).first();
    if (existingLimitedRole) {
      await db('role_permissions').where({ role_id: existingLimitedRole.id }).del();
      await db('roles').where({ id: existingLimitedRole.id }).del();
    }

    const [createdRoleId] = await db('roles').insert({
      name: roleName,
      description: 'Role de escopo operacional para testes'
    });
    limitedRoleId = createdRoleId;

    await db('role_permissions').insert({
      role_id: limitedRoleId,
      permission_id: clientesPermissionId,
      can_create: false,
      can_read: true,
      can_update: false,
      can_delete: false
    });

    [globalCompatUserId] = await db('users').insert({
      name: `Global Compat ${suffix}`,
      email: `global.compat.${suffix}@example.com`,
      login: `global_compat_${suffix}`,
      auth_type: 'local',
      status: 'ATIVO'
    });
    [globalExplicitUserId] = await db('users').insert({
      name: `Global Explicit ${suffix}`,
      email: `global.explicit.${suffix}@example.com`,
      login: `global_explicit_${suffix}`,
      auth_type: 'local',
      status: 'ATIVO'
    });
    [restrictedUserId] = await db('users').insert({
      name: `Restricted ${suffix}`,
      email: `restricted.${suffix}@example.com`,
      login: `restricted_${suffix}`,
      auth_type: 'local',
      status: 'ATIVO'
    });
    [noAssignmentUserId] = await db('users').insert({
      name: `No Assignment ${suffix}`,
      email: `no.assignment.${suffix}@example.com`,
      login: `no_assignment_${suffix}`,
      auth_type: 'local',
      status: 'ATIVO'
    });
    [limitedUserId] = await db('users').insert({
      name: `Limited ${suffix}`,
      email: `limited.${suffix}@example.com`,
      login: `limited_${suffix}`,
      auth_type: 'local',
      status: 'ATIVO'
    });

    [businessUnitId] = await db('business_units').insert({
      name: `BU Scope ${suffix}`,
      code: `BU_SC_${suffix}`
    });
    [secondaryBusinessUnitId] = await db('business_units').insert({
      name: `BU Scope Secondary ${suffix}`,
      code: `BU_S2_${suffix}`
    });

    await db('user_business_units').insert([
      { user_id: globalCompatUserId, business_unit_id: businessUnitId, role_id: adminRoleId },
      { user_id: globalExplicitUserId, business_unit_id: businessUnitId, role_id: adminRoleId },
      { user_id: restrictedUserId, business_unit_id: businessUnitId, role_id: adminRoleId },
      { user_id: limitedUserId, business_unit_id: businessUnitId, role_id: limitedRoleId }
    ]);

    [clienteId] = await db('clientes').insert({
      business_unit_id: businessUnitId,
      razao_social: `Cliente Operacional ${suffix}`,
      nome_fantasia: `Cliente Operacional ${suffix}`,
      cnpj: `11.111.111/0001-${String(Date.now()).slice(-2)}`,
      endereco: 'Rua Teste 100',
      status: 'ATIVO'
    });
    [deletedClienteId] = await db('clientes').insert({
      business_unit_id: businessUnitId,
      razao_social: `Cliente Deletado ${suffix}`,
      nome_fantasia: `Cliente Deletado ${suffix}`,
      cnpj: `22.222.222/0001-${String(Date.now()).slice(-2)}`,
      endereco: 'Rua Teste 200',
      status: 'ATIVO',
      deleted_at: new Date()
    });
    [foreignClienteId] = await db('clientes').insert({
      business_unit_id: secondaryBusinessUnitId,
      razao_social: `Cliente Secundario ${suffix}`,
      nome_fantasia: `Cliente Secundario ${suffix}`,
      cnpj: `33.333.333/0001-${String(Date.now()).slice(-2)}`,
      endereco: 'Rua Teste 300',
      status: 'ATIVO'
    });

    [projetoId] = await db('projetos').insert({
      business_unit_id: businessUnitId,
      codigo_projeto: `PROJ_SCOPE_A_${suffix}`,
      nome_projeto: 'Projeto Scope A',
      status: 'ATIVO'
    });
    [projeto2Id] = await db('projetos').insert({
      business_unit_id: businessUnitId,
      codigo_projeto: `PROJ_SCOPE_B_${suffix}`,
      nome_projeto: 'Projeto Scope B',
      status: 'ATIVO'
    });
    [secondaryProjetoId] = await db('projetos').insert({
      business_unit_id: secondaryBusinessUnitId,
      codigo_projeto: `PROJ_SCOPE_C_${suffix}`,
      nome_projeto: 'Projeto Scope C',
      status: 'ATIVO'
    });

    [contratoId] = await db('contratos').insert({
      business_unit_id: businessUnitId,
      projeto_id: projetoId,
      numero_contrato: `CTR_SCOPE_A_${suffix}`,
      tipo: 'CONTRATO',
      status: 'ATIVO'
    });
    [contrato2Id] = await db('contratos').insert({
      business_unit_id: businessUnitId,
      projeto_id: projeto2Id,
      numero_contrato: `CTR_SCOPE_B_${suffix}`,
      tipo: 'CONTRATO',
      status: 'ATIVO'
    });

    await db('cliente_projetos').insert({
      business_unit_id: businessUnitId,
      cliente_id: clienteId,
      projeto_id: projetoId,
      ativo: true
    });

    await db('cliente_contratos').insert({
      business_unit_id: businessUnitId,
      cliente_id: clienteId,
      contrato_id: contratoId,
      ativo: true
    });

    [fabricanteId] = await db('fabricantes').insert({
      business_unit_id: businessUnitId,
      nome: `Fabricante ${suffix}`,
      status: 'ATIVO'
    });

    [tecnologiaId] = await db('tecnologias').insert({
      business_unit_id: businessUnitId,
      nome: `Tecnologia ${suffix}`,
      status: 'ATIVO'
    });

    [tipoAtivoId] = await db('tipos_ativo').insert({
      business_unit_id: businessUnitId,
      nome: `Tipo ${suffix}`,
      status: 'ATIVO'
    });

    [modeloAtivoId] = await db('modelos_ativo').insert({
      business_unit_id: businessUnitId,
      fabricante_id: fabricanteId,
      tecnologia_id: tecnologiaId,
      tipo_ativo_id: tipoAtivoId,
      nome: `Modelo ${suffix}`,
      status: 'ATIVO'
    });

    [ativoId] = await db('ativos').insert({
      business_unit_id: businessUnitId,
      descricao: `Ativo ${suffix}`,
      numero_serie: `NS_${suffix}`,
      patrimonio: `PAT_${suffix}`,
      fabricante_id: fabricanteId,
      tecnologia_id: tecnologiaId,
      modelo_id: modeloAtivoId,
      tipo_ativo_id: tipoAtivoId,
      status: 'ATIVO'
    });

    await db('base_instalada_ciclos').insert({
      business_unit_id: businessUnitId,
      ciclo_codigo: `CICLO_${suffix}`,
      ativo_id: ativoId,
      cliente_id: clienteId,
      projeto_id: projetoId,
      contrato_id: contratoId,
      status: 'ATIVO',
      status_operacional: 'ALOCADO',
      data_inicio: new Date('2026-01-01'),
      situacao: 'ATIVO'
    });

    await db('user_project_access').insert([
      {
        user_id: globalExplicitUserId,
        business_unit_id: businessUnitId,
        projeto_id: null,
        access_type: 'GLOBAL_BU',
        ativo: true
      },
      {
        user_id: restrictedUserId,
        business_unit_id: businessUnitId,
        projeto_id: projetoId,
        access_type: 'PROJECT_RESTRICTED',
        ativo: true
      }
    ]);
  });

  afterAll(async () => {
    const userIds = [
      globalCompatUserId,
      globalExplicitUserId,
      restrictedUserId,
      limitedUserId,
      noAssignmentUserId
    ].filter((value): value is number => Number.isFinite(value));
    const businessUnitIds = [businessUnitId, secondaryBusinessUnitId].filter(
      (value): value is number => Number.isFinite(value)
    );
    const clientIds = [clienteId, deletedClienteId, foreignClienteId].filter(
      (value): value is number => Number.isFinite(value)
    );
    const projectIds = [projetoId, projeto2Id, secondaryProjetoId].filter(
      (value): value is number => Number.isFinite(value)
    );
    const contractIds = [contratoId, contrato2Id].filter((value): value is number => Number.isFinite(value));

    if (userIds.length > 0) {
      await db('user_project_access')
        .whereIn('user_id', userIds)
        .del();
    }

    if (ativoId) {
      await db('base_instalada_ciclos').where({ ativo_id: ativoId }).del();
      await db('ativos').where({ id: ativoId }).del();
    }

    if (modeloAtivoId) {
      await db('modelos_ativo').where({ id: modeloAtivoId }).del();
    }

    if (tipoAtivoId) {
      await db('tipos_ativo').where({ id: tipoAtivoId }).del();
    }

    if (tecnologiaId) {
      await db('tecnologias').where({ id: tecnologiaId }).del();
    }

    if (fabricanteId) {
      await db('fabricantes').where({ id: fabricanteId }).del();
    }

    if (clienteId) {
      await db('cliente_contratos').where({ cliente_id: clienteId }).del();
      await db('cliente_projetos').where({ cliente_id: clienteId }).del();
    }

    if (contractIds.length > 0) {
      await db('contratos').whereIn('id', contractIds).del();
    }

    if (projectIds.length > 0) {
      await db('projetos').whereIn('id', projectIds).del();
    }

    if (clientIds.length > 0) {
      await db('clientes').whereIn('id', clientIds).del();
    }

    if (userIds.length > 0) {
      await db('user_business_units')
        .whereIn('user_id', [globalCompatUserId, globalExplicitUserId, restrictedUserId, limitedUserId].filter(
          (value): value is number => Number.isFinite(value)
        ))
        .del();
    }

    if (limitedRoleId) {
      await db('role_permissions').where({ role_id: limitedRoleId }).del();
      await db('roles').where({ id: limitedRoleId }).del();
    }

    if (userIds.length > 0) {
      await db('users')
        .whereIn('id', userIds)
        .del();
    }

    if (businessUnitIds.length > 0) {
      await db('business_units').whereIn('id', businessUnitIds).del();
    }

    await db.destroy();
  });

  it('should return compatibility global BU scope when the user has an active BU link but no project access rows', async () => {
    const scope = await OperationalScopeService.getUserOperationalScope(globalCompatUserId, businessUnitId);

    expect(scope.businessUnitId).toBe(businessUnitId);
    expect(scope.isGlobalBuAccess).toBe(true);
    expect(scope.accessMode).toBe('GLOBAL_BU');
    expect(scope.allowedProjectIds).toEqual([]);
    expect(scope.permissions.length).toBeGreaterThan(0);
  });

  it('should return explicit global BU scope when GLOBAL_BU access exists', async () => {
    const scope = await OperationalScopeService.getUserOperationalScope(globalExplicitUserId, businessUnitId);

    expect(scope.isGlobalBuAccess).toBe(true);
    expect(scope.accessMode).toBe('GLOBAL_BU');
    expect(scope.allowedProjectIds).toEqual([]);
  });

  it('should return restricted project scope when only project-restricted access exists', async () => {
    const scope = await OperationalScopeService.getUserOperationalScope(restrictedUserId, businessUnitId);

    expect(scope.isGlobalBuAccess).toBe(false);
    expect(scope.accessMode).toBe('PROJECT_RESTRICTED');
    expect(scope.allowedProjectIds).toEqual([projetoId]);
  });

  it('should reject operational scope when the user has no active BU assignment', async () => {
    await expect(
      OperationalScopeService.getUserOperationalScope(noAssignmentUserId, businessUnitId)
    ).rejects.toMatchObject<Partial<OperationalScopeError>>({
      code: 'BUSINESS_UNIT_SCOPE_NOT_AUTHORIZED',
      status: 403
    });
  });

  it('should apply business unit and soft delete scopes safely', async () => {
    const results = await applyBusinessUnitScope(db('clientes').select('id'), businessUnitId);

    const ids = results.map((row) => Number(row.id));
    expect(ids).toContain(clienteId);
    expect(ids).not.toContain(deletedClienteId);
    expect(ids).not.toContain(foreignClienteId);
  });

  it('should not filter project scope when the user has global BU access', async () => {
    const scope = await OperationalScopeService.getUserOperationalScope(globalExplicitUserId, businessUnitId);

    const contratos = await applyProjectScope(
      applyBusinessUnitScope(db('contratos').select('id', 'projeto_id'), businessUnitId),
      scope
    );

    expect(contratos).toHaveLength(2);
  });

  it('should filter project scope when the user has project-restricted access', async () => {
    const scope = await OperationalScopeService.getUserOperationalScope(restrictedUserId, businessUnitId);

    const contratos = await applyProjectScope(
      applyBusinessUnitScope(db('contratos').select('id', 'projeto_id'), businessUnitId),
      scope
    );

    expect(contratos).toHaveLength(1);
    expect(Number(contratos[0].projeto_id)).toBe(projetoId);
  });

  it('should return an empty result safely when a restricted user has no allowed projects', async () => {
    const scope = await OperationalScopeService.getUserOperationalScope(restrictedUserId, businessUnitId);

    const contratos = await applyProjectScope(
      applyBusinessUnitScope(db('contratos').select('id', 'projeto_id'), businessUnitId),
      {
        ...scope,
        allowedProjectIds: []
      }
    );

    expect(contratos).toHaveLength(0);
  });

  it('should validate active BU before allowing operational routes', async () => {
    const req: any = {
      user: { id: globalCompatUserId, login: `global_compat_${suffix}` },
      headers: { 'x-business-unit-id': String(businessUnitId) },
      ip: '127.0.0.1',
      originalUrl: '/api/clientes',
      method: 'GET',
      get: (_name: string) => 'jest'
    };
    const res = mockRes();
    const next = jest.fn();

    await requireActiveBusinessUnit(req, res, next);

    expect(next).toHaveBeenCalledTimes(1);
    expect(req.activeBusinessUnitId).toBe(businessUnitId);
    expect(req.operationalScope?.businessUnitId).toBe(businessUnitId);
  });

  it('should allow authorized operational permissions and deny unauthorized ones', async () => {
    const allowReq: any = {
      user: { id: limitedUserId, login: `limited_${suffix}` },
      headers: { 'x-business-unit-id': String(businessUnitId) },
      ip: '127.0.0.1',
      originalUrl: '/api/clientes',
      method: 'GET',
      get: (_name: string) => 'jest'
    };
    const allowRes = mockRes();
    const allowNext = jest.fn();

    await requireOperationalPermission('clientes', 'read')(allowReq, allowRes, allowNext);
    expect(allowNext).toHaveBeenCalledTimes(1);

    const denyReq: any = {
      user: { id: limitedUserId, login: `limited_${suffix}` },
      headers: { 'x-business-unit-id': String(businessUnitId) },
      ip: '127.0.0.1',
      originalUrl: '/api/clientes',
      method: 'POST',
      get: (_name: string) => 'jest'
    };
    const denyRes = mockRes();
    const denyNext = jest.fn();

    await requireOperationalPermission('clientes', 'create')(denyReq, denyRes, denyNext);
    expect(denyNext).not.toHaveBeenCalled();
    expect(denyRes.statusCode).toBe(403);
    expect(denyRes.payload.message).toBe('Você não possui permissão para executar esta ação neste módulo.');
  });

  it('should deny nonexistent modules and requests without active BU', async () => {
    const missingModuleReq: any = {
      user: { id: limitedUserId, login: `limited_${suffix}` },
      headers: { 'x-business-unit-id': String(businessUnitId) },
      ip: '127.0.0.1',
      originalUrl: '/api/modulo-inexistente',
      method: 'GET',
      get: (_name: string) => 'jest'
    };
    const missingModuleRes = mockRes();

    await requireOperationalPermission('modulo_inexistente_scope', 'read')(
      missingModuleReq,
      missingModuleRes,
      jest.fn()
    );
    expect(missingModuleRes.statusCode).toBe(403);

    const missingBuReq: any = {
      user: { id: limitedUserId, login: `limited_${suffix}` },
      headers: {},
      ip: '127.0.0.1',
      originalUrl: '/api/clientes',
      method: 'GET',
      get: (_name: string) => 'jest'
    };
    const missingBuRes = mockRes();

    await requireOperationalPermission('clientes', 'read')(missingBuReq, missingBuRes, jest.fn());
    expect(missingBuRes.statusCode).toBe(400);
    expect(missingBuRes.payload.message).toBe('Business Unit ativa não informada no cabeçalho x-business-unit-id.');
  });

  it('should validate entity consistency across BU, project, contract, links and assets', async () => {
    await expect(
      OperationalValidationService.validateBusinessUnitActive(businessUnitId)
    ).resolves.toBeDefined();

    await expect(
      OperationalValidationService.validateClienteBelongsToBu(clienteId, businessUnitId)
    ).resolves.toBeDefined();

    await expect(
      OperationalValidationService.validateProjetoBelongsToBu(projetoId, businessUnitId)
    ).resolves.toBeDefined();

    await expect(
      OperationalValidationService.validateContratoBelongsToBu(contratoId, businessUnitId)
    ).resolves.toBeDefined();

    await expect(
      OperationalValidationService.validateContratoBelongsToProjeto(contratoId, projetoId, businessUnitId)
    ).resolves.toBeDefined();

    await expect(
      OperationalValidationService.validateClienteProjetoLink(clienteId, projetoId, businessUnitId)
    ).resolves.toBeDefined();

    await expect(
      OperationalValidationService.validateClienteContratoLink(clienteId, contratoId, businessUnitId)
    ).resolves.toBeDefined();

    await expect(
      OperationalValidationService.validateAtivoBelongsToBu(ativoId, businessUnitId)
    ).resolves.toBeDefined();

    await expect(
      OperationalValidationService.validateClienteBelongsToBu(clienteId, secondaryBusinessUnitId)
    ).rejects.toMatchObject({ code: 'CLIENTE_NOT_IN_BUSINESS_UNIT' });

    await expect(
      OperationalValidationService.validateContratoBelongsToProjeto(contratoId, projeto2Id, businessUnitId)
    ).rejects.toMatchObject({ code: 'CONTRATO_NOT_IN_PROJECT' });

    await expect(
      OperationalValidationService.validateClienteProjetoLink(clienteId, projeto2Id, businessUnitId)
    ).rejects.toMatchObject({ code: 'CLIENTE_PROJETO_LINK_NOT_FOUND' });

    await expect(
      OperationalValidationService.validateNoActiveCycleForAtivo(ativoId)
    ).rejects.toMatchObject({ code: 'ATIVO_HAS_ACTIVE_CYCLE', status: 409 });
  });
});
