import type { Knex } from 'knex';

async function addColIfMissing(
  knex: Knex,
  table: string,
  col: string,
  addFn: (t: Knex.AlterTableBuilder) => void,
): Promise<void> {
  if (!(await knex.schema.hasColumn(table, col))) {
    await knex.schema.alterTable(table, addFn);
  }
}

async function addIndexIfMissing(
  knex: Knex,
  tableName: string,
  indexName: string,
  columnsSql: string,
): Promise<void> {
  const [rows] = await knex.raw(`SHOW INDEX FROM \`${tableName}\` WHERE Key_name = ?`, [indexName]);
  if (Array.isArray(rows) && rows.length > 0) return;
  await knex.raw(`CREATE INDEX \`${indexName}\` ON \`${tableName}\` (${columnsSql})`);
}

export async function up(knex: Knex): Promise<void> {
  // ── ativos ────────────────────────────────────────────────────────────────────
  await addColIfMissing(knex, 'ativos', 'escopo_contratado_item_id', (t) =>
    t.integer('escopo_contratado_item_id').unsigned().nullable(),
  );
  await addColIfMissing(knex, 'ativos', 'integration_import_id', (t) =>
    t.integer('integration_import_id').unsigned().nullable(),
  );
  await addColIfMissing(knex, 'ativos', 'origem_integracao', (t) =>
    t.string('origem_integracao', 50).nullable(),
  );

  // ── base_instalada_ciclos ─────────────────────────────────────────────────────
  await addColIfMissing(knex, 'base_instalada_ciclos', 'escopo_contratado_item_id', (t) =>
    t.integer('escopo_contratado_item_id').unsigned().nullable(),
  );
  await addColIfMissing(knex, 'base_instalada_ciclos', 'integration_import_id', (t) =>
    t.integer('integration_import_id').unsigned().nullable(),
  );
  await addColIfMissing(knex, 'base_instalada_ciclos', 'origem_integracao', (t) =>
    t.string('origem_integracao', 50).nullable(),
  );

  await addIndexIfMissing(knex, 'ativos', 'idx_ativos_escopo_item', '`business_unit_id`, `escopo_contratado_item_id`');
  await addIndexIfMissing(knex, 'base_instalada_ciclos', 'idx_ciclos_escopo_item', '`business_unit_id`, `escopo_contratado_item_id`');
}

export async function down(knex: Knex): Promise<void> {
  await knex.raw('DROP INDEX IF EXISTS `idx_ativos_escopo_item` ON `ativos`').catch(() => {});
  await knex.raw('DROP INDEX IF EXISTS `idx_ciclos_escopo_item` ON `base_instalada_ciclos`').catch(() => {});

  for (const col of ['escopo_contratado_item_id', 'integration_import_id', 'origem_integracao']) {
    if (await knex.schema.hasColumn('ativos', col)) {
      await knex.schema.alterTable('ativos', (t) => t.dropColumn(col));
    }
    if (await knex.schema.hasColumn('base_instalada_ciclos', col)) {
      await knex.schema.alterTable('base_instalada_ciclos', (t) => t.dropColumn(col));
    }
  }
}
