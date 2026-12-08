/**
 * Correções no Node apontadas na etapa 8a da migração para .NET (administração de
 * acesso: usuários, perfis, acesso por BU/projeto, BUs e auditoria — itens 42 a 61
 * de backend-dotnet/docs/portabilidade.md, exceto 50 e 52). Sem banco: o knex é
 * uma cadeia simulada que registra as chamadas e responde por tabela/operação.
 */

type Op = 'first' | 'update' | 'insert' | 'del' | 'list';
interface MockCall { table: string; op: Op; payload?: unknown; calls: unknown[][] }

const mockCalls: MockCall[] = [];
let mockHandler: (table: string, op: Op, chain: any, payload?: unknown) => unknown = () => undefined;

jest.mock('../config/db', () => {
  const make = (table: string) => {
    const chain: any = { table, calls: [] as unknown[][] };
    const chainable = ['where', 'andWhere', 'andWhereNot', 'whereNot', 'whereNull', 'orWhere', 'orderBy', 'select', 'limit', 'offset', 'join', 'leftJoin', 'count', 'clone'];
    for (const name of chainable) {
      chain[name] = (...args: unknown[]) => { chain.calls.push([name, ...args]); return chain; };
    }
    const run = (op: Op, payload?: unknown) => {
      mockCalls.push({ table, op, payload, calls: chain.calls });
      try {
        return Promise.resolve(mockHandler(table, op, chain, payload));
      } catch (err) {
        return Promise.reject(err);
      }
    };
    chain.first = (...args: unknown[]) => { chain.calls.push(['first', ...args]); return run('first'); };
    chain.update = (payload: unknown) => run('update', payload);
    chain.insert = (payload: unknown) => run('insert', payload);
    chain.del = () => run('del');
    chain.then = (resolve: any, reject: any) => run('list').then(resolve, reject);
    return chain;
  };
  const db: any = (table: string) => make(table);
  db.transaction = jest.fn(async (cb: (trx: unknown) => unknown) => cb(db));
  db.raw = (sql: string, bindings?: unknown[]) => ({ sql, bindings });
  return db;
});

jest.mock('../config/env', () => ({ env: { jwt: { secret: 'teste', refreshSecret: 'teste-refresh', expiresIn: '15m', refreshExpiresIn: '7d' } } }));

import {
  assertStatusChangeAllowed,
  duplicateEntryError,
  identityConflictError,
  isMasterLogin,
  MESSAGES,
  normalizeAuthType,
  normalizeBuAccessConfigs,
  normalizeUserStatus,
  parseStrictId,
  pickProfileFields,
  projectAccessRows,
  resolvePagination,
  roleNameConflictError,
  USER_LIST_PAGINATION,
  USER_UNIQUE_INDEXES,
  AUDIT_LIST_PAGINATION,
} from '../services/UserAdminRules';
import { UserService } from '../services/UserService';
import { UserAccessService } from '../services/UserAccessService';
import { AuditService } from '../services/AuditService';
import { checkPasswordPolicy, STRONG_PASSWORD_POLICY } from '../services/PasswordChangeService';
import { UserController } from '../api/controllers/UserController';
import { RoleController } from '../api/controllers/RoleController';
import { BuController, PUBLIC_BU_LIST_ERROR } from '../api/controllers/BuController';
import { AuditController } from '../api/controllers/AuditController';
import db from '../config/db';

// ─── Utilitários do teste ────────────────────────────────────────────────────

type Handler = unknown | ((chain: any, payload?: unknown) => unknown);
type Spec = Partial<Record<string, Partial<Record<Op, Handler>>>>;

const DEFAULTS: Record<Op, unknown> = { first: undefined, update: 1, insert: [101], del: 0, list: [] };

function setDb(spec: Spec): void {
  mockHandler = (table, op, chain, payload) => {
    const entry = spec[table]?.[op];
    if (entry === undefined) return DEFAULTS[op];
    return typeof entry === 'function' ? (entry as (c: any, p?: unknown) => unknown)(chain, payload) : entry;
  };
}

const writes = (table: string, op?: Op) => mockCalls.filter((c) => c.table === table && (op ? c.op === op : c.op !== 'first' && c.op !== 'list'));
const auditRows = () => writes('audit_logs', 'insert').map((c) => c.payload as Record<string, any>);

/** Consulta pelo id (getActiveUserById) × conferência de e-mail/login (where(campo, valor)). */
const isIdLookup = (chain: any) => chain.calls.some((c: unknown[]) => c[0] === 'where' && c[1] && typeof c[1] === 'object' && 'id' in (c[1] as object));
const whereField = (chain: any): string | null => {
  const call = chain.calls.find((c: unknown[]) => c[0] === 'where' && typeof c[1] === 'string');
  return call ? (call[1] as string) : null;
};

function mockRes() {
  const res: any = { statusCode: 200, body: undefined, locals: {} };
  res.status = (code: number) => { res.statusCode = code; return res; };
  res.json = (body: unknown) => { res.body = body; return res; };
  return res;
}

function mockReq(extra: Record<string, unknown> = {}): any {
  return { params: {}, query: {}, body: {}, ip: '10.0.0.1', get: () => 'jest', user: { id: 1, login: 'admin' }, ...extra };
}

const localUser = (extra: Record<string, unknown> = {}) => ({
  id: 7, name: 'Ana Souza', email: 'ana@empresa.com', login: 'ana.souza', auth_type: 'local', status: 'ATIVO',
  department: 'TI', position: 'Analista', deleted_at: null, ...extra,
});
const masterUser = (extra: Record<string, unknown> = {}) => localUser({ id: 2, name: 'Master', email: 'master@empresa.com', login: 'master', ...extra });

beforeEach(() => {
  mockCalls.length = 0;
  setDb({});
  (db as any).transaction.mockClear();
});

// ─── Item 42: PATCH de usuário ───────────────────────────────────────────────

describe('item 42 — PATCH /users/:id repassa só as chaves presentes', () => {
  it('pickProfileFields: só os campos do perfil que vieram no corpo', () => {
    expect(pickProfileFields({ department: 'TI', position: null, extra: 1 })).toEqual({ department: 'TI', position: null });
    expect(pickProfileFields({})).toEqual({});
    expect(pickProfileFields(null)).toEqual({});
    expect(pickProfileFields(['name'])).toEqual({});
  });

  it('conta AD grava departamento e cargo (antes sempre 400 e o ramo AD nem gravava)', async () => {
    setDb({ users: { first: localUser({ auth_type: 'ad' }) } });
    await UserService.updateProfile(7, { department: ' Engenharia ', position: 'Gerente' }, 1);
    const update = writes('users', 'update')[0];
    expect(update.payload).toEqual({ department: 'Engenharia', position: 'Gerente' });
    expect(auditRows()).toHaveLength(1);
  });

  it('conta AD continua sem poder mudar nome, e-mail e login (400 no campo)', async () => {
    setDb({ users: { first: localUser({ auth_type: 'ad' }) } });
    await expect(UserService.updateProfile(7, { name: 'Outro', department: 'TI' }, 1)).rejects.toMatchObject({
      status: 400,
      message: MESSAGES.adImmutable,
      details: [{ field: 'name', message: MESSAGES.adImmutable }],
    });
    expect(writes('users', 'update')).toHaveLength(0);
  });

  it('conta local: só o departamento enviado não exige nome nem apaga o cargo', async () => {
    setDb({ users: { first: localUser() } });
    await UserService.updateProfile(7, { department: 'Suporte' }, 1);
    expect(writes('users', 'update')[0].payload).toEqual({ department: 'Suporte' });
  });

  it('controller: corpo { department } chega ao service sem as outras chaves', async () => {
    setDb({ users: { first: localUser() } });
    const res = mockRes();
    await UserController.updateProfile(mockReq({ params: { id: '7' }, body: { department: 'Compras' } }), res);
    expect(res.statusCode).toBe(200);
    expect(writes('users', 'update')[0].payload).toEqual({ department: 'Compras' });
  });
});

// ─── Item 43: accessMode ─────────────────────────────────────────────────────

describe('item 43 — accessMode precisa ser GLOBAL_BU ou PROJECT_RESTRICTED', () => {
  it('valor fora da lista, nulo ou ausente → 400 no campo accessMode', () => {
    for (const accessMode of ['project_restricted', null, undefined, 'TODOS', 1]) {
      expect(() => normalizeBuAccessConfigs([{ businessUnitId: 1, roleId: 2, accessMode, projectIds: [3] }], { requireAccessMode: true }))
        .toThrow(expect.objectContaining({ status: 400, message: MESSAGES.accessModeInvalid, details: [{ field: 'accessMode', message: MESSAGES.accessModeInvalid }] }));
    }
  });

  it('valores válidos são normalizados (ids numéricos; projetos só no restrito, sem repetição)', () => {
    expect(normalizeBuAccessConfigs([
      { businessUnitId: '1', roleId: 2, accessMode: 'GLOBAL_BU', projectIds: [9] },
      { businessUnitId: 3, roleId: '4', accessMode: 'PROJECT_RESTRICTED', projectIds: [5, 5, '6'] },
    ], { requireAccessMode: true })).toEqual([
      { businessUnitId: 1, roleId: 2, accessMode: 'GLOBAL_BU', projectIds: [] },
      { businessUnitId: 3, roleId: 4, accessMode: 'PROJECT_RESTRICTED', projectIds: [5, 6] },
    ]);
  });

  it('PUT de acesso com accessMode inválido não grava nada', async () => {
    setDb({ users: { first: localUser() } });
    await expect(UserAccessService.updateAccess(7, [{ businessUnitId: 1, roleId: 2, accessMode: 'project_restricted', projectIds: [3] }], 1))
      .rejects.toMatchObject({ status: 400, details: [{ field: 'accessMode', message: MESSAGES.accessModeInvalid }] });
    expect(mockCalls.filter((c) => c.op !== 'first')).toHaveLength(0);
  });

  it('linhas de user_project_access por modo (null = nenhuma)', () => {
    expect(projectAccessRows(7, [
      { businessUnitId: 1, roleId: 2, accessMode: 'GLOBAL_BU', projectIds: [] },
      { businessUnitId: 3, roleId: 2, accessMode: 'PROJECT_RESTRICTED', projectIds: [10, 11] },
      { businessUnitId: 4, roleId: 2, accessMode: null, projectIds: [] },
    ])).toEqual([
      { user_id: 7, business_unit_id: 1, projeto_id: null, access_type: 'GLOBAL_BU', ativo: true },
      { user_id: 7, business_unit_id: 3, projeto_id: 10, access_type: 'PROJECT_RESTRICTED', ativo: true },
      { user_id: 7, business_unit_id: 3, projeto_id: 11, access_type: 'PROJECT_RESTRICTED', ativo: true },
    ]);
  });
});

// ─── Item 44: cadastro numa transação ────────────────────────────────────────

const ADMIN_PASSWORD = 'Provisoria@2026';

const createInput = (extra: Record<string, unknown> = {}) => ({
  name: 'Bruno Lima', email: 'bruno@empresa.com', login: 'bruno.lima', auth_type: 'local', password: ADMIN_PASSWORD,
  position: null, department: null, businessUnits: [{ business_unit_id: 1, role_id: 2 }], ...extra,
});

describe('item 44 — cadastro pelo administrador numa transação', () => {
  it('BU inexistente: recusa antes de gravar (antes o usuário ficava gravado)', async () => {
    setDb({ business_units: { first: undefined }, roles: { first: { id: 2 } } });
    await expect(UserService.createUser(createInput({ businessUnits: [{ business_unit_id: 99, role_id: 2 }] }), 1))
      .rejects.toMatchObject({ status: 400, message: 'Business Unit 99 não encontrada ou inativa.' });
    expect(writes('users', 'insert')).toHaveLength(0);
  });

  it('BU repetida ou id inválido: 400 sem gravar', async () => {
    await expect(UserService.createUser(createInput({ businessUnits: [{ business_unit_id: 1, role_id: 2 }, { business_unit_id: '1', role_id: 3 }] }), 1))
      .rejects.toMatchObject({ status: 400, message: MESSAGES.duplicateBusinessUnits });
    await expect(UserService.createUser(createInput({ businessUnits: [{ business_unit_id: 'abc', role_id: 2 }] }), 1))
      .rejects.toMatchObject({ status: 400, message: MESSAGES.businessUnitInvalid });
    expect(writes('users', 'insert')).toHaveLength(0);
  });

  it('grava usuário, senha provisória, vínculos e acesso por projeto na mesma transação', async () => {
    setDb({
      business_units: { first: { id: 1, name: 'BU Sul' } },
      roles: { first: { id: 2 } },
      projetos: { first: { id: 10, business_unit_id: 1 } },
      users: { insert: [55] },
    });
    const result = await UserService.createUser(createInput({
      businessUnits: [{ business_unit_id: 1, role_id: 2, accessMode: 'PROJECT_RESTRICTED', projectIds: [10] }],
    }), 1);
    expect(result).toEqual({ userId: 55, mustChangePassword: true });
    expect((db as any).transaction).toHaveBeenCalledTimes(1);
    expect(writes('user_business_units', 'insert')[0].payload).toEqual([{ user_id: 55, business_unit_id: 1, role_id: 2 }]);
    expect(writes('user_project_access', 'insert')[0].payload).toEqual([
      { user_id: 55, business_unit_id: 1, projeto_id: 10, access_type: 'PROJECT_RESTRICTED', ativo: true },
    ]);
    // Sem modo de acesso informado (o que a tela envia): nenhuma linha de projeto (vale o GLOBAL_BU).
    mockCalls.length = 0;
    await UserService.createUser(createInput({ email: 'c@empresa.com', login: 'c' }), 1);
    expect(writes('user_project_access', 'insert')).toHaveLength(0);
  });

  it('falha ao gravar o vínculo propaga o erro e não registra a trilha de criação', async () => {
    const boom = Object.assign(new Error('FK'), { code: 'ER_NO_REFERENCED_ROW_2' });
    setDb({
      business_units: { first: { id: 1, name: 'BU Sul' } },
      roles: { first: { id: 2 } },
      users: { insert: [56] },
      user_business_units: { insert: () => { throw boom; } },
    });
    await expect(UserService.createUser(createInput({ auth_type: 'ad', password: undefined }), 1)).rejects.toBe(boom);
    expect(auditRows()).toHaveLength(0);
  });
});

// ─── Itens 45–46: conflito com registro excluído ─────────────────────────────

describe('itens 45–46 — e-mail/login/nome de registro excluído', () => {
  it('ativo → 400 no campo; excluído → 409 no campo', () => {
    expect(identityConflictError('email', undefined)).toBeNull();
    expect(identityConflictError('email', { deleted_at: null })).toMatchObject({ status: 400, message: MESSAGES.emailInUse, details: [{ field: 'email' }] });
    expect(identityConflictError('login', { deleted_at: new Date() })).toMatchObject({ status: 409, code: 'CONFLICT', message: MESSAGES.loginDeleted, details: [{ field: 'login' }] });
    expect(roleNameConflictError({ deleted_at: '2026-01-01' })).toMatchObject({ status: 409, details: [{ field: 'name', message: MESSAGES.roleNameDeleted }] });
    expect(roleNameConflictError({ deleted_at: null })).toMatchObject({ status: 400, details: [{ field: 'name', message: MESSAGES.roleNameInUse }] });
  });

  it('PATCH com e-mail de usuário excluído → 409 no campo email', async () => {
    setDb({ users: { first: (chain: any) => (isIdLookup(chain) ? localUser() : { id: 3, deleted_at: new Date() }) } });
    await expect(UserService.updateProfile(7, { email: 'velho@empresa.com' }, 1))
      .rejects.toMatchObject({ status: 409, details: [{ field: 'email', message: MESSAGES.emailDeleted }] });
  });

  it('cadastro com login de usuário excluído → 409 no campo login', async () => {
    setDb({ users: { first: (chain: any) => (whereField(chain) === 'login' ? { id: 3, deleted_at: new Date() } : undefined) } });
    await expect(UserService.createUser(createInput(), 1))
      .rejects.toMatchObject({ status: 409, details: [{ field: 'login', message: MESSAGES.loginDeleted }] });
  });

  it('perfil com nome de perfil excluído → 409 no campo name (antes 400 "Erro ao criar perfil.")', async () => {
    setDb({ roles: { first: { id: 9, deleted_at: new Date() } } });
    const res = mockRes();
    await RoleController.create(mockReq({ body: { name: 'Auditor' } }), res);
    expect(res.statusCode).toBe(409);
    expect(res.body.error.details).toEqual([{ field: 'name', message: MESSAGES.roleNameDeleted }]);
    expect(writes('roles', 'insert')).toHaveLength(0);
  });

  it('corrida com o índice único (ER_DUP_ENTRY) → 409 no campo do índice', () => {
    const dup = { code: 'ER_DUP_ENTRY', errno: 1062, sqlMessage: "Duplicate entry 'x' for key 'users.users_login_unique'" };
    expect(duplicateEntryError(dup, USER_UNIQUE_INDEXES)).toMatchObject({ status: 409, details: [{ field: 'login', message: MESSAGES.loginInUse }] });
    expect(duplicateEntryError(new Error('outro'), USER_UNIQUE_INDEXES)).toBeNull();
  });
});

// ─── Item 47: ids estritos ───────────────────────────────────────────────────

describe('item 47 — ids de rota estritos', () => {
  it('parseStrictId: só inteiro positivo', () => {
    expect(parseStrictId('5')).toBe(5);
    expect(parseStrictId(12)).toBe(12);
    for (const value of ['5abc', '0', '-1', '1.5', '', ' 5', 1.5, 0, null, undefined, ['5'], '99999999999999999999']) {
      expect(parseStrictId(value)).toBeNull();
    }
  });

  it('PUT /roles/5abc/permissions → 404 NOT_FOUND e nada apagado', async () => {
    const res = mockRes();
    await RoleController.updatePermissions(mockReq({ params: { id: '5abc' }, body: [] }), res);
    expect(res.statusCode).toBe(404);
    expect(res.body.error.code).toBe('NOT_FOUND');
    expect(writes('role_permissions')).toHaveLength(0);
  });

  it('matriz de perfil inexistente ou excluído → 404', async () => {
    setDb({ roles: { first: undefined } });
    const res = mockRes();
    await RoleController.updatePermissions(mockReq({ params: { id: '5' }, body: [] }), res);
    expect(res.statusCode).toBe(404);
    expect(res.body.message).toBe(MESSAGES.roleNotFound);
    expect(writes('role_permissions')).toHaveLength(0);
  });

  it('usuários: /users/5abc → 400 "ID inválido."; /v1/admin/users/abc/access → 404', async () => {
    const res = mockRes();
    await UserController.getById(mockReq({ params: { id: '5abc' } }), res);
    expect(res.statusCode).toBe(400);
    expect(res.body.message).toBe(MESSAGES.invalidId);

    const resAccess = mockRes();
    await UserController.getAccess(mockReq({ params: { userId: 'abc' } }), resAccess);
    expect(resAccess.statusCode).toBe(404);
    expect(resAccess.body.error.code).toBe('NOT_FOUND');
    expect(mockCalls).toHaveLength(0);
  });
});

// ─── Itens 48–49: matriz e paginação ─────────────────────────────────────────

describe('itens 48–49 — matriz de permissões e paginação', () => {
  it('sem role_id: catálogo sem junção (um módulo por linha, marcações falsas)', async () => {
    setDb({ 'permissions as p': { list: [{ id: 1, module_name: 'usuarios', description: null }] } });
    const res = mockRes();
    await RoleController.listPermissions(mockReq(), res);
    expect(res.statusCode).toBe(200);
    expect(mockCalls[0].calls.some((c) => c[0] === 'leftJoin')).toBe(false);
    expect(res.body.data[0]).toMatchObject({ module_name: 'usuarios', can_read: false, can_update: false });
  });

  it('com role_id: junta só o perfil; role_id inválido → 400 no campo', async () => {
    const res = mockRes();
    await RoleController.listPermissions(mockReq({ query: { role_id: '3' } }), res);
    expect(mockCalls[0].calls.some((c) => c[0] === 'leftJoin')).toBe(true);

    const resBad = mockRes();
    await RoleController.listPermissions(mockReq({ query: { role_id: '3abc' } }), resBad);
    expect(resBad.statusCode).toBe(400);
    expect(resBad.body.error.details).toEqual([{ field: 'role_id', message: MESSAGES.roleInvalid }]);
  });

  it('resolvePagination: inválido vira o padrão; limite com teto de 100', () => {
    expect(resolvePagination('0', 'abc', AUDIT_LIST_PAGINATION)).toEqual({ page: 1, limit: 20, offset: 0 });
    expect(resolvePagination('3', '1000000', USER_LIST_PAGINATION)).toEqual({ page: 3, limit: 100, offset: 200 });
    expect(resolvePagination(undefined, '0', USER_LIST_PAGINATION)).toEqual({ page: 1, limit: 10, offset: 0 });
    expect(resolvePagination(-2, 15, AUDIT_LIST_PAGINATION)).toEqual({ page: 1, limit: 15, offset: 0 });
  });

  it('trilha: page=0 não chega ao Knex como offset negativo; ordem estável', async () => {
    setDb({ audit_logs: { first: { count: 0 }, list: [] } });
    const res = mockRes();
    await AuditController.list(mockReq({ query: { page: '0', limit: '1000000' } }), res);
    expect(res.statusCode).toBe(200);
    expect(res.body.data).toMatchObject({ page: 1, limit: 100, total: 0 });
    const calls = mockCalls[mockCalls.length - 1].calls;
    expect(calls).toContainEqual(['offset', 0]);
    expect(calls).toContainEqual(['limit', 100]);
    expect(calls).toContainEqual(['orderBy', 'id', 'desc']);
  });

  it('lista de usuários ordenada pelo id e com teto', async () => {
    setDb({ users: { first: { count: 1 }, list: [] } });
    const result = await UserService.listUsers({ page: 1, limit: 5000 });
    expect(result).toMatchObject({ page: 1, limit: 100 });
    expect(mockCalls[mockCalls.length - 1].calls).toContainEqual(['orderBy', 'id', 'asc']);
  });
});

// ─── Item 51: conta master e auto-proteção ───────────────────────────────────

describe('item 51 — situação e vínculo da conta master e da própria conta', () => {
  it('assertStatusChangeAllowed', () => {
    expect(() => assertStatusChangeAllowed(masterUser(), 1, 'BLOQUEADO')).toThrow(expect.objectContaining({ status: 400, message: MESSAGES.masterStatus }));
    expect(() => assertStatusChangeAllowed(localUser({ id: 1 }), 1, 'INATIVO')).toThrow(expect.objectContaining({ status: 400, message: MESSAGES.selfStatus }));
    expect(() => assertStatusChangeAllowed(masterUser(), 1, 'ATIVO')).not.toThrow(); // mesma situação: nada muda
    // master bloqueado antes da proteção pode voltar a ATIVO; inativar continua proibido
    expect(() => assertStatusChangeAllowed(masterUser({ status: 'BLOQUEADO' }), 1, 'ATIVO')).not.toThrow();
    expect(() => assertStatusChangeAllowed(masterUser({ status: 'BLOQUEADO' }), 1, 'INATIVO')).toThrow(expect.objectContaining({ message: MESSAGES.masterStatus }));
    expect(() => assertStatusChangeAllowed(localUser(), 1, 'BLOQUEADO')).not.toThrow();
  });

  it('ninguém bloqueia a conta master', async () => {
    setDb({ users: { first: masterUser() } });
    await expect(UserService.updateStatus(2, 'BLOQUEADO', 1)).rejects.toMatchObject({ status: 400, details: [{ field: 'status', message: MESSAGES.masterStatus }] });
    expect(writes('users', 'update')).toHaveLength(0);
    expect(writes('refresh_tokens')).toHaveLength(0);
  });

  it('ninguém inativa a si mesmo', async () => {
    setDb({ users: { first: localUser({ id: 1 }) } });
    await expect(UserService.updateStatus(1, 'INATIVO', 1)).rejects.toMatchObject({ status: 400, message: MESSAGES.selfStatus });
    expect(writes('users', 'update')).toHaveLength(0);
  });

  it('vincular BU não devolve a conta master a PENDENTE nem encerra as sessões', async () => {
    setDb({ users: { first: masterUser() }, business_units: { first: { id: 1 } }, roles: { first: { id: 2 } }, user_business_units: { first: undefined, insert: [77] } });
    await UserService.assignBusinessUnits(2, 1, 2, 1);
    expect(writes('user_business_units', 'insert')).toHaveLength(1);
    expect(writes('users', 'update')).toHaveLength(0);
    expect(writes('refresh_tokens')).toHaveLength(0);
  });

  it('vincular BU à própria conta (que voltaria a PENDENTE) é recusado', async () => {
    setDb({ users: { first: localUser({ id: 1 }) } });
    await expect(UserService.assignBusinessUnits(1, 1, 2, 1)).rejects.toMatchObject({ status: 400, message: MESSAGES.selfAssignment });
    expect(mockCalls.filter((c) => c.op !== 'first')).toHaveLength(0);
  });

  it('outra conta continua voltando a PENDENTE', async () => {
    setDb({ users: { first: localUser() }, business_units: { first: { id: 1 } }, roles: { first: { id: 2 } }, user_business_units: { first: undefined, insert: [78] } });
    await UserService.assignBusinessUnits(7, 1, 2, 1);
    expect(writes('users', 'update')[0].payload).toEqual({ status: 'PENDENTE' });
    expect(writes('refresh_tokens', 'del')).toHaveLength(1);
  });
});

// ─── Item 53: login master ───────────────────────────────────────────────────

describe('item 53 — login master imutável e reservado', () => {
  it('isMasterLogin sem diferenciar maiúsculas', () => {
    expect(isMasterLogin('master')).toBe(true);
    expect(isMasterLogin(' MASTER ')).toBe(true);
    expect(isMasterLogin('master2')).toBe(false);
    expect(isMasterLogin(null)).toBe(false);
  });

  it('o login da conta master não muda (mas nome e o mesmo login passam)', async () => {
    setDb({ users: { first: (chain: any) => (isIdLookup(chain) ? masterUser() : undefined) } });
    await expect(UserService.updateProfile(2, { login: 'root' }, 1)).rejects.toMatchObject({ status: 400, details: [{ field: 'login', message: MESSAGES.masterLoginImmutable }] });
    await expect(UserService.updateProfile(2, { login: 'Master' }, 1)).rejects.toMatchObject({ status: 400 });
    await UserService.updateProfile(2, { name: 'Administrador Master', login: 'master' }, 1);
    expect(writes('users', 'update')[0].payload).toEqual({ name: 'Administrador Master', login: 'master' });
  });

  it('nenhuma outra conta recebe o login master (PATCH e cadastro)', async () => {
    setDb({ users: { first: (chain: any) => (isIdLookup(chain) ? localUser() : undefined) } });
    await expect(UserService.updateProfile(7, { login: 'MASTER' }, 1)).rejects.toMatchObject({ status: 400, details: [{ field: 'login', message: MESSAGES.masterLoginReserved }] });
    await expect(UserService.createUser(createInput({ login: ' Master ' }), 1)).rejects.toMatchObject({ status: 400, details: [{ field: 'login', message: MESSAGES.masterLoginReserved }] });
    expect(writes('users')).toHaveLength(0);
  });
});

// ─── Item 54: máscara na trilha ──────────────────────────────────────────────

describe('item 54 — trilha gravada com a máscara de dados sensíveis', () => {
  it('PATCH de perfil: e-mails mascarados na linha de audit_logs', async () => {
    setDb({ users: { first: (chain: any) => (isIdLookup(chain) ? localUser() : undefined) } });
    await UserService.updateProfile(7, { email: 'novo.email@empresa.com' }, 1, '::ffff:10.1.1.1', 'jest');
    const [row] = auditRows();
    expect(row).toMatchObject({ action: 'edicao_usuario_manual', ip_address: '10.1.1.1', user_agent: 'jest' });
    expect(row.old_values).not.toContain('ana@empresa.com');
    expect(row.new_values).not.toContain('novo.email@empresa.com');
    expect(JSON.parse(row.new_values).email).toBe('no***@e***.com');
  });

  it('exclusão de usuário: trilha mascarada e acesso por projeto removido (item 58)', async () => {
    setDb({ users: { first: localUser() } });
    await UserService.softDelete(7, 1);
    const access = writes('user_project_access', 'update');
    expect(access).toHaveLength(1);
    expect(access[0].payload).toMatchObject({ ativo: false });
    expect((access[0].payload as any).deleted_at).toBeInstanceOf(Date);
    const [row] = auditRows();
    expect(row.action).toBe('exclusao_usuario');
    expect(row.old_values).not.toContain('ana@empresa.com');
  });

  it('buildRow aplica a mesma máscara do log()', () => {
    const row = AuditService.buildRow({ action: 'x', entity: 'users', result: 'SUCCESS', newValues: { email: 'ana@empresa.com', password: 'segredo' } });
    expect(JSON.parse(row.new_values as string)).toEqual({ email: 'an***@e***.com', password: '***MASKED***' });
  });
});

// ─── Item 55: senha do cadastro ──────────────────────────────────────────────

describe('item 55 — senha do cadastro segue a política da troca de senha', () => {
  it('ENFORCE_STRONG_PASSWORD = "TRUE" exige a forte (antes só "true" exato ligava)', async () => {
    setDb({ system_configs: { first: { config_key: 'ENFORCE_STRONG_PASSWORD', config_value: 'TRUE' } } });
    await expect(UserService.createUser(createInput({ password: 'abcdefgh' }), 1)).rejects.toMatchObject({
      status: 400,
      details: [{ field: 'password', message: 'A senha precisa ter uma letra maiúscula, um número e um caractere especial (ex.: ! @ # $ %).' }],
    });
    expect(writes('users', 'insert')).toHaveLength(0);
  });

  it('política básica ("false"): letra e número; acima de 64 caracteres recusa', async () => {
    setDb({ system_configs: { first: { config_value: 'false' } } });
    await expect(UserService.createUser(createInput({ password: 'abcdefgh' }), 1))
      .rejects.toMatchObject({ details: [{ field: 'password', message: 'A senha precisa ter um número.' }] });
    await expect(UserService.createUser(createInput({ password: `Aa1@${'x'.repeat(70)}` }), 1))
      .rejects.toMatchObject({ details: [{ field: 'password', message: 'A senha pode ter no máximo 64 caracteres.' }] });
  });

  it('checkPasswordPolicy mantém o texto da troca por padrão', () => {
    expect(checkPasswordPolicy('abc', STRONG_PASSWORD_POLICY)).toMatch(/^A nova senha precisa ter/);
    expect(checkPasswordPolicy('abc', STRONG_PASSWORD_POLICY, 'A senha')).toMatch(/^A senha precisa ter/);
  });
});

// ─── Itens 56–58: caixa do ENUM, vínculo e exclusão ──────────────────────────

describe('itens 56–58 — situação em outra caixa, vínculo conferido', () => {
  it('normalizeUserStatus / normalizeAuthType', () => {
    expect(normalizeUserStatus('bloqueado')).toBe('BLOQUEADO');
    expect(normalizeUserStatus(' Ativo ')).toBe('ATIVO');
    expect(normalizeUserStatus('suspenso')).toBeNull();
    expect(normalizeUserStatus(1)).toBeNull();
    expect(normalizeAuthType('LOCAL')).toBe('local');
    expect(normalizeAuthType('AD')).toBe('ad');
    expect(normalizeAuthType('ldap')).toBeNull();
  });

  it('"bloqueado" grava BLOQUEADO e encerra as sessões', async () => {
    setDb({ users: { first: localUser() } });
    await UserService.updateStatus(7, 'bloqueado', 1);
    expect(writes('users', 'update')[0].payload).toEqual({ status: 'BLOQUEADO' });
    expect(writes('refresh_tokens', 'del')).toHaveLength(1);
    expect(JSON.parse(auditRows()[0].new_values)).toEqual({ status: 'BLOQUEADO' });
  });

  it('situação fora da lista → 400 no campo status (antes 400 genérico do banco)', async () => {
    await expect(UserService.updateStatus(7, 'suspenso', 1)).rejects.toMatchObject({ status: 400, details: [{ field: 'status', message: MESSAGES.statusInvalid }] });
  });

  it('auth_type "LOCAL" vira "local" e exige a senha (antes gravava sem senha)', async () => {
    await expect(UserService.createUser(createInput({ auth_type: 'LOCAL', password: '' }), 1))
      .rejects.toMatchObject({ status: 400, details: [{ field: 'password' }] });
    await expect(UserService.createUser(createInput({ auth_type: 'ldap' }), 1))
      .rejects.toMatchObject({ status: 400, details: [{ field: 'auth_type', message: MESSAGES.authTypeInvalid }] });
  });

  it('vínculo com BU ou perfil inexistente/excluído → 400 no campo', async () => {
    setDb({ users: { first: localUser() }, business_units: { first: undefined } });
    await expect(UserService.assignBusinessUnits(7, 1, 2, 1)).rejects.toMatchObject({ status: 400, details: [{ field: 'business_unit_id', message: MESSAGES.businessUnitNotFound }] });
    setDb({ users: { first: localUser() }, business_units: { first: { id: 1 } }, roles: { first: undefined } });
    await expect(UserService.assignBusinessUnits(7, 1, 2, 1)).rejects.toMatchObject({ status: 400, details: [{ field: 'role_id', message: MESSAGES.roleNotFound }] });
    expect(writes('user_business_units')).toHaveLength(0);
  });

  it('controller do vínculo: "5abc" no corpo → 400 no campo (antes virava 5)', async () => {
    const res = mockRes();
    await UserController.assignBU(mockReq({ params: { id: '7' }, body: { business_unit_id: '5abc', role_id: 2 } }), res);
    expect(res.statusCode).toBe(400);
    expect(res.body.error.details).toEqual([{ field: 'business_unit_id', message: MESSAGES.businessUnitInvalid }]);
  });
});

// ─── Item 59: sem texto técnico ──────────────────────────────────────────────

describe('item 59 — erros sem texto do banco/Knex', () => {
  it('rota pública de BUs: erro do banco vira mensagem fixa', async () => {
    const spy = jest.spyOn(console, 'error').mockImplementation(() => undefined);
    try {
      setDb({ business_units: { list: () => { throw Object.assign(new Error("Table 'x.business_units' doesn't exist"), { code: 'ER_NO_SUCH_TABLE' }); } } });
      const res = mockRes();
      await BuController.listPublic(mockReq(), res);
      expect(res.statusCode).toBe(500);
      expect(res.body).toEqual({ success: false, error: PUBLIC_BU_LIST_ERROR });
    } finally {
      spy.mockRestore();
    }
  });

  it('PUT de acesso sem businessUnitId/roleId → 400 no campo (antes "Undefined binding(s)…" no 500)', async () => {
    expect(() => normalizeBuAccessConfigs([{ roleId: 2, accessMode: 'GLOBAL_BU' }], { requireAccessMode: true }))
      .toThrow(expect.objectContaining({ status: 400, details: [{ field: 'businessUnitId', message: MESSAGES.businessUnitRequired }] }));
    expect(() => normalizeBuAccessConfigs([{ businessUnitId: 1, accessMode: 'GLOBAL_BU' }], { requireAccessMode: true }))
      .toThrow(expect.objectContaining({ status: 400, details: [{ field: 'roleId', message: MESSAGES.roleRequired }] }));
    expect(() => normalizeBuAccessConfigs([null], { requireAccessMode: true }))
      .toThrow(expect.objectContaining({ status: 400, message: MESSAGES.linkInvalid }));
  });
});

// ─── Item 60: código do 404 ──────────────────────────────────────────────────

describe('item 60 — exclusão de perfil inexistente responde NOT_FOUND', () => {
  it('404 com código NOT_FOUND (antes BAD_REQUEST)', async () => {
    setDb({ roles: { first: undefined } });
    const res = mockRes();
    await RoleController.delete(mockReq({ params: { id: '8' } }), res);
    expect(res.statusCode).toBe(404);
    expect(res.body.error).toMatchObject({ code: 'NOT_FOUND', message: MESSAGES.roleNotFound });
  });
});

// ─── Item 61: rota pública de BUs ────────────────────────────────────────────

describe('item 61 — rota pública de BUs devolve só id e nome das não excluídas', () => {
  it('seleciona id e name, filtra deleted_at e mantém { success, data }', async () => {
    setDb({ business_units: { list: [{ id: 1, name: 'BU Sul' }] } });
    const res = mockRes();
    await BuController.listPublic(mockReq(), res);
    expect(res.body).toEqual({ success: true, data: [{ id: 1, name: 'BU Sul' }] });
    const calls = mockCalls[0].calls;
    expect(calls).toContainEqual(['whereNull', 'deleted_at']);
    expect(calls).toContainEqual(['select', 'id', 'name']);
  });
});
