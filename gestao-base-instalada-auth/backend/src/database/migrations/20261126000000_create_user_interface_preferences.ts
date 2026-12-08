import type { Knex } from 'knex';

/**
 * Personalização da conta (perfil do usuário):
 *  - user_preferences: posição do menu (lateral | topo), tema (claro | escuro | sistema) e cor do menu.
 *  - user_profile_photos: foto do perfil (avatar), já recortada e reduzida no navegador (256 × 256, até 200 KB).
 *
 * Uma linha por usuário em cada tabela (user_id é a chave primária). Sem linha = padrão
 * (menu lateral, tema claro, cor verde; avatar com a inicial do nome).
 * A cor do menu fica em texto (validada na aplicação) para novas cores não exigirem migração.
 */
export async function up(knex: Knex): Promise<void> {
  if (!(await knex.schema.hasTable('user_preferences'))) {
    await knex.schema.createTable('user_preferences', (t) => {
      t.integer('user_id').unsigned().primary();
      t.foreign('user_id').references('users.id').onDelete('CASCADE');
      t.enu('menu_layout', ['side', 'top']).notNullable().defaultTo('side');
      t.enu('theme', ['light', 'dark', 'system']).notNullable().defaultTo('light');
      t.string('menu_color', 20).notNullable().defaultTo('verde');
      t.timestamps(true, true);
    });
  }

  if (!(await knex.schema.hasTable('user_profile_photos'))) {
    await knex.schema.createTable('user_profile_photos', (t) => {
      t.integer('user_id').unsigned().primary();
      t.foreign('user_id').references('users.id').onDelete('CASCADE');
      t.string('mime_type', 30).notNullable();
      t.specificType('content', 'MEDIUMBLOB').notNullable();
      t.integer('size_bytes').unsigned().notNullable();
      // Muda a cada envio: o navegador guarda a imagem e busca de novo só quando a foto muda.
      t.string('version', 40).notNullable();
      t.timestamps(true, true);
    });
  }
}

export async function down(knex: Knex): Promise<void> {
  await knex.schema.dropTableIfExists('user_profile_photos');
  await knex.schema.dropTableIfExists('user_preferences');
}
