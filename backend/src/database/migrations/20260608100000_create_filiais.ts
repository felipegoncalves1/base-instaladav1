import type { Knex } from 'knex';

async function addIndexIfMissing(knex: Knex, tableName: string, indexName: string, columnsSql: string): Promise<void> {
  const [rows] = await knex.raw(`SHOW INDEX FROM \`${tableName}\` WHERE Key_name = ?`, [indexName]);
  if (Array.isArray(rows) && rows.length > 0) return;
  await knex.raw(`CREATE INDEX \`${indexName}\` ON \`${tableName}\` (${columnsSql})`);
}

export async function up(knex: Knex): Promise<void> {
  if (!(await knex.schema.hasTable('filiais'))) {
    await knex.schema.createTable('filiais', (table) => {
      table.increments('id').primary();
      table.integer('business_unit_id').unsigned().notNullable()
        .references('id').inTable('business_units').onDelete('RESTRICT');
      table.string('codigo', 50).notNullable();
      table.string('nome', 200).notNullable();
      table.string('codigo_terceiros', 100).nullable();
      table.string('cnpj', 20).nullable();
      table.string('inscricao_estadual', 50).nullable();
      table.string('cidade', 100).nullable();
      table.string('estado', 2).nullable();
      table.enu('status', ['ATIVO', 'INATIVO']).notNullable().defaultTo('ATIVO');
      table.timestamps(true, true);
      table.timestamp('deleted_at').nullable();
    });

    // Generated column for soft-unique: (business_unit_id, codigo) per active row
    await knex.raw(
      `ALTER TABLE \`filiais\` ADD COLUMN \`active_unique_key\` TINYINT GENERATED ALWAYS AS (CASE WHEN deleted_at IS NULL THEN 1 ELSE NULL END) STORED`
    );

    await addIndexIfMissing(knex, 'filiais', 'idx_filiais_bu_status', '`business_unit_id`, `status`');
    await addIndexIfMissing(knex, 'filiais', 'idx_filiais_deleted_at', '`deleted_at`');

    // Unique: (business_unit_id, codigo) when not deleted
    const [uxRows] = await knex.raw(`SHOW INDEX FROM \`filiais\` WHERE Key_name = 'ux_filiais_bu_codigo'`);
    if (!Array.isArray(uxRows) || uxRows.length === 0) {
      await knex.raw(`CREATE UNIQUE INDEX \`ux_filiais_bu_codigo\` ON \`filiais\` (\`business_unit_id\`, \`codigo\`, \`active_unique_key\`)`);
    }
  }
}

export async function down(knex: Knex): Promise<void> {
  await knex.schema.dropTableIfExists('filiais');
}
