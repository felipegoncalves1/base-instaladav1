import type { Knex } from 'knex';

/**
 * Correções de DADOS (sem mudança de estrutura):
 *  1. refresh_tokens: o hash passou a ser "sha256:<hex>" do token inteiro (antes bcrypt,
 *     que só lia 72 bytes). Os registros antigos ("$2…") já não casam com nenhum token;
 *     aqui eles são apagados. Efeito: quem estava logado entra de novo uma vez.
 *  2. filiais.cnpj: passa a ser gravado sem máscara (como clientes e localidades).
 *     Converte os registros antigos ("12.345.678/0001-90" → "12345678000190").
 * Funções usadas (REPLACE, UPPER) existem em MySQL, SQL Server e Postgres.
 */
export async function up(knex: Knex): Promise<void> {
  await knex('refresh_tokens').where('token_hash', 'like', '$2%').del();

  await knex('filiais')
    .whereNotNull('cnpj')
    .update({
      cnpj: knex.raw("UPPER(REPLACE(REPLACE(REPLACE(REPLACE(cnpj, '.', ''), '-', ''), '/', ''), ' ', ''))"),
    });
}

export async function down(): Promise<void> {
  // Sem volta: tokens antigos eram inseguros e a máscara do CNPJ é só apresentação.
}
