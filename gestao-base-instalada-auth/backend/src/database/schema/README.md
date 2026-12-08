# Catálogo de schema ("migrator" multi-banco)

Esta pasta guarda **a estrutura completa do banco** em formato independente de SGBD e sabe recriá-la em **MySQL**, **SQL Server** (destino do plano .NET + EF Core) e **PostgreSQL**.

| Arquivo | O que é |
|---|---|
| `catalog.json` | Catálogo canônico **gerado**: tabelas, colunas (tipo portável, unsigned, null, default, auto-increment, coluna gerada, comentário, tipo MySQL original), PK, FKs (ON DELETE/UPDATE), índices/únicos (prefixo, ordem), CHECKs e a lista de migrations Knex aplicadas. Uma linha por coluna/índice/FK, o que deixa o diff legível. |
| `generated/mysql.sql` | DDL MySQL 8 (recria o banco atual). |
| `generated/mssql.sql` | DDL SQL Server 2016+ (T-SQL), numa transação única. |
| `generated/postgres.sql` | DDL PostgreSQL 12+, numa transação única. |
| `introspect.ts` | Lê o MySQL atual **somente com SELECT** (information_schema + knex_migrations) e monta o catálogo. |
| `generators/` | Geradores de DDL por dialeto (ordem topológica, mapeamento de tipos, cascatas). |
| `diff.ts` / `check.ts` | Comparam o banco atual com o `catalog.json`. |
| `create.ts` | Aplica o catálogo num banco **vazio** de destino. |
| `snapshot.ts` / `ddl.ts` | Os comandos que regravam o catálogo e os `.sql`. |

> Nada aqui substitui as migrations Knex: elas continuam sendo a forma de **alterar** o banco atual. O catálogo é a **fotografia** do resultado, pronta para recriar o banco em outro SGBD.

## Comandos (rodar dentro de `backend/`)

| Comando | Faz |
|---|---|
| `npm run db:schema:snapshot` | Lê o MySQL atual (somente leitura) → regrava `catalog.json` e os 3 `generated/*.sql`. Se nada mudou, não mexe nos arquivos. |
| `npm run db:migrate:snapshot` | `db:migrate` + `db:schema:snapshot` em sequência (atalho da rotina). |
| `npm run db:schema:check` | Compara o banco atual com o `catalog.json` (tabela/coluna/índice/FK/CHECK/migration a mais, a menos ou diferente) e confere se os `.sql` estão em dia. Sai com código **1** se houver divergência. |
| `npm run db:schema:ddl` | Regera os `.sql` só a partir do `catalog.json` (não precisa de banco). `-- --check` só confere. |
| `npm run db:schema:create -- --dry-run --client=mssql` | Imprime o SQL que seria aplicado (não conecta, não precisa de driver). |
| `npm run db:schema:create` | Aplica num banco vazio de destino (ver "Como trocar de banco"). |

## Rotina obrigatória (a cada migration ou funcionalidade nova)

1. Criar a migration Knex em `src/database/migrations/` (como sempre).
2. Aplicar no banco de desenvolvimento e tirar o snapshot:
   `npm run db:migrate:snapshot` (ou `npm run db:migrate` e depois `npm run db:schema:snapshot`).
3. Revisar o diff de `catalog.json` e `generated/*.sql` — em especial os **AVISOS DE PORTABILIDADE** no cabeçalho de `generated/mssql.sql`.
4. Versionar a migration **junto** com `catalog.json` e `generated/*.sql`.

**A trava:** o teste `src/tests/schema-catalog.test.ts` (roda em `npm run test:unit`, sem banco) reprova se:
- existir migration na pasta que não está em `catalog.migrations` (esqueceu o snapshot);
- algum `generated/*.sql` não bater com o que os geradores produzem a partir do `catalog.json`;
- o `catalog.json` tiver sido editado à mão (formato não canônico).

Alteração manual no banco (fora de migration) aparece no `npm run db:schema:check`.

## Como trocar de banco

### SQL Server (recomendado para o .NET)

1. Criar o banco **vazio** com collation case/accent-insensitive (mesmo comportamento do `utf8mb4_0900_ai_ci` do MySQL):
   ```sql
   CREATE DATABASE [base_instalada] COLLATE Latin1_General_CI_AI;
   -- Latin1_General_100_CI_AI é a versão mais nova da mesma collation e também serve.
   ```
2. Criar a estrutura, por **um** dos caminhos:
   - **Script:** `sqlcmd -S <servidor> -d base_instalada -I -b -f 65001 -i src/database/schema/generated/mssql.sql` (ou abrir no SSMS e executar). O `-I` liga `QUOTED_IDENTIFIER`, exigido pelos índices filtrados; o script já faz os `SET` necessários.
   - **Pelo Node:** instalar o driver só na máquina que vai aplicar (`npm install --no-save tedious`) e rodar:
     ```bash
     # PowerShell: $env:TARGET_DB_CLIENT="mssql"; $env:TARGET_DB_HOST="srv"; ...
     TARGET_DB_CLIENT=mssql TARGET_DB_HOST=srv TARGET_DB_PORT=1433 \
     TARGET_DB_USER=usuario TARGET_DB_PASSWORD=*** TARGET_DB_NAME=base_instalada \
     npm run db:schema:create -- --dry-run   # confira
     npm run db:schema:create                # aplica
     ```
     `TARGET_DB_TRUST_CERT=true` aceita certificado autoassinado (homologação).
3. Migrar os dados (fora do escopo deste módulo): carregar as tabelas na ordem de criação do script (pais antes de filhos), usar `SET IDENTITY_INSERT [dbo].[tabela] ON/OFF` para manter os ids e, no fim, `DBCC CHECKIDENT ('dbo.tabela', RESEED)` em cada tabela com IDENTITY.
4. Rodar o seed de referência (perfis, permissões, módulos) — o catálogo guarda **estrutura**, não dados.

**Salvaguardas do `db:schema:create`:** recusa se o destino já tiver tabelas (`--force` só pula essa checagem, nunca apaga nada), se o destino for o próprio banco atual (mesmo host/porta/nome do `DB_*`) e se houver migration fora do catálogo (`--allow-stale` para ignorar). SQL Server/Postgres rodam numa transação (falhou = nada criado); no MySQL o DDL não é transacional (se falhar, recrie o banco de destino). `--baseline-knex` cria `knex_migrations` e marca as migrations do catálogo como aplicadas — use só se o destino continuar usando migrations Knex (não faz sentido com EF Core).

O `create.ts` usa o Knex como conexão/transação e executa via `schema.raw` **exatamente os comandos do gerador** que produz o `generated/<dialeto>.sql`. Assim, o que foi revisado no `.sql` é o que é aplicado (o schema builder de alto nível do Knex não expressa índice filtrado, coluna computada, prefixo de índice nem o rebaixamento de cascata).

### PostgreSQL

`psql -v ON_ERROR_STOP=1 -d <banco> -f src/database/schema/generated/postgres.sql`, ou `TARGET_DB_CLIENT=postgres` + `npm install --no-save pg` + `npm run db:schema:create`. Após carregar dados com ids explícitos: `SELECT setval(pg_get_serial_sequence('"tabela"', 'id'), max(id)) FROM "tabela";`.

### Outro MySQL (servidor novo)

`generated/mysql.sql` ou `TARGET_DB_CLIENT=mysql npm run db:schema:create -- --baseline-knex` (o baseline permite continuar com `knex migrate:latest` no banco novo).

## Caminho para o .NET (EF Core)

1. Criar o banco SQL Server com `generated/mssql.sql` (passos acima).
2. Gerar o modelo a partir do banco (database-first):
   ```bash
   dotnet ef dbcontext scaffold "Server=srv;Database=base_instalada;User Id=...;Password=...;TrustServerCertificate=True" \
     Microsoft.EntityFrameworkCore.SqlServer --output-dir Entities --context-dir Data --context AppDbContext --no-onconfiguring
   ```
   O scaffold lê PKs, FKs, índices (inclusive os filtrados), CHECKs, defaults e colunas computadas (`active_*_key` aparecem como `HasComputedColumnSql`). `int` vira `int` no C# (por isso `int unsigned` foi mapeado para `int`).
3. A partir daí, as mudanças passam a ser migrations do EF Core (`dotnet ef migrations add ...`). Enquanto o backend Node existir, mantenha a rotina deste README para os dois lados não divergirem.
4. Pontos a tratar no código .NET: preencher `updated_at` nas atualizações (ver "ON UPDATE" abaixo) e as cascatas eventualmente rebaixadas (veja os avisos no cabeçalho do `mssql.sql`; hoje não há nenhuma).

## Decisões de mapeamento

| MySQL | SQL Server | PostgreSQL |
|---|---|---|
| `int unsigned` / `int` | `int` | `integer` |
| `bigint unsigned` | `bigint` | `bigint` |
| `tinyint` (com sinal) | `smallint` (tinyint do SQL Server é 0..255) | `smallint` |
| `tinyint(1)` (boolean) | `bit` | `boolean` |
| `AUTO_INCREMENT` | `IDENTITY(1,1)` | `GENERATED BY DEFAULT AS IDENTITY` |
| `varchar(n)` / `char(n)` | `nvarchar(n)` / `nchar(n)` (`max` se n > 4000) | `varchar(n)` / `char(n)` |
| `char(36)` (uuid do Knex) | `uniqueidentifier` | `uuid` |
| `text` / `mediumtext` / `longtext` | `nvarchar(max)` | `text` |
| `json` | `nvarchar(max)` + `CHECK (ISJSON(col) = 1)` | `jsonb` |
| `blob` / `mediumblob` / `longblob` | `varbinary(max)` | `bytea` |
| `enum('a','b')` | `nvarchar(maior valor)` + `CHECK (col IN (N'a', N'b'))` | `varchar` + `CHECK` |
| `decimal(p,s)` | `decimal(p,s)` (máx. 38) | `numeric(p,s)` |
| `datetime(p)` | `datetime2(p)` | `timestamp(p)` |
| `timestamp(p)` | `datetime2(p)` | `timestamptz(p)` |
| `DEFAULT CURRENT_TIMESTAMP` | `DEFAULT (SYSDATETIME())` (constraint nomeada `DF_tabela_coluna`) | `DEFAULT CURRENT_TIMESTAMP` |
| coluna `GENERATED ... STORED/VIRTUAL` | coluna computada (`PERSISTED` quando STORED) | `GENERATED ALWAYS AS (...) STORED` |

**unsigned:** não existe no SQL Server nem no Postgres. Foi **removido** (`int unsigned` → `int`, `bigint unsigned` → `bigint`). O mapeamento é uma função só do tipo, e o MySQL exige tipos idênticos nos dois lados de uma FK; portanto pai e filho sempre recebem o mesmo tipo (o teste confere isso para todas as FKs). Custo: o teto dos ids cai de 4,29 bi para 2,14 bi (`int`) — muito acima do volume real. Alternativa, se um dia for preciso: trocar o mapeamento de `integer unsigned` para `bigint` em `generators/mssql.ts` (afeta todas as FKs juntas, mantendo a consistência).

**UNIQUE com NULL:** no MySQL um UNIQUE aceita vários NULL; no SQL Server, só um. Por isso, todo UNIQUE com coluna anulável vira **índice único filtrado** `WHERE col IS NOT NULL` (semântica idêntica). O padrão de soft delete do projeto (`active_unique_key` = `CASE WHEN deleted_at IS NULL THEN 1 ELSE NULL END` dentro do UNIQUE) é traduzido para o filtro equivalente (`WHERE [deleted_at] IS NULL`, ou `... AND [situacao] = N'ATIVO'`), porque o SQL Server não aceita coluna computada no filtro. No Postgres o UNIQUE já aceita vários NULL e nada muda.

**Cascatas:** o SQL Server recusa FKs que formem ciclos ou **múltiplos caminhos de cascata** (erro 1785). O gerador simula essa regra (para DELETE e UPDATE, na ordem em que as FKs são criadas) e rebaixa a FK problemática para `NO ACTION`, com `-- AVISO` no script e no cabeçalho; a aplicação passa a ser responsável por essa exclusão. `RESTRICT` vira `NO ACTION` (mesmo efeito). No catálogo atual **nenhuma** cascata precisou ser rebaixada.

**ON UPDATE CURRENT_TIMESTAMP:** não existe no SQL Server nem no Postgres. O script marca a coluna com comentário e um aviso; a aplicação/EF deve preencher (`SaveChanges` interceptor) ou criar trigger. No banco atual nenhuma coluna usa esse recurso: os `updated_at` só têm `DEFAULT CURRENT_TIMESTAMP` e são atualizados explicitamente pela aplicação onde ela o faz — comportamento que se mantém igual no SQL Server.

## Limitações conhecidas

- Guarda só **estrutura**: dados, seeds, views, triggers, procedures, eventos e usuários/grants ficam de fora (views encontradas são avisadas no snapshot).
- Índice com **prefixo** no MySQL (`nome(120)`) vira índice na coluna inteira no SQL Server/Postgres (comentado no script). O único UNIQUE com prefixo (`webhook_deliveries.idx_wdel_idempotency`) passa a valer na coluna inteira — único aviso atual do `mssql.sql`.
- FULLTEXT/SPATIAL e índices funcionais (expressão) do MySQL são omitidos fora do MySQL, com aviso.
- CHECKs e expressões de colunas geradas fora do padrão `CASE WHEN ... THEN x ELSE NULL END` são traduzidos só trocando aspas/identificadores; se usarem funções do MySQL, o script avisa para revisar.
- `TIMESTAMP` do MySQL converte pelo fuso da sessão (`-03:00` na aplicação); `datetime2` não guarda fuso: os valores carregados devem estar no horário que a aplicação espera.
- Collation por coluna diferente da tabela não é versionada (o snapshot avisa; hoje não existe).
- Os arquivos `.sql` gerados são ASCII nos comentários; se um dia houver literais com acento, execute com `-f 65001` (UTF-8) no `sqlcmd`.
