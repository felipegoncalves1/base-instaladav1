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
  // ── integration_imports ────────────────────────────────────────────────────
  if (!(await knex.schema.hasTable('integration_imports'))) {
    await knex.schema.createTable('integration_imports', (table) => {
      table.increments('id').primary();
      table.integer('business_unit_id').unsigned().notNullable();
      table.string('flow_type', 50).notNullable();
      table.string('source_system', 200).notNullable();
      table.string('external_id', 500).nullable();
      table.string('correlation_id', 200).nullable();
      table.string('idempotency_key', 500).nullable();
      table.string('status', 50).notNullable().defaultTo('RECEBIDO');
      table.string('description', 1000).nullable();
      table.integer('total_items').unsigned().notNullable().defaultTo(0);
      table.integer('processed_items').unsigned().notNullable().defaultTo(0);
      table.integer('failed_items').unsigned().notNullable().defaultTo(0);
      table.integer('requested_by').unsigned().nullable();
      table.timestamp('received_at').nullable();
      table.timestamp('processed_at').nullable();
      table.text('raw_payload_json').nullable();
      table.text('result_json').nullable();
      table.timestamps(true, true);
      table.timestamp('deleted_at').nullable();
    });

    await addIndexIfMissing(knex, 'integration_imports', 'idx_imports_bu_flow_status', '`business_unit_id`, `flow_type`, `status`');
    await addIndexIfMissing(knex, 'integration_imports', 'idx_imports_source_external', '`source_system`(100), `external_id`(200)');
    await addIndexIfMissing(knex, 'integration_imports', 'idx_imports_idempotency', '`idempotency_key`(200)');
    await addIndexIfMissing(knex, 'integration_imports', 'idx_imports_bu_requested_by', '`business_unit_id`, `requested_by`');
  }

  // ── escopo_contratado_itens ────────────────────────────────────────────────
  if (!(await knex.schema.hasTable('escopo_contratado_itens'))) {
    await knex.schema.createTable('escopo_contratado_itens', (table) => {
      table.increments('id').primary();
      table.integer('business_unit_id').unsigned().notNullable();
      table.integer('integration_import_id').unsigned().notNullable();
      table.string('external_item_id', 500).nullable();
      table.integer('cliente_id').unsigned().nullable();
      table.integer('projeto_id').unsigned().nullable();
      table.integer('contrato_id').unsigned().nullable();
      table.integer('localidade_id').unsigned().nullable();
      table.integer('fabricante_id').unsigned().nullable();
      table.integer('tecnologia_id').unsigned().nullable();
      table.integer('tipo_ativo_id').unsigned().nullable();
      table.integer('modelo_ativo_id').unsigned().nullable();
      table.string('part_number', 200).nullable();
      table.string('codigo_terceiros_modelo', 200).nullable();
      table.integer('quantidade_contratada').unsigned().notNullable().defaultTo(0);
      table.integer('quantidade_implantada').unsigned().notNullable().defaultTo(0);
      table.integer('quantidade_pendente').unsigned().notNullable().defaultTo(0);
      table.string('status', 50).notNullable().defaultTo('RECEBIDO');
      table.text('observacao').nullable();
      table.text('error_message').nullable();
      table.timestamps(true, true);
      table.timestamp('deleted_at').nullable();
    });

    await addIndexIfMissing(knex, 'escopo_contratado_itens', 'idx_esc_bu_import', '`business_unit_id`, `integration_import_id`');
    await addIndexIfMissing(knex, 'escopo_contratado_itens', 'idx_esc_bu_proj_status', '`business_unit_id`, `projeto_id`, `status`');
    await addIndexIfMissing(knex, 'escopo_contratado_itens', 'idx_esc_bu_cliente', '`business_unit_id`, `cliente_id`');
    await addIndexIfMissing(knex, 'escopo_contratado_itens', 'idx_esc_modelo', '`modelo_ativo_id`');
    await addIndexIfMissing(knex, 'escopo_contratado_itens', 'idx_esc_import_ext_item', '`integration_import_id`, `external_item_id`(200)');
  }

  // ── integration_logs (log técnico de chamadas) ─────────────────────────────
  if (!(await knex.schema.hasTable('integration_logs'))) {
    await knex.schema.createTable('integration_logs', (table) => {
      table.increments('id').primary();
      table.integer('business_unit_id').unsigned().nullable();
      table.string('flow_type', 50).notNullable();
      table.string('source_system', 200).nullable();
      table.string('endpoint', 500).notNullable();
      table.string('method', 10).notNullable();
      table.string('correlation_id', 200).nullable();
      table.string('idempotency_key', 500).nullable();
      table.integer('http_status').nullable();
      table.string('status', 50).notNullable().defaultTo('OK');
      table.text('request_summary').nullable();
      table.text('response_summary').nullable();
      table.text('error_message').nullable();
      table.timestamp('started_at').notNullable();
      table.timestamp('finished_at').nullable();
      table.integer('duration_ms').nullable();
      table.timestamps(true, true);
    });

    await addIndexIfMissing(knex, 'integration_logs', 'idx_intlog_bu_flow', '`business_unit_id`, `flow_type`');
    await addIndexIfMissing(knex, 'integration_logs', 'idx_intlog_started', '`started_at`');
  }
}

export async function down(knex: Knex): Promise<void> {
  await knex.schema.dropTableIfExists('escopo_contratado_itens');
  await knex.schema.dropTableIfExists('integration_logs');
  await knex.schema.dropTableIfExists('integration_imports');
}
