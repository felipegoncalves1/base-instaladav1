import type { Knex } from 'knex';

const OPERATIONAL_MODULES: Array<{ module_name: string; description: string }> = [
  { module_name: 'clientes', description: 'Permissoes de acesso ao modulo clientes' },
  { module_name: 'projetos', description: 'Permissoes de acesso ao modulo projetos' },
  { module_name: 'contratos', description: 'Permissoes de acesso ao modulo contratos' },
  { module_name: 'aditivos', description: 'Permissoes de acesso ao modulo aditivos' },
  { module_name: 'ativos', description: 'Permissoes de acesso ao modulo ativos' },
  { module_name: 'base_instalada', description: 'Permissoes de acesso ao modulo base instalada' },
  { module_name: 'dashboard', description: 'Permissoes de acesso ao modulo dashboard' },
  { module_name: 'auditoria', description: 'Permissoes de acesso ao modulo auditoria' },
  { module_name: 'cadastros_auxiliares', description: 'Permissoes de acesso ao modulo cadastros auxiliares' },
  { module_name: 'fabricantes', description: 'Permissoes de acesso ao modulo fabricantes' },
  { module_name: 'tecnologias', description: 'Permissoes de acesso ao modulo tecnologias' },
  { module_name: 'modelos_ativo', description: 'Permissoes de acesso ao modulo modelos de ativo' },
  { module_name: 'tipos_ativo', description: 'Permissoes de acesso ao modulo tipos de ativo' },
  { module_name: 'business_units', description: 'Permissoes de acesso ao modulo business units' },
  { module_name: 'usuarios', description: 'Permissoes de acesso ao modulo usuarios' },
  { module_name: 'papeis_permissoes', description: 'Permissoes de acesso ao modulo papeis e permissoes' },
  { module_name: 'configuracoes', description: 'Permissoes de acesso ao modulo configuracoes' },
  { module_name: 'apis_funcionais', description: 'Permissoes de acesso ao modulo de APIs funcionais' }
];

async function ensurePermission(knex: Knex, moduleName: string, description: string): Promise<number> {
  const existing = await knex('permissions').where({ module_name: moduleName }).first();

  if (!existing) {
    const inserted = await knex('permissions').insert({
      module_name: moduleName,
      description
    });
    return inserted[0];
  }

  const nextPayload: Record<string, any> = {};
  if (!existing.description || existing.description !== description) {
    nextPayload.description = description;
  }
  if (Object.prototype.hasOwnProperty.call(existing, 'deleted_at') && existing.deleted_at !== null) {
    nextPayload.deleted_at = null;
  }

  if (Object.keys(nextPayload).length > 0) {
    await knex('permissions').where({ id: existing.id }).update(nextPayload);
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
      can_delete: true
    });
    return;
  }

  await knex('role_permissions')
    .where({ id: existing.id })
    .update({
      can_create: true,
      can_read: true,
      can_update: true,
      can_delete: true,
      deleted_at: null
    });
}

export async function seed(knex: Knex): Promise<void> {
  const adminRole = await knex('roles').where({ name: 'Administrador', deleted_at: null }).first();

  for (const module of OPERATIONAL_MODULES) {
    const permissionId = await ensurePermission(knex, module.module_name, module.description);

    if (adminRole) {
      await ensureAdminCrudPermission(knex, adminRole.id, permissionId);
    }
  }
}
