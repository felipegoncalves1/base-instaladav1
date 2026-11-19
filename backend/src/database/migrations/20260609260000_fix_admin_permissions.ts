import type { Knex } from 'knex';

/**
 * Idempotent: sets Administrador role to full CRUD on all permission modules.
 * Fixes drift where aprovacao_usuarios and eventos_dominio had can_create=0.
 */
export async function up(knex: Knex): Promise<void> {
  const adminRole = await knex('roles').where({ name: 'Administrador' }).whereNull('deleted_at').first();
  if (!adminRole) return;

  await knex('role_permissions as rp')
    .join('permissions as p', 'p.id', 'rp.permission_id')
    .where('rp.role_id', adminRole.id)
    .whereNull('rp.deleted_at')
    .update({
      'rp.can_create': true,
      'rp.can_read': true,
      'rp.can_update': true,
      'rp.can_delete': true,
    });
}

export async function down(_knex: Knex): Promise<void> {
  // Intentionally no-op: reverting individual permission bits is not safe.
}
