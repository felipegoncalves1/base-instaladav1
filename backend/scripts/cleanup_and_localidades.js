'use strict';
// ─── Cleanup + Localidades ────────────────────────────────────────────────────
//
// Etapas:
//  [A] Migra filiais das BUs antigas para TECNOSET/ALMAQ/COPYLINK
//  [B] Soft-delete em cascata de todas as BUs fora de NEW_BU_IDS
//  [C] Cria localidades a partir da planilha (código loja + endereço)
//  [D] Associa ciclos às suas localidades (via numero_serie + loja)
//
// Uso:
//   node backend/scripts/cleanup_and_localidades.js --dry-run
//   node backend/scripts/cleanup_and_localidades.js
// ─────────────────────────────────────────────────────────────────────────────

const mysql = require('mysql2/promise');
const XLSX  = require('xlsx');

const EXCEL_PATH = 'C:\\Users\\felipe.goncalves\\Documents\\Projeto Base instalada\\base-instalada\\gestao-base-instalada-auth\\Cópia de Base Instalada Tecnoset 11-06-2026.xlsx';
const SHEET_NAME = '1-Posicao_BI';
const NOW        = new Date().toISOString().slice(0, 19).replace('T', ' ');

const DB = {
  host: '10.10.10.166', port: 3306, user: 'admin',
  password: '3Us0u4l3nd4@', database: 'base_instalada_auth', charset: 'utf8mb4',
};

// BUs que vieram da planilha — NÃO serão deletadas
const NEW_BU_IDS = [7234, 7235, 7236]; // ALMAQ, COPYLINK, TECNOSET

// Mapeamento filial_code → bu_id (mesmo que em import_base_instalada.js)
const FILIAL_BU = { '01': 7236, '10': 7234, '11': 7235 };

const DRY_RUN = process.argv.includes('--dry-run');

// ── helpers ───────────────────────────────────────────────────────────────────

function str(v, max) {
  const s = String(v ?? '').trim();
  return max ? s.substring(0, max) : s;
}
function cleanCnpj(raw) {
  return str(raw).replace(/[\.\-\/\s]/g, '');
}
function softDelete(conn, table, where, params) {
  if (DRY_RUN) return Promise.resolve([{ affectedRows: 0 }]);
  return conn.execute(
    `UPDATE \`${table}\` SET deleted_at = ? WHERE ${where} AND deleted_at IS NULL`,
    [NOW, ...params]
  );
}
function log(msg) { console.log(msg); }

// ── MAIN ─────────────────────────────────────────────────────────────────────

async function main() {
  log(`\n${'═'.repeat(60)}`);
  log(`  Cleanup + Localidades — ${DRY_RUN ? 'DRY RUN' : 'LIVE'}`);
  log(`${'═'.repeat(60)}\n`);

  const conn = await mysql.createConnection(DB);
  log('✔ Conectado.\n');

  try {
    // ── Confirmar BUs existentes ─────────────────────────────────────────────
    const [allBUs] = await conn.execute(
      'SELECT id, name, code FROM business_units WHERE deleted_at IS NULL ORDER BY id'
    );
    const oldBuIds = allBUs.map(b => b.id).filter(id => !NEW_BU_IDS.includes(id));

    log('BUs existentes:');
    allBUs.forEach(b => {
      const tag = NEW_BU_IDS.includes(b.id) ? '✔ MANTER' : '✗ REMOVER';
      log(`  [${b.id}] ${b.name.padEnd(30)} ${tag}`);
    });
    log(`\nBUs a remover: [${oldBuIds.join(', ')}]`);

    if (!oldBuIds.length) {
      log('\nNenhuma BU antiga encontrada. Pulando etapa de cleanup.');
    }

    // ════════════════════════════════════════════════════════════════════════
    // [A] MIGRAR FILIAIS
    // ════════════════════════════════════════════════════════════════════════
    log(`\n${'─'.repeat(60)}`);
    log('[A] Migrando filiais para novas BUs...');

    const [filiais] = await conn.execute(
      'SELECT * FROM filiais WHERE deleted_at IS NULL ORDER BY id'
    );
    log(`  Total de filiais encontradas: ${filiais.length}`);
    const filialsByOldBu = filiais.filter(f => oldBuIds.includes(f.business_unit_id));
    log(`  Filiais em BUs antigas: ${filialsByOldBu.length}`);

    let filialsCriadas = 0;
    for (const filial of filialsByOldBu) {
      for (const newBuId of NEW_BU_IDS) {
        // Verificar se já existe filial com mesmo código na nova BU
        const [ex] = await conn.execute(
          'SELECT id FROM filiais WHERE business_unit_id = ? AND codigo = ? AND deleted_at IS NULL',
          [newBuId, filial.codigo]
        );
        if (ex.length) continue;

        if (!DRY_RUN) {
          await conn.execute(
            `INSERT INTO filiais (business_unit_id, codigo, nome, codigo_terceiros, cnpj, inscricao_estadual, cidade, estado, status)
             VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)`,
            [newBuId, filial.codigo, filial.nome, filial.codigo_terceiros,
             filial.cnpj, filial.inscricao_estadual, filial.cidade, filial.estado, filial.status]
          );
        }
        filialsCriadas++;
        log(`  Filial [${filial.codigo}] ${filial.nome} → BU ${newBuId}`);
      }
    }
    // Também checar filiais já nas novas BUs
    const filialsByNewBu = filiais.filter(f => NEW_BU_IDS.includes(f.business_unit_id));
    log(`  Filiais já nas novas BUs: ${filialsByNewBu.length}  |  Copiadas: ${filialsCriadas}`);

    // ════════════════════════════════════════════════════════════════════════
    // [B] SOFT-DELETE EM CASCATA das BUs antigas
    // ════════════════════════════════════════════════════════════════════════
    if (oldBuIds.length) {
      log(`\n${'─'.repeat(60)}`);
      log('[B] Soft-delete em cascata das BUs antigas...');
      const inClause = oldBuIds.map(() => '?').join(',');

      const tables = [
        'base_instalada_ciclos',
        'localidades',
        'contratos',
        'cliente_contratos',
        'cliente_projetos',
        'ativos',
        'modelos_ativo',
        'projetos',
        'clientes',
        'fabricantes',
        'tecnologias',
        'tipos_ativo',
        'filiais',
        'user_business_units',
      ];

      for (const table of tables) {
        const [res] = await softDelete(conn, table, `business_unit_id IN (${inClause})`, oldBuIds);
        const n = res.affectedRows ?? 0;
        log(`  ${table.padEnd(30)} → ${n} registros${DRY_RUN ? ' (DRY RUN)' : ''}`);
      }

      // Soft-delete das próprias BUs
      const [buRes] = await softDelete(conn, 'business_units', `id IN (${inClause})`, oldBuIds);
      log(`  business_units                 → ${buRes.affectedRows ?? 0} registros${DRY_RUN ? ' (DRY RUN)' : ''}`);

      // Soft-delete do user_business_units (não tem business_unit_id direto, tem user_id + bu)
      // Já coberto acima com business_unit_id

      log(`  ✔ Cleanup concluído.`);
    }

    // ════════════════════════════════════════════════════════════════════════
    // [C] CRIAR LOCALIDADES
    // ════════════════════════════════════════════════════════════════════════
    log(`\n${'─'.repeat(60)}`);
    log('[C] Criando localidades a partir da planilha...');

    log('  Lendo Excel...');
    const wb   = XLSX.readFile(EXCEL_PATH, { cellDates: false });
    const rows = XLSX.utils.sheet_to_json(wb.Sheets[SHEET_NAME], { defval: '' });
    log(`  ${rows.length.toLocaleString('pt-BR')} linhas lidas.`);

    // localKey = "filialCode|cnpjClean|lojaCode"
    const locMap = new Map(); // localKey → localidade data

    for (const row of rows) {
      const filial   = str(row['Filial do Sistema']);
      const statusBI = str(row['Status da Base Instalada']).toUpperCase();
      if (!FILIAL_BU[filial])              continue;
      if (statusBI === 'PROJETO ENCERRADO') continue;

      const cnpjRaw  = str(row['CNPJ/CPF do cliente']);
      const cnpj     = cleanCnpj(cnpjRaw);
      const loja     = str(row['Loja'], 50);
      const numSerie = str(row['Numero de Serie']);

      if (!cnpj || !loja || !numSerie) continue;

      const key = `${filial}|${cnpj}|${loja}`;
      if (!locMap.has(key)) {
        locMap.set(key, {
          filial,
          buId:       FILIAL_BU[filial],
          cnpj,
          lojaCode:   loja,
          nome:       str(row['Nome Reduzido do cliente'], 255) || cnpj,
          cep:        str(row['Cep Entrega'], 9).replace(/\D/g, '').substring(0, 9) || null,
          endereco:   str(row['End.de entr. do cliente'], 255) || null,
          complemento:str(row['Compl. End. Entrega'], 100) || null,
          cidade:     str(row['Municipio de Entrega'], 100) || null,
          bairro:     str(row['Bairro para Entrega'], 100) || null,
          estado:     str(row['Estado de Entrega'], 2) || null,
          serials:    [numSerie],
        });
      } else {
        locMap.get(key).serials.push(numSerie);
      }
    }

    log(`  Localidades únicas identificadas: ${locMap.size.toLocaleString('pt-BR')}`);

    // Buscar clientes por CNPJ+BU no banco
    const [dbClientes] = await conn.execute(
      'SELECT id, cnpj, business_unit_id FROM clientes WHERE business_unit_id IN (7234,7235,7236) AND deleted_at IS NULL'
    );
    // Key: "buId|cnpjClean" → cliente_id
    const clienteIdMap = new Map(dbClientes.map(c => [`${c.business_unit_id}|${cleanCnpj(c.cnpj)}`, c.id]));
    log(`  Clientes no banco (novas BUs): ${dbClientes.length.toLocaleString('pt-BR')}`);

    // Buscar localidades existentes
    const [dbLocs] = await conn.execute(
      'SELECT id, business_unit_id, cliente_id, codigo_localidade FROM localidades WHERE business_unit_id IN (7234,7235,7236) AND deleted_at IS NULL'
    );
    // Key: "buId|clienteId|lojaCode" → localidade_id
    const locIdMap = new Map(dbLocs.map(l => [`${l.business_unit_id}|${l.cliente_id}|${l.codigo_localidade}`, l.id]));
    log(`  Localidades existentes: ${dbLocs.length}`);

    let locCriadas = 0, locSemCliente = 0;

    for (const [key, loc] of locMap) {
      const clienteKey = `${loc.buId}|${loc.cnpj}`;
      const clienteId  = clienteIdMap.get(clienteKey);

      if (!clienteId) { locSemCliente++; continue; }

      const locDbKey = `${loc.buId}|${clienteId}|${loc.lojaCode}`;
      if (locIdMap.has(locDbKey)) continue;

      if (!DRY_RUN) {
        const [res] = await conn.execute(
          `INSERT INTO localidades
             (business_unit_id, cliente_id, codigo_localidade, nome, tipo_localidade,
              cep, endereco, complemento, cidade, bairro, estado, status)
           VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`,
          [loc.buId, clienteId, loc.lojaCode, loc.nome, 'LOJA',
           loc.cep, loc.endereco, loc.complemento, loc.cidade, loc.bairro, loc.estado, 'ATIVO']
        );
        locIdMap.set(locDbKey, res.insertId);
      }
      locCriadas++;
    }

    log(`  Localidades criadas: ${locCriadas}  |  sem cliente no banco: ${locSemCliente}`);

    // ════════════════════════════════════════════════════════════════════════
    // [D] ASSOCIAR CICLOS ÀS LOCALIDADES
    // ════════════════════════════════════════════════════════════════════════
    log(`\n${'─'.repeat(60)}`);
    log('[D] Associando ciclos às localidades...');

    // Mapear: "buId|numeroSerie" → localidade_id
    // Usar a mesma lógica: primeira ocorrência por serial number
    const serialToLoc = new Map(); // "buId|numSerie" → localidade_id
    for (const [key, loc] of locMap) {
      const clienteKey = `${loc.buId}|${loc.cnpj}`;
      const clienteId  = clienteIdMap.get(clienteKey);
      if (!clienteId) continue;

      const locDbKey = `${loc.buId}|${clienteId}|${loc.lojaCode}`;
      const locId    = locIdMap.get(locDbKey);
      if (!locId) continue;

      for (const serie of loc.serials) {
        const sk = `${loc.buId}|${serie}`;
        if (!serialToLoc.has(sk)) serialToLoc.set(sk, locId);
      }
    }

    // Buscar ativos por série nas novas BUs
    const [dbAtivos] = await conn.execute(
      'SELECT id, numero_serie, business_unit_id FROM ativos WHERE business_unit_id IN (7234,7235,7236) AND deleted_at IS NULL AND numero_serie IS NOT NULL'
    );
    const ativoIdBySerie = new Map(dbAtivos.map(a => [`${a.business_unit_id}|${a.numero_serie}`, a.id]));

    // Buscar ciclos ativos dessas BUs
    const [dbCiclos] = await conn.execute(
      "SELECT id, ativo_id, business_unit_id FROM base_instalada_ciclos WHERE business_unit_id IN (7234,7235,7236) AND situacao='ATIVO' AND deleted_at IS NULL"
    );
    const cicloByAtivoId = new Map(dbCiclos.map(c => [c.ativo_id, c.id]));

    let ciclosAtualizados = 0, ciclosSemLoc = 0;
    let i = 0;

    for (const [sk, locId] of serialToLoc) {
      i++;
      const ativoId = ativoIdBySerie.get(sk);
      if (!ativoId) continue;

      const cicloId = cicloByAtivoId.get(ativoId);
      if (!cicloId) continue;

      if (!DRY_RUN) {
        await conn.execute(
          'UPDATE base_instalada_ciclos SET localidade_id = ? WHERE id = ? AND localidade_id IS NULL',
          [locId, cicloId]
        );
      }
      ciclosAtualizados++;

      if (ciclosAtualizados % 2000 === 0) {
        process.stdout.write(`\r  Ciclos atualizados: ${ciclosAtualizados.toLocaleString('pt-BR')}...`);
      }
    }
    log(`\r  Ciclos com localidade definida: ${ciclosAtualizados.toLocaleString('pt-BR')}         `);

    // ── Resumo final ──────────────────────────────────────────────────────
    log(`\n${'═'.repeat(60)}`);
    log('  CONCLUÍDO');
    log(`${'═'.repeat(60)}`);
    log(`  Filiais copiadas para novas BUs: ${filialsCriadas}`);
    log(`  Localidades criadas:             ${locCriadas}`);
    log(`  Ciclos com localidade:           ${ciclosAtualizados}`);
    if (DRY_RUN) log('\n  (DRY RUN — nenhuma alteração foi gravada)');
    log('');

  } finally {
    await conn.end();
    log('Conexão encerrada.');
  }
}

main().catch(e => {
  console.error('\n❌ ERRO FATAL:', e.message);
  console.error(e.stack);
  process.exit(1);
});
