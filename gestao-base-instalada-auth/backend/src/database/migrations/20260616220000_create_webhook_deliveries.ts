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
  if (!(await knex.schema.hasTable('webhook_deliveries'))) {
    await knex.schema.createTable('webhook_deliveries', (table) => {
      table.increments('id').primary();
      table.integer('subscription_id').unsigned().notNullable();
      table.integer('business_unit_id').unsigned().notNullable();
      table.integer('domain_event_id').unsigned().notNullable();
      table.string('event_id', 36).notNullable();
      table.string('event_type', 200).notNullable();
      table.text('payload_json').notNullable();
      table.string('payload_schema_version', 10).notNullable().defaultTo('1.0');
      table.string('status', 30).notNullable().defaultTo('PENDING');
      table.integer('attempts_count').unsigned().notNullable().defaultTo(0);
      table.timestamp('next_retry_at').nullable();
      table.text('last_error').nullable();
      table.string('correlation_id', 200).nullable();
      table.string('idempotency_key', 500).notNullable();
      table.timestamp('dispatched_at').nullable();
      table.timestamps(true, true);
    });

    await addIndexIfMissing(knex, 'webhook_deliveries', 'idx_wdel_idempotency', '`idempotency_key`(200)', true);
    await addIndexIfMissing(knex, 'webhook_deliveries', 'idx_wdel_status', '`status`');
    await addIndexIfMissing(knex, 'webhook_deliveries', 'idx_wdel_next_retry', '`next_retry_at`');
    await addIndexIfMissing(knex, 'webhook_deliveries', 'idx_wdel_bu', '`business_unit_id`');
    await addIndexIfMissing(knex, 'webhook_deliveries', 'idx_wdel_event_type', '`event_type`(100)');
    await addIndexIfMissing(knex, 'webhook_deliveries', 'idx_wdel_event_id', '`event_id`');
    await addIndexIfMissing(knex, 'webhook_deliveries', 'idx_wdel_subscription', '`subscription_id`');
  }
}

export async function down(knex: Knex): Promise<void> {
  await knex.schema.dropTableIfExists('webhook_deliveries');
}
