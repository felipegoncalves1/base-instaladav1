'use strict';
// populate_catalog.js
// Cria tecnologias, fabricantes, tipos_ativo, modelos_ativo para as 3 BUs
// e atualiza ativos com os FKs correspondentes.
//
// Uso:
//   node scripts/populate_catalog.js --dry-run
//   node scripts/populate_catalog.js

const mysql = require('mysql2/promise');
const XLSX  = require('xlsx');

const EXCEL_PATH = 'C:\\Users\\felipe.goncalves\\Documents\\Projeto Base instalada\\base-instalada\\gestao-base-instalada-auth\\Cópia de Base Instalada Tecnoset 11-06-2026.xlsx';
const SHEET_NAME = '1-Posicao_BI';
const NOW        = new Date().toISOString().slice(0, 19).replace('T', ' ');
const DRY_RUN    = process.argv.includes('--dry-run');

const DB = {
  host: '10.10.10.166', port: 3306, user: 'admin',
  password: '3Us0u4l3nd4@', database: 'base_instalada_auth', charset: 'utf8mb4',
};

const NEW_BU_IDS  = [7234, 7235, 7236];
const FILIAL_BU   = { '01': 7236, '10': 7234, '11': 7235 };

// ── Marcas conhecidas (ordem importa: mais específicas primeiro) ──────────────
const BRAND_KEYWORDS = [
  'KONICA MINOLTA','KONICA','MINOLTA',
  'SHARP','KYOCERA','LEXMARK','FUJITSU','EPSON','SAMSUNG','ZEBRA',
  'BROTHER','CANON','RICOH','DATALOGIC','HONEYWELL','INTERMEC',
  'BIXOLON','ARGOX','ELGIN','PANTUM','TOSHIBA','CITIZEN','SATO',
  'GODEX','OLIVETTI','DELL','OKI','XEROX','HP','TSC','WOLLE',
  'PRINTRONIX','COMPUPRINT',
];

function extractBrand(desc) {
  const u = desc.toUpperCase();
  for (const b of BRAND_KEYWORDS) {
    if (u.includes(b)) return b;
  }
  return 'OUTROS';
}

function extractTipo(desc) {
  const u = desc.toUpperCase().trim();
  if (u.startsWith('MULTIFUNCIONAL') || u.startsWith('MULT.')) return 'MULTIFUNCIONAL';
  if (u.startsWith('IMPRESSORA') || u.startsWith('IMPR.')) return 'IMPRESSORA';
  if (u.startsWith('SCANNER'))         return 'SCANNER';
  if (u.startsWith('PLOTTER'))         return 'PLOTTER';
  if (u.startsWith('TONER'))           return 'TONER / SUPRIMENTO';
  if (u.startsWith('GAVETA') || u.startsWith('BANDEJA')) return 'ACESSÓRIO';
  if (u.startsWith('KIT'))             return 'KIT';
  if (u.startsWith('UNIDADE'))         return 'UNIDADE';
  if (u.startsWith('CARTUCHO'))        return 'TONER / SUPRIMENTO';
  return 'OUTROS';
}

function str(v, max) {
  const s = String(v ?? '').trim();
  return max ? s.substring(0, max) : s;
}

async function insertOrGet(conn, table, buId, nome, codigoTerceiros) {
  if (DRY_RUN) return -1;
  const field = table === 'fabricantes' ? 'nome' : 'nome';
  // Tentar buscar existente
  const [rows] = await conn.execute(
    `SELECT id FROM \`${table}\` WHERE business_unit_id = ? AND UPPER(nome) = UPPER(?) AND deleted_at IS NULL LIMIT 1`,
    [buId, nome]
  );
  if (rows.length) return rows[0].id;
  const [res] = await conn.execute(
    `INSERT INTO \`${table}\` (business_unit_id, nome, codigo_terceiros, status) VALUES (?, ?, ?, 'ATIVO')`,
    [buId, nome, codigoTerceiros || null]
  );
  return res.insertId;
}

// ── MAIN ─────────────────────────────────────────────────────────────────────

async function main() {
  console.log(`\n${'═'.repeat(60)}`);
  console.log(`  Populate Catalog — ${DRY_RUN ? 'DRY RUN' : 'LIVE'}`);
  console.log(`${'═'.repeat(60)}\n`);

  // 1. Ler planilha
  console.log('Lendo Excel...');
  const wb   = XLSX.readFile(EXCEL_PATH, { cellDates: false });
  const rows = XLSX.utils.sheet_to_json(wb.Sheets[SHEET_NAME], { defval: '' });
  console.log(`${rows.length.toLocaleString('pt-BR')} linhas lidas.\n`);

  // 2. Extrair conjuntos únicos a partir das linhas válidas
  const tecnologiasSet  = new Set();  // nome → nome
  const fabricantesSet  = new Set();
  const tiposSet        = new Set();
  // key = codigoProduto → { codigoProduto, nome, tecnologia, tipo, fabricante }
  const modelosMap      = new Map();
  // ativoData: codigoProduto → { tecnologia, tipo, fabricante }
  const ativoDataMap    = new Map();

  for (const row of rows) {
    const filial   = str(row['Filial do Sistema']);
    const statusBI = str(row['Status da Base Instalada']).toUpperCase();
    if (!FILIAL_BU[filial])              continue;
    if (statusBI === 'PROJETO ENCERRADO') continue;

    const codProd   = str(row['Codigo do Produto'], 120);
    const descProd  = str(row['Descricao do Produto'], 160);
    const modeloEq  = str(row['Modelo do Equipamento'], 120);
    const tecnNome  = str(row['Tecnologia'], 120);

    if (!codProd || !descProd) continue;

    const brand = extractBrand(descProd);
    const tipo  = extractTipo(descProd);

    tecnologiasSet.add(tecnNome);
    fabricantesSet.add(brand);
    tiposSet.add(tipo);

    if (!modelosMap.has(codProd)) {
      modelosMap.set(codProd, {
        codProd,
        nome:        descProd.substring(0, 160),
        partNumber:  modeloEq.substring(0, 120) || null,
        tecnologia:  tecnNome,
        tipo,
        fabricante:  brand,
      });
    }
    // Para atualizar ativos depois
    if (!ativoDataMap.has(codProd)) {
      ativoDataMap.set(codProd, { tecnologia: tecnNome, tipo, fabricante: brand });
    }
  }

  console.log(`Tecnologias únicas: ${tecnologiasSet.size}`);
  console.log(`Fabricantes únicos: ${fabricantesSet.size}`);
  console.log(`Tipos de Ativo únicos: ${tiposSet.size}`);
  console.log(`Modelos únicos: ${modelosMap.size}\n`);

  const conn = await mysql.createConnection(DB);
  console.log('✔ Conectado.\n');

  try {
    for (const buId of NEW_BU_IDS) {
      const [buRow] = await conn.execute('SELECT name FROM business_units WHERE id = ?', [buId]);
      const buName = buRow[0]?.name ?? buId;
      console.log(`${'─'.repeat(60)}`);
      console.log(`BU [${buId}] ${buName}`);

      // ── Tecnologias ──────────────────────────────────────────────────────────
      const tecnIdMap = new Map(); // nome → id
      let tecnCriadas = 0;
      for (const nome of tecnologiasSet) {
        if (!nome) continue;
        const id = await insertOrGet(conn, 'tecnologias', buId, nome, null);
        tecnIdMap.set(nome, id);
        if (!DRY_RUN) {
          const [ex] = await conn.execute(
            'SELECT id FROM tecnologias WHERE business_unit_id = ? AND UPPER(nome) = UPPER(?) AND deleted_at IS NULL LIMIT 1',
            [buId, nome]
          );
          if (ex[0]?.id === id) tecnCriadas++; // heuristic
        }
      }
      if (DRY_RUN) tecnCriadas = tecnologiasSet.size;

      // Re-fetch tecnologias para ter IDs corretos
      const [dbTecn] = await conn.execute(
        'SELECT id, nome FROM tecnologias WHERE business_unit_id = ? AND deleted_at IS NULL',
        [buId]
      );
      dbTecn.forEach(t => tecnIdMap.set(t.nome.toUpperCase(), t.id));

      // ── Fabricantes ──────────────────────────────────────────────────────────
      const fabIdMap = new Map();
      for (const nome of fabricantesSet) {
        if (!nome) continue;
        const id = await insertOrGet(conn, 'fabricantes', buId, nome, null);
        fabIdMap.set(nome, id);
      }
      if (!DRY_RUN) {
        const [dbFab] = await conn.execute(
          'SELECT id, nome FROM fabricantes WHERE business_unit_id = ? AND deleted_at IS NULL',
          [buId]
        );
        dbFab.forEach(f => fabIdMap.set(f.nome.toUpperCase(), f.id));
      }

      // ── Tipos de Ativo ────────────────────────────────────────────────────────
      const tipoIdMap = new Map();
      for (const nome of tiposSet) {
        if (!nome) continue;
        const id = await insertOrGet(conn, 'tipos_ativo', buId, nome, null);
        tipoIdMap.set(nome, id);
      }
      if (!DRY_RUN) {
        const [dbTipo] = await conn.execute(
          'SELECT id, nome FROM tipos_ativo WHERE business_unit_id = ? AND deleted_at IS NULL',
          [buId]
        );
        dbTipo.forEach(t => tipoIdMap.set(t.nome.toUpperCase(), t.id));
      }

      // ── Modelos de Ativo ──────────────────────────────────────────────────────
      let modelosCriados = 0, modelosExistentes = 0;
      const modeloIdByCod = new Map(); // codProd → modelo_id

      for (const [codProd, mod] of modelosMap) {
        if (DRY_RUN) { modelosCriados++; continue; }

        const fabricanteId = fabIdMap.get(mod.fabricante.toUpperCase()) ?? null;
        const tecnologiaId = tecnIdMap.get(mod.tecnologia.toUpperCase()) ?? null;
        const tipoAtivoId  = tipoIdMap.get(mod.tipo.toUpperCase()) ?? null;

        // Verificar se já existe
        const [ex] = await conn.execute(
          'SELECT id FROM modelos_ativo WHERE business_unit_id = ? AND codigo_terceiros = ? AND deleted_at IS NULL LIMIT 1',
          [buId, codProd]
        );
        if (ex.length) {
          modeloIdByCod.set(codProd, ex[0].id);
          modelosExistentes++;
          continue;
        }

        try {
          const [res] = await conn.execute(
            `INSERT INTO modelos_ativo
               (business_unit_id, fabricante_id, tecnologia_id, tipo_ativo_id,
                nome, part_number, codigo_terceiros, status)
             VALUES (?, ?, ?, ?, ?, ?, ?, 'ATIVO')`,
            [buId, fabricanteId, tecnologiaId, tipoAtivoId,
             mod.nome, mod.partNumber, codProd]
          );
          modeloIdByCod.set(codProd, res.insertId);
          modelosCriados++;
        } catch (err) {
          if (err.code === 'ER_DUP_ENTRY') { modelosExistentes++; }
          else throw err;
        }

        if ((modelosCriados + modelosExistentes) % 100 === 0) {
          process.stdout.write(`\r  Modelos: ${modelosCriados} criados, ${modelosExistentes} existentes...`);
        }
      }
      console.log(`\r  Tecnologias: ${tecnologiasSet.size}  |  Fabricantes: ${fabricantesSet.size}  |  Tipos: ${tiposSet.size}  |  Modelos criados: ${modelosCriados}  (existentes: ${modelosExistentes})`);

      // ── Atualizar ativos ──────────────────────────────────────────────────────
      if (!DRY_RUN) {
        // Buscar modelo_id para cada codigo_terceiros nesta BU
        const [dbModelos] = await conn.execute(
          'SELECT id, codigo_terceiros FROM modelos_ativo WHERE business_unit_id = ? AND deleted_at IS NULL AND codigo_terceiros IS NOT NULL',
          [buId]
        );
        dbModelos.forEach(m => modeloIdByCod.set(m.codigo_terceiros, m.id));

        // Buscar tecnologia_id
        const [dbTecn2] = await conn.execute(
          'SELECT id, nome FROM tecnologias WHERE business_unit_id = ? AND deleted_at IS NULL', [buId]
        );
        const tecnByNome = new Map(dbTecn2.map(t => [t.nome.toUpperCase(), t.id]));

        // Buscar fabricante_id
        const [dbFab2] = await conn.execute(
          'SELECT id, nome FROM fabricantes WHERE business_unit_id = ? AND deleted_at IS NULL', [buId]
        );
        const fabByNome = new Map(dbFab2.map(f => [f.nome.toUpperCase(), f.id]));

        // Buscar tipo_ativo_id
        const [dbTipo2] = await conn.execute(
          'SELECT id, nome FROM tipos_ativo WHERE business_unit_id = ? AND deleted_at IS NULL', [buId]
        );
        const tipoByNome = new Map(dbTipo2.map(t => [t.nome.toUpperCase(), t.id]));

        // Para cada codigo_terceiros único, atualizar em lote
        let ativosAtualizados = 0;
        for (const [codProd, meta] of ativoDataMap) {
          const modeloId   = modeloIdByCod.get(codProd) ?? null;
          const tecnId     = tecnByNome.get(meta.tecnologia.toUpperCase()) ?? null;
          const fabId      = fabByNome.get(meta.fabricante.toUpperCase()) ?? null;
          const tipoId     = tipoByNome.get(meta.tipo.toUpperCase()) ?? null;

          if (!modeloId && !tecnId && !fabId && !tipoId) continue;

          const [res] = await conn.execute(
            `UPDATE ativos SET modelo_id = ?, tecnologia_id = ?, fabricante_id = ?, tipo_ativo_id = ?
             WHERE business_unit_id = ? AND codigo_terceiros = ? AND deleted_at IS NULL`,
            [modeloId, tecnId, fabId, tipoId, buId, codProd]
          );
          ativosAtualizados += res.affectedRows;
        }
        console.log(`  Ativos atualizados com FKs: ${ativosAtualizados.toLocaleString('pt-BR')}`);
      } else {
        console.log('  (DRY RUN — ativos não serão atualizados)');
      }
    }

    console.log(`\n${'═'.repeat(60)}`);
    console.log('  CONCLUÍDO');
    console.log(`${'═'.repeat(60)}`);
    if (DRY_RUN) console.log('\n  (DRY RUN — nenhuma alteração gravada)');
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
