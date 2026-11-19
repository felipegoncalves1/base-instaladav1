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
  const TABLE = 'base_instalada_ciclos';

  await addColumnIfMissing(knex, TABLE, 'nf_saida_serie', async () => {
    await knex.schema.table(TABLE, (t) => {
      t.string('nf_saida_serie', 20).nullable().after('nf_saida');
    });
  });

  await addColumnIfMissing(knex, TABLE, 'filial_saida_id', async () => {
    await knex.schema.table(TABLE, (t) => {
      t.integer('filial_saida_id').unsigned().nullable().after('nf_saida_serie')
        .references('id').inTable('filiais').onDelete('SET NULL');
    });
  });

  await addColumnIfMissing(knex, TABLE, 'data_nf_saida', async () => {
    await knex.schema.table(TABLE, (t) => {
      t.date('data_nf_saida').nullable().after('filial_saida_id');
    });
  });

  await addColumnIfMissing(knex, TABLE, 'chave_acesso_nf_saida', async () => {
    await knex.schema.table(TABLE, (t) => {
      t.string('chave_acesso_nf_saida', 44).nullable().after('data_nf_saida');
    });
  });

  await addColumnIfMissing(knex, TABLE, 'observacao_fiscal', async () => {
    await knex.schema.table(TABLE, (t) => {
      t.text('observacao_fiscal').nullable().after('chave_acesso_nf_saida');
    });
  });

  // Indexes for fiscal searches
  await addIndexIfMissing(knex, TABLE, 'idx_bic_nf_saida',           '`nf_saida`(50)');
  await addIndexIfMissing(knex, TABLE, 'idx_bic_nf_saida_serie',     '`nf_saida_serie`');
  await addIndexIfMissing(knex, TABLE, 'idx_bic_filial_saida_id',    '`filial_saida_id`');
  await addIndexIfMissing(knex, TABLE, 'idx_bic_chave_acesso',       '`chave_acesso_nf_saida`(44)');
  await addIndexIfMissing(knex, TABLE, 'idx_bic_data_nf_saida',      '`data_nf_saida`');
}

export async function down(knex: Knex): Promise<void> {
  const TABLE = 'base_instalada_ciclos';
  await knex.schema.table(TABLE, (t) => {
    t.dropColumn('nf_saida_serie');
    t.dropColumn('filial_saida_id');
    t.dropColumn('data_nf_saida');
    t.dropColumn('chave_acesso_nf_saida');
    t.dropColumn('observacao_fiscal');
  });
}
