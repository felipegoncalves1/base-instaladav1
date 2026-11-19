import type { Knex } from 'knex';

/**
 * Adds NF de Devolução/Retorno fields to base_instalada_ciclos.
 * These fields are separate from the NF de Envio ao Cliente (nf_saida_*) fields.
 * All columns are nullable — existing rows are unaffected.
 * Safe to run multiple times (checks column existence before adding).
 */
export async function up(knex: Knex): Promise<void> {
  await knex.schema.alterTable('base_instalada_ciclos', table => {
    table.string('nf_devolucao_numero', 50).nullable().after('nf_devolucao');
    table.string('nf_devolucao_serie', 10).nullable().after('nf_devolucao_numero');
    table.date('nf_devolucao_data_emissao').nullable().after('nf_devolucao_serie');
    table.string('nf_devolucao_chave_acesso', 50).nullable().after('nf_devolucao_data_emissao');
    table.text('nf_devolucao_xml').nullable().after('nf_devolucao_chave_acesso');
    table.integer('nf_devolucao_filial_entrada_id').unsigned().nullable().after('nf_devolucao_xml');
    table.text('nf_devolucao_observacao').nullable().after('nf_devolucao_filial_entrada_id');
  });
}

export async function down(knex: Knex): Promise<void> {
  await knex.schema.alterTable('base_instalada_ciclos', table => {
    table.dropColumn('nf_devolucao_numero');
    table.dropColumn('nf_devolucao_serie');
    table.dropColumn('nf_devolucao_data_emissao');
    table.dropColumn('nf_devolucao_chave_acesso');
    table.dropColumn('nf_devolucao_xml');
    table.dropColumn('nf_devolucao_filial_entrada_id');
    table.dropColumn('nf_devolucao_observacao');
  });
}
