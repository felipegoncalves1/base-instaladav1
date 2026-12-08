# Dados iniciais (seeds) — backend .NET

> Reescrito na **B15 parte 2** (ADR-043). Os seeds do Knex (`00_system_seed`, permissões operacionais, homologação, dados de exemplo) saíram com o
> backend Node. As credenciais padrão de desenvolvimento que este documento listava eram as desses seeds: se alguma conta ainda usa senha padrão no
> banco, troque-a.

## Como o banco ganha os dados

1. **Esquema:** as migrations do EF (`backend-dotnet/src/Techub.BaseInstalada.Data/Migrations`). As duas primeiras são a base (o esquema do Node).
2. **Dados existentes:** a carga do MySQL do Node com `tools/Techub.BaseInstalada.DataLoad` (usuários, perfis, permissões, empresas e todos os
   cadastros), feita no banco só até a migration de base ([`backend-dotnet/README.md`, "Carga dos dados"](../backend-dotnet/README.md)).
3. **Catálogo de permissões e conversões:** as migrations das histórias (`B01_…` a `B15_…`) incluem os módulos novos no catálogo de permissões (com o
   perfil Administrador onde a história pede) e rodam as conversões de dados com relatório. Não há seed separado.
4. **Primeiro administrador global** (banco sem a conta `master`): `backend-dotnet/docs/conceder-admin-global.sql`.

## Banco novo, sem carga (desenvolvimento)

```bash
cd backend-dotnet
dotnet tool restore
# conexão só no processo: $env:ConnectionStrings__BaseInstalada = [Environment]::GetEnvironmentVariable('ConnectionStrings__BaseInstalada','User')
dotnet ef database update --project src/Techub.BaseInstalada.Data --startup-project src/Techub.BaseInstalada.Data
```

O banco fica só com o esquema e os dados que as migrations das histórias incluem; usuários, perfis e empresas vêm da carga do MySQL. Num banco
totalmente novo, sem carga, a primeira conta precisa ser criada direto no banco (com o hash bcrypt de uma senha forte) e receber o administrador
global pelo script acima; as demais contas são criadas pela tela de usuários. O caminho normal do desenvolvimento é o banco `baseinstalada_dev`
já carregado.

## Novo módulo de permissão

Inclua o módulo numa migration de dados da história (veja como os blocos B01 em diante fazem: `permissions` + `role_permissions` do Administrador,
idempotente) e registre a mudança em `tests/Techub.BaseInstalada.Data.Tests/Schema/dotnet-evolucoes.json` quando houver esquema.
