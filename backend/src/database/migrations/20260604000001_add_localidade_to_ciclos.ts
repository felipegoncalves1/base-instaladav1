import type { Knex } from 'knex';

export async function up(knex: Knex): Promise<void> {
  await knex.schema.alterTable('base_instalada_ciclos', (t) => {
    // nullable — backwards compatible with existing ciclos
    t.integer('localidade_id').unsigned().nullable().defaultTo(null)
      .after('contrato_id');
    t.foreign('localidade_id').references('localidades.id').onDelete('RESTRICT');
    t.index(['localidade_id'], 'idx_ciclos_localidade');
  });
}

export async function down(knex: Knex): Promise<void> {
  await knex.schema.alterTable('base_instalada_ciclos', (t) => {
    t.dropForeign(['localidade_id']);
    t.dropIndex(['localidade_id'], 'idx_ciclos_localidade');
    t.dropColumn('localidade_id');
  });
}
