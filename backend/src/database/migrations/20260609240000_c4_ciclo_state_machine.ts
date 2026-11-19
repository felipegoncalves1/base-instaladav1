import type { Knex } from 'knex';

export async function up(knex: Knex): Promise<void> {
  // 1. Add ENCERRADO to status enum
  await knex.raw(`
    ALTER TABLE base_instalada_ciclos
    MODIFY COLUMN status ENUM(
      'PENDENTE','EM_IMPLANTACAO','ATIVO','EM_PROCESSO_DEVOLUCAO',
      'DEVOLVIDO','INATIVO','CANCELADO','ENCERRADO'
    ) NOT NULL DEFAULT 'PENDENTE'
  `);

  // 2. Add complementary transition fields (all nullable for backward compat)
  const hasCol = async (col: string) => knex.schema.hasColumn('base_instalada_ciclos', col);

  if (!(await hasCol('data_ativacao'))) {
    await knex.schema.table('base_instalada_ciclos', t => {
      t.date('data_ativacao').nullable().after('data_inicio');
    });
  }
  if (!(await hasCol('data_prevista_implantacao'))) {
    await knex.schema.table('base_instalada_ciclos', t => {
      t.date('data_prevista_implantacao').nullable().after('data_ativacao');
    });
  }
  if (!(await hasCol('data_solicitacao_devolucao'))) {
    await knex.schema.table('base_instalada_ciclos', t => {
      t.date('data_solicitacao_devolucao').nullable().after('data_prevista_implantacao');
    });
  }
  if (!(await hasCol('data_devolucao'))) {
    await knex.schema.table('base_instalada_ciclos', t => {
      t.date('data_devolucao').nullable().after('data_solicitacao_devolucao');
    });
  }
  if (!(await hasCol('data_cancelamento'))) {
    await knex.schema.table('base_instalada_ciclos', t => {
      t.date('data_cancelamento').nullable().after('data_devolucao');
    });
  }
  if (!(await hasCol('data_encerramento'))) {
    await knex.schema.table('base_instalada_ciclos', t => {
      t.date('data_encerramento').nullable().after('data_cancelamento');
    });
  }
  if (!(await hasCol('motivo_devolucao'))) {
    await knex.schema.table('base_instalada_ciclos', t => {
      t.string('motivo_devolucao', 500).nullable().after('data_encerramento');
    });
  }
  if (!(await hasCol('motivo_cancelamento'))) {
    await knex.schema.table('base_instalada_ciclos', t => {
      t.string('motivo_cancelamento', 500).nullable().after('motivo_devolucao');
    });
  }
  if (!(await hasCol('motivo_encerramento'))) {
    await knex.schema.table('base_instalada_ciclos', t => {
      t.string('motivo_encerramento', 500).nullable().after('motivo_cancelamento');
    });
  }
  if (!(await hasCol('justificativa_transicao'))) {
    await knex.schema.table('base_instalada_ciclos', t => {
      t.text('justificativa_transicao').nullable().after('motivo_encerramento');
    });
  }
  if (!(await hasCol('ultimo_status_em'))) {
    await knex.schema.table('base_instalada_ciclos', t => {
      t.datetime('ultimo_status_em').nullable().after('justificativa_transicao');
    });
  }
  if (!(await hasCol('ultimo_status_por'))) {
    await knex.schema.table('base_instalada_ciclos', t => {
      t.integer('ultimo_status_por').unsigned().nullable().after('ultimo_status_em');
    });
  }

  // 3. Create ciclo_status_history table
  const exists = await knex.schema.hasTable('ciclo_status_history');
  if (!exists) {
    await knex.schema.createTable('ciclo_status_history', t => {
      t.increments('id').primary();
      t.integer('ciclo_id').unsigned().notNullable()
        .references('id').inTable('base_instalada_ciclos').onDelete('CASCADE');
      t.integer('business_unit_id').unsigned().notNullable()
        .references('business_unit_id').inTable('business_units').onDelete('CASCADE');
      t.string('status_anterior', 50).nullable();
      t.string('status_novo', 50).notNullable();
      t.string('motivo', 500).nullable();
      t.text('justificativa').nullable();
      t.integer('changed_by').unsigned().nullable()
        .references('id').inTable('users').onDelete('SET NULL');
      t.datetime('changed_at').notNullable().defaultTo(knex.fn.now());
      t.json('metadata_json').nullable();
      t.timestamps(true, true);

      t.index(['ciclo_id'], 'idx_csh_ciclo_id');
      t.index(['business_unit_id'], 'idx_csh_bu_id');
      t.index(['changed_at'], 'idx_csh_changed_at');
    });
  }
}

export async function down(knex: Knex): Promise<void> {
  await knex.schema.dropTableIfExists('ciclo_status_history');

  // Revert status enum (remove ENCERRADO)
  await knex.raw(`
    ALTER TABLE base_instalada_ciclos
    MODIFY COLUMN status ENUM(
      'PENDENTE','EM_IMPLANTACAO','ATIVO','EM_PROCESSO_DEVOLUCAO',
      'DEVOLVIDO','INATIVO','CANCELADO'
    ) NOT NULL DEFAULT 'PENDENTE'
  `);

  for (const col of [
    'data_ativacao','data_prevista_implantacao','data_solicitacao_devolucao',
    'data_devolucao','data_cancelamento','data_encerramento',
    'motivo_devolucao','motivo_cancelamento','motivo_encerramento',
    'justificativa_transicao','ultimo_status_em','ultimo_status_por',
  ]) {
    const has = await knex.schema.hasColumn('base_instalada_ciclos', col);
    if (has) {
      await knex.schema.table('base_instalada_ciclos', t => t.dropColumn(col));
    }
  }
}
