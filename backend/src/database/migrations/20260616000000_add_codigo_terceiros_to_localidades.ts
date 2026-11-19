import type { Knex } from 'knex';

export async function up(knex: Knex): Promise<void> {
  const has = await knex.schema.hasColumn('localidades', 'codigo_terceiros');
  if (!has) {
    await knex.schema.alterTable('localidades', (table) => {
      table.string('codigo_terceiros', 120).nullable().after('responsavel_nome');
    });
  }

  const [rows] = await knex.raw(`SHOW INDEX FROM \`localidades\` WHERE Key_name = 'idx_localidades_codigo_terceiros'`);
  if (Array.isArray(rows) && rows.length === 0) {
    await knex.raw(`CREATE INDEX \`idx_localidades_codigo_terceiros\` ON \`localidades\` (\`business_unit_id\`, \`codigo_terceiros\`)`);
  }
}

export async function down(knex: Knex): Promise<void> {
  const has = await knex.schema.hasColumn('localidades', 'codigo_terceiros');
  if (has) {
    await knex.schema.alterTable('localidades', (table) => {
      table.dropColumn('codigo_terceiros');
    });
  }
}
