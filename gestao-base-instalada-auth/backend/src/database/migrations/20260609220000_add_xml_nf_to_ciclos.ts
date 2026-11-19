import type { Knex } from 'knex';

async function addColumnIfMissing(knex: Knex, table: string, column: string, addFn: () => Promise<void>): Promise<void> {
  const has = await knex.schema.hasColumn(table, column);
  if (!has) await addFn();
}

export async function up(knex: Knex): Promise<void> {
  const TABLE = 'base_instalada_ciclos';

  await addColumnIfMissing(knex, TABLE, 'xml_nf', async () => {
    await knex.schema.table(TABLE, (t) => {
      t.text('xml_nf').nullable().after('chave_acesso_nf_saida');
    });
  });
}

export async function down(knex: Knex): Promise<void> {
  const TABLE = 'base_instalada_ciclos';
  await knex.schema.table(TABLE, (t) => {
    t.dropColumn('xml_nf');
  });
}
