import type { Knex } from 'knex';

async function addGeneratedActiveKey(knex: Knex, tableName: string, columnName = 'active_unique_key'): Promise<void> {
  const hasColumn = await knex.schema.hasColumn(tableName, columnName);
  if (!hasColumn) {
    await knex.raw(
      `ALTER TABLE \`${tableName}\` ADD COLUMN \`${columnName}\` TINYINT GENERATED ALWAYS AS (CASE WHEN deleted_at IS NULL THEN 1 ELSE NULL END) STORED`
    );
  }
}

async function hasIndex(knex: Knex, tableName: string, indexName: string): Promise<boolean> {
  const [rows] = await knex.raw('SHOW INDEX FROM ?? WHERE Key_name = ?', [tableName, indexName]);
  return Array.isArray(rows) && rows.length > 0;
}

async function dropGeneratedActiveKey(knex: Knex, tableName: string, columnName = 'active_unique_key'): Promise<void> {
  const hasColumn = await knex.schema.hasColumn(tableName, columnName);
  if (hasColumn) {
    await knex.raw(`ALTER TABLE \`${tableName}\` DROP COLUMN \`${columnName}\``);
  }
}

async function addUniqueIndexIfPossible(
  knex: Knex,
  tableName: string,
  indexName: string,
  columnsSql: string,
  duplicateQuery: string
): Promise<void> {
  if (await hasIndex(knex, tableName, indexName)) {
    return;
  }

  const [duplicates] = await knex.raw(duplicateQuery);
  if (Array.isArray(duplicates) && duplicates.length > 0) {
    // Non-destructive rule: keep migration safe when duplicated active data already exists.
    return;
  }

  await knex.raw(`CREATE UNIQUE INDEX \`${indexName}\` ON \`${tableName}\` (${columnsSql})`);
}

export async function up(knex: Knex): Promise<void> {
  if (await knex.schema.hasTable('user_business_units')) {
    await addGeneratedActiveKey(knex, 'user_business_units');
    await addUniqueIndexIfPossible(
      knex,
      'user_business_units',
      'ux_user_business_units_user_bu_active',
      '`user_id`, `business_unit_id`, `active_unique_key`',
      `SELECT user_id, business_unit_id, COUNT(*) AS total
       FROM user_business_units
       WHERE deleted_at IS NULL
       GROUP BY user_id, business_unit_id
       HAVING COUNT(*) > 1`
    );
  }

  if (await knex.schema.hasTable('role_permissions')) {
    await addGeneratedActiveKey(knex, 'role_permissions');
    await addUniqueIndexIfPossible(
      knex,
      'role_permissions',
      'ux_role_permissions_role_permission_active',
      '`role_id`, `permission_id`, `active_unique_key`',
      `SELECT role_id, permission_id, COUNT(*) AS total
       FROM role_permissions
       WHERE deleted_at IS NULL
       GROUP BY role_id, permission_id
       HAVING COUNT(*) > 1`
    );
  }
}

export async function down(knex: Knex): Promise<void> {
  if (await knex.schema.hasTable('role_permissions')) {
    if (await hasIndex(knex, 'role_permissions', 'ux_role_permissions_role_permission_active')) {
      await knex.raw('DROP INDEX `ux_role_permissions_role_permission_active` ON `role_permissions`');
    }
    await dropGeneratedActiveKey(knex, 'role_permissions');
  }

  if (await knex.schema.hasTable('user_business_units')) {
    if (await hasIndex(knex, 'user_business_units', 'ux_user_business_units_user_bu_active')) {
      await knex.raw('DROP INDEX `ux_user_business_units_user_bu_active` ON `user_business_units`');
    }
    await dropGeneratedActiveKey(knex, 'user_business_units');
  }
}
