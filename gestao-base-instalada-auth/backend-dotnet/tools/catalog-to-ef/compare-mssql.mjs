// Compara o script da migration InitialCreate do EF (docs/migration-initialcreate.sql, gerado por
// `dotnet ef migrations script`) com o DDL de referência do Node (generated/mssql.sql do antigo backend).
// Confere tabelas, colunas (tipo, nulo, identity, default e nome da constraint, coluna computada), PKs, CHECKs, FKs
// (colunas, tabela referenciada, ON DELETE/UPDATE) e índices (único, colunas, ordem, filtro). Escreve o relatório em
// docs/migration-vs-mssql.md e sai com código 1 se houver diferença de estrutura.
//
// Uso (na pasta backend-dotnet): node tools/catalog-to-ef/compare-mssql.mjs --mssql <mssql.sql> [--ef <arquivo>]
// APOSENTADO na B15 parte 2 (ADR-043): o backend Node (backend/) foi desligado e as duas pontas estão congeladas (a InitialCreate não muda; o resultado — 0 diferenças —
// ficou em docs/migration-vs-mssql.md). Sem os caminhos explícitos dos arquivos de
// origem, o script só explica e sai (código 2) — veja tools/README.md.

import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(here, '..', '..');
const arg = (name, fallback) => {
  const i = process.argv.indexOf(`--${name}`);
  return i > 0 ? process.argv[i + 1] : fallback;
};
const efPath = arg('ef', path.join(root, 'docs', 'migration-initialcreate.sql'));
const mssqlPath = arg('mssql');
if (!mssqlPath) {
  console.error('Aposentado (B15 parte 2, ADR-043): o resultado da comparação está em docs/migration-vs-mssql.md; veja tools/README.md.');
  process.exit(2);
}
const reportPath = path.join(root, 'docs', 'migration-vs-mssql.md');

const read = (p) => fs.readFileSync(p, 'utf8').replace(/^﻿/, '').replace(/\r\n/g, '\n')
  // A tabela de controle do EF (__EFMigrationsHistory) não faz parte do schema comparado.
  .replace(/IF OBJECT_ID\(N'\[__EFMigrationsHistory\]'\) IS NULL\nBEGIN[\s\S]*?\nEND;\n/, '');
// Literal de default: o EF escreve bit como CAST(1 AS bit); o mssql.sql, 1 (mesmo valor).
const defaultLiteral = (v) => (v ?? '').replace(/^CAST\((\d+) AS bit\)$/i, '$1');
const stripOuter = (s) => {
  let t = s.trim();
  while (t.startsWith('(') && t.endsWith(')') && balanced(t.slice(1, -1))) t = t.slice(1, -1).trim();
  return t;
};
function balanced(s) {
  let depth = 0;
  for (const c of s) {
    if (c === '(') depth++;
    if (c === ')') depth--;
    if (depth < 0) return false;
  }
  return depth === 0;
}
const loose = (s) => (s ?? '').toLowerCase().replace(/[\s()]/g, '');
const cols = (s) => [...s.matchAll(/\[(\w+)\](\s+DESC)?/g)].map((m) => m[1] + (m[2] ? ' DESC' : ''));

function parse(sql) {
  const tables = new Map();
  const tableRe = /CREATE TABLE (?:\[dbo\]\.)?\[(\w+)\] \(\n([\s\S]*?)\n\);/g;
  for (const m of sql.matchAll(tableRe)) {
    const t = { columns: new Map(), pk: null, checks: new Map(), fks: new Map(), indexes: new Map() };
    for (const raw of m[2].split('\n')) {
      const line = raw.replace(/\s--\s.*$/, '').trim().replace(/,$/, '');
      if (!line) continue;
      let c;
      if ((c = /^CONSTRAINT \[([^\]]+)\] PRIMARY KEY(?: CLUSTERED)? \((.*)\)$/.exec(line))) t.pk = { name: c[1], columns: cols(c[2]) };
      else if ((c = /^CONSTRAINT \[([^\]]+)\] CHECK (.*)$/.exec(line))) t.checks.set(c[1], stripOuter(c[2]));
      else if ((c = /^CONSTRAINT \[([^\]]+)\] FOREIGN KEY \(([^)]*)\) REFERENCES \[(\w+)\] \(([^)]*)\)(?: ON DELETE (CASCADE|SET NULL|NO ACTION|SET DEFAULT))?(?: ON UPDATE (CASCADE|SET NULL|NO ACTION|SET DEFAULT))?$/.exec(line)))
        t.fks.set(c[1], { columns: cols(c[2]), parent: c[3], parentColumns: cols(c[4]), onDelete: c[5] ?? 'NO ACTION', onUpdate: c[6] ?? 'NO ACTION' });
      else if ((c = /^\[(\w+)\] AS (.*?)( PERSISTED(?: NOT NULL)?)?$/.exec(line))) t.columns.set(c[1], { computed: stripOuter(c[2]), persisted: Boolean(c[3]) });
      else if ((c = /^\[(\w+)\] (\S+(?:\(\d+(?:,\d+)?\)|\(max\))?)(.*)$/.exec(line))) {
        const rest = c[3];
        const def = /CONSTRAINT \[([^\]]+)\] DEFAULT (.*)$/.exec(rest);
        t.columns.set(c[1], {
          type: c[2].toLowerCase(),
          nullable: !/NOT NULL/.test(rest),
          identity: /IDENTITY/.test(rest),
          defaultName: def?.[1] ?? null,
          defaultValue: def ? stripOuter(def[2]) : null,
        });
      } else t.unparsed = [...(t.unparsed ?? []), line];
    }
    tables.set(m[1], t);
  }
  for (const m of sql.matchAll(/ALTER TABLE (?:\[dbo\]\.)?\[(\w+)\] ADD CONSTRAINT \[([^\]]+)\] FOREIGN KEY \(([^)]*)\) REFERENCES (?:\[dbo\]\.)?\[(\w+)\] \(([^)]*)\)(?: ON DELETE (CASCADE|SET NULL|NO ACTION|SET DEFAULT))?(?: ON UPDATE (CASCADE|SET NULL|NO ACTION|SET DEFAULT))?;/g))
    tables.get(m[1])?.fks.set(m[2], { columns: cols(m[3]), parent: m[4], parentColumns: cols(m[5]), onDelete: m[6] ?? 'NO ACTION', onUpdate: m[7] ?? 'NO ACTION' });
  for (const m of sql.matchAll(/CREATE (UNIQUE )?(?:NONCLUSTERED )?INDEX \[([^\]]+)\] ON (?:\[dbo\]\.)?\[(\w+)\] \(([^)]*)\)(?: WHERE (.*?))?;/g))
    tables.get(m[3])?.indexes.set(m[2], { unique: Boolean(m[1]), columns: cols(m[4]), filter: m[5] ? stripOuter(m[5]) : null });
  const comments = (sql.match(/sp_addextendedproperty/g) ?? []).length;
  return { tables, comments };
}

const ef = parse(read(efPath));
const ref = parse(read(mssqlPath));

// Migrations do Node ainda não aplicadas (pending/mssql-overlay.sql): entram na referência só o que o mssql.sql ainda não tem.
// OPCIONAL: sem o arquivo (situação atual, tudo aplicado em 27/11), a referência é só o mssql.sql.
const overlayPath = path.join(here, 'pending', 'mssql-overlay.sql');
const overlayText = fs.existsSync(overlayPath) ? read(overlayPath) : '';
const overlay = parse(overlayText);
const pending = [];
for (const [name, table] of overlay.tables) {
  if (ref.tables.has(name)) continue;
  ref.tables.set(name, table);
  pending.push(`tabela ${name}`);
}
for (const m of overlayText.matchAll(/ALTER TABLE \[dbo\]\.\[(\w+)\] ADD \[(\w+)\] (\S+) (NOT NULL|NULL)(?: CONSTRAINT \[([^\]]+)\] DEFAULT (.*))?;/g)) {
  const table = ref.tables.get(m[1]);
  if (!table || table.columns.has(m[2])) continue;
  table.columns.set(m[2], { type: m[3].toLowerCase(), nullable: m[4] === 'NULL', identity: false, defaultName: m[5] ?? null, defaultValue: m[6] ? stripOuter(m[6]) : null });
  pending.push(`coluna ${m[1]}.${m[2]}`);
}
const diffs = [];
const notes = [];
const counts = { tables: 0, columns: 0, pks: 0, checks: 0, fks: 0, indexes: 0 };
const add = (kind, where, detail) => diffs.push({ kind, where, detail });

for (const [name, r] of ref.tables) {
  const e = ef.tables.get(name);
  if (!e) { add('tabela', name, 'ausente na migration'); continue; }
  counts.tables++;
  for (const [col, rc] of r.columns) {
    const ec = e.columns.get(col);
    if (!ec) { add('coluna', `${name}.${col}`, 'ausente na migration'); continue; }
    counts.columns++;
    if (rc.computed !== undefined) {
      if (ec.computed === undefined) add('coluna', `${name}.${col}`, 'computada no mssql.sql, comum na migration');
      else if (loose(ec.computed) !== loose(rc.computed) || ec.persisted !== rc.persisted)
        add('coluna', `${name}.${col}`, `expressão: "${ec.computed}" x "${rc.computed}"`);
      else if (ec.computed !== rc.computed) notes.push(`${name}.${col}: expressão computada igual, só parênteses/espaços diferentes.`);
      continue;
    }
    for (const key of ['type', 'nullable', 'identity', 'defaultName'])
      if (ec[key] !== rc[key]) add('coluna', `${name}.${col}`, `${key}: migration=${ec[key]} | mssql.sql=${rc[key]}`);
    if (loose(defaultLiteral(ec.defaultValue)) !== loose(defaultLiteral(rc.defaultValue)))
      add('coluna', `${name}.${col}`, `default: migration=${ec.defaultValue} | mssql.sql=${rc.defaultValue}`);
  }
  for (const col of e.columns.keys()) if (!r.columns.has(col)) add('coluna', `${name}.${col}`, 'a mais na migration');

  if (JSON.stringify(e.pk) !== JSON.stringify(r.pk)) add('PK', name, `migration=${JSON.stringify(e.pk)} | mssql.sql=${JSON.stringify(r.pk)}`);
  else counts.pks++;

  for (const [ck, expr] of r.checks) {
    const ee = e.checks.get(ck);
    if (ee === undefined) add('CHECK', `${name}.${ck}`, 'ausente na migration');
    else if (loose(ee) !== loose(expr)) add('CHECK', `${name}.${ck}`, `"${ee}" x "${expr}"`);
    else counts.checks++;
  }
  for (const ck of e.checks.keys()) if (!r.checks.has(ck)) add('CHECK', `${name}.${ck}`, 'a mais na migration');

  for (const [fk, rf] of r.fks) {
    const efk = e.fks.get(fk);
    if (!efk) add('FK', `${name}.${fk}`, 'ausente na migration');
    else if (JSON.stringify(efk) !== JSON.stringify(rf)) add('FK', `${name}.${fk}`, `migration=${JSON.stringify(efk)} | mssql.sql=${JSON.stringify(rf)}`);
    else counts.fks++;
  }
  for (const fk of e.fks.keys()) if (!r.fks.has(fk)) add('FK', `${name}.${fk}`, 'a mais na migration');

  for (const [ix, ri] of r.indexes) {
    const ei = e.indexes.get(ix);
    if (!ei) add('índice', `${name}.${ix}`, 'ausente na migration');
    else if (ei.unique !== ri.unique || JSON.stringify(ei.columns) !== JSON.stringify(ri.columns) || loose(ei.filter) !== loose(ri.filter))
      add('índice', `${name}.${ix}`, `migration=${JSON.stringify(ei)} | mssql.sql=${JSON.stringify(ri)}`);
    else counts.indexes++;
  }
  for (const ix of e.indexes.keys()) if (!r.indexes.has(ix)) add('índice', `${name}.${ix}`, 'a mais na migration');
  if (e.unparsed) notes.push(`${name}: linhas não reconhecidas na migration: ${e.unparsed.join(' | ')}`);
  if (r.unparsed) notes.push(`${name}: linhas não reconhecidas no mssql.sql: ${r.unparsed.join(' | ')}`);
}
for (const name of ef.tables.keys()) if (!ref.tables.has(name)) add('tabela', name, 'a mais na migration');

const now = new Date().toISOString().slice(0, 10);
const report = `# Migration InitialCreate (EF Core) × generated/mssql.sql (catálogo do Node)

Gerado por \`node tools/catalog-to-ef/compare-mssql.mjs\` em ${now}. Compara \`docs/migration-initialcreate.sql\`
(\`dotnet ef migrations script\`) com o \`generated/mssql.sql\` do antigo backend Node (\`${path.basename(mssqlPath)}\` informado).

## Resultado

| Item | Iguais | Referência (mssql.sql) |
|---|---|---|
| Tabelas | ${counts.tables} | ${ref.tables.size} |
| Colunas (tipo, nulo, identity, default + nome DF_, computadas) | ${counts.columns} | ${[...ref.tables.values()].reduce((s, t) => s + t.columns.size, 0)} |
| Chaves primárias (nome e colunas) | ${counts.pks} | ${ref.tables.size} |
| CHECKs (nome e expressão) | ${counts.checks} | ${[...ref.tables.values()].reduce((s, t) => s + t.checks.size, 0)} |
| FKs (nome, colunas, referência, ON DELETE/UPDATE) | ${counts.fks} | ${[...ref.tables.values()].reduce((s, t) => s + t.fks.size, 0)} |
| Índices (nome, único, colunas/ordem, filtro) | ${counts.indexes} | ${[...ref.tables.values()].reduce((s, t) => s + t.indexes.size, 0)} |

**Diferenças de estrutura: ${diffs.length}.**

${pending.length ? `### Migrations do Node ainda não aplicadas (incluídas no modelo e na comparação)

O catalog.json e o mssql.sql atuais foram gerados antes de migrations Knex ainda não aplicadas. Elas foram transcritas em
tools/catalog-to-ef/pending/ (formato do catálogo e DDL no formato do gerador do Node) e entram no mapeamento, na migration e
nesta comparação: ${pending.join(', ')}.

**Quando forem aplicadas e o Node rodar npm run db:schema:snapshot, o catálogo será regenerado**: atualize
tests/Techub.BaseInstalada.Data.Tests/Schema/catalog.snapshot.json, rode de novo este comparador e o teste ModelMatchesCatalogTests.
O overlay passa a ser ignorado para o que já estiver no catálogo e pode ser apagado.
` : `Sem overlay de migrations pendentes: o catálogo e o mssql.sql do Node já incluem todas as migrations (as quatro de
27/11 — 20261127000000, 20261127050000, 20261127100000 e a de dados 20261127150000 — foram aplicadas no batch 24).
`}

${diffs.length ? '| Tipo | Onde | Detalhe |\n|---|---|---|\n' + diffs.map((d) => `| ${d.kind} | \`${d.where}\` | ${d.detail.replace(/\|/g, '\\|')} |`).join('\n') : 'Nenhuma: a migration cria a mesma estrutura do script de referência.'}

## Diferenças de forma (não mudam a estrutura)

- **Esquema**: o mssql.sql qualifica com \`[dbo].\`; a migration usa o esquema padrão do usuário (dbo).
- **FKs**: o mssql.sql cria as FKs depois das tabelas (\`ALTER TABLE ... ADD CONSTRAINT\`), com \`ON DELETE NO ACTION ON UPDATE NO ACTION\`
  explícitos; o EF cria as FKs dentro do \`CREATE TABLE\` (ordem topológica) e omite \`NO ACTION\` (é o padrão).
- **Índices e PKs**: \`CREATE NONCLUSTERED INDEX\`/\`PRIMARY KEY CLUSTERED\` explícitos no mssql.sql; o EF escreve
  \`CREATE INDEX\`/\`PRIMARY KEY\` (os mesmos padrões do SQL Server: índice não clusterizado, PK clusterizada).
- **Defaults**: mesmos nomes \`DF_<tabela>_<coluna>\` (\`UseNamedDefaultConstraints\`); o EF não põe parênteses em literais
  (\`DEFAULT N'ATIVO'\` × \`DEFAULT (N'ATIVO')\`) e escreve os defaults \`bit\` como \`CAST(1 AS bit)\` (× \`1\`): mesmo valor.
- **Colunas computadas** (\`active_*_key\`): mesma expressão; o EF não envolve em parênteses.
- **Transação e SETs**: o mssql.sql roda numa transação com \`XACT_ABORT\` e os \`SET\` de sessão; o script do EF abre
  transação por migration e cria \`__EFMigrationsHistory\`.
- **Comentários (MS_Description)**: ${ref.comments} no mssql.sql, ${ef.comments} na migration.
${notes.length ? '\n### Observações\n\n' + notes.map((n) => `- ${n}`).join('\n') + '\n' : ''}`;

fs.writeFileSync(reportPath, report, 'utf8');
console.log(JSON.stringify({ counts, differences: diffs.length, notes: notes.length, report: path.relative(root, reportPath) }, null, 2));
if (diffs.length) {
  for (const d of diffs.slice(0, 40)) console.log(`- [${d.kind}] ${d.where}: ${d.detail}`);
  process.exitCode = 1;
}
