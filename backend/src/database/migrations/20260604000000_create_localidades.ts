import type { Knex } from 'knex';

export async function up(knex: Knex): Promise<void> {
  await knex.schema.createTable('localidades', (t) => {
    t.increments('id').primary();

    t.integer('business_unit_id').unsigned().notNullable();
    t.foreign('business_unit_id').references('business_units.id').onDelete('RESTRICT');

    t.integer('cliente_id').unsigned().notNullable();
    t.foreign('cliente_id').references('clientes.id').onDelete('RESTRICT');

    t.string('codigo_localidade', 50).nullable();
    t.string('nome', 255).notNullable();

    t.enu('tipo_localidade', ['MATRIZ', 'FILIAL', 'CD', 'LOJA', 'ESCRITORIO', 'UNIDADE', 'OUTRO'])
      .notNullable()
      .defaultTo('UNIDADE');

    t.string('cnpj_unidade', 18).nullable();
    t.string('endereco', 255).nullable();
    t.string('numero', 20).nullable();
    t.string('complemento', 100).nullable();
    t.string('bairro', 100).nullable();
    t.string('cidade', 100).nullable();
    t.string('estado', 2).nullable();
    t.string('cep', 9).nullable();

    t.string('responsavel_nome', 150).nullable();
    t.string('responsavel_email', 150).nullable();
    t.string('responsavel_telefone', 20).nullable();

    t.enu('status', ['ATIVO', 'INATIVO']).notNullable().defaultTo('ATIVO');

    t.timestamps(true, true);
    t.timestamp('deleted_at').nullable().defaultTo(null);

    // Generated column for partial unique constraint (active records only)
    t.specificType(
      'active_loc_key',
      "TINYINT GENERATED ALWAYS AS (CASE WHEN deleted_at IS NULL THEN 1 ELSE NULL END) VIRTUAL"
    );

    // Indexes
    t.index(['business_unit_id'], 'idx_localidades_bu');
    t.index(['cliente_id'],        'idx_localidades_cliente');
    t.index(['status'],            'idx_localidades_status');
    t.index(['deleted_at'],        'idx_localidades_deleted');
    t.index(['cidade'],            'idx_localidades_cidade');
    t.index(['estado'],            'idx_localidades_estado');

    // Unique: codigo_localidade per client per BU (active only)
    t.unique(['business_unit_id', 'cliente_id', 'codigo_localidade', 'active_loc_key'],
      { indexName: 'ux_localidades_codigo_cliente_bu' });
  });
}

export async function down(knex: Knex): Promise<void> {
  await knex.schema.dropTableIfExists('localidades');
}
