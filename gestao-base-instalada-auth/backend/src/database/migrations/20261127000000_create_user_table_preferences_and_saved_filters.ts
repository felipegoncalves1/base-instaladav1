import type { Knex } from 'knex';

/**
 * Preferências de listas guardadas na conta (valem em qualquer navegador):
 *  - user_table_preferences: colunas OCULTAS e densidade de cada tabela. Guardar só as
 *    ocultas faz uma coluna nova aparecer para quem já tinha salvo.
 *  - user_saved_filters: filtros salvos por tela, com nome e um "padrão da tela". A consulta
 *    fica no mesmo formato do endereço da tela (ex.: "status=PENDENTE&cliente=7").
 *    name_key = nome normalizado (sem acento/caixa) para o nome ser único por tela.
 */
export async function up(knex: Knex): Promise<void> {
  if (!(await knex.schema.hasTable('user_table_preferences'))) {
    await knex.schema.createTable('user_table_preferences', (t) => {
      t.integer('user_id').unsigned().notNullable();
      t.foreign('user_id').references('users.id').onDelete('CASCADE');
      t.string('table_key', 60).notNullable();
      t.text('hidden_columns').notNullable(); // JSON: ["coluna", ...]
      t.enu('density', ['comfortable', 'compact']).notNullable().defaultTo('comfortable');
      t.timestamps(true, true);
      t.primary(['user_id', 'table_key']);
    });
  }

  if (!(await knex.schema.hasTable('user_saved_filters'))) {
    await knex.schema.createTable('user_saved_filters', (t) => {
      t.increments('id').primary();
      t.integer('user_id').unsigned().notNullable();
      t.foreign('user_id').references('users.id').onDelete('CASCADE');
      t.string('screen_key', 60).notNullable();
      t.string('name', 60).notNullable();
      t.string('name_key', 60).notNullable();
      t.text('query').notNullable();
      t.boolean('is_default').notNullable().defaultTo(false);
      t.timestamps(true, true);
      t.unique(['user_id', 'screen_key', 'name_key'], { indexName: 'uq_saved_filters_user_screen_name' });
      t.index(['user_id', 'screen_key'], 'idx_saved_filters_user_screen');
    });
  }
}

export async function down(knex: Knex): Promise<void> {
  await knex.schema.dropTableIfExists('user_saved_filters');
  await knex.schema.dropTableIfExists('user_table_preferences');
}
