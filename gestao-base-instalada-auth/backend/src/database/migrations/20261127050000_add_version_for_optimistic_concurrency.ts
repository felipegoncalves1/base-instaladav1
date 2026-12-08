import type { Knex } from 'knex';

/**
 * Concorrência otimista (conflito de edição): `version` em cada cadastro editável.
 * O UPDATE só grava se a versão enviada pela tela ainda for a atual (e soma 1);
 * se outra pessoa salvou antes, a API responde 409 CONCURRENCY_CONFLICT.
 * Linhas existentes começam em 0. Ver backend/src/utils/concurrency.ts.
 */
const TABLES = ['clientes', 'ativos', 'contratos', 'projetos', 'filiais', 'localidades', 'base_instalada_ciclos'];

export async function up(knex: Knex): Promise<void> {
  for (const table of TABLES) {
    if (!(await knex.schema.hasColumn(table, 'version'))) {
      await knex.schema.alterTable(table, (t) => {
        t.integer('version').unsigned().notNullable().defaultTo(0);
      });
    }
  }
}

export async function down(knex: Knex): Promise<void> {
  for (const table of TABLES) {
    if (await knex.schema.hasColumn(table, 'version')) {
      await knex.schema.alterTable(table, (t) => {
        t.dropColumn('version');
      });
    }
  }
}
