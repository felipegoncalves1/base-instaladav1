import type { Knex } from 'knex';

export async function up(knex: Knex): Promise<void> {
  await knex.schema.createTable('domain_events', (t) => {
    t.increments('id').primary();

    // Unique identifier for the event (UUID)
    t.string('event_id', 36).notNullable();
    t.unique(['event_id'], { indexName: 'ux_domain_events_event_id' });

    // Event classification
    t.string('event_type', 100).notNullable();     // e.g. ciclo.status_alterado
    t.string('aggregate_type', 100).notNullable(); // e.g. ciclo, ativo, contrato
    t.integer('aggregate_id').unsigned().nullable();

    // BU scoping
    t.integer('business_unit_id').unsigned().nullable();
    t.foreign('business_unit_id').references('business_units.id').onDelete('SET NULL');

    // Entity FK references (nullable — not all events have all entities)
    t.integer('cliente_id').unsigned().nullable();
    t.integer('projeto_id').unsigned().nullable();
    t.integer('contrato_id').unsigned().nullable();
    t.integer('ativo_id').unsigned().nullable();
    t.integer('ciclo_id').unsigned().nullable();
    t.integer('localidade_id').unsigned().nullable();

    // Actor
    t.integer('actor_user_id').unsigned().nullable();
    t.enu('actor_type', ['USER', 'SYSTEM', 'INTEGRATION', 'JOB']).notNullable().defaultTo('USER');

    // Source
    t.enu('source', ['WEB_APP', 'API', 'SYSTEM_JOB', 'IMPORT', 'INTEGRATION']).notNullable().defaultTo('WEB_APP');

    // Correlation / causation for event chains
    t.string('correlation_id', 36).nullable();
    t.string('causation_id', 36).nullable();

    // Payload and metadata
    t.text('payload_json').notNullable().defaultTo('{}');
    t.text('metadata_json').notNullable().defaultTo('{}');

    // Timing
    t.timestamp('occurred_at').notNullable().defaultTo(knex.fn.now());
    t.timestamps(true, true);  // created_at, updated_at
    t.timestamp('processed_at').nullable().defaultTo(null);

    // Processing status
    t.enu('status', ['RECORDED', 'PROCESSED', 'IGNORED', 'ERROR']).notNullable().defaultTo('RECORDED');
    t.text('error_message').nullable();

    // Indexes for common query patterns
    t.index(['event_type'],             'idx_de_event_type');
    t.index(['aggregate_type', 'aggregate_id'], 'idx_de_aggregate');
    t.index(['business_unit_id'],       'idx_de_bu');
    t.index(['projeto_id'],             'idx_de_projeto');
    t.index(['contrato_id'],            'idx_de_contrato');
    t.index(['ativo_id'],               'idx_de_ativo');
    t.index(['ciclo_id'],               'idx_de_ciclo');
    t.index(['localidade_id'],          'idx_de_localidade');
    t.index(['occurred_at'],            'idx_de_occurred');
    t.index(['status'],                 'idx_de_status');
    t.index(['actor_user_id'],          'idx_de_actor');
    t.index(['correlation_id'],         'idx_de_correlation');
  });
}

export async function down(knex: Knex): Promise<void> {
  await knex.schema.dropTableIfExists('domain_events');
}
