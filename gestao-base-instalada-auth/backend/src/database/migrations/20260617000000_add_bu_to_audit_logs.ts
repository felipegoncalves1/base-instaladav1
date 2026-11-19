import type { Knex } from 'knex';

export async function up(knex: Knex): Promise<void> {
  const hasColumn = await knex.schema.hasColumn('audit_logs', 'business_unit_id');
  if (!hasColumn) {
    await knex.schema.alterTable('audit_logs', (t) => {
      t.integer('business_unit_id')
        .unsigned()
        .nullable()
        .references('id')
        .inTable('business_units')
        .onDelete('SET NULL')
        .after('actor_user_id');
    });
  }

  const [rows] = await knex.raw(
    `SHOW INDEX FROM \`audit_logs\` WHERE Key_name = 'idx_audit_logs_bu'`
  );
  if (!Array.isArray(rows) || rows.length === 0) {
    await knex.raw(`CREATE INDEX \`idx_audit_logs_bu\` ON \`audit_logs\` (\`business_unit_id\`)`);
  }
}

export async function down(knex: Knex): Promise<void> {
  const hasColumn = await knex.schema.hasColumn('audit_logs', 'business_unit_id');
  if (!hasColumn) return;

  // Drop index first
  try {
    await knex.raw(`DROP INDEX \`idx_audit_logs_bu\` ON \`audit_logs\``);
  } catch {
    // index may not exist
  }

  // Drop FK then column
  try {
    const [fkRows] = await knex.raw(`
      SELECT CONSTRAINT_NAME
      FROM information_schema.KEY_COLUMN_USAGE
      WHERE TABLE_SCHEMA = DATABASE()
        AND TABLE_NAME = 'audit_logs'
        AND COLUMN_NAME = 'business_unit_id'
        AND REFERENCED_TABLE_NAME IS NOT NULL
    `);
    if (Array.isArray(fkRows) && fkRows.length > 0) {
      await knex.raw(`ALTER TABLE \`audit_logs\` DROP FOREIGN KEY \`${fkRows[0].CONSTRAINT_NAME}\``);
    }
  } catch {
    // FK may not exist
  }

  await knex.schema.alterTable('audit_logs', (t) => {
    t.dropColumn('business_unit_id');
  });
}
