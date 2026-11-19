'use strict';
// ─── Import Base Instalada — Tecnoset ─────────────────────────────────────────
//
// Uso:
//   node backend/scripts/import_base_instalada.js --dry-run
//   node backend/scripts/import_base_instalada.js
//
// Regras:
//  - Coluna "Filial do Sistema":  01=TECNOSET, 10=ALMAQ, 11=COPYLINK
//    → qualquer outro código é ignorado (02, 06, 03, 07, 08, ...)
//  - Ignora linhas onde "Status da Base Instalada" = "PROJETO ENCERRADO"
//  - Ignora linhas sem número de série
//  - Cria BU se ainda não existir (TECNOSET / ALMAQ / COPYLINK)
//  - Cria clientes (por CNPJ + BU) apenas se não existirem
//  - Cria projetos (por codigo_projeto + BU) apenas se não existirem
//  - Cria ativos (por numero_serie + BU) apenas se não existirem
//  - Cria ciclos ATIVO apenas se o ativo ainda não tem ciclo ativo
// ─────────────────────────────────────────────────────────────────────────────

const mysql = require('mysql2/promise');
const XLSX  = require('xlsx');

// ── Config ────────────────────────────────────────────────────────────────────

const EXCEL_PATH = 'C:\\Users\\felipe.goncalves\\Documents\\Projeto Base instalada\\base-instalada\\gestao-base-instalada-auth\\Cópia de Base Instalada Tecnoset 11-06-2026.xlsx';
const SHEET_NAME = '1-Posicao_BI';
const TODAY      = '2026-06-11';

// Mapeamento: Filial do Sistema → BU name/code (serão criadas se não existirem)
const FILIAL_MAP = {
  '01': { name: 'TECNOSET', code: 'TECNOSET' },
  '10': { name: 'ALMAQ',    code: 'ALMAQ'    },
  '11': { name: 'COPYLINK', code: 'COPYLINK' },
};

const DB_CONFIG = {
  host:     '10.10.10.166',
  port:     3306,
  user:     'admin',
  password: '3Us0u4l3nd4@',
  database: 'base_instalada_auth',
  charset:  'utf8mb4',
};

const DRY_RUN = process.argv.includes('--dry-run');

// ── Helpers ───────────────────────────────────────────────────────────────────

function str(v, maxLen) {
  const s = String(v ?? '').trim();
  return maxLen ? s.substring(0, maxLen) : s;
}

function cleanCnpj(raw) {
  return str(raw).replace(/[\.\-\/\s]/g, '');
}

function progress(label, n, total) {
  process.stdout.write(`\r  ${label}: ${n.toLocaleString('pt-BR')} / ${total.toLocaleString('pt-BR')}   `);
}

// ── BU setup ──────────────────────────────────────────────────────────────────

async function ensureBUs(conn) {
  // Returns map: filialCode → numericBuId
  // In DRY_RUN, uses negative placeholder IDs so analysis still runs
  const buMap = {};
  let dryPlaceholder = -1;

  for (const [filialCode, buDef] of Object.entries(FILIAL_MAP)) {
    const [rows] = await conn.execute(
      'SELECT id, name FROM business_units WHERE UPPER(name) = UPPER(?) AND deleted_at IS NULL LIMIT 1',
      [buDef.name]
    );

    if (rows.length > 0) {
      buMap[filialCode] = rows[0].id;
      console.log(`  [${filialCode}] ${buDef.name} → BU existente (ID ${rows[0].id})`);
    } else if (!DRY_RUN) {
      const [res] = await conn.execute(
        'INSERT INTO business_units (name, code) VALUES (?, ?)',
        [buDef.name, buDef.code]
      );
      buMap[filialCode] = res.insertId;
      console.log(`  [${filialCode}] ${buDef.name} → BU criada (ID ${res.insertId})`);
    } else {
      buMap[filialCode] = dryPlaceholder--; // negative ID = placeholder for dry-run
      console.log(`  [${filialCode}] ${buDef.name} → seria criada (DRY RUN)`);
    }
  }

  return buMap;
}

// ── Main ──────────────────────────────────────────────────────────────────────

async function main() {
  const banner = DRY_RUN ? ' DRY RUN (sem alterações) ' : ' IMPORTAÇÃO REAL ';
  console.log(`\n${'═'.repeat(56)}`);
  console.log(`  Import Base Instalada —${banner}`);
  console.log(`${'═'.repeat(56)}\n`);

  const conn = await mysql.createConnection(DB_CONFIG);
  console.log('✔ Conectado ao banco de dados.\n');

  try {
    // ── 1. Business Units ──────────────────────────────────────────────────
    console.log('Business Units (TECNOSET / ALMAQ / COPYLINK):');
    const buMap = await ensureBUs(conn); // filialCode → buId

    // ── 2. Ler Excel ───────────────────────────────────────────────────────
    console.log('\nLendo arquivo Excel...');
    const wb = XLSX.readFile(EXCEL_PATH, { cellDates: false });

    if (!wb.Sheets[SHEET_NAME]) {
      const av = Object.keys(wb.Sheets).join(', ');
      throw new Error(`Sheet '${SHEET_NAME}' não encontrada. Disponíveis: ${av}`);
    }

    const rawRows = XLSX.utils.sheet_to_json(wb.Sheets[SHEET_NAME], { defval: '' });
    console.log(`✔ Excel lido: ${rawRows.length.toLocaleString('pt-BR')} linhas totais.`);

    // ── 3. Filtrar e extrair entidades únicas por BU ───────────────────────
    console.log('\nAnalisando dados...');

    // Per-BU maps (all numeric IDs, including negative placeholders for dry-run)
    const buData = {};
    for (const buId of Object.values(buMap)) {
      buData[buId] = {
        clientes: new Map(),  // cnpjClean → { razao_social, cnpj }
        projetos: new Map(),  // codigoProjeto → { codigo_projeto, nome_projeto, segmento, clienteCnpj }
        ativos:   new Map(),  // numeroSerie → { numero_serie, descricao, codigo_terceiros, patrimonio }
        linkMap:  new Map(),  // numeroSerie → { codigoProjeto, cnpjClean }
      };
    }

    let cntIgnorado   = 0;
    let cntEncerrado  = 0;
    let cntSemSerial  = 0;
    let cntOk         = 0;
    const countByFilial = {};

    for (const row of rawRows) {
      const filial   = str(row['Filial do Sistema']);
      const statusBI = str(row['Status da Base Instalada']).toUpperCase();

      // Count occurrences per filial code (for reporting)
      countByFilial[filial] = (countByFilial[filial] || 0) + 1;

      // Skip filial codes not in our map
      if (!FILIAL_MAP[filial]) { cntIgnorado++; continue; }

      // Skip PROJETO ENCERRADO
      if (statusBI === 'PROJETO ENCERRADO') { cntEncerrado++; continue; }

      const numSerie = str(row['Numero de Serie']);
      if (!numSerie) { cntSemSerial++; continue; }

      const buId = buMap[filial];
      const data = buData[buId];
      if (!data) { cntIgnorado++; continue; }

      const cnpjRaw     = str(row['CNPJ/CPF do cliente']);
      const cnpjClean   = cleanCnpj(cnpjRaw);
      const nomeCliente = str(row['Nome Reduzido do cliente'], 200);
      const codProjeto  = str(row['Cod.Projeto no MPS'], 80);
      const nomeProjeto = str(row['Descricao do Projeto'], 200);
      const tipoProjeto = str(row['Tipo de Projeto'], 120);
      const descricao   = str(row['Descricao do Produto'], 255);
      const codProduto  = str(row['Codigo do Produto'], 120);
      const patrimonio  = str(row['Codigo do Bem no Ativo'], 120);

      // Cliente único por CNPJ dentro da BU
      if (cnpjClean && !data.clientes.has(cnpjClean)) {
        data.clientes.set(cnpjClean, { razao_social: nomeCliente || cnpjClean, cnpj: cnpjClean });
      }

      // Projeto único por código dentro da BU
      if (codProjeto && !data.projetos.has(codProjeto)) {
        data.projetos.set(codProjeto, {
          codigo_projeto: codProjeto,
          nome_projeto:   nomeProjeto || codProjeto,
          segmento:       tipoProjeto || null,
          clienteCnpj:    cnpjClean,
        });
      }

      // Ativo único por número de série dentro da BU (primeira ocorrência ganha)
      if (!data.ativos.has(numSerie)) {
        data.ativos.set(numSerie, {
          numero_serie:     numSerie,
          descricao:        descricao || numSerie,
          codigo_terceiros: codProduto || null,
          patrimonio:       patrimonio || null,
        });
      }

      // Link ativo-projeto (um ciclo ativo por ativo)
      if (codProjeto && !data.linkMap.has(numSerie)) {
        data.linkMap.set(numSerie, { codigoProjeto: codProjeto, cnpjClean });
      }

      cntOk++;
    }

    // ── Resumo da análise ──────────────────────────────────────────────────
    console.log(`\n── Análise do Excel ${'─'.repeat(37)}`);
    console.log(`  Linhas totais:              ${rawRows.length.toLocaleString('pt-BR').padStart(8)}`);
    console.log(`  Por filial:`);
    Object.entries(countByFilial).sort((a,b) => b[1]-a[1]).forEach(([k,v]) => {
      const label = FILIAL_MAP[k] ? FILIAL_MAP[k].name : '(ignorado)';
      console.log(`    [${k}] ${label.padEnd(12)} ${v.toLocaleString('pt-BR').padStart(8)} linhas`);
    });
    console.log(`  PROJETO ENCERRADO:          ${cntEncerrado.toLocaleString('pt-BR').padStart(8)}`);
    console.log(`  Sem número de série:        ${cntSemSerial.toLocaleString('pt-BR').padStart(8)}`);
    console.log(`  Processadas (ok):           ${cntOk.toLocaleString('pt-BR').padStart(8)}`);
    console.log(`  ${'─'.repeat(51)}`);

    for (const [filialCode, buId] of Object.entries(buMap)) {
      const d = buData[buId];
      const buName = FILIAL_MAP[filialCode].name;
      const idLabel = buId > 0 ? `BU${buId}` : 'nova';
      console.log(`  ${buName.padEnd(12)} (${idLabel.padEnd(6)}) Clientes:${d.clientes.size.toLocaleString('pt-BR').padStart(6)}  Projetos:${d.projetos.size.toLocaleString('pt-BR').padStart(6)}  Ativos:${d.ativos.size.toLocaleString('pt-BR').padStart(8)}  Links:${d.linkMap.size.toLocaleString('pt-BR').padStart(8)}`);
    }

    if (DRY_RUN) {
      console.log('\n✅ DRY RUN concluído — nenhuma alteração feita no banco.');
      console.log('   Execute sem --dry-run para importar.\n');
      return;
    }

    // ── 4. Processar cada BU ──────────────────────────────────────────────
    const totals = { clientes: 0, projetos: 0, links: 0, ativos: 0, ciclos: 0, ciclosSkip: 0 };
    const buIds  = Object.values(buMap).filter(id => id > 0); // only real BU IDs

    for (const buId of buIds) {
      const filialCode = Object.keys(buMap).find(k => buMap[k] === buId);
      const buName = FILIAL_MAP[filialCode].name;
      const d = buData[buId];

      console.log(`\n${'─'.repeat(56)}`);
      console.log(`  Processando BU: ${buName} (ID ${buId})`);
      console.log(`${'─'.repeat(56)}`);

      // ── Consultar existentes ─────────────────────────────────────────────
      const [exCli] = await conn.execute(
        'SELECT id, cnpj FROM clientes WHERE business_unit_id = ? AND deleted_at IS NULL', [buId]
      );
      const clienteIdByCnpj = new Map(exCli.map(c => [cleanCnpj(c.cnpj), c.id]));

      const [exProj] = await conn.execute(
        'SELECT id, codigo_projeto FROM projetos WHERE business_unit_id = ? AND deleted_at IS NULL', [buId]
      );
      const projetoIdByCodigo = new Map(exProj.map(p => [p.codigo_projeto, p.id]));

      const [exAt] = await conn.execute(
        'SELECT id, numero_serie FROM ativos WHERE business_unit_id = ? AND deleted_at IS NULL AND numero_serie IS NOT NULL', [buId]
      );
      const ativoIdBySerie = new Map(exAt.map(a => [a.numero_serie, a.id]));

      const [exCic] = await conn.execute(
        "SELECT ativo_id FROM base_instalada_ciclos WHERE business_unit_id = ? AND situacao = 'ATIVO' AND deleted_at IS NULL", [buId]
      );
      const ativosComCiclo = new Set(exCic.map(c => c.ativo_id));

      const [exLinks] = await conn.execute(
        'SELECT cliente_id, projeto_id FROM cliente_projetos WHERE business_unit_id = ? AND deleted_at IS NULL AND ativo = 1', [buId]
      );
      const linkSet = new Set(exLinks.map(l => `${l.cliente_id}:${l.projeto_id}`));

      console.log(`  Existentes — Clientes: ${exCli.length}  Projetos: ${exProj.length}  Ativos: ${exAt.length}  Ciclos ativos: ${exCic.length}`);

      // ── Criar clientes ───────────────────────────────────────────────────
      process.stdout.write('\n  [1/5] Clientes...');
      let criados = 0;
      let i = 0;
      for (const [cnpj, cdata] of d.clientes) {
        i++;
        if (!clienteIdByCnpj.has(cnpj)) {
          const [res] = await conn.execute(
            'INSERT INTO clientes (business_unit_id, razao_social, cnpj, endereco, status) VALUES (?, ?, ?, ?, ?)',
            [buId, cdata.razao_social, cnpj, 'Não informado', 'ATIVO']
          );
          clienteIdByCnpj.set(cnpj, res.insertId);
          criados++;
        }
        if (i % 100 === 0) progress('Clientes', i, d.clientes.size);
      }
      console.log(`\r  [1/5] Clientes criados: ${criados}  já existentes: ${d.clientes.size - criados}         `);
      totals.clientes += criados;

      // ── Criar projetos ───────────────────────────────────────────────────
      process.stdout.write('  [2/5] Projetos...');
      criados = 0;
      for (const [codigo, pdata] of d.projetos) {
        if (!projetoIdByCodigo.has(codigo)) {
          const [res] = await conn.execute(
            'INSERT INTO projetos (business_unit_id, codigo_projeto, nome_projeto, segmento, status) VALUES (?, ?, ?, ?, ?)',
            [buId, codigo, pdata.nome_projeto, pdata.segmento, 'ATIVO']
          );
          projetoIdByCodigo.set(codigo, res.insertId);
          criados++;
        }
      }
      console.log(`\r  [2/5] Projetos criados: ${criados}  já existentes: ${d.projetos.size - criados}         `);
      totals.projetos += criados;

      // ── Vínculos cliente-projeto ─────────────────────────────────────────
      process.stdout.write('  [3/5] Vínculos cliente-projeto...');
      criados = 0;
      for (const [codigo, pdata] of d.projetos) {
        const projetoId = projetoIdByCodigo.get(codigo);
        const clienteId = pdata.clienteCnpj ? clienteIdByCnpj.get(pdata.clienteCnpj) : null;
        if (projetoId && clienteId) {
          const key = `${clienteId}:${projetoId}`;
          if (!linkSet.has(key)) {
            await conn.execute(
              'INSERT INTO cliente_projetos (business_unit_id, cliente_id, projeto_id, ativo) VALUES (?, ?, ?, ?)',
              [buId, clienteId, projetoId, true]
            );
            linkSet.add(key);
            criados++;
          }
        }
      }
      console.log(`\r  [3/5] Vínculos criados: ${criados}         `);
      totals.links += criados;

      // ── Criar ativos ─────────────────────────────────────────────────────
      process.stdout.write('  [4/5] Ativos...');
      criados = 0; i = 0;
      for (const [serie, adata] of d.ativos) {
        i++;
        if (!ativoIdBySerie.has(serie)) {
          try {
            const [res] = await conn.execute(
              'INSERT INTO ativos (business_unit_id, descricao, numero_serie, codigo_terceiros, patrimonio, status) VALUES (?, ?, ?, ?, ?, ?)',
              [buId, adata.descricao, serie, adata.codigo_terceiros, adata.patrimonio, 'ATIVO']
            );
            ativoIdBySerie.set(serie, res.insertId);
            criados++;
          } catch (err) {
            // Patrimônio duplicado: tentar sem patrimônio
            if (err.code === 'ER_DUP_ENTRY' && adata.patrimonio) {
              const [res] = await conn.execute(
                'INSERT INTO ativos (business_unit_id, descricao, numero_serie, codigo_terceiros, patrimonio, status) VALUES (?, ?, ?, ?, ?, ?)',
                [buId, adata.descricao, serie, adata.codigo_terceiros, null, 'ATIVO']
              );
              ativoIdBySerie.set(serie, res.insertId);
              criados++;
            } else {
              throw err;
            }
          }
        }
        if (i % 500 === 0) progress('Ativos', i, d.ativos.size);
      }
      console.log(`\r  [4/5] Ativos criados: ${criados}  já existentes: ${d.ativos.size - criados}         `);
      totals.ativos += criados;

      // ── Sequência de ciclo_codigo ────────────────────────────────────────
      const year = TODAY.substring(0, 4);
      const [[seqRow]] = await conn.execute(
        `SELECT COALESCE(MAX(CAST(SUBSTRING_INDEX(ciclo_codigo, '-', -1) AS UNSIGNED)), 0) + 1 AS next_seq
         FROM base_instalada_ciclos`
      );
      let cicloSeq = seqRow.next_seq;

      // ── Criar ciclos ─────────────────────────────────────────────────────
      process.stdout.write('  [5/5] Ciclos...');
      criados = 0;
      let skipAtivo = 0;
      let skipExiste = 0;
      i = 0;
      for (const [serie, link] of d.linkMap) {
        i++;
        const ativoId   = ativoIdBySerie.get(serie);
        const projetoId = projetoIdByCodigo.get(link.codigoProjeto);
        const clienteId = link.cnpjClean ? clienteIdByCnpj.get(link.cnpjClean) : null;

        if (!ativoId)                    { skipAtivo++;  continue; }
        if (ativosComCiclo.has(ativoId)) { skipExiste++; continue; }

        const cicloCodigo = `BI-${year}-${String(cicloSeq).padStart(6, '0')}`;
        cicloSeq++;

        await conn.execute(
          `INSERT INTO base_instalada_ciclos
             (business_unit_id, ciclo_codigo, ativo_id, cliente_id, projeto_id,
              status, situacao, monitoramento, data_inicio)
           VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)`,
          [buId, cicloCodigo, ativoId, clienteId ?? null, projetoId ?? null,
           'ATIVO', 'ATIVO', false, TODAY]
        );
        ativosComCiclo.add(ativoId);
        criados++;

        if (criados % 500 === 0) progress('Ciclos', criados, d.linkMap.size);
      }
      console.log(`\r  [5/5] Ciclos criados: ${criados}  (sem ativo: ${skipAtivo}  já tinham ciclo: ${skipExiste})         `);
      totals.ciclos += criados;
      totals.ciclosSkip += (skipAtivo + skipExiste);
    }

    // ── Resumo final ──────────────────────────────────────────────────────
    console.log(`\n${'═'.repeat(56)}`);
    console.log('  IMPORTAÇÃO CONCLUÍDA');
    console.log(`${'═'.repeat(56)}`);
    console.log(`  Clientes criados:     ${totals.clientes.toLocaleString('pt-BR').padStart(8)}`);
    console.log(`  Projetos criados:     ${totals.projetos.toLocaleString('pt-BR').padStart(8)}`);
    console.log(`  Vínculos cli-proj:    ${totals.links.toLocaleString('pt-BR').padStart(8)}`);
    console.log(`  Ativos criados:       ${totals.ativos.toLocaleString('pt-BR').padStart(8)}`);
    console.log(`  Ciclos criados:       ${totals.ciclos.toLocaleString('pt-BR').padStart(8)}`);
    console.log(`  Ciclos pulados:       ${totals.ciclosSkip.toLocaleString('pt-BR').padStart(8)}`);
    console.log(`${'═'.repeat(56)}\n`);

  } finally {
    await conn.end();
    console.log('Conexão encerrada.');
  }
}

main().catch(err => {
  console.error('\n❌ ERRO FATAL:', err.message);
  console.error(err.stack);
  process.exit(1);
});
