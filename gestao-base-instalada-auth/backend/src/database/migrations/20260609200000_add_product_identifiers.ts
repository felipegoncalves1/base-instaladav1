import type { Knex } from 'knex';

async function addColumnIfMissing(knex: Knex, table: string, column: string, addFn: () => Promise<void>): Promise<void> {
  const has = await knex.schema.hasColumn(table, column);
  if (!has) await addFn();
}

async function addIndexIfMissing(knex: Knex, tableName: string, indexName: string, columnsSql: string): Promise<void> {
  const [rows] = await knex.raw(`SHOW INDEX FROM \`${tableName}\` WHERE Key_name = ?`, [indexName]);
  if (Array.isArray(rows) && rows.length > 0) return;
  await knex.raw(`CREATE INDEX \`${indexName}\` ON \`${tableName}\` (${columnsSql})`);
}

export async function up(knex: Knex): Promise<void> {
  // ── fabricantes ───────────────────────────────────────────────────────────
  await addColumnIfMissing(knex, 'fabricantes', 'codigo_terceiros', async () => {
    await knex.schema.alterTable('fabricantes', (table) => {
      table.string('codigo_terceiros', 120).nullable().after('nome');
    });
  });
  await addIndexIfMissing(knex, 'fabricantes', 'idx_fabricantes_codigo_terceiros', '`codigo_terceiros`');

  // ── tecnologias ───────────────────────────────────────────────────────────
  await addColumnIfMissing(knex, 'tecnologias', 'codigo_terceiros', async () => {
    await knex.schema.alterTable('tecnologias', (table) => {
      table.string('codigo_terceiros', 120).nullable().after('nome');
    });
  });
  await addIndexIfMissing(knex, 'tecnologias', 'idx_tecnologias_codigo_terceiros', '`codigo_terceiros`');

  // ── tipos_ativo ───────────────────────────────────────────────────────────
  await addColumnIfMissing(knex, 'tipos_ativo', 'codigo_terceiros', async () => {
    await knex.schema.alterTable('tipos_ativo', (table) => {
      table.string('codigo_terceiros', 120).nullable().after('nome');
    });
  });
  await addIndexIfMissing(knex, 'tipos_ativo', 'idx_tipos_ativo_codigo_terceiros', '`codigo_terceiros`');

  // ── modelos_ativo: part_number ────────────────────────────────────────────
  await addColumnIfMissing(knex, 'modelos_ativo', 'part_number', async () => {
    await knex.schema.alterTable('modelos_ativo', (table) => {
      table.string('part_number', 120).nullable().after('nome');
    });
  });
  await addIndexIfMissing(knex, 'modelos_ativo', 'idx_modelos_ativo_part_number', '`part_number`');

  // ── modelos_ativo: codigo_terceiros ────────────────────────────────────────
  await addColumnIfMissing(knex, 'modelos_ativo', 'codigo_terceiros', async () => {
    await knex.schema.alterTable('modelos_ativo', (table) => {
      table.string('codigo_terceiros', 120).nullable().after('part_number');
    });
  });
  await addIndexIfMissing(knex, 'modelos_ativo', 'idx_modelos_ativo_codigo_terceiros', '`codigo_terceiros`');

  // ── modelos_ativo: make tecnologia_id nullable ─────────────────────────────
  // MySQL: ALTER COLUMN to nullable requires re-specifying the full column definition
  const hasTecnologia = await knex.schema.hasColumn('modelos_ativo', 'tecnologia_id');
  if (hasTecnologia) {
    await knex.raw(
      `ALTER TABLE \`modelos_ativo\` MODIFY COLUMN \`tecnologia_id\` INT UNSIGNED NULL`
    );
    // Remove FK constraint and re-add as nullable FK (MySQL will keep the FK but nullable)
    // We just need the column to be nullable; FK allows NULL by default in MySQL.
  }
}

export async function down(knex: Knex): Promise<void> {
  // Remove added columns (reverse order)
  const modHasCT = await knex.schema.hasColumn('modelos_ativo', 'codigo_terceiros');
  if (modHasCT) {
    await knex.schema.alterTable('modelos_ativo', t => t.dropColumn('codigo_terceiros'));
  }

  const modHasPN = await knex.schema.hasColumn('modelos_ativo', 'part_number');
  if (modHasPN) {
    await knex.schema.alterTable('modelos_ativo', t => t.dropColumn('part_number'));
  }

  // Revert tecnologia_id to NOT NULL (only safe if no NULLs exist)
  const hasTec = await knex.schema.hasColumn('modelos_ativo', 'tecnologia_id');
  if (hasTec) {
    await knex.raw(
      `ALTER TABLE \`modelos_ativo\` MODIFY COLUMN \`tecnologia_id\` INT UNSIGNED NOT NULL`
    );
  }

  for (const table of ['fabricantes', 'tecnologias', 'tipos_ativo'] as const) {
    const has = await knex.schema.hasColumn(table, 'codigo_terceiros');
    if (has) {
      await knex.schema.alterTable(table, t => t.dropColumn('codigo_terceiros'));
    }
  }
}
