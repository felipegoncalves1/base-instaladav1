# Fundacao de Escopo Operacional

> **Nota (B15 parte 2, 07/12/2026 — ADR-043):** o fundamento foi escrito para o backend Node (desligado). O conceito continua; desde o B04 a empresa e o Projeto ativos ficam na sessão do servidor (o cabeçalho `x-business-unit-id` não é mais lido) e a abrangência é explícita (AJ-USR-02). Os arquivos abaixo apontam para o .NET. Equivalências Node → .NET: [backend-dotnet/docs/mapa-node-dotnet.md](../backend-dotnet/docs/mapa-node-dotnet.md).

## Visao geral

Esta fundacao prepara o backend para os futuros CRUDs operacionais sem alterar o fluxo atual de autenticacao, aprovacao, refresh token, selecao de Business Unit e `/auth/me`.

O objetivo desta camada e garantir, de forma reutilizavel:

- BU ativa valida;
- permissoes CRUD por papel da BU ativa;
- escopo por projeto;
- validacoes basicas de consistencia entre entidades;
- filtros padronizados por `deleted_at`;
- auditoria de acesso negado em middlewares operacionais.

## Relacao entre BU, cliente, projeto, contrato, ativo e ciclo

- `business_units` e o contexto principal.
- `clientes` pertence a uma BU.
- `projetos` pertence a uma BU.
- `contratos` pertence a uma BU e a um `projeto`.
- `cliente_projetos` faz o vinculo N:N entre cliente e projeto dentro da mesma BU.
- `cliente_contratos` faz o vinculo N:N entre cliente e contrato dentro da mesma BU.
- `ativos` pertence a uma BU e funciona como cadastro mestre do equipamento.
- `base_instalada_ciclos` vincula operacionalmente:
  - `ativo`
  - `cliente`
  - `projeto`
  - `contrato`

## Regra de usuario com acesso global a BU

Se existir um registro ativo em `user_project_access` com:

- `access_type = GLOBAL_BU`
- `user_id` correspondente
- `business_unit_id` correspondente

o usuario tem acesso global aos projetos daquela BU.

Nesse caso:

- `isGlobalBuAccess = true`
- `accessMode = GLOBAL_BU`
- `allowedProjectIds = []`

## Regra de usuario restrito por projeto

Se nao existir `GLOBAL_BU`, mas existirem registros ativos em `user_project_access` com:

- `access_type = PROJECT_RESTRICTED`
- `projeto_id` preenchido

o usuario fica restrito aos projetos ativos daquela BU.

Nesse caso:

- `isGlobalBuAccess = false`
- `accessMode = PROJECT_RESTRICTED`
- `allowedProjectIds = [ids dos projetos autorizados e ativos]`

## Regra provisoria de compatibilidade

Enquanto nem todos os modulos usam `user_project_access`, o sistema mantem compatibilidade:

- se o usuario tem vinculo ativo em `user_business_units`
- e nao possui registros em `user_project_access`

entao o backend considera acesso global a BU por enquanto.

Essa regra deve ser revisada quando o escopo por projeto passar a ser obrigatorio.

## Como `getUserOperationalScope` funciona

Arquivo (.NET): `backend-dotnet/src/Techub.BaseInstalada.Application/Acesso/OperationalScopeService.cs`

Fluxo:

1. valida se existe vinculo ativo do usuario com a BU em `user_business_units`;
2. recupera `role_id` do vinculo;
3. calcula permissoes CRUD efetivas via `role_permissions` + `permissions`;
4. consulta `user_project_access` para a BU ativa;
5. decide entre:
   - `GLOBAL_BU`
   - `PROJECT_RESTRICTED`
   - compatibilidade provisoria com acesso global

Retorno:

```ts
{
  userId,
  businessUnitId,
  roleId,
  isGlobalBuAccess,
  allowedProjectIds,
  permissions,
  accessMode
}
```

## Como `applyBusinessUnitScope` funciona

Arquivo (.NET): filtro global de empresa do EF (`IBusinessUnitScoped` + `Shared/Techub.Core.Data/Interceptors/Interceptors.cs`) e `Application/Acesso/IsolamentoEmpresa.cs`

Uso:

```ts
const query = applyBusinessUnitScope(db('clientes'), activeBusinessUnitId);
```

Comportamento:

- aplica `where business_unit_id = ?`
- aplica `deleted_at is null`
- aceita alias/coluna customizada quando necessario

Exemplo com alias:

```ts
const query = applyBusinessUnitScope(db('clientes as c'), activeBusinessUnitId, 'c.business_unit_id');
```

## Como `applyProjectScope` funciona

Arquivo (.NET): `backend-dotnet/src/Techub.BaseInstalada.Application/Acesso/AccessModels.cs` (`OperationalScopeExtensions`)

Uso basico:

```ts
const scopedQuery = applyProjectScope(query, scope, { projectColumnName: 'projeto_id' });
```

Regras:

- se o usuario tem `GLOBAL_BU`, nao aplica filtro por projeto;
- se o usuario tem `PROJECT_RESTRICTED`, aplica `whereIn` com `allowedProjectIds`;
- se o usuario e restrito e nao possui projetos autorizados, retorna consulta vazia de forma segura;
- opcionalmente pode aceitar `allowEmptyProjects` para cenarios futuros com `projeto_id` nulo.

## Como `requireOperationalPermission` deve ser usado

Arquivo (.NET): `[RequirePermission]` em `backend-dotnet/src/Shared/Techub.Core.Api/Authorization/PermissionAuthorization.cs`

Exemplos:

```ts
requireActiveBusinessUnit
requireOperationalPermission('clientes', 'read')
requireOperationalPermission('projetos', 'create')
requireOperationalPermission('contratos', 'update')
requireOperationalPermission('base_instalada', 'delete')
```

Comportamento:

- exige usuario autenticado;
- exige BU ativa no cabecalho `x-business-unit-id`;
- calcula o escopo operacional da BU ativa;
- usa as permissoes efetivas do papel daquela BU;
- nega por padrao quando nao houver permissao explicita;
- registra auditoria de acesso negado quando possivel.

## Como os futuros CRUDs devem validar entidades da mesma BU

Arquivo (.NET): as validações ficam em cada service (ex.: `CicloService.ValidateEntitiesAsync`) e no isolamento por empresa

Helpers disponiveis:

- `validateBusinessUnitActive`
- `validateClienteBelongsToBu`
- `validateProjetoBelongsToBu`
- `validateContratoBelongsToBu`
- `validateContratoBelongsToProjeto`
- `validateClienteProjetoLink`
- `validateClienteContratoLink`
- `validateAtivoBelongsToBu`
- `validateNoActiveCycleForAtivo`

Uso esperado nos proximos lotes:

1. validar BU ativa;
2. validar se cada entidade pertence a mesma BU;
3. validar relacoes cruzadas:
   - contrato do projeto
   - cliente vinculado ao projeto
   - cliente vinculado ao contrato
4. validar regras especificas do dominio:
   - ativo sem ciclo ativo duplicado

## Exemplos de uso futuro

### Clientes

- listar clientes por BU ativa com `applyBusinessUnitScope`
- proteger leitura com `requireOperationalPermission('clientes', 'read')`

### Projetos

- listar projetos por BU ativa
- quando o usuario for restrito, aplicar `applyProjectScope`

### Contratos

- filtrar por BU ativa
- aplicar `applyProjectScope` sobre `projeto_id`
- validar se o contrato pertence ao projeto informado

### Ativos

- filtrar por BU ativa
- validar se o ativo pertence a BU

### Base Instalada

- filtrar por BU ativa
- aplicar `applyProjectScope` sobre `projeto_id`
- validar:
  - ativo da BU
  - cliente da BU
  - projeto da BU
  - contrato da BU e do projeto
  - vinculos cliente-projeto e cliente-contrato
  - ausencia de ciclo ativo duplicado para o ativo

## Pendencias conhecidas

- a regra de compatibilidade sem `user_project_access` ainda concede acesso global a BU;
- o frontend ainda nao consome `allowedProjectIds` para filtros visuais, apenas o backend os expoe em `/auth/me`;
- as validacoes de consistencia mais complexas ainda serao reforcadas nos services dos CRUDs operacionais;
- o seed legado destrutivo continua sendo uma pendencia separada e nao foi alterado neste lote.
