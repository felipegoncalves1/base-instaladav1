import type { Knex } from 'knex';

/**
 * Troca de senha obrigatória no primeiro acesso (contas locais).
 *
 * users.must_change_password = true quando a senha da conta foi definida por outra pessoa:
 *  - administrador cria um usuário local com senha (POST /users → senha provisória).
 *  - (futuro) administrador redefine a senha de alguém: hoje não existe esse fluxo; quem
 *    criar deve marcar a coluna e revogar os refresh tokens da conta.
 * Não marcam: autocadastro (/auth/register — a pessoa escolheu a senha), recuperação por
 * e-mail (/auth/reset-password) e contas de rede (AD), que não têm senha local.
 *
 * Volta a false quando a pessoa troca a senha (PUT /auth/me/password ou
 * POST /auth/login/change-password). Contas existentes começam em false.
 */
export async function up(knex: Knex): Promise<void> {
  if (!(await knex.schema.hasColumn('users', 'must_change_password'))) {
    await knex.schema.alterTable('users', (t) => {
      t.boolean('must_change_password').notNullable().defaultTo(false);
    });
  }
}

export async function down(knex: Knex): Promise<void> {
  if (await knex.schema.hasColumn('users', 'must_change_password')) {
    await knex.schema.alterTable('users', (t) => {
      t.dropColumn('must_change_password');
    });
  }
}
