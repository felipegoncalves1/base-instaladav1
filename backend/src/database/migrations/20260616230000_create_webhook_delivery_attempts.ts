import type { Knex } from 'knex';

async function addIndexIfMissing(
  knex: Knex,
  tableName: string,
  indexName: string,
  columnsSql: string,
  unique = false,
): Promise<void> {
  const [rows] = await knex.raw(`SHOW INDEX FROM \`${tableName}\` WHERE Key_name = ?`, [indexName]);
  if (Array.isArray(rows) && rows.length > 0) return;
  const command = unique ? 'CREATE UNIQUE INDEX' : 'CREATE INDEX';
  await knex.raw(`${command} \`${indexName}\` ON \`${tableName}\` (${columnsSql})`);
}

export async function up(knex: Knex): Promise<void> {
  if (!(await knex.schema.hasTable('webhook_delivery_attempts'))) {
    await knex.schema.createTable('webhook_delivery_attempts', (table) => {
      table.increments('id').primary();
      table.integer('delivery_id').unsigned().notNullable();
      table.integer('attempt_number').unsigned().notNullable();
      table.string('request_url', 2000).notNullable();
      table.text('request_headers_masked').nullable();
      table.integer('response_status').nullable();
      table.text('response_headers_masked').nullable();
      table.text('response_body_truncated').nullable();
      table.integer('duration_ms').nullable();
      table.integer('retry_after_ms').nullable();
      table.text('error_message').nullable();
      table.timestamp('created_at').notNullable().defaultTo(knex.fn.now());
    });

    await addIndexIfMissing(knex, 'webhook_delivery_attempts', 'idx_watt_delivery_id', '`delivery_id`');
    await addIndexIfMissing(knex, 'webhook_delivery_attempts', 'idx_watt_delivery_attempt', '`delivery_id`, `attempt_number`');
  }
}

export async function down(knex: Knex): Promise<void> {
  await knex.schema.dropTableIfExists('webhook_delivery_attempts');
}
