import type { Knex } from 'knex';

/**
 * Widens roles.id, role_permissions.role_id and user_business_units.role_id
 * from INT UNSIGNED to BIGINT UNSIGNED. This allows AUTO_INCREMENT to advance
 * past 4294967295 (which was hardcoded in a seed), unblocking new role inserts.
 * Safe: all existing IDs fit in BIGINT UNSIGNED without modification.
 */
export async function up(knex: Knex): Promise<void> {
  // Must drop FK constraints before changing column types, then recreate them.
  await knex.raw('ALTER TABLE role_permissions DROP FOREIGN KEY role_permissions_role_id_foreign');
  await knex.raw('ALTER TABLE user_business_units DROP FOREIGN KEY user_business_units_role_id_foreign');

  await knex.raw('ALTER TABLE role_permissions MODIFY COLUMN role_id BIGINT UNSIGNED NOT NULL');
  await knex.raw('ALTER TABLE user_business_units MODIFY COLUMN role_id BIGINT UNSIGNED NOT NULL');
  await knex.raw('ALTER TABLE roles MODIFY COLUMN id BIGINT UNSIGNED NOT NULL AUTO_INCREMENT');

  await knex.raw('ALTER TABLE role_permissions ADD CONSTRAINT role_permissions_role_id_foreign FOREIGN KEY (role_id) REFERENCES roles (id) ON DELETE CASCADE');
  await knex.raw('ALTER TABLE user_business_units ADD CONSTRAINT user_business_units_role_id_foreign FOREIGN KEY (role_id) REFERENCES roles (id) ON DELETE CASCADE');
}

export async function down(knex: Knex): Promise<void> {
  // Only safe when no roles.id > 4294967295 exist
  await knex.raw('ALTER TABLE role_permissions DROP FOREIGN KEY role_permissions_role_id_foreign');
  await knex.raw('ALTER TABLE user_business_units DROP FOREIGN KEY user_business_units_role_id_foreign');

  await knex.raw('ALTER TABLE roles MODIFY COLUMN id INT UNSIGNED NOT NULL AUTO_INCREMENT');
  await knex.raw('ALTER TABLE role_permissions MODIFY COLUMN role_id INT UNSIGNED NOT NULL');
  await knex.raw('ALTER TABLE user_business_units MODIFY COLUMN role_id INT UNSIGNED NOT NULL');

  await knex.raw('ALTER TABLE role_permissions ADD CONSTRAINT role_permissions_role_id_foreign FOREIGN KEY (role_id) REFERENCES roles (id) ON DELETE CASCADE');
  await knex.raw('ALTER TABLE user_business_units ADD CONSTRAINT user_business_units_role_id_foreign FOREIGN KEY (role_id) REFERENCES roles (id) ON DELETE CASCADE');
}
