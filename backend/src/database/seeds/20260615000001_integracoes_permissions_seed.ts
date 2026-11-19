import type { Knex } from 'knex';

const INTEGRACAO_MODULES = [
  { module_name: 'integracoes', description: 'Permissoes de acesso ao modulo de integracoes e escopo contratado' },
];

async function ensurePermission(knex: Knex, moduleName: string, description: string): Promise<number> {
  const existing = await knex('permissions').where({ module_name: moduleName }).first();

  if (!existing) {
    const inserted = await knex('permissions').insert({ module_name: moduleName, description });
    return inserted[0];
  }

  const updates: Record<string, any> = {};
  if (existing.description !== description) updates.description = description;
  if (existing.deleted_at !== null && existing.deleted_at !== undefined) updates.deleted_at = null;
  if (Object.keys(updates).length > 0) {
    await knex('permissions').where({ id: existing.id }).update(updates);
  }

  return existing.id;
}

async function ensureAdminCrudPermission(knex: Knex, roleId: number, permissionId: number): Promise<void> {
  const existing = await knex('role_permissions')
    .where({ role_id: roleId, permission_id: permissionId })
    .orderBy('id', 'asc')
    .first();

  if (!existing) {
    await knex('role_permissions').insert({
      role_id: roleId,
      permission_id: permissionId,
      can_create: true,
      can_read: true,
      can_update: true,
      can_delete: true,
    });
    return;
  }

  await knex('role_permissions')
    .where({ id: existing.id })
    .update({ can_create: true, can_read: true, can_update: true, can_delete: true, deleted_at: null });
}

export async function seed(knex: Knex): Promise<void> {
  const adminRole = await knex('roles').where({ name: 'Administrador', deleted_at: null }).first();

  for (const module of INTEGRACAO_MODULES) {
    const permissionId = await ensurePermission(knex, module.module_name, module.description);
    if (adminRole) {
      await ensureAdminCrudPermission(knex, adminRole.id, permissionId);
    }
  }
}
