import type { Knex } from 'knex';

export async function up(knex: Knex): Promise<void> {
  // 1. roles
  await knex.schema.createTable('roles', (table) => {
    table.increments('id').primary();
    table.string('name', 50).notNullable().unique();
    table.string('description', 255).nullable();
    table.timestamps(true, true);
    table.timestamp('deleted_at').nullable();
  });

  // 2. permissions
  await knex.schema.createTable('permissions', (table) => {
    table.increments('id').primary();
    table.string('module_name', 50).notNullable().unique();
    table.string('description', 255).nullable();
    table.timestamps(true, true);
    table.timestamp('deleted_at').nullable();
  });

  // 3. role_permissions
  await knex.schema.createTable('role_permissions', (table) => {
    table.increments('id').primary();
    table.integer('role_id').unsigned().notNullable().references('id').inTable('roles').onDelete('CASCADE');
    table.integer('permission_id').unsigned().notNullable().references('id').inTable('permissions').onDelete('CASCADE');
    table.boolean('can_create').notNullable().defaultTo(false);
    table.boolean('can_read').notNullable().defaultTo(false);
    table.boolean('can_update').notNullable().defaultTo(false);
    table.boolean('can_delete').notNullable().defaultTo(false);
    table.timestamps(true, true);
    table.timestamp('deleted_at').nullable();
  });

  // 4. users
  await knex.schema.createTable('users', (table) => {
    table.increments('id').primary();
    table.string('name', 150).notNullable();
    table.string('email', 150).notNullable().unique();
    table.string('login', 50).notNullable().unique();
    table.string('password_hash', 255).nullable();
    table.string('password_salt', 255).nullable();
    table.enu('auth_type', ['local', 'ad']).notNullable().defaultTo('local');
    table.enu('status', ['PENDENTE', 'ATIVO', 'BLOQUEADO', 'INATIVO']).notNullable().defaultTo('PENDENTE');
    table.timestamps(true, true);
    table.timestamp('deleted_at').nullable();
  });

  // 5. business_units
  await knex.schema.createTable('business_units', (table) => {
    table.increments('id').primary();
    table.string('name', 100).notNullable();
    table.string('code', 20).notNullable().unique();
    table.timestamps(true, true);
    table.timestamp('deleted_at').nullable();
  });

  // 6. user_business_units
  await knex.schema.createTable('user_business_units', (table) => {
    table.increments('id').primary();
    table.integer('user_id').unsigned().notNullable().references('id').inTable('users').onDelete('CASCADE');
    table.integer('business_unit_id').unsigned().notNullable().references('id').inTable('business_units').onDelete('CASCADE');
    table.integer('role_id').unsigned().notNullable().references('id').inTable('roles').onDelete('CASCADE');
    table.timestamps(true, true);
    table.timestamp('deleted_at').nullable();
  });

  // 7. approval_requests
  await knex.schema.createTable('approval_requests', (table) => {
    table.increments('id').primary();
    table.integer('user_id').unsigned().notNullable().references('id').inTable('users').onDelete('CASCADE');
    table.enu('status', ['PENDENTE', 'APROVADO', 'REJEITADO']).notNullable().defaultTo('PENDENTE');
    table.timestamp('requested_at').defaultTo(knex.fn.now());
    table.integer('actioned_by').unsigned().nullable().references('id').inTable('users');
    table.timestamp('actioned_at').nullable();
    table.string('rejection_reason', 255).nullable();
  });

  // 8. approval_tokens
  await knex.schema.createTable('approval_tokens', (table) => {
    table.increments('id').primary();
    table.integer('request_id').unsigned().notNullable().references('id').inTable('approval_requests').onDelete('CASCADE');
    table.string('token', 255).notNullable().unique();
    table.timestamp('expires_at').notNullable();
    table.timestamp('used_at').nullable();
  });

  // 9. password_reset_tokens
  await knex.schema.createTable('password_reset_tokens', (table) => {
    table.increments('id').primary();
    table.integer('user_id').unsigned().notNullable().references('id').inTable('users').onDelete('CASCADE');
    table.string('token', 255).notNullable().unique();
    table.timestamp('expires_at').notNullable();
    table.timestamp('used_at').nullable();
  });

  // 10. refresh_tokens
  await knex.schema.createTable('refresh_tokens', (table) => {
    table.increments('id').primary();
    table.integer('user_id').unsigned().notNullable().references('id').inTable('users').onDelete('CASCADE');
    table.string('token_hash', 255).notNullable().unique();
    table.timestamp('expires_at').notNullable();
    table.string('ip_address', 45).nullable();
    table.string('user_agent', 255).nullable();
    table.timestamp('created_at').defaultTo(knex.fn.now());
  });

  // 11. system_configs
  await knex.schema.createTable('system_configs', (table) => {
    table.increments('id').primary();
    table.string('config_key', 50).notNullable().unique();
    table.text('config_value').notNullable();
    table.timestamps(true, true);
  });

  // 12. email_logs
  await knex.schema.createTable('email_logs', (table) => {
    table.increments('id').primary();
    table.string('recipient', 150).notNullable();
    table.string('subject', 150).notNullable();
    table.string('template_name', 50).notNullable();
    table.enu('sent_status', ['SUCCESS', 'FAILED']).notNullable();
    table.text('error_message').nullable();
    table.timestamp('sent_at').defaultTo(knex.fn.now());
  });

  // 13. audit_logs
  await knex.schema.createTable('audit_logs', (table) => {
    table.increments('id').primary();
    table.integer('actor_user_id').unsigned().nullable();
    table.integer('target_user_id').unsigned().nullable();
    table.string('action', 100).notNullable();
    table.string('entity', 50).notNullable();
    table.integer('record_id').nullable();
    table.enu('result', ['SUCCESS', 'ERROR']).notNullable();
    table.string('ip_address', 45).nullable();
    table.string('user_agent', 255).nullable();
    table.json('old_values').nullable();
    table.json('new_values').nullable();
    table.timestamp('created_at').defaultTo(knex.fn.now());
  });
}

export async function down(knex: Knex): Promise<void> {
  await knex.schema.dropTableIfExists('audit_logs');
  await knex.schema.dropTableIfExists('email_logs');
  await knex.schema.dropTableIfExists('system_configs');
  await knex.schema.dropTableIfExists('refresh_tokens');
  await knex.schema.dropTableIfExists('password_reset_tokens');
  await knex.schema.dropTableIfExists('approval_tokens');
  await knex.schema.dropTableIfExists('approval_requests');
  await knex.schema.dropTableIfExists('user_business_units');
  await knex.schema.dropTableIfExists('business_units');
  await knex.schema.dropTableIfExists('users');
  await knex.schema.dropTableIfExists('role_permissions');
  await knex.schema.dropTableIfExists('permissions');
  await knex.schema.dropTableIfExists('roles');
}
