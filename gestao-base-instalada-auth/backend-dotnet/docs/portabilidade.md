# Portabilidade do backend Node para .NET 10 (EF Core + SQL Server)

> **Documento histórico (B15 parte 2, 07/12/2026 — ADR-043):** o backend Node foi desligado e a pasta `backend/` deixa de existir; os caminhos e
> números de linha abaixo são do código de 26/11. Onde ficou cada arquivo: [mapa-node-dotnet.md](mapa-node-dotnet.md).

Levantamento feito em 2026-11-26, apenas lendo o backend Node em `gestao-base-instalada-auth/backend/src`
(Express + Knex + mysql2). Nenhum banco foi consultado e nada foi executado. Todas as rotas, arquivos e
linhas citados abaixo existem no código-fonte nessa data. Se o backend Node mudar, os números de linha podem
deixar de bater.

Fase 1 (já portada para .NET): Health, Auth (login, refresh, me, BU ativa) e Clientes (as 12 rotas
`/api/v1/clientes...` do primeiro levantamento).

Fase 2 (etapas 1 e 2 do plano, 2026-11-26): autenticação restante (`POST /api/auth/logout`, `PUT /api/auth/me/password`,
`POST /api/auth/login/change-password`; refresh token em SHA-256; `passwordPolicy` no `/auth/me`) e Clientes completo
(`GET /api/v1/clientes/export`, `GET /api/v1/clientes/:id/alteracoes`, `GET /api/v1/lookups/clientes`). As peças
genéricas de exportação e de histórico ficaram prontas para os outros módulos (ver `arquitetura.md`).

Fase 3 (etapa 3 do plano, 2026-11-27): pré-requisitos transversais generalizados (trilha `AuditService`, eventos
`DomainEventService` + catálogo do Node com modo estrito, retratos `IEntitySnapshotService`, regras de escopo por projeto)
e os módulos Cadastros auxiliares (24 rotas), Projetos (7) e Contratos (6), com `/projetos/export`, `/contratos/export`,
`/{projetos,contratos,cadastros/modelos-ativo}/:id/alteracoes` e os lookups de projetos, contratos, modelos de ativo,
fabricantes, tecnologias e tipos de ativo (48 rotas novas).

Fase 4 (etapa 4 do plano, 2026-11-27/29): Localidades (6 rotas), Filiais (6) e Ativos (6), com `/ativos/export`,
`/ativos/importar/previa` e `/ativos/importar` (planilha .xlsx/.csv), `/{ativos,localidades,filiais}/:id/alteracoes` e os
lookups de ativos, localidades e filiais (27 rotas novas). Ficam prontos para a etapa 5: as validações que o ciclo usa
(`LocalidadeService.ValidateForCicloAsync`, `FilialService.ValidateForCicloAsync`, `AtivoService.ValidateForCicloAsync`) e os
retratos `AtivoAsync`/`CicloAsync` do `IEntitySnapshotService` (tinyint 0/1 e DECIMAL como texto, ADR-014).

Etapa 5 (2026-11-29, em blocos): **bloco 1 (leitura)** — listagem de ciclos, ciclos por ativo, projetos com equipamentos, visão
do projeto, detalhe (com `historico` e `version`), histórico paginado, timeline, `/:id/alteracoes` e o lookup de ciclos
substituíveis (`CicloQueryService` + `CicloRepository` + `CicloTimeline`; DECIMAL como texto pelo `DecimalTextJsonConverter`).
**Bloco 2 (inclusão e alteração)** — `CicloService.CreateAsync`/`UpdateAsync`: código `BI-AAAA-NNNNNN` pela SEQUENCE
`dbo.seq_base_instalada_ciclo_codigo` (migration `AddCicloCodigoSequence`, inicialização na carga por
`docs/carga-ciclo-codigo.sql` — ADR-019), um ciclo ATIVO por ativo (conferência na transação + índice único filtrado),
validações de cliente/projeto/contrato/vínculos/localidade/filial/ativo/ciclo substituto, troca técnica, dados fiscais (chave de
44 dígitos, XML da NF-e pelo `NfeXmlKeys`), concorrência otimista, trilha e os eventos `ciclo.*` do Node.
**Bloco 3 (encerramento)** — `CicloService.EncerrarAsync`/`CancelarAsync` e `CicloLoteService` (prévia classificada e execução um
por um pelo encerramento individual, até 200 ciclos, erros por campo; falha técnica de um ciclo = "Falha ao encerrar.").
**Bloco 4 (transições)** — `CicloStateMachine` (Domain, puro) + `CicloService.TransicionarAsync`/`ProximasTransicoesAsync`/
`StatusHistoryAsync`: mapa de transições, retrocesso, campos obrigatórios, troca técnica, motivos; ciclo + `ciclo_status_history`
numa gravação; trilha `transicao_status_ciclo`/`tentativa_transicao_invalida` e evento `ciclo.status_alterado`.

Etapa 6 (2026-11-30): **parte A** — o .NET acompanhou as 10 correções que o Node fez em 29/11 (`fase5-correcoes.test.ts`):
`COUNT(DISTINCT c.id)` em projetos-ativos e datas "AAAA-MM-DD" na timeline (o .NET já fazia), listagem `GET /base-instalada`
com `nf_saida`, parcelas, valor da amortização, fabricante e modelo (e os filtros fiscais `nf_saida`, `nf_saida_serie`,
`filial_id`, `chave_acesso`), "hoje"/"agora" no horário de São Paulo (relógio `SystemClock` sobre `TimeProvider` no fuso
`America/Sao_Paulo`), motivo de falha do lote, máscara de dados sensíveis só em texto numérico (e CPF/CNPJ/telefone embutidos em
texto livre), `monitoramento` comparado como booleano nos eventos, `motivo_encerramento` gravado no ciclo (até 500) e troca só da
localidade validada. **Parte B** — 18 rotas do painel e das preferências do usuário: preferências de tabela e filtros salvos (6),
preferências de interface e foto do perfil (4), favoritos (3), Início, dashboard da Base Instalada e os lookups estáticos
`areas`/`cargos`/`departamentos` (ADR-020).

Etapa 7 (2026-11-30): **parte A** — o .NET acompanhou as correções que o Node fez em 30/11 (`etapa6-correcoes.test.ts`): motivo do
encerramento em lote acima de 500 = 400 no campo `motivoEncerramento` antes de tentar os ciclos, motivo aparado também na trilha e no
evento `ciclo.encerrado`, pendências da Início com os ciclos sem projeto no acesso restrito, validação dos favoritos (tipo, tamanhos,
`sortOrder` inteiro: 400 no campo) e — já iguais no .NET — o dia do cancelamento e o ano do código do ciclo em São Paulo. **Parte B** — 12
rotas: anexos do ciclo (4: upload multipart para a pasta `UPLOAD_DIR`, a mesma do Node, listagem, download e remoção), DANFE/NF-e (3:
`base-instalada/:id/danfe`, `danfe/parse`, `danfe/preview`, com leitor de XML protegido contra XXE e PDF gerado sem biblioteca externa),
dossiê do ativo e do contrato (2) e consulta dos eventos de domínio (3) (ADR-021).

Etapa 8a (2026-11-30): **administração de acesso** — 20 rotas: usuários (7: listagem, cadastro direto com senha provisória, detalhe,
perfil, situação, vínculo com BU e exclusão), acesso por BU e por projeto (3: `GET`/`PUT /api/v1/admin/users/:userId/access` e
`/api/v1/admin/projects-by-bu/:buId`), perfis e permissões (6), Business Units (2), consulta da trilha (`GET /api/audit-logs`) e a rota pública
`GET /api/auth/business-units`. Autorização legada `authorizePermission` (`PermissionScope.Administrative`) com **uma correção de
segurança**: vínculo, BU, perfil e permissão excluídos logicamente não autorizam mais (no Node, o administrador removido continuava
administrando). Trilha gravada direto em `audit_logs` onde o Node grava direto (sem máscara, sem BU), defeitos funcionais do Node
reproduzidos (ADR-022; lista na seção 6, itens 42 a 61).

Etapa 8b (2026-11-30): **parte A** — o .NET acompanhou as correções que o Node fez em 30/11 nos defeitos da etapa 7 (`etapa7-correcoes.test.ts`):
anexos conferem o ciclo da rota (inexistente/outra BU = 404, acesso restrito a projeto não liberado = 403, download/remoção só do anexo daquele
ciclo), erros do upload em 400 no campo `file`, nome em UTF-8, arquivo órfão apagado quando o registro falha, `Content-Disposition` com reserva
ASCII + `filename*`; eventos por entidade com o escopo por projeto e id não inteiro = lista vazia; dossiê com os ciclos sem projeto no acesso
restrito; DANFE com o último quadro dos totais dentro da folha; e o tratador global de erro (500 genérico) conferido. **Parte B** — 20 rotas: Auth
pública (4: cadastro, recuperação e redefinição de senha, check-ad), aprovações de cadastro (8: 3 pelo link do e-mail, públicas, e 5 administrativas)
e configurações (8: SMTP, segurança e LDAP), com e-mail (MailKit) e AD (Novell) atrás de portas e dublês nos testes. **Duas correções de segurança
no .NET** (ADR-023): o cadastro não devolve mais o token de aprovação (no Node, quem se cadastrava recebia o token e podia se aprovar com o perfil
que quisesse pela rota pública) e os e-mails escapam o HTML do que o usuário digita; e o certificado do SMTP passa a ser validado (desligável).
Defeitos funcionais do Node reproduzidos: itens 62 a 80 da seção 6.

Etapa 9a (2026-11-30): **parte A** — o .NET acompanhou as correções que o Node fez em 30/11 nos defeitos da etapa 8a (`etapa8a-correcoes.test.ts`,
regras puras em `UserAdminRules.ts`): PATCH de usuário só com os campos enviados (AD grava departamento e cargo), `accessMode` validado, cadastro numa
transação com os vínculos e o acesso por projeto, conflitos com registro excluído (409 no campo), ids estritos, matriz e paginação com padrão/teto e ordem
estável, proteção do `master` e da própria conta, login `master` imutável, trilha com a máscara do `AuditService.logWith`, senha do cadastro pela política
da troca, situação/tipo normalizados, vínculo conferido, exclusão com o acesso por projeto, rota pública de BUs só com id e nome, 404 NOT_FOUND nos perfis
e a aprovação completa validada antes de ativar (itens 42 a 61, menos o 50). **Parte B** — login de conta AD (bind, pesquisa, situação da conta e
sincronização do cadastro, sobre o `LdapDirectoryService`) e o limite de requisições do `httpSecurity.ts` (versão de 30/11 com as rotas públicas de
autenticação e o `TRUST_PROXY`). **Parte C** — as 6 rotas da integração de escopo contratado (recebimento com idempotência, ativos planejados e ciclos
PENDENTES, consultas, diagnóstico e reparo) (ADR-024). Defeitos do Node achados: itens 81 a 92 da seção 6.

Etapa 9b (2026-11-30): **parte A** — o .NET acompanhou as correções que o Node fez em 30/11 nos defeitos da etapa 8b (`etapa8b-correcoes.test.ts` e
`etapa8b-ajustes.test.ts`): **tokens de redefinição e de aprovação gravados em SHA-256** com a busca compatível (o texto antigo em UUID ainda vale — os dois
backends reconhecem os tokens um do outro), e-mails escapados com links só do `FRONTEND_URL` e a validade real no texto, redefinição com a política de senha e
uso único atômico, check-ad só com os campos do formulário, recuperação sem revelar conta AD, aprovações numa transação (sem autor no link, vínculo ativo,
token/solicitação/situação gastos de forma atômica, aviso de rejeição), testes de SMTP/LDAP com a senha gravada, trilha das configurações de segurança,
booleanos do LDAP, `LDAP_AUTH_*` do ambiente, `email_logs` nos tamanhos das colunas, nome do anexo em `filename*` e o motivo da rejeição pela gaveta (itens 62
a 80, menos o 77). **Parte B** — as 12 rotas de webhooks (assinaturas, entregas, saúde e catálogo) e o **despachante no Worker** (Outbox `domain_events` →
`webhook_deliveries`, reserva atômica, HMAC, AES-256-GCM no formato do Node, tentativas e proteção contra SSRF em cada conexão) (ADR-025). **209 de 209
endpoints portados.** Defeitos do Node achados: itens 93 a 106 da seção 6.

Etapa 10a (2026-11-30): **parte A** — o .NET acompanhou as correções que o Node fez em 30/11 nos defeitos da etapa 9a (`etapa9a-correcoes.test.ts`, itens 81 a
92 da seção 6, menos o 85, só relatado): trilha e eventos do item da integração pela transação do item, reenvio do lote sem duplicar, status real no
`integration_logs`, `result_json` com os identificadores sem máscara (e a recuperação no reenvio), paginação com padrão/teto, excedente e reparo com trilha/eventos,
reparo só com o modelo da BU, escopo por projeto nas consultas (e no reparo), login AD sincronizando a conta do login (409 `AD_ACCOUNT_AMBIGUOUS`) e o limite
geral por rota normalizada. **Parte B** — a ferramenta de carga MySQL → SQL Server (`tools/Techub.BaseInstalada.DataLoad`: `--dry-run`/`--execute`, ordem
pelas FKs do modelo, ids preservados, conversões, reseed, SEQUENCE, validação e relatório). **Parte C** — a suíte em SQL Server real
(`tests/Techub.BaseInstalada.SqlServer.Tests`, só com `BI_SQLSERVER_TEST_CONNECTION`) (ADR-026). Defeito novo do Node achado: item 107 da seção 6.

Etapa 10b (2026-11-30, último alinhamento de código): o .NET acompanhou as correções que o Node fez em 30/11 nos defeitos da etapa 9b
(`etapa9b-correcoes.test.ts`, `webhook-json-gravacao.test.ts`): itens 93 a 106 (webhooks — mesma política de destino, sem seguir redirecionamento, mesma
reserva atômica, recuperação das presas em IN_FLIGHT, 2xx = entregue, filtro "null", faixas das variáveis, segredo ilegível, assinatura inativa, reprocessar
zerando as tentativas, `targetUrl`/`name` no campo, `INTERNAL_ERROR`), os itens 70, 71, 72, 75 e 80 (cadastro público com a trilha na transação, aprovação
que recusa perfil/BU excluídos, leitura da senha forte, URL LDAP inválida), o JSON das assinaturas gravado uma vez e lido de forma tolerante, e o item 107
(ADR-027). Achados novos: itens 108 a 110 da seção 6.

> **Atualização (2026-11-26, depois do primeiro levantamento):** o backend Node ganhou 18 registros de rota, 4
> controllers e 6 services. Eles estão na seção [1.1](#11-rotas-novas-no-node-depois-do-primeiro-levantamento), todos
> pendentes. Os números abaixo já os incluem; as tabelas por módulo da seção 2 são as do primeiro levantamento.
>
> **Atualização (27/11):** a rota genérica de histórico foi renomeada de `/:id/historico` para `/:id/alteracoes`; com isso
> `GET /v1/base-instalada/:id/alteracoes` deixou de colidir com `GET /v1/base-instalada/:id/historico` (getHistorico) e o
> total de endpoints distintos passou de 208 para **209**.

---

## 1. Resumo

| Item | Primeiro levantamento | Atual |
|---|---|---|
| Controllers (`backend/src/api/controllers/*.ts`) | 29 | 33 (+ Export, CicloLote, ImportAtivos, History) |
| Services (`backend/src/services/*.ts`) | 39 | 45 |
| Registros `router.<método>(` em `api/routes/index.ts` | 182 | 200 (um deles é um laço que gera 8 rotas) |
| Rotas registradas em `api/routes/index.ts` | 182 | 207 |
| Rotas definidas direto em `app.ts` (`GET /api/health`, `GET /api/v1/health`) | 2 | 2 |
| **Total de endpoints distintos (método + rota)** | **184** | **209** (as 8 rotas do laço de histórico são `/:id/alteracoes`) |
| Portados (fases 1 a 9b) | — | **209** (etapa 9b: 12 = as rotas de webhooks; etapa 9a: 6 = as rotas da integração de escopo contratado; etapa 8b: 20 = 4 da Auth pública + 8 de aprovações + 8 de configurações; etapa 8a: 20 = 7 de usuários + 3 de acesso por BU/projeto + 6 de perfis e permissões + 2 de Business Units + `audit-logs` + `auth/business-units` pública; fases 1–3: 74 = 2 de Health + 9 de Auth + 15 de Clientes + 24 de Cadastros + 7 de Projetos + 6 de Contratos + 2 exports + 3 alteracoes + 6 lookups; fase 4: 27 = 6 de Localidades + 6 de Filiais + 6 de Ativos + export e 2 de importação de ativos + 3 alteracoes + 3 lookups; etapa 5, bloco 1 — leitura: 9 = 7 de Base Instalada + `base-instalada/:id/alteracoes` + `lookups/ciclos-substituiveis`; bloco 2 — inclusão e alteração: 3 = POST, PUT e PATCH; bloco 3 — encerrar, cancelar e as 2 rotas do lote: 4; bloco 4 — transições: 3; bloco 5 — `/base-instalada/export`: 1; etapa 6 — painel e preferências do usuário: 18 = 6 de preferências de tabela e filtros salvos + 4 de perfil (preferências e foto) + 3 de favoritos + Início + dashboard + 3 lookups estáticos; etapa 7: 12 = 4 de anexos do ciclo + 3 de DANFE/NF-e + 2 de dossiê + 3 de eventos de domínio) |
| Pendentes | — | **0** |

Os endpoints portados acompanharam as mudanças que o Node fez neles depois do primeiro levantamento: o login responde
`409 PASSWORD_CHANGE_REQUIRED` para senha provisória, o `/auth/me` traz `isLocalAccount`, `mustChangePassword` e (fase 2)
`passwordPolicy` (`null` para conta de rede), `GET/PUT/PATCH /api/v1/clientes/:id` trazem a concorrência otimista
(`version` no detalhe e 409 `CONCURRENCY_CONFLICT`) e o refresh token passou a ser guardado como `sha256:<hex>` do token
inteiro (fase 2; registros antigos em bcrypt não casam e foram apagados pela migration de dados 20261127150000).

### 1.1 Rotas novas no Node (depois do primeiro levantamento)

Fonte: `backend/src/api/routes/index.ts`. **Portadas na fase 2**: as duas trocas de senha, `/clientes/export` e
`/clientes/:id/alteracoes`. **Na fase 3**: `/projetos/export`, `/contratos/export` e `/{projetos,contratos,cadastros/modelos-ativo}/:id/alteracoes`.
**Na fase 4**: `/ativos/export`, `/ativos/importar/previa`, `/ativos/importar` e `/{ativos,localidades,filiais}/:id/alteracoes`
(marcadas abaixo). **Na etapa 5**: `/base-instalada/export`, `/base-instalada/encerrar-lote/previa`, `/base-instalada/encerrar-lote` e
`/base-instalada/:id/alteracoes`. **Na etapa 6**: as 6 de preferências de tabela e filtros salvos. Todas as rotas desta seção
estão portadas.

| Método | Rota completa | Controller.método | Autorização | Observação |
|---|---|---|---|---|
| PUT | `/api/auth/me/password` | `AuthController.changeOwnPassword` | auth | **Portado (fase 2).** Troca voluntária; revoga as sessões (PasswordChangeService) |
| POST | `/api/auth/login/change-password` | `AuthController.completeRequiredPasswordChange` | pública | **Portado (fase 2).** Troca obrigatória da senha provisória; abre a sessão |
| GET | `/api/auth/me/table-preferences` | `ProfileController.getTablePreferences` | auth | **Portado (etapa 6).** Tabela `user_table_preferences` (`ListPreferencesService`) |
| PUT | `/api/auth/me/table-preferences/:tableKey` | `ProfileController.saveTablePreference` | auth | **Portado (etapa 6).** Inclui ou substitui (colunas sem repetição, até 50; densidade) |
| GET | `/api/auth/me/saved-filters` | `ProfileController.listSavedFilters` | auth | **Portado (etapa 6).** Tabela `user_saved_filters`; `?screen=` opcional |
| POST | `/api/auth/me/saved-filters` | `ProfileController.createSavedFilter` | auth | **Portado (etapa 6).** Nome único por tela (`name_key`), um padrão por tela, 20 por tela e 200 por conta |
| PUT | `/api/auth/me/saved-filters/:id` | `ProfileController.updateSavedFilter` | auth | **Portado (etapa 6).** |
| DELETE | `/api/auth/me/saved-filters/:id` | `ProfileController.deleteSavedFilter` | auth | **Portado (etapa 6).** |
| GET | `/api/v1/ativos/export` | `ExportController.ativos` | auth + BU ativa + ativos:read | **Portado (fase 4)** com as peças genéricas ("Cadastrado em" no horário de São Paulo) |
| GET | `/api/v1/clientes/export` | `ExportController.clientes` | auth + BU ativa + clientes:read | **Portado (fase 2)** com o `SpreadsheetExporter` genérico (Core) e ClosedXML |
| GET | `/api/v1/contratos/export` | `ExportController.contratos` | auth + BU ativa + contratos:read | **Portado (fase 3)** com as peças genéricas |
| GET | `/api/v1/projetos/export` | `ExportController.projetos` | auth + BU ativa + projetos:read | **Portado (fase 3)** com as peças genéricas |
| GET | `/api/v1/base-instalada/export` | `ExportController.ciclos` | auth + BU ativa + base_instalada:read | **Portado (etapa 5)** com as peças genéricas (as 5 colunas que o Node deixava vazias saem preenchidas nos dois desde 29/11) |
| POST | `/api/v1/ativos/importar/previa` | `ImportAtivosController.previa` | auth + BU ativa + ativos:create | **Portado (fase 4).** multipart (campo `file`, .xlsx com ClosedXML ou .csv, até 5 MB/5.000 linhas); prévia sem gravar |
| POST | `/api/v1/ativos/importar` | `ImportAtivosController.importar` | auth + BU ativa + ativos:create + ativos:update | **Portado (fase 4).** multipart; grava as válidas pelo `AtivoService`; duas `[RequirePermission]` na ordem do Node |
| POST | `/api/v1/base-instalada/encerrar-lote/previa` | `CicloLoteController.previa` | auth + BU ativa + base_instalada:update | **Portado (etapa 5).** Prévia do impacto (registrada antes de `/:id`) |
| POST | `/api/v1/base-instalada/encerrar-lote` | `CicloLoteController.executar` | auth + BU ativa + base_instalada:update | **Portado (etapa 5).** Encerramento em lote (um por um pelo encerramento individual) |
| GET | `/api/v1/ativos/:id/alteracoes` | `historyHandler('ativos')` (HistoryService) | auth + BU ativa + ativos:read | **Portado (fase 4)** com o `ChangeHistoryService` genérico |
| GET | `/api/v1/clientes/:id/alteracoes` | `historyHandler('clientes')` | auth + BU ativa + clientes:read | **Portado (fase 2)** com o `ChangeHistoryService` genérico |
| GET | `/api/v1/contratos/:id/alteracoes` | `historyHandler('contratos')` | auth + BU ativa + contratos:read | **Portado (fase 3)** com as peças genéricas |
| GET | `/api/v1/projetos/:id/alteracoes` | `historyHandler('projetos')` | auth + BU ativa + projetos:read | **Portado (fase 3)** com as peças genéricas |
| GET | `/api/v1/localidades/:id/alteracoes` | `historyHandler('localidades')` | auth + BU ativa + localidades:read | **Portado (fase 4)** |
| GET | `/api/v1/filiais/:id/alteracoes` | `historyHandler('filiais')` | auth + BU ativa + filiais:read | **Portado (fase 4)** |
| GET | `/api/v1/cadastros/modelos-ativo/:id/alteracoes` | `historyHandler('cadastros/modelos-ativo')` | auth + BU ativa + modelos_ativo:read | **Portado (fase 3)** com as peças genéricas |
| GET | `/api/v1/base-instalada/:id/alteracoes` | `historyHandler('base-instalada')` | auth + BU ativa + base_instalada:read | **Portado (etapa 5).** Gerada no laço `HISTORY_RESOURCES` (renomeada de /historico em 27/11: não conflita mais com `getHistorico`; por isso o total subiu para 209) |

Padrões novos que o .NET já reproduz (fase 1): `sendServiceError` (status, código e `details` por campo; erro de driver
vira a mensagem padrão), concorrência otimista (`utils/concurrency.ts` → `IVersioned` + token de concorrência do EF +
`VersionInterceptor`, 409 `CONCURRENCY_CONFLICT`) e CNPJ alfanumérico (`utils/cnpj.ts` → `Techub.Core.Domain.ValueObjects.Cnpj`).
As colunas `version` (clientes, ativos, contratos, projetos, filiais, localidades, base_instalada_ciclos), as tabelas
`user_table_preferences`/`user_saved_filters` e `users.must_change_password` vêm de migrations aplicadas no MySQL em 27/11 (batch 24),
MySQL e já estão no modelo EF e na migration InitialCreate (ver `docs/migration-vs-mssql.md`).

### Como contei

- `grep -cE "^\s*router\.(get|post|put|patch|delete)\(" api/routes/index.ts` dá **182** registros de rota:
  85 GET, 45 POST, 19 PUT, 14 PATCH e 19 DELETE. Cada linha `router.<método>(...)` tem uma única rota.
- `app.ts` tem mais 2 rotas `app.get(...)` (health), definidas antes de `app.use('/api', router)`. Total: **184**.
- Nenhum par (método, rota) se repete. Há, porém, rotas diferentes que apontam para o mesmo handler: 11 pares
  PUT/PATCH com o mesmo método de controller, mais 2 aliases `/api/auth/...` e `/api/v1/auth/...`, mais o alias de
  health. Descontando esses casos, sobram **169 handlers distintos** em `routes/index.ts` (168 métodos públicos de
  controller e 1 handler inline).
- Os 29 controllers têm, somados, 168 métodos públicos. **Todos estão ligados a pelo menos uma rota**: nenhum
  controller e nenhum método ficou sem rota.

### Legenda da coluna "Autorização"

- **pública**: rota sem `authenticateToken`.
- **auth**: `authenticateToken` (`api/middlewares/authMiddleware.ts:25`). Valida o JWT Bearer, carrega `users` e
  exige `deleted_at` nulo e `status = 'ATIVO'`.
- **BU ativa**: `requireActiveBusinessUnit` (`api/middlewares/operationalAccessMiddleware.ts:76`). Pega a BU do
  header `x-business-unit-id` (ou de `req.activeBusinessUnitId`), carrega o escopo com
  `OperationalScopeService.getUserOperationalScope` e grava auditoria `acesso_negado_operacional` quando nega.
- **modulo:acao**: `requireOperationalPermission(modulo, acao)` (`operationalAccessMiddleware.ts:103`). Confere
  `can_<acao>` no escopo operacional. O login `master` passa direto.
- **(legado, authorizePermission)**: `authorizePermission(modulo, acao)` (`authMiddleware.ts:74`). O login `master`
  passa direto. Sem o header `x-business-unit-id`, só passa quem tem o papel "Administrador" em alguma BU; os demais
  recebem 400 `BUSINESS_UNIT_HEADER_MISSING`. Com o header, consulta `user_business_units`, `permissions` e
  `role_permissions` direto no banco a cada requisição. **Etapa 8a:** portado como `PermissionScope.Administrative`, com a correção de
  segurança do ADR-022 (o Node não filtra `deleted_at` nessas consultas: vínculo removido continuava autorizando; no .NET só o vínculo ativo
  vale).

---

## 2. Inventário por módulo

### Quadro geral

| Módulo | Endpoints | Portados | Pendentes |
|---|---|---|---|
| Health (infraestrutura) | 2 | 2 | 0 |
| Autenticação e conta | 12 | 12 | 0 |
| Perfil (preferências e foto) | 4 | 4 | 0 |
| Usuários e acesso | 10 | 10 | 0 |
| Aprovações de cadastro | 8 | 8 | 0 |
| Papéis e permissões | 6 | 6 | 0 |
| Business Units | 2 | 2 | 0 |
| Configurações (SMTP, Segurança, LDAP) | 8 | 8 | 0 |
| Auditoria | 1 | 1 | 0 |
| Cadastros auxiliares | 24 | 24 | 0 |
| Ativos | 6 | 6 | 0 |
| Projetos | 7 | 7 | 0 |
| Contratos | 6 | 6 | 0 |
| Clientes | 12 | 12 | 0 |
| Localidades | 6 | 6 | 0 |
| Filiais | 6 | 6 | 0 |
| Base Instalada / Ciclos | 12 | 12 | 0 |
| Transições de status do ciclo | 3 | 3 | 0 |
| Anexos do ciclo | 4 | 4 | 0 |
| DANFE / NF-e | 3 | 3 | 0 |
| Dossiê | 2 | 2 | 0 |
| Dashboard | 1 | 1 | 0 |
| Home | 1 | 1 | 0 |
| Favoritos | 3 | 3 | 0 |
| Lookups (autocomplete) | 14 | 14 | 0 |
| Eventos de domínio | 3 | 3 | 0 |
| Integrações (Escopo Contratado) | 6 | 6 | 0 |
| Webhooks | 12 | 12 | 0 |
| **Total (primeiro levantamento)** | **184** | **184** | **0** |
| Rotas novas (seção 1.1) | 25 | 25 | 0 |
| **Total atual** | **209** | **209** | **0** |

Critério de agrupamento: cada rota entra no módulo do controller que a atende. Por isso `/api/v1/ativos/:id/dossie`
e `/api/v1/contratos/:id/dossie` estão em Dossiê, `/api/v1/base-instalada/:id/danfe` em DANFE, as rotas de transição
em Transições e as de anexos em Anexos, embora o caminho comece por `/ativos`, `/contratos` ou `/base-instalada`.

### Health (infraestrutura)

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/health` | (inline em app.ts:23) | pública | Portado |
| GET | `/api/v1/health` | (inline em app.ts:27) | pública | Portado |

### Autenticação e conta

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| POST | `/api/auth/login` | `AuthController.login` | pública | Portado (conta AD desde a etapa 9a: bind no AD pelo `LdapDirectoryService` e sincronização do cadastro; limite estrito de requisições) |
| POST | `/api/auth/logout` | `AuthController.logout` | pública | Portado (fase 2) |
| POST | `/api/auth/refresh` | `AuthController.refresh` | pública | Portado |
| POST | `/api/v1/auth/refresh` | `AuthController.refresh` | pública | Portado |
| POST | `/api/auth/register` | `AuthController.register` | pública | Portado (etapa 8b; usuário PENDENTE + solicitação e token numa transação; **o token de aprovação só volta com `EXPOSE_APPROVAL_TOKEN`** — ADR-023; o Node passou a fazer igual em 30/11) |
| POST | `/api/auth/forgot-password` | `AuthController.forgotPassword` | pública | Portado (etapa 8b; token UUID de 1 h em texto puro, como o Node; e-mail pelo `IEmailTransport`; `dev_reset_token` só com `EXPOSE_PASSWORD_RESET_TOKEN`) |
| POST | `/api/auth/reset-password` | `AuthController.resetPassword` | pública | Portado (etapa 8b; token de uso único; encerra as sessões; sem política de senha, como o Node — item 66) |
| POST | `/api/auth/check-ad` | `AuthController.checkAd` | pública | Portado (etapa 8b; busca no AD pelo `LdapDirectoryService`; recusas fora do envelope) |
| GET | `/api/auth/business-units` | `BuController.listPublic` (antes inline em routes/index.ts:51) | pública | Portado (etapa 8a; fora do envelope, `{ success, data }`; desde a 9a só `{ id, name }`, como o Node de 30/11) |
| GET | `/api/auth/me` | `AuthController.me` | auth | Portado |
| POST | `/api/auth/active-business-unit` | `AuthController.selectActiveBusinessUnit` | auth | Portado |
| POST | `/api/v1/auth/active-business-unit` | `AuthController.selectActiveBusinessUnit` | auth | Portado |

### Perfil (preferências e foto)

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| PUT | `/api/auth/me/preferences` | `ProfileController.updatePreferences` | auth | Portado (etapa 6) |
| GET | `/api/auth/me/photo` | `ProfileController.getPhoto` | auth | Portado (etapa 6) |
| PUT | `/api/auth/me/photo` | `ProfileController.uploadPhoto` | auth | Portado (etapa 6) |
| DELETE | `/api/auth/me/photo` | `ProfileController.removePhoto` | auth | Portado (etapa 6) |

Atenção: `GET /api/auth/me`, que já está portado, também lê essas tabelas. `UserService.getUserDetails` chama
`UserPreferencesService.get` e `ProfilePhotoService.getMeta` (`services/UserService.ts:155-156`) e cai no padrão
quando a tabela não existe.

### Usuários e acesso

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/users` | `UserController.list` | auth + usuarios:read (legado, authorizePermission) | Portado (etapa 8a; `{ data, total, page, limit }`, ordem pelo id; padrão 10 e teto 100 desde a 9a) |
| POST | `/api/users` | `UserController.create` (`UserService.createUser`) | auth + usuarios:create (legado, authorizePermission) | Portado (etapa 8a; desde a 9a: conflitos no campo, `master` reservado, senha pela política da troca, vínculos e acesso por projeto conferidos e gravados numa transação) |
| GET | `/api/users/:id` | `UserController.getById` | auth + usuarios:read (legado, authorizePermission) | Portado (etapa 8a; o contexto do `/auth/me` sem os campos da sessão) |
| PATCH | `/api/users/:id` | `UserController.updateProfile` | auth + usuarios:update (legado, authorizePermission) | Portado (etapa 8a; desde a 9a só os campos enviados — AD grava departamento e cargo; login `master` imutável) |
| PATCH | `/api/users/:id/status` | `UserController.updateStatus` | auth + usuarios:update (legado, authorizePermission) | Portado (etapa 8a; BLOQUEADO/INATIVO encerra as sessões; desde a 9a situação normalizada e proteção do `master`/própria conta) |
| POST | `/api/users/:id/business-units` | `UserController.assignBU` | auth + usuarios:update (legado, authorizePermission) | Portado (etapa 8a; volta o usuário para PENDENTE — desde a 9a, menos o `master`; BU/perfil conferidos; a própria conta recusada) |
| DELETE | `/api/users/:id` | `UserController.delete` | auth + usuarios:delete (legado, authorizePermission) | Portado (etapa 8a; nunca o `master` nem a si mesmo; desde a 9a também o acesso por projeto sai) |
| GET | `/api/v1/admin/users/:userId/access` | `UserController.getAccess` | auth + usuarios:read (legado, authorizePermission) | Portado (etapa 8a) |
| PUT | `/api/v1/admin/users/:userId/access` | `UserController.updateAccess` | auth + usuarios:update (legado, authorizePermission) | Portado (etapa 8a; vínculos, perfis e `user_project_access` numa transação; desde a 9a formato e alvos validados com erro no campo) |
| GET | `/api/v1/admin/projects-by-bu/:buId` | `UserController.getProjectsByBu` | auth + usuarios:read (legado, authorizePermission) | Portado (etapa 8a) |

Autorização legada (`authorizePermission`) portada como `PermissionScope.Administrative` (ADR-007), com a correção de segurança do ADR-022:
vínculo, BU, perfil e linha de `role_permissions` excluídos logicamente não autorizam. A trilha que o UserService/UserAccessService grava
na transação entra no mesmo contexto (`DirectAuditLog`) — desde a etapa 9a com a máscara, a BU e os ids da requisição (o `AuditService.logWith` do Node
de 30/11).

### Aprovações de cadastro

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/approval/validate/:token` | `ApprovalController.validate` | pública (token criptográfico) | Portado (etapa 8b) |
| POST | `/api/approval/approve/:token` | `ApprovalController.approve` | pública (token criptográfico) | Portado (etapa 8b; autor gravado = usuário 1, como o Node; perfil/BU conferidos antes — nada gravado pela metade) |
| POST | `/api/approval/reject/:token` | `ApprovalController.reject` | pública (token criptográfico) | Portado (etapa 8b) |
| GET | `/api/v1/admin/approval/pending` | `ApprovalController.listPending` | auth + aprovacao_usuarios:read (legado, authorizePermission) | Portado (etapa 8b) |
| GET | `/api/v1/admin/approval/pending/:userId` | `ApprovalController.getPendingDetail` | auth + aprovacao_usuarios:read (legado, authorizePermission) | Portado (etapa 8b) |
| POST | `/api/v1/admin/approval/:userId/approve` | `ApprovalController.adminApprove` | auth + aprovacao_usuarios:update (legado, authorizePermission) | Portado (etapa 8b; trilha e evento `usuario.aprovado`) |
| POST | `/api/v1/admin/approval/:userId/approve-full` | `ApprovalController.approveWithFullAccess` | auth + aprovacao_usuarios:update (legado, authorizePermission) | Portado (etapa 8b; o acesso pelo `UserAccessAdminService` da 8a, validado antes e gravado na mesma transação) |
| POST | `/api/v1/admin/approval/:userId/reject` | `ApprovalController.adminReject` | auth + aprovacao_usuarios:update (legado, authorizePermission) | Portado (etapa 8b; trilha e evento `usuario.rejeitado`) |

### Papéis e permissões

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/roles` | `RoleController.list` | auth + papeis_permissoes:read (legado, authorizePermission) | Portado (etapa 8a) |
| POST | `/api/roles` | `RoleController.create` | auth + papeis_permissoes:create (legado, authorizePermission) | Portado (etapa 8a; nome repetido, inclusive de perfil excluído = 400 da rota) |
| GET | `/api/permissions` | `RoleController.listPermissions` | auth + papeis_permissoes:read (legado, authorizePermission) | Portado (etapa 8a; `PERMISSION_CATALOG` e a ordenação do Node) |
| PUT | `/api/roles/:id/permissions` | `RoleController.updatePermissions` | auth + papeis_permissoes:update (legado, authorizePermission) | Portado (etapa 8a; apaga e grava numa transação) |
| DELETE | `/api/roles/:id` | `RoleController.delete` | auth + papeis_permissoes:delete (legado, authorizePermission) | Portado (etapa 8a; Administrador protegido) |
| GET | `/api/roles/:id/users` | `RoleController.listUsersByRole` | auth + papeis_permissoes:read (legado, authorizePermission) | Portado (etapa 8a) |

### Business Units

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/business-units` | `BuController.list` | auth + business_units:read (legado, authorizePermission) | Portado (etapa 8a). **Bloco B01:** exige `usuarios:read` (o módulo `business_units` saiu do catálogo; a lista serve para vincular usuários) |
| POST | `/api/business-units` | `BuController.create` | auth + business_units:create (legado, authorizePermission) | Portado (etapa 8a). **Removido no bloco B01** — o cadastro é o da Empresa (`POST /api/v1/empresas`, só do administrador global, EMP-01; ADR-028) |

### Configurações (SMTP, Segurança, LDAP)

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/settings/smtp` | `SmtpController.get` | auth + smtp:read (legado, authorizePermission) | Portado (etapa 8b; senha sempre "********") |
| PUT | `/api/settings/smtp` | `SmtpController.update` | auth + smtp:update (legado, authorizePermission) | Portado (etapa 8b; senha em texto puro em `system_configs`, como o Node) |
| POST | `/api/settings/smtp/test` | `SmtpController.test` | auth + smtp:update (legado, authorizePermission) | Portado (etapa 8b; falha = 422 com a mensagem do MailKit) |
| GET | `/api/settings/security` | `SecurityController.get` | auth + seguranca:read (legado, authorizePermission) | Portado (etapa 8b) |
| PUT | `/api/settings/security` | `SecurityController.update` | auth + seguranca:update (legado, authorizePermission) | Portado (etapa 8b; trilha `alteracao_papel_permissao`, o nome do Node) |
| GET | `/api/settings/ldap` | `LdapController.get` | auth + configuracoes_ldap:read (legado, authorizePermission) | Portado (etapa 8b; senhas sempre "********") |
| PUT | `/api/settings/ldap` | `LdapController.update` | auth + configuracoes_ldap:update (legado, authorizePermission) | Portado (etapa 8b; grava só depois de um teste bem-sucedido) |
| POST | `/api/settings/ldap/test` | `LdapController.test` | auth + configuracoes_ldap:update (legado, authorizePermission) | Portado (etapa 8b; biblioteca Novell, certificado conferido no callback — ADR-023) |

### Auditoria

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/audit-logs` | `AuditController.list` | auth + auditoria:read (legado, authorizePermission) | Portado (etapa 8a; todas as BUs, valores mascarados de novo na leitura, nomes em lote) |

### Cadastros auxiliares

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/v1/cadastros/fabricantes` | `CadastrosAuxController.listFabricantes` | auth + BU ativa + fabricantes:read | Portado (fase 3) |
| GET | `/api/v1/cadastros/fabricantes/:id` | `CadastrosAuxController.getFabricante` | auth + BU ativa + fabricantes:read | Portado (fase 3) |
| POST | `/api/v1/cadastros/fabricantes` | `CadastrosAuxController.createFabricante` | auth + BU ativa + fabricantes:create | Portado (fase 3) |
| PUT | `/api/v1/cadastros/fabricantes/:id` | `CadastrosAuxController.updateFabricante` | auth + BU ativa + fabricantes:update | Portado (fase 3) |
| PATCH | `/api/v1/cadastros/fabricantes/:id` | `CadastrosAuxController.updateFabricante` | auth + BU ativa + fabricantes:update | Portado (fase 3) |
| DELETE | `/api/v1/cadastros/fabricantes/:id` | `CadastrosAuxController.deleteFabricante` | auth + BU ativa + fabricantes:delete | Portado (fase 3) |
| GET | `/api/v1/cadastros/tecnologias` | `CadastrosAuxController.listTecnologias` | auth + BU ativa + tecnologias:read | Portado (fase 3) |
| GET | `/api/v1/cadastros/tecnologias/:id` | `CadastrosAuxController.getTecnologia` | auth + BU ativa + tecnologias:read | Portado (fase 3) |
| POST | `/api/v1/cadastros/tecnologias` | `CadastrosAuxController.createTecnologia` | auth + BU ativa + tecnologias:create | Portado (fase 3) |
| PUT | `/api/v1/cadastros/tecnologias/:id` | `CadastrosAuxController.updateTecnologia` | auth + BU ativa + tecnologias:update | Portado (fase 3) |
| PATCH | `/api/v1/cadastros/tecnologias/:id` | `CadastrosAuxController.updateTecnologia` | auth + BU ativa + tecnologias:update | Portado (fase 3) |
| DELETE | `/api/v1/cadastros/tecnologias/:id` | `CadastrosAuxController.deleteTecnologia` | auth + BU ativa + tecnologias:delete | Portado (fase 3) |
| GET | `/api/v1/cadastros/tipos-ativo` | `CadastrosAuxController.listTiposAtivo` | auth + BU ativa + tipos_ativo:read | Portado (fase 3) |
| GET | `/api/v1/cadastros/tipos-ativo/:id` | `CadastrosAuxController.getTipoAtivo` | auth + BU ativa + tipos_ativo:read | Portado (fase 3) |
| POST | `/api/v1/cadastros/tipos-ativo` | `CadastrosAuxController.createTipoAtivo` | auth + BU ativa + tipos_ativo:create | Portado (fase 3) |
| PUT | `/api/v1/cadastros/tipos-ativo/:id` | `CadastrosAuxController.updateTipoAtivo` | auth + BU ativa + tipos_ativo:update | Portado (fase 3) |
| PATCH | `/api/v1/cadastros/tipos-ativo/:id` | `CadastrosAuxController.updateTipoAtivo` | auth + BU ativa + tipos_ativo:update | Portado (fase 3) |
| DELETE | `/api/v1/cadastros/tipos-ativo/:id` | `CadastrosAuxController.deleteTipoAtivo` | auth + BU ativa + tipos_ativo:delete | Portado (fase 3) |
| GET | `/api/v1/cadastros/modelos-ativo` | `CadastrosAuxController.listModelosAtivo` | auth + BU ativa + modelos_ativo:read | Portado (fase 3) |
| GET | `/api/v1/cadastros/modelos-ativo/:id` | `CadastrosAuxController.getModeloAtivo` | auth + BU ativa + modelos_ativo:read | Portado (fase 3) |
| POST | `/api/v1/cadastros/modelos-ativo` | `CadastrosAuxController.createModeloAtivo` | auth + BU ativa + modelos_ativo:create | Portado (fase 3) |
| PUT | `/api/v1/cadastros/modelos-ativo/:id` | `CadastrosAuxController.updateModeloAtivo` | auth + BU ativa + modelos_ativo:update | Portado (fase 3) |
| PATCH | `/api/v1/cadastros/modelos-ativo/:id` | `CadastrosAuxController.updateModeloAtivo` | auth + BU ativa + modelos_ativo:update | Portado (fase 3) |
| DELETE | `/api/v1/cadastros/modelos-ativo/:id` | `CadastrosAuxController.deleteModeloAtivo` | auth + BU ativa + modelos_ativo:delete | Portado (fase 3) |

### Ativos

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/v1/ativos` | `AtivosController.listAtivos` | auth + BU ativa + ativos:read | Portado (fase 4) |
| GET | `/api/v1/ativos/:id` | `AtivosController.getAtivo` | auth + BU ativa + ativos:read | Portado (fase 4) |
| POST | `/api/v1/ativos` | `AtivosController.createAtivo` | auth + BU ativa + ativos:create | Portado (fase 4) |
| PUT | `/api/v1/ativos/:id` | `AtivosController.updateAtivo` | auth + BU ativa + ativos:update | Portado (fase 4) |
| PATCH | `/api/v1/ativos/:id` | `AtivosController.updateAtivo` | auth + BU ativa + ativos:update | Portado (fase 4) |
| DELETE | `/api/v1/ativos/:id` | `AtivosController.deleteAtivo` | auth + BU ativa + ativos:delete | Portado (fase 4) |

### Projetos

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/v1/projetos` | `ProjetosController.listProjetos` | auth + BU ativa + projetos:read | Portado (fase 3); **bloco B03 (PRJ-05):** busca por código ou nome, `status` várias, `periodo_inicio`/`periodo_fim`, `order`, abrangência do usuário, `origem` (ADR-030) |
| GET | `/api/v1/projetos/:id/clientes` | `ProjetosController.getProjetoClientes` | auth + BU ativa + projetos:read | Portado (fase 3) |
| GET | `/api/v1/projetos/:id` | `ProjetosController.getProjeto` | auth + BU ativa + projetos:read | Portado (fase 3); **bloco B03:** detalhe com ações, travas, contratos e lojas; 403 `projeto-fora-do-contexto` |
| POST | `/api/v1/projetos` | `ProjetosController.createProjeto` | auth + BU ativa + projetos:create | Portado (fase 3); **bloco B03 (PRJ-01):** regras do Novo OE, origem Interno |
| PUT | `/api/v1/projetos/:id` | `ProjetosController.updateProjeto` | auth + BU ativa + projetos:update | Portado (fase 3) |
| PATCH | `/api/v1/projetos/:id` | `ProjetosController.updateProjeto` | auth + BU ativa + projetos:update | Portado (fase 3) |
| DELETE | `/api/v1/projetos/:id` | `ProjetosController.deleteProjeto` | auth + BU ativa + projetos:delete | Portado (fase 3); **bloco B03 (PRJ-04):** exclusão lógica só sem relacionamento (não cancela mais). Novas: `POST /api/v1/projetos/:id/{inativar,bloquear,encerrar,cancelar}` (projetos:delete), `/reativar` (projetos:update) e `GET/POST /api/v1/projetos/conversao/{segmento,situacoes}` (administrador global) — ADR-030 |

### Contratos

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/v1/contratos` | `ContratosController.listContratos` | auth + BU ativa + contratos:read | Portado (fase 3) |
| GET | `/api/v1/contratos/:id` | `ContratosController.getContrato` | auth + BU ativa + contratos:read | Portado (fase 3) |
| POST | `/api/v1/contratos` | `ContratosController.createContrato` | auth + BU ativa + contratos:create | Portado (fase 3) |
| PUT | `/api/v1/contratos/:id` | `ContratosController.updateContrato` | auth + BU ativa + contratos:update | Portado (fase 3) |
| PATCH | `/api/v1/contratos/:id` | `ContratosController.updateContrato` | auth + BU ativa + contratos:update | Portado (fase 3) |
| DELETE | `/api/v1/contratos/:id` | `ContratosController.deleteContrato` | auth + BU ativa + contratos:delete | Portado (fase 3) |

### Clientes

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/v1/clientes` | `ClientesController.listClientes` | auth + BU ativa + clientes:read | Portado |
| GET | `/api/v1/clientes/:id/projetos` | `ClientesController.listClienteProjetos` | auth + BU ativa + clientes:read | Portado |
| GET | `/api/v1/clientes/:id/contratos` | `ClientesController.listClienteContratos` | auth + BU ativa + clientes:read | Portado |
| GET | `/api/v1/clientes/:id` | `ClientesController.getCliente` | auth + BU ativa + clientes:read | Portado |
| POST | `/api/v1/clientes` | `ClientesController.createCliente` | auth + BU ativa + clientes:create | Portado |
| POST | `/api/v1/clientes/:id/projetos/:projetoId` | `ClientesController.addClienteProjeto` | auth + BU ativa + clientes:update | Portado |
| POST | `/api/v1/clientes/:id/contratos/:contratoId` | `ClientesController.addClienteContrato` | auth + BU ativa + clientes:update | Portado |
| PUT | `/api/v1/clientes/:id` | `ClientesController.updateCliente` | auth + BU ativa + clientes:update | Portado |
| PATCH | `/api/v1/clientes/:id` | `ClientesController.updateCliente` | auth + BU ativa + clientes:update | Portado |
| DELETE | `/api/v1/clientes/:id/projetos/:projetoId` | `ClientesController.removeClienteProjeto` | auth + BU ativa + clientes:update | Portado |
| DELETE | `/api/v1/clientes/:id/contratos/:contratoId` | `ClientesController.removeClienteContrato` | auth + BU ativa + clientes:update | Portado |
| DELETE | `/api/v1/clientes/:id` | `ClientesController.deleteCliente` | auth + BU ativa + clientes:delete | Portado |

Fase 2: o autocomplete (`GET /api/v1/lookups/clientes`, seção Lookups), a exportação (`/export`) e o histórico
(`/:id/alteracoes`) da seção 1.1 também foram portados: o módulo Clientes está completo (15 rotas).

### Localidades

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/v1/localidades` | `LocalidadesController.list` | auth + BU ativa + localidades:read | Portado (fase 4) |
| GET | `/api/v1/localidades/:id` | `LocalidadesController.getById` | auth + BU ativa + localidades:read | Portado (fase 4) |
| POST | `/api/v1/localidades` | `LocalidadesController.create` | auth + BU ativa + localidades:create | Portado (fase 4) |
| PUT | `/api/v1/localidades/:id` | `LocalidadesController.update` | auth + BU ativa + localidades:update | Portado (fase 4) |
| PATCH | `/api/v1/localidades/:id` | `LocalidadesController.update` | auth + BU ativa + localidades:update | Portado (fase 4) |
| DELETE | `/api/v1/localidades/:id` | `LocalidadesController.remove` | auth + BU ativa + localidades:delete | Portado (fase 4) |

### Filiais

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/v1/filiais` | `FiliaisController.list` | auth + BU ativa + filiais:read | Portado (fase 4) |
| GET | `/api/v1/filiais/:id` | `FiliaisController.getById` | auth + BU ativa + filiais:read | Portado (fase 4) |
| POST | `/api/v1/filiais` | `FiliaisController.create` | auth + BU ativa + filiais:create | Portado (fase 4) |
| PUT | `/api/v1/filiais/:id` | `FiliaisController.update` | auth + BU ativa + filiais:update | Portado (fase 4) |
| PATCH | `/api/v1/filiais/:id` | `FiliaisController.update` | auth + BU ativa + filiais:update | Portado (fase 4) |
| DELETE | `/api/v1/filiais/:id` | `FiliaisController.remove` | auth + BU ativa + filiais:delete | Portado (fase 4); **removido no bloco B02 (FIL-01: sem exclusão; inativação/reativação em `POST /api/v1/filiais/:id/inativar` e `/reativar`, ADR-029)** |

### Base Instalada / Ciclos

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/v1/base-instalada/projetos/:projectId/overview` | `BaseInstaladaController.getProjectOverview` | auth + BU ativa + base_instalada:read | Portado (etapa 5) |
| GET | `/api/v1/base-instalada/projetos-ativos` | `BaseInstaladaController.listProjetosComAtivos` | auth + BU ativa + base_instalada:read | Portado (etapa 5; cada ciclo conta uma vez — o Node usa `COUNT(DISTINCT c.id)` desde 29/11) |
| GET | `/api/v1/base-instalada/ciclos-por-ativo` | `BaseInstaladaController.listCiclosPorAtivo` | auth + BU ativa + base_instalada:read | Portado (etapa 5) |
| GET | `/api/v1/base-instalada` | `BaseInstaladaController.listCiclos` | auth + BU ativa + base_instalada:read | Portado (etapa 5; colunas e filtros fiscais de 29/11 na etapa 6) |
| GET | `/api/v1/base-instalada/:id/timeline` | `BaseInstaladaController.getTimeline` | auth + BU ativa + base_instalada:read | Portado (etapa 5; datas "AAAA-MM-DD", como o Node desde 29/11) |
| GET | `/api/v1/base-instalada/:id` | `BaseInstaladaController.getCiclo` | auth + BU ativa + base_instalada:read | Portado (etapa 5) |
| POST | `/api/v1/base-instalada` | `BaseInstaladaController.createCiclo` | auth + BU ativa + base_instalada:create | Portado (etapa 5; código pela SEQUENCE — ADR-019) |
| PUT | `/api/v1/base-instalada/:id` | `BaseInstaladaController.updateCiclo` | auth + BU ativa + base_instalada:update | Portado (etapa 5) |
| PATCH | `/api/v1/base-instalada/:id` | `BaseInstaladaController.updateCiclo` | auth + BU ativa + base_instalada:update | Portado (etapa 5) |
| POST | `/api/v1/base-instalada/:id/encerrar` | `BaseInstaladaController.encerrarCiclo` | auth + BU ativa + base_instalada:update | Portado (etapa 5) |
| DELETE | `/api/v1/base-instalada/:id` | `BaseInstaladaController.deleteCiclo` | auth + BU ativa + base_instalada:delete | Portado (etapa 5) |
| GET | `/api/v1/base-instalada/:id/historico` | `BaseInstaladaController.getHistorico` | auth + BU ativa + base_instalada:read | Portado (etapa 5) |

### Transições de status do ciclo

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| POST | `/api/v1/base-instalada/:id/transicionar-status` | `TransicaoController.transicionarStatus` | auth + BU ativa + base_instalada:update | Portado (etapa 5; fora do envelope) |
| GET | `/api/v1/base-instalada/:id/proximas-transicoes` | `TransicaoController.getProximasTransicoes` | auth + BU ativa + base_instalada:read | Portado (etapa 5; fora do envelope) |
| GET | `/api/v1/base-instalada/:id/status-history` | `TransicaoController.getStatusHistory` | auth + BU ativa + base_instalada:read | Portado (etapa 5; `u.name`/`u.login`, fora do envelope) |

### Anexos do ciclo

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| POST | `/api/v1/base-instalada/:cicloId/attachments` | `AttachmentsController.upload` | auth + BU ativa + base_instalada:update + upload multer (campo `file`) | Portado (etapa 7; arquivo em `UPLOAD_DIR/ciclo/<id>/<uuid>.<ext>`, como o Node; desde a etapa 8b, como o Node de 30/11: ciclo conferido — 404/403 —, erros do multer em 400 no campo `file`, nome em UTF-8 e arquivo órfão apagado) |
| GET | `/api/v1/base-instalada/:cicloId/attachments` | `AttachmentsController.list` | auth + BU ativa + base_instalada:read | Portado (etapa 7; ciclo inexistente = 404 desde a etapa 8b) |
| GET | `/api/v1/base-instalada/:cicloId/attachments/:id/download` | `AttachmentsController.download` | auth + BU ativa + base_instalada:read | Portado (etapa 7; desde a 8b, só o anexo do ciclo da rota e `filename="<ascii>"; filename*=UTF-8''…`) |
| DELETE | `/api/v1/base-instalada/:cicloId/attachments/:id` | `AttachmentsController.remove` | auth + BU ativa + base_instalada:update | Portado (etapa 7) |

### DANFE / NF-e

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/v1/base-instalada/:id/danfe` | `DanfeController.getDanfe` | auth + BU ativa + base_instalada:read | Portado (etapa 7; PDF pelo `PdfPage`, fora do envelope) |
| POST | `/api/v1/danfe/parse` | `DanfeController.parseNfe` | auth + BU ativa (sem permissão de módulo) | Portado (etapa 7; XML sem DTD — XXE) |
| POST | `/api/v1/danfe/preview` | `DanfeController.previewDanfe` | auth + BU ativa (sem permissão de módulo) | Portado (etapa 7) |

### Dossiê

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/v1/ativos/:id/dossie` | `DossieController.getAtivoDossie` | auth + BU ativa + ativos:read + base_instalada:read | Portado (etapa 7; `{ data }`/`{ error }`, fora do envelope) |
| GET | `/api/v1/contratos/:id/dossie` | `DossieController.getContratoDossie` | auth + BU ativa + contratos:read + base_instalada:read | Portado (etapa 7) |

### Dashboard

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/v1/dashboard/base-instalada` | `DashboardController.getDashboard` | auth + BU ativa + dashboard:read | Portado (etapa 6) |

### Home

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/v1/home` | `HomeController.get` | auth + BU ativa (sem permissão de módulo) | Portado (etapa 6) |

### Favoritos

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/v1/favorites` | `FavoritesController.list` | auth + BU ativa (sem permissão de módulo) | Portado (etapa 6) |
| POST | `/api/v1/favorites/toggle` | `FavoritesController.toggle` | auth + BU ativa (sem permissão de módulo) | Portado (etapa 6) |
| DELETE | `/api/v1/favorites/:id` | `FavoritesController.remove` | auth + BU ativa (sem permissão de módulo) | Portado (etapa 6) |

### Lookups (autocomplete)

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/v1/lookups/ativos` | `LookupController.ativos` | auth + BU ativa + ativos:read | Portado (fase 4) |
| GET | `/api/v1/lookups/clientes` | `LookupController.clientes` | auth + BU ativa + clientes:read | Portado (fase 2) |
| GET | `/api/v1/lookups/projetos` | `LookupController.projetos` | auth + BU ativa + projetos:read | Portado (fase 3) |
| GET | `/api/v1/lookups/contratos` | `LookupController.contratos` | auth + BU ativa + contratos:read | Portado (fase 3) |
| GET | `/api/v1/lookups/modelos-ativo` | `LookupController.modelosAtivo` | auth + BU ativa + modelos_ativo:read | Portado (fase 3) |
| GET | `/api/v1/lookups/fabricantes` | `LookupController.fabricantes` | auth + BU ativa + ativos:read | Portado (fase 3) |
| GET | `/api/v1/lookups/tecnologias` | `LookupController.tecnologias` | auth + BU ativa + ativos:read | Portado (fase 3) |
| GET | `/api/v1/lookups/tipos-ativo` | `LookupController.tiposAtivo` | auth + BU ativa + ativos:read | Portado (fase 3) |
| GET | `/api/v1/lookups/localidades` | `LookupController.localidades` | auth + BU ativa + localidades:read | Portado (fase 4) |
| GET | `/api/v1/lookups/ciclos-substituiveis` | `LookupController.ciclosSubstituiveis` | auth + BU ativa + base_instalada:read | Portado (etapa 5) |
| GET | `/api/v1/lookups/filiais` | `LookupController.filiais` | auth + BU ativa + filiais:read | Portado (fase 4) |
| GET | `/api/v1/lookups/areas` | `LookupController.areas` | auth (sem BU ativa) | Portado (etapa 6) |
| GET | `/api/v1/lookups/cargos` | `LookupController.cargos` | auth (sem BU ativa) | Portado (etapa 6) |
| GET | `/api/v1/lookups/departamentos` | `LookupController.departamentos` | auth (sem BU ativa) | Portado (etapa 6) |

### Eventos de domínio

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/v1/domain-events` | `DomainEventsController.list` | auth + BU ativa + eventos_dominio:read | Portado (etapa 7) |
| GET | `/api/v1/domain-events/:id(\d+)` | `DomainEventsController.getById` | auth + BU ativa + eventos_dominio:read | Portado (etapa 7; payload mascarado de novo) |
| GET | `/api/v1/domain-events/entity/:aggregateType/:aggregateId` | `DomainEventsController.getByAggregate` | auth + BU ativa + eventos_dominio:read | Portado (etapa 7; escopo por projeto e id não inteiro positivo = `[]` desde a etapa 8b) |

A rota `:id(\d+)` só aceita id numérico (restrição de regex do Express). No .NET: `{id:regex(^[0-9]+$)}` (só dígitos ASCII, como o `\d`
do JavaScript; outro texto = 404 "Rota não encontrada.").

### Integrações (Escopo Contratado)

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| POST | `/api/v1/integracoes/escopo-contratado` | `IntegracoesController.receberEscopoContratado` | auth + BU ativa + integracoes:create | Portado (etapa 9a) |
| GET | `/api/v1/integracoes/importacoes` | `IntegracoesController.listImports` | auth + BU ativa + integracoes:read | Portado (etapa 9a) |
| GET | `/api/v1/integracoes/importacoes/:id` | `IntegracoesController.getImport` | auth + BU ativa + integracoes:read | Portado (etapa 9a) |
| GET | `/api/v1/integracoes/importacoes/:id/diagnostico` | `IntegracoesController.getDiagnostico` | auth + BU ativa + integracoes:read | Portado (etapa 9a) |
| POST | `/api/v1/integracoes/importacoes/:id/reparar` | `IntegracoesController.repararImportacao` | auth + BU ativa + integracoes:create | Portado (etapa 9a) |
| GET | `/api/v1/integracoes/escopo-contratado/itens` | `IntegracoesController.listEscopoItens` | auth + BU ativa + integracoes:read | Portado (etapa 9a) |

Portadas na etapa 9a (`IntegracaoEscopoService`/`IntegracaoQueryService`, ADR-024): idempotência, transação por item, ativos planejados e ciclos PENDENTES
(código pela SEQUENCE), `integration_logs`, diagnóstico e reparo como o Node; sem o escopo por projeto nas consultas (como o Node — item 90).

### Webhooks

| Método | Rota completa | Controller.método | Autorização | Status |
|---|---|---|---|---|
| GET | `/api/v1/webhooks/subscriptions` | `WebhookController.listSubscriptions` | auth + BU ativa + webhook_events:read | Portado (etapa 9b) |
| POST | `/api/v1/webhooks/subscriptions` | `WebhookController.createSubscription` | auth + BU ativa + webhook_events:create | Portado (etapa 9b; 201 fora do envelope; segredo AES-256-GCM no formato do Node) |
| GET | `/api/v1/webhooks/subscriptions/:id` | `WebhookController.getSubscription` | auth + BU ativa + webhook_events:read | Portado (etapa 9b) |
| PUT | `/api/v1/webhooks/subscriptions/:id` | `WebhookController.updateSubscription` | auth + BU ativa + webhook_events:update | Portado (etapa 9b) |
| PATCH | `/api/v1/webhooks/subscriptions/:id/toggle` | `WebhookController.toggleSubscription` | auth + BU ativa + webhook_events:update | Portado (etapa 9b) |
| DELETE | `/api/v1/webhooks/subscriptions/:id` | `WebhookController.deleteSubscription` | auth + BU ativa + webhook_events:delete | Portado (etapa 9b) |
| GET | `/api/v1/webhooks/deliveries` | `WebhookController.listDeliveries` | auth + BU ativa + webhook_events:read | Portado (etapa 9b) |
| GET | `/api/v1/webhooks/deliveries/:id` | `WebhookController.getDelivery` | auth + BU ativa + webhook_events:read | Portado (etapa 9b) |
| POST | `/api/v1/webhooks/deliveries/:id/retry` | `WebhookController.retryDelivery` | auth + BU ativa + webhook_events:update | Portado (etapa 9b; troca condicional à situação) |
| POST | `/api/v1/webhooks/deliveries/:id/cancel` | `WebhookController.cancelDelivery` | auth + BU ativa + webhook_events:update | Portado (etapa 9b; troca condicional à situação) |
| GET | `/api/v1/webhooks/health` | `WebhookController.getHealth` | auth + BU ativa + webhook_events:read | Portado (etapa 9b; `worker_running` pelo batimento do Worker) |
| GET | `/api/v1/webhooks/event-catalog` | `WebhookController.getEventCatalog` | auth + BU ativa + webhook_events:read | Portado (etapa 9b) |

Portadas na etapa 9b (`WebhookSubscriptionService`/`WebhookDeliveryService` + `WebhooksController`; despachante `WebhookDispatcher` no Worker — ADR-025). O
despachante (Outbox) não tem rota: roda no `Techub.BaseInstalada.Worker` com `WEBHOOK_WORKER_ENABLED=true`. Desde a etapa 10b (Node de 30/11 com a mesma
reserva atômica) os despachantes Node e .NET podem rodar juntos, nas condições do ADR-027 (antes: só um ligado).

---

## 3. Ordem sugerida de portabilidade dos módulos pendentes

### Pré-requisitos transversais

Estes serviços não têm rotas próprias, mas quase todos os módulos de escrita dependem deles. **Portados e generalizados
na fase 3** (como usar: `arquitetura.md`, seção 4.2).

| Serviço Node | Linhas | Quem usa | .NET (fase 3) |
|---|---|---|---|
| `AuditService.log` | 59 | 17 services, 9 controllers e os 2 middlewares de autorização | `Auditoria/AuditService` (autor e BU da requisição) sobre `IAuditTrail` + `AuditValues` (ordem das chaves, ausente ≠ null) |
| `DomainEventService.recordEvent` + `DomainEventCatalog` | 275 + 877 | Ativos, Base Instalada, Cadastros, Clientes (`ClientesService.ts:292`), Contratos, Filiais, Integrações, Localidades, Projetos, Aprovações (import dinâmico `await import('./DomainEventService')`) | `Eventos/DomainEventService` (nunca derruba o caso de uso; `DOMAIN_EVENTS_STRICT_MODE`) + `DomainEventCatalog` (59 tipos, JSON gerado do TS do Node por `tools/domain-event-catalog/generate.mjs`) + `FieldChanges`/`EventPayload` (`domainEventDiff.ts`) |
| `EntitySnapshotService` | 243 | Ativos, Base Instalada, Cadastros, Contratos, Filiais, Integrações, Localidades, Projetos | `IEntitySnapshotService` (Data/Eventos): cliente, projeto, contrato, localidade, filial, fabricante, tecnologia, tipo e modelo de ativo; **ativo (com `cicloAtual`) e ciclo (com `ativo`) desde a fase 4**, com tinyint 0/1 e DECIMAL como texto (ADR-014) |
| `OperationalScopeService` | 173 | os 2 middlewares de autorização e 14 services/controllers. Já é usado por Clientes | já existia (fase 1); agora com `OperationalScopeExtensions` (`ProjectRestriction`, `HasNoProjectAccess`, `CanAccessProject`) |

### Ordem

"Linhas" é a soma aproximada de controller + service(s) do módulo no Node (`wc -l`).

| # | Módulo | Endpoints | Linhas (aprox.) | Arquivos de origem | Justificativa |
|---|---|---|---|---|---|
| 0 | Health + logout | 3 | ~90 | `app.ts:23-29`; `AuthController.logout` (l. 135-156) + `AuthService.logout` (l. 467-523) | Fecham a sessão do Auth já portado: o front chama `POST /auth/logout` em `frontend/src/context/AuthContext.tsx:173`. Health é trivial. |
| 1 | Cadastros auxiliares (fabricantes, tecnologias, tipos de ativo, modelos) | 24 | 1.055 | `CadastrosAuxController` 296 + `CadastrosAuxService` 759 | Tabelas-base sem dependências de negócio. Modelos dependem de fabricante/tecnologia/tipo, e Ativos dependem de todas. **Portado (fase 3).** |
| 2a | Projetos | 7 | 572 | `ProjetosController` 116 + `ProjetosService` 456 | Clientes já portado se vincula a projetos (`cliente_projetos`). Contratos e ciclos referenciam projeto. **Portado (fase 3).** |
| 2b | Contratos | 6 | 456 | `ContratosController` 85 + `ContratosService` 371 | Dependem de projeto (unicidade do número por projeto, `ContratosService.ts:350`). São referenciados por ciclos e dossiê. **Portado (fase 3).** |
| 3a | Localidades | 6 | 429 | `LocalidadesController` 78 + `LocalidadesService` 351 | Dependem de cliente (código único por cliente, `LocalidadesService.ts:178`). São usadas pelo ciclo (`localidade_id`). **Portado (fase 4)**, com `ValidateForCicloAsync` para a etapa 5. |
| 3b | Filiais | 6 | 322 | `FiliaisController` 71 + `FiliaisService` 251 | Independentes; usadas pelo ciclo (`filial_saida_id`) e pelo dossiê. **Portado (fase 4)**, com `ValidateForCicloAsync`. |
| 4 | Ativos | 6 (+ export, 2 de importação) | 581 + 330 | `AtivosController` 124 + `AtivosService` 457; `ImportAtivosController` 66 + `ImportAtivosService` 330 | Dependem dos cadastros auxiliares; consultam ciclos para a localidade atual (`AtivosService.ts:119`). **Portado (fase 4)**, com `ValidateForCicloAsync` (validação do ativo do `createCiclo`). |
| 5a | Base Instalada / Ciclos | 12 | 2.234 | `BaseInstaladaController` 213 + `BaseInstaladaService` 2.021 | Núcleo do sistema: depende de ativo, cliente, projeto, contrato, localidade e filial. Concentra os pontos MySQL mais delicados (seção 4). **Portado (etapa 5)**, com export, `/:id/alteracoes` e o encerramento em lote. |
| 5b | Transições de status | 3 | 483 | `TransicaoController` 198 + `CicloStateMachine` 285 (+ `BaseInstaladaService.transicionarStatusCiclo`, l. 1341) | Máquina de estados do ciclo; só faz sentido depois de 5a. **Portado (etapa 5)** (`CicloStateMachine` no Domain). |
| 6a | Anexos do ciclo | 4 | 368 | `AttachmentsController` 104 + `AttachmentsService` 191 + `FileStorageService` 73 | Depende do ciclo e da infraestrutura de upload/disco (seção 5). **Portado (etapa 7)** (`IFileStorage` + `LocalFileStorage`, mesma pasta e formato do Node). |
| 6b | DANFE / NF-e | 3 | 632 | `DanfeController` 120 + `DanfeService` 512 | Lê o XML da NF gravado no ciclo e gera PDF (pdfkit). **Portado (etapa 7)** sem biblioteca de PDF (`PdfPage`, Core.Api) e com o leitor de XML protegido contra XXE (ADR-021). |
| 6c | Dossiê | 2 | 338 | `DossieController` 42 + `DossieService` 296 | Agrega ativo/contrato + ciclos + filiais; só leitura. **Portado (etapa 7).** |
| 7a | Dashboard | 1 | 310 | `DashboardController` 31 + `DashboardService` 279 | Só leitura com agregações (DATEDIFF/AVG, seção 4.2). Depende de todas as tabelas operacionais. **Portado (etapa 6)** (`DashboardService` + `DashboardRepository`; tempo médio calculado das datas dos encerrados, com o ROUND do MySQL). |
| 7b | Home | 1 | 401 | `HomeController` 21 + `HomeService` 380 | Contadores de pendências de vários módulos (CURDATE/DATE_ADD). **Portado (etapa 6)** (`HomeService`; "hoje" pelo relógio de São Paulo). |
| 7c | Lookups | 14 | 506 | `LookupController` 506 (acessa o banco direto, sem service) | Autocomplete de cada módulo. Opcional: portar cada lookup junto com seu módulo, porque as telas dependem deles (ex.: `lookups/clientes`). **14 de 14 portados** (clientes; projetos, contratos, modelos, fabricantes, tecnologias e tipos na fase 3; ativos, localidades e filiais na fase 4; `ciclos-substituiveis` na etapa 5; `areas`/`cargos`/`departamentos` — listas estáticas — na etapa 6). |
| 7d | Favoritos | 3 | 204 | `FavoritesController` 63 + `FavoritesService` 141 | Pequeno e independente (menu do usuário). **Portado (etapa 6).** |
| 8a | Usuários e acesso | 10 | 1.154 | `UserController` 250 + `UserService` 543 + `UserAccessService` 361 | Administração. Depende de BU, papéis e projetos (acesso por projeto). **Portado (etapa 8a)** (`UsuarioService`, `UserAccessAdminService`; ADR-022). |
| 8b | Aprovações de cadastro | 8 | 604 | `ApprovalController` 172 + `ApprovalService` 432 | Depende de usuários, BU, papéis e SMTP (e-mail com link). **Portado (etapa 8b)** (`ApprovalService`; ADR-023). |
| 8c | Papéis e permissões | 6 | 230 | `RoleController` 230 (acessa o banco direto) | Base das duas autorizações. Delete+insert de `role_permissions` em transação (`RoleController.ts:117,129`). **Portado (etapa 8a)** (`PapelService`). |
| 8d | Business Units | 2 (+1 inline) | 54 + 8 | `BuController` 54; `GET /api/auth/business-units` inline (`routes/index.ts:51-58`) | Pequeno. O endpoint público inline é usado pela tela pública de aprovação (`frontend/src/pages/ApproveUser.tsx:46`). **Portado (etapa 8a)** (`BusinessUnitService`), com a rota pública. |
| 8e | Configurações SMTP | 3 | 381 | `SmtpController` 110 + `SmtpService` 271 | Necessário para forgot-password e aprovações. Upsert manual em `system_configs`. **Portado (etapa 8b)** (`SmtpSettingsService` + `EmailService` sobre `IEmailTransport`/MailKit). |
| 8f | Configurações de Segurança | 2 | 88 | `SecurityController` 88 | Lê/grava `system_configs` (JWT, inatividade, senha forte), que o Auth portado já consome. **Portado (etapa 8b)** (`SecuritySettingsService`). |
| 8g | Configurações LDAP | 3 | 1.218 | `LdapController` 289 + `LdapService` 929 | Integração com AD (ldapjs + TLS). Também usada por `check-ad` e pelo login AD. **Portado (etapa 8b)** (`LdapSettingsService` + `LdapDirectoryService` sobre `ILdapConnector`/Novell); o login de conta AD desde a etapa 9a. |
| 8h | Auth restante (register, forgot-password, reset-password, check-ad) | 4 (+ business-units em 8d) | ~370 no controller | `AuthController` l. 251-617; depende de `SmtpService` e `LdapService` | Telas públicas de cadastro (`frontend/src/pages/Register.tsx:86,161`). Requer SMTP e LDAP. **Portado (etapa 8b)** (`ContaPublicaService`). |
| 8i | Perfil (preferências e foto) | 4 | 391 | `ProfileController` 72 + `UserPreferencesService` 132 + `ProfilePhotoService` 187 | Escrita das tabelas que `/auth/me` já lê; usa upsert `onConflict().merge()` (seção 4.6). **Portado (etapa 6)** com as 6 rotas de preferências de tabela e filtros salvos (`ListPreferencesService`); a foto continua no banco. |
| 8j | Auditoria (consulta) | 1 | 179 | `AuditController` 120 + `AuditService` 59 | A escrita é pré-requisito transversal; falta só a tela de consulta. **Portado (etapa 8a)** (`AuditLogQueryService`). |
| 9a | Eventos de domínio (consulta) | 3 | 1.246 | `DomainEventsController` 94 + `DomainEventService` 275 + `DomainEventCatalog` 877 | A gravação (`recordEvent`) é pré-requisito; aqui ficam só as rotas de leitura. **Portado (etapa 7)** (`DomainEventQueryService`). |
| 9b | Integrações (Escopo Contratado) | 6 | 1.824 | `IntegracoesController` 194 + `IntegracaoEscopoService` 1.630 | Cria/atualiza clientes, projetos, contratos, localidades, cadastros, ativos e ciclos em transação. Exige todos os módulos anteriores. **Portado (etapa 9a)** (`IntegracaoEscopoService` + `IntegracaoQueryService`; ADR-024). |
| 9c | Webhooks | 12 | 1.379 | `WebhookController` 340 + 7 services Webhook* (1.039) | Consome `domain_events` (Outbox) com worker em background, HTTP de saída, HMAC e AES-GCM. Vem por último. **Portado (etapa 9b)** (rotas na Api; despachante no Worker; ADR-025). |

---

## 4. Particularidades MySQL que exigem cuidado na portabilidade

Busca feita em `services/*.ts`, `api/controllers/*.ts` e `api/middlewares/*.ts`, além de `config/db.ts`.
As linhas de módulos já portados (Auth, Clientes) aparecem marcadas com **(portado: conferir)**.

### 4.0 Padrões sem nenhuma ocorrência

Não há ocorrências de: `NOW()`, `CURRENT_TIMESTAMP`, `JSON_UNQUOTE`, `->>`, `ON DUPLICATE KEY`, `DATE_FORMAT`,
`DATE_SUB`, `TIMESTAMPDIFF`, `forShare`, `.returning(` nem `ER_DUP_ENTRY`/errno 1062. O "agora" do banco aparece só via
`db.fn.now()` e `CURDATE()` (seção 4.2).

### 4.1 Conexão, fuso horário e serialização de datas

| Arquivo:linha | O que faz no MySQL | Tradução recomendada |
|---|---|---|
| `config/db.ts:13` | `timezone: '-03:00'` no mysql2: um `Date` do JS é gravado/lido como horário -03:00 | SQL Server não tem fuso de sessão. Gerar o "agora" na aplicação com `TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")` (ou "E. South America Standard Time" no Windows) e gravar em `datetime2`. Não usar `GETDATE()`/`SYSDATETIME()`, que dependem do fuso do servidor. |
| `config/db.ts:19` | `SET time_zone = '-03:00'` em cada conexão (afeta `TIMESTAMP`, `CURDATE()` e `CURRENT_TIMESTAMP`) | Mesmo cuidado. Colunas `TIMESTAMP` do MySQL guardam UTC internamente e são convertidas pela sessão. Ao migrar os dados, converter para a hora local de SP para ficar igual às colunas `DATETIME`. |
| `database/migrations/20260617200000_convert_datetimes_utc_to_sp.ts` | Converteu as colunas `DATETIME` (created_at, updated_at, deleted_at, processed_at etc.) de UTC para SP | Os dados `DATETIME` já estão em hora local de SP. No .NET, manter `DateTime` local de SP (Kind Unspecified) ou usar `DateTimeOffset` com -03:00. |
| `config/db.ts` (sem `dateStrings`) | O mysql2 devolve DATE/DATETIME como `Date` do JS. O Express serializa em ISO UTC: a data `2026-06-01` vira `"2026-06-01T03:00:00.000Z"` e um DATETIME vira `"...Z"` | **Contrato com o front muda.** `DateOnly` sai como `"2026-06-01"` e `DateTime` Unspecified sai sem offset. Decidir por endpoint: serializar com offset (`DateTimeOffset`) ou ajustar o front. |
| `BaseInstaladaService.ts:886`, `:1520`, `:1603`; `CicloStateMachine.ts:243`; `IntegracaoEscopoService.ts:1080`, `:1538` | "Data de hoje" calculada com `new Date().toISOString().substring(0, 10)`, ou seja, a data **UTC**. Das 21h às 24h de SP, grava o dia seguinte | Usar `DateOnly.FromDateTime(agoraSP)`. Isso corrige o comportamento atual; avisar o negócio da diferença. **Corrigido no Node em 29/11** (`utils/saoPauloTime.ts`: `todaySaoPaulo`/`nowSaoPauloDateTime`), **menos o cancelamento** (`deleteCiclo`, `BaseInstaladaService.ts:1623`, ainda grava o dia UTC). No .NET, `IClock` = `SystemClock` sobre `TimeProvider` no fuso `America/Sao_Paulo` (etapa 6). |
| 71 ocorrências de `new Date()` em 22 arquivos | Timestamps gerados na aplicação e gravados via mysql2 (com -03:00) | Um serviço único de relógio (`TimeProvider`/`IClock`) que devolve hora de SP. |

### 4.2 Data/hora dentro do SQL

| Arquivo:linha | Trecho | Tradução recomendada |
|---|---|---|
| `AttachmentsService.ts:96` | `uploaded_at: db.fn.now()` | Valor vindo do relógio da aplicação (hora SP). **Portado (etapa 7):** `IClock.Now` em segundos inteiros (o `NOW()` sem fração) |
| `AttachmentsService.ts:160` | `deleted_at: db.fn.now()` (soft delete) | Idem (**portado**, etapa 7) |
| `FiliaisService.ts:218` | `deleted_at: db.fn.now()` (soft delete) | Idem |
| `ProfilePhotoService.ts:143` | `updated_at: db.fn.now()` dentro de `.merge()` | Idem |
| `UserPreferencesService.ts:111` | `updated_at: db.fn.now()` dentro de `.merge()` | Idem |
| `HomeService.ts:242` | `.where('data_fim', '>', db.raw('CURDATE()'))` | Parâmetro `DateOnly hojeSP` calculado em C#. Em SQL puro: `CAST(GETDATE() AS date)`, mas atenção ao fuso do servidor. **Portado (etapa 6):** `clock.Now.Date` (São Paulo) como parâmetro. |
| `HomeService.ts:243` | `db.raw("DATE_ADD(CURDATE(), INTERVAL 60 DAY)")` | `hojeSP.AddDays(60)` como parâmetro. Em SQL: `DATEADD(day, 60, ...)`. **Portado (etapa 6)** assim. |
| `DashboardService.ts:118` | `ROUND(AVG(... DATEDIFF(bic.data_fim, bic.data_inicio) ...), 1)` | **Duas armadilhas.** (1) O `DATEDIFF` do SQL Server tem outra assinatura e ordem: `DATEDIFF(day, bic.data_inicio, bic.data_fim)`; no EF use `EF.Functions.DateDiffDay(inicio, fim)`. (2) `AVG` de inteiro no SQL Server devolve **inteiro truncado**: faça `AVG(CAST(... AS decimal(10,2)))` ou `Average(x => (double)...)`. **Portado (etapa 6):** as datas dos ciclos encerrados vêm do banco e a média é calculada em C# com a precisão do MySQL (4 casas) e o `ROUND(..., 1)` "metade para longe do zero" (o `DateDiffDay` do EF não roda no InMemory dos testes). |

### 4.3 GROUP_CONCAT

| Arquivo:linha | Trecho | Tradução recomendada |
|---|---|---|
| `BaseInstaladaService.ts:582` | `GROUP_CONCAT(DISTINCT cl.cnpj ORDER BY cl.cnpj SEPARATOR ',') as cnpjs_raw` (em `listProjetosComAtivos`, l. 543). O resultado é quebrado com `split(',')` na l. 598 | `STRING_AGG(cnpj, ',') WITHIN GROUP (ORDER BY cnpj)` (SQL Server 2017+). `STRING_AGG` **não aceita DISTINCT**: deduplicar antes numa subconsulta (`SELECT DISTINCT projeto_id, cnpj`), ou buscar os pares distintos e montar a lista em C# (mais simples no EF). |
| `BaseInstaladaService.ts:583` | `GROUP_CONCAT(DISTINCT cl.razao_social ORDER BY cl.razao_social SEPARATOR ' \| ') as clientes_nomes` (separador: espaço, barra vertical, espaço) | Mesmo tratamento, com o mesmo separador. O MySQL corta o resultado em `group_concat_max_len` (1024 por padrão). O `STRING_AGG` não corta, mas o resultado fica limitado a 8000 bytes se a entrada não for `nvarchar(max)`: use `CAST(col AS nvarchar(max))`. |

### 4.4 JSON

| Arquivo:linha | Trecho | Tradução recomendada |
|---|---|---|
| `TransicaoController.ts:183` | `JSON_EXTRACT(csh.metadata_json, '$.cicloCodigo') as ciclo_codigo` | `JSON_VALUE(csh.metadata_json, '$.cicloCodigo')`. Diferença de saída: o `JSON_EXTRACT` do MySQL devolve o valor **com aspas JSON** (`"BI-2026-000001"`), o `JSON_VALUE` devolve sem aspas. Conferir o que o front exibe. |
| Colunas do tipo `json` no schema: `audit_logs.old_values`, `audit_logs.new_values`, `ciclo_status_history.metadata_json` (`database/schema/catalog.json`) | O mysql2 devolve colunas JSON já convertidas em objeto. Por isso há código defensivo `typeof x === 'string' ? JSON.parse(x) : x` (`BaseInstaladaService.ts:781-782`, `:1805-1806`; `AuditController.ts:76-96`) | No SQL Server elas viram `nvarchar(max)` (com `CHECK (ISJSON(col) = 1)`, se quiser) e chegam sempre como string. Mapear com value converter, `JsonDocument` ou `ToJson()` do EF e devolver **objeto** no JSON da API, como hoje. **Etapa 7:** a trilha do dossiê devolve `old_values`/`new_values` como objeto (`JsonElement`). **Etapa 8a:** `GET /api/audit-logs` também (`JsonNode`, com o "valor falso vira null" e o `JSON.parse` do texto JSON, como o AuditController). |
| Colunas texto com JSON serializado: `domain_events.payload_json/metadata_json` (`DomainEventService.ts:169-170`), `webhook_subscriptions.filter_json/headers_json/retry_strategy_json` (`WebhookSubscriptionService.ts:35,38,44`), `webhook_delivery_attempts.*_masked` (`WebhookDispatcherWorker.ts:272,274`) | `JSON.stringify` ao gravar e `JSON.parse` ao ler | Sem mudança de semântica: `nvarchar(max)` + `System.Text.Json`. |

### 4.5 Travas de linha (FOR UPDATE)

| Arquivo:linha | Trecho | Tradução recomendada |
|---|---|---|
| `BaseInstaladaService.ts:894` | **Portado (etapa 5):** conferência na transação + índice único filtrado (violação = o mesmo 409). Em `createCiclo` (transação na l. 889): `trx('base_instalada_ciclos').where({ ativo_id, situacao: 'ATIVO' }).whereNull('deleted_at').forUpdate().first()`, para impedir dois ciclos ativos para o mesmo ativo | `SELECT ... WITH (UPDLOCK, HOLDLOCK, ROWLOCK)` via `FromSql` dentro de transação. O `HOLDLOCK` é necessário porque a linha pode não existir (trava de intervalo). Rede de segurança: o índice único "um ciclo ativo por ativo" (seção 4.16) com captura de `SqlException` 2601/2627. |
| `BaseInstaladaService.ts:1646-1649` | **Portado (etapa 5) com SEQUENCE — ADR-019.** `generateCicloCodigo`: `SELECT COALESCE(MAX(CAST(SUBSTRING_INDEX(ciclo_codigo, '-', -1) AS UNSIGNED)), 0) + 1 ... FROM base_instalada_ciclos FOR UPDATE`, que trava a **tabela inteira** para gerar `BI-<ano>-<seq>` | Trocar por um `SEQUENCE` do SQL Server (`NEXT VALUE FOR seq_ciclo_codigo`), inicializado com o maior sufixo existente. Se mantiver o cálculo: `TRY_CAST(RIGHT(ciclo_codigo, CHARINDEX('-', REVERSE(ciclo_codigo)) - 1) AS bigint)` com `WITH (UPDLOCK, HOLDLOCK)`. Atenção: o MySQL converte texto não numérico em `CAST ... AS UNSIGNED` sem erro (ex.: o código temporário `INT-TMP-<uuid>`, `IntegracaoEscopoService.ts:1089,1546`), mas o `CAST` do SQL Server **falha**, por isso use `TRY_CAST`. Ver também a inconsistência 2 da seção 6. |

### 4.6 Upsert (onConflict/merge) e "buscar e inserir"

| Arquivo:linha | Trecho | Tradução recomendada |
|---|---|---|
| `ProfilePhotoService.ts:140-143` | `insert(...).onConflict('user_id').merge({...})` em `user_profile_photos` | `MERGE ... WITH (HOLDLOCK)` via SQL bruto, ou em transação: `FindAsync` e depois `Add`/atualizar com `SaveChanges`, capturando `SqlException` 2627/2601 para tentar de novo. **Portado (etapa 6):** busca e inclui/altera pela unidade de trabalho; corrida (dois envios simultâneos da mesma conta) = violação da chave primária → 409 com a mensagem da rota (ADR-020). Vale também para `user_preferences` e `user_table_preferences`. |
| `UserPreferencesService.ts:108-111` | `insert(...).onConflict('user_id').merge({...})` em `user_preferences` | Idem |
| `SmtpController.ts:62`, `SecurityController.ts:68`, `LdapController.ts:249` | Upsert manual em `system_configs` dentro de `db.transaction` (`first()` e depois `update` ou `insert`) | **Portado (etapa 8b):** `SystemConfigRepository.StageUpsertAsync` (busca e altera/inclui) dentro do `ExecuteInTransactionAsync`; corrida entre dois salvamentos da mesma chave nova = o índice único `system_configs_config_key_unique` recusa o segundo (409 com a mensagem da rota). |
| `IntegracaoEscopoService.ts:511-927` (`upsertCliente`, `upsertProjeto`, `upsertContrato`, `upsertLocalidade`, `upsertFabricante`, `upsertTecnologia`, `upsertTipoAtivo`, `upsertModelo`) | Busca e depois insere dentro da transação da importação | Manter a transação. No SQL Server, o isolamento padrão é READ COMMITTED (o InnoDB usa REPEATABLE READ): confiar nos índices únicos e tratar 2601/2627. **Portado (etapa 9a):** busca e inclui na transação do item (`IUnitOfWork`); violação do índice único = o item recusado com a mensagem genérica (ADR-012). |
| `RoleController.ts:117`, `:129` | `del()` + `insert(lista)` de `role_permissions` em transação | `ExecuteDeleteAsync` + `AddRange` na mesma transação. **Portado (etapa 8a):** as linhas do perfil (inclusive as excluídas logicamente) removidas e gravadas antes das inclusões, na transação do `IUnitOfWork`; tudo validado antes (o InMemory dos testes não tem transação). |

### 4.7 Funções de string e conversão

| Arquivo:linha | Trecho | Tradução recomendada |
|---|---|---|
| `TransicaoController.ts:182` | `CONCAT(IFNULL(u.nome, ''), ' (', IFNULL(u.username, ''), ')')` | `IFNULL` vira `ISNULL`/`COALESCE`; o `CONCAT` do SQL Server já trata NULL como vazio. Em LINQ: `$"{u.Name} ({u.Login})"`. **As colunas `u.nome`/`u.username` não existem em `users`** (seção 6, item 1). |
| `BaseInstaladaService.ts:1647` | `SUBSTRING_INDEX(...)`, `CAST(... AS UNSIGNED)` | Ver 4.5 (`SEQUENCE` ou `RIGHT`/`CHARINDEX`/`REVERSE` + `TRY_CAST(... AS bigint)`) |
| `IntegracaoEscopoService.ts:539`, `:696`, `:763`, `:807`, `:846`, `:895` | `whereRaw('LOWER(razao_social) = LOWER(?)')` / `LOWER(nome) = LOWER(?)` | Com collation CI no SQL Server basta `==` (o `LOWER` impede o uso do índice). Se a collation for CS, usar `EF.Functions.Collate(...)`. **Portado (etapa 9a)** com `==` (banco `Latin1_General_CI_AI` — README). |

### 4.8 LIMIT cru

| Arquivo:linha | Trecho | Tradução recomendada |
|---|---|---|
| `AtivosService.ts:119` (`listAtivos`) | Subconsulta escalar `(SELECT loc.nome ... ORDER BY bic.data_inicio DESC, bic.id DESC LIMIT 1) as localidade_atual_nome` | `SELECT TOP (1) ...` na subconsulta, ou `OUTER APPLY`. Em LINQ: `.OrderByDescending(...).ThenByDescending(...).Select(x => x.Nome).FirstOrDefault()` dentro da projeção (o EF gera `TOP(1)`/`OUTER APPLY`). **Portado (fase 4)** assim (`AtivoRepository.Project`). |
| `AtivosService.ts:139` (`getAtivoById`) | Mesma subconsulta | Idem (**portado**) |
| Geral: 45 `.limit()` e 18 `.offset()` | O Knex gera `LIMIT/OFFSET` | `Skip/Take` no EF vira `OFFSET ... FETCH`, que **exige ORDER BY**: garantir `OrderBy` determinístico em toda paginação. `.first()` (247 ocorrências) vira `TOP(1)`. |

### 4.9 Demais `db.raw`/`whereRaw` (portáveis, mas precisam ser reescritos em LINQ)

São 114 linhas com `db.raw`, `whereRaw` ou `orderByRaw`. As específicas de MySQL estão nas seções 4.2 a 4.8. As demais
são SQL padrão:

| Padrão | Ocorrências (arquivo:linha) | Tradução recomendada |
|---|---|---|
| Agregação condicional `SUM(CASE WHEN ...)`, `COUNT(DISTINCT CASE ...)` | `BaseInstaladaService.ts:488-496`, `:576-580`; `DashboardService.ts:113-120`; `DossieService.ts:209-215` | T-SQL aceita igual. Em LINQ: `g.Count(x => x.Status == "ATIVO")` / `g.Sum(x => cond ? 1 : 0)`. Para a consulta de KPIs do dashboard, avaliar `FromSql`. |
| `leftJoin(db.raw('tabela as x ON ... AND x.deleted_at IS NULL'))` | `BaseInstaladaService.ts:627-629`, `:719-722`, `:1936-1938`, `:1950-1952`; `DashboardService.ts:143`, `:152`, `:161`; `DossieService.ts:58`, `:178`; `LookupController.ts:35-36`, `:214-216` | LEFT JOIN com filtro de soft delete na condição. Em LINQ: `from x in ctx.X.Where(x => x.DeletedAt == null && ...).DefaultIfEmpty()`. Cuidado ao usar `HasQueryFilter` global: ele muda a semântica de navegações. |
| Subconsultas correlacionadas em `whereExists`/`whereNotExists` | `ApprovalService.ts:96`; `ClientesService.ts:96-97`, `:107-108` **(portado: conferir)**; `HomeService.ts:229-232`; `LocalidadesService.ts:95-99` | `.Any(...)` / `!.Any(...)` |
| Subconsultas `(SELECT COUNT(*) ...) as x` | `IntegracaoEscopoService.ts:1277-1278`, `:1374-1375`, `:1412-1415` | Projeção com `ctx.Ativos.Count(a => ...)` |
| `whereRaw('1 = 0')` (escopo vazio) | `DashboardService.ts:30`, `:40`; `DossieService.ts:12`; `HomeService.ts:108`; `OperationalQueryScopes.ts:46` | `.Where(_ => false)` ou retorno vazio antecipado |
| `COALESCE(u.name, 'Sistema')`, `COALESCE(x.nome, 'Sem ...')` | `BaseInstaladaService.ts:772`, `:1793`, `:1838`; `DashboardService.ts:136`, `:145`, `:154`, `:163` | `u.Name ?? "Sistema"` |
| Parâmetros em condição de join `db.raw('?', [x])` / literal `db.raw("'PENDENTE'")` | `BaseInstaladaService.ts:559-560`; `OperationalScopeService.ts:51-52`; `UserAccessService.ts:49-50`; `UserService.ts:87`; `RoleController.ts:64`; `ApprovalService.ts:320` | Condição composta no join LINQ |
| `COUNT(*) as total` / `MAX(...)` simples | `AttachmentsService.ts:185`; `WebhookDeliveryService.ts:185`; `DashboardService.ts:125`, `:130`, `:137`, `:146`, `:155`, `:164`; `DossieService.ts:93` | `GroupBy` + `Count()`/`Max()` |
| `orderByRaw('al.created_at ASC, al.id ASC')` | `BaseInstaladaService.ts:1841` | `OrderBy(...).ThenBy(...)` |
| Nome de tabela dinâmico `db(table).insert(...)` | `CadastrosAuxService.ts:147` (fabricantes, tecnologias e tipos de ativo pelo mesmo código) | **Portado (fase 3):** interface `ICadastroSimples` nas três entidades + consultas genéricas por tabela (`CadastroRepository`) |

### 4.10 `insert(...)` que usa o retorno `[id]`

O mysql2 devolve `[insertId]` no insert. No EF Core, a propriedade `Id` da entidade é preenchida depois do
`SaveChangesAsync()` (coluna `IDENTITY`). Quando o id é usado na mesma transação (ex.: código do ciclo derivado do id),
chamar `SaveChangesAsync` antes de usá-lo, dentro de `BeginTransactionAsync`. São 36 ocorrências:

| Arquivo:linha | Tabela |
|---|---|
| `ApprovalService.ts:13` | approval_requests |
| `AtivosService.ts:181` | ativos |
| `AttachmentsService.ts:84` | attachments |
| `AuthService.ts:145` (usa `Array.isArray(inserted) ? inserted[0] : inserted`, l. 153) **(portado: conferir)** | refresh_tokens |
| `AuthService.ts:287` (criação de usuário AD no login) **(portado: conferir)** | users |
| `BaseInstaladaService.ts:916` | base_instalada_ciclos |
| `CadastrosAuxService.ts:147` | tabela dinâmica (fabricantes, tecnologias, tipos_ativo) |
| `CadastrosAuxService.ts:493` | modelos_ativo |
| `ClientesService.ts:178` **(portado: conferir)** | clientes |
| `ContratosService.ts:154` | contratos |
| `FavoritesService.ts:87` | user_favorites |
| `FiliaisService.ts:122` | filiais |
| `IntegracaoEscopoService.ts:188` | integration_imports |
| `IntegracaoEscopoService.ts:435` | escopo_contratado_itens |
| `IntegracaoEscopoService.ts:568` | clientes |
| `IntegracaoEscopoService.ts:609` | projetos |
| `IntegracaoEscopoService.ts:659` | contratos |
| `IntegracaoEscopoService.ts:723` | localidades |
| `IntegracaoEscopoService.ts:775` | fabricantes |
| `IntegracaoEscopoService.ts:814` | tecnologias |
| `IntegracaoEscopoService.ts:853` | tipos_ativo |
| `IntegracaoEscopoService.ts:911` | modelos_ativo |
| `IntegracaoEscopoService.ts:1024` | ativos |
| `IntegracaoEscopoService.ts:1082` (o id vira `ciclo_codigo` na l. 1100-1101) | base_instalada_ciclos |
| `IntegracaoEscopoService.ts:1524` | ativos |
| `IntegracaoEscopoService.ts:1539` (o id vira `ciclo_codigo` na l. 1557-1558) | base_instalada_ciclos |
| `LocalidadesService.ts:181` | localidades |
| `ProjetosService.ts:135` | projetos |
| `UserAccessService.ts:249` | user_business_units |
| `UserService.ts:460` | user_business_units |
| `WebhookDeliveryService.ts:25` | webhook_deliveries |
| `WebhookSubscriptionService.ts:29` | webhook_subscriptions |
| `AuthController.ts:280` (register) | users |
| `BuController.ts:36` | business_units |
| `RoleController.ts:38` | roles |
| `UserController.ts:211` | users |

### 4.11 LIKE e collation

- São 122 linhas (125 usos do operador `'like'`) em 16 arquivos: `LookupController.ts` 32, `BaseInstaladaService.ts` 22,
  `AtivosService.ts` 11, `FiliaisService.ts` 11, `LocalidadesService.ts` 8, `ClientesService.ts` 7 **(portado: conferir)**,
  `IntegracaoEscopoService.ts` 7, `CadastrosAuxService.ts` 6, `ContratosService.ts` 5, `ProjetosService.ts` 5,
  `UserService.ts` 3, e 1 em cada um destes: `AuditController.ts`, `DomainEventService.ts`, `UserAccessService.ts`,
  `WebhookDeliveryService.ts`, `WebhookSubscriptionService.ts`.
- Exemplos: `AtivosService.ts:97-106` (`numero_serie`, `patrimonio`, busca geral), `LookupController.ts:42-47` e
  `:79-82` (razão social, nome fantasia, CNPJ), `IntegracaoEscopoService.ts:1262-1263` e `:1347-1351`.
- Todos usam `%${termo}%` **sem escapar** `%` e `_`. No SQL Server, `[` também é curinga em LIKE. Recomendação:
  `string.Contains(termo)` no EF Core (o provider escapa o parâmetro) ou `EF.Functions.Like(col, padrao, "\\")` com
  escape explícito.
- Collation: o schema MySQL usa `utf8mb4_0900_ai_ci` (40 ocorrências em `database/schema/catalog.json`), que **não
  diferencia maiúsculas nem acentos**. A collation padrão mais comum do SQL Server (`Latin1_General_CI_AS` /
  `SQL_Latin1_General_CP1_CI_AS`) **diferencia acentos**: "Sao Paulo" deixaria de achar "São Paulo". Para manter o
  comportamento, criar o banco (ou as colunas de texto pesquisáveis) com uma collation `_CI_AI`, por exemplo
  `Latin1_General_100_CI_AI`, e usar `nvarchar`.

### 4.12 Booleanos tinyint

| Padrão | Ocorrências | Tradução recomendada |
|---|---|---|
| Filtros `ativo: true` / `'ativo', true` | 53 em 8 arquivos: `ClientesService.ts` 20 **(portado: conferir)**, `UserAccessService.ts` 10, `IntegracaoEscopoService.ts` 8, `ProjetosService.ts` 6, `BaseInstaladaService.ts` 3, `OperationalScopeService.ts` 3, `OperationalValidationService.ts` 2, `LocalidadesService.ts` 1 | `bit` + `bool` no EF: `.Where(x => x.Ativo)` |
| Conversão `!!row.can_*` | `OperationalScopeService.ts:68-71`; `UserAccessService.ts:59-62`; `UserService.ts:103-106`; `RoleController.ts:90-93`, `:122-125`; `authMiddleware.ts:150-153` | Desnecessária com `bool` |
| `=== 1 \|\| === true` e conversão para `'SIM'`/`'NAO'` | `BaseInstaladaService.ts:38`, `:44` (toBool/SIM-NAO); `CicloStateMachine.ts:151` (`troca_tecnica`); `BaseInstaladaService.ts:1231` | Manter a conversão para `'SIM'`/`'NAO'` onde ela faz parte do contrato da API |
| SQL cru com `= 0` / parâmetro booleano | `BaseInstaladaService.ts:496` (`c.monitoramento = 0`); `BaseInstaladaService.ts:560` (`db.raw('?', [true])`) | Em LINQ: `!c.Monitoramento` / `cp.Ativo` |
| Saída JSON | O mysql2 devolve `tinyint(1)` como número **0/1**. Onde o código não converte, a API devolve 0/1 hoje | Com `bool`, o .NET devolve `true/false`. **Conferir no front** os campos repassados sem conversão (ex.: `ativo`, `is_active`, `monitoramento`). |

### 4.13 COUNT/SUM devolvidos como string e DECIMAL

- 35 chamadas `.count()`/`.countDistinct()` em 17 arquivos (ex.: `AtivosService.ts:113`, `ClientesService.ts:115`
  **(portado: conferir)**, `HomeService.ts:129-245`, `DashboardService.ts:85-105`). Todas são convertidas com `Number(...)`,
  porque o Knex tipa o resultado como `string | number`. No MySQL, `SUM`/`AVG`/`ROUND` sobre inteiros devolvem `DECIMAL`,
  que o mysql2 entrega como **string** (ex.: `BaseInstaladaService.ts:513-536`, `:601-605`;
  `DashboardService.ts:246-257`). No EF Core: `CountAsync()` devolve `int` e `Sum` devolve `int`/`decimal`, então as
  conversões somem.
- Colunas `DECIMAL(14,2)`: `base_instalada_ciclos.valor_amortizacao` e `saldo_residual`
  (`migrations/20260528170000_create_operational_foundation.ts:323,326`). O `config/db.ts` não liga `decimalNumbers`,
  então o mysql2 devolve esses valores como **string** (`"1500.00"`) nas rotas de ciclo. Em .NET, `decimal` sai como
  número (`1500.00`). **O contrato muda**: manter string via conversor JSON ou ajustar o front.
  `DashboardService.ts:256-257` já converte com `Number()`.

### 4.14 Erros MySQL tratados no código

| Arquivo:linha | Trecho | Tradução recomendada |
|---|---|---|
| `UserPreferencesService.ts:79-80` | **Etapa 6: não portado** (as tabelas vêm da migration do EF; o 503 `MIGRATION_PENDING` não existe no .NET). `isMissingTableError`: `code === 'ER_NO_SUCH_TABLE' \|\| errno === 1146`, usado em `UserPreferencesService.ts:97`, `:113` e `ProfilePhotoService.ts:120`, `:131`, `:145`, `:171`. Também afeta `/auth/me` **(portado: conferir)** | `SqlException.Number == 208` (Invalid object name). Melhor ainda: garantir as tabelas com migrations e remover o fallback. |
| `api/middlewares/errorHandler.ts:7`; `AuthController.ts:93` **(portado: conferir)** | Lista `DB_CODES` (`ECONNRESET`, `ETIMEDOUT`, `ECONNREFUSED`, `EPIPE`, `PROTOCOL_CONNECTION_LOST`, `ER_CON_COUNT_ERROR`, `ENOTFOUND`) para não expor erro de infraestrutura | Middleware de exceção que trata `SqlException`/`DbException`/`DbUpdateException` como 500 genérico. Para resiliência, `EnableRetryOnFailure` no provider SqlServer. |
| `api/utils/response.ts:28` | `isDriverError`: `sqlMessage`, `sqlState` ou `code` começando com `ER_`/`ECONN`/`ETIMEDOUT`/`PROTOCOL_` gera mensagem padrão | Mesmo critério com `SqlException` e `DbUpdateException`. |
| `ER_DUP_ENTRY` (ausente) | A unicidade é validada consultando antes de inserir: `AtivosService.ts:170,178,254,271`; `ClientesService.ts:402,510,585` **(portado: conferir)**; `ContratosService.ts:350`; `LocalidadesService.ts:178,245`; `ProjetosService.ts:435`; `UserService.ts:342,357`; `AuthController.ts:266`; `UserController.ts:179`. Há corrida entre a consulta e o insert | Manter a validação (dá a mensagem por campo) e capturar `SqlException` **2601/2627**, devolvendo a mesma resposta 400/409 com o `field`. **Etapa 8a:** `users_email_unique`, `users_login_unique` e `roles_name_unique` valem para a tabela inteira, mas o Node só confere os não excluídos (e o `RoleController.create` não confere nada): o .NET confere também os excluídos e responde o 400 com a mensagem da rota que o Node dá quando o banco recusa. |

### 4.15 Transações, isolamento e listas `IN`

- 15 chamadas `db.transaction(...)` em 11 arquivos (`ApprovalService`, `AuthService` x2 **(portado: conferir)**,
  `BaseInstaladaService` x2, `IntegracaoEscopoService` x2, `ProjetosService`, `UserAccessService`, `UserService` x2,
  `LdapController`, `RoleController`, `SecurityController`, `SmtpController`). O isolamento padrão do InnoDB é
  REPEATABLE READ; o do SQL Server é READ COMMITTED com locks de leitura. Recomenda-se ligar
  `READ_COMMITTED_SNAPSHOT` no banco para evitar bloqueios entre leitura e escrita, e proteger a unicidade com índices
  (4.5, 4.14, 4.16).
- 31 `whereIn`/`whereNotIn`, principalmente com `scope.allowedProjectIds` (`OperationalQueryScopes.ts:51`, `HomeService`).
  No EF Core 8+, `Contains` sobre uma lista vira `OPENJSON` (exige nível de compatibilidade 130 ou mais); sem isso, há o
  limite de 2100 parâmetros do SQL Server.

### 4.16 Observações de schema (fora dos services, mas afetam a lógica)

- **Unicidade só entre registros ativos.** O MySQL usa colunas geradas (`active_unique_key`, `single_active_cycle_key`,
  `active_link_key`, `active_loc_key`, `active_fav_key`) com `CASE WHEN deleted_at IS NULL ... THEN 1 ELSE NULL END` e
  índices únicos que as incluem. Exemplo: `ux_base_instalada_single_active_cycle (ativo_id, single_active_cycle_key)`.
  No SQL Server isso vira **índice único filtrado** (`WHERE deleted_at IS NULL AND situacao = 'ATIVO'`). O gerador
  `backend/src/database/schema/generators/mssql.ts` já trata esses casos (l. 201-209, 412-444) e gera
  `backend/src/database/schema/generated/mssql.sql`.
- `base_instalada_ciclos.ciclo_codigo` tem índice único (`base_instalada_ciclos_ciclo_codigo_unique`).
- BLOB: `user_profile_photos.content` (`mediumblob`) vira `varbinary(max)` / `byte[]`.
- Colunas `enum` (ex.: `users.auth_type`, `users.status`, `base_instalada_ciclos.situacao`) viram `nvarchar` + `CHECK`;
  no EF, string ou enum com `HasConversion<string>()`.

---

## 5. Outras dependências de infraestrutura

| Dependência | Origem no Node | Equivalente .NET sugerido |
|---|---|---|
| Upload de arquivos | `api/controllers/AttachmentsController.ts:12-17` (multer `memoryStorage`, campo `file`, limite 10 MB); `services/FileStorageService.ts` (disco local em `UPLOAD_DIR`, padrão `./uploads`, l. 7; grava com `writeFileSync` na l. 42; SHA-256 na l. 45; download com `createReadStream` na l. 61) | **Portado (etapa 7):** `[RequestSizeLimit(16 MB)]` + `[RequestFormLimits]` e leitura manual do formulário (`MulterSingleFile`, com as respostas do multer); porta `IFileStorage` (Core.Application) + `LocalFileStorage` (Core.Api) com `SHA256.HashData` e `FileStream`; **mesma variável `UPLOAD_DIR`, mesma estrutura de pastas e mesmo `storage_path`** (os arquivos que já existem são lidos sem conversão); `FileStreamResult` no download. |
| Foto de perfil | `services/ProfilePhotoService.ts` (data URL, máx. 200 KB na l. 12, gravada em BLOB nas l. 140-143) | `byte[]` em `varbinary(max)`; validar o tipo pela assinatura do arquivo. |
| LDAP / Active Directory | `services/LdapService.ts` (ldapjs + `tls`, 929 linhas); `api/controllers/LdapController.ts` (opções TLS nas l. 33-53: `ldap_tls_reject_unauthorized`, `ldap_tls_ca_pem`, `ldap_tls_server_name`, `ldap_tls_skip_hostname_check`); usado no login AD e em `check-ad` | **Portado (etapa 8b):** `Novell.Directory.Ldap.NETStandard` 4.0.0 (MIT, a mesma do techub-oe) atrás da porta `ILdapConnector` (`Api/Integration/NovellLdapConnector`); o certificado é conferido no callback com as opções de TLS do Node, igual em Windows e Linux (o `System.DirectoryServices.Protocols` não aceita callback no Linux). As regras (filtro, atributos do AD, escolha da entrada, mensagens) ficam no `LdapDirectoryService` (Application), testadas sem rede. **Desde a etapa 9a**, também o login de conta AD (`LdapDirectoryService.AuthenticateAsync` + `LdapDirectoryAuthenticator`). |
| SMTP / e-mail | `services/SmtpService.ts` (nodemailer; `createTransport` nas l. 91 e 122; `tls: { rejectUnauthorized: false }` na l. 96); usado por `ApprovalService`, `AuthController` (forgot-password) e `SmtpController` | **Portado (etapa 8b):** MailKit 4.18.2 (MIT) atrás da porta `IEmailTransport` (`Api/Integration/MailKitEmailTransport`); o `EmailService` (Application) lê `system_configs` com a reserva `SMTP_*` e grava `email_logs`. **O certificado é validado** (`SMTP_TLS_REJECT_UNAUTHORIZED=false` volta ao comportamento do Node) — ADR-023. |
| Worker de webhooks (Outbox) | `services/WebhookDispatcherWorker.ts` (`setInterval` com trava de sobreposição nas l. 24-32; ligado por `WEBHOOK_WORKER_ENABLED`, `WEBHOOK_WORKER_INTERVAL_MS`, `WEBHOOK_WORKER_BATCH_SIZE` nas l. 15, 21, 50; `start()` em `src/index.ts:42`). Lê `domain_events` com `status = 'RECORDED'` sem trava de linha (l. 83-92) | **Portado (etapa 9b):** `WebhookDispatcherWorker` (`BackgroundService` + `PeriodicTimer`) no `Techub.BaseInstalada.Worker`, com as mesmas variáveis; o ciclo é o `WebhookDispatcher` (Application). Reserva de cada entrega por `UPDATE ... WHERE id AND situação` com as linhas afetadas (`ExecuteUpdate`, o equivalente ao `UPDLOCK, READPAST` sem SQL cru): várias instâncias .NET não duplicam envio; desde a etapa 10b o Node usa o mesmo protocolo e os dois lados podem rodar juntos (ADR-027), com a recuperação das presas em IN_FLIGHT (`WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS`). |
| HTTP de saída + proteção SSRF | `services/WebhookHttpClientService.ts` (`fetch` na l. 71); `utils/ssrfGuard.ts:65` (`assertSafeTargetUrl`, usa `dns` + `net`), chamado em `WebhookSubscriptionService.ts:21,109` e `WebhookDispatcherWorker.ts:222` | **Portado (etapa 9b):** `WebhookHttpClient` (Application, sobre um `HttpClient`) + `SocketsHttpHandler.ConnectCallback` no Worker validando cada endereço no momento da conexão (DNS rebinding), sem proxy e — desde a etapa 10b, como o Node de 30/11 — sem seguir redirecionamento; `WebhookTargetGuard` com os bloqueios do Node e loopback/redes privadas/CGNAT (no Node também desde 30/11), liberáveis por `WEBHOOK_ALLOW_PRIVATE_TARGETS`/`WEBHOOK_ALLOWED_TARGET_NETWORKS`. Tempo limite por assinatura (`timeout_ms`). |
| Assinatura HMAC dos webhooks | `services/WebhookSignatureService.ts` (formato `sha256=<hex>`, comparação com `timingSafeEqual`) | **Portado (etapa 9b):** `WebhookSignature` (`HMACSHA256.HashData` + `CryptographicOperations.FixedTimeEquals`), mesmo formato — conferido com um vetor gerado no Node. |
| Criptografia de segredos de webhook | `services/WebhookSecretCryptoService.ts` (AES-256-GCM, IV de 12 bytes, tag de 16; formato gravado `iv_hex:authTag_hex:ciphertext_hex`; chave `WEBHOOK_ENCRYPTION_KEY` de 32 bytes em hex ou base64) | **Portado (etapa 9b):** `WebhookSecretCrypto` (`AesGcm`, tag de 16) com **exatamente** o mesmo formato e a mesma leitura da chave (hex de 64 ou base64 tolerante como o `Buffer.from`) — um segredo cifrado pelo `crypto` do Node é decifrado no teste, e o que o .NET grava o Node decifra. |
| PDF da DANFE e leitura do XML da NF-e | `services/DanfeService.ts` (pdfkit, `new PDFDocument` na l. 266; fast-xml-parser, `new XMLParser` na l. 131) | **Portado (etapa 7):** PDF sem biblioteca externa (`Techub.Core.Api.Pdf.PdfPage`: uma página, Helvetica padrão com as larguras do AFM, FlateDecode do .NET; QuestPDF e iText vetados pela licença comercial; PDFsharp dispensado — ADR-021). XML: `XmlReader` com DTD proibida e sem resolvedor (XXE), montando a mesma árvore do fast-xml-parser (`FastXmlTree`). |
| Rate limit em memória | `api/middlewares/httpSecurity.ts` (`Map` na l. 14; middleware na l. 171 desde 30/11; limites `rateLimitMax`/`rateLimitWindowMs` e `authRateLimitMax`/`authRateLimitWindowMs` do `env`; `trust proxy` no `app.ts`) | **Portado (etapa 9a):** middleware próprio no Core.Api (`RateLimitMiddleware`, a mesma janela fixa e as mesmas chaves do Node — o `RateLimiter` do ASP.NET Core não reproduz as chaves por caminho, a resposta nem o `Retry-After`) + `TrustProxySetting` (`TRUST_PROXY`). Em memória por instância, como o Node. |
| Hash de senha | bcrypt (`AuthController.ts`, `UserController.ts`, `PasswordChangeService.ts`) | `BCrypt.Net-Next` (compatível com os hashes `$2a$`/`$2b$` existentes). O refresh token deixou o bcrypt em 27/11: `sha256:` + hex do SHA-256 do token inteiro (`hashRefreshToken`), igual nos dois backends. |
| JWT | jsonwebtoken (`AuthService.ts:108,121`; `authMiddleware.ts:39`) | `Microsoft.AspNetCore.Authentication.JwtBearer`. Já é necessário para o Auth portado. |
| Contexto da requisição (requestId/correlationId) | `utils/requestContext.ts` (`AsyncLocalStorage`), devolvido em `metadata` por `api/utils/response.ts` (`sendSuccess`/`sendError`) | Middleware que gera os ids e os guarda em `HttpContext.Items`/`Activity`, com o mesmo envelope `{ success, message, data, metadata }`. |
| CORS, cabeçalhos de segurança, validação de Content-Type, limite do JSON | `api/middlewares/httpSecurity.ts`; `app.ts:17-21` | `UseCors`, middleware de cabeçalhos, filtro de Content-Type e `KestrelServerOptions.Limits.MaxRequestBodySize`. |

---

## 6. Inconsistências encontradas no código Node

1. **Colunas inexistentes em `getStatusHistory`.** `TransicaoController.ts:182` monta
   `CONCAT(IFNULL(u.nome, ''), ' (', IFNULL(u.username, ''), ')')`, mas `users` tem `name` e `login`, e não
   `nome`/`username` (migração `20260525123900_create_initial_schema.ts:36-47` e `schema/catalog.json`). No MySQL,
   `GET /api/v1/base-instalada/:id/status-history` deve falhar com erro de coluna desconhecida e cair no catch (500).
   Na portabilidade, usar `name`/`login` e confirmar com quem mantém o front. **Corrigido no Node em 27/11 e portado assim
   na etapa 5** (`CicloRepository.ListStatusHistoryAsync`: "nome (login)", " ()" sem autor).
2. **Duas regras para gerar `ciclo_codigo`.** A criação manual usa `MAX(sufixo) + 1` com `FOR UPDATE` na tabela inteira
   (`BaseInstaladaService.ts:1644-1652`). A integração grava um código temporário `INT-TMP-<uuid>` e depois troca por
   `BI-<ano>-<id>` (`IntegracaoEscopoService.ts:1089,1100-1101,1546,1557-1558`). O sufixo não reinicia a cada ano. Com o
   índice único em `ciclo_codigo`, convém unificar numa `SEQUENCE` no .NET. **Feito na etapa 5** (ADR-019): SEQUENCE
   `dbo.seq_base_instalada_ciclo_codigo` atrás da porta `ICicloCodigoGenerator`; a integração, quando for portada, usa a mesma
   porta; a carga inicializa a SEQUENCE com `docs/carga-ciclo-codigo.sql`.
3. **Aliases e rotas que apontam para o mesmo handler (não são duplicatas exatas).** `POST /api/auth/refresh` e
   `/api/v1/auth/refresh`; `POST /api/auth/active-business-unit` e `/api/v1/auth/active-business-unit`; `GET /api/health`
   e `/api/v1/health`. Há também 11 pares PUT/PATCH com o mesmo handler: o PATCH **não** é atualização parcial distinta.
   Nenhum par método + rota se repete.
4. **Nenhum controller ou método sem rota.** Os 168 métodos públicos dos 29 controllers estão roteados. Em compensação,
   `services/OperationalQueryScopes.ts` e `services/OperationalValidationService.ts` não são importados por nenhum código
   de produção, só por `tests/integration/operational-scope.test.ts`. O `HomeService` tem sua própria cópia privada de
   `applyProjectScope` (l. 99).
5. **Endpoint público inline.** `GET /api/auth/business-units` (`routes/index.ts:46-53`) consulta o banco direto na rota,
   sem autenticação, devolve todas as BUs não excluídas e usa outro formato de resposta (`{ success, data }`, sem
   `message`/`metadata`). Em erro, devolve `err.message` cru, o que pode expor texto do banco. **Portado na etapa 8a** no mesmo formato, com
   o erro trocado pela mensagem fixa "Erro ao carregar Business Units." (itens 59 e 61).
6. **Envelope de resposta fora do padrão** `sendSuccess`/`sendError` (`api/utils/response.ts`). Usam `res.json(...)`
   direto: `TransicaoController` (14 ocorrências), `DanfeController` (13), `DossieController` (10), `AuthController` (5)
   e `WebhookController` (1). No .NET, replicar o formato de cada endpoint ou alinhar com o front. **Etapa 5:** as 3 rotas do
   `TransicaoController` reproduzem o formato (`{ success, data }` / `{ success: false, message }`, sem `metadata`); as recusas de
   autenticação/BU/permissão continuam no envelope, como os middlewares do Node. **Etapa 7:** `DanfeController` (`{ success, data }` /
   `{ success: false, message }` e o PDF) e `DossieController` (`{ data }` / `{ error }`) também reproduzem o formato. **Etapa 9b:** a inclusão de assinatura do
   `WebhookController` (`201 { success, data }`) também.
7. **Autorização heterogênea.** `lookups/fabricantes`, `lookups/tecnologias` e `lookups/tipos-ativo` exigem
   `ativos:read`, e não a permissão do próprio cadastro, enquanto `lookups/modelos-ativo` exige `modelos_ativo:read`.
   `danfe/parse`, `danfe/preview`, `home` e `favorites` exigem só auth + BU ativa. `lookups/areas`, `cargos` e
   `departamentos` exigem só auth. As rotas `/api/v1/admin/...` usam o esquema legado `authorizePermission`, e não o de
   BU ativa. **Decisão do usuário (fase 2): os lookups mantêm exatamente as permissões atuais do Node**, mesmo as
   incoerentes (ver `decisoes.md`, ADR-014).
8. **Comentário desatualizado.** `AttachmentsController.ts:23` documenta `POST /v1/ciclos/:cicloId/attachments`, mas a rota
   real é `/api/v1/base-instalada/:cicloId/attachments`.
9. **Rota fora do bloco.** `GET /api/v1/base-instalada/:id/historico` está registrada na l. 233 de `routes/index.ts`, longe
   do bloco de Base Instalada (l. 189-203). Não gera conflito no Express, mas é fácil de esquecer ao portar.
10. **Precedência de rotas.** No Express, a ordem de registro protege rotas literais como
    `/v1/base-instalada/projetos-ativos` e `/v1/projetos/:id/clientes` contra `/:id`. No ASP.NET Core, segmentos literais
    já têm precedência; mesmo assim, restrinja os parâmetros (`{id:int}`) para manter o comportamento.
11. **Projetos: a versão nunca chega ao service (fase 3).** `ProjetosController.updateProjeto` monta o payload só com os
    campos do formulário e descarta `version`; `versionedUpdate(..., (payload as any).version, ...)` recebe sempre
    `undefined` e grava sem conferir — o 409 `CONCURRENCY_CONFLICT` nunca acontece em Projetos, embora a tela envie a versão.
    Contratos repassa `req.body` inteiro e funciona. O .NET confere a versão em Projetos (ADR-012). **Corrigido no Node em
    27/11** (o controller passou a repassar `version`); hoje os dois conferem.
12. **Datas viram `{}` no `data` dos eventos (fase 3).** `sanitizeValue` (`utils/sensitiveData.ts`) trata todo objeto pelo
    `Object.entries`; um `Date` não tem chaves enumeráveis e sai `{}`. Afeta os retratos com datas (`projetoDataInicio`,
    `contratoDataFim`, ciclos…) e o `oldValue` das mudanças de datas lidas do banco. O .NET grava o texto ISO UTC
    (o `Date.toJSON()` que o Node pretendia).
13. **Mudança falsa de data nos eventos `*.alterado` (fase 3).** `computeFieldChanges(..., { dateFields })` compara
    `new Date(valor).getTime()`: a data do banco é meia-noite de −03:00 (`T03:00Z`) e o texto da tela "AAAA-MM-DD" é
    meia-noite UTC — toda gravação que reenvia a mesma data acusa `data_inicio`/`data_fim` alterados em `projeto.alterado` e
    `contrato.alterado`. O .NET compara a data de calendário. **Itens 12 e 13 corrigidos no Node em 27/11** (Date vira ISO no
    `sensitiveData.ts`, na trilha e nos eventos; `dateFields` comparados por dia de calendário): hoje os dois fazem igual.
14. **Modelos de ativo: unicidade do service × índice do banco (fase 3).** O service recusava nome repetido por
    (BU, fabricante, nome), mas o índice único `ux_modelos_ativo_bu_nome_active` é (BU, nome, ativo): o mesmo nome em
    fabricantes diferentes passava na validação e estourava no banco. **Corrigido no Node em 27/11 e no .NET na fase 4:**
    unicidade por (BU, nome) entre não excluídos, 400 "Já existe um modelo com este nome nesta Business Unit." no campo `nome`;
    trocar só o fabricante não confere a unicidade (não muda nada para o índice).
15. **Escopo por projeto incompleto (fase 3, mantido).** `listProjetos` não aplica o PROJECT_RESTRICTED (lista todos os
    projetos da BU) e `lookups/contratos` também não; os demais pontos de Projetos/Contratos aplicam. Reproduzido como está.
16. **Eventos `*.criado` do catálogo que ninguém emite (fase 3, mantido).** `projeto.criado`, `contrato.criado`,
    `fabricante.criado`, `tecnologia.criada` e `tipo_ativo.criado` estão no catálogo, mas as inclusões não os gravam
    (só `modelo_ativo.criado` é emitido). Reproduzido.
17. **Duas leituras de id de rota (fase 3, mantido).** Cadastros e Projetos usam `parseId` (`parseInt`; inválido = 400
    "ID inválido."; "12abc" vale 12); Clientes e Contratos usam `Number(...)` (inválido = 404 "não encontrado"). O .NET
    reproduz cada uma (`RouteIds`). Fase 4: Ativos usa `parseId`; Localidades e Filiais, `Number(...)`.
18. **Ativos: o controller descartava `numero_serie_logico` e `version` (fase 4).** `createAtivo`/`updateAtivo` montavam o
    payload sem esses campos: o número de série lógico digitado na tela nunca era gravado (só a importação gravava) e o
    conflito de edição nunca era detectado. **Corrigido no Node em 27/11**; o .NET já nasce gravando e conferindo.
19. **CSV da importação: o exceljs converte o texto (fase 4).** O leitor de CSV do exceljs transformava texto com cara de
    número ou data ("000123" → "123", "1e3" → "1000", só espaços → "0"). **Corrigido no Node na etapa 5** (CSV lido como
    texto puro); o .NET já mantinha o texto digitado. Hoje iguais.
20. **Importação: prévia × gravação no casamento do modelo (fase 4).** A prévia aceitava modelo INATIVO e a gravação procurava
    o modelo de novo (`find`), e a linha NOVA com modelo inativo virava falha só na gravação. **Corrigido no Node na etapa 5 e
    no .NET:** a prévia marca INCONSISTENTE com `Modelo "<texto da planilha>" está inativo.`, a linha leva `modeloId` (chave
    depois de `dados`) e a gravação usa exatamente esse modelo.
21. **Nome do arquivo com acento na importação (fase 4).** O multer lia o `filename` como latin1 ("ImportaÃ§Ã£o.xlsx").
    **Corrigido no Node na etapa 5** (UTF-8, como o ASP.NET Core). Hoje iguais.
22. **Localidades: alteração (fase 4).** `nome: null` quebrava no `.trim()` (500) e `tipo_localidade` fora do enum caía no erro do
    banco (500). **Corrigido no Node na etapa 5 e no .NET:** 400 "Nome é obrigatório." (`nome`) e 400 "Tipo de localidade
    inválido." (`tipo_localidade`; null e "" também).
23. **Filiais: código só com espaços na alteração (fase 4).** Gravava `""`. **Corrigido no Node na etapa 5 e no .NET:** código
    enviado vazio ou só com espaços = 400 "Código é obrigatório." no campo `codigo`.
24. **Eventos do catálogo que ninguém emite (fase 4, mantido).** `filial.criada` e `ativo.baixado` estão no catálogo, mas a
    inclusão de filial e a baixa de ativo não gravam evento (a exclusão de localidade também não). Reproduzido.
25. **Unicidade do ativo com o texto original (fase 4, mantido).** Na inclusão, série e patrimônio são conferidos com o valor
    como veio (" SN-1") e gravados aparados ("SN-1"). Reproduzido (no SQL Server a comparação ignora espaços à direita).
26. **Cancelamento ainda grava o dia UTC (etapa 6).** `deleteCiclo` (`BaseInstaladaService.ts:1623`) gravava
    `data_fim: now.toISOString().substring(0, 10)`. **Corrigido no Node em 30/11** (`todaySaoPaulo(now)`); o .NET já gravava o dia de
    São Paulo. Hoje iguais.
27. **Ano do código do ciclo pelo fuso do servidor (etapa 6).** `generateCicloCodigo` usava `new Date().getFullYear()`. **Corrigido no
    Node em 30/11** (`cicloCodigoYear()`, também no `IntegracaoEscopoService`); o .NET já usava o ano de São Paulo. Hoje iguais.
28. **Motivo longo no lote vira uma falha por ciclo (etapa 6).** **Corrigido no Node em 30/11 e no .NET na etapa 7:** motivo aparado
    acima de 500 = 400 no campo `motivoEncerramento`, antes de tentar os ciclos.
29. **Trilha e evento com o motivo sem aparar (etapa 6).** **Corrigido no Node em 30/11 e no .NET na etapa 7:** trilha e evento
    `ciclo.encerrado` com o motivo aparado.
30. **Escopo por projeto diferente entre a Início e o dashboard (etapa 6).** **Corrigido no Node em 30/11 e no .NET na etapa 7:** a
    Início conta os ciclos sem projeto no acesso restrito (`whereIn ... orWhereNull`), como o dashboard e a listagem. O dossiê seguiu em 30/11
    (item 37; no .NET desde a etapa 8b).
31. **Filtro `data_fim` do dashboard compara a data de início (etapa 6, mantido).** `DashboardService.ts:51`:
    `where('bic.data_inicio', '<=', filters.data_fim)` — o "fim" filtra pelo início do ciclo. Reproduzido; confirmar com o negócio.
32. **Favoritos sem validação de tipo e tamanho (etapa 6).** **Corrigido no Node em 30/11** (`validateFavoritePayload`) **e no .NET
    na etapa 7:** 400 no campo (`type`, `key`, `label`, `route`, `icon`, `moduleName`, `sortOrder`), com as mensagens do Node.
33. **DANFE: `xml` que não é texto derruba o servidor (etapa 7 — segurança, corrigido no .NET).** `parseNfe`/`previewDanfe`
    (`DanfeController.ts:76` e `:104`) chamam `xml.trim()` **antes do `try`**; com `{"xml": 5}` (ou objeto/lista) o `TypeError` rejeita a
    promessa do handler, o Express 4 não a trata, o Node a transforma em `uncaughtException` e o `process.on('uncaughtException')` do
    `index.ts` chama `process.exit(1)`: qualquer usuário autenticado com BU ativa derruba a API. O .NET responde 400 "XML da NF-e é
    obrigatório." (ADR-012/ADR-021). Sugerido no Node: `typeof xml !== 'string' || !xml.trim()` (ou mover para dentro do `try`).
34. **DANFE: XML com DTD aceito (etapa 7 — segurança, corrigido no .NET).** O fast-xml-parser (`DanfeService.ts:131`) processa
    `<!DOCTYPE>` e expande entidades internas (não busca recurso externo). O .NET proíbe DTD (400 "XML inválido ou mal-formado.").
    Sugerido no Node: `processEntities: false` ou recusar `<!DOCTYPE`.
35. **Anexos: erros do multer viram 500 genérico (etapa 7). Corrigido no Node em 30/11 e no .NET na etapa 8b** (400 `VALIDATION_ERROR` no campo
    `file`: "Arquivo excede o tamanho máximo de 10 MB.", "Envie um único arquivo no campo \"file\".", "Não foi possível receber o arquivo."). Texto da
    etapa 7: `uploadMiddleware` (`AttachmentsController.ts:17`, usado
    direto em `routes/index.ts:281`) não trata o erro do multer: arquivo acima de 10 MB, arquivo em outro campo ou dois arquivos vão
    para o `errorHandler` global → 500 "Erro interno no servidor. Tente novamente." (o esperado seria 400, como a importação de ativos
    faz com o `importUpload`). A conferência de tamanho do service (`AttachmentsService.ts:64`, 400 "Arquivo excede o tamanho máximo de
    10 MB.") nunca é alcançada. Reproduzido.
36. **Anexos: nome do arquivo em latin1 (etapa 7). Corrigido no Node em 30/11 (`originalNameUtf8`) e no .NET na etapa 8b** (a emulação do
    `MulterSingleFile.OriginalName` foi desfeita; ver o item 79 sobre o `filename*`). Texto da etapa 7: `AttachmentsController.ts:40` grava `req.file.originalname` sem a
    conversão latin1 → UTF-8 que a importação de ativos ganhou na etapa 5: "Relatório.pdf" é gravado "RelatÃ³rio.pdf" (e baixado com
    esse nome). Reproduzido no .NET em um ponto só (`MulterSingleFile.OriginalName`). Sugerido no Node:
    `Buffer.from(originalname, 'latin1').toString('utf8')`.
37. **Anexos e eventos por agregado sem escopo por projeto (etapa 7). Corrigido no Node em 30/11 e no .NET na etapa 8b** (anexos:
    `assertCicloAccess`/`getForCiclo`; eventos por agregado: o escopo da listagem; dossiê: ciclos sem projeto no acesso restrito). Texto da etapa 7: As 4 rotas de anexos não conferem o
    PROJECT_RESTRICTED (o upload só confere o ciclo na BU, `AttachmentsService.ts:69-75`); download e remoção acham o anexo só pelo id na
    BU e ignoram o `:cicloId` da rota (`AttachmentsService.ts:149-158`). `GET /domain-events/entity/:type/:id`
    (`DomainEventsController.ts:88`) também não aplica o escopo (a listagem e o detalhe aplicam) e devolve o payload sem mascarar de novo.
    Um usuário restrito a projetos vê anexos e eventos de ciclos de outros projetos da mesma BU. Reproduzido; **sugerido corrigir no
    Node** (risco de confidencialidade). O dossiê usa `whereIn` sem os ciclos sem projeto (`DossieService.ts:13`), diferente da
    listagem e da Início — reproduzido.
38. **Detalhe do evento sem BU visível de qualquer BU (etapa 7, reproduzido — continua assim no Node de 30/11).** `getById` (`DomainEventsController.ts:57`) só recusa
    evento de outra BU quando `business_unit_id` está preenchido: eventos sem BU (ex.: aprovações) aparecem para quem tem
    `eventos_dominio:read` em qualquer BU. Reproduzido.
39. **Id que não é número vai para o SQL (etapa 7). Corrigido no Node em 30/11** (anexos: 404; eventos por agregado: `[]`) — hoje iguais. Texto da
    etapa 7: `Number(req.params.cicloId)` (`AttachmentsController.ts:28`, `:57`) e
    `Number(aggregateId)` (`DomainEventsController.ts:88`) passam `NaN` ao Knex, que gera `= NaN` → erro do MySQL → 500 (nos eventos,
    com o texto e o código do driver, `DomainEventsController.ts:42`, `:91`). O .NET trata como "não encontrado" (ADR-001/ADR-012).
40. **Upload grava o arquivo antes do registro (etapa 7). Corrigido no Node em 30/11 e no .NET na etapa 8b** (falha no registro apaga o arquivo
    em melhor esforço e o erro segue). Texto da etapa 7: `AttachmentsService.ts:82-99`: falha no `insert` (ex.: nome
    com mais de 255 caracteres) deixa o arquivo órfão no disco. Reproduzido.
41. **Último quadro dos totais do DANFE sai da página (etapa 7). Corrigido no Node em 30/11 e no .NET na etapa 8b** (largura `totRem`; o quadro
    termina na margem direita). Texto da etapa 7: `DanfeService.ts:464`: a largura do último quadro é
    `totRem + totW` (187,28 pt) em vez de `totRem`, e ele passa da margem direita (de 480 a 667 pt numa página de 595 pt). Reproduzido
    (é o layout do Node).

**Etapa 8a (administração de acesso).** Os itens 42 a 61 foram achados ao portar `UserController`, `UserService`, `UserAccessService`,
`RoleController`, `BuController`, `AuditController` e o `authorizePermission`. **Só o item 52 foi corrigido no .NET** (segurança, ADR-022); os
demais estão reproduzidos e com a correção sugerida para o Node. **Etapa 9a:** o Node corrigiu em 30/11 todos os itens de 42 a 61, menos o 50
(`etapa8a-correcoes.test.ts`); o .NET acompanhou (ADR-024) — hoje iguais.

42. **PATCH `/users/:id`: as cinco chaves sempre presentes (reproduzido).** *(Corrigido no Node em 30/11 e no .NET na etapa 9a — hoje iguais.)* `UserController.ts:41-48` destrutura `{ name, email, login,
    department, position }` e repassa o objeto literal com as cinco chaves (valor `undefined` quando não vieram); o `UserService.updateProfile`
    decide pelo `hasOwnProperty` (`UserService.ts:321-375`), que é sempre verdadeiro. Efeitos: conta de rede (AD) **nunca** pode ser alterada
    (sempre 400 "Usuários AD permitem apenas alterações de vínculos e permissões."), nem só departamento e cargo, que é o que a tela envia para AD
    (`frontend/src/components/UserAccessDrawer.tsx:795-797`) — e mesmo que passasse, o ramo AD faz `return` sem gravar; na conta local, nome,
    e-mail ou login não enviados dão "obrigatório" e departamento/cargo não enviados são apagados. Sugerido: repassar só as chaves presentes no
    `req.body` e, para AD, gravar departamento e cargo.
43. **`accessMode` fora da lista grava projetos sem validar (reproduzido).** *(Corrigido no Node em 30/11 e no .NET na etapa 9a — hoje iguais.)* `UserAccessService.ts:196` só valida os projetos com
    `accessMode === 'PROJECT_RESTRICTED'` exato e `:279` trata qualquer valor diferente de `'GLOBAL_BU'` como restrito: "project_restricted",
    `null` ou ausente gravam os `projectIds` do corpo como PROJECT_RESTRICTED sem conferir existência, situação nem BU (projeto de outra BU é
    aceito — o escopo operacional o ignora depois); sem `projectIds`, nenhuma linha (vira GLOBAL_BU pela regra de compatibilidade). Sugerido:
    recusar `accessMode` fora de GLOBAL_BU/PROJECT_RESTRICTED (400).
44. **Cadastro de usuário sem transação (corrigido no .NET pela regra de atomicidade, ADR-012).** *(Corrigido no Node em 30/11 e no .NET na etapa 9a — hoje iguais.)* `UserController.ts:212-237` grava o usuário,
    marca a senha provisória e depois os vínculos: BU/perfil inexistente, BU repetida ou id NaN em `businessUnits` deixa o usuário gravado
    (ATIVO, com senha provisória e sem trilha) e responde 400 "Erro ao criar usuário.". O .NET confere os vínculos antes e grava tudo numa
    transação; a resposta é a mesma.
45. **Unicidade de e-mail/login só entre os não excluídos (reproduzido).** *(Corrigido no Node em 30/11 e no .NET na etapa 9a — hoje iguais.)* `UserController.ts:172-177` e `UserService.ts:344-366` conferem só
    `deleted_at IS NULL`, mas `users_email_unique`/`users_login_unique` valem para a tabela inteira: e-mail ou login de um usuário excluído passa
    na conferência e o banco recusa → 400 genérico ("Erro ao criar usuário." / "Erro ao atualizar perfil do usuário."), sem dizer o motivo.
    Sugerido: mensagem própria (ou índices filtrados por `deleted_at`).
46. **Nome de perfil sem conferência (reproduzido).** *(Corrigido no Node em 30/11 e no .NET na etapa 9a — hoje iguais.)* `RoleController.ts:38` insere sem conferir; `roles_name_unique` (tabela inteira, e a
    exclusão de perfil é lógica) → nome repetido ou de perfil excluído = 400 "Erro ao criar perfil."; o nome de um perfil excluído nunca mais pode
    ser usado.
47. **Troca da matriz sem conferir o perfil (reproduzido).** *(Corrigido no Node em 30/11 e no .NET na etapa 9a — hoje iguais.)* `RoleController.ts:116-130` usa o `:id` da rota como texto, sem conferir se o perfil
    existe ou está excluído: perfil excluído pode ser alterado; `PUT /roles/5abc/permissions` com `[]` apaga as permissões do perfil 5 (o MySQL
    converte "5abc" em 5 no `WHERE`) e responde sucesso; perfil inexistente com `[]` responde sucesso. Também não há proteção da matriz do
    perfil Administrador (id 1). Sugerido: `parseId` + perfil não excluído (404).
48. **Matriz sem `role_id` duplica módulos (reproduzido).** *(Corrigido no Node em 30/11 e no .NET na etapa 9a — hoje iguais.)* `RoleController.ts:59-76`: sem `role_id` (ou 0/NaN) o LEFT JOIN não filtra o perfil e
    devolve uma linha por perfil que tem a permissão; e não filtra `rp.deleted_at`. A tela sempre envia `role_id`.
49. **Paginação das listas administrativas (reproduzido, mensagem trocada).** *(Corrigido no Node em 30/11 e no .NET na etapa 9a — hoje iguais.)* `UserService.ts:290-293` não ordena (ordem do MySQL) e
    `AuditController.ts:55` ordena só por `created_at`; nenhum dos dois tem teto de `limit` (`?limit=1000000` carrega tudo). No
    `AuditController.ts:12-14`, `page=0` gera offset negativo e o Knex 3 lança "A non-negative integer must be provided to offset.", repassado no
    400; `limit=abc` = sem LIMIT (todas as linhas da trilha) e `limit: null` no JSON; `limit=0` = nenhuma linha. O .NET ordena pelo id e troca a
    mensagem técnica pela da rota (ADR-012); o resto é igual. Sugerido: padrão/teto para `page` e `limit`.
50. **Consulta da trilha (reproduzido).** *(Continua assim no Node de 30/11 — reproduzido.)* `AuditController.ts:17` não filtra a BU (o administrador de uma BU vê a trilha de todas, como o
    `authorizePermission` permite) e `:61-73` faz duas consultas por linha para os nomes (o .NET busca em lote).
51. **Situação e vínculo sem proteção do `master` e de si mesmo (reproduzido — risco de bloqueio).** *(Corrigido no Node em 30/11 e no .NET na etapa 9a — hoje iguais.)* A exclusão protege o `master` e o próprio
    usuário (`UserService.ts:513`), mas `updateStatus` (`UserService.ts:403-428`) deixa bloquear/inativar a si mesmo e o `master`, e
    `assignBusinessUnits` (`UserService.ts:487-503`) devolve qualquer usuário — inclusive o `master` e o próprio administrador — a PENDENTE,
    encerrando as sessões: qualquer usuário com `usuarios:update` pode trancar a conta `master` para fora. Sugerido: a mesma proteção da exclusão.
52. **Segurança: vínculo removido continua autorizando as rotas administrativas (CORRIGIDO no .NET — ADR-022).** *(Corrigido também no Node em 30/11 — hoje iguais.)* `authMiddleware.ts:88-93`
    (sem cabeçalho: perfil "Administrador" e vínculo sem `deleted_at`), `:113-115` (com cabeçalho: vínculo sem `deleted_at`) e `:140-142`
    (`role_permissions` sem `deleted_at`). Cenário: o administrador A é removido de todas as BUs pelo PUT `/api/v1/admin/users/A/access` (exclusão
    lógica; A continua ATIVO e com a sessão aberta, porque o `updateAccess` não muda a situação nem encerra sessões); A chama `GET /api/users` sem o
    cabeçalho e passa como "Administrador global" — pode listar, criar e alterar usuários, perfis, BUs, configurações e devolver o próprio acesso.
    Com o cabeçalho da BU removida, também passa. O .NET só aceita o vínculo ativo (vínculo, BU e perfil não excluídos) e a linha de permissão não
    excluída. Sugerido no Node: `whereNull('deleted_at')` (e as junções com BU e perfil não excluídos) nas três consultas.
53. **Login `master` editável (reproduzido — risco).** *(Corrigido no Node em 30/11 e no .NET na etapa 9a — hoje iguais.)* O atalho `req.user.login === 'master'` (`authMiddleware.ts:81` e o
    `requireOperationalPermission`) vale para quem tiver esse login, e o `PATCH /users/:id` (`UserService.ts:354-367`) deixa trocar o login do
    `master` e, com o login livre, dar "master" a outra conta. Exige `usuarios:update` (que já permite se dar acesso pelo PUT de acesso), mas o
    privilégio do `master` (sem vínculo de BU nas rotas administrativas) passa a ser transferível. Sugerido: login `master` imutável.
54. **Trilha gravada direto, sem máscara (reproduzido — privacidade).** *(Corrigido no Node em 30/11 e no .NET na etapa 9a — hoje iguais.)* `UserService.ts:383-400`, `:416-427`, `:454-502`, `:530-547` e
    `UserAccessService.ts:239-337` inserem em `audit_logs` sem o `AuditService.log`: sem `sanitizePayload` (e-mails gravados por extenso), sem BU e
    sem `request_id`/`correlation_id` (não dá para cruzar com o resto da requisição). A tela de auditoria mascara na leitura. Sugerido: usar o
    `AuditService.log` (com o `trx` quando dentro da transação).
55. **Senha do cadastro pelo administrador com outra política (reproduzido — risco baixo).** *(Corrigido no Node em 30/11 e no .NET na etapa 9a — hoje iguais.)* `UserController.ts:192-205` usa outra regra que a da
    troca de senha (`PasswordChangeService.checkPasswordPolicy`): só os especiais `@$!%*?&#`, sem limite de tamanho (o bcrypt só considera 72
    bytes) e lê `ENFORCE_STRONG_PASSWORD` com `=== 'true'` (`:193`), enquanto a troca usa `!== 'false'` (`PasswordChangeService.ts:134`): com o
    valor "TRUE" ou "1", o cadastro aceita senha de 8 letras e a troca exige a forte. Como a senha é provisória, o risco é baixo. Sugerido: usar o
    `checkPasswordPolicy`/`getPolicy` também no cadastro.
56. **ENUM em outra caixa (reproduzido).** *(Corrigido no Node em 30/11 e no .NET na etapa 9a — hoje iguais.)* `UserService.ts:410-414` encerra as sessões comparando o texto enviado com `'BLOQUEADO'`/`'INATIVO'`, mas o
    MySQL (`_ai_ci`) aceita "bloqueado" e grava "BLOQUEADO": bloqueia sem encerrar as sessões (o token de acesso já é recusado pela situação). Valor
    fora da lista não tem validação própria: 400 genérico "Erro ao atualizar status.". O mesmo vale para `auth_type` no cadastro ("LOCAL" grava
    "local" sem senha e sem senha provisória, porque a comparação `=== 'local'` falha). O .NET grava o membro do ENUM (`MySqlCompat.EnumMember`).
57. **Vínculo sem conferir perfil/BU (reproduzido).** *(Corrigido no Node em 30/11 e no .NET na etapa 9a — hoje iguais.)* `UserService.ts:443-484` (e o cadastro, `UserController.ts:230-237`) não confere se o perfil
    e a BU existem ou estão excluídos: inexistente = erro do banco (400 genérico); excluído = aceito. Trocar para o mesmo perfil grava e registra a
    trilha mesmo assim.
58. **Exclusão de usuário mantém o acesso por projeto (reproduzido).** *(Corrigido no Node em 30/11 e no .NET na etapa 9a — hoje iguais.)* `UserService.ts:517-548` exclui o usuário, os vínculos e as sessões, mas
    não o `user_project_access` (as linhas continuam ativas).
59. **Erros técnicos repassados (trocados pela mensagem da rota no .NET).** *(Corrigido no Node em 30/11 e no .NET na etapa 9a — hoje iguais.)* `routes/index.ts:56` devolve `err.message` do banco na rota pública
    de BUs; `UserAccessService.ts:182`/`:189` com `businessUnitId`/`roleId` ausente fazem o Knex lançar "Undefined binding(s) detected…", repassado
    no 500; ids NaN nas rotas de usuário/perfil vão para o SQL (`= NaN`) e caem no 400/500 de fallback (no .NET, "não encontrado" — ADR-001).
60. **`sendError` com 404 e código BAD_REQUEST (reproduzido).** *(Corrigido no Node em 30/11 e no .NET na etapa 9a — hoje iguais.)* `RoleController.ts:165` responde 404 "Perfil funcional não encontrado." com
    `error.code = "BAD_REQUEST"` (o padrão do `sendError`), diferente do NOT_FOUND do `sendServiceError`.
61. **Rota pública de BUs (reproduzido — exposição baixa).** *(Corrigido no Node em 30/11 e no .NET na etapa 9a — hoje iguais.)* `GET /api/auth/business-units` (`routes/index.ts:51-58`), sem autenticação, devolve
    todas as colunas das BUs (nomes, códigos, datas). É usada pela tela pública de aprovação; avaliar devolver só `id`/`name` ou exigir o token de
    aprovação.

**Etapa 8b (conta pública, aprovações e configurações).** Itens 62 a 80, achados ao portar `AuthController` (register, forgot-password,
reset-password, check-ad), `ApprovalController`/`ApprovalService`, `SmtpController`/`SmtpService`, `SecurityController` e `LdapController`/`LdapService`.
**Itens 62 a 64 são de segurança e foram corrigidos no .NET** (ADR-023); os demais estão reproduzidos, com a correção sugerida para o Node. **Etapa 9b:** o Node
corrigiu em 30/11 os itens 62 a 80, menos o 77 (cifra das senhas em `system_configs`, decisão do usuário: fica para depois) e partes do 68/70/72/75/80
(anotadas em cada item); além disso passou a gravar o **SHA-256** dos tokens de redefinição e de aprovação (`utils/oneTimeToken.ts`). O .NET acompanhou
(ADR-025, parte A) — hoje iguais.

62. *(Corrigido também no Node em 30/11 — hoje iguais.)* **Segurança: o cadastro devolve o token de aprovação a quem se cadastrou (CORRIGIDO no .NET).** `AuthController.ts:379-383` responde
    `{ userId, approvalToken, message }` sempre (a variável `EXPOSE_APPROVAL_TOKEN` existe em `config/env.ts:124`/`:305`, mas nunca é lida). Com o
    token, a rota pública `POST /api/approval/approve/:token` (`ApprovalController.ts:38-62`, sem autenticação) ativa o usuário com o `role_id` e a
    `business_unit_id` que vierem no corpo: qualquer pessoa na internet se cadastra e se aprova como "Administrador". O .NET só devolve o token com
    `EXPOSE_APPROVAL_TOKEN` ligado (padrão desligado); a tela de cadastro não usa o campo. Sugerido no Node: o mesmo (`env.security.exposeApprovalToken`).
63. *(Corrigido também no Node em 30/11, com os links escapados e só do `FRONTEND_URL` — hoje iguais.)* **Segurança: HTML do usuário nos e-mails sem escape (CORRIGIDO no .NET).** `SmtpService.ts:173-177`, `:212`, `:222`, `:224` e `:252`
    interpolam nome, e-mail, login e motivo no HTML: um cadastro público com nome `<a href="https://golpe">Aprovar</a>` chega ao aprovador como link
    dentro do e-mail oficial. O .NET escapa `& < > " '` (`EmailTemplates.Html`; acentos ficam como estão; o texto puro sai igual ao do Node).
64. *(Corrigido também no Node em 30/11: `SMTP_TLS_REJECT_UNAUTHORIZED` — hoje iguais.)* **Segurança: certificado do servidor SMTP nunca validado (CORRIGIDO no .NET, desligável).** `SmtpService.ts:96` e `:127` usam
    `tls: { rejectUnauthorized: false }` ("allow self-signed in dev") em qualquer ambiente: um intermediário na rede lê a senha do SMTP (AUTH depois do
    STARTTLS) e os links de redefinição de senha. O .NET valida; `SMTP_TLS_REJECT_UNAUTHORIZED=false` volta ao comportamento do Node (para servidor
    interno com certificado próprio).
65. *(Corrigido no Node em 30/11 e no .NET na etapa 9b: link sem autor, trilha com `via: 'link'` — hoje iguais; nas rotas de configuração o `req.user ? … : 1` continua, mas a rota é autenticada.)* **Autor fixo nas rotas públicas e de configuração (reproduzido).** `ApprovalController.ts:47` e `:73` gravam `actioned_by = 1` e a trilha com o
    autor 1 ("default to first seeded admin") em toda aprovação/rejeição pelo link — a trilha atribui ao usuário 1 o que foi feito por quem tinha o
    link. `SmtpController.ts:41`, `SecurityController.ts:53` e `LdapController.ts:168` têm o mesmo `req.user ? req.user.id : 1` (lá a rota é
    autenticada, então vale o usuário). Se o usuário 1 não existir, a FK de `approval_requests.actioned_by` recusa a gravação (no .NET, conferido antes:
    400 "Erro ao aprovar usuário."/"Erro ao rejeitar usuário.", sem gravar nada).
66. *(Corrigido no Node em 30/11 e no .NET na etapa 9b: política, `must_change_password = false`, token em SHA-256 e uso único atômico — hoje iguais.)* **Redefinição de senha sem política nem limpeza (reproduzido — risco).** `AuthController.ts:556-557` grava qualquer `new_password` (até "1"),
    sem a política do `PasswordChangeService`, sem limite de 72 bytes e sem zerar `must_change_password` (a conta com senha provisória continua
    obrigada a trocar no login). O token fica em texto puro em `password_reset_tokens` (`:441-449`) — quem lê o banco redefine a senha de qualquer
    conta com token aberto (o .NET grava igual para os dois backends conviverem). As gravações (`:559-567`) não são atômicas e duas requisições
    simultâneas com o mesmo token passam pela conferência de uso único. Sugerido: `checkPasswordPolicy`, hash do token (`sha256:`, como o refresh
    token) e `UPDATE ... WHERE used_at IS NULL` com conferência das linhas afetadas.
67. *(Corrigido no Node em 30/11 e no .NET na etapa 9b — hoje iguais.)* **E-mail de redefinição diz "2 horas", o token vale 1 (reproduzido).** `SmtpService.ts:259` × `AuthController.ts:443`.
68. *(Recuperação corrigida no Node em 30/11 e no .NET na etapa 9b — hoje iguais; o cadastro continua revelando e-mail/login em uso, nos dois.)* **Recuperação revela conta AD (reproduzido).** `AuthController.ts:421-438` responde 400 "Usuários de Active Directory devem…" só quando o
    e-mail existe e é de conta AD (os outros casos têm a mensagem genérica); o tempo de resposta também difere (com e-mail × sem). O cadastro
    (`:333-340`) revela e-mail/login em uso (inclusive de conta excluída).
69. *(Corrigido no Node em 30/11 e no .NET na etapa 9b: só os seis campos do formulário, e o limite estrito por IP — hoje iguais.)* **Check-ad público expõe o diretório (reproduzido — risco).** `AuthController.ts:587-685` (sem autenticação) devolve nome, e-mail, departamento,
    cargo, UPN e DN de qualquer conta do AD, e diz se o login já está cadastrado no sistema. As rotas públicas (`/api/auth/*`, `/api/approval/*`)
    ficam fora do limite de requisições do Node (`httpSecurity.ts:126` só limita `/api/v1`). Sugerido: limite por IP nessas rotas e devolver só o
    necessário para o formulário. *(Etapa 9a: o limite estrito por IP nas rotas públicas foi feito no Node em 30/11 e portado no .NET; a exposição
    dos dados do check-ad continua — alinhamento na etapa 10.)*
70. *(Aprovações e redefinição corrigidas no Node em 30/11 — hoje iguais; o cadastro público também, no Node em 30/11 — usuário, solicitação + token e trilha numa transação (`createRequestWith(trx)` + `logWith(trx)`), e-mail aos aprovadores depois do commit — e no .NET na etapa 10b, com a trilha na transação: hoje iguais.)* **Aprovações sem transação (corrigido no .NET pela regra de atomicidade, ADR-012).** `ApprovalService.ts:240-262` (link: ativa, aprova, gasta o
    token e só então insere o vínculo — perfil/BU inexistente, id NaN ou vínculo repetido deixam o usuário ATIVO sem vínculo), `:287-302` (rejeição),
    `:354-368` (aprovação administrativa) e `:403-415` (rejeição administrativa: com motivo acima de 255 o usuário fica INATIVO e a solicitação
    PENDENTE); no cadastro, `AuthController.ts:353-364` grava o usuário antes da solicitação/token. O .NET confere antes e grava numa transação; a
    resposta é a mesma.
71. *(Corrigido no Node em 30/11 — `assignActiveBusinessUnitRole` — e no .NET na etapa 9b; o perfil excluído também, no Node em 30/11 (`assertApprovalTargets`: 400 no campo `role_id`) e no .NET na etapa 10b — hoje iguais.)* **Aprovação administrativa atualiza vínculo excluído (reproduzido).** `ApprovalService.ts:362-367` procura o vínculo pelo par usuário/BU sem
    `deleted_at` e faz `update` de todas as linhas do par: com um vínculo antigo excluído naquela BU, o perfil é trocado na linha excluída e nenhuma
    ativa é criada — o usuário fica ATIVO sem acesso à BU aprovada. O perfil também é aceito excluído (`:348`).
72. *(Corrigido no Node em 30/11 — `assertApprovalTargets`: perfil/BU inexistente ou excluído = 400 nos campos `role_id`/`business_unit_id` — e no .NET na etapa 10b: hoje iguais. A escolha de qualquer perfil pelo link continua: é o desenho.)* **Aprovação pelo link aceita perfil e BU excluídos (reproduzido).** `ApprovalService.ts:257` insere o vínculo sem conferir nada (só a FK); e a
    rota pública deixa quem tem o link escolher qualquer perfil, inclusive "Administrador" (é o desenho do Node: o token é a autorização).
73. *(Corrigido no Node em 30/11 e no .NET na etapa 9b — `notifyRejection`, melhor esforço — hoje iguais.)* **Rejeições não avisam o usuário (reproduzido).** `sendApprovalNotificationEmail` com `approved: false` (`SmtpService.ts:217-227`) nunca é chamado:
    só a aprovação com acesso completo avisa (`ApprovalService.ts:122-133`).
74. *(Corrigido no Node em 30/11 e no .NET na etapa 9b — `isUsableSubmittedSecret` — hoje iguais.)* **Teste de SMTP ignora a senha gravada (reproduzido).** `SmtpController.ts:96`: com a senha mascarada ("********", o que a tela recebe), o teste
    autentica com senha vazia — o teste falha mesmo com a configuração gravada correta. No LDAP é o contrário: `LdapController.ts:118` testa com o
    texto "********" literal.
75. *(Nome da ação corrigido no Node em 30/11 e no .NET na etapa 9b; a leitura do GET também, no Node em 30/11 (`!== 'false'`, como a troca de senha) e no .NET na etapa 10b — hoje iguais. Os minutos gravados como vieram continuam nos dois.)* **Configurações de segurança: nome da ação e leitura da senha forte (reproduzido).** `SecurityController.ts:75` grava a trilha como
    `alteracao_papel_permissao` (o nome da troca de perfil); `:26` lê `ENFORCE_STRONG_PASSWORD` com `=== 'true'` e a troca de senha com `!== 'false'`
    (item 55). `jwt_expiration_minutes`/`session_inactivity_minutes` são gravados como vieram (`" 15 "`, `"0x10"`, `true` passam pelo `Number()` e
    são gravados como texto — depois o `parseInt` lê outra coisa).
76. *(Corrigido no Node em 30/11 e no .NET na etapa 9b — `readConfigBoolean` e `LDAP_AUTH_*` — hoje iguais.)* **LDAP: leitura dos booleanos e conta de consulta do ambiente (reproduzido).** `LdapController.ts:79`: qualquer valor diferente de "false"
    (inclusive "0") vale verdadeiro na tela, enquanto o `LdapService` (`parseBoolean`) lê "0" como falso. `LdapService.ts:708-709`: sem nada no banco,
    a conta de consulta é `LDAP_BIND_DN`/`LDAP_BIND_PASSWORD` — `LDAP_AUTH_USERNAME`/`LDAP_AUTH_PASSWORD` do ambiente são validados no `env.ts` mas
    não usados aqui. *(O Node mudou o `getLdapConfig` às 11:38 de 30/11 para usar o `LDAP_AUTH_*` do ambiente com reserva no `LDAP_BIND_*`; o .NET
    ainda lê só o `LDAP_BIND_*` — alinhamento na etapa 10.)*
77. **Segredos em texto puro em `system_configs` (reproduzido — risco).** `SmtpController.ts:53` e `LdapController.ts:235-241` gravam as senhas de
    SMTP e da conta de consulta do AD sem cifrar; quem lê o banco (ou um backup) tem as credenciais. O .NET grava igual (os dois backends leem a
    mesma tabela). Sugerido: cifrar com AES-GCM como o `WebhookSecretCryptoService` (os dois backends juntos).
78. *(Corrigido no Node em 30/11 — `buildEmailLogRow` — e no .NET na etapa 9b — hoje iguais.)* **`email_logs` com assunto de até 255 numa coluna de 150 (reproduzido no efeito).** `SmtpService.ts:69` corta em 255, mas `subject` (e
    `recipient`) têm 150: o insert falha e o registro some em silêncio (assunto "Aprovar cadastro: <nome>" com nome longo). O .NET corta em 150.
79. *(Corrigido no Node em 30/11 — `originalNameUtf8` só converte o que veio em latin1 — e no .NET na etapa 9b — hoje iguais.)* **Anexos: nome no `filename*` estragado pela conversão de 30/11 (reproduzido).** `AttachmentsController.ts:71` aplica `originalNameUtf8` também
    quando o busboy já decodificou o `filename*=UTF-8''…` (nomes com acento chegam "Relat\uFFFDrio.pdf"). Os navegadores mandam `filename="…"`, que
    sai certo. Sugerido: converter só quando o nome tiver bytes altos de latin1 válidos como UTF-8.
80. *(Corrigido no Node em 30/11 — `tryCreateClient`/`LdapUrlError`: teste de conexão = falha com "URL do servidor LDAP inválida. Use ldap://servidor:389 ou ldaps://servidor:636.", login AD = `connect` LDAP_CONNECTION_ERROR com a mesma mensagem, check-ad = 400 `LDAP_URL_INVALID` — e no .NET na etapa 10b: hoje iguais. As mensagens das bibliotecas no teste de SMTP/LDAP continuam diferentes.)* **Recusas de URL LDAP e erros técnicos repassados (trocados pela mensagem da rota no .NET).** `LdapService.ts:766`, `:805` e `:905` chamam
    `ldap.createClient` fora do `try`: URL inválida lança "… is an invalid LDAP url" e o `sendServiceError(..., 400)` repassa o texto (no check-ad,
    "Erro ao consultar AD." no .NET; no teste e na gravação, a mensagem da rota). As mensagens de erro do teste de SMTP e de LDAP vêm da biblioteca
    (nodemailer/ldapjs × MailKit/Novell) e diferem no texto.

**Etapa 9a (login de conta AD, limite de requisições e integração de escopo contratado).** Itens 81 a 92, achados ao portar o `AuthService.login`/
`upsertAdUser`, o `rateLimitMiddleware` (versão de 30/11) e o `IntegracoesController`/`IntegracaoEscopoService`. Nenhum é falha de segurança óbvia; todos
estavam reproduzidos (salvo o texto técnico, trocado pela mensagem da rota — ADR-012), com a correção sugerida para o Node. **Todos, menos o 85, foram
corrigidos no Node em 30/11 e acompanhados pelo .NET na etapa 10a (ADR-026)** — os números de linha abaixo são os do levantamento da 9a.

81. *(Corrigido no Node em 30/11 — `recordEvent(params, trx)` e `logWith(trx)` — e no .NET na etapa 10a: `ItemTrail`.)* **Integração: trilha e eventos fora da transação do item (reproduzido — risco para os webhooks).** `IntegracaoEscopoService.ts:560`, `:579`, `:621`,
    `:671`, `:739`, `:783`, `:822`, `:861`, `:923`, `:1039`, `:1104` (`AuditService.log`) e `:470`, `:481`, `:1051`, `:1116` (`DomainEventService.recordEvent`) gravam
    com o `db` (outra conexão) no meio da transação do item: se o item desfaz (ex.: falha no ciclo), ficam a trilha e os eventos `ativo.criado_pendente_por_integracao`,
    `ciclo.criado_pendente_por_integracao`, `integracao.escopo_contratado_item_criado` de registros que não existem — e o despachante de webhooks os envia.
    Sugerido: acumular e gravar depois do `commit` (ou pelo `trx`).
82. *(Corrigido no Node em 30/11 — `findExistingItem` — e no .NET na etapa 10a: `FindPriorBatchItemAsync`. Veja o item 107.)* **Integração: reenvio duplica os itens que já tinham dado certo (reproduzido — dado duplicado).** A conferência do item já gravado
    (`IntegracaoEscopoService.ts:412-416`) procura o `external_item_id` só na importação atual (sempre nova), e o reenvio de uma importação
    PROCESSADO_COM_ERROS (que o `findPriorImport`, `:1170-1172`, libera "para criar o que faltou") cria de novo os itens, ativos e ciclos dos itens que
    já tinham sido processados. Sugerido: procurar o item pelo sistema de origem + id externo do lote + id externo do item, em qualquer importação.
83. *(Corrigido no Node em 30/11 — `integrationFailureResponse`/`itemFailureMessage`; hoje iguais.)* **Integração: erro inesperado devolve o texto e o código do driver (trocado no .NET).** `IntegracoesController.ts:82-88` responde `err.message` e
    `err.code` (ex.: `ER_NO_SUCH_TABLE`) no 500; `IntegracaoEscopoService.ts:242` põe o `err.message` técnico no resultado do item e no `result_json`. O
    .NET responde "Erro interno ao processar escopo contratado." `INTEGRATION_SCOPE_ERROR` e "Erro inesperado no processamento do item.".
84. *(Corrigido no Node em 30/11 — `httpStatusForImportStatus` — e no .NET na etapa 10a.)* **Integração: `integration_logs.http_status` sempre 200 no sucesso (reproduzido).** `IntegracaoEscopoService.ts:343` grava 200 mesmo quando a
    resposta é 201, 207 ou 422 (`IntegracoesController.ts:64-67`).
85. *(Mantido no Node em 30/11: contrato já consumido pelo cliente da integração; o .NET também mantém.)* **Integração: 422 com `success: true` (reproduzido).** `IntegracoesController.ts:69` usa o `sendSuccess` também quando todos os itens falharam (status
    ERRO → 422): o envelope diz sucesso com status de erro.
86. *(Corrigido no Node em 30/11 — `buildStoredResult`/`restoreStoredIdentifiers` — e no .NET na etapa 10a: `IntegracaoStoredResult`.)* **Integração: resposta da idempotência é o resultado mascarado (reproduzido).** `IntegracaoEscopoService.ts:182` devolve o `JSON.parse` do
    `result_json`, gravado com o `sanitizePayload` (`:309`): o reenvio ignorado pode responder diferente do original.
87. *(Corrigido no Node em 30/11 — `resolveIntegracaoPagination` — e no .NET na etapa 10a: `IntegracaoPagination`.)* **Integração: paginação sem tratar NaN (reproduzido).** `IntegracaoEscopoService.ts:1254-1255` e `:1323-1324`: `Math.max(NaN ?? 1, 1)` = NaN —
    `page=x` ecoa `null` e `pageSize=x` lista tudo (o Knex ignora o LIMIT); `pageSize` negativo = erro do banco (500).
88. *(Corrigido no Node em 30/11 — `cancelExcessCiclo` — e no .NET na etapa 10a.)* **Integração: excedente cancelado sem trilha nem evento (reproduzido).** `IntegracaoEscopoService.ts:983-997` cancela o ciclo PENDENTE e exclui o ativo
    no reenvio com quantidade menor sem `AuditService.log` nem evento (`ciclo.cancelado`/`ativo.*`), diferente do cancelamento pela tela.
89. *(Corrigido no Node em 30/11 e no .NET na etapa 10a: modelo da BU não excluído e os eventos, com `reparo: true`.)* **Integração: reparo sem eventos e com o modelo de qualquer BU (reproduzido).** `IntegracaoEscopoService.ts:1519` busca o modelo só pelo id (sem BU
    nem `deleted_at`) e o reparo (`:1525-1562`) cria ativos e ciclos sem os eventos `*.criado_pendente_por_integracao` que o recebimento grava.
90. *(Corrigido no Node em 30/11 — `applyImportProjectScope`/`assertImportVisible`, também no reparo — e no .NET na etapa 10a.)* **Integração: consultas sem o escopo por projeto (reproduzido — confidencialidade).** `listImports`, `getImport`, `getDiagnostico` e `listEscopoItens`
    (`IntegracaoEscopoService.ts:1241-1470`) não aplicam o PROJECT_RESTRICTED: quem tem acesso restrito a projetos vê as importações e os itens de todos
    os projetos da BU (como eram os anexos — item 37). Sugerido: filtrar pelos projetos permitidos.
91. *(Corrigido no Node em 30/11 — `resolveAdAccount`/`upsertAdUser` — e no .NET na etapa 10a: `AuthService.ResolveAdAccount`.)* **Login AD: sincronização pelo login do AD cria conta duplicada (reproduzido).** `AuthService.ts:265-330`: o `upsertAdUser` procura o cadastro pelo
    login devolvido pelo AD (e depois pelo e-mail), não pelo usuário que acabou de passar no login; se o cadastro local tem outro login e outro e-mail
    (ex.: "jsilva" × sAMAccountName "joao.silva"), cria uma conta AD PENDENTE nova e responde "Credenciais inválidas.". A trilha `criacao_usuario_ad_auto`/
    `atualizacao_usuario_ad_sync` também sai fora da transação. Sugerido: sincronizar o `localUser` encontrado.
92. *(Corrigido no Node em 30/11 — `generalRateLimitRoute` — e no .NET na etapa 10a: `RateLimitOptions.GeneralRoute`.)* **Limite de requisições: balde por caminho (reproduzido — risco baixo).** `httpSecurity.ts:189` usa `<ip>:<req.path>` no limite geral: cada id na rota
    (`/api/v1/clientes/1`, `/2`, …) é um balde novo, então a varredura de ids nunca é limitada; e o caminho com outra caixa (`/API/V1/...`) não começa com
    `/api/v1` e passa livre (o Express roteia sem diferenciar caixa). Sugerido: chave por IP e rota (o padrão, não o caminho) e comparação sem caixa.

**Etapa 9b (webhooks e o despachante).** Itens 93 a 106, achados ao portar o `WebhookController`, os services `Webhook*`, o `WebhookDispatcherWorker` e o
`utils/ssrfGuard.ts`. **Os itens 95 e 96 são de segurança e foram corrigidos no .NET** (ADR-025); o 93 é de convivência (só um despachante ligado); os demais
estão reproduzidos (salvo o texto técnico, trocado pela mensagem genérica), com a correção sugerida para o Node. **Todos foram corrigidos no Node em 30/11**
(`backend/src/tests/etapa9b-correcoes.test.ts`) **e alinhados no .NET na etapa 10b** (ADR-027): hoje iguais, salvo o anotado em cada item.

93. *(Corrigido no Node em 30/11 — `markInFlight` condicional, o mesmo protocolo do .NET — hoje iguais: despachantes Node e .NET podem rodar juntos sobre o mesmo banco, nas condições do ADR-027.)* **Despachante sem reserva atômica: a mesma entrega pode sair duas vezes (convivência — corrigido no .NET entre instâncias .NET).** `WebhookDispatcherWorker.ts:178-186`
    lê as entregas PENDING/RETRY_SCHEDULED sem trava e `:205` → `WebhookDeliveryService.ts:134-136` (`markInFlight`) grava IN_FLIGHT **sem condição**: dois processos
    Node (cluster/pm2 com mais de uma instância) ou Node + .NET sobre o mesmo banco enviam a mesma entrega (o receptor recebe em dobro). O .NET reserva com
    `UPDATE ... WHERE id AND (PENDING ou RETRY_SCHEDULED vencida)` e as linhas afetadas; com o Node ligado junto, a garantia não vale — **ligar só um despachante**
    (`WEBHOOK_WORKER_ENABLED=true` em um lado só). Sugerido no Node: `update({ status: 'IN_FLIGHT' }).where({ id }).whereIn('status', [...])` + conferir as linhas.
94. *(Corrigido no Node em 30/11 — `recoverStuckInFlight` a cada ciclo com `WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS`, padrão 10 min, de 1 min a 24 h — e no .NET na etapa 10b: hoje iguais; o .NET ainda devolve a entrega para PENDING no desligamento normal.)* **Entrega presa em IN_FLIGHT (reproduzido — risco operacional).** Se o processo cai entre o `markInFlight` (`WebhookDispatcherWorker.ts:205`) e a marcação final, a
    entrega fica IN_FLIGHT para sempre: o despachante só pega PENDING/RETRY_SCHEDULED e o reprocessar/cancelar só aceitam FAILED/DEAD_LETTER e PENDING/RETRY_SCHEDULED
    (`WebhookDeliveryService.ts:106`, `:125`) — não há como recuperar pela tela. O .NET devolve para PENDING no desligamento normal; queda brusca fica igual. Sugerido:
    recuperar IN_FLIGHT com `updated_at` mais antigo que o maior `timeout_ms` + margem, ou aceitar IN_FLIGHT antigo no reprocessar.
95. *(Corrigido no Node em 30/11 — sem seguir redirecionamento (3xx = tentativa falha com o motivo) e `createSafeLookup` na conexão — e alinhado no .NET na etapa 10b, que deixou de seguir redirecionamento (antes seguia, conferindo cada conexão); destino recusado na conexão = FAILED definitivo nos dois. Hoje iguais.)* **Segurança: SSRF por redirecionamento e por DNS trocado (CORRIGIDO no .NET).** `utils/ssrfGuard.ts:265-297` confere só a URL da assinatura (na inclusão e
    `WebhookDispatcherWorker.ts:222`, antes do envio); o `fetch` (`WebhookHttpClientService.ts:71`) segue redirecionamentos (padrão `redirect: 'follow'`) para qualquer
    destino e resolve o DNS de novo na conexão: um receptor que responde `302 Location: http://169.254.169.254/...` (ou um nome com TTL curto trocado para um IP
    interno) faz o servidor chamar o destino bloqueado — e a resposta (até 10 KB) fica gravada em `webhook_delivery_attempts.response_body_truncated`, visível na tela.
    O .NET confere cada conexão aberta (`SocketsHttpHandler.ConnectCallback`), inclusive as dos redirecionamentos, com o endereço resolvido na hora. Sugerido no Node:
    `redirect: 'manual'` (ou conferir cada `Location`) e um `lookup` próprio no agente HTTP que recuse endereço bloqueado.
96. *(Corrigido no Node em 30/11 — os mesmos bloqueios, `WEBHOOK_ALLOW_PRIVATE_TARGETS`/`WEBHOOK_ALLOWED_TARGET_NETWORKS` e os textos do .NET — hoje iguais. Implantação: a assinatura "Middleware Local" (localhost:3002) passa a ser recusada — `WEBHOOK_ALLOW_PRIVATE_TARGETS=true` em dev/homologação; em produção, os assinantes internos em `WEBHOOK_ALLOWED_TARGET_NETWORKS`.)* **Segurança: destinos internos liberados (CORRIGIDO no .NET, desligável).** `utils/ssrfGuard.ts:206-223` não bloqueia loopback (127.0.0.0/8, ::1) nem redes privadas
    (10/8, 172.16/12, 192.168/16, fc00::/7) — de propósito, para assinantes na rede interna. Quem tem `webhook_events:create` cadastra
    `http://127.0.0.1:<porta>/...` ou o IP de um serviço interno e lê a resposta na tela de entregas. O .NET bloqueia por padrão e libera por
    `WEBHOOK_ALLOW_PRIVATE_TARGETS=true` (desenvolvimento/homologação) ou pela lista `WEBHOOK_ALLOWED_TARGET_NETWORKS` (assinantes internos legítimos).
97. *(Corrigido no Node em 30/11 — `WebhookTargetError`: 400 no campo `targetUrl`, inclusive link-local — e no .NET na etapa 10b: hoje iguais.)* **Status do erro decidido pelo texto da mensagem (reproduzido).** `WebhookController.ts:80` e `:144`: `err.message.includes('inválid') || includes('http') ? 400 : 500` —
    o bloqueio de link-local/metadados (sem essas palavras) responde **500**; um nome de host com "http" faz o bloqueio responder 400.
98. *(Corrigido no Node em 30/11 — `sendWebhookError`: 500 "Erro interno no servidor. Tente novamente." com o código INTERNAL_ERROR; o erro da chave de cifra mantém a mensagem e o 500 — e no .NET na etapa 10b, que usava o código BAD_REQUEST: hoje iguais.)* **Texto técnico repassado nas respostas (trocado no .NET).** `WebhookController.ts:32`, `:81`, `:104`, `:145`, `:168`, `:191`, `:224`, `:247`, `:275`, `:303`, `:320`:
    `sendError(res, err.message, null, 500)` devolve o texto do erro (ex.: "Column 'name' cannot be null" do MySQL no PUT com `name: null`). O .NET responde
    "Erro interno no servidor. Tente novamente." (código BAD_REQUEST, como o `sendError`).
99. *(Mantido no Node em 30/11 nos 404 e nas validações do controller — os 500 passaram a INTERNAL_ERROR, item 98 —; o .NET acompanha: hoje iguais.)* **`sendError` com código BAD_REQUEST em 404 e 500 (reproduzido).** Todas as recusas do `WebhookController` usam o código padrão do `sendError` (`BAD_REQUEST`),
    inclusive "Subscription não encontrada." (404) e os 500.
100. *(Corrigido no Node em 30/11 — `targetUrl` "", espaços, null ou não-texto = 400 "targetUrl é obrigatório." no campo; `name` null/vazio/não-texto = 400 "name é obrigatório." no campo — e no .NET na etapa 10b: hoje iguais. Na inclusão, as validações do controller continuam sem campo nos dois.)* **Alteração com `targetUrl: ""` grava URL vazia sem conferir (reproduzido).** `WebhookSubscriptionService.ts:109` só confere a URL quando ela é verdadeira e `:117`
     grava qualquer valor enviado: `""` fica gravado e cada entrega falha depois ("URL de destino inválida…" → FAILED).
101. *(Corrigido no Node em 30/11 — `parseFilterConditions`: só objeto filtra, texto JSON com objeto é lido; 5 falhas seguidas do mesmo evento = ERROR com `processed_at` e o motivo — e no .NET na etapa 10b: hoje iguais.)* **`filter_json` igual a `null` trava o evento na fila (reproduzido — risco).** `WebhookSubscriptionService.ts:236`: `JSON.parse('null')` não lança, mas
     `Object.entries(null)` lança fora do `try`; o erro sobe e o evento nunca recebe `processed_at` — volta a cada ciclo. Como a fase A lê só os primeiros
     `WEBHOOK_WORKER_BATCH_SIZE` eventos RECORDED pelo id (`WebhookDispatcherWorker.ts:84-92`), um lote de eventos que sempre falham (este caso ou qualquer erro
     repetido) **para o Outbox inteiro** — os eventos seguintes nunca são lidos. Sugerido: tratar `null`/não-objeto como filtro vazio e marcar o evento com erro
     (`status = 'FAILED'`, `error_message`) depois de N tentativas.
102. *(Corrigido no Node em 30/11 — `parseBoundedInt`: padrão 5000/20, faixas 1 s–1 h e 1–500, a subida não cai — e no .NET na etapa 10b (as faixas): hoje iguais.)* **Variáveis do despachante sem validação (trocado no .NET).** `WebhookDispatcherWorker.ts:21` e `:50`: `parseInt` NaN em `WEBHOOK_WORKER_INTERVAL_MS` vira
     `setInterval(…, NaN)` (1 ms — o banco consultado sem parar) e em `WEBHOOK_WORKER_BATCH_SIZE` vira `.limit(NaN)` (sem limite). O .NET usa os padrões (5000, 20).
103. *(Corrigido no Node em 30/11 — DEAD_LETTER na hora com o motivo, sem tentativa registrada nem transporte — e no .NET na etapa 10b: hoje iguais.)* **Segredo que não decifra (ou chave ausente) é tentado de novo até a letra morta (reproduzido).** `WebhookHttpClientService.ts:25` decifra antes do `try`; o erro
     cai no `catch` do `dispatchDelivery` (`WebhookDispatcherWorker.ts:253-263`) como falha de rede (status nulo) e a entrega é reagendada até `max_retries` — uma
     falha definitiva (configuração) tratada como transitória.
104. *(Corrigido no Node em 30/11 — 200–299 e 409 = entregue — e no .NET na etapa 10b: hoje iguais.)* **200 OK não é sucesso (reproduzido — contrato).** `WebhookRetryService.ts:15-17`: só 202 e 409 contam como entregues (o teste do Node diz "webhook expects 202").
     Um receptor que responde 200 recebe a mesma entrega de novo até `max_retries` e ela termina em DEAD_LETTER. Confirmar com os receptores (ex.: Techub
     Middleware) que respondem 202.
105. *(Corrigido no Node em 30/11 — CANCELED sem envio, com o motivo — e no .NET na etapa 10b: hoje iguais.)* **Assinatura inativa continua entregando o que já estava na fila (reproduzido).** `WebhookDispatcherWorker.ts:208-211` carrega a assinatura só por `id` e
     `deleted_at`: inativar não segura as entregas PENDING/RETRY_SCHEDULED já criadas (a fase A é que deixa de criar novas). Confirmar se é o desejado.
106. *(Corrigido no Node em 30/11 — reprocessar zera `attempts_count`; o detalhe lista as tentativas pelo id — e no .NET na etapa 10b: hoje iguais.)* **Reprocessar mantém a contagem de tentativas (reproduzido).** `WebhookDeliveryService.ts:108-112` volta a entrega para PENDING sem zerar `attempts_count`: uma
     entrega em DEAD_LETTER (tentativas = `max_retries`) reprocessada ganha **uma** tentativa — na falha seguinte já volta para DEAD_LETTER.

**Etapa 10a (alinhamento da 9a, carga e testes em SQL Server).** Achado ao alinhar o `findExistingItem` (item 82); reproduzido no .NET, com a correção sugerida.

107. *(Corrigido no Node em 30/11 — o update grava também `integration_import_id` = a importação atual — e no .NET na etapa 10b: hoje iguais; efeito colateral nos dois no item 108.)* **Integração: o item atualizado no reenvio continua preso à importação anterior (reproduzido — inconsistência).** No reenvio de um lote
     PROCESSADO_COM_ERROS, o item VALIDADO da importação anterior é atualizado sem trocar o `integration_import_id` (`IntegracaoEscopoService.ts:612-623`),
     mas os ativos e ciclos que faltavam são criados com o `integration_import_id` da importação nova (`:1293`, `:1355`). Resultado: o diagnóstico e o reparo
     da importação nova (`:1718`, `:1816`) não enxergam o item (só os itens com `integration_import_id` = a nova); as contagens de `GET /importacoes`
     (`:1542-1543`) atribuem os ativos à nova; e uma importação nova só com itens atualizados não tem item nenhum — o `applyImportProjectScope`/
     `assertImportVisible` (`:1560-1583`) a deixam visível para qualquer acesso restrito (só os metadados da importação). Sugerido: gravar um item novo
     na importação atual apontando para o anterior, ou atualizar também o `integration_import_id` (e decidir o que as contagens por importação devem mostrar).
     Os dados do MySQL de antes de 30/11 podem ainda ter itens/ativos/ciclos duplicados pelo defeito do item 82 — a carga copia como estão.

**Etapa 10b (último alinhamento: correções do Node de 30/11 nos itens 93–107 e 70–80).** Achados ao alinhar; reproduzidos no .NET, com a correção sugerida.

108. **Integração: a importação anterior esvaziada pelo reenvio fica visível a qualquer acesso restrito (reproduzido — confidencialidade baixa).** Com o
     item 107, `IntegracaoEscopoService.ts:612-623` passa o item VALIDADO para a importação nova; a importação anterior pode ficar só com os itens recusados
     (gravados sem projeto) — ou sem item nenhum —, e o `applyImportProjectScope`/`assertImportVisible` (`:1564-1587`) só escondem a importação que tem item
     de projeto fora dos liberados: a importação anterior (metadados, contagens e os itens recusados do lote) passa a aparecer para o acesso restrito a
     qualquer projeto da BU (antes do item 107 era a importação nova que tinha esse efeito). Sugerido: guardar o projeto da importação (ou o do payload no
     item recusado) e conferir por ele. Reproduzido no .NET (suíte SqlServer.Tests, `Integracao_processa_com_a_sequence_reenvio_do_lote_e_consultas_com_escopo_por_projeto`).
109. **`WEBHOOK_WORKER_ENABLED` lido de dois jeitos (reproduzido o do despachante — risco baixo).** `config/env.ts:306` e `:389` leem com o `parseBoolean`
     ("1", "yes", "on" ligam — e passam a exigir a `WEBHOOK_ENCRYPTION_KEY`), mas o despachante só liga com o texto exato "true"
     (`config/webhookSettings.ts:47`) e o `/webhooks/health` informa `worker_enabled` pelo mesmo `=== 'true'` (`WebhookController.ts:340`): com "1", a
     subida cobra a chave e o despachante não roda. O .NET liga só com "true". Sugerido: uma leitura só.
110. **Campos JSON das assinaturas aceitam lista (reproduzido — risco baixo).** `utils/storedJson.ts:24` e `:27`: `typeof parsed !== 'object'` deixa passar
     lista (`[1,2]`), gravada como veio, embora a mensagem peça objeto; no uso, lista = sem filtro, sem cabeçalhos personalizados e estratégia padrão.
     Sugerido: recusar lista com a mesma mensagem ("Informe um objeto JSON.").
