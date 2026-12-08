# Mapa Node → .NET

Gerado na **B15 parte 2** (ADR-043), quando o sistema deixou de depender do backend Node (`backend/`, Express + Knex + MySQL). A
especificação `Avaliacao/BI-epicos-historias-consolidado.md` (que não é editada) cita arquivos do Node nas tabelas "O que já existe no código e
o que é novo" e nas "Referência técnica (não copiar)": este mapa diz onde cada um está no .NET, para quem ler a especificação depois que a pasta
`backend/` for apagada. Os 45 caminhos `backend/...` citados no documento estão todos abaixo.

Projetos (em `backend-dotnet/src/`): **Api** = `Techub.BaseInstalada.Api`, **Application** = `Techub.BaseInstalada.Application`, **Domain** =
`Techub.BaseInstalada.Domain`, **Data** = `Techub.BaseInstalada.Data`, **Worker** = `Techub.BaseInstalada.Worker`, **Core.*** = `Shared/Techub.Core.*`.
Rotas por módulo: [portabilidade.md](portabilidade.md) (inventário histórico dos 209 endpoints) e o README ("Rotas das histórias").

## 1. Arquivos citados na especificação

### Rotas, controllers e middlewares

| Node | .NET (projeto / pasta / classe) | Observação |
|---|---|---|
| `backend/src/index.ts` | Api / `Program.cs` + `Hosting/ApiHostingExtensions.cs` (`AddBaseInstaladaApi`, `ConfigureBaseInstaladaHost`) | Subida, CORS, limites, pipeline (`UseTechubApi`, autenticação, autorização) |
| `backend/src/api/routes/index.ts` | Api / `Controllers/*Controller.cs` (rotas por atributo `[Route]`/`[Http*]`) | Uma classe por módulo; rotas novas das histórias no README |
| `backend/src/api/controllers/AuthController.ts` | Api / `Controllers/AuthController.cs` (login, refresh, logout, `/auth/me`, contexto) e `Controllers/AccountController.cs` (conta pública) | Contexto da sessão no servidor desde o B04 (`PUT /api/auth/context`) |
| `backend/src/api/controllers/BuController.ts` | Api / `Controllers/BusinessUnitsController.cs` (rotas legadas) e `Controllers/EmpresasController.cs` (Empresa, B01) | Application / `UnidadesNegocio/BusinessUnitService.cs`, `Empresas/EmpresaService.cs` |
| `backend/src/api/controllers/LookupController.ts` | Api / `Controllers/LookupsController.cs` | Modelos em Application / `Lookups/LookupModels.cs` |
| `backend/src/api/middlewares/authMiddleware.ts` | Api / `Security/NodeJwtAuthenticationHandler.cs` (token) + Application / `Acesso/SessionContextService.cs` (sessão e contexto conferidos a cada requisição, B04) | O cabeçalho `x-business-unit-id` deixou de ser lido (CTX-02) |
| `backend/src/api/middlewares/operationalAccessMiddleware.ts` | Core.Api / `Authorization/PermissionAuthorization.cs` (`[RequirePermission]`) + Application / `Acesso/PermissionService.cs` e `Acesso/OperationalScopeService.cs` | Negação registrada na trilha; isolamento por empresa em Api / `Security/IsolamentoEmpresaFilter.cs` |

### Services

| Node | .NET (projeto / pasta / classe) | Observação |
|---|---|---|
| `backend/src/services/` (pasta) | Application / `<Módulo>/` (uma pasta por módulo: services, modelos, portas) + Data / `Repositories/` | Padrão em [arquitetura.md](arquitetura.md) |
| `backend/src/services/AtivosService.ts` | Application / `Ativos/AtivoService.cs` (+ `AtivoExportService.cs`, `Importacao/`) | Ativo só Ativo/Baixado e "Reverter baixa" (B10) |
| `backend/src/services/BaseInstaladaService.ts` | Application / `Ciclos/CicloService.cs` e parciais (`.Transicao`, `.Encerramento`, `.Movimentacoes`, `.Correcao`), `Ciclos/CicloQueryService.cs`, `Ciclos/CicloLoteService.cs`, `Ciclos/CicloExportService.cs` | Versão e estado operacional (B10), movimentações (B12) |
| `backend/src/services/CadastrosAuxService.ts` | Application / `Cadastros/CadastrosAuxService.cs` (+ `CatalogoReplicaService.cs`, `CatalogoConversaoService.cs`) | Catálogo de equipamentos por empresa (B05) |
| `backend/src/services/CicloStateMachine.ts` | Domain / `Ciclos/CicloStateMachine.cs` | Tabela de transições do OE desde o B11 (com modos das operações do B12) |
| `backend/src/services/ClientesService.ts` | Application / `Clientes/ClienteService.cs` (+ `ClienteExportService.cs`) | Cliente (loja) desde o B06; vínculos em `VinculosClientes/` (B07) |
| `backend/src/services/ContratosService.ts` | Application / `Contratos/ContratoService.cs` (+ `ContratoValidators.cs`) | Contrato pai do Aditivo (B11) |
| `backend/src/services/DomainEventCatalog.ts` | Application / `Eventos/DomainEventCatalog.cs` + `Eventos/DomainEventCatalog.json` (embutido) | O JSON é a fonte desde o B07 (59 tipos) |
| `backend/src/services/DossieService.ts` | Application / `Dossie/DossieService.cs` | Api / `Controllers/DossieController.cs` |
| `backend/src/services/EntitySnapshotService.ts` | Application / `Eventos/IEntitySnapshotService.cs` (porta) + Data / `Eventos/EntitySnapshotService.cs` | Retratos das entidades nos eventos |
| `backend/src/services/FiliaisService.ts` | Application / `Filiais/FilialService.cs` (+ `FilialConversaoService.cs`) | Modelo do Novo OE (B02) |
| `backend/src/services/IntegracaoEscopoService.ts` | Application / `Integracoes/IntegracaoEscopoService.cs` (+ `IntegracaoQueryService.cs`) | Loja no escopo contratado (B08) |
| `backend/src/services/LocalidadesService.ts` | Application / `Localidades/LocalidadeService.cs` (leitura) e `Clientes/LocalidadeConversaoService.cs` | Localidades convertidas em Clientes na CLI-07 (B08); rotas retiradas (`Hosting/LocalidadesRetiradas.cs`) |
| `backend/src/services/OperationalQueryScopes.ts` | Application / `Acesso/AccessModels.cs` (`OperationalScopeExtensions`: lista vazia, filtro por Projetos permitidos, 403) usado pelos repositórios | Abrangência explícita (AJ-USR-02) |
| `backend/src/services/OperationalScopeService.ts` | Application / `Acesso/OperationalScopeService.cs` | Escopo pelo contexto da sessão (B04) |
| `backend/src/services/OperationalValidationService.ts` | Validações de vínculo nas próprias services — ex.: `CicloService.ValidateEntitiesAsync`/`ConferirVinculoAsync`, `ContratoValidators` — e o isolamento por empresa (Application / `Acesso/IsolamentoEmpresa.cs`, Core.Data / `BusinessUnitScopeInterceptor`) | Não há uma classe única equivalente |
| `backend/src/services/ProjetosService.ts` | Application / `Projetos/ProjetoService.cs` (+ `ProjetoConversaoService.cs`, `ProjetoExportService.cs`) | Projeto do Novo OE (B03) |
| `backend/src/services/UserService.ts` | Application / `Usuarios/UsuarioService.cs`, `Usuarios/UserAccessAdminService.cs`, `Usuarios/AdminGlobalService.cs`, `Acesso/UserContextService.cs` | Administrador global (B01) |
| `backend/src/services/WebhookRetryService.ts` | Application / `Webhooks/WebhookRules.cs` (atrasos e tentativas) + `Webhooks/WebhookDispatcher.cs` | O despachante roda no Worker (`WebhookDispatcherWorker`) |
| `backend/src/services/WebhookSignatureService.ts` | Application / `Webhooks/WebhookRules.cs` (HMAC `sha256=`) + `Webhooks/WebhookHttpClient.cs` | Segredos AES-256-GCM no mesmo formato do Node |

### Utilitários, tipos e testes

| Node | .NET | Observação |
|---|---|---|
| `backend/src/utils/domainEventDiff.ts` | Application / `Eventos/DomainEventService.cs` (diferença anterior/novo do evento) | |
| `backend/src/types/CicloStatus.ts` | Domain / `Ciclos/BaseInstaladaCiclo.Rules.cs` (`CicloStatus`) e `Ciclos/CicloStateMachine.cs` | No front: `frontend/src/utils/statusRegistry.ts` e `cicloStatusHelpers.ts` |
| `backend/src/tests/ciclo-state-machine.test.ts` | `tests/Techub.BaseInstalada.Domain.Tests/CicloStateMachineTests.cs` + `tests/Techub.BaseInstalada.Api.Tests/MaquinaEstadosB11ApiTests.cs`, `CiclosTransicaoApiTests.cs` | |

### Migrations e seeds do Knex

O banco nasce das migrations do EF (`Data/Migrations/`). As duas primeiras — `20261126182703_InitialCreate` e
`20261129195149_AddCicloCodigoSequence` — são **a base**: o mesmo esquema que as migrations do Knex tinham produzido no MySQL de 27/11 (conferido
com o `generated/mssql.sql` do Node, 0 diferenças — [migration-vs-mssql.md](migration-vs-mssql.md)). Desde o B01 o esquema evolui pelas migrations
`B01_…` a `B15_…` do .NET.

| Node | .NET | Observação |
|---|---|---|
| `backend/src/database/migrations/20260525123900_create_initial_schema.ts` | `InitialCreate` (base) | |
| `backend/src/database/migrations/20260528170000_create_operational_foundation.ts` | `InitialCreate` (base: `user_project_access`, escopo por Projeto) e depois `B03_Projetos`, `B04_ContextoSessao` | |
| `backend/src/database/migrations/20260604000000_create_localidades.ts` | `InitialCreate` (base) e `B08_ConversaoLocalidades` (conversão em Clientes) | |
| `backend/src/database/migrations/20260605000000_create_domain_events.ts` | `InitialCreate` (base); evento na transação desde `B10_EventosVersaoCodigosAtivo` | |
| `backend/src/database/migrations/20260608100000_create_filiais.ts` | `InitialCreate` (base) e `B02_Filiais` | |
| `backend/src/database/migrations/20260608100001_add_fiscal_fields_to_ciclos.ts` | `InitialCreate` (base) | |
| `backend/src/database/migrations/20260609200000_add_product_identifiers.ts` | `InitialCreate` (base) e `B05_CatalogoEquipamentos` (unicidades do Modelo) | |
| `backend/src/database/migrations/20260609240000_c4_ciclo_state_machine.ts` | `InitialCreate` (base: `ciclo_status_history`) e `B11_MaquinaEstadosConferenciaAditivo`; a regra está em Domain / `Ciclos/CicloStateMachine.cs` | |
| `backend/src/database/migrations/20260615000000_create_integration_tables.ts` | `InitialCreate` (base) | |
| `backend/src/database/migrations/20260616220000_create_webhook_deliveries.ts` | `InitialCreate` (base) | |
| `backend/src/database/seeds/20260616000001_webhook_permissions_seed.ts` | As permissões do MySQL vêm na carga (`tools/Techub.BaseInstalada.DataLoad`); módulos novos entram por migration de dados (catálogo de permissões, B01 em diante) | Não há mais seed separado |
| `backend/src/database/seeds/20260605100000_sample_localidades.ts` | Sem equivalente | Dados de exemplo; as Localidades foram retiradas na CLI-07 |

### Pacote e scripts

| Node | .NET | Observação |
|---|---|---|
| `backend/package.json` | `backend-dotnet/Techub.BaseInstalada.slnx` + `Directory.Packages.props`; scripts da raiz em `package.json` (`dev:all`, `build:dotnet`, `config:migrar`, `config:conferir`) | Equivalência dos scripts npm na seção 3 |
| `backend/scripts/` (pasta) | Seção 2 | |
| `backend/scripts/import_base_instalada.js` | **Aposentado** (CLI-07, B08). A carga atual é `tools/Techub.BaseInstalada.DataLoad` | Tinha **credenciais no código** (ver seção 2) |

## 2. Inventário de `backend/scripts`

"Portado" = há equivalente no .NET/SQL Server hoje. Nenhum script do Node foi copiado; o que foi portado foi reescrito.

| Script do Node | Situação | Equivalente / motivo |
|---|---|---|
| `db-backup.ts` (mysqldump) | **Portado como procedimento** | T-SQL `BACKUP DATABASE … WITH COPY_ONLY, CHECKSUM` em [../../docs/backup-restore.md](../../docs/backup-restore.md) |
| `db-restore.ts` (mysql CLI) | **Portado como procedimento** | `RESTORE VERIFYONLY` / `RESTORE DATABASE … WITH MOVE` no mesmo documento (com a confirmação explícita no lugar do `--confirm CONFIRMAR_RESTORE`) |
| `retention.ts` | **Portado** (script T-SQL) | [retencao.sql](retencao.sql): só conta por padrão (`@Executar = 0`), lotes, sem TRUNCATE; apaga só entregas finais de webhook e `integration_logs` — `domain_events` e `audit_logs` passam a ser só contados (outbox/respostas ao OE e histórico das telas). Procedimento: [../../docs/retencao-dados.md](../../docs/retencao-dados.md) |
| `smoke-homolog.ts` | **Portado** (ferramenta .NET) | `tools/Techub.BaseInstalada.Smoke` (credencial só por variável de ambiente; contexto da sessão do B04); testes em `SmokeApiTests` |
| `db-diagnostico.ts` | Não portado | Ferramenta de MySQL (`information_schema`, `SHOW INDEX`, contagens do esquema antigo). No SQL Server: consultas às DMVs no [../../docs/banco-performance-indexacao.md](../../docs/banco-performance-indexacao.md); a integridade do esquema é conferida pelos testes (`ModelMatchesCatalogTests`, suíte SQL Server) |
| `db-performance-report.ts` | Não portado | Ferramenta de MySQL (`EXPLAIN` do MySQL, índices do Knex). Os índices vêm das migrations do EF; consultas de DMV no documento acima |
| `db-seed-performance.ts` | Não portado | Massa de teste do esquema antigo (localidades, sem lojas/vínculos/versão do ciclo); o banco de dev já tem a carga real (~110 mil ciclos) e a suíte SQL Server cria bancos descartáveis |
| `diagnose-cross-bu.ts` | Não portado | Substituído pelo isolamento por empresa (filtro global de empresa + `IsolamentoEmpresa`, B04/CTX-06, com testes que reprovam o build) e pelas conferências da carga (órfãs por FK) |
| `sanear-cross-bu.ts` | Não portado | Idem; correções de dados agora são conversões com relatório nas migrations das histórias |
| `normalize-legacy-domain-events-for-webhooks.ts` | Não portado | Normalização única dos eventos antigos no MySQL, antes da carga; o despachante .NET trata o evento sem empresa como IGNORED (1823 no dev, ADR-042) |
| `validate-webhook.ts` | Não portado | Validação manual de desenvolvimento; coberta por `WebhooksApiTests`, `Worker.Tests` (`WebhookDispatcherTests`) e a suíte SQL Server (reserva entre instâncias) |
| `webhook-e2e-test.ts` | Não portado | Idem (receptor HTTP de mentira + ciclo do despachante já testados com dublês) |
| `cleanup-test-data.ts` | Não portado | Apagava dados operacionais do MySQL; no SQL Server o banco de dev se recria pelas migrations + carga e os testes usam bancos próprios |
| `import_base_instalada.js` | Não portado (**aposentado na CLI-07, B08**) | Carga da planilha no MySQL; a conversão das Localidades e a carga (`DataLoad`) substituem. **Credenciais no código** |
| `cleanup_and_localidades.js` | Não portado (**aposentado na CLI-07, B08**) | Limpeza de BUs e criação de localidades a partir da planilha. **Credenciais no código** |
| `inspect_excel.js` | Não portado | Inspeção da planilha usada pelo script acima (aposentado) |
| `populate_catalog.js` | Não portado | Preparação única do catálogo no MySQL (já carregado no SQL Server; conversão da CAT-05 no B05). **Credenciais no código** |
| `populate_fiscal_data.js` | Não portado | Dados fiscais **fictícios** para demonstração. **Credenciais no código** |
| `populate_audit_logs.js` | Não portado | Trilha montada a partir do histórico de status, para a demonstração da timeline. **Credenciais no código** |
| `seed_demo.js` | Não portado | Seed de demonstração sem uso (apagava os dados operacionais das 3 BUs). **Credenciais no código** |
| `add_user_to_new_bus.js` | Não portado | Ajuste único de vínculos de usuário no MySQL; hoje pela tela de usuários (vínculo e abrangência) ou pelo `conceder-admin-global.sql`. **Credenciais no código** |
| `cleanup_almaq_acessorios.js` | Não portado | Limpeza única de ativos `#AUTO_` de uma empresa no MySQL (dado já tratado antes da carga). **Credenciais no código** |

**Credenciais no código:** os 8 scripts `.js` marcados acima (`add_user_to_new_bus`, `cleanup_almaq_acessorios`, `cleanup_and_localidades`,
`import_base_instalada`, `populate_audit_logs`, `populate_catalog`, `populate_fiscal_data`, `seed_demo`) têm host e senha do MySQL escritos no
código (ajuste 17 do Mapa de cobertura). Nada disso foi copiado. **Troque a senha desse usuário do MySQL** e apague a pasta `backend/` (com as
cópias de segurança guardadas em lugar protegido, já que elas também contêm a senha).

## 3. Scripts npm do `backend/package.json`

| npm (Node) | .NET |
|---|---|
| `dev`, `build`, `start` | `npm run dev:all` / `dev:backend` / `dev:worker` na raiz; `dotnet build`, `dotnet run --project src/Techub.BaseInstalada.Api` |
| `db:migrate`, `db:rollback`, `db:status` | `dotnet ef database update [migration] --project src/Techub.BaseInstalada.Data --startup-project src/Techub.BaseInstalada.Data`; `dotnet ef migrations list` |
| `db:seed`, `db:seed:dev` | Migrations de dados (catálogo de permissões, conversões) e a carga `DataLoad` |
| `db:schema:snapshot`, `db:schema:check`, `db:schema:ddl`, `db:schema:create`, `db:migrate:snapshot` | `Data.Tests` (`ModelMatchesCatalogTests` + `Schema/dotnet-evolucoes.json`), `dotnet ef migrations has-pending-model-changes`, `dotnet ef migrations script` |
| `test`, `test:unit`, `test:integration` | `dotnet test` (suíte SQL Server real com `BI_SQLSERVER_TEST_CONNECTION`) |
| `bu:diagnostico`, `bu:sanear`, `db:diagnostico`, `db:performance-report`, `db:seed-performance`, `retention:*`, `db:backup`, `db:restore`, `smoke:homolog` | Seção 2 |
