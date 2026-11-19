import type { Knex } from 'knex';

const TABLES = {
  CLIENTES: 'clientes',
  PROJETOS: 'projetos',
  CONTRATOS: 'contratos',
  CLIENTE_PROJETOS: 'cliente_projetos',
  CLIENTE_CONTRATOS: 'cliente_contratos',
  FABRICANTES: 'fabricantes',
  TECNOLOGIAS: 'tecnologias',
  TIPOS_ATIVO: 'tipos_ativo',
  MODELOS_ATIVO: 'modelos_ativo',
  ATIVOS: 'ativos',
  BASE_INSTALADA_CICLOS: 'base_instalada_ciclos',
  USER_PROJECT_ACCESS: 'user_project_access'
} as const;

function addStandardTimestamps(table: Knex.CreateTableBuilder): void {
  table.timestamps(true, true);
  table.timestamp('deleted_at').nullable();
}

async function addActiveKeyForSoftUnique(knex: Knex, tableName: string, columnName = 'active_unique_key'): Promise<void> {
  const hasColumn = await knex.schema.hasColumn(tableName, columnName);
  if (!hasColumn) {
    await knex.raw(
      `ALTER TABLE \`${tableName}\` ADD COLUMN \`${columnName}\` TINYINT GENERATED ALWAYS AS (CASE WHEN deleted_at IS NULL THEN 1 ELSE NULL END) STORED`
    );
  }
}

async function addCustomGeneratedKey(knex: Knex, tableName: string, columnName: string, expression: string): Promise<void> {
  const hasColumn = await knex.schema.hasColumn(tableName, columnName);
  if (!hasColumn) {
    await knex.raw(
      `ALTER TABLE \`${tableName}\` ADD COLUMN \`${columnName}\` TINYINT GENERATED ALWAYS AS (${expression}) STORED`
    );
  }
}

async function addIndexIfMissing(knex: Knex, tableName: string, indexName: string, columnsSql: string, unique = false): Promise<void> {
  const [rows] = await knex.raw(`SHOW INDEX FROM \`${tableName}\` WHERE Key_name = ?`, [indexName]);
  if (Array.isArray(rows) && rows.length > 0) {
    return;
  }
  const command = unique ? 'CREATE UNIQUE INDEX' : 'CREATE INDEX';
  await knex.raw(`${command} \`${indexName}\` ON \`${tableName}\` (${columnsSql})`);
}

async function addCheckConstraintIfSupported(knex: Knex, tableName: string, constraintName: string, expression: string): Promise<void> {
  try {
    const [rows] = await knex.raw(
      `SELECT CONSTRAINT_NAME
       FROM information_schema.TABLE_CONSTRAINTS
       WHERE TABLE_SCHEMA = DATABASE()
         AND TABLE_NAME = ?
         AND CONSTRAINT_NAME = ?`,
      [tableName, constraintName]
    );

    if (Array.isArray(rows) && rows.length > 0) {
      return;
    }

    await knex.raw(`ALTER TABLE \`${tableName}\` ADD CONSTRAINT \`${constraintName}\` CHECK (${expression})`);
  } catch (_err) {
    // Constraint checks can be unsupported/ignored in some MySQL versions.
    // Service-level validation will still enforce these rules in the next lot.
  }
}

export async function up(knex: Knex): Promise<void> {
  if (!(await knex.schema.hasTable(TABLES.CLIENTES))) {
    await knex.schema.createTable(TABLES.CLIENTES, (table) => {
      table.increments('id').primary();
      table.integer('business_unit_id').unsigned().notNullable().references('id').inTable('business_units');
      table.string('razao_social', 200).notNullable();
      table.string('nome_fantasia', 200).nullable();
      table.string('cnpj', 20).notNullable();
      table.string('endereco', 255).notNullable();
      table.string('codigo_terceiros', 80).nullable();
      table.enu('status', ['ATIVO', 'INATIVO']).notNullable().defaultTo('ATIVO');
      addStandardTimestamps(table);
    });
  }
  await addActiveKeyForSoftUnique(knex, TABLES.CLIENTES);
  await addIndexIfMissing(knex, TABLES.CLIENTES, 'idx_clientes_bu', '`business_unit_id`');
  await addIndexIfMissing(knex, TABLES.CLIENTES, 'idx_clientes_status', '`status`');
  await addIndexIfMissing(knex, TABLES.CLIENTES, 'idx_clientes_deleted_at', '`deleted_at`');
  await addIndexIfMissing(knex, TABLES.CLIENTES, 'idx_clientes_cnpj', '`cnpj`');
  await addIndexIfMissing(knex, TABLES.CLIENTES, 'ux_clientes_bu_cnpj_endereco_active', '`business_unit_id`, `cnpj`, `endereco`, `active_unique_key`', true);

  if (!(await knex.schema.hasTable(TABLES.PROJETOS))) {
    await knex.schema.createTable(TABLES.PROJETOS, (table) => {
      table.increments('id').primary();
      table.integer('business_unit_id').unsigned().notNullable().references('id').inTable('business_units');
      table.string('codigo_projeto', 80).notNullable();
      table.string('nome_projeto', 200).notNullable();
      table.text('descricao').nullable();
      table.string('segmento', 120).nullable();
      table.date('data_inicio').nullable();
      table.date('data_fim').nullable();
      table.enu('status', ['ATIVO', 'INATIVO', 'PAUSADO', 'ENCERRADO']).notNullable().defaultTo('ATIVO');
      addStandardTimestamps(table);
    });
  }
  await addActiveKeyForSoftUnique(knex, TABLES.PROJETOS);
  await addIndexIfMissing(knex, TABLES.PROJETOS, 'idx_projetos_bu', '`business_unit_id`');
  await addIndexIfMissing(knex, TABLES.PROJETOS, 'idx_projetos_status', '`status`');
  await addIndexIfMissing(knex, TABLES.PROJETOS, 'idx_projetos_deleted_at', '`deleted_at`');
  await addIndexIfMissing(knex, TABLES.PROJETOS, 'idx_projetos_codigo', '`codigo_projeto`');
  await addIndexIfMissing(knex, TABLES.PROJETOS, 'ux_projetos_bu_codigo_active', '`business_unit_id`, `codigo_projeto`, `active_unique_key`', true);
  await addCheckConstraintIfSupported(knex, TABLES.PROJETOS, 'chk_projetos_data_fim_ge_inicio', 'data_fim IS NULL OR data_inicio IS NULL OR data_fim >= data_inicio');

  if (!(await knex.schema.hasTable(TABLES.CONTRATOS))) {
    await knex.schema.createTable(TABLES.CONTRATOS, (table) => {
      table.increments('id').primary();
      table.integer('business_unit_id').unsigned().notNullable().references('id').inTable('business_units');
      table.integer('projeto_id').unsigned().notNullable().references('id').inTable(TABLES.PROJETOS);
      table.string('numero_contrato', 120).notNullable();
      table.enu('tipo', ['CONTRATO', 'ADITIVO']).notNullable().defaultTo('CONTRATO');
      table.text('descricao').nullable();
      table.date('data_inicio').nullable();
      table.date('data_fim').nullable();
      table.enu('status', ['ATIVO', 'INATIVO', 'ENCERRADO', 'CANCELADO']).notNullable().defaultTo('ATIVO');
      addStandardTimestamps(table);
    });
  }
  await addActiveKeyForSoftUnique(knex, TABLES.CONTRATOS);
  await addIndexIfMissing(knex, TABLES.CONTRATOS, 'idx_contratos_bu', '`business_unit_id`');
  await addIndexIfMissing(knex, TABLES.CONTRATOS, 'idx_contratos_projeto', '`projeto_id`');
  await addIndexIfMissing(knex, TABLES.CONTRATOS, 'idx_contratos_status', '`status`');
  await addIndexIfMissing(knex, TABLES.CONTRATOS, 'idx_contratos_deleted_at', '`deleted_at`');
  await addIndexIfMissing(knex, TABLES.CONTRATOS, 'idx_contratos_numero', '`numero_contrato`');
  await addIndexIfMissing(
    knex,
    TABLES.CONTRATOS,
    'ux_contratos_bu_projeto_numero_active',
    '`business_unit_id`, `projeto_id`, `numero_contrato`, `active_unique_key`',
    true
  );
  await addCheckConstraintIfSupported(knex, TABLES.CONTRATOS, 'chk_contratos_data_fim_ge_inicio', 'data_fim IS NULL OR data_inicio IS NULL OR data_fim >= data_inicio');

  if (!(await knex.schema.hasTable(TABLES.CLIENTE_PROJETOS))) {
    await knex.schema.createTable(TABLES.CLIENTE_PROJETOS, (table) => {
      table.increments('id').primary();
      table.integer('business_unit_id').unsigned().notNullable().references('id').inTable('business_units');
      table.integer('cliente_id').unsigned().notNullable().references('id').inTable(TABLES.CLIENTES);
      table.integer('projeto_id').unsigned().notNullable().references('id').inTable(TABLES.PROJETOS);
      table.boolean('ativo').notNullable().defaultTo(true);
      addStandardTimestamps(table);
    });
  }
  await addCustomGeneratedKey(
    knex,
    TABLES.CLIENTE_PROJETOS,
    'active_link_key',
    'CASE WHEN deleted_at IS NULL AND ativo = 1 THEN 1 ELSE NULL END'
  );
  await addIndexIfMissing(knex, TABLES.CLIENTE_PROJETOS, 'idx_cliente_projetos_bu', '`business_unit_id`');
  await addIndexIfMissing(knex, TABLES.CLIENTE_PROJETOS, 'idx_cliente_projetos_cliente', '`cliente_id`');
  await addIndexIfMissing(knex, TABLES.CLIENTE_PROJETOS, 'idx_cliente_projetos_projeto', '`projeto_id`');
  await addIndexIfMissing(knex, TABLES.CLIENTE_PROJETOS, 'idx_cliente_projetos_deleted_at', '`deleted_at`');
  await addIndexIfMissing(
    knex,
    TABLES.CLIENTE_PROJETOS,
    'ux_cliente_projetos_active',
    '`business_unit_id`, `cliente_id`, `projeto_id`, `active_link_key`',
    true
  );

  if (!(await knex.schema.hasTable(TABLES.CLIENTE_CONTRATOS))) {
    await knex.schema.createTable(TABLES.CLIENTE_CONTRATOS, (table) => {
      table.increments('id').primary();
      table.integer('business_unit_id').unsigned().notNullable().references('id').inTable('business_units');
      table.integer('cliente_id').unsigned().notNullable().references('id').inTable(TABLES.CLIENTES);
      table.integer('contrato_id').unsigned().notNullable().references('id').inTable(TABLES.CONTRATOS);
      table.boolean('ativo').notNullable().defaultTo(true);
      addStandardTimestamps(table);
    });
  }
  await addCustomGeneratedKey(
    knex,
    TABLES.CLIENTE_CONTRATOS,
    'active_link_key',
    'CASE WHEN deleted_at IS NULL AND ativo = 1 THEN 1 ELSE NULL END'
  );
  await addIndexIfMissing(knex, TABLES.CLIENTE_CONTRATOS, 'idx_cliente_contratos_bu', '`business_unit_id`');
  await addIndexIfMissing(knex, TABLES.CLIENTE_CONTRATOS, 'idx_cliente_contratos_cliente', '`cliente_id`');
  await addIndexIfMissing(knex, TABLES.CLIENTE_CONTRATOS, 'idx_cliente_contratos_contrato', '`contrato_id`');
  await addIndexIfMissing(knex, TABLES.CLIENTE_CONTRATOS, 'idx_cliente_contratos_deleted_at', '`deleted_at`');
  await addIndexIfMissing(
    knex,
    TABLES.CLIENTE_CONTRATOS,
    'ux_cliente_contratos_active',
    '`business_unit_id`, `cliente_id`, `contrato_id`, `active_link_key`',
    true
  );

  if (!(await knex.schema.hasTable(TABLES.FABRICANTES))) {
    await knex.schema.createTable(TABLES.FABRICANTES, (table) => {
      table.increments('id').primary();
      table.integer('business_unit_id').unsigned().notNullable().references('id').inTable('business_units');
      table.string('nome', 160).notNullable();
      table.enu('status', ['ATIVO', 'INATIVO']).notNullable().defaultTo('ATIVO');
      addStandardTimestamps(table);
    });
  }
  await addActiveKeyForSoftUnique(knex, TABLES.FABRICANTES);
  await addIndexIfMissing(knex, TABLES.FABRICANTES, 'idx_fabricantes_bu', '`business_unit_id`');
  await addIndexIfMissing(knex, TABLES.FABRICANTES, 'idx_fabricantes_status', '`status`');
  await addIndexIfMissing(knex, TABLES.FABRICANTES, 'idx_fabricantes_deleted_at', '`deleted_at`');
  await addIndexIfMissing(knex, TABLES.FABRICANTES, 'ux_fabricantes_bu_nome_active', '`business_unit_id`, `nome`, `active_unique_key`', true);

  if (!(await knex.schema.hasTable(TABLES.TECNOLOGIAS))) {
    await knex.schema.createTable(TABLES.TECNOLOGIAS, (table) => {
      table.increments('id').primary();
      table.integer('business_unit_id').unsigned().notNullable().references('id').inTable('business_units');
      table.string('nome', 160).notNullable();
      table.enu('status', ['ATIVO', 'INATIVO']).notNullable().defaultTo('ATIVO');
      addStandardTimestamps(table);
    });
  }
  await addActiveKeyForSoftUnique(knex, TABLES.TECNOLOGIAS);
  await addIndexIfMissing(knex, TABLES.TECNOLOGIAS, 'idx_tecnologias_bu', '`business_unit_id`');
  await addIndexIfMissing(knex, TABLES.TECNOLOGIAS, 'idx_tecnologias_status', '`status`');
  await addIndexIfMissing(knex, TABLES.TECNOLOGIAS, 'idx_tecnologias_deleted_at', '`deleted_at`');
  await addIndexIfMissing(knex, TABLES.TECNOLOGIAS, 'ux_tecnologias_bu_nome_active', '`business_unit_id`, `nome`, `active_unique_key`', true);

  if (!(await knex.schema.hasTable(TABLES.TIPOS_ATIVO))) {
    await knex.schema.createTable(TABLES.TIPOS_ATIVO, (table) => {
      table.increments('id').primary();
      table.integer('business_unit_id').unsigned().notNullable().references('id').inTable('business_units');
      table.string('nome', 160).notNullable();
      table.enu('status', ['ATIVO', 'INATIVO']).notNullable().defaultTo('ATIVO');
      addStandardTimestamps(table);
    });
  }
  await addActiveKeyForSoftUnique(knex, TABLES.TIPOS_ATIVO);
  await addIndexIfMissing(knex, TABLES.TIPOS_ATIVO, 'idx_tipos_ativo_bu', '`business_unit_id`');
  await addIndexIfMissing(knex, TABLES.TIPOS_ATIVO, 'idx_tipos_ativo_status', '`status`');
  await addIndexIfMissing(knex, TABLES.TIPOS_ATIVO, 'idx_tipos_ativo_deleted_at', '`deleted_at`');
  await addIndexIfMissing(knex, TABLES.TIPOS_ATIVO, 'ux_tipos_ativo_bu_nome_active', '`business_unit_id`, `nome`, `active_unique_key`', true);

  if (!(await knex.schema.hasTable(TABLES.MODELOS_ATIVO))) {
    await knex.schema.createTable(TABLES.MODELOS_ATIVO, (table) => {
      table.increments('id').primary();
      table.integer('business_unit_id').unsigned().notNullable().references('id').inTable('business_units');
      table.integer('fabricante_id').unsigned().notNullable().references('id').inTable(TABLES.FABRICANTES);
      table.integer('tecnologia_id').unsigned().notNullable().references('id').inTable(TABLES.TECNOLOGIAS);
      table.integer('tipo_ativo_id').unsigned().notNullable().references('id').inTable(TABLES.TIPOS_ATIVO);
      table.string('nome', 160).notNullable();
      table.text('descricao').nullable();
      table.enu('status', ['ATIVO', 'INATIVO']).notNullable().defaultTo('ATIVO');
      addStandardTimestamps(table);
    });
  }
  await addActiveKeyForSoftUnique(knex, TABLES.MODELOS_ATIVO);
  await addIndexIfMissing(knex, TABLES.MODELOS_ATIVO, 'idx_modelos_ativo_bu', '`business_unit_id`');
  await addIndexIfMissing(knex, TABLES.MODELOS_ATIVO, 'idx_modelos_ativo_fabricante', '`fabricante_id`');
  await addIndexIfMissing(knex, TABLES.MODELOS_ATIVO, 'idx_modelos_ativo_tecnologia', '`tecnologia_id`');
  await addIndexIfMissing(knex, TABLES.MODELOS_ATIVO, 'idx_modelos_ativo_tipo', '`tipo_ativo_id`');
  await addIndexIfMissing(knex, TABLES.MODELOS_ATIVO, 'idx_modelos_ativo_status', '`status`');
  await addIndexIfMissing(knex, TABLES.MODELOS_ATIVO, 'idx_modelos_ativo_deleted_at', '`deleted_at`');
  await addIndexIfMissing(
    knex,
    TABLES.MODELOS_ATIVO,
    'ux_modelos_ativo_bu_nome_active',
    '`business_unit_id`, `nome`, `active_unique_key`',
    true
  );

  if (!(await knex.schema.hasTable(TABLES.ATIVOS))) {
    await knex.schema.createTable(TABLES.ATIVOS, (table) => {
      table.increments('id').primary();
      table.integer('business_unit_id').unsigned().notNullable().references('id').inTable('business_units');
      table.string('codigo_terceiros', 120).nullable();
      table.string('descricao', 255).notNullable();
      table.string('numero_serie', 120).nullable();
      table.string('patrimonio', 120).nullable();
      table.integer('fabricante_id').unsigned().nullable().references('id').inTable(TABLES.FABRICANTES);
      table.integer('tecnologia_id').unsigned().nullable().references('id').inTable(TABLES.TECNOLOGIAS);
      table.integer('modelo_id').unsigned().nullable().references('id').inTable(TABLES.MODELOS_ATIVO);
      table.integer('tipo_ativo_id').unsigned().nullable().references('id').inTable(TABLES.TIPOS_ATIVO);
      table.enu('status', ['ATIVO', 'INATIVO', 'EM_MANUTENCAO', 'DESCARTADO']).notNullable().defaultTo('ATIVO');
      addStandardTimestamps(table);
    });
  }
  await addActiveKeyForSoftUnique(knex, TABLES.ATIVOS);
  await addIndexIfMissing(knex, TABLES.ATIVOS, 'idx_ativos_bu', '`business_unit_id`');
  await addIndexIfMissing(knex, TABLES.ATIVOS, 'idx_ativos_status', '`status`');
  await addIndexIfMissing(knex, TABLES.ATIVOS, 'idx_ativos_deleted_at', '`deleted_at`');
  await addIndexIfMissing(knex, TABLES.ATIVOS, 'idx_ativos_numero_serie', '`numero_serie`');
  await addIndexIfMissing(knex, TABLES.ATIVOS, 'idx_ativos_patrimonio', '`patrimonio`');
  await addIndexIfMissing(knex, TABLES.ATIVOS, 'ux_ativos_bu_numero_serie_active', '`business_unit_id`, `numero_serie`, `active_unique_key`', true);
  await addIndexIfMissing(knex, TABLES.ATIVOS, 'ux_ativos_bu_patrimonio_active', '`business_unit_id`, `patrimonio`, `active_unique_key`', true);

  if (!(await knex.schema.hasTable(TABLES.BASE_INSTALADA_CICLOS))) {
    await knex.schema.createTable(TABLES.BASE_INSTALADA_CICLOS, (table) => {
      table.increments('id').primary();
      table.integer('business_unit_id').unsigned().notNullable().references('id').inTable('business_units');
      table.string('ciclo_codigo', 120).notNullable().unique();
      table.integer('ativo_id').unsigned().notNullable().references('id').inTable(TABLES.ATIVOS);
      table.integer('cliente_id').unsigned().nullable().references('id').inTable(TABLES.CLIENTES);
      table.integer('projeto_id').unsigned().nullable().references('id').inTable(TABLES.PROJETOS);
      table.integer('contrato_id').unsigned().nullable().references('id').inTable(TABLES.CONTRATOS);
      table.string('id_pricing', 120).nullable();
      table.string('numero_serial_logico', 120).nullable();
      table.enu(
        'status',
        ['PENDENTE', 'EM_IMPLANTACAO', 'ATIVO', 'EM_PROCESSO_DEVOLUCAO', 'DEVOLVIDO', 'INATIVO', 'CANCELADO']
      ).notNullable().defaultTo('PENDENTE');
      table.enu('status_operacional', ['BACKUP', 'EM_MANUTENCAO', 'ALOCADO']).nullable();
      table.boolean('monitoramento').notNullable().defaultTo(false);
      table.string('motivo_monitoramento', 255).nullable();
      table.string('nf_saida', 120).nullable();
      table.text('xml_nf').nullable();
      table.string('nf_devolucao', 120).nullable();
      table.boolean('troca_tecnica').notNullable().defaultTo(false);
      table.integer('ciclo_substituto_id').unsigned().nullable().references('id').inTable(TABLES.BASE_INSTALADA_CICLOS);
      table.text('observacao').nullable();
      table.string('localizacao', 255).nullable();
      table.decimal('valor_amortizacao', 14, 2).nullable();
      table.integer('parcela_total').unsigned().nullable();
      table.integer('parcela_atual').unsigned().nullable();
      table.decimal('saldo_residual', 14, 2).nullable();
      table.date('data_inicio').notNullable();
      table.date('data_fim').nullable();
      table.enu('situacao', ['ATIVO', 'ENCERRADO']).notNullable().defaultTo('ATIVO');
      addStandardTimestamps(table);
    });
  }
  await addCustomGeneratedKey(
    knex,
    TABLES.BASE_INSTALADA_CICLOS,
    'single_active_cycle_key',
    'CASE WHEN deleted_at IS NULL AND situacao = \'ATIVO\' THEN 1 ELSE NULL END'
  );
  await addIndexIfMissing(knex, TABLES.BASE_INSTALADA_CICLOS, 'idx_base_instalada_ciclos_bu', '`business_unit_id`');
  await addIndexIfMissing(knex, TABLES.BASE_INSTALADA_CICLOS, 'idx_base_instalada_ciclos_ativo', '`ativo_id`');
  await addIndexIfMissing(knex, TABLES.BASE_INSTALADA_CICLOS, 'idx_base_instalada_ciclos_cliente', '`cliente_id`');
  await addIndexIfMissing(knex, TABLES.BASE_INSTALADA_CICLOS, 'idx_base_instalada_ciclos_projeto', '`projeto_id`');
  await addIndexIfMissing(knex, TABLES.BASE_INSTALADA_CICLOS, 'idx_base_instalada_ciclos_contrato', '`contrato_id`');
  await addIndexIfMissing(knex, TABLES.BASE_INSTALADA_CICLOS, 'idx_base_instalada_ciclos_status', '`status`');
  await addIndexIfMissing(knex, TABLES.BASE_INSTALADA_CICLOS, 'idx_base_instalada_ciclos_status_operacional', '`status_operacional`');
  await addIndexIfMissing(knex, TABLES.BASE_INSTALADA_CICLOS, 'idx_base_instalada_ciclos_situacao', '`situacao`');
  await addIndexIfMissing(knex, TABLES.BASE_INSTALADA_CICLOS, 'idx_base_instalada_ciclos_deleted_at', '`deleted_at`');
  await addIndexIfMissing(
    knex,
    TABLES.BASE_INSTALADA_CICLOS,
    'ux_base_instalada_single_active_cycle',
    '`ativo_id`, `single_active_cycle_key`',
    true
  );
  await addCheckConstraintIfSupported(
    knex,
    TABLES.BASE_INSTALADA_CICLOS,
    'chk_base_instalada_data_fim_ge_inicio',
    'data_fim IS NULL OR data_fim >= data_inicio'
  );

  if (!(await knex.schema.hasTable(TABLES.USER_PROJECT_ACCESS))) {
    await knex.schema.createTable(TABLES.USER_PROJECT_ACCESS, (table) => {
      table.increments('id').primary();
      table.integer('user_id').unsigned().notNullable().references('id').inTable('users');
      table.integer('business_unit_id').unsigned().notNullable().references('id').inTable('business_units');
      table.integer('projeto_id').unsigned().nullable().references('id').inTable(TABLES.PROJETOS);
      table.enu('access_type', ['GLOBAL_BU', 'PROJECT_RESTRICTED']).notNullable();
      table.boolean('ativo').notNullable().defaultTo(true);
      addStandardTimestamps(table);
    });
  }
  await addCustomGeneratedKey(
    knex,
    TABLES.USER_PROJECT_ACCESS,
    'active_link_key',
    'CASE WHEN deleted_at IS NULL AND ativo = 1 THEN 1 ELSE NULL END'
  );
  await addIndexIfMissing(knex, TABLES.USER_PROJECT_ACCESS, 'idx_user_project_access_user', '`user_id`');
  await addIndexIfMissing(knex, TABLES.USER_PROJECT_ACCESS, 'idx_user_project_access_bu', '`business_unit_id`');
  await addIndexIfMissing(knex, TABLES.USER_PROJECT_ACCESS, 'idx_user_project_access_projeto', '`projeto_id`');
  await addIndexIfMissing(knex, TABLES.USER_PROJECT_ACCESS, 'idx_user_project_access_access_type', '`access_type`');
  await addIndexIfMissing(knex, TABLES.USER_PROJECT_ACCESS, 'idx_user_project_access_deleted_at', '`deleted_at`');
  await addIndexIfMissing(
    knex,
    TABLES.USER_PROJECT_ACCESS,
    'ux_user_project_access_active',
    '`user_id`, `business_unit_id`, `projeto_id`, `access_type`, `active_link_key`',
    true
  );
  await addCheckConstraintIfSupported(
    knex,
    TABLES.USER_PROJECT_ACCESS,
    'chk_user_project_access_scope',
    '(access_type = \'GLOBAL_BU\' AND projeto_id IS NULL) OR (access_type = \'PROJECT_RESTRICTED\' AND projeto_id IS NOT NULL)'
  );
}

export async function down(knex: Knex): Promise<void> {
  await knex.schema.dropTableIfExists(TABLES.USER_PROJECT_ACCESS);
  await knex.schema.dropTableIfExists(TABLES.BASE_INSTALADA_CICLOS);
  await knex.schema.dropTableIfExists(TABLES.ATIVOS);
  await knex.schema.dropTableIfExists(TABLES.MODELOS_ATIVO);
  await knex.schema.dropTableIfExists(TABLES.TIPOS_ATIVO);
  await knex.schema.dropTableIfExists(TABLES.TECNOLOGIAS);
  await knex.schema.dropTableIfExists(TABLES.FABRICANTES);
  await knex.schema.dropTableIfExists(TABLES.CLIENTE_CONTRATOS);
  await knex.schema.dropTableIfExists(TABLES.CLIENTE_PROJETOS);
  await knex.schema.dropTableIfExists(TABLES.CONTRATOS);
  await knex.schema.dropTableIfExists(TABLES.PROJETOS);
  await knex.schema.dropTableIfExists(TABLES.CLIENTES);
}
