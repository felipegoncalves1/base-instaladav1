import type { Knex } from 'knex';

export async function up(knex: Knex): Promise<void> {
  await knex.schema.alterTable('domain_events', (t) => {
    t.string('schema_version', 10).notNullable().defaultTo('1.0').after('event_type');
  });
}

export async function down(knex: Knex): Promise<void> {
  await knex.schema.alterTable('domain_events', (t) => {
    t.dropColumn('schema_version');
  });
}
