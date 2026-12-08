# Ferramentas do backend .NET

Desde a **B15 parte 2** (ADR-043) nenhuma ferramenta depende da pasta do backend Node (`../backend`), que foi desligada.

| Ferramenta | Situação | Para quê |
|---|---|---|
| `Techub.BaseInstalada.DataLoad/` | Ativa | Carga dos dados do MySQL do Node para o SQL Server já migrado até a migration de base (ADR-026). Lê o esquema de destino do **modelo da migration de base** (`EfSchemaReader`, sem arquivo do Node) e as conexões só das variáveis de ambiente (`BI_DATALOAD_MYSQL`, `ConnectionStrings__BaseInstalada`). Como rodar: `../README.md`, "Carga dos dados". |
| `Techub.BaseInstalada.Smoke/` | Ativa (B15 parte 2) | Teste de fumaça da Api no ar — porte do `backend/scripts/smoke-homolog.ts`. Só HTTP; credencial só por variável de ambiente (`SMOKE_LOGIN`/`SMOKE_PASSWORD` ou `SMOKE_TOKEN`). `dotnet run --project tools/Techub.BaseInstalada.Smoke -- --url http://localhost:3000` (`--help` mostra as opções). Testado contra a Api em memória em `tests/Techub.BaseInstalada.Api.Tests/SmokeApiTests.cs`. |
| `catalog-to-ef/generate.mjs` | **Aposentada** | Gerou na fase 1 as entidades e os mapeamentos EF a partir do `catalog.json` e do `generated/mssql.sql` do Node. Desde o B01 as entidades e os mapeamentos evoluem à mão e pelas migrations do .NET: rodar de novo **apagaria** o que as histórias acrescentaram. Sem `--catalog` e `--mssql` explícitos, só explica e sai (código 2). |
| `catalog-to-ef/compare-mssql.mjs` | **Aposentada** | Comparou a migration `InitialCreate` com o `generated/mssql.sql` do Node (0 diferenças, relatório congelado em `../docs/migration-vs-mssql.md`). As duas pontas não mudam mais (migrations existentes nunca são editadas). Sem `--mssql` explícito, só explica e sai (código 2). |
| `domain-event-catalog/generate.mjs` | **Aposentada** (já "não rode mais" desde o B07) | Gerava o `DomainEventCatalog.json` a partir do `DomainEventCatalog.ts` do Node. O JSON embutido em `src/Techub.BaseInstalada.Application/Eventos/` é a fonte e tem tipos só do .NET (`vinculo_cliente.*`, `conciliacao.*`, `base_instalada.estado_ciclos`...), que o gerador apagaria. Sem `--source` explícito, só explica e sai (código 2). |

Os três scripts aposentados ficam no repositório só como registro de como o mapeamento e o catálogo nasceram; não precisam do Node para
nada. As cópias locais que os testes usam (o catálogo do banco do Node de 27/11) estão em
`../tests/Techub.BaseInstalada.Data.Tests/Schema/catalog.snapshot.json`.
