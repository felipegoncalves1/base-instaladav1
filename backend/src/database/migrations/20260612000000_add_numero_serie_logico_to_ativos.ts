import type { Knex } from 'knex';

async function addColumnIfMissing(knex: Knex, table: string, column: string, addFn: () => Promise<void>): Promise<void> {
  const has = await knex.schema.hasColumn(table, column);
  if (!has) await addFn();
}

async function addIndexIfMissing(knex: Knex, tableName: string, indexName: string, columnsSql: string): Promise<void> {
  const [rows] = await knex.raw(`SHOW INDEX FROM \`${tableName}\` WHERE Key_name = ?`, [indexName]);
  if (Array.isArray(rows) && rows.length > 0) return;
  await knex.raw(`CREATE INDEX \`${indexName}\` ON \`${tableName}\` (${columnsSql})`);
}

export async function up(knex: Knex): Promise<void> {
  await addColumnIfMissing(knex, 'ativos', 'numero_serie_logico', async () => {
    await knex.schema.alterTable('ativos', (table) => {
      table.string('numero_serie_logico', 120).nullable().after('numero_serie');
    });
  });
  await addIndexIfMissing(knex, 'ativos', 'idx_ativos_numero_serie_logico', '`numero_serie_logico`');
}

export async function down(knex: Knex): Promise<void> {
  const has = await knex.schema.hasColumn('ativos', 'numero_serie_logico');
  if (has) {
    await knex.schema.alterTable('ativos', (t) => t.dropColumn('numero_serie_logico'));
  }
}
