# Migration InitialCreate (EF Core) × generated/mssql.sql (catálogo do Node)

> **Relatório congelado (B15 parte 2, ADR-043):** a ferramenta que o gerou foi aposentada (`tools/README.md`) e o `mssql.sql` era do backend Node,
> desligado. As duas pontas não mudam mais (migrations existentes nunca são editadas).

Gerado por `node tools/catalog-to-ef/compare-mssql.mjs` em 2026-11-26. Compara `docs/migration-initialcreate.sql`
(`dotnet ef migrations script`) com `backend/src/database/schema/generated/mssql.sql`.

## Resultado

| Item | Iguais | Referência (mssql.sql) |
|---|---|---|
| Tabelas | 41 | 41 |
| Colunas (tipo, nulo, identity, default + nome DF_, computadas) | 538 | 538 |
| Chaves primárias (nome e colunas) | 41 | 41 |
| CHECKs (nome e expressão) | 35 | 35 |
| FKs (nome, colunas, referência, ON DELETE/UPDATE) | 56 | 56 |
| Índices (nome, único, colunas/ordem, filtro) | 251 | 251 |

**Diferenças de estrutura: 0.**

Sem overlay de migrations pendentes: o catálogo e o mssql.sql do Node já incluem todas as migrations (as quatro de
27/11 — 20261127000000, 20261127050000, 20261127100000 e a de dados 20261127150000 — foram aplicadas no batch 24).


Nenhuma: a migration cria a mesma estrutura do script de referência.

## Diferenças de forma (não mudam a estrutura)

- **Esquema**: o mssql.sql qualifica com `[dbo].`; a migration usa o esquema padrão do usuário (dbo).
- **FKs**: o mssql.sql cria as FKs depois das tabelas (`ALTER TABLE ... ADD CONSTRAINT`), com `ON DELETE NO ACTION ON UPDATE NO ACTION`
  explícitos; o EF cria as FKs dentro do `CREATE TABLE` (ordem topológica) e omite `NO ACTION` (é o padrão).
- **Índices e PKs**: `CREATE NONCLUSTERED INDEX`/`PRIMARY KEY CLUSTERED` explícitos no mssql.sql; o EF escreve
  `CREATE INDEX`/`PRIMARY KEY` (os mesmos padrões do SQL Server: índice não clusterizado, PK clusterizada).
- **Defaults**: mesmos nomes `DF_<tabela>_<coluna>` (`UseNamedDefaultConstraints`); o EF não põe parênteses em literais
  (`DEFAULT N'ATIVO'` × `DEFAULT (N'ATIVO')`) e escreve os defaults `bit` como `CAST(1 AS bit)` (× `1`): mesmo valor.
- **Colunas computadas** (`active_*_key`): mesma expressão; o EF não envolve em parênteses.
- **Transação e SETs**: o mssql.sql roda numa transação com `XACT_ABORT` e os `SET` de sessão; o script do EF abre
  transação por migration e cria `__EFMigrationsHistory`.
- **Comentários (MS_Description)**: 0 no mssql.sql, 0 na migration.
