# Backend — testes automatizados (.NET)

> Reescrito na **B15 parte 2** (ADR-043). Os testes Jest do backend Node (`test:unit`/`test:integration`, fixtures `buildFixture`/`forceStatus`
> no MySQL) saíram com o Node. Detalhes: [`backend-dotnet/README.md`, "Testes"](../backend-dotnet/README.md).

## Executando

Na pasta `backend-dotnet` (xUnit v3 com Microsoft.Testing.Platform):

```bash
dotnet build Techub.BaseInstalada.slnx        # 0 avisos (TreatWarningsAsErrors)
dotnet test                                   # todos; a suíte SQL Server aparece como ignorada sem a variável abaixo
dotnet test --project tests/Techub.BaseInstalada.Api.Tests --filter-class "*CiclosTransicaoApiTests"   # uma classe
```

## Projetos de teste

| Projeto | Cobre | Banco |
|---|---|---|
| `Techub.BaseInstalada.Domain.Tests` | Regras puras (CNPJ, máquina de estados do ciclo, regras das entidades) | — |
| `Techub.BaseInstalada.Application.Tests` | Services e regras da aplicação | EF InMemory |
| `Techub.BaseInstalada.Data.Tests` | Modelo do EF × catálogo do banco de base (`Schema/catalog.snapshot.json`) e as evoluções das migrations (`Schema/dotnet-evolucoes.json`) | — |
| `Techub.BaseInstalada.Api.Tests` | Rotas de ponta a ponta com `WebApplicationFactory` (`ApiFactory`), dublês de SMTP/AD/DNS; o teste de fumaça (`SmokeApiTests`) | EF InMemory |
| `Techub.BaseInstalada.ArchitectureTests` | Dependências entre camadas e o isolamento por empresa | — |
| `Techub.BaseInstalada.Worker.Tests` | Despachante de webhooks e a rotina do estado diário | EF InMemory |
| `Techub.BaseInstalada.DataLoad.Tests` | Ferramenta de carga MySQL → SQL Server (origem e destino em memória) | — |
| `Techub.BaseInstalada.SqlServer.Tests` | Migrations, collation, índices filtrados, SEQUENCE, gravações condicionais com corrida real, transações | SQL Server real (opcional) |

## Suíte em SQL Server real

Só roda com `BI_SQLSERVER_TEST_CONNECTION` (o `Database` é ignorado): cria um banco `bi_tests_<data>_<hex>`, aplica as migrations, roda e apaga o
banco. Use um servidor de testes com `dbcreator`, nunca o banco de desenvolvimento nem o de produção.

```powershell
$env:BI_SQLSERVER_TEST_CONNECTION = [Environment]::GetEnvironmentVariable('ConnectionStrings__BaseInstalada','User')
dotnet test --project tests/Techub.BaseInstalada.SqlServer.Tests
```

## Isolamento

- Cada teste da Api chama `ApiFactory.ResetAsync()`: banco InMemory novo com os dados de referência.
- A Api dos testes roda com `NODE_ENV=test` e **não carrega os user-secrets** de quem roda os testes (ADR-043); a configuração dos testes vem só do
  `ApiFactory`.
- Nenhum teste envia e-mail, conecta em LDAP, consulta DNS ou faz HTTP externo.
