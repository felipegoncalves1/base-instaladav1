import type { Knex } from 'knex';

async function addIndexIfMissing(knex: Knex, tableName: string, indexName: string, columnsSql: string): Promise<void> {
  const [rows] = await knex.raw(`SHOW INDEX FROM \`${tableName}\` WHERE Key_name = ?`, [indexName]);
  if (Array.isArray(rows) && rows.length > 0) return;
  await knex.raw(`CREATE INDEX \`${indexName}\` ON \`${tableName}\` (${columnsSql})`);
}

export async function up(knex: Knex): Promise<void> {
  if (!(await knex.schema.hasTable('attachments'))) {
    await knex.schema.createTable('attachments', (table) => {
      table.increments('id').primary();
      table.integer('business_unit_id').unsigned().notNullable()
        .references('id').inTable('business_units').onDelete('RESTRICT');
      table.string('entity_type', 50).notNullable();  // 'CICLO', 'ATIVO', etc.
      table.integer('entity_id').unsigned().notNullable();
      table.string('category', 50).notNullable();     // 'NF_XML', 'NF_PDF', 'CARTA', 'COMPROVANTE', 'OUTRO'
      table.string('file_name', 255).notNullable();   // stored name (uuid-based)
      table.string('original_file_name', 255).notNullable();
      table.string('mime_type', 100).notNullable();
      table.integer('size_bytes').unsigned().notNullable();
      table.string('storage_path', 500).notNullable();
      table.string('file_url', 500).nullable();       // future: S3 URL
      table.string('checksum', 64).nullable();        // SHA-256 hex
      table.integer('uploaded_by').unsigned().notNullable()
        .references('id').inTable('users').onDelete('RESTRICT');
      table.timestamp('uploaded_at').notNullable().defaultTo(knex.fn.now());
      table.timestamp('deleted_at').nullable();
    });

    await addIndexIfMissing(knex, 'attachments', 'idx_att_entity', '`entity_type`, `entity_id`');
    await addIndexIfMissing(knex, 'attachments', 'idx_att_bu',     '`business_unit_id`');
    await addIndexIfMissing(knex, 'attachments', 'idx_att_deleted', '`deleted_at`');
    await addIndexIfMissing(knex, 'attachments', 'idx_att_category', '`category`');
  }
}

export async function down(knex: Knex): Promise<void> {
  await knex.schema.dropTableIfExists('attachments');
}
