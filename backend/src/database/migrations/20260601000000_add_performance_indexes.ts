import type { Knex } from 'knex';

async function safeCreateIndex(knex: Knex, sql: string): Promise<void> {
  try {
    await knex.raw(sql);
  } catch (e: any) {
    // Ignore "Duplicate key name" — index already exists
    if (e?.message?.includes('Duplicate key name') || e?.errno === 1061) return;
    throw e;
  }
}

/**
 * Adiciona índices de performance faltantes (idempotente via try-catch em duplicatas).
 */
export async function up(knex: Knex): Promise<void> {
  // audit_logs: queries de timeline/histórico fazem WHERE entity=? AND record_id=?
  await safeCreateIndex(knex, `CREATE INDEX idx_audit_logs_entity_record ON audit_logs (entity, record_id)`);
  await safeCreateIndex(knex, `CREATE INDEX idx_audit_logs_created_at ON audit_logs (created_at)`);
  await safeCreateIndex(knex, `CREATE INDEX idx_audit_logs_actor ON audit_logs (actor_user_id)`);

  // base_instalada_ciclos: ciclo_codigo é pesquisado frequentemente
  await safeCreateIndex(knex, `CREATE INDEX idx_bic_ciclo_codigo ON base_instalada_ciclos (ciclo_codigo)`);
  await safeCreateIndex(knex, `CREATE INDEX idx_bic_data_inicio ON base_instalada_ciclos (data_inicio)`);

  // ativos: busca por descricao
  await safeCreateIndex(knex, `CREATE INDEX idx_ativos_descricao ON ativos (descricao(100))`);

  // clientes: busca por razao_social
  await safeCreateIndex(knex, `CREATE INDEX idx_clientes_razao_social ON clientes (razao_social(100))`);

  // projetos: busca por nome
  await safeCreateIndex(knex, `CREATE INDEX idx_projetos_nome ON projetos (nome_projeto(100))`);
}

export async function down(knex: Knex): Promise<void> {
  const dropIdx = async (table: string, name: string) => {
    try { await knex.raw(`DROP INDEX ${name} ON ${table}`); } catch { /* ignore */ }
  };
  await dropIdx('audit_logs', 'idx_audit_logs_entity_record');
  await dropIdx('audit_logs', 'idx_audit_logs_created_at');
  await dropIdx('audit_logs', 'idx_audit_logs_actor');
  await dropIdx('base_instalada_ciclos', 'idx_bic_ciclo_codigo');
  await dropIdx('base_instalada_ciclos', 'idx_bic_data_inicio');
  await dropIdx('ativos', 'idx_ativos_descricao');
  await dropIdx('clientes', 'idx_clientes_razao_social');
  await dropIdx('projetos', 'idx_projetos_nome');
}
