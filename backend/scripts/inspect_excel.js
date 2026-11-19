'use strict';
const XLSX = require('xlsx');
const EXCEL_PATH = 'C:\\Users\\felipe.goncalves\\Documents\\Projeto Base instalada\\base-instalada\\gestao-base-instalada-auth\\Cópia de Base Instalada Tecnoset 11-06-2026.xlsx';

const wb = XLSX.readFile(EXCEL_PATH);
const ws = wb.Sheets['1-Posicao_BI'];
const rows = XLSX.utils.sheet_to_json(ws, { defval: '', header: 1 });

console.log('=== TODOS OS CABEÇALHOS (' + rows[0].length + ' colunas) ===');
rows[0].forEach((h, i) => console.log('  col ' + String(i).padStart(2) + ': "' + h + '"'));

console.log('\n=== AMOSTRA 3 LINHAS (cols 10 em diante) ===');
for (let r = 1; r <= 3; r++) {
  if (!rows[r]) continue;
  console.log('\nRow ' + r + ':');
  rows[r].slice(10).forEach((v, i) => {
    if (String(v).trim()) console.log('  col ' + (i+10) + ': "' + String(v).trim() + '"');
  });
}

// Unique values for cols that look like codes/locations
console.log('\n=== COLUNAS COM "LOJA", "LOCAL", "COD", "END" NO NOME ===');
rows[0].forEach((h, i) => {
  const hn = String(h).toLowerCase();
  if (hn.includes('loja') || hn.includes('local') || hn.includes('endere') ||
      hn.includes('cep') || hn.includes('codigo') && i > 15 || hn.includes('bairro') ||
      hn.includes('estado') || hn.includes('municipio') || hn.includes('cidade')) {
    const unique = [...new Set(rows.slice(1).map(r => String(r[i] || '').trim()).filter(Boolean))];
    console.log('\n  col ' + i + ': "' + h + '" — ' + unique.length + ' valores únicos');
    if (unique.length <= 10) console.log('    Valores: ' + unique.slice(0, 10).join(', '));
    else console.log('    Exemplos: ' + unique.slice(0, 5).join(', '));
  }
});
