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
  if (!(await knex.schema.hasTable('webhook_subscriptions'))) {
    await knex.schema.createTable('webhook_subscriptions', (table) => {
      table.increments('id').primary();
      table.integer('business_unit_id').unsigned().notNullable();
      table.string('name', 255).notNullable();
      table.string('description', 1000).nullable();
      table.string('event_type', 200).notNullable();
      table.string('status_filter', 200).nullable();
      table.text('filter_json').nullable();
      table.string('target_url', 2000).notNullable();
      table.string('http_method', 10).notNullable().defaultTo('POST');
      table.text('headers_json').nullable();
      table.text('secret_encrypted').notNullable();
      table.string('signature_algorithm', 50).notNullable().defaultTo('HMAC-SHA256');
      table.boolean('is_active').notNullable().defaultTo(true);
      table.integer('timeout_ms').unsigned().notNullable().defaultTo(10000);
      table.integer('max_retries').unsigned().notNullable().defaultTo(5);
      table.text('retry_strategy_json').nullable();
      table.integer('created_by').unsigned().nullable();
      table.integer('updated_by').unsigned().nullable();
      table.timestamps(true, true);
      table.timestamp('deleted_at').nullable();
    });

    await addIndexIfMissing(knex, 'webhook_subscriptions', 'idx_wsub_bu', '`business_unit_id`');
    await addIndexIfMissing(knex, 'webhook_subscriptions', 'idx_wsub_event_type', '`event_type`(100)');
    await addIndexIfMissing(knex, 'webhook_subscriptions', 'idx_wsub_is_active', '`is_active`');
    await addIndexIfMissing(knex, 'webhook_subscriptions', 'idx_wsub_bu_event_active', '`business_unit_id`, `event_type`(100), `is_active`');
  }
}

export async function down(knex: Knex): Promise<void> {
  await knex.schema.dropTableIfExists('webhook_subscriptions');
}
