import type { Knex } from 'knex';

export async function up(knex: Knex): Promise<void> {
  await knex.schema.createTable('user_favorites', (t) => {
    t.increments('id').primary();
    t.integer('user_id').unsigned().notNullable();
    t.foreign('user_id').references('users.id').onDelete('CASCADE');

    // type: MENU (implemented), ACTION/FILTER (reserved for Fase 2)
    t.enu('type', ['MENU', 'ACTION', 'FILTER']).notNullable().defaultTo('MENU');

    // key identifies the favorite uniquely within a type (e.g. 'base_instalada')
    t.string('key', 100).notNullable();

    t.string('label', 200).notNullable();
    t.string('route', 500).notNullable();
    t.string('icon', 100).nullable();
    t.string('module_name', 100).nullable();
    t.integer('sort_order').notNullable().defaultTo(0);
    t.boolean('is_active').notNullable().defaultTo(true);

    t.timestamps(true, true);
    t.timestamp('deleted_at').nullable().defaultTo(null);

    // Generated column for partial unique constraint (only active favorites)
    t.specificType(
      'active_fav_key',
      "TINYINT GENERATED ALWAYS AS (CASE WHEN deleted_at IS NULL AND is_active = 1 THEN 1 ELSE NULL END) VIRTUAL"
    );

    t.index(['user_id'], 'idx_user_favorites_user');
    t.index(['user_id', 'type', 'key'], 'idx_user_favorites_lookup');
    // One active favorite per user+type+key
    t.unique(['user_id', 'type', 'key', 'active_fav_key'], { indexName: 'ux_user_favorites_active' });
  });
}

export async function down(knex: Knex): Promise<void> {
  await knex.schema.dropTableIfExists('user_favorites');
}
