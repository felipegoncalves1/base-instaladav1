# Arquitetura do backend .NET da Gestão de Base Instalada

Visão das camadas, dos projetos comuns (Core) e um guia passo a passo para portar os próximos módulos do Node seguindo
o que foi feito em Clientes. As decisões e os porquês estão em [decisoes.md](decisoes.md); o inventário do que falta,
em [portabilidade.md](portabilidade.md).

## 1. Solução e camadas

```
Techub.BaseInstalada.slnx
├── 0 - Apps
│   ├── Techub.BaseInstalada.Api       controllers finos, autenticação JWT (compatível com o Node), hosting, SMTP (MailKit) e AD (Novell)
│   └── Techub.BaseInstalada.Worker    despachante de webhooks (Outbox domain_events → webhook_deliveries, conexão HTTP protegida) e a fila de e-mails (esqueleto)
├── 1 - Application
│   └── Techub.BaseInstalada.Application  services por módulo, DTOs, validadores, portas (interfaces)
├── 2 - Domain
│   └── Techub.BaseInstalada.Domain    uma entidade por tabela (41) + regras em arquivos parciais (*.Rules.cs)
├── 3 - Infra / 3.1 - Data
│   └── Techub.BaseInstalada.Data      DbContext, Map/ (uma config por entidade), repositórios, trilha, outbox, migrations
├── 4 - QA
│   ├── Techub.BaseInstalada.Domain.Tests        CNPJ, entidades, compatibilidade JS, mascaramento
│   ├── Techub.BaseInstalada.Application.Tests   services com dublês (Clientes, Auth, permissões, concorrência)
│   ├── Techub.BaseInstalada.Data.Tests          modelo × catálogo do Node, filtros globais, interceptors
│   ├── Techub.BaseInstalada.Api.Tests           contrato HTTP com WebApplicationFactory + EF InMemory
│   ├── Techub.BaseInstalada.Worker.Tests        despachante de webhooks com EF InMemory, HttpMessageHandler dublê e relógio ajustável
│   ├── Techub.BaseInstalada.ArchitectureTests   direção das dependências, Core isolado, autorização explícita
│   ├── Techub.BaseInstalada.DataLoad.Tests      ferramenta de carga com origem/destino em memória (ordem, conversões, recusas, SEQUENCE, relatório)
│   └── Techub.BaseInstalada.SqlServer.Tests     SQL Server REAL, só com BI_SQLSERVER_TEST_CONNECTION (banco dedicado criado das migrations e apagado)
├── 5 - Tools
│   └── Techub.BaseInstalada.DataLoad  console da carga MySQL (MySqlConnector) → SQL Server (SqlBulkCopy): --dry-run / --execute [--skip-orphans] (ADR-026)
└── Shared (NuGet interno)
    ├── Techub.Core.Domain  ├── Techub.Core.Application  ├── Techub.Core.Data  └── Techub.Core.Api
```

Direção das dependências (conferida por teste):

```
Api ──► Application ──► Domain ──► Core.Domain
 │          │                         ▲
 │          └──► Core.Application ────┘
 ├──► Data ──► Application, Core.Data ──► Core.Application
 └──► Core.Api ──► Core.Application
Worker ──► Data, Application (nunca Api)
DataLoad (tools) ──► Data (o modelo do EF, sem conexão) + MySqlConnector — nunca Api; só a ferramenta conhece o MySQL
Core.* nunca referencia Techub.BaseInstalada.*
```

- **Domain** só conhece o .NET e o Core.Domain.
- **Application** não conhece EF Core, ASP.NET, SqlClient, bcrypt, JWT, ClosedXML, MailKit nem a biblioteca LDAP: fala com o mundo por portas
  (`IClienteRepository`, `IAuthTokenService`, `IPasswordHasher`, `IAuditTrail`, `ISpreadsheetWriter`, `IEmailTransport`, `ILdapConnector`...),
  implementadas no Data, na Api ou no Core.Api.
- **Data** não conhece a Api nem o ASP.NET.

## 2. Uma requisição, de ponta a ponta (PUT /api/v1/clientes/12)

1. `RequestContextMiddleware` (Core.Api): `x-request-id`/`x-correlation-id` recebidos ou gerados, devolvidos nos
   cabeçalhos e no `metadata`.
2. `ApiExceptionHandler`, 404/405 → "Rota não encontrada.", cabeçalhos de segurança e guarda de Content-Type.
3. `NodeJwtAuthenticationHandler`: confere o token (HS256, `JWT_SECRET`), relê o usuário (existe, não excluído, ATIVO) e — desde o bloco B04 — a
   sessão do servidor do token (`sid`): `SessionContextService.VerifyAsync` lê numa consulta a sessão, a empresa e o vínculo, confere e ajusta o
   contexto (empresa e Projeto ativos) e preenche o `ICurrentSessionContext`. Recusa → desafio com o erro do Node (401/403) ou 401
   `NO_COMPANY_AVAILABLE`.
4. `[RequirePermission("clientes", PermissionAction.Update)]` → `PermissionAuthorizationHandler` →
   `PermissionService`: a empresa ativa da sessão (o cabeçalho `x-business-unit-id` não é mais lido), escopo operacional (GLOBAL_BU / PROJECT_RESTRICTED,
   Projeto ativo), somente consulta e `can_update`. Ativa a empresa (`BusinessUnitContext`) e o escopo (`OperationalScopeContext`). Recusa → envelope com
   `details: [{ code, moduleName, action }]` e registro `acesso_negado_operacional`; contexto retirado nesta requisição → 409 `context_invalidated`.
5. `ClientesController.Update` (fino): traduz rota/corpo para `ClienteService.UpdateAsync`.
6. `ClienteService`: valida (FluentValidation, ordem do Node), confere unicidade e versão, planeja os vínculos, grava
   numa transação (`IUnitOfWork`), escreve a trilha e o evento `cliente.alterado`.
7. `BaseInstaladaDbContext`: filtros `BusinessUnit` e `SoftDelete` em toda consulta; interceptors (BU, datas, versão).
8. O `Result` volta ao controller → `FromResult` → envelope `{ success, message, data, metadata }` ou de erro.

## 3. Convenções

| Assunto | Convenção |
|---|---|
| Entidade | `Domain/<Módulo>/<Entidade>.cs` (propriedades = colunas) + `<Entidade>.Rules.cs` (fábricas, regras, constantes) |
| Mapeamento | `Data/Map/<Módulo>/<Entidade>Config.cs : EntityConfig<T>`; nomes explícitos (`HasColumnName`, `HasDatabaseName`, `HasConstraintName`) |
| Interfaces de entidade | `IBusinessUnitScoped` (filtro de BU), `ISoftDelete` (filtro de excluídos), `IAudited` (datas), `IVersioned` (concorrência) |
| Service | `Application/<Módulo>/<Módulo>Service.cs`, métodos `XxxAsync` devolvendo `Result`/`Result<T>` |
| Erro esperado | `Error.Validation(msg, campo)`, `Error.NotFound(msg)`, `Error.Conflict(msg)`, `Error.Forbidden(msg)`; código só quando o Node usa um próprio |
| DTO de saída | `record` com `From(...)`; snake_case pela política global; camelCase do contrato com `[JsonPropertyName]` |
| Corpo de PATCH/PUT | `Optional<T>` distingue "não enviado" de `null` (o `!== undefined` do Node) |
| Controller | herda `ApiControllerBase`; toda ação com `[RequirePermission]`, `[RequireActiveBusinessUnit]`, `[AnyAuthenticatedUser]` ou `[AllowAnonymous]`, e `[ErrorFallback("mensagem do Node")]` |
| Mensagens | copiadas do Node (constantes em `<Módulo>Messages`) |
| Trilha | `AuditService.SuccessAsync("acao", "tabela", id, old, new)` com `AuditValues` nas mesmas chaves e ordem do Node (fase 3; `IAuditTrail` direto só fora dos módulos, ex.: Auth, ou quando o Node informa o usuário-alvo). Onde o Node grava dentro da transação (`AuditService.logWith(trx, …)` — UserService/UserAccessService e a aprovação completa), `DirectAuditLog.Create(...)` + o `AddAuditLog` do repositório: mesma transação, a mesma linha do `AuditService.log` (máscara, BU e ids da requisição — etapa 9a) |
| Rota administrativa legada | `[RequirePermission(módulo, ação, Scope = PermissionScope.Administrative)]` (o `authorizePermission` do Node; ADR-007/ADR-022) |
| Eventos | desde o bloco B10 (ABI-14): `DomainEventService.AddAsync` na transação da operação (seção 4.18); `EventPayload.FromSnapshot(IEntitySnapshotService...)` + `FieldChanges` (seção 4.2); eventos de ciclo por `CicloEventos` (estado operacional) |
| Escopo por projeto | `ICurrentOperationalScope` + `ProjectRestriction()` / `HasNoProjectAccess()` / `CanAccessProject(id)` |
| Ids da rota | `RouteIds.ParsePositive` (`parseId` do Node: 400 "ID inválido.") ou `RouteIds.Number` (`Number(...)`: 404) — copie o do controller Node. Rotas com `if (!id \|\| isNaN(id))` (DANFE, dossiê): `NodeCompat.JsNumber` (0/NaN = 400; não inteiro = nunca casa). `parseStrictId` (administração de acesso, Node de 30/11): `UserAdminRules.ParseStrictId` |
| Datas | `IClock.Now` (horário de parede de São Paulo: `SystemClock` sobre `TimeProvider`, fuso `America/Sao_Paulo`); "hoje" = `clock.Now.Date`; nunca `DateTime.Now`. Colunas DATE vindas da tela: `NodeDates` |

## 4. Guia: portar um módulo do Node (passo a passo, seguindo Clientes)

Exemplo: Projetos (`ProjetosController.ts` + `ProjetosService.ts`, rotas `/api/v1/projetos...`) — já portado na fase 3; os
passos abaixo descrevem como foi feito e servem para os próximos módulos (Ciclos na etapa 5). Localidades, Filiais e Ativos
(fase 4) seguiram o mesmo roteiro.

1. **Inventário.** Em `portabilidade.md`, liste as rotas do módulo (método, caminho, middlewares, permissão). Leia o
   controller e o service do Node por inteiro: mensagens, status, campos de erro, ordem das validações, trilha
   (`AuditService.log`), eventos (`DomainEventService.recordEvent`), uso de `version`, consultas cruas (`db.raw`) e
   particularidades MySQL (seção 4 do `portabilidade.md`).
2. **Domínio.** A entidade já existe (`Domain/Projetos/Projeto.cs`). Crie `Projeto.Rules.cs` com constantes de situação,
   fábrica (`Create`) e comportamentos (`Inativar`, `Encerrar`...). Nada de EF nem de Application aqui.
3. **Portas.** Em `Application/Projetos/`, crie `IProjetoRepository` com as consultas que o service precisa (listagem
   com filtros já resolvidos, obter rastreado, conferências de unicidade, dados para o snapshot do evento). Não exponha
   `IQueryable`.
4. **Modelos.** `ProjetoModels.cs`: DTOs `record` com os nomes do JSON do Node (confira a lista de colunas do `select`
   do Knex e os campos acrescentados, como `version`), entradas de inclusão e de alteração (`Optional<T>`),
   `ProjetoListQuery`.
5. **Validação.** `ProjetoValidators.cs` com FluentValidation: mesma ordem e mensagens do Node, `CascadeMode.Stop`,
   `OverridePropertyName("nome_do_campo")`. O que depende do banco (unicidade) fica no service, no mesmo ponto do Node.
   Use o validador para o bloco de regras puras que o Node confere ANTES de ir ao banco (inclusões de Projetos e Contratos);
   quando o Node intercala regra pura e consulta (as alterações: "código obrigatório → código único → nome obrigatório…"),
   valide inline no service, na ordem dele — a ordem decide qual erro a tela recebe. Erro sem `field` no Node = sem campo
   aqui (`Error.Validation(mensagem)`).
6. **Service.** `ProjetoService`: um método por rota, `Result`/`Result<T>`. Use `ICurrentBusinessUnit` (já validada),
   `ICurrentOperationalScope` (acesso restrito por projeto), `IUnitOfWork` (`ExecuteInTransactionAsync` quando grava em
   etapas), `AuditService` depois de gravar e `DomainEventService` + `IEntitySnapshotService` para os eventos (seção 4.2).
   Registre em `AddApplication()`.
7. **Data.** `Data/Repositories/ProjetoRepository.cs` com LINQ: os filtros globais já fazem BU e `deleted_at`; use
   `IgnoreQueryFilters([TechubDbContext.SoftDeleteFilter])` só onde o Node não filtrava excluídos (comente o porquê).
   **Atenção:** no EF Core o `IgnoreQueryFilters` vale para a consulta INTEIRA — ao ignorar a exclusão lógica da tabela
   juntada, confira `x.DeletedAt == null` à mão na tabela principal (ADR-017). Consultas que compõem filtros/ordenação
   depois de uma projeção intermediária precisam de classe com inicializador de membros (`new Row { A = ... }`), não de
   record com construtor. Ordene com desempate por `Id` (`ThenBy`) para a paginação ser estável.
   `LIKE '%x%'` → `EF.Functions.Like`. Registre em `AddDataServices()`.
8. **Controller.** `Api/Controllers/ProjetosController.cs` herdando `ApiControllerBase`, `[Route("api/v1/projetos")]`,
   uma ação por rota (inclusive aliases PUT/PATCH), `[RequirePermission("projetos", ...)]`, `[ErrorFallback(...)]`,
   ids da rota por `NodeCompat.ToNumber` e mensagens de sucesso do Node.
9. **Testes.** Application (dublês: regras, mensagens, campos, trilha), Api (contrato: chaves e ordem, status, envelope,
   400/403 de BU e permissão, isolamento por BU) e, se houver consulta complexa, Data (InMemory).
10. **Documente.** Marque as rotas como "Portado" em `portabilidade.md` e registre diferenças intencionais em
    `decisoes.md` (ADR-012).

Checklist rápido por rota: rota e método iguais · autorização igual · mensagem de sucesso igual · status de sucesso
igual (200/201) · erros com mesmo status, código, mensagem e `details` · nomes e ordem das chaves do `data` · datas em
ISO UTC · trilha com a mesma ação e chaves · evento de domínio igual.

### 4.1 Exportação, histórico e lookup do módulo (peças genéricas da fase 2)

Clientes é o modelo (`ClienteExportService`, ação `Alteracoes` do `ClientesController`, `LookupsController.Clientes`).
Para Projetos (troque pelos nomes do módulo; tudo confere com o `ExportController`/`HistoryService`/`LookupController`
do Node):

1. **Exportação (`GET /api/v1/projetos/export`).** Em `Application/Projetos/ProjetoExportService.cs`:
   ```csharp
   public sealed class ProjetoExportService(ProjetoService projetos, SpreadsheetExporter exporter)
   {
       public static readonly IReadOnlyList<ExportColumn<ProjetoListItemDto>> Columns =
       [
           new("Código do projeto", r => r.CodigoProjeto),
           new("Nome do projeto", r => r.NomeProjeto, Width: 40),
           new("Início", r => r.DataInicio, ExportCellKind.Date),
           new("Situação", r => ExportLabels.Label(ExportLabels.Projeto, r.Status)),
       ]; // colunas, rótulos, formatos e larguras exatamente como PROJETO_COLUMNS do Node
       public Task<Result<ExportFile>> ExportAsync(ProjetoListQuery filters, CancellationToken ct = default) =>
           exporter.ExportAsync("projetos", "Projetos", Columns,
               (page, size, token) => projetos.ListAsync(filters with { Page = page, PageSize = size }, token), ct);
   }
   ```
   Registre em `AddApplicationExports()` (Application/DependencyInjection.cs — não em `AddApplication`, que o Worker usa).
   No controller: `[HttpGet("export")]`, `[RequirePermission("projetos", PermissionAction.Read)]`,
   `[ErrorFallback("Não foi possível exportar os projetos.")]`, parâmetros de filtro iguais aos do Node (sem página) e
   `return FromFile(await export.ExportAsync(filtros, ct));` com `[FromServices] ProjetoExportService export`. O segmento
   literal `export` tem precedência sobre `{id}` no ASP.NET Core. Datas: passe o `DateTime` local (ver ADR-012).
2. **Histórico (`GET /api/v1/projetos/:id/alteracoes`).** O recurso já está em `HistoryResources` e o repositório acha a
   tabela pelo modelo do EF; basta a ação no controller do módulo:
   ```csharp
   [HttpGet("{id}/alteracoes")]
   [RequirePermission("projetos", PermissionAction.Read)]
   [ErrorFallback(ChangeHistoryService.FallbackMessage)]
   public async Task<IActionResult> Alteracoes(string id, [FromServices] ChangeHistoryService history, CancellationToken ct) =>
       FromResult(await history.GetAsync(HistoryResources.Projetos, NodeCompat.ToNumber(id), ct), ChangeHistoryService.SuccessMessage);
   ```
   (`cadastros/modelos-ativo` vai no controller de cadastros com a rota `modelos-ativo/{id}/alteracoes`; `base-instalada`
   no de ciclos.) Confira que a trilha do módulo grava `entity` = nome da tabela e `record_id`, como no Node.
3. **Lookup (`GET /api/v1/lookups/projetos`).** A consulta fica no módulo (`IProjetoRepository.LookupAsync` +
   `ProjetoService.LookupAsync`, com `LookupParams.ResolveSearch`/`ResolvePageSize` e `LookupItemDto<TMeta>`); a rota vai no
   `LookupsController`, com **a mesma autorização do Node** (ADR-014) e as mensagens `"Lookup projetos."` /
   `"Erro no lookup de projetos."`. Atenção às regras próprias de cada lookup (ex.: projetos respeitam o escopo
   PROJECT_RESTRICTED e respondem `"Lookup projetos — sem acesso."` quando não há projeto permitido).

Feito na fase 3 para Projetos, Contratos e Modelos de ativo (`ProjetoExportService`, `ContratoExportService`, ações
`Alteracoes` dos três controllers e 6 lookups no `LookupsController`) e na fase 4 para Ativos, Localidades e Filiais
(`AtivoExportService`, ações `Alteracoes` e os lookups `ativos`, `localidades` — com `cliente_id` obrigatório — e `filiais`)
— use-os como modelo junto com Clientes.

### 4.2 Peças transversais (fase 3): como as etapas 4 e 5 usam

Todas são registradas em `AddApplication()`/`AddDataServices()`; basta pedir no construtor do service. Modelos completos:
`CadastrosAuxService`, `ProjetoService` e `ContratoService`.

1. **Trilha (`AuditService.log`).** `AuditService.SuccessAsync(acao, tabela, recordId, oldValues, newValues)`: autor e BU
   da requisição. Monte os valores com `AuditValues` (dicionário que preserva a ordem): mesmas chaves e ordem do objeto do
   Node; **não acrescente** a chave que no Node seria `undefined` (o `JSON.stringify` omite) e grave `null` quando lá é
   `null`. Datas: `NodeCompat.ToIsoUtc(now, clock.UtcOffset)` (como o `now.toISOString()` do Node). Escreva a trilha depois
   de gravar, na ordem do Node (ex.: Filiais/Localidades: `criacao_filial`, `edicao_filial`...). `entity` = nome da tabela e
   `record_id` = id do registro, senão o histórico genérico não acha.
2. **Eventos (`DomainEventService.recordEvent`).** `domainEvents.RecordAsync(new DomainEventRequest(tipo, agregado, id) {
   BusinessUnitId, ActorUserId = currentUser.Id, ProjetoId/ClienteId/... (só os que o Node passa), Payload })`. O tipo precisa
   estar no catálogo (`DomainEventCatalog`, 59 tipos do Node; com `DOMAIN_EVENTS_STRICT_MODE=true`, fora do catálogo ou sem BU
   num evento operacional não grava). Nunca lança. Payload do Node `{ ...snapshot, campo: valor }`:
   ```csharp
   var payload = EventPayload.FromSnapshot(await snapshots.FilialAsync(id, ct));
   payload["camposAlterados"] = FieldChanges.FieldNames(changes);
   payload["changes"] = FieldChanges.ToJson(changes);
   ```
   Mudanças (`computeFieldChanges`): `FieldChanges.Compute(antes, updates, campos, new FieldChangeOptions { DateFields = [...],
   NumericFields = [...], UtcOffset = clock.UtcOffset })`. `antes` = valores do registro (datas como texto ISO via
   `NodeCompat.ToIsoUtc`); `updates` = o que vai gravar, como o Node monta (texto da tela para datas). `NumericFields` é para
   as colunas DECIMAL dos ciclos (`valor_amortizacao`, `saldo_residual`), que o mysql2 devolve como texto.
3. **Retratos (`EntitySnapshotService`).** `IEntitySnapshotService`: `ClienteAsync`, `ProjetoAsync`, `ContratoAsync`,
   `LocalidadeAsync`, `FilialAsync`, `FabricanteAsync`, `TecnologiaAsync`, `TipoAtivoAsync`, `ModeloAtivoAsync` e, desde a
   fase 4, `AtivoAsync(id, includeCicloAtual)` (acrescenta `cicloAtual`: o ciclo ATIVO de maior id, sem o ativo) e
   `CicloAsync(id, includeAtivo = true)` (acrescenta `ativo`). Padrão: `IgnoreQueryFilters()` em todas as tabelas, chaves na
   ordem do `select ... as` do Node, datas em ISO (`Iso(...)`) e — decisão do ADR-014 — `tinyint(1)` como 0/1 (`TinyInt`) e
   DECIMAL como texto com 2 casas (`DecimalText`), como o mysql2 entrega. A etapa 5 usa o `CicloAsync` como está.
4. **Escopo por projeto (`OperationalScopeService`).** Já calculado pela autorização. No service:
   `if (currentScope.HasNoProjectAccess()) return lista vazia;` → `currentScope.ProjectRestriction()` (nulo = sem restrição)
   como filtro do repositório → `if (!currentScope.CanAccessProject(projetoId)) return Error.Forbidden(...)`. Copie de cada
   método do Node se ele aplica o escopo (alguns não aplicam — ex.: `listProjetos` — e isso foi mantido).
5. **Corpo e rota com a semântica do JavaScript.** Ids que o Node lê com `Number()`/`parseInt()` no corpo: declare
   `JsonElement?` (ou `Optional<JsonElement?>` no PUT) e use `NodeCompat.IsTruthy` (`!payload.x`), `NodeCompat.ToNumber`
   (`Number(x)`) ou `NodeCompat.ParseInt` (`parseInt(x, 10)`); nulo = NaN (nunca casa com registro). Ids da rota: `RouteIds`.
   Datas DATE que a tela manda como texto: `NodeDates.FimAntesDoInicio` (compara os textos, como o Node),
   `NodeDates.ToDateStr` (valor gravado → "AAAA-MM-DD") e `NodeDates.ParseForStorage` (texto inválido = o erro de banco do
   Node → 500 de fallback). Inclusões respondem `CreatedDto` (`{ id }`).

### 4.3 Peças da fase 4 que a etapa 5 (Base Instalada) usa

1. **Validações do ciclo.** No `BaseInstaladaService`, peça os services no construtor e componha os erros na ordem do Node
   (`createCiclo`/`updateCiclo`):
   ```csharp
   if (await ativos.ValidateForCicloAsync(ativoId, ct) is { } ativoInvalido) return ativoInvalido;          // campo ativo_id
   if (localidadeId is { } loc && await localidades.ValidateForCicloAsync(loc, clienteId, ct) is { } e1) return e1; // localidade_id
   if (filialSaidaId is { } fil && await filiais.ValidateForCicloAsync(fil, ct) is { } e2) return e2;        // sem campo
   ```
2. **Várias permissões na rota.** `[RequirePermission]` pode repetir; a ordem declarada é a ordem da conferência e a primeira
   recusa responde (ex.: `GET /ativos/:id/dossie` = `ativos:read` + `base_instalada:read`).
3. **Planilhas.** Leitura de .xlsx pela porta `ISpreadsheetReader` (ClosedXML, registrado por `AddTechubSpreadsheetImport`) e
   de CSV pelo `CsvSheetReader` (Core.Application). Serviços que dependem dela vão em `AddApplicationExports()` (só a Api).
   Upload multipart: copie o `ImportUpload` do `AtivosController` (`[RequestSizeLimit]` + `[RequestFormLimits]` e leitura
   manual do formulário, para responder com as mensagens do multer em vez do 400/413 padrão do ASP.NET Core).
4. **Erro inesperado.** Exceção não tratada responde a mensagem do `[ErrorFallback]` da ação (lida do
   `IExceptionHandlerFeature.Endpoint` — ADR-018); use isso para reproduzir os "erros de banco" do Node (ex.: valor fora do enum).

### 4.4 Peças da etapa 5 (Base Instalada / Ciclos) que as próximas etapas usam

| Peça | Onde | Para quê |
|---|---|---|
| `CicloStateMachine` | Domain/Ciclos (puro) | mapa de transições, `Validate`, `NextTransitions`, `SituacaoOf`, `Apply` (campos do destino) — a integração e o dossiê podem reaproveitar |
| `CicloStatus`, `CicloSituacao`, `CicloValores` | Domain/Ciclos | listas e rótulos do Node (`CICLO_STATUS_LABELS`, status de cadastro, encerráveis, terminais) |
| `ICicloCodigoGenerator` | Application/Ciclos → `CicloCodigoSequence` (Data) | número do código `BI-AAAA-NNNNNN` pela SEQUENCE (ADR-019); **a integração (Escopo Contratado) deve usar a mesma porta** |
| `CicloQueryService` / `CicloService` / `CicloLoteService` / `CicloExportService` | Application/Ciclos | leituras; gravações (inclusão, alteração, encerramento, cancelamento, transição); lote; planilha |
| `CicloTimeline` + `Js` | Application/Ciclos | timeline a partir da trilha, com a semântica de valores JSON do JavaScript (`undefined` ≠ `null`, `===`, template) |
| `NfeXmlKeys` | Application/Ciclos | chave, número, série e emissão do XML da NF-e; desde a etapa 7 lê pelo `NfeXmlParser` do DANFE (o mesmo `parseNfeXml`) |
| `CicloValues` / `IdArg` | Application/Ciclos | `toBool`, valor JSON → trilha (`Raw`) e → colunas INT/DECIMAL/DATE como o MySQL converteria |
| `DecimalTextJsonConverter` | Core.Application/Json | DECIMAL(14,2) como texto "1500.00" no JSON (o mysql2 sem `decimalNumbers`) |

Respostas fora do envelope (rotas do `TransicaoController`): `ObjectResult` com `{ success, data }`/`{ success: false, message }`
e `try/catch` na ação para o 500 sair no mesmo formato (ver `BaseInstaladaController`). Use o mesmo padrão em DANFE e Dossiê.

### 4.5 Peças da etapa 6 que as próximas etapas usam

| Peça | Onde | Para quê |
|---|---|---|
| `SystemClock(TimeProvider)` + `SaoPauloTime` | Core.Application/Abstractions | relógio injetável no fuso `America/Sao_Paulo` (`Today`/`NowDateTime` = `todaySaoPaulo`/`nowSaoPauloDateTime` do Node); nos testes da Api, `ApiFactory.Time.Set(instante)` fixa a hora (os tokens JWT continuam com a hora do sistema) |
| `NodeCompat.JsTrim`, `IsJsWhitespace`, `JsNumber` | Core.Application/Json | `trim()`, `\s` e `Number(texto)` do JavaScript (o `char.IsWhiteSpace`/`Trim` do .NET diferem em U+0085 e U+FEFF) |
| `FieldChangeOptions.BooleanFields` | Application/Eventos | colunas TINYINT(1) comparadas como booleano nos eventos `*.alterado` |
| `StrictJsonBody` | Api/Controllers | corpo JSON que não é objeto nem lista = 400 INVALID_JSON (o `express.json()` estrito), para rotas que leem `JsonElement?` |
| `ProfilePhotoRules`, `ListPreferences`, `InterfacePreferencesRules` | Application/Perfil | regras puras de foto (data URL, assinatura, metadados, versão), preferências de tabela/filtros salvos e preferências de interface (zod `.strict()`) |
| `FavoritesService.ListVisibleAsync` | Application/Favoritos | favoritos visíveis pelas permissões do escopo (a Início reaproveita) |
| `StaticLookups` + `EmptyMeta` | Application/Lookups | listas estáticas `[{ id, label, meta: {} }]` |

Arquivo binário fora do envelope (GET /auth/me/photo): `File(bytes, mime)` com os cabeçalhos escritos à mão (sem `ETag` no
resultado, para não ativar o 304 que o Node não tem). Rotas cujo Node usa `sendError` com código próprio: `Failure(status, mensagem,
código)` no controller (ex.: 400 BAD_REQUEST do toggle de favoritos vem como `Error` com `Code = "BAD_REQUEST"`).

### 4.6 Peças da etapa 7 que as próximas etapas usam

| Peça | Onde | Para quê |
|---|---|---|
| `IFileStorage` + `LocalFileStorage` (`AddTechubLocalFileStorage(pasta)`) | Core.Application/Storage + Core.Api/Storage | arquivos enviados em disco com caminho relativo "/" e SHA-256 (o FileStorageService do Node); a Base Instalada usa `UPLOAD_DIR` (padrão `./uploads`), a mesma pasta do Node. Trocar por armazenamento em nuvem = outra implementação da porta |
| `MulterSingleFile` | Api/Controllers/AttachmentsController.cs | upload com as respostas do `multer(...).single('file')` (tipo do busboy, nome sem pasta, erros como o Node); para outro upload com tratamento próprio de erro, copie o `ImportUpload` do `AtivosController` |
| `PdfPage` + `StandardFonts` | Core.Api/Pdf | PDF de uma página sem dependência (retângulos, linhas, texto Helvetica/Helvetica-Bold com quebra e alinhamento, coordenadas do pdfkit); `PdfPage.Wrap` e `StandardFonts.Measure` para medir texto |
| `FastXmlTree` + `NfeXmlParser` | Application/Danfe | XML no formato do fast-xml-parser do Node, sem DTD (XXE); `NfeXmlParser.Parse` devolve os campos da NF-e (`NfeParsedData`) — a integração (etapa 9) e o ciclo usam o mesmo |
| `NodeCompat.ParseFloat` / `ToLocalePtBr` | Core.Application/Json | `parseFloat` e `toLocaleString('pt-BR', 2 casas)` do JavaScript |
| `[ErrorFallback(..., Code = "...")]` | Core.Api/Errors | código próprio do erro inesperado quando o Node usa um (ex.: `DOMAIN_EVENTS_LIST_ERROR`) |
| `DomainEventQueryService` | Application/Eventos | listagem/detalhe/agregado de `domain_events` (os webhooks da etapa 9 podem reaproveitar os filtros e o `NumberFilter`) |

Respostas fora do envelope da etapa 7: `{ success, data }`/`{ success: false, message }` (DANFE) e `{ data }`/`{ error }` (dossiê), com
`try/catch` na ação, como o `BaseInstaladaController` das transições.

### 4.7 Peças da etapa 8a (administração de acesso) que a 8b usa

| Peça | Onde | Para quê |
|---|---|---|
| `PermissionScope.Administrative` | Core.Application + `PermissionService` | o `authorizePermission` do Node para as rotas `/api/users`, `/api/roles`, `/api/settings/*`, `/api/v1/admin/*`... — com a correção do ADR-022 (só vínculo ativo). Aprovações e configurações (8b) usam o mesmo atributo |
| `UsuarioService` / `UserAccessAdminService` / `IUsuarioRepository` | Application/Usuarios + Data | cadastro, situação, vínculo com BU (volta a PENDENTE e encerra sessões) e acesso por BU/projeto inteiro numa transação; a aprovação "com acesso completo" (8b) pode compor o `UpdateAccessAsync` |
| `DirectAuditLog` | Application/Auditoria | registro da trilha como o insert direto do Node (mesma transação, sem máscara, sem BU, sem ids da requisição) |
| `UsuarioRules` | Application/Usuarios | senha forte do cadastro pelo administrador, leitura do `ENFORCE_STRONG_PASSWORD` do cadastro, `sanitizeText` |
| `MySqlCompat` | Application/Comum | ENUM `_ai_ci` (`EnumMember`) e texto comparado com coluna numérica (`ToNumber`/`ToIntegerKey`) |
| `NodeCompat.JsParseInt` | Core.Application/Json | `parseInt` como número (sem limite de `int`), para `page`/`limit` ecoados |
| `JsonBodyReader` | Api/Controllers | campos do corpo livre com "não enviado" × `null` e 400 `INVALID_JSON` para tipo errado; `BodyNumber` (Application) para ids usados sem conversão (`${x}`, `new Set`) |

Resposta fora do envelope da etapa 8a: `GET /api/auth/business-units` (`{ success, data }`/`{ success: false, error }`), com `try/catch` na ação.

### 4.8 Peças da etapa 8b (conta pública, aprovações e configurações) que a etapa 9 usa

| Peça | Onde | Para quê |
|---|---|---|
| `IEmailTransport` + `MailKitEmailTransport` | Application/Email + Api/Integration | envio SMTP (TLS na 465, STARTTLS nas outras, certificado validado salvo `SMTP_TLS_REJECT_UNAUTHORIZED=false`); nos testes, `FakeEmailTransport` do `ApiFactory` |
| `EmailService` + `EmailTemplates` | Application/Email | o SmtpService do Node: configuração de `system_configs` com a reserva `SMTP_*`, `email_logs`, modelos de aprovação/rejeição/redefinição com o HTML do usuário escapado; nunca lança |
| `ILdapConnector` + `NovellLdapConnector` | Application/Diretorio + Api/Integration | conexão, bind e pesquisa no AD com as opções de TLS do Node no callback do certificado; nos testes, `FakeLdapConnector` |
| `LdapDirectoryService` | Application/Diretorio | o LdapService do Node: `GetConfigAsync`, `TestConnectionAsync`, `FindUserAsync`, `AuthenticateAsync` (etapa 9a: o `authenticateAdUser` do login) e as regras puras (filtro, `MapEntry` dos atributos do AD, `ChooseBestLogin`, `PickBestEntry`, `MapTlsError`, `StatusFailure`, `IsInvalidCredentials`) |
| `ISystemConfigRepository` + `JsValues` + `SettingsBody` | Application/Configuracoes | leitura/gravação de `system_configs` (o upsert do Node dentro da transação) e os valores do corpo com `String()`/`Number()`/verdade do JavaScript |
| `SecureTokens.RandomUuid()` | Application/Aprovacoes | token no formato do `crypto.randomUUID()` pelo gerador criptográfico |
| `AccountOptions` | Application/Conta | `FRONTEND_URL` (links dos e-mails) e os `EXPOSE_*` |
| `UserAccessAdminService.ValidateAccessAsync`/`ApplyAccessAsync` | Application/Usuarios | as duas metades do PUT de acesso, para compor outra gravação na mesma transação (a aprovação completa usa) |
| `[DisableFormValueModelBinding]` | Api/Controllers/AttachmentsController.cs | ação que lê o multipart à mão: impede o MVC de ler o formulário antes (com parâmetro de rota, o MVC lia e o formulário quebrado virava exceção fora da ação) |

Respostas fora do envelope da etapa 8b: `POST /api/auth/check-ad` (recusa do AD `{ success: false, stage, code, message }` com 404/403, o
`DirectoryFailureResponse` do login). Rotas públicas sem token usam `[AllowAnonymous]` na classe (`AccountController`) ou na ação (`ApprovalController`).

### 4.9 Peças da etapa 9a que a 9b (webhooks) e a 10 usam

| Peça | Onde | Para quê |
|---|---|---|
| `UserAdminRules` | Application/Usuarios | regras puras do `UserAdminRules.ts` do Node de 30/11: `ParseStrictId` (id estrito de rota/corpo), `ResolvePagination` (padrão e teto 100), conflitos com registro excluído (400/409 no campo), `NormalizeBuAccessConfigs`/`ProjectAccessRows` (vínculos e acesso por projeto), `IsMasterLogin`, situação/tipo normalizados |
| `DirectAuditLog` | Application/Auditoria | o `AuditService.logWith(trx, …)`: a linha do `AuditService.log` (máscara, BU, ids da requisição) acrescentada ao contexto do caso de uso, para entrar na mesma transação |
| `RateLimitMiddleware` + `RateLimitOptions` + `RateLimitStore` | Core.Api/Http | limite em memória do `httpSecurity.ts` (janela fixa, balde geral por prefixo e caminho e balde estrito por rota); a aplicação configura prefixo, isenções e rotas estritas (`ApiHostingExtensions.RateLimit`) e liga com `UseTechubRateLimit()` depois do CORS |
| `TrustProxySetting` | Core.Api/Http | o `trust proxy` do Express (`TRUST_PROXY`): IP do cliente do `X-Forwarded-For` para o limitador e para o `IRequestContext.IpAddress` (trilha, eventos) |
| `LdapDirectoryAuthenticator` | Application/Diretorio | `IDirectoryAuthenticator` do login sobre o `LdapDirectoryService.AuthenticateAsync`; o `AuthService` sincroniza o cadastro (`UpsertAdUserAsync`) |
| `IntegracaoEscopoService` / `IntegracaoQueryService` / `EscopoPayloadReader` / `IIntegracaoRepository` | Application/Integracoes + Data | recebimento do escopo contratado (idempotência, transação por item, ativos/ciclos PENDENTES pela SEQUENCE, `integration_logs`), consultas, diagnóstico e reparo; o leitor do corpo com o `String()`/verdade do JavaScript (`JsText`) serve de modelo para corpos de integração |

Respostas da etapa 9a fora do padrão: o recebimento do escopo responde no envelope de sucesso com 201/207/422/200 conforme a situação final (o 422 com
`success: true`, como o Node); o login AD recusado responde `{ success: false, stage, code, message }` (o `DirectoryFailureResponse` já existente).

### 4.10 Peças da etapa 9b (alinhamento da 8b e webhooks) que a etapa 10 usa

| Peça | Onde | Para quê |
|---|---|---|
| `OneTimeTokens` | Application/Aprovacoes | tokens de uso único do `utils/oneTimeToken.ts` do Node: `Generate` (texto no link, SHA-256 no banco), `LookupValues` (hash + texto antigo em UUID), validades 1 h e 48 h — **os dois backends reconhecem os tokens um do outro** |
| `IConditionalUpdates` + `ConditionalUpdates` | Application/Aprovacoes + Data | o `UPDATE ... WHERE <condição>` + linhas afetadas do Node (token gasto, solicitação fechada, usuário ainda PENDENTE) dentro da transação; no InMemory, a mesma condição na entidade rastreada. Modelo para qualquer gravação condicional nova |
| `EmailTemplates.PlainText`/`SingleLine`/`HoursLabel`/`PasswordResetLink`/`ApprovalLinks` | Application/Email | e-mails do SmtpService de 30/11 (texto puro, assunto numa linha, validade real, links só do `FRONTEND_URL` com `encodeURIComponent`) |
| `NodeCompat.EncodeUriComponent`, `JsJson` | Core.Application/Json | `encodeURIComponent`; `JSON.stringify` (ordem das chaves do JS, números e escape do JS), `String()`, `Object.entries` e `objeto[chave]` sobre valores JSON |
| `SettingsBody.UsableSecret`, `ConfigBoolean.Read` | Application/Configuracoes | senha digitada × "********"/vazio (usar a gravada) e os booleanos do LDAP na tela |
| `WebhookSecretCrypto`, `WebhookSignature` | Application/Webhooks | AES-256-GCM `iv:tag:cifra` (hex) com a `WEBHOOK_ENCRYPTION_KEY` do Node e o `sha256=<hex>` do HMAC — formatos idênticos aos do Node |
| `WebhookTargetGuard` + `IHostAddressResolver` (`DnsHostAddressResolver` no Data) | Application/Webhooks | política de destino (SSRF): bloqueios de sempre + internos liberáveis (iguais no Node desde 30/11), URL e DNS; usada na Api (inclusão/alteração) e no Worker (antes de cada tentativa e em cada conexão) |
| `WebhookHttpClient`, `WebhookRetryPolicy`, `WebhookSubscriptionFilters`, `WebhookDispatcher` + `IWebhookDispatchStore` | Application/Webhooks + Data | envio (cabeçalhos, assinatura, tempo limite, resposta), tentativas, filtros e o ciclo do despachante (fases A e B, reserva atômica) |

Respostas da etapa 9b fora do padrão: a inclusão de assinatura responde `201 { success, data }` (sem `message`/`metadata`); "não encontrada" e as validações do
controller saem com o código `BAD_REQUEST` mesmo no 404 (o `sendError` do Node); desde a etapa 10b os erros dos services seguem o `sendWebhookError` do Node de
30/11 (400 VALIDATION_ERROR no campo; 500 `INTERNAL_ERROR`).

### 4.10.1 Peças da etapa 10b (último alinhamento)

| Peça | Onde | Para quê |
|---|---|---|
| `WebhookStoredJson` (`ToStored`/`Read`/`IsObject`) | Application/Webhooks | o `utils/storedJson.ts` do Node: campos JSON das assinaturas gravados uma vez (400 no campo) e lidos de forma tolerante às linhas gravadas em dobro (inclusive as copiadas pela carga) |
| `WebhookEventFailureTracker` | Application/Webhooks (singleton do Worker) | falhas seguidas de evento na fase A (5 = ERROR) |
| `IWebhookDispatchStore.RecoverStuckInFlightAsync`/`MarkEventErrorAsync` | Application/Webhooks + Data | recuperação das presas em IN_FLIGHT e evento com erro (UPDATEs condicionais no SQL Server) |
| `WebhookWorkerSettings.ParseBoundedInt` | Application/Webhooks | o `parseBoundedInt` do Node (padrão/faixa das variáveis do despachante) |
| `LdapDirectoryService.TrySettings`/`UrlInvalida` | Application/Diretorio | URL LDAP que o cliente recusa como erro de regra (teste, login AD, check-ad) |

### 4.11 Peças da etapa 10a (alinhamento da 9a, carga e SQL Server real) para o corte

| Peça | Onde | Para quê |
|---|---|---|
| `DomainEventService.BuildAsync` + `DirectAuditLog` (`Create`/`FromEntry`) | Application/Eventos e Auditoria | trilha e eventos gravados **pela transação do caso de uso** (o `logWith(trx)`/`recordEvent(params, trx)` do Node): monte a linha/o evento e acrescente ao contexto antes do commit — desfeita a transação, nada fica. Modelo: `IntegracaoEscopoService.ItemTrail` (acumula e grava no fim; evento de melhor esforço, trilha que falha desfaz) |
| `IntegracaoPagination`, `IntegracaoStoredResult`, `Integracao.HttpStatusFor` | Application/Integracoes | paginação com padrão/teto do Node, `result_json` com os ids sem máscara (e a recuperação no reenvio) e o status da resposta = o do log |
| `IntegracaoQueryService.AssertImportVisibleAsync` | Application/Integracoes | escopo por projeto de uma importação (403), usado no detalhe, no diagnóstico e no reparo |
| `AuthService.ResolveAdAccount` | Application/Auth | resolução da conta no login AD (login do AD → e-mail do AD → a conta do login; outra conta = ambíguo, 409) |
| `RateLimitOptions.GeneralRoute` | Core.Api/Http | balde do limite geral por rota normalizada |
| `EfSchemaReader`, `LoadOrder`, `TablePlanner`, `ValueConverter`, `TableAnalysis`, `OrphanResolver`, `CicloCodigoSequencePlan`, `DataLoadRunner`, `LoadReport` | tools/Techub.BaseInstalada.DataLoad | a carga: estrutura e ordem pelo modelo do EF, plano origem × destino, conversões e conferência de todas as linhas, linhas órfãs em cascata (erro, ou puladas/anuladas com `--skip-orphans`), cópia (`SqlServerTargetDatabase`: SqlBulkCopy) e validação; portas `ISourceDatabase`/`ITargetDatabase` para testar sem banco |
| `SqlServerTestDatabase`, `SqlServerFixture`, `TestData` | tests/Techub.BaseInstalada.SqlServer.Tests | banco dedicado (cria das migrations, apaga no fim), contêiner com Application + Data sobre ele e escopos de "requisição" (BU, usuário, escopo operacional) — para novos testes em SQL Server real (sempre com `Assert.SkipUnless`) |

### 4.12 Peças do bloco B01 (Empresa e administrador global) que os próximos blocos usam

| Peça | Onde | Para quê |
|---|---|---|
| `[RequireGlobalAdmin]` + `PermissionScope.GlobalAdministration` | Core.Api/Core.Application + `PermissionService` | rota só do administrador global (403 `GLOBAL_ADMIN_REQUIRED`, negação na trilha) — a configuração da integração com o OE e a manutenção global usam o mesmo |
| `IAccessRepository.IsGlobalAdminAsync` / `OperationalScope.IsGlobalAdmin` / `SomenteConsulta` | Application/Acesso | "é administrador global" (AJ-USR-01) e o escopo com todas as permissões sem vínculo; empresa só de consulta |
| `EmpresaDisponibilidade` | Domain/Acesso | "empresa disponível para o usuário" (EMP-03): a CTX-01/CTX-02 usam para a lista da escolha e o contexto da sessão |
| `UserContextService.AvailableBusinessUnitsAsync` | Application/Acesso | as empresas disponíveis da sessão (o administrador global vê todas as Ativas e, só consulta, Inativas/Encerradas) |
| `EmpresaStatus`, `EmpresaAcao` | Domain/Acesso | situações e transições da empresa |
| `IEmpresaRepository.CountActiveRecordsAsync` / `HasLinkedRecordsAsync` | Application/Empresas + Data | a trava da inativação/encerramento e "registro vinculado" (qualquer tabela com `business_unit_id`, inclusive excluídos) |
| `HistoryResource.Actions` | Application/Historico | histórico só com as ações do cadastro, quando a mesma tabela recebe outras ações na trilha |
| `EfSchemaReader.BaseMigrationId` | tools/DataLoad | a carga do MySQL no esquema da migration de base; as migrations das histórias rodam depois (com as conversões de dados) |
| `Schema/dotnet-evolucoes.json` | tests/Data.Tests | o que cada migration do .NET muda no esquema em relação ao catálogo do Node (trava do `ModelMatchesCatalogTests`) |
| `SqlServerTestDatabase.CreateAsync(targetMigration:)` + `MigrateAsync` | tests/SqlServer.Tests | testar uma migration nova com dados: banco até a base (ou outra), dados, e as migrations seguintes |

### 4.13 Peças do bloco B02 (Filial) que os próximos blocos usam

| Peça | Onde | Para quê |
|---|---|---|
| `FilialService.ValidateForCicloAsync(id, FilialUsoCiclo)` + `FilialService.CicloField` | Application/Filiais | filial de uma NF do ciclo (saída ou entrada): empresa ativa e Ativa, erro no campo da filial; quem chama confere só quando o valor muda |
| `Filial.ChaveCodigo` | Domain/Filiais | comparação de código igual à do índice único com a collation `_CI_AI` (sem caixa, sem acento, sem espaços à direita) — modelo para relatórios de conversão que precisam prever o índice |
| `FilialConversaoRelatorio` + `FilialConversaoService` + `IFilialConversaoRepository` | Application/Filiais + Data | relatório puro (a mesma regra do SQL da migration) e conversão pela Api em todas as empresas (o repositório passa o escopo a processo de sistema para gravar com a empresa de cada registro) |
| `FilialSituacaoInput` / rotas `:id/inativar` e `:id/reativar` | Application/Filiais + Api | situação por ações próprias com justificativa e permissões diferentes (excluir × alterar), com a recusa listando os registros que impedem (detalhes `CICLO_NAO_ENCERRADO` + `MAIS_CICLOS`) |

### 4.14 Peças do bloco B03 (Gestão de Projetos) que os próximos blocos usam

| Peça | Onde | Para quê |
|---|---|---|
| `ProjetoInclusao.Recusa(código, situação, tipo, troca)` | Domain/Projetos | verificação "Projeto aceita inclusão" (dona: PRJ-03): só o Ativo aceita Contrato, Vínculo de Cliente e ciclo novos, com a mensagem única; a CLI-04 (Vínculo de Cliente) e a integração com o OE (ABI-03/ABI-09) usam a mesma |
| `ProjetoStatus`, `ProjetoAcao`, `ProjetoOrigem`, `ProjetoSegmento`, `Projeto.Chave` | Domain/Projetos | situações e transições do OE, origem, Segmento em lista e a chave de comparação igual à collation `_CI_AI` |
| `IProjetoRepository.CountRelacionamentosAsync` / `ListCiclosNaoEncerradosAsync` / `ListContratosAtivosAsync` / `ListAbrangenciaAsync` | Application/Projetos + Data | "relacionamento do projeto" (trava do código e exclusão), as travas do encerramento e os "Projetos selecionados" em qualquer situação |
| `ProjetoService.MudarSituacaoAsync` + o encerramento das ligações `cliente_projetos` | Application/Projetos | a AJ-PRJ-01 troca o encerramento das ligações pelo dos Vínculos de Cliente (com vigência), no mesmo ponto e na mesma transação |
| `ProjetoSegmentoRelatorio`, `ProjetoSituacoesRelatorio`, `ProjetoConversaoService`, `IProjetoConversaoRepository.AplicarRegrasNoBancoAsync` + `B03_Projetos.RegrasNoBancoSql` | Application/Projetos + Data | relatórios puros (as regras do SQL da migration) e a conversão pela Api que aplica DDL na mesma transação — modelo para conversões que só podem endurecer o banco depois do relatório limpo |
| 403 `projeto-fora-do-contexto` (+ `acesso_negado_operacional`) | Application/Projetos | o código que a CTX-03 reutiliza para "Projeto fora do contexto" |

### 4.15 Peças do bloco B04 (Contexto da sessão) que os próximos blocos usam

| Peça | Onde | Para quê |
|---|---|---|
| `ICurrentSessionContext` / `SessionContextState` | Application/Acesso | a empresa e o Projeto ativos da requisição, já conferidos (a fonte no lugar do cabeçalho): `BusinessUnitId`, `SomenteConsulta`, `RoleId`, `Projeto`, `IsGlobalAdmin` e o aviso (`Notice`) |
| `SessionContextService` (`VerifyAsync`, `SetContextAsync`, `AvailableBusinessUnitsAsync`, `ListEmpresasAsync`, `ListProjetosAsync`, `AbrangenciaAsync`) + `ISessionRepository` | Application/Acesso + Data | a conferência a cada requisição (dono: CTX-02), a escolha/troca (CTX-01/03/04) e a trilha do contexto (CTX-05); gravações condicionais da sessão |
| `ICurrentOperationalScope.ProjetoNoContexto(id, ProjetoContextoModo)` + `ProjetoContextoGuard.VerificarAsync` | Application/Acesso | verificação "Projeto no contexto" (dona: CTX-03): **AJ-CTR-02, AJ-BI-02, AJ-API-02 e AJ-CLI-01 usam o modo `ProjetoAtivo`**; integração com o OE (ABI-02 a ABI-06, ABI-09, ABI-10, ABI-16) usa `Abrangencia`; 403 `projeto-fora-do-contexto` com a trilha. Para filtrar listas pelo Projeto ativo: `scope.ActiveProjectId` (nulo = a abrangência, `ProjectRestriction()`) |
| `[IsolamentoEmpresa(entidade, parâmetro)]` / `[SemIsolamentoEmpresa("motivo")]` + `IsolamentoEmpresaFilter` + `IsolamentoEmpresaService` | Api/Security + Application/Acesso | toda rota nova por identificador declara um dos dois (o teste de arquitetura reprova o build); o 404 de um id de outra empresa vai para a trilha como `violacao_isolamento` |
| `[ReplicaDoCatalogo("motivo")]` | Application/Acesso | marca a classe da réplica do catálogo (CAT-03/CAT-04): só nela os testes aceitam ler o catálogo de outra empresa como fonte da consulta |
| `UserAccessAdminService.MaintenanceBusinessUnitId` / `AssertMaintainableAsync` | Application/Usuarios | manutenção de usuários restrita à empresa ativa para quem não é administrador global (CTX-02) |
| `ApiFactory.CreateSession`/`ClientFor(user, login, bu, projeto)`/`ClientForSession`/`LinkExtraCompanyAsync` | tests/Api.Tests | testes de Api com a sessão do servidor no contexto desejado (o cabeçalho não vale mais); com uma só empresa disponível a sessão sem empresa a assume |

### 4.16 Peças do bloco B06 (Cliente (loja)) que os próximos blocos usam

| Peça | Onde | Para quê |
|---|---|---|
| `Cliente.CompletarCodigoTerceiros` / `FormasDoCodigo` / `CodigoDaRede` / `RaizCnpjDaRede` | Domain/Clientes | formato `CCCCCC/LL` do OE completado com zeros (dono: CLI-01), as formas gravadas sem zeros que contam para a unicidade e a rede (CLI-03) — a CLI-07 (conversão), a AJ-API-01 (loja da importação pelo código) e a integração com o OE usam as mesmas |
| `Cliente.ChaveEndereco` / `NormalizarTexto` / `ChaveTexto` / `CompletarCep` | Domain/Clientes | a chave da unicidade de CNPJ e endereço igual ao índice `ux_clientes_bu_cnpj_endereco` (sem acento, caixa e espaços extras) — o relatório da CLI-07 ("clientes que ficariam com o mesmo CNPJ e endereço") deve comparar por ela |
| `codigo_terceiros_conferido` + `ux_clientes_bu_codigo_terceiros` (filtrado) | Data | o índice único do código vale para o código gravado pelas regras da CLI-01; a CLI-07 marca os convertidos (DML) depois do relatório sem pendência — modelo para endurecer o banco sem DDL pela aplicação |
| `ClienteOrigem` + a trava (`ClienteService.MotivoTravaCodigoAsync`) | Domain/Application | origem Interno/Integração (CLI-08) e a trava do Código de Terceiros (CLI-02); a CLI-04 troca "vínculo" (hoje `cliente_projetos`/`cliente_contratos`) pela tabela do Vínculo de Cliente em `IClienteRepository.HasVinculoAsync`, `ListVinculosAsync` e nos filtros de Projeto/Contrato do `ListAsync` |
| `ClienteVinculoDto.Fonte` | Application/Clientes | o detalhe do cliente já tem a forma do Vínculo de Cliente (Projeto, Contrato, vigências, status): a CLI-04 passa a preencher com a tabela nova (`fonte` = a tabela) |

### 4.17 Peças do bloco B09 (telas que seguem o Projeto ativo) que os próximos blocos usam

| Peça | Onde | Para quê |
|---|---|---|
| `ICurrentOperationalScope.ProjetosDoContexto()` / `ProjetoAtivo()` | Application/Acesso | a lista dos Projetos do contexto para filtrar consultas das telas que seguem o Projeto ativo (com Projeto ativo, `[ativo]`; com "Todos os Projetos", a abrangência — nulo = a empresa toda). Nas listas em que a abrangência deixa ver o registro sem Projeto (ciclos), com Projeto ativo filtre também pelo Projeto (o `CicloQueryService` põe o Projeto ativo no filtro `ProjetoId`) |
| `ProjetoContextoGuard.VerificarProjetoAtivoAsync(int?)` / `NegarAsync(int?)` | Application/Acesso | o 403 `projeto-fora-do-contexto` com a trilha para o registro que pode não ter Projeto (sem Projeto = nada a conferir) e para quem já sabe que está fora (inclusive o Projeto ainda inexistente, como na importação) |
| `VerificarContextoAsync(id)` de `ContratoService`, `CicloQueryService` e `VinculoClienteService` | Application | a verificação do contexto para rotas por id que não passam pelo detalhe (o histórico genérico `/alteracoes`) |
| `DashboardFilter.ProjetoAtivoId`, `ImportListFilter`/`EscopoItemFilter.SomenteDoProjetoId`, `ICicloRepository.ListCiclosDosAtivosAsync(..., somenteDoProjetoId)` | Application/Data | os recortes "só do Projeto ativo" das consultas (os da integração com o OE — modo Abrangência — não devem usá-los) |

### 4.18 Peças do bloco B10 (eventos, versão e estado do ciclo; Ativo) que os próximos blocos usam

| Peça | Onde | Para quê |
|---|---|---|
| `DomainEventService.AddAsync` + `IDomainEventStore.Add` + `OperationNotRecordedException` | Application/Eventos + Data + Core | o evento na transação da operação (ABI-14): acrescente ao contexto e grave junto (`SaveChanges` da operação, ou `ExecuteInTransactionAsync` { operação → evento → `SaveChanges` }); falha = 503 `OPERACAO_NAO_REGISTRADA` e nada fica. **Toda operação nova que gera evento usa este caminho** (o `RecordAsync` fora da transação ficou só para os eventos do lote da integração) |
| `CicloEventos` (`RegistrarAsync`, `PedidoAsync`, `EstadoAsync`) + `CicloEstadoOperacional` + `ICicloEstadoRepository` | Application/Ciclos + Data | evento de ciclo com o estado operacional (dona: ABI-14): a ABI-04 (resposta ao OE), a ABI-15 (estado diário e carga inicial) e as ABI-08/ABI-09/ABI-17 (eventos com dois ciclos) reaproveitam a estrutura; `CicloEventos.SemMascara` (o estado e o XML sem a máscara) |
| `CicloService.MarcarAlteracao`/`SalvarAsync`/`CicloAlteradoAsync`/`ConferirVersaoAsync` | Application/Ciclos | a versão do ciclo somada no caso de uso (o estado sai com a versão nova no mesmo `SaveChanges`) e a recusa do ciclo alterado com o autor e a hora |
| `AtivoStatus` (Ativo/Baixado, `Legados`), `Ativo.Baixar`/`ReverterBaixa`/`NormalizarNumeroSerie` | Domain/Ativos | situações do Ativo e a forma gravada do número de série (ABI-12); a baixa por situação recusada com ciclo não encerrado (`IAtivoRepository.ListCiclosNaoEncerradosAsync`) |
| `AtivoConversaoRelatorio` + `AtivoConversaoService` + `B10_EventosVersaoCodigosAtivo.ConversaoSql` | Application/Ativos + Data | relatório puro e conversão (Api e migration com o mesmo algoritmo); CHECKs WITH NOCHECK como modelo para endurecer o banco sem DDL pela aplicação |

### 4.19 Peças do bloco B11 (máquina de estados, Conferência para o OE, Aditivo com Contrato pai) que os próximos blocos usam

| Peça | Onde | Para quê |
|---|---|---|
| `CicloStateMachine` (`Modo`, `Validate(from, to, row, extra, contexto)`, `NextTransitions`, `RotulosExigidos`, `Apply`) + `PassagemModo` + `PassagemContexto` | Domain/Ciclos | a tabela do OE (ABI-07) com o modo de cada passagem e os obrigatórios do destino, todos de uma vez (ABI-10). A Troca de Endereço (ABI-08/ABI-09) e a desistência da troca técnica (ABI-17) fazem as passagens de modo `TrocaDeEndereco`/`Sistema` — a rota genérica recusa essas passagens |
| `CicloDatas` (`Implantacao`, `Saida`, `Futura`, `Incoerentes`) | Domain/Ciclos | a coerência das datas do ciclo (Implantação ≥ Envio, saída ≥ Implantação, nenhuma futura) — a Data de Saída da ABI-08/ABI-09 usa `Saida` |
| `CicloService.PassarAsync` (`PedidoDePassagem`, `RotaDaPassagem`, `AoGravar`) | Application/Ciclos | **o único caminho de mudança de status**: máquina, histórico com a rota, versão, evento pelo destino e a trilha na mesma gravação. Operação nova que muda status (Troca de Endereço, troca técnica) passa por aqui (o `AoGravar` grava o que a operação acrescenta junto) |
| `CicloConferenciaOe.Avaliar` + `CicloRepository.ComPendencias` + `ICicloRepository.FindConferenciaAsync` | Application/Ciclos + Data | a Conferência para o OE (ABI-10): verificação nova = um ponto em `Avaliar` **e** o mesmo termo em `ComPendencias` (a suíte SQL confere que contam igual) |
| `CicloConversaoService` + `ICicloConversaoRepository` + `B11_MaquinaEstadosConferenciaAditivo.ConversaoInativoSql`/`ConversaoAditivoSql` | Application/Ciclos + Data | relatório do que a conversão do Inativo e do Aditivo não resolve (administrador global) e as conversões idempotentes da migration |
| `ContratoService.ConverterCiclosDoAditivoAsync` + `IContratoRepository.ListLigacoesAsync`/`ListOpcoesContratoPaiAsync`/`FindContratoPaiAsync` | Application/Contratos + Data | o Contrato pai do Aditivo (ABI-13): as ligações que travam o tipo, as opções e a conversão dos ciclos no primeiro preenchimento (com `CicloEventos`) |
| `ConferenciaOePanel` + `linkDaPendencia`; `getLocalNextTransitions(status, situacao, canDelete)`, `podeEncerrar`/`podeCancelar` | frontend (components/baseInstalada, utils) | o painel informativo (no detalhe do ciclo e na tela Pendências para o OE) e as passagens que a tela oferece, iguais à tabela do servidor |

### 4.20 Peças do bloco B12 (movimentações do ciclo: Troca de Endereço, mudança de vínculo, troca técnica) que os próximos blocos usam

| Peça | Onde | Para quê |
|---|---|---|
| `CicloStateMachine.Validate(..., modo)` + `PassagemModo` | Domain/Ciclos | a passagem só é aceita no modo dela (comum, Troca de Endereço, sistema); a volta a Ativo das desistências não confere os campos do Ativo. A confirmação de Solicitação de Conciliação (ABI-04/ABI-06) usa o mesmo modo da operação manual |
| `CicloService.ValidarNaMaquinaAsync` / `ConferirPassagemAsync` / `AplicarPassagem` | Application/Ciclos | as peças da passagem (máquina, conferências fora dela — filial, loja do Ativo — e a gravação com o histórico e a versão), usadas por `PassarAsync` (uma passagem, com o evento pelo destino) e pelas operações com dois ciclos |
| `CicloService.ExecutarOperacaoAsync` (`OperacaoDeCiclos`, `PassagemDaOperacao`) | Application/Ciclos | **o caminho das operações com dois ciclos**: trava da cobertura da loja, passagens na ordem (uma gravação por passagem — a ordem importa para o índice do ciclo vigente), ciclo novo e um só evento (`CicloEventos.RegistrarOperacaoAsync`), tudo numa transação. A confirmação da Solicitação de Conciliação do tipo Troca de Endereço, Mudança de vínculo ou Troca técnica (ABI-04) chama as mesmas operações (`IniciarTrocaEnderecoAsync`, `MudarVinculoAsync`, `CreateAsync` com troca técnica) |
| `CicloEventos.RegistrarOperacaoAsync` + `CicloEventoMovimentacao` | Application/Ciclos | o evento de uma operação com dois ciclos: o `data` do agregado com `estadosOperacionais` (o estado de cada ciclo pelo papel); `estadosOperacionais` vai sem máscara, como o `estadoOperacional` |
| `CicloMotivoMovimentacao`, `CicloMovimentacao`, `CicloDatas.Movimentacao` | Domain/Ciclos | os motivos (origem do ciclo novo), os textos fixos das operações, a trava do destino não efetivado e a data efetiva das movimentações |
| `ICicloRepository.FindDestinoDaTrocaAsync` / `TemOperacaoPosteriorAsync` / `FindSubstitutoAsync` / `FindUltimoCicloDoAtivoAsync` / `ListDerivadosAsync` | Application/Ciclos + Data | as ligações entre ciclos (destino da troca, "operação posterior" da Q-060 b, substituto não Cancelado, último ciclo do Ativo para a devolução com ciclo novo e os derivados do detalhe) |
| `acoesDeMovimentacao`, `destinoNaoEfetivado`, `avisoDaTroca`; `MovimentacaoDialogs` | frontend (utils/movimentacoes.ts, components/baseInstalada) | o que a tela oferece por status e pelos ciclos do mesmo Ativo, e os diálogos das seis ações (os erros por campo do servidor voltam no campo) |

### 4.21 Peças do bloco B13 (Solicitações de Conciliação do OE: recebimento e fila) que os próximos blocos usam

| Peça | Onde | Para quê |
|---|---|---|
| `SolicitacaoOe`, `SolicitacaoOeVersao`, `SolicitacaoOeItem`, `SolicitacaoOeDependencia` + `SolicitacaoOeSituacao`/`SolicitacaoOeTipo`/`SolicitacaoOeVersaoSituacao`/`SolicitacaoOeConflito`/`SolicitacaoOeResposta`/`SolicitacaoOeIndicador` | Domain/SolicitacoesOe | a solicitação (uma por empresa e Nº) com a versão vigente e a decidida, os campos da decisão (`decidida_por`, `decidida_em`, `motivo_decisao`), do conflito de versão e da resposta ao OE (`resposta_situacao`, `resposta_evento_id`) que a ABI-04/ABI-05 preenchem; as listas fechadas e os rótulos; a contagem de 3 dias (`EstaAtrasada`, `IdadeEmDias`) |
| `IntegracaoOeCredencial` (`Gerar`, `Hash`, `Assinar`, `Conferir`, `Instante`) + `IntegracaoOeConfiguracao` + `IntegracaoOeConfiguracaoService` | Application/SolicitacoesOe | a credencial técnica da ABI-01 (chave em SHA-256, segredo cifrado com `WebhookSecretCrypto`, assinatura `sha256=` de `"{carimbo}.{corpo}"`, janela de 5 minutos) e a configuração única em `system_configs`. **As rotas do conflito de versão e da confirmação de entrega da ABI-04 (`/v1/integracoes/oe/solicitacoes/{numero}`, `/conciliacoes`, `/entregas`) usam a mesma conferência**; a ABI-15 lê `HorarioEstadoDiario` e `Habilitada` |
| `SolicitacaoOeLeitor` + `SolicitacaoOeEntrada` | Application/SolicitacoesOe | a leitura do corpo e a estrutura de cada tipo (os obrigatórios da ABI-01, datas no horário de São Paulo, XML sem DTD), os dados da fila tirados da solicitação (`ProjetoCodigo`, `LojaCodigoTerceiros`, `ItemPrincipal`...) e os JSONs como chegaram — a análise (ABI-03) e a confirmação (ABI-04) leem `dados_propostos_json`/`cadastros_json` da versão vigente |
| `SolicitacaoOeRecebimentoService` | Application/SolicitacoesOe | o recebimento numa transação (empresa do Tenant ativada no `BusinessUnitContext`, idempotência pelo índice único, versões, dependências, desistência, reanálise com o evento `conciliacao.reanalise` no outbox), a trilha `recebimento_solicitacao_oe` e `integration_logs`. Modelo para rota de integração **sem usuário**: `[AllowAnonymous]` + conferência no serviço + `BusinessUnitContext.Activate` depois de conferir a empresa |
| `ISolicitacaoOeRepository` (`Bloqueadas`, `ComCadastroAusente`, `AlteradasNaBaseInstalada` no `SolicitacaoOeRepository`) + `SolicitacaoOeQueryService` | Application + Data | a fila (abrangência, filtros, contadores, modos, CSV), o resumo e o aviso no ciclo. Os indicadores calculados são um filtro só, usado no filtro "indicador" e na marcação das linhas (conferido no SQL Server). **A ABI-03/ABI-04 conferem "Bloqueada por dependência" e "Obsoleta" antes de decidir** e, na recusa, passam as dependentes a Em reanálise com o mesmo evento |
| `DomainEventService.AddAsync` → `eventId` | Application/Eventos | o evento na transação devolve o `eventId` (a resposta ao OE guarda o evento que a leva, para casar a entrega) |
| `CicloQueryService.VerificarCicloAsync` | Application/Ciclos | o ciclo existe na empresa (404) e está no contexto da sessão como o detalhe (403) — para rotas que pendem do ciclo sem montar o detalhe |
| `SolicitacoesOe` (tela), `IntegracaoOeTab`, `SolicitacaoOeAviso`, `SolicitacoesOeCard`, `useSolicitacoesOeCount`, `solicitacoesOeService`/`integracaoOeService` | frontend (pages, components, hooks, services) | a fila (contadores como filtros rápidos, modos, filtros salvos, CSV), a aba da configuração (só o administrador global; chave e segredo uma vez), o aviso no detalhe do ciclo (`podeAbrirSolicitacoesOe` informado pela tela), o cartão da página Início e o contador do menu (`badge: 'solicitacoes_oe'` em `navigation.ts`) |

### 4.22 Peças do bloco B14 (análise, confirmação e recusa das Solicitações de Conciliação) que os próximos blocos usam

| Peça | Onde | Para quê |
|---|---|---|
| `SolicitacaoOeAvaliador` (`AvaliarAsync`) + `SolicitacaoOeAvaliacao`/`SolicitacaoOePlano` | Application/SolicitacoesOe | **o cálculo único da análise e da confirmação**: ciclos citados pelo papel, dependências, comparação, verificações (Impede/Alerta, com os códigos de `SolicitacaoOeVerificacaoCodigo`), prévia dos cadastros e o plano do que a confirmação cria. Usa as regras das operações (máquina de estados no modo comum, conferência do vínculo, validações dos serviços de cadastro). Os tipos fora desta história (`TiposDestaHistoria`) e as passagens de/para Em movimentação marcam `DecisaoDisponivel = false` com o Impede `DECISAO_NAO_DISPONIVEL` — **a ABI-06 (B15) liga esses casos aqui e no `ExecutarAsync` da decisão** |
| `SolicitacaoOeAnaliseService` + `ISolicitacaoOeAnaliseRepository`/`SolicitacaoOeAnaliseRepository` | Application + Data | a tela de análise (o DTO dos sete blocos, as ações e o estado que deve prevalecer) e o documento recebido (XML; o DANFE é montado no controller pelo `DanfeService`, que não existe no Worker). O repositório lê os cadastros por código (com as projeções depois dos filtros, para o SQL Server traduzir), os eventos e a trilha da empresa e a solicitação pelo evento da resposta (sem o filtro da empresa — a entrega não tem Tenant) |
| `SolicitacaoOeAcesso` | Application/SolicitacoesOe | carrega a solicitação (404) e confere a **abrangência** (`NaAbrangenciaAsync`; fora dela, `projetoContexto.NegarAsync` com o modo `Abrangencia` — 403 `projeto-fora-do-contexto` com a trilha). Use em toda rota nova da solicitação por id (ABI-05) |
| `SolicitacaoOeDecisaoService` (`ConfirmarAsync`, `RecusarAsync`, `RegularizarAsync`, `CiclosDaDecisao`) | Application/SolicitacoesOe | a decisão numa transação: cadastros que faltam, a operação pelos serviços da aplicação, a decisão (a corrida conferida de novo dentro da transação), o evento da resposta e, na recusa, as dependentes em reanálise. Durante a decisão vale a abrangência (troca temporária do `OperationalScopeContext`). O pedido de correção (ABI-05) e as movimentações (ABI-06) entram como novos casos do mesmo caminho |
| `SolicitacaoOeIntegracaoService` | Application/SolicitacoesOe | as rotas do middleware sem usuário (consulta, resultado da conciliação, confirmação de entrega): integração habilitada, `IntegracaoOeCredencial.Conferir`, o `X-Tenant-Id` ativado no `BusinessUnitContext`, trilha `conciliacao_solicitacao_oe`/`entrega_resposta_oe`. A ABI-15 pode reusar a consulta (`ConsultaAsync`: o estado operacional atual dos ciclos envolvidos) |
| `SolicitacaoOeEventos` (`Pedido`, `ReanalisePayload`, `Usuario`, `Instante`, `EhResposta`) | Application/SolicitacoesOe | o envelope das respostas ao OE (`conciliacao.confirmada`/`recusada`/`reanalise`/`regularizada`, agregado `solicitacao_oe`, sem máscara). O despachante só atualiza a situação da entrega dos tipos de `EhResposta` |
| `TrilhaAdiada` | Application/Auditoria (+ `AuditTrail` em Data) | adia as entradas da trilha enquanto ligada: grava todas no fim da transação confirmada e só as de erro na desfeita (a trilha usa contexto próprio). Para qualquer operação composta que chame serviços que gravam trilha |
| `DomainEventContexto` | Application/Eventos | enquanto ligado, todo evento gravado leva `metadata.solicitacaoOe`; o `CicloService` grava o mesmo no `metadata_json` do histórico de status. Para marcar eventos como consequência de uma operação externa |
| `CicloService.CorrigirDadosAsync` (`CorrecaoCicloInput`) e os campos `[JsonIgnore]` `CreateCicloInput.JustificativaDaTroca`/`UpdateCicloInput.DataEfetivaDoVinculo` | Application/Ciclos | a correção de campos do ciclo com as regras da edição (inclusive só a NF de devolução e a Data de Devolução em ciclo encerrado), e os ajustes internos das operações chamadas pela confirmação (não vêm do corpo HTTP) |
| `ProjetoService`/`ClienteService.CreateIntegracaoAsync`, `ValidarInclusaoAsync` (Projeto, Cliente, Contrato), `CadastrosAuxService.ValidarModeloAsync` | Application/Cadastros | criar com a origem Integração e conferir os dados sem gravar, com as mesmas mensagens da tela (a prévia da análise e a criação na confirmação) |
| `IWebhookDispatchStore.AtualizarRespostaOeAsync` + `SolicitacaoOeResposta.DepoisDaEntrega` | Application/Webhooks + Data + Domain | a situação da entrega da resposta ao OE atualizada pelo despachante (Aceita pelo middleware / Falha na entrega), pelo `resposta_evento_id` da solicitação |
| `SolicitacaoOeAnalise` (tela `/solicitacoes-oe/:id`) e os diálogos de decisão; `?action=new&...` em Projetos, Clientes e Contratos | frontend (pages) | a análise e a decisão; os cadastros abrem a inclusão preenchida pelo link da prévia |

### 4.13 Peças do bloco B02 (Filial) que os próximos blocos usam

| Peça | Onde | Para quê |
|---|---|---|
| `FilialService.ValidateForCicloAsync(id, FilialUsoCiclo)` + `FilialService.CicloField` | Application/Filiais | filial de uma NF do ciclo (saída ou entrada): empresa ativa e Ativa, erro no campo da filial; quem chama confere só quando o valor muda |
| `Filial.ChaveCodigo` | Domain/Filiais | comparação de código igual à do índice único com a collation `_CI_AI` (sem caixa, sem acento, sem espaços à direita) — modelo para relatórios de conversão que precisam prever o índice |
| `FilialConversaoRelatorio` + `FilialConversaoService` + `IFilialConversaoRepository` | Application/Filiais + Data | relatório puro (a mesma regra do SQL da migration) e conversão pela Api em todas as empresas (o repositório passa o escopo a processo de sistema para gravar com a empresa de cada registro) |
| `FilialSituacaoInput` / rotas `:id/inativar` e `:id/reativar` | Application/Filiais + Api | situação por ações próprias com justificativa e permissões diferentes (excluir × alterar), com a recusa listando os registros que impedem (detalhes `CICLO_NAO_ENCERRADO` + `MAIS_CICLOS`) |

### 4.23 Peças do bloco B15 (reanálise, movimentações, estado diário e pendências de integração)

| Peça | Onde | Para quê |
|---|---|---|
| `SolicitacaoOeOperacao` + `SolicitacaoOeAvaliacao.Operacao`/`EfeitoDaConfirmacao`/`TrocaRelacionada` | Application/SolicitacoesOe | a operação que a confirmação executa quando não é a direta do tipo (Troca de Endereço, conclusão, conversão em devolução, mudança de vínculo com ciclo novo, os casos da desistência) e o efeito do caso para o diálogo. O avaliador decide; `SolicitacaoOeDecisaoService.MovimentacaoAsync` chama as operações do B12 na transação da decisão |
| `SolicitacaoOeDecisaoService.PedirCorrecaoAsync` + `RecusarNaTransacaoAsync`/`TrilhaDaRecusaAsync` | Application/SolicitacoesOe | o pedido de correção ao OE (ABI-05) e a recusa reutilizável dentro de outra decisão (a desistência recusa a Troca de Endereço na mesma transação, sem mandar a desistência para reanálise) |
| `EtapaTrocaEnderecoInput.DataEncerramentoDaSolicitacao` | Application/Ciclos | `[JsonIgnore]`: a data do encerramento da conclusão vinda do OE (a rota da tela continua com a do dia) |
| `EstadoDiarioService` (`ExecutarAsync`, `RotinaDiariaAsync`, `VerificacaoCargaAsync`) + `IEstadoDiarioRepository` + `EstadoDiarioExecucao`/`EstadoDiarioLote` | Application/EstadoDiario + Data + Domain | a rotina única do estado diário, do "Executar agora" e da carga inicial (ABI-15): seleção dos ciclos, lotes de 500 com o evento pelo outbox, uma execução por vez por empresa, situação e lotes com falha |
| `ICicloEstadoRepository.ListRelacionadosAsync` | Application/Ciclos + Data | os cadastros de vários ciclos de uma vez (o mesmo resultado de `FindRelacionadosAsync`, conferido no SQL Server) — para montar `CicloEstadoOperacional` em lote |
| `ICicloRepository.ListConferenciaNaoFinaisAsync` | Application/Ciclos + Data | os dados do painel "Conferência para o OE" de todos os ciclos não finais da empresa (a verificação da carga inicial com `CicloConferenciaOe.Avaliar`) |
| `IWebhookDispatchStore.AtualizarLoteEstadoAsync` + `EstadoDiarioEntrega.DepoisDaEntrega`/`EstadoDiarioSituacao.DepoisDasEntregas` | Application/Webhooks + Data + Domain | a entrega de um lote atualizada pelo despachante e a execução Concluída ↔ Concluída com falhas (o reenvio do lote é o reenvio da entrega) |
| `WebhookDispatcherWorker.EstadoDiarioAsync` | Worker | a rotina diária no laço do despachante (a cada minuto, escopo próprio de processo de sistema) — nenhum agendador novo |
| `PendenciasIntegracaoService` + `IPendenciasIntegracaoRepository` + `IntegracaoPendenciaCiencia` | Application/PendenciasIntegracao + Data + Domain | as quatro abas das pendências de integração (ABI-16), os contadores, a abrangência sobre o Projeto derivado (na memória: evento → ciclo → solicitação) e a ciência (uma por item) |
| `DataLoadOptions.VariaveisAusentes`/`ConfiguracaoAusente` | tools/DataLoad | a ferramenta de carga sem credencial no código: sem as variáveis de ambiente, para com a mensagem de configuração ausente |
| `EstadoDiarioSecao`, `PendenciasIntegracao`, `usePendenciasIntegracaoCount`, `estadoDiarioService`/`pendenciasIntegracaoService`; `NavItem.anyOf`/`globalAdminAlso`; o diálogo `CorrecaoDialog` da análise | frontend (components/integracaoOe, pages, hooks, services, layouts) | o Estado diário em Configurações › Integração com o OE, a tela das pendências com o contador do menu (badge `pendencias_integracao`), o item de menu visível por qualquer um de vários módulos ou para o administrador global, e o pedido de correção na análise |

## 5. Quando o schema do Node mudar

> **Desde o bloco B01 o Node está congelado:** o esquema evolui pelas migrations do .NET (uma por bloco). Ao criar uma, acrescente a entrada em
> `tests/Techub.BaseInstalada.Data.Tests/Schema/dotnet-evolucoes.json` e, se a migration converte dados, teste o caminho da recarga (banco até a base →
> carga → migrations posteriores) na suíte SqlServer.Tests. Os passos abaixo valem só se o catálogo do Node voltar a ser a referência.

1. O time do Node cria a migration Knex, aplica e roda `npm run db:schema:snapshot` (regrava `catalog.json` e
   `generated/mssql.sql`).
2. Aqui: copie o catálogo para `tests/Techub.BaseInstalada.Data.Tests/Schema/catalog.snapshot.json` (último: 27/11, 41
   tabelas, 538 colunas, 36 migrations). Se alguma migration do Node ainda não foi aplicada (banco fora do ar), transcreva-a
   no overlay opcional (`tools/catalog-to-ef/pending/catalog-overlay.json` + `mssql-overlay.sql`, cópia em
   `Schema/catalog-overlay.json`) e apague-o quando o catálogo já trouxer tudo. Hoje não há overlay.
3. Ajuste entidade e mapeamento (à mão; ou `node tools/catalog-to-ef/generate.mjs`, que sobrescreve os arquivos
   gerados — as regras ficam nos `*.Rules.cs`).
4. `dotnet ef migrations add <Nome> --project src/Techub.BaseInstalada.Data --startup-project src/Techub.BaseInstalada.Data`.
5. Gere o script e compare: `dotnet ef migrations script ... --output docs/migration-initialcreate.sql` (ou um script da
   migration nova) e `node tools/catalog-to-ef/compare-mssql.mjs`.
6. `dotnet test` (o `ModelMatchesCatalogTests` acusa qualquer divergência).

## 6. Pipeline HTTP e serviços (Program.cs)

```
ConfigureBaseInstaladaHost      limite do corpo (MAX_JSON_PAYLOAD_MB) e porta (APP_PORT)
AddBaseInstaladaApi             AddTechubApi (JSON do contrato, erros, autorização) + AddApplication
                                + AddApplicationSecurity + AddApplicationAdministration (etapa 8a)
                                + AddApplicationAccountAndSettings (etapa 8b)
                                + AddTechubSpreadsheetExport + AddApplicationExports
                                + AddData + AddTechubLocalFileStorage(UPLOAD_DIR) + IDanfePdfRenderer
                                + IEmailTransport (MailKit) + ILdapConnector (Novell) + AccountOptions/SmtpEnvOptions/LdapEnvOptions
                                + IDirectoryAuthenticator (LdapDirectoryAuthenticator, etapa 9a) + TrustProxySetting + RateLimitOptions
                                + AddWebhookSettings (WEBHOOK_ENCRYPTION_KEY, política de destino, WEBHOOK_WORKER_ENABLED — etapa 9b)
                                + JWT/bcrypt + esquema NodeJwt + CORS
UseTechubApi                    correlação (IP pelo TRUST_PROXY) → erros → 404/405 → cabeçalhos de segurança → Content-Type
UseCors → UseTechubRateLimit (RATE_LIMIT_* / AUTH_RATE_LIMIT_*) → UseAuthentication → UseAuthorization → MapControllers
```

## 7. Worker (despachante de webhooks)

```
Techub.BaseInstalada.Worker (Host genérico, sem ASP.NET)
  AddBaseInstaladaWorker        AddApplication + AddData (SQL Server) + relógio de São Paulo + SystemUser/NoRequestContext
                                + AddWebhookSettings (as mesmas variáveis da Api) + WebhookHttpClient (HttpClient sobre o
                                  SocketsHttpHandler da WebhookConnection: sem proxy, sem seguir redirecionamento, política de destino
                                  conferida em cada conexão) + AddApplicationWebhookDispatch (WebhookDispatcher + WebhookEventFailureTracker)
  WebhookDispatcherWorker       BackgroundService: WEBHOOK_WORKER_ENABLED=true → a cada WEBHOOK_WORKER_INTERVAL_MS um ciclo
                                (PeriodicTimer, sem sobreposição) num escopo de processo de sistema (sem filtro de BU):
                                batimento em system_configs (30 s) → WebhookDispatcher.RunCycleAsync(WEBHOOK_WORKER_BATCH_SIZE,
                                WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS)
  EmailQueueWorker              esqueleto (Worker:EmailsEnabled)
  (bloco B15, no mesmo laço)    a cada minuto, depois do ciclo do despachante, EstadoDiarioService.RotinaDiariaAsync num escopo próprio de
                                processo de sistema: integração habilitada e depois do OE_HORARIO_ESTADO_DIARIO, uma execução Diária por dia
                                em cada empresa Ativa (os lotes vão para o outbox e este despachante os entrega)
```

Um ciclo (`WebhookDispatcher`, Application, sobre a porta `IWebhookDispatchStore` — `WebhookDispatchStore` no Data):

0. **Recuperação (etapa 10b).** Entregas IN_FLIGHT com `updated_at` anterior a agora − `WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS` (o processo caiu no meio do
   envio) voltam para RETRY_SCHEDULED vencida, com o motivo (`UPDATE` condicional) — o `recoverStuckInFlight` do Node de 30/11.
1. **Fase A (Outbox).** `domain_events` RECORDED sem `processed_at`, pelo id, até o lote → sem BU / JSON inválido / sem envelope = IGNORED (motivo do Node);
   senão as assinaturas ativas do tipo na BU, filtradas por `status_filter`/`filter_json`, ganham uma entrega PENDING cada (chave `<event_id>_<subscription_id>`,
   idempotente) e o evento recebe `processed_at`. Cada gravação vai para o banco na hora (como o Node); erro no evento = log, contexto limpo, próximo evento;
   5 falhas seguidas do mesmo evento = ERROR com o motivo (`WebhookEventFailureTracker`, em memória do processo). `filter_json` que não é objeto = sem filtro.
2. **Fase B (envio).** Retrato das vencidas (PENDING ou RETRY_SCHEDULED com `next_retry_at <= agora`) e, para cada uma, a **reserva atômica**
   (`UPDATE ... SET status='IN_FLIGHT', updated_at=agora WHERE id AND situação`, `ExecuteUpdate`; 0 linhas = outro despachante pegou) → assinatura
   (excluída = FAILED; inativa = CANCELED) → destino conferido (bloqueado = FAILED) → segredo decifrado (ilegível = DEAD_LETTER, sem tentativa) → envio sem
   seguir redirecionamento → tentativa registrada → DELIVERED (2xx/409) / FAILED (400/401/403/422 ou conexão recusada pela política) / DEAD_LETTER /
   RETRY_SCHEDULED (3xx, 429, 5xx, rede).

**Convivência com o Node (revista na etapa 10b, ADR-027):** o Node de 30/11 reserva com o mesmo `UPDATE` condicional, então despachantes Node e .NET — e
várias instâncias de cada um — podem rodar juntos sobre o mesmo banco, com o mesmo `WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS` (maior que o maior `timeout_ms`), a
mesma `WEBHOOK_ENCRYPTION_KEY` e a mesma política de destino (condições no README). Com um Node anterior a 30/11, um lado só. A Api .NET não despacha: o
`/webhooks/health` lê o batimento do Worker.

## 8. Testes

| Projeto | O que garante |
|---|---|
| Domain.Tests | CNPJ (DV com ASCII−48, pesos, normalização), regras das entidades, `NodeCompat`, mascaramento igual ao Node |
| Application.Tests | regras de Clientes (ordem/mensagens/campos, vínculos, cascata, versão), login/refresh/logout, troca de senha e política (vetores gerados no Node), hash SHA-256 do refresh token, permissões, exportação (coleta, limite, células, rótulos), histórico (tipo, diferenças, chaves estrangeiras), lookups; transversais da fase 3 (catálogo de eventos e modo estrito, `FieldChanges` com datas e números, `NodeCompat` de valores JSON, `NodeDates`, regras de escopo por projeto); fase 4: validações do ciclo (localidade, filial, ativo), regras puras da importação, CSV do fast-csv e `String(n)` do JavaScript; etapa 5: XML da NF-e, `toBool`, ids e dados do lote, timeline (encerramento e cancelamento); etapa 6: `booleanFields`, `motivoDaFalha`, zod das preferências, preferências de tabela e filtros salvos, foto (assinatura, metadados, base64 do Node, versão), ações rápidas, `ROUND(AVG)` do dashboard e `Number()` do JavaScript; etapa 7: XML da NF-e com vetores gerados pelo próprio `parseNfeXml` do Node
(fast-xml-parser: listas, `[object Object]`, entidades, XML cortado, DTD recusada), `parseFloat`/`toLocaleString('pt-BR')`, `path.extname`,
`validateFavoritePayload`, limite do motivo do lote e filtros dos eventos; etapa 8a: `parseInt` como número, ENUM `_ai_ci`, texto × coluna
numérica do MySQL, senha forte do cadastro pelo administrador, `sanitizeText`, `BodyNumber` (template literal e `new Set`), catálogo e ordenação
das permissões, leitura dos valores da trilha como o mysql2, IP normalizado e o registro direto da trilha; etapa 8b: regras puras do LdapService (filtro com escape, `userAccountControl`/`lockoutTime`/
`accountExpires`/`msDS-User-Account-Control-Computed`, FILETIME, escolha do login e da entrada, URL, tempo limite, mensagens de TLS), modelos de
e-mail com o HTML escapado e o texto puro, envio sem SMTP configurado, tokens UUID v4 e o arquivo órfão do upload; etapa 9a: `UserAdminRules` (id estrito,
`master`, situação/tipo, proteção da situação, paginação, conflitos, vínculos normalizados, linhas de acesso por projeto), política de senha com o sujeito do
cadastro, registro da trilha com a máscara/BU/ids, leitor do corpo da integração (`String()`/verdade do JavaScript, quantidade), validação do item,
paginação das consultas da integração e as recusas do AD no login; etapa 9b: tokens de uso único em SHA-256 (busca com o texto antigo em UUID), e-mails
(escape, texto puro, assunto numa linha, links do `FRONTEND_URL`, validade, `email_logs` 150/150/50/500), senha mascarada nos testes de SMTP/LDAP, booleanos
do LDAP, `LDAP_AUTH_*` do ambiente; webhooks: cifra AES-256-GCM e assinatura HMAC com vetores gerados no Node, regras de tentativa e de atraso (com dispersão),
filtros da assinatura, política de destino (bloqueios do Node e internos do .NET, redes liberadas), `JSON.stringify`/`String()` do JavaScript e o envio HTTP
com `HttpMessageHandler` dublê (cabeçalhos, máscara, `Retry-After`, corte do corpo, tempo esgotado, "fetch failed", GET com corpo); etapa 10b: 2xx = sucesso,
estratégia de atrasos estrita e gravada em dobro, `ParseFilterConditions`, `WebhookStoredJson` (os casos do `webhook-json-gravacao.test.ts`), lista de redes do
`parseAllowedTargetNetworks`, IPv4 mapeado em hexadecimal, 3xx não seguido, destino recusado na conexão, cabeçalhos em dobro/da conexão, `Accept`/`User-Agent`,
BOM do corpo; Domain.Tests: máquina de estados do ciclo e formato do código, máscara de 29/11 (vetores do `sensitiveData.ts`), `SaoPauloTime`/`SystemClock` (22h de São Paulo = 01h UTC) e `JsTrim` |
| Data.Tests | modelo EF = catálogo do Node (41 tabelas); filtros de BU e exclusão lógica; interceptors de BU, datas e versão; consultas do histórico e do lookup; retratos dos eventos (`EntitySnapshotService`: chaves do Node, datas ISO, sem filtros; ativo com ciclo atual e ciclo com ativo, tinyint 0/1 e DECIMAL texto) |
| Api.Tests | contrato JSON de login, refresh, logout, trocas de senha, /auth/me, seleção de BU, Clientes, Cadastros auxiliares, Projetos, Contratos, Localidades, Filiais e Ativos (CRUD, erros por campo, versão, vínculos, escopo por projeto, trilha e eventos gravados, export lido de volta com ClosedXML, importação .csv/.xlsx com prévia e gravação, recebimento do arquivo, alterações e lookups com as permissões do Node, rota com duas permissões); Base Instalada (leituras com as chaves do Node, DECIMAL texto e "SIM"/"NAO", timeline, visão do projeto, inclusão com o código pela SEQUENCE — gerador de teste —, validações na ordem do Node, um ciclo ativo por ativo, alteração com eventos fiscais/genéricos/troca técnica/localidade, versão, encerramento, cancelamento, lote, transições fora do envelope, status-history, exportação); etapa 6: horário de São Paulo às 22h (inclusão, transição, encerramento, nome do arquivo), colunas e filtros fiscais da listagem, `motivo_encerramento`, localidade validada, `monitoramento` sem evento falso, motivo de falha do lote, perfil (preferências, foto binária com cache/ETag), preferências de tabela, filtros salvos (limites, nome e padrão únicos), favoritos, Início (global e restrito), dashboard (indicadores, distribuições, alertas, recentes, filtros e escopo) e lookups estáticos; etapa 7: motivo aparado na trilha/evento e
limite no lote, Início com ciclos sem projeto, favoritos validados; anexos (upload multipart lido de volta do disco, checksum, trilha,
listagem, download com o nome do Node, remoção, erros do multer, latin1, BU e permissões), DANFE (parse comparado ao Node, PDF lido de volta
— estrutura xref e fluxo de conteúdo —, prévia, ciclo, escopo, XXE, `xml` não texto), dossiê do ativo e do contrato (chaves e ordem,
tinyint/DECIMAL, escopo, duas permissões, `diasParaVencimento` com relógio fixo), eventos de domínio (filtros, paginação, escopo, detalhe
mascarado, códigos de erro, rota só com dígitos); gerador de PDF e armazenamento local; etapa 8a: autorização legada (sem cabeçalho só o
Administrador, códigos no `error.code`, `master`, trilha `acesso_negado`, **vínculo/perfil/permissão excluídos não autorizam**), usuários
(listagem com `limit`, detalhe, cadastro com senha provisória lido de volta pelo login, as cinco chaves do PATCH, situação com sessões, vínculo →
PENDENTE, exclusão protegida), acesso por BU/projeto (leitura, validações na ordem, gravação com a trilha de cada passo, `accessMode` sem
validação), perfis e matriz de permissões, BUs, rota pública fora do envelope e a consulta da trilha (nomes, máscara, filtros e paginação do
Knex); etapa 8b: anexos com o ciclo da rota e o escopo por projeto (404/403), erros do upload em 400 no campo `file`, nome UTF-8, `Content-Disposition`
com `filename*`, eventos por agregado com escopo, dossiê com ciclos sem projeto, coordenadas do quadro de totais do DANFE e o 500 genérico do tratador
global; cadastro público (sem o token de aprovação na resposta, solicitação e token de 48 h, aviso aos aprovadores pelo dublê de SMTP, trilha), recuperação
e redefinição de senha (token de 1 h, uso único, sessões encerradas), check-ad pelo dublê de LDAP (filtro, bind de serviço, recusas fora do envelope),
aprovações pelo link e administrativas (atômicas, trilha, eventos, aprovação completa com o acesso da 8a) e configurações de SMTP, segurança e LDAP
(senhas mascaradas, gravação em `system_configs`, testes de conexão, autorização legada); etapa 9a: usuários/acesso/perfis/BUs/trilha com as correções do
Node de 30/11 (campos enviados, conflitos 400/409, ids estritos, `master` e própria conta, situação normalizada, vínculos e acesso por projeto conferidos,
catálogo da matriz, paginação com teto, trilha mascarada na transação), aprovação completa validada antes, login de conta AD pelo dublê de LDAP (etapas,
recusas fora do envelope, sincronização e conta PENDENTE), limite de requisições (geral, estrito, `Retry-After`, desligado, `TRUST_PROXY`) e a integração
de escopo contratado (cadastros, ativos/ciclos PENDENTES, idempotência, 207/422, item repetido, acesso do solicitante, consultas, diagnóstico e reparo);
etapa 10a: item desfeito sem trilha/eventos, reenvio do lote sem duplicar, status do log, ids sem máscara no reenvio idempotente, paginação com padrão/teto,
excedente com trilha e `ciclo.cancelado`, reparo com eventos e só o modelo da BU, escopo por projeto nas consultas e no reparo, login AD sincronizando a conta
do login e o 409 `AD_ACCOUNT_AMBIGUOUS`, varredura de ids no mesmo balde do limite geral;
etapa 10b: webhooks com o destino recusado em 400 no campo `targetUrl` (inclusive link-local), `targetUrl`/`name` da alteração no campo, campos JSON gravados uma
vez (e 400 no campo), `INTERNAL_ERROR`, reprocessar zerando as tentativas e tentativas pelo id; cadastro com a trilha na transação e o e-mail depois; aprovação
(link e administrativa) recusando perfil/BU excluídos no campo; senha forte lida com `!= "false"`; URL LDAP inválida no teste, no login AD e no check-ad; item 107
da integração;
etapa 9b: tokens gravados em SHA-256 e o link com o texto (cadastro, recuperação, aprovação), linha antiga em UUID aceita, redefinição com a política e
`must_change_password`, check-ad enxuto, recuperação de conta AD genérica, aprovações sem autor no link, vínculo ativo, aviso de rejeição, corridas simuladas
(`RaceSimulator`: token/solicitação/situação gastos por outra requisição = nada gravado), configurações (senha gravada, `alteracao_configuracao_seguranca`,
booleanos), nome do anexo em `filename*`, motivo da rejeição pela gaveta; webhooks: as 12 rotas (201 fora do envelope, segredo decifrável no formato do Node,
listas com filtros e paginação, alteração parcial, ativa/inativa, exclusão lógica, entregas com tentativas, reprocessar/cancelar condicionais, saúde pelo
batimento, catálogo, URL/destino com o status do Node, internos bloqueados, `INVALID_JSON`, BU e permissões);
401/403; isolamento por BU; tokens e hashes do Node |
| Worker.Tests | despachante de webhooks (etapas 9b e 10b) sobre o EF InMemory com o `WebhookDispatchStore` real, o `WebhookHttpClient` com `HttpMessageHandler` dublê e o relógio fixo: fase A (entrega por assinatura filtrada, eventos ignorados, idempotência, `filter_json` "null"/lista/em dobro, evento com 5 falhas seguidas = ERROR), fase B (cabeçalhos, assinatura, `x-bi-timestamp`, tentativa registrada, desfechos 2xx/400/500/429/rede/letra morta, estratégia de atrasos, 3xx não seguido, conexão recusada = FAILED), recuperação das presas em IN_FLIGHT, reserva atômica entre dois contextos, assinatura excluída ou inativa, destino bloqueado, segredo que não decifra (DEAD_LETTER), desligamento no meio do envio, batimento, conexão protegida (recusa antes de abrir o socket, sem redirecionamento) e as variáveis do Worker (faixas) |
| ArchitectureTests | direção das dependências, Core sem Base Instalada, Core empacotável, autorização explícita em toda ação, MailKit e a biblioteca LDAP só na Api |
| DataLoad.Tests | ferramenta de carga (etapa 10a) sem banco: ordem pelas FKs do modelo real (41 tabelas, FK adiada do ciclo), identidades/computadas/CHECKs lidos do modelo, plano contra o catálogo do MySQL (nenhum erro de estrutura, as 17 colunas geradas fora), conversões (`tinyint(1)`, faixas, DECIMAL, datas zero/inválidas, `datetime2(0)`, UTF-16, enum × CHECK, JSON), duplicidade sob a collation com filtro, hash do conteúdo, regras de recusa/truncate/bloqueio, cópia com ids e FK adiada, reseed, SEQUENCE (e o mesmo cálculo do `docs/carga-ciclo-codigo.sql`), validação que acusa conteúdo diferente, relatório texto/JSON sem valores, as opções da linha de comando, (etapa 10b) o JSON das assinaturas copiado como está e as linhas órfãs (cascata, anulação, FK da própria tabela, CHECK que impede anular, recusa sem `--skip-orphans`, relatório por FK, validação contra a origem filtrada) |
| SqlServer.Tests | SQL Server REAL (etapa 10a; só com `BI_SQLSERVER_TEST_CONNECTION` — senão ignorados): migrations e banco = modelo, collation (LIKE e `==` sem caixa/acento), índices únicos filtrados com exclusão lógica, um ciclo ativo por ativo, SEQUENCE e o script de carga, gravações condicionais com a segunda transação esperando a trava, reserva de entregas por despachantes concorrentes, dashboard (GroupBy/Distinct/`Contains`), matriz de permissões (LEFT JOIN), transações da integração (item desfeito, reenvio — o item passa para a importação atual —, escopo por projeto), reserva com `updated_at`, recuperação das presas em IN_FLIGHT e reprocessar com as tentativas zeradas (etapa 10b) e a ferramenta de carga gravando num banco dedicado |
