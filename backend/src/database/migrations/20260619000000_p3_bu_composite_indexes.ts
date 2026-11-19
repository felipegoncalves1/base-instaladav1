import type { Knex } from 'knex';

/**
 * P3 — Performance, Indexação e Integridade do Banco de Dados
 *
 * Adiciona índices compostos por Business Unit em todas as tabelas
 * operacionais críticas. A migration é idempotente: cada índice
 * verifica com SHOW INDEX antes de criar.
 */

async function addIdx(
  knex: Knex,
  table: string,
  name: string,
  cols: string,
  unique = false,
): Promise<void> {
  const [rows] = await knex.raw(`SHOW INDEX FROM \`${table}\` WHERE Key_name = ?`, [name]);
  if (Array.isArray(rows) && rows.length > 0) return;
  const cmd = unique ? 'CREATE UNIQUE INDEX' : 'CREATE INDEX';
  await knex.raw(`${cmd} \`${name}\` ON \`${table}\` (${cols})`);
}

async function tableHasColumn(knex: Knex, table: string, col: string): Promise<boolean> {
  return knex.schema.hasColumn(table, col);
}

export async function up(knex: Knex): Promise<void> {

  // ── clientes ──────────────────────────────────────────────────────────────
  await addIdx(knex, 'clientes', 'idx_clientes_bu_status',          '`business_unit_id`, `status`');
  await addIdx(knex, 'clientes', 'idx_clientes_bu_cnpj',            '`business_unit_id`, `cnpj`');
  await addIdx(knex, 'clientes', 'idx_clientes_bu_razao_social',    '`business_unit_id`, `razao_social`(120)');
  if (await tableHasColumn(knex, 'clientes', 'codigo_terceiros')) {
    await addIdx(knex, 'clientes', 'idx_clientes_bu_codigo_terceiros', '`business_unit_id`, `codigo_terceiros`');
  }

  // ── projetos ──────────────────────────────────────────────────────────────
  await addIdx(knex, 'projetos', 'idx_projetos_bu_status',          '`business_unit_id`, `status`');
  await addIdx(knex, 'projetos', 'idx_projetos_bu_codigo_projeto',  '`business_unit_id`, `codigo_projeto`');
  await addIdx(knex, 'projetos', 'idx_projetos_bu_nome',            '`business_unit_id`, `nome_projeto`(120)');
  await addIdx(knex, 'projetos', 'idx_projetos_bu_data_inicio',     '`business_unit_id`, `data_inicio`');

  // ── cliente_projetos ──────────────────────────────────────────────────────
  // Tabela crítica para visibilidade da Base Instalada
  await addIdx(knex, 'cliente_projetos', 'idx_cp_bu_cliente',  '`business_unit_id`, `cliente_id`');
  await addIdx(knex, 'cliente_projetos', 'idx_cp_bu_projeto',  '`business_unit_id`, `projeto_id`');
  await addIdx(knex, 'cliente_projetos', 'idx_cp_bu_ativo',    '`business_unit_id`, `ativo`');

  // ── contratos ─────────────────────────────────────────────────────────────
  await addIdx(knex, 'contratos', 'idx_contratos_bu_status',     '`business_unit_id`, `status`');
  await addIdx(knex, 'contratos', 'idx_contratos_bu_numero',     '`business_unit_id`, `numero_contrato`');
  await addIdx(knex, 'contratos', 'idx_contratos_bu_tipo',       '`business_unit_id`, `tipo`');
  await addIdx(knex, 'contratos', 'idx_contratos_bu_data_inicio','`business_unit_id`, `data_inicio`');
  await addIdx(knex, 'contratos', 'idx_contratos_bu_data_fim',   '`business_unit_id`, `data_fim`');
  // Índice composto projeto dentro de BU — melhora JOIN de dossiê de contrato
  await addIdx(knex, 'contratos', 'idx_contratos_bu_projeto',    '`business_unit_id`, `projeto_id`');

  // ── localidades ───────────────────────────────────────────────────────────
  await addIdx(knex, 'localidades', 'idx_localidades_bu_cliente',     '`business_unit_id`, `cliente_id`');
  await addIdx(knex, 'localidades', 'idx_localidades_bu_status',      '`business_unit_id`, `status`');
  await addIdx(knex, 'localidades', 'idx_localidades_bu_cidade_estado','`business_unit_id`, `cidade`, `estado`');
  if (await tableHasColumn(knex, 'localidades', 'codigo_localidade')) {
    await addIdx(knex, 'localidades', 'idx_localidades_bu_codigo',    '`business_unit_id`, `codigo_localidade`');
  }
  if (await tableHasColumn(knex, 'localidades', 'codigo_terceiros')) {
    await addIdx(knex, 'localidades', 'idx_localidades_bu_codigo_terceiros', '`business_unit_id`, `codigo_terceiros`');
  }

  // ── fabricantes ───────────────────────────────────────────────────────────
  await addIdx(knex, 'fabricantes', 'idx_fabricantes_bu_nome',           '`business_unit_id`, `nome`(120)');
  if (await tableHasColumn(knex, 'fabricantes', 'codigo_terceiros')) {
    await addIdx(knex, 'fabricantes', 'idx_fabricantes_bu_codigo_terceiros', '`business_unit_id`, `codigo_terceiros`');
  }

  // ── tecnologias ───────────────────────────────────────────────────────────
  await addIdx(knex, 'tecnologias', 'idx_tecnologias_bu_nome',           '`business_unit_id`, `nome`(120)');
  if (await tableHasColumn(knex, 'tecnologias', 'codigo_terceiros')) {
    await addIdx(knex, 'tecnologias', 'idx_tecnologias_bu_codigo_terceiros', '`business_unit_id`, `codigo_terceiros`');
  }

  // ── tipos_ativo ───────────────────────────────────────────────────────────
  await addIdx(knex, 'tipos_ativo', 'idx_tipos_ativo_bu_nome',           '`business_unit_id`, `nome`(120)');
  if (await tableHasColumn(knex, 'tipos_ativo', 'codigo_terceiros')) {
    await addIdx(knex, 'tipos_ativo', 'idx_tipos_ativo_bu_codigo_terceiros', '`business_unit_id`, `codigo_terceiros`');
  }

  // ── modelos_ativo ─────────────────────────────────────────────────────────
  await addIdx(knex, 'modelos_ativo', 'idx_modelos_bu_fabricante',        '`business_unit_id`, `fabricante_id`');
  await addIdx(knex, 'modelos_ativo', 'idx_modelos_bu_tipo',              '`business_unit_id`, `tipo_ativo_id`');
  await addIdx(knex, 'modelos_ativo', 'idx_modelos_bu_nome',              '`business_unit_id`, `nome`(120)');
  if (await tableHasColumn(knex, 'modelos_ativo', 'tecnologia_id')) {
    await addIdx(knex, 'modelos_ativo', 'idx_modelos_bu_tecnologia',      '`business_unit_id`, `tecnologia_id`');
  }
  if (await tableHasColumn(knex, 'modelos_ativo', 'part_number')) {
    await addIdx(knex, 'modelos_ativo', 'idx_modelos_bu_part_number',     '`business_unit_id`, `part_number`');
  }
  if (await tableHasColumn(knex, 'modelos_ativo', 'codigo_terceiros')) {
    await addIdx(knex, 'modelos_ativo', 'idx_modelos_bu_codigo_terceiros','`business_unit_id`, `codigo_terceiros`');
  }

  // ── ativos ────────────────────────────────────────────────────────────────
  // Composite indexes para queries BU + campo — evitam full-scan em tabelas grandes
  await addIdx(knex, 'ativos', 'idx_ativos_bu_status',          '`business_unit_id`, `status`');
  await addIdx(knex, 'ativos', 'idx_ativos_bu_created_at',      '`business_unit_id`, `created_at`');
  if (await tableHasColumn(knex, 'ativos', 'modelo_id')) {
    await addIdx(knex, 'ativos', 'idx_ativos_bu_modelo',        '`business_unit_id`, `modelo_id`');
  }
  if (await tableHasColumn(knex, 'ativos', 'codigo_terceiros')) {
    await addIdx(knex, 'ativos', 'idx_ativos_bu_codigo_terceiros', '`business_unit_id`, `codigo_terceiros`');
  }
  // Composite BU + número de série — melhora busca de ativo na BU sem tocar no unique parcial
  await addIdx(knex, 'ativos', 'idx_ativos_bu_numero_serie',    '`business_unit_id`, `numero_serie`');
  await addIdx(knex, 'ativos', 'idx_ativos_bu_patrimonio',      '`business_unit_id`, `patrimonio`');
  if (await tableHasColumn(knex, 'ativos', 'numero_serie_logico')) {
    await addIdx(knex, 'ativos', 'idx_ativos_bu_numero_serie_logico', '`business_unit_id`, `numero_serie_logico`');
  }

  // ── base_instalada_ciclos — tabela mais crítica ────────────────────────────
  // Consultas principais: BU+status, BU+projeto+status, BU+ativo+status (dashboard/listagem)
  await addIdx(knex, 'base_instalada_ciclos', 'idx_ciclos_bu_status',           '`business_unit_id`, `status`');
  await addIdx(knex, 'base_instalada_ciclos', 'idx_ciclos_bu_projeto',          '`business_unit_id`, `projeto_id`');
  await addIdx(knex, 'base_instalada_ciclos', 'idx_ciclos_bu_cliente',          '`business_unit_id`, `cliente_id`');
  await addIdx(knex, 'base_instalada_ciclos', 'idx_ciclos_bu_contrato',         '`business_unit_id`, `contrato_id`');
  await addIdx(knex, 'base_instalada_ciclos', 'idx_ciclos_bu_ativo',            '`business_unit_id`, `ativo_id`');
  await addIdx(knex, 'base_instalada_ciclos', 'idx_ciclos_bu_data_inicio',      '`business_unit_id`, `data_inicio`');
  await addIdx(knex, 'base_instalada_ciclos', 'idx_ciclos_bu_data_fim',         '`business_unit_id`, `data_fim`');
  await addIdx(knex, 'base_instalada_ciclos', 'idx_ciclos_bu_created_at',       '`business_unit_id`, `created_at`');
  // Compostos triplos — queries de dashboard e filtragem por status dentro de BU
  await addIdx(knex, 'base_instalada_ciclos', 'idx_ciclos_bu_projeto_status',   '`business_unit_id`, `projeto_id`, `status`');
  await addIdx(knex, 'base_instalada_ciclos', 'idx_ciclos_bu_cliente_status',   '`business_unit_id`, `cliente_id`, `status`');
  await addIdx(knex, 'base_instalada_ciclos', 'idx_ciclos_bu_contrato_status',  '`business_unit_id`, `contrato_id`, `status`');
  await addIdx(knex, 'base_instalada_ciclos', 'idx_ciclos_bu_ativo_status',     '`business_unit_id`, `ativo_id`, `status`');
  // Localidade
  if (await tableHasColumn(knex, 'base_instalada_ciclos', 'localidade_id')) {
    await addIdx(knex, 'base_instalada_ciclos', 'idx_ciclos_bu_localidade',     '`business_unit_id`, `localidade_id`');
  }
  // Integration import
  if (await tableHasColumn(knex, 'base_instalada_ciclos', 'integration_import_id')) {
    await addIdx(knex, 'base_instalada_ciclos', 'idx_ciclos_bu_integration_import', '`business_unit_id`, `integration_import_id`');
  }

  // ── integration_imports ───────────────────────────────────────────────────
  // idx_imports_bu_flow_status já existe; adicionar BU solo e BU+created_at
  await addIdx(knex, 'integration_imports', 'idx_imports_bu',            '`business_unit_id`');
  await addIdx(knex, 'integration_imports', 'idx_imports_bu_status',     '`business_unit_id`, `status`');
  await addIdx(knex, 'integration_imports', 'idx_imports_bu_created_at', '`business_unit_id`, `created_at`');

  // ── escopo_contratado_itens ───────────────────────────────────────────────
  // Índices adicionais para contrato, localidade e modelo por BU
  await addIdx(knex, 'escopo_contratado_itens', 'idx_esc_bu_contrato',   '`business_unit_id`, `contrato_id`');
  await addIdx(knex, 'escopo_contratado_itens', 'idx_esc_bu_localidade', '`business_unit_id`, `localidade_id`');
  await addIdx(knex, 'escopo_contratado_itens', 'idx_esc_bu_modelo',     '`business_unit_id`, `modelo_ativo_id`');
  await addIdx(knex, 'escopo_contratado_itens', 'idx_esc_bu_status',     '`business_unit_id`, `status`');

  // ── integration_logs ──────────────────────────────────────────────────────
  // idx_intlog_bu_flow já existe; adicionar compostos úteis
  await addIdx(knex, 'integration_logs', 'idx_intlog_bu',             '`business_unit_id`');
  await addIdx(knex, 'integration_logs', 'idx_intlog_bu_status',      '`business_unit_id`, `status`');
  await addIdx(knex, 'integration_logs', 'idx_intlog_bu_created_at',  '`business_unit_id`, `created_at`');
  if (await tableHasColumn(knex, 'integration_logs', 'correlation_id')) {
    await addIdx(knex, 'integration_logs', 'idx_intlog_bu_correlation', '`business_unit_id`, `correlation_id`');
  }

  // ── domain_events ─────────────────────────────────────────────────────────
  // idx_de_bu, idx_de_event_type etc já existem individuais; adicionar compostos BU
  await addIdx(knex, 'domain_events', 'idx_de_bu_event_type',     '`business_unit_id`, `event_type`');
  await addIdx(knex, 'domain_events', 'idx_de_bu_aggregate',      '`business_unit_id`, `aggregate_type`, `aggregate_id`');
  await addIdx(knex, 'domain_events', 'idx_de_bu_created_at',     '`business_unit_id`, `created_at`');
  await addIdx(knex, 'domain_events', 'idx_de_bu_correlation',    '`business_unit_id`, `correlation_id`');

  // ── audit_logs ────────────────────────────────────────────────────────────
  // idx_audit_logs_bu já existe; adicionar compostos
  await addIdx(knex, 'audit_logs', 'idx_audit_logs_bu_entity',      '`business_unit_id`, `entity`');
  await addIdx(knex, 'audit_logs', 'idx_audit_logs_bu_entity_record','`business_unit_id`, `entity`, `record_id`');
  await addIdx(knex, 'audit_logs', 'idx_audit_logs_bu_user',         '`business_unit_id`, `actor_user_id`');
  await addIdx(knex, 'audit_logs', 'idx_audit_logs_bu_action',       '`business_unit_id`, `action`');
  await addIdx(knex, 'audit_logs', 'idx_audit_logs_bu_created_at',   '`business_unit_id`, `created_at`');
  if (await tableHasColumn(knex, 'audit_logs', 'correlation_id')) {
    await addIdx(knex, 'audit_logs', 'idx_audit_logs_bu_correlation', '`business_unit_id`, `correlation_id`');
  }
}

export async function down(knex: Knex): Promise<void> {
  const dropIdx = async (table: string, name: string) => {
    try { await knex.raw(`DROP INDEX \`${name}\` ON \`${table}\``); } catch { /* ignore if not exists */ }
  };

  // clientes
  await dropIdx('clientes', 'idx_clientes_bu_status');
  await dropIdx('clientes', 'idx_clientes_bu_cnpj');
  await dropIdx('clientes', 'idx_clientes_bu_razao_social');
  await dropIdx('clientes', 'idx_clientes_bu_codigo_terceiros');

  // projetos
  await dropIdx('projetos', 'idx_projetos_bu_status');
  await dropIdx('projetos', 'idx_projetos_bu_codigo_projeto');
  await dropIdx('projetos', 'idx_projetos_bu_nome');
  await dropIdx('projetos', 'idx_projetos_bu_data_inicio');

  // cliente_projetos
  await dropIdx('cliente_projetos', 'idx_cp_bu_cliente');
  await dropIdx('cliente_projetos', 'idx_cp_bu_projeto');
  await dropIdx('cliente_projetos', 'idx_cp_bu_ativo');

  // contratos
  await dropIdx('contratos', 'idx_contratos_bu_status');
  await dropIdx('contratos', 'idx_contratos_bu_numero');
  await dropIdx('contratos', 'idx_contratos_bu_tipo');
  await dropIdx('contratos', 'idx_contratos_bu_data_inicio');
  await dropIdx('contratos', 'idx_contratos_bu_data_fim');
  await dropIdx('contratos', 'idx_contratos_bu_projeto');

  // localidades
  await dropIdx('localidades', 'idx_localidades_bu_cliente');
  await dropIdx('localidades', 'idx_localidades_bu_status');
  await dropIdx('localidades', 'idx_localidades_bu_cidade_estado');
  await dropIdx('localidades', 'idx_localidades_bu_codigo');
  await dropIdx('localidades', 'idx_localidades_bu_codigo_terceiros');

  // fabricantes
  await dropIdx('fabricantes', 'idx_fabricantes_bu_nome');
  await dropIdx('fabricantes', 'idx_fabricantes_bu_codigo_terceiros');

  // tecnologias
  await dropIdx('tecnologias', 'idx_tecnologias_bu_nome');
  await dropIdx('tecnologias', 'idx_tecnologias_bu_codigo_terceiros');

  // tipos_ativo
  await dropIdx('tipos_ativo', 'idx_tipos_ativo_bu_nome');
  await dropIdx('tipos_ativo', 'idx_tipos_ativo_bu_codigo_terceiros');

  // modelos_ativo
  await dropIdx('modelos_ativo', 'idx_modelos_bu_fabricante');
  await dropIdx('modelos_ativo', 'idx_modelos_bu_tipo');
  await dropIdx('modelos_ativo', 'idx_modelos_bu_nome');
  await dropIdx('modelos_ativo', 'idx_modelos_bu_tecnologia');
  await dropIdx('modelos_ativo', 'idx_modelos_bu_part_number');
  await dropIdx('modelos_ativo', 'idx_modelos_bu_codigo_terceiros');

  // ativos
  await dropIdx('ativos', 'idx_ativos_bu_status');
  await dropIdx('ativos', 'idx_ativos_bu_created_at');
  await dropIdx('ativos', 'idx_ativos_bu_modelo');
  await dropIdx('ativos', 'idx_ativos_bu_codigo_terceiros');
  await dropIdx('ativos', 'idx_ativos_bu_numero_serie');
  await dropIdx('ativos', 'idx_ativos_bu_patrimonio');
  await dropIdx('ativos', 'idx_ativos_bu_numero_serie_logico');

  // base_instalada_ciclos
  await dropIdx('base_instalada_ciclos', 'idx_ciclos_bu_status');
  await dropIdx('base_instalada_ciclos', 'idx_ciclos_bu_projeto');
  await dropIdx('base_instalada_ciclos', 'idx_ciclos_bu_cliente');
  await dropIdx('base_instalada_ciclos', 'idx_ciclos_bu_contrato');
  await dropIdx('base_instalada_ciclos', 'idx_ciclos_bu_ativo');
  await dropIdx('base_instalada_ciclos', 'idx_ciclos_bu_data_inicio');
  await dropIdx('base_instalada_ciclos', 'idx_ciclos_bu_data_fim');
  await dropIdx('base_instalada_ciclos', 'idx_ciclos_bu_created_at');
  await dropIdx('base_instalada_ciclos', 'idx_ciclos_bu_projeto_status');
  await dropIdx('base_instalada_ciclos', 'idx_ciclos_bu_cliente_status');
  await dropIdx('base_instalada_ciclos', 'idx_ciclos_bu_contrato_status');
  await dropIdx('base_instalada_ciclos', 'idx_ciclos_bu_ativo_status');
  await dropIdx('base_instalada_ciclos', 'idx_ciclos_bu_localidade');
  await dropIdx('base_instalada_ciclos', 'idx_ciclos_bu_integration_import');

  // integration_imports
  await dropIdx('integration_imports', 'idx_imports_bu');
  await dropIdx('integration_imports', 'idx_imports_bu_status');
  await dropIdx('integration_imports', 'idx_imports_bu_created_at');

  // escopo_contratado_itens
  await dropIdx('escopo_contratado_itens', 'idx_esc_bu_contrato');
  await dropIdx('escopo_contratado_itens', 'idx_esc_bu_localidade');
  await dropIdx('escopo_contratado_itens', 'idx_esc_bu_modelo');
  await dropIdx('escopo_contratado_itens', 'idx_esc_bu_status');

  // integration_logs
  await dropIdx('integration_logs', 'idx_intlog_bu');
  await dropIdx('integration_logs', 'idx_intlog_bu_status');
  await dropIdx('integration_logs', 'idx_intlog_bu_created_at');
  await dropIdx('integration_logs', 'idx_intlog_bu_correlation');

  // domain_events
  await dropIdx('domain_events', 'idx_de_bu_event_type');
  await dropIdx('domain_events', 'idx_de_bu_aggregate');
  await dropIdx('domain_events', 'idx_de_bu_created_at');
  await dropIdx('domain_events', 'idx_de_bu_correlation');

  // audit_logs
  await dropIdx('audit_logs', 'idx_audit_logs_bu_entity');
  await dropIdx('audit_logs', 'idx_audit_logs_bu_entity_record');
  await dropIdx('audit_logs', 'idx_audit_logs_bu_user');
  await dropIdx('audit_logs', 'idx_audit_logs_bu_action');
  await dropIdx('audit_logs', 'idx_audit_logs_bu_created_at');
  await dropIdx('audit_logs', 'idx_audit_logs_bu_correlation');
}
