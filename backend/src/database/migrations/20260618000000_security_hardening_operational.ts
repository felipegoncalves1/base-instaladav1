import type { Knex } from 'knex';

async function ensureColumn(
  knex: Knex,
  tableName: string,
  columnName: string,
  addColumn: (table: Knex.AlterTableBuilder) => void,
): Promise<void> {
  const exists = await knex.schema.hasColumn(tableName, columnName);
  if (exists) return;

  await knex.schema.alterTable(tableName, addColumn);
}

export async function up(knex: Knex): Promise<void> {
  await ensureColumn(knex, 'audit_logs', 'request_id', (table) => {
    table.string('request_id', 200).nullable().after('user_agent');
  });

  await ensureColumn(knex, 'audit_logs', 'correlation_id', (table) => {
    table.string('correlation_id', 200).nullable().after('request_id');
  });

  await ensureColumn(knex, 'integration_logs', 'request_id', (table) => {
    table.string('request_id', 200).nullable().after('method');
  });
}

export async function down(knex: Knex): Promise<void> {
  if (await knex.schema.hasColumn('integration_logs', 'request_id')) {
    await knex.schema.alterTable('integration_logs', (table) => {
      table.dropColumn('request_id');
    });
  }

  if (await knex.schema.hasColumn('audit_logs', 'correlation_id')) {
    await knex.schema.alterTable('audit_logs', (table) => {
      table.dropColumn('correlation_id');
    });
  }

  if (await knex.schema.hasColumn('audit_logs', 'request_id')) {
    await knex.schema.alterTable('audit_logs', (table) => {
      table.dropColumn('request_id');
    });
  }
}
