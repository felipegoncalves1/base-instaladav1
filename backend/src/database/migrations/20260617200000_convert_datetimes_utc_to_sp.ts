import type { Knex } from 'knex';

/**
 * Converte colunas DATETIME de UTC para America/Sao_Paulo (UTC-3).
 *
 * TIMESTAMP columns são gerenciadas pelo MySQL via @@session.time_zone (configurado
 * no pool afterCreate) e não precisam de conversão de dados.
 *
 * Esta migration assume que os dados existentes estavam em UTC.
 * O down() reverte para UTC caso necessário.
 */

const DATETIME_COLUMN_NAMES = [
  'created_at', 'updated_at', 'deleted_at',
  'processed_at', 'actioned_at', 'requested_at',
  'performed_at', 'sent_at', 'next_retry_at',
  'last_seen_at', 'data_encerramento', 'data_cancelamento',
];

async function getDatetimeColumns(knex: Knex): Promise<Array<{ TABLE_NAME: string; COLUMN_NAME: string }>> {
  const [rows] = await knex.raw(`
    SELECT TABLE_NAME, COLUMN_NAME
    FROM information_schema.COLUMNS
    WHERE TABLE_SCHEMA = DATABASE()
      AND DATA_TYPE = 'datetime'
      AND COLUMN_NAME IN (${DATETIME_COLUMN_NAMES.map(() => '?').join(',')})
      AND TABLE_NAME NOT LIKE 'knex_%'
    ORDER BY TABLE_NAME, COLUMN_NAME
  `, DATETIME_COLUMN_NAMES);
  return rows as Array<{ TABLE_NAME: string; COLUMN_NAME: string }>;
}

export async function up(knex: Knex): Promise<void> {
  const cols = await getDatetimeColumns(knex);

  if (cols.length === 0) {
    console.log('  Nenhuma coluna DATETIME encontrada — nenhuma conversão necessária.');
    return;
  }

  console.log(`  Convertendo ${cols.length} coluna(s) DATETIME de UTC → America/Sao_Paulo...`);

  for (const { TABLE_NAME, COLUMN_NAME } of cols) {
    await knex.raw(`
      UPDATE \`${TABLE_NAME}\`
      SET \`${COLUMN_NAME}\` = CONVERT_TZ(\`${COLUMN_NAME}\`, '+00:00', '-03:00')
      WHERE \`${COLUMN_NAME}\` IS NOT NULL
    `);
    console.log(`    ✓ ${TABLE_NAME}.${COLUMN_NAME}`);
  }

  console.log('  Conversão concluída. Todos os registros futuros usarão -03:00 via pool afterCreate.');
}

export async function down(knex: Knex): Promise<void> {
  const cols = await getDatetimeColumns(knex);

  for (const { TABLE_NAME, COLUMN_NAME } of cols) {
    await knex.raw(`
      UPDATE \`${TABLE_NAME}\`
      SET \`${COLUMN_NAME}\` = CONVERT_TZ(\`${COLUMN_NAME}\`, '-03:00', '+00:00')
      WHERE \`${COLUMN_NAME}\` IS NOT NULL
    `);
  }
}
