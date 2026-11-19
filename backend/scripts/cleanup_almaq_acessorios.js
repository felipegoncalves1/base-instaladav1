'use strict';
// cleanup_almaq_acessorios.js
// Soft-deleta ativos da ALMAQ (BU 7234) com numero_serie = '#AUTO_...'
// (acessórios/consumáveis sem série real) e seus ciclos associados.
//
// Uso:
//   node scripts/cleanup_almaq_acessorios.js --dry-run
//   node scripts/cleanup_almaq_acessorios.js

const mysql  = require('mysql2/promise');
const NOW    = new Date().toISOString().slice(0, 19).replace('T', ' ');
const DRY    = process.argv.includes('--dry-run');

const DB = {
  host: '10.10.10.166', port: 3306, user: 'admin',
  password: '3Us0u4l3nd4@', database: 'base_instalada_auth', charset: 'utf8mb4',
};

const ALMAQ_BU = 7234;

async function main() {
  console.log(`\n${'═'.repeat(60)}`);
  console.log(`  Cleanup ALMAQ Acessórios — ${DRY ? 'DRY RUN' : 'LIVE'}`);
  console.log(`${'═'.repeat(60)}\n`);

  const conn = await mysql.createConnection(DB);
  console.log('✔ Conectado.\n');

  try {
    // Contar ativos #AUTO_ da ALMAQ
    const [[{ n: totalAuto }]] = await conn.execute(
      "SELECT COUNT(*) as n FROM ativos WHERE business_unit_id = ? AND numero_serie LIKE '#AUTO_%' AND deleted_at IS NULL",
      [ALMAQ_BU]
    );
    console.log(`Ativos ALMAQ com série #AUTO_ (acessórios): ${totalAuto.toLocaleString('pt-BR')}`);

    // Buscar IDs desses ativos
    const [autoAtivos] = await conn.execute(
      "SELECT id FROM ativos WHERE business_unit_id = ? AND numero_serie LIKE '#AUTO_%' AND deleted_at IS NULL",
      [ALMAQ_BU]
    );
    const ativoIds = autoAtivos.map(a => a.id);

    if (!ativoIds.length) {
      console.log('Nenhum ativo #AUTO_ encontrado. Nada a fazer.');
      return;
    }

    // Ciclos desses ativos
    const chunkSize = 1000;
    let ciclosTotal = 0;

    for (let i = 0; i < ativoIds.length; i += chunkSize) {
      const chunk  = ativoIds.slice(i, i + chunkSize);
      const marks  = chunk.map(() => '?').join(',');
      const [[{ n }]] = await conn.execute(
        `SELECT COUNT(*) as n FROM base_instalada_ciclos WHERE ativo_id IN (${marks}) AND deleted_at IS NULL`,
        chunk
      );
      ciclosTotal += Number(n);
    }
    console.log(`Ciclos associados a esses ativos: ${ciclosTotal.toLocaleString('pt-BR')}`);

    if (DRY) {
      console.log('\n(DRY RUN — nenhuma alteração será gravada)');
      return;
    }

    // Soft-delete ciclos em chunks
    let ciclosDeletedTotal = 0;
    for (let i = 0; i < ativoIds.length; i += chunkSize) {
      const chunk = ativoIds.slice(i, i + chunkSize);
      const marks = chunk.map(() => '?').join(',');
      const [res] = await conn.execute(
        `UPDATE base_instalada_ciclos SET deleted_at = ? WHERE ativo_id IN (${marks}) AND deleted_at IS NULL`,
        [NOW, ...chunk]
      );
      ciclosDeletedTotal += res.affectedRows;
      if ((i / chunkSize) % 5 === 0) {
        process.stdout.write(`\r  Ciclos deletados: ${ciclosDeletedTotal.toLocaleString('pt-BR')}...`);
      }
    }
    console.log(`\r  Ciclos soft-deleted: ${ciclosDeletedTotal.toLocaleString('pt-BR')}           `);

    // Soft-delete ativos em chunks
    let ativosDeletedTotal = 0;
    for (let i = 0; i < ativoIds.length; i += chunkSize) {
      const chunk = ativoIds.slice(i, i + chunkSize);
      const marks = chunk.map(() => '?').join(',');
      const [res] = await conn.execute(
        `UPDATE ativos SET deleted_at = ? WHERE id IN (${marks}) AND deleted_at IS NULL`,
        [NOW, ...chunk]
      );
      ativosDeletedTotal += res.affectedRows;
    }
    console.log(`  Ativos soft-deleted:  ${ativosDeletedTotal.toLocaleString('pt-BR')}`);

    console.log(`\n${'═'.repeat(60)}`);
    console.log('  CONCLUÍDO');
    console.log(`${'═'.repeat(60)}`);
    console.log(`  Ativos removidos: ${ativosDeletedTotal.toLocaleString('pt-BR')}`);
    console.log(`  Ciclos removidos: ${ciclosDeletedTotal.toLocaleString('pt-BR')}`);
    console.log('');
  } finally {
    await conn.end();
    console.log('Conexão encerrada.');
  }
}

main().catch(e => {
  console.error('\n❌ ERRO FATAL:', e.message);
  console.error(e.stack);
  process.exit(1);
});
