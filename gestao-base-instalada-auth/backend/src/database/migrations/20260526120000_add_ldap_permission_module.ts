import type { Knex } from 'knex';

const MODULE_NAME = 'configuracoes_ldap';

export async function up(knex: Knex): Promise<void> {
  const existing = await knex('permissions').where({ module_name: MODULE_NAME }).first();

  let permissionId = existing?.id;
  if (!permissionId) {
    const inserted = await knex('permissions').insert({
      module_name: MODULE_NAME,
      description: 'Permissões de acesso à configuração de autenticação LDAP/AD'
    });
    permissionId = inserted[0];
  }

  const adminRole = await knex('roles').where({ name: 'Administrador', deleted_at: null }).first();
  if (adminRole && permissionId) {
    const existingAdminPermission = await knex('role_permissions')
      .where({ role_id: adminRole.id, permission_id: permissionId })
      .first();

    if (!existingAdminPermission) {
      await knex('role_permissions').insert({
        role_id: adminRole.id,
        permission_id: permissionId,
        can_create: true,
        can_read: true,
        can_update: true,
        can_delete: true
      });
    }
  }
}

export async function down(knex: Knex): Promise<void> {
  const permission = await knex('permissions').where({ module_name: MODULE_NAME }).first();
  if (!permission) return;

  await knex('role_permissions').where({ permission_id: permission.id }).del();
  await knex('permissions').where({ id: permission.id }).del();
}
