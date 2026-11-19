/**
 * initial_seed.ts — SEED DESTRUTIVO DE DESENVOLVIMENTO
 *
 * ⚠️  ATENÇÃO: Este seed APAGA TODOS OS DADOS antes de inserir.
 * ⚠️  USE APENAS em banco de dados local/fresh de desenvolvimento.
 * ⚠️  NUNCA execute em produção, homologação ou banco com dados reais.
 *
 * Para ambientes persistentes use: 00_system_seed.ts
 *
 * Execute com:
 *   node_modules/.bin/knex --knexfile knexfile.ts seed:run --specific initial_seed.ts
 */
import type { Knex } from 'knex';
import bcrypt from 'bcrypt';

export async function seed(knex: Knex): Promise<void> {
  // Safety guard: refuse to run in any non-local environment.
  // This seed deletes ALL data and must NEVER run against a shared or production DB.
  const env = process.env.APP_ENV ?? process.env.NODE_ENV ?? '';
  if (env !== 'local' && env !== 'test') {
    console.warn('[initial_seed] BLOQUEADO: APP_ENV=' + env + '. Este seed só roda com APP_ENV=local ou test.');
    return;
  }

  // Deletes ALL existing entries in relationship tables first to prevent violations
  await knex('user_business_units').del();
  await knex('role_permissions').del();
  await knex('approval_tokens').del();
  await knex('approval_requests').del();
  await knex('password_reset_tokens').del();
  await knex('refresh_tokens').del();
  await knex('audit_logs').del();
  await knex('system_configs').del();
  await knex('users').del();
  await knex('business_units').del();
  await knex('permissions').del();
  await knex('roles').del();

  // 1. Seed Roles one by one to get MySQL IDs correctly
  const [adminRoleId] = await knex('roles').insert({
    name: 'Administrador',
    description: 'Acesso total de administração e segurança.'
  });
  
  const [operatorRoleId] = await knex('roles').insert({
    name: 'Operador',
    description: 'Operação comum e visualização de dados.'
  });

  const [viewerRoleId] = await knex('roles').insert({
    name: 'Visualizador',
    description: 'Acesso apenas de leitura de auditoria e relatórios.'
  });

  // 2. Seed Permissions (Modules)
  const adminModules = ['usuarios', 'papeis_permissoes', 'business_units', 'smtp', 'auditoria', 'seguranca', 'configuracoes_ldap'];
  const operationalModules = ['fabricantes', 'tecnologias', 'tipos_ativo', 'modelos_ativo', 'ativos', 'projetos', 'contratos', 'clientes'];
  const modules = [...adminModules, ...operationalModules];
  const permissionIds: { [key: string]: number } = {};

  for (const mod of modules) {
    const [id] = await knex('permissions').insert({
      module_name: mod,
      description: `Permissões de acesso ao módulo ${mod}`
    });
    permissionIds[mod] = id;
  }

  // 3. Seed Role Permissions
  const rolePerms: any[] = [];

  // Admin has ALL CRUD rights on ALL modules
  for (const mod of modules) {
    rolePerms.push({
      role_id: adminRoleId,
      permission_id: permissionIds[mod],
      can_create: true,
      can_read: true,
      can_update: true,
      can_delete: true
    });
  }

  // Operator has read/update on users, read on BUs, smtp read, and create/read/update on operational modules
  rolePerms.push(
    { role_id: operatorRoleId, permission_id: permissionIds['usuarios'], can_create: false, can_read: true, can_update: true, can_delete: false },
    { role_id: operatorRoleId, permission_id: permissionIds['business_units'], can_create: false, can_read: true, can_update: false, can_delete: false },
    { role_id: operatorRoleId, permission_id: permissionIds['auditoria'], can_create: false, can_read: true, can_update: false, can_delete: false }
  );
  for (const mod of operationalModules) {
    rolePerms.push({
      role_id: operatorRoleId,
      permission_id: permissionIds[mod],
      can_create: true,
      can_read: true,
      can_update: true,
      can_delete: false
    });
  }

  // Viewer has read only on all
  for (const mod of modules) {
    rolePerms.push({
      role_id: viewerRoleId,
      permission_id: permissionIds[mod],
      can_create: false,
      can_read: true,
      can_update: false,
      can_delete: false
    });
  }

  await knex('role_permissions').insert(rolePerms);

  // 4. Seed default Business Unit
  const [buId] = await knex('business_units').insert({
    name: 'Techub Unidade Matriz',
    code: 'TH_MATRIZ'
  });

  // 5. Seed default Administrator User (login: admin, password: admin_password_123)
  const salt = await bcrypt.genSalt(12);
  const passwordHash = await bcrypt.hash('admin_password_123', salt);

  const [userId] = await knex('users').insert({
    name: 'Administrador Techub',
    email: 'admin@tecnoset.com.br',
    login: 'admin',
    password_hash: passwordHash,
    auth_type: 'local',
    status: 'ATIVO',
    position: 'Diretor de TI',
    department: 'Tecnologia'
  });

  // Seed master user (login: master, password: master_password_123)
  const masterHash = await bcrypt.hash('master_password_123', salt);
  const [masterUserId] = await knex('users').insert({
    name: 'Master User',
    email: 'master@tecnoset.com.br',
    login: 'master',
    password_hash: masterHash,
    auth_type: 'local',
    status: 'ATIVO',
    position: 'Super Administrador',
    department: 'TI'
  });

  // 6. Map Administrator and Master to default BU with Admin Role
  await knex('user_business_units').insert([
    {
      user_id: userId,
      business_unit_id: buId,
      role_id: adminRoleId
    },
    {
      user_id: masterUserId,
      business_unit_id: buId,
      role_id: adminRoleId
    }
  ]);

  // 7. Seed SMTP configurations
  await knex('system_configs').insert([
    { config_key: 'SMTP_HOST', config_value: 'smtp.mailtrap.io' },
    { config_key: 'SMTP_PORT', config_value: '2525' },
    { config_key: 'SMTP_USER', config_value: 'smtp_mock_user' },
    { config_key: 'SMTP_PASSWORD', config_value: 'smtp_mock_password' },
    { config_key: 'SMTP_FROM_EMAIL', config_value: 'no-reply@tecnoset.com.br' },
    { config_key: 'SMTP_FROM_NAME', config_value: 'Techub Gestão' }
  ]);
}
