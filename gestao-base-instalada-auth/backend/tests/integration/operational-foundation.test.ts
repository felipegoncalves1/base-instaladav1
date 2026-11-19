import path from 'path';
import db from '../../src/config/db';
import { seed as seedOperationalPermissions } from '../../src/database/seeds/20260528180000_operational_permissions_seed';

jest.setTimeout(60000);

const REQUIRED_TABLES = [
  'clientes',
  'projetos',
  'contratos',
  'cliente_projetos',
  'cliente_contratos',
  'fabricantes',
  'tecnologias',
  'tipos_ativo',
  'modelos_ativo',
  'ativos',
  'base_instalada_ciclos',
  'user_project_access'
];

const REQUIRED_MODULES = [
  'clientes',
  'projetos',
  'contratos',
  'aditivos',
  'ativos',
  'base_instalada',
  'dashboard',
  'auditoria',
  'cadastros_auxiliares',
  'fabricantes',
  'tecnologias',
  'modelos_ativo',
  'tipos_ativo',
  'business_units',
  'usuarios',
  'papeis_permissoes',
  'configuracoes',
  'apis_funcionais'
];

describe('Operational foundation migrations and seeds', () => {
  beforeAll(async () => {
    const migrationsDir = path.join(__dirname, '../../src/database/migrations');
    await db.migrate.latest({ directory: migrationsDir });
  });

  afterAll(async () => {
    await db.destroy();
  });

  it('should have all required operational tables after migrations', async () => {
    for (const tableName of REQUIRED_TABLES) {
      const exists = await db.schema.hasTable(tableName);
      expect(exists).toBe(true);
    }
  });

  it('should execute operational permissions seed in an idempotent way', async () => {
    await seedOperationalPermissions(db);
    await seedOperationalPermissions(db);

    for (const moduleName of REQUIRED_MODULES) {
      const permission = await db('permissions').where({ module_name: moduleName }).first();
      expect(permission).toBeDefined();
    }
  });

  it('should grant admin CRUD for operational modules when admin role exists', async () => {
    const adminRole = await db('roles').where({ name: 'Administrador', deleted_at: null }).first();
    expect(adminRole).toBeDefined();

    const permissions = await db('permissions').whereIn('module_name', REQUIRED_MODULES);
    expect(permissions.length).toBe(REQUIRED_MODULES.length);

    for (const permission of permissions) {
      const rolePermission = await db('role_permissions')
        .where({
          role_id: adminRole.id,
          permission_id: permission.id
        })
        .first();

      expect(rolePermission).toBeDefined();
      expect(!!rolePermission.can_create).toBe(true);
      expect(!!rolePermission.can_read).toBe(true);
      expect(!!rolePermission.can_update).toBe(true);
      expect(!!rolePermission.can_delete).toBe(true);
    }
  });
});
