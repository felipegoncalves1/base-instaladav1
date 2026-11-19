'use strict';
// populate_audit_logs.js
// Cria entradas em audit_logs para todos os ciclos das BUs 7234/7235/7236,
// usando os timestamps do ciclo_status_history como base.
// Isso popula o timeline que o frontend exibe em cada ciclo.
//
// Uso:
//   node scripts/populate_audit_logs.js --dry-run
//   node scripts/populate_audit_logs.js

const mysql = require('mysql2/promise');
const DRY   = process.argv.includes('--dry-run');

const DB = {
  host: '10.10.10.166', port: 3306, user: 'admin',
  password: '3Us0u4l3nd4@', database: 'base_instalada_auth', charset: 'utf8mb4',
};

const BU_IDS     = [7234, 7235, 7236];
const ACTOR_USER = 2461; // felipe.carvalho@techub.com.br

async function main() {
  console.log(`\n${'═'.repeat(60)}`);
  console.log(`  Populate Audit Logs — ${DRY ? 'DRY RUN' : 'LIVE'}`);
  console.log(`${'═'.repeat(60)}\n`);

  const conn = await mysql.createConnection(DB);
  console.log('✔ Conectado.\n');

  try {
    // Remover audit_logs antigos dos ciclos destas BUs (evitar duplicata)
    if (!DRY) {
      const [del] = await conn.execute(
        `DELETE FROM audit_logs
         WHERE entity = 'base_instalada_ciclos'
           AND record_id IN (
             SELECT id FROM base_instalada_ciclos
             WHERE business_unit_id IN (?,?,?) AND deleted_at IS NULL
           )`,
        BU_IDS
      );
      console.log(`audit_logs antigos removidos: ${del.affectedRows}`);
    }

    // Buscar todos os ciclos
    const [ciclos] = await conn.execute(
      `SELECT id, business_unit_id, ciclo_codigo, status, situacao,
              data_inicio, data_fim, motivo_devolucao, motivo_encerramento, observacao
       FROM base_instalada_ciclos
       WHERE business_unit_id IN (?,?,?) AND deleted_at IS NULL
       ORDER BY id`,
      BU_IDS
    );
    console.log(`Ciclos encontrados: ${ciclos.length}\n`);

    // Buscar TODOS os historicos de uma vez (eficiência)
    const [allHistory] = await conn.execute(
      `SELECT ciclo_id, status_anterior, status_novo, motivo, changed_at
       FROM ciclo_status_history
       WHERE business_unit_id IN (?,?,?)
       ORDER BY ciclo_id, changed_at ASC, id ASC`,
      BU_IDS
    );

    // Indexar histórico por ciclo_id
    const histByCiclo = new Map();
    for (const h of allHistory) {
      if (!histByCiclo.has(h.ciclo_id)) histByCiclo.set(h.ciclo_id, []);
      histByCiclo.get(h.ciclo_id).push(h);
    }

    let totalLogs = 0;
    let ciclosSemHistorico = 0;
    const BATCH = 500;
    let batch = [];

    function flushBatch(conn) {
      if (!batch.length || DRY) { batch = []; return Promise.resolve(); }
      const marks = batch.map(() => '(?,?,?,?,?,?,?,?)').join(',');
      const vals  = batch.flatMap(r => [
        r.actor_user_id, r.action, r.entity, r.record_id,
        r.result, r.old_values, r.new_values, r.created_at,
      ]);
      batch = [];
      return conn.execute(
        `INSERT INTO audit_logs (actor_user_id, action, entity, record_id, result, old_values, new_values, created_at)
         VALUES ${marks}`,
        vals
      );
    }

    for (const ciclo of ciclos) {
      const hist = histByCiclo.get(ciclo.id) ?? [];

      if (!hist.length) {
        // Sem histórico: gerar entradas sintéticas baseadas no status atual
        ciclosSemHistorico++;
        const dataBase = ciclo.data_inicio
          ? String(ciclo.data_inicio).slice(0, 10) + ' 08:00:00'
          : '2024-01-01 08:00:00';

        // Criação
        batch.push({
          actor_user_id: ACTOR_USER, action: 'criacao_ciclo',
          entity: 'base_instalada_ciclos', record_id: ciclo.id,
          result: 'SUCCESS',
          old_values: null,
          new_values: JSON.stringify({ status: 'PENDENTE', situacao: 'ATIVO' }),
          created_at: dataBase,
        });
        totalLogs++;
        continue;
      }

      const isEncerrado = ciclo.situacao === 'ENCERRADO';

      for (let i = 0; i < hist.length; i++) {
        const h = hist[i];
        const isLast = i === hist.length - 1;
        const ts = h.changed_at
          ? (h.changed_at instanceof Date ? h.changed_at.toISOString().replace('T', ' ').slice(0, 19) : String(h.changed_at).slice(0, 19))
          : (ciclo.data_inicio ? String(ciclo.data_inicio).slice(0, 10) + ' 08:00:00' : '2024-01-01 08:00:00');

        if (h.status_anterior === null) {
          // Primeira entrada → criacao_ciclo
          batch.push({
            actor_user_id: ACTOR_USER, action: 'criacao_ciclo',
            entity: 'base_instalada_ciclos', record_id: ciclo.id,
            result: 'SUCCESS',
            old_values: null,
            new_values: JSON.stringify({ status: h.status_novo, situacao: 'ATIVO' }),
            created_at: ts,
          });
          totalLogs++;
        } else if (isLast && isEncerrado) {
          // Última entrada de ciclo encerrado → encerramento_ciclo
          batch.push({
            actor_user_id: ACTOR_USER, action: 'encerramento_ciclo',
            entity: 'base_instalada_ciclos', record_id: ciclo.id,
            result: 'SUCCESS',
            old_values: JSON.stringify({ status: h.status_anterior }),
            new_values: JSON.stringify({
              status:             h.status_novo,
              situacao:           'ENCERRADO',
              motivo_encerramento: ciclo.motivo_devolucao || ciclo.motivo_encerramento || h.motivo || null,
              observacao:          ciclo.observacao || null,
            }),
            created_at: ts,
          });
          totalLogs++;
        } else {
          // Transição normal
          batch.push({
            actor_user_id: ACTOR_USER, action: 'transicao_status_ciclo',
            entity: 'base_instalada_ciclos', record_id: ciclo.id,
            result: 'SUCCESS',
            old_values: JSON.stringify({ status: h.status_anterior }),
            new_values: JSON.stringify({ status: h.status_novo, motivo: h.motivo || null }),
            created_at: ts,
          });
          totalLogs++;
        }

        if (batch.length >= BATCH) await flushBatch(conn);
      }
    }

    await flushBatch(conn);

    console.log(`Audit logs criados: ${totalLogs.toLocaleString('pt-BR')}`);
    console.log(`Ciclos sem histórico (só criação): ${ciclosSemHistorico}`);
    if (DRY) console.log('\n(DRY RUN — nenhuma alteração gravada)');

    // Verificação rápida
    if (!DRY) {
      const [[{ n }]] = await conn.execute(
        "SELECT COUNT(*) as n FROM audit_logs WHERE entity = 'base_instalada_ciclos'"
      );
      console.log(`\nTotal audit_logs para ciclos no banco: ${n}`);
    }

    console.log(`\n${'═'.repeat(60)}`);
    console.log('  CONCLUÍDO');
    console.log(`${'═'.repeat(60)}\n`);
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
