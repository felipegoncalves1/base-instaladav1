'use strict';
// populate_fiscal_data.js
// Cria filiais para cada BU e preenche todos os ciclos dos projetos
// com dados fiscais fictícios (NF Saída, Série, Data NF, Filial, ID Pricing, etc.)
//
// Uso:
//   node scripts/populate_fiscal_data.js --dry-run
//   node scripts/populate_fiscal_data.js

const mysql = require('mysql2/promise');
const DRY = process.argv.includes('--dry-run');

const DB = {
  host: '10.10.10.166', port: 3306, user: 'admin',
  password: '3Us0u4l3nd4@', database: 'base_instalada_auth', charset: 'utf8mb4',
};

const BU_IDS = [7234, 7235, 7236];

// Filiais fictícias por BU
const FILIAIS_BY_BU = {
  7234: [ // ALMAQ
    { codigo: 'ALM-SP01', nome: 'ALMAQ São Paulo - Matriz', cnpj: '11.222.333/0001-44', cidade: 'São Paulo',       estado: 'SP' },
    { codigo: 'ALM-RJ01', nome: 'ALMAQ Rio de Janeiro',     cnpj: '11.222.333/0002-25', cidade: 'Rio de Janeiro',  estado: 'RJ' },
    { codigo: 'ALM-MG01', nome: 'ALMAQ Belo Horizonte',     cnpj: '11.222.333/0003-06', cidade: 'Belo Horizonte',  estado: 'MG' },
  ],
  7235: [ // COPYLINK
    { codigo: 'CPL-SP01', nome: 'COPYLINK São Paulo - Matriz', cnpj: '22.333.444/0001-55', cidade: 'São Paulo',  estado: 'SP' },
    { codigo: 'CPL-PR01', nome: 'COPYLINK Curitiba',           cnpj: '22.333.444/0002-36', cidade: 'Curitiba',   estado: 'PR' },
    { codigo: 'CPL-RS01', nome: 'COPYLINK Porto Alegre',       cnpj: '22.333.444/0003-17', cidade: 'Porto Alegre', estado: 'RS' },
  ],
  7236: [ // TECNOSET
    { codigo: 'TEC-SP01', nome: 'TECNOSET São Paulo - Matriz', cnpj: '33.444.555/0001-66', cidade: 'São Paulo',   estado: 'SP' },
    { codigo: 'TEC-CE01', nome: 'TECNOSET Fortaleza',          cnpj: '33.444.555/0002-47', cidade: 'Fortaleza',   estado: 'CE' },
    { codigo: 'TEC-DF01', nome: 'TECNOSET Brasília',           cnpj: '33.444.555/0003-28', cidade: 'Brasília',    estado: 'DF' },
  ],
};

// Observações fiscais variadas por tipo de cliente/projeto
const OBS_FISCAIS = [
  'Equipamento locado conforme contrato vigente. CFOP 6.909.',
  'Saída em comodato. Base tributária reduzida conforme art. 52 RICMS/SP.',
  'Equipamento remetido para demonstração. Retorno previsto em 90 dias.',
  'Locação de bem móvel - sujeito à ISS. Tributação pelo tomador.',
  'Remessa de equipamento para prestação de serviço - CFOP 5.949.',
  'Saída para cliente com regime Simples Nacional. Sem destaque de ICMS.',
  'Equipamento com nota de simples remessa. Acompanha contrato de locação.',
  'CFOP 6.909 - Remessa interestadual para locação de bem móvel.',
];

// ID Pricing prefixes por BU
const PRICING_PREFIX = { 7234: 'ALM', 7235: 'CPL', 7236: 'TEC' };

// Séries NF válidas
const SERIES = ['1', '1', '1', '2', '3']; // maioria série 1

function pickRandom(arr) {
  return arr[Math.floor(Math.random() * arr.length)];
}

function nfNum(seed) {
  // Gera número NF de 5 dígitos a partir do seed
  return String((seed * 7919) % 90000 + 10000);
}

function addDays(dateStr, days) {
  // dateStr pode ser Date ou string YYYY-MM-DD
  const d = new Date(dateStr);
  d.setDate(d.getDate() + days);
  return d.toISOString().slice(0, 10);
}

async function main() {
  console.log(`\n${'═'.repeat(60)}`);
  console.log(`  Populate Fiscal Data — ${DRY ? 'DRY RUN' : 'LIVE'}`);
  console.log(`${'═'.repeat(60)}\n`);

  const conn = await mysql.createConnection(DB);
  console.log('✔ Conectado.\n');

  try {
    // ── PASSO 1: Criar filiais ─────────────────────────────────────────────────
    console.log('── PASSO 1: Criando filiais ──');
    const filialIdByBuCode = {}; // buId -> [filialId, ...]

    for (const buId of BU_IDS) {
      const defs = FILIAIS_BY_BU[buId];
      filialIdByBuCode[buId] = [];

      for (const def of defs) {
        // Verificar se já existe
        const [[existing]] = await conn.execute(
          'SELECT id FROM filiais WHERE business_unit_id = ? AND codigo = ? AND deleted_at IS NULL',
          [buId, def.codigo]
        );
        if (existing) {
          console.log(`  [BU ${buId}] Filial ${def.codigo} já existe (id=${existing.id})`);
          filialIdByBuCode[buId].push(existing.id);
          continue;
        }
        if (DRY) {
          console.log(`  [DRY] Criaria filial ${def.codigo} para BU ${buId}`);
          filialIdByBuCode[buId].push(999);
          continue;
        }
        const [res] = await conn.execute(
          `INSERT INTO filiais (business_unit_id, codigo, nome, cnpj, cidade, estado, status)
           VALUES (?, ?, ?, ?, ?, ?, 'ATIVO')`,
          [buId, def.codigo, def.nome, def.cnpj, def.cidade, def.estado]
        );
        console.log(`  [BU ${buId}] Filial criada: ${def.codigo} (id=${res.insertId})`);
        filialIdByBuCode[buId].push(res.insertId);
      }
    }

    // ── PASSO 2: Buscar todos os ciclos ───────────────────────────────────────
    console.log('\n── PASSO 2: Carregando ciclos ──');
    const [ciclos] = await conn.execute(
      `SELECT id, business_unit_id, data_inicio, status, situacao
       FROM base_instalada_ciclos
       WHERE business_unit_id IN (?,?,?) AND deleted_at IS NULL
       ORDER BY id`,
      BU_IDS
    );
    console.log(`  Ciclos encontrados: ${ciclos.length}\n`);

    // ── PASSO 3: Atualizar ciclos com dados fiscais ───────────────────────────
    console.log('── PASSO 3: Preenchendo dados fiscais ──');

    let updated = 0;
    const BATCH_SIZE = 50;
    let batch = [];

    async function flushBatch() {
      if (!batch.length || DRY) { batch = []; return; }
      for (const item of batch) {
        await conn.execute(
          `UPDATE base_instalada_ciclos SET
             id_pricing         = ?,
             nf_saida           = ?,
             nf_saida_serie     = ?,
             data_nf_saida      = ?,
             filial_saida_id    = ?,
             observacao_fiscal  = ?,
             monitoramento      = 1
           WHERE id = ?`,
          [
            item.id_pricing,
            item.nf_saida,
            item.nf_saida_serie,
            item.data_nf_saida,
            item.filial_saida_id,
            item.observacao_fiscal,
            item.id,
          ]
        );
      }
      updated += batch.length;
      batch = [];
    }

    let idx = 0;
    for (const ciclo of ciclos) {
      idx++;
      const buId = ciclo.business_unit_id;
      const filiais = filialIdByBuCode[buId] || [];
      const filialId = filiais.length ? filiais[idx % filiais.length] : null;
      const prefix = PRICING_PREFIX[buId] || 'GEN';

      // Data NF: mesmo dia do início ou 1-3 dias antes
      const dataInicio = ciclo.data_inicio
        ? String(ciclo.data_inicio).slice(0, 10)
        : '2023-01-10';
      const offsetDias = (idx % 3); // 0, 1 ou 2 dias antes
      const dataNF = addDays(dataInicio, -offsetDias);

      batch.push({
        id:                ciclo.id,
        id_pricing:        `${prefix}-PRC-${String(ciclo.id).padStart(6, '0')}`,
        nf_saida:          nfNum(ciclo.id),
        nf_saida_serie:    SERIES[idx % SERIES.length],
        data_nf_saida:     dataNF,
        filial_saida_id:   filialId,
        observacao_fiscal: OBS_FISCAIS[idx % OBS_FISCAIS.length],
      });

      if (batch.length >= BATCH_SIZE) await flushBatch();
    }
    await flushBatch();

    if (DRY) {
      console.log(`  [DRY RUN] Atualizaria ${ciclos.length} ciclos.`);
    } else {
      console.log(`  Ciclos atualizados: ${updated}`);
    }

    // ── Verificação ──────────────────────────────────────────────────────────
    if (!DRY) {
      const [[{ preenchidos }]] = await conn.execute(
        'SELECT COUNT(*) as preenchidos FROM base_instalada_ciclos WHERE business_unit_id IN (?,?,?) AND deleted_at IS NULL AND nf_saida IS NOT NULL',
        BU_IDS
      );
      console.log(`\n  Ciclos com NF preenchida: ${preenchidos} / ${ciclos.length}`);

      const [filialCheck] = await conn.execute(
        'SELECT business_unit_id, COUNT(*) as qtd FROM filiais WHERE deleted_at IS NULL AND business_unit_id IN (?,?,?) GROUP BY business_unit_id',
        BU_IDS
      );
      console.log('  Filiais por BU:', filialCheck.map(r => `BU ${r.business_unit_id}=${r.qtd}`).join(', '));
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
