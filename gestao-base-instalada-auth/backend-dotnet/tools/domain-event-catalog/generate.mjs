// Gerava o catálogo de eventos de domínio do .NET a partir do catálogo do Node (DomainEventCatalog.ts do antigo backend),
// a fonte da verdade enquanto os dois backends existiram. Lê o arquivo TypeScript sem executar o backend: tira o import e
// as anotações de tipo, avalia só as constantes de origem e o array DOMAIN_EVENT_CATALOG e grava o JSON embutido na
// Application (src/Techub.BaseInstalada.Application/Eventos/DomainEventCatalog.json), na mesma ordem e com os mesmos campos
// (eventType, description, aggregateType, schemaVersion, requiresBusinessUnit, origins, dataExample).
//
// Uso (na pasta backend-dotnet): node tools/domain-event-catalog/generate.mjs --source <DomainEventCatalog.ts>
// APOSENTADO na B15 parte 2 (ADR-043): o backend Node (backend/) foi desligado e o DomainEventCatalog.json embutido na Application é a fonte desde o B07 — tem
// tipos só do .NET (vinculo_cliente.*, conciliacao.*, base_instalada.estado_ciclos...) que o gerador apagaria. Sem os caminhos explícitos dos arquivos de
// origem, o script só explica e sai (código 2) — veja tools/README.md.

import fs from 'node:fs';
import path from 'node:path';
import vm from 'node:vm';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(here, '..', '..');
const arg = (name, fallback) => {
  const i = process.argv.indexOf(`--${name}`);
  return i > 0 ? process.argv[i + 1] : fallback;
};
const sourcePath = arg('source');
if (!sourcePath) {
  console.error('Aposentado (B15 parte 2, ADR-043): edite src/Techub.BaseInstalada.Application/Eventos/DomainEventCatalog.json; veja tools/README.md.');
  process.exit(2);
}
const outputPath = path.join(root, 'src', 'Techub.BaseInstalada.Application', 'Eventos', 'DomainEventCatalog.json');

const source = fs.readFileSync(sourcePath, 'utf8').replace(/^﻿/, '').replace(/\r\n/g, '\n');

// Só o trecho das constantes até o fim do array (antes dos helpers de consulta).
const start = source.indexOf('const ALL_ORIGINS');
const end = source.indexOf('// ─── Lookup helpers');
if (start < 0 || end < 0) throw new Error('Formato inesperado do DomainEventCatalog.ts (constantes ou helpers não encontrados).');
const body = source.slice(start, end)
  .replace(/^export\s+/gm, '')
  .replace(/:\s*EventOrigin\[\]/g, '')
  .replace(/:\s*DomainEventCatalogEntry\[\]/g, '');

const context = {};
vm.runInNewContext(`${body}\nthis.result = DOMAIN_EVENT_CATALOG;`, context);
const catalog = context.result;
if (!Array.isArray(catalog) || catalog.length === 0) throw new Error('DOMAIN_EVENT_CATALOG vazio ou não encontrado.');

const keys = ['eventType', 'description', 'aggregateType', 'schemaVersion', 'requiresBusinessUnit', 'origins', 'dataExample'];
const entries = catalog.map((entry) => Object.fromEntries(keys.map((k) => [k, entry[k] ?? null])));
const seen = new Set();
for (const e of entries) {
  if (seen.has(e.eventType)) throw new Error(`eventType repetido no catálogo: ${e.eventType}`);
  seen.add(e.eventType);
}

fs.writeFileSync(outputPath, `${JSON.stringify(entries, null, 2)}\n`, 'utf8');
console.log(`${entries.length} eventos gravados em ${path.relative(root, outputPath)}`);
