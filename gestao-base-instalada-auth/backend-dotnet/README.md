# Gestão de Base Instalada — backend .NET 10

Migração do backend Node/Express/Knex/MySQL para **.NET 10 + EF Core + SQL Server**, na arquitetura DDD do techub-oe. O contrato HTTP é o mesmo
do Node (rotas, envelope, JSON, mensagens). **Desde a B15 parte 2 (07/12/2026, ADR-043) o .NET é o único backend**: nada depende mais da pasta
`../backend` (configuração em user-secrets, ferramentas e documentos passados para o .NET — onde ficou cada arquivo do Node:
[docs/mapa-node-dotnet.md](docs/mapa-node-dotnet.md)).

**Fase 1:** fundação, projetos comuns `Techub.Core.*`, mapeamento EF de todo o banco (41 tabelas, conferido com o
catálogo do Node de 27/11), migration `InitialCreate`, autenticação (login local, refresh, `/auth/me`, seleção de BU) e
o módulo Clientes.

**Fase 2 (etapas 1 e 2):** autenticação restante (logout, troca de senha voluntária e obrigatória, refresh token em
SHA-256 do token inteiro, `passwordPolicy` no `/auth/me`) e Clientes completo (exportação .xlsx, histórico de alterações,
lookup), com as peças genéricas de exportação (Core) e de histórico para os outros módulos.

**Fase 3 (etapa 3):** transversais generalizados — trilha (`AuditService`), eventos de domínio com o catálogo do Node e modo
estrito (`DomainEventService`/`DomainEventCatalog`), retratos das entidades (`IEntitySnapshotService`) e regras de escopo por
projeto — e os módulos Cadastros auxiliares (fabricantes, tecnologias, tipos e modelos de ativo), Projetos e Contratos, com
exportação, histórico de alterações e lookups.

**Fase 4 (etapa 4):** Localidades, Filiais (CNPJ sem máscara) e Ativos, com exportação e importação de ativos por planilha
(.xlsx com ClosedXML ou .csv, prévia classificada e gravação pelo mesmo serviço do cadastro), histórico de alterações e os
lookups de ativos, localidades e filiais; validações que o ciclo usa e retratos de ativo e ciclo prontos para a etapa 5.

**Fase 5 (etapa 5):** Base Instalada / Ciclos — listagem, ciclos por ativo, projetos com equipamentos, visão do projeto,
detalhe, histórico paginado, timeline, inclusão (código `BI-AAAA-NNNNNN` pela SEQUENCE `dbo.seq_base_instalada_ciclo_codigo`),
alteração, encerramento, cancelamento, encerramento em lote, exportação, `/:id/alteracoes` e o lookup de ciclos substituíveis — e
as transições de status (máquina de estados, `proximas-transicoes`, `status-history`, fora do envelope como no Node). Alinhamentos
do Node na importação de ativos (modelo inativo na prévia), localidades e filiais.

**Etapa 6:** alinhamento às 10 correções do Node de 29/11 (listagem de ciclos com fabricante/modelo/parcelas e filtros fiscais,
"hoje" e "agora" no horário de São Paulo com relógio injetável, máscara de dados sensíveis, motivo do encerramento no ciclo,
localidade validada, `monitoramento` nos eventos, motivo de falha do lote) e o painel/preferências do usuário: preferências de
interface, foto do perfil, preferências de tabela, filtros salvos, favoritos, Início, dashboard da Base Instalada e os lookups
`areas`/`cargos`/`departamentos` (ADR-020).

**Etapa 7:** alinhamento às correções do Node de 30/11 (motivo do lote e da trilha/evento do encerramento, escopo da Início, validação
dos favoritos) e anexos do ciclo (arquivos na pasta `UPLOAD_DIR`, a mesma do Node), DANFE/NF-e (leitura do XML protegida contra XXE e PDF
gerado sem biblioteca externa), dossiê do ativo e do contrato e consulta dos eventos de domínio (ADR-021).

**Etapa 8a:** administração de acesso — usuários (cadastro direto com senha provisória, perfil, situação, vínculo com BU, exclusão), acesso
por BU e por projeto, perfis e matriz de permissões, Business Units (inclusive a rota pública), e a consulta da trilha de auditoria, com a
autorização legada `authorizePermission` do Node e uma correção de segurança nela: vínculo removido não autoriza mais (ADR-022).

**Etapa 8b:** alinhamento às correções do Node de 30/11 nos defeitos da etapa 7 (anexos com o ciclo da rota e o escopo por projeto, erros do upload
em 400, nome em UTF-8, arquivo órfão, `Content-Disposition` com `filename*`, eventos por agregado com escopo, dossiê com ciclos sem projeto, quadro de
totais do DANFE) e as rotas públicas de conta (cadastro, recuperação e redefinição de senha, check-ad), as aprovações de cadastro (pelo link do e-mail
e administrativas) e as configurações de SMTP, segurança e AD/LDAP — com e-mail pelo MailKit e AD pela biblioteca Novell (MIT), atrás de portas e com
dublês nos testes. Três correções de segurança em relação ao Node: o cadastro não devolve o token de aprovação, o HTML dos e-mails é escapado e o
certificado do SMTP é validado (ADR-023).

**Etapa 9a:** alinhamento às correções do Node de 30/11 nos defeitos da etapa 8a (usuários, acessos, perfis, BUs e trilha: campos enviados, conflitos com
registro excluído, ids estritos, proteção do `master` e da própria conta, trilha mascarada na transação, vínculos e acesso por projeto conferidos), login de
conta AD (bind no AD e sincronização do cadastro), limite de requisições (geral em `/api/v1` e estrito nas rotas públicas de autenticação, com
`TRUST_PROXY`) e a integração de escopo contratado (recebimento com idempotência, ativos planejados e ciclos PENDENTES, consultas, diagnóstico e reparo)
(ADR-024).

**Etapa 9b:** alinhamento às correções do Node de 30/11 nos defeitos da etapa 8b (**tokens de redefinição e de aprovação em SHA-256**, com a busca compatível
com os tokens antigos — os dois backends reconhecem os tokens um do outro —, e-mails escapados com links só do `FRONTEND_URL`, redefinição com a política de
senha e uso único atômico, check-ad enxuto, aprovações numa transação, aviso de rejeição, testes de SMTP/LDAP com a senha gravada, `LDAP_AUTH_*`...) e os
**webhooks**: as 12 rotas de assinaturas, entregas, saúde e catálogo, e o **despachante no Worker** (Outbox `domain_events`, reserva atômica das entregas,
assinatura HMAC, segredos AES-256-GCM no mesmo formato do Node, tentativas com atraso e proteção contra SSRF em cada conexão) (ADR-025).
**209 de 209 endpoints portados.**

**Etapa 10a (preparação do corte):** alinhamento às correções do Node de 30/11 nos defeitos da etapa 9a (trilha e eventos do item da integração pela transação
do item, reenvio do lote sem duplicar, status real no `integration_logs`, `result_json` com os ids sem máscara, paginação com padrão/teto, excedente e reparo
com trilha/eventos, escopo por projeto nas consultas e no reparo, login AD sincronizando a conta do login com 409 `AD_ACCOUNT_AMBIGUOUS`, limite geral por rota
normalizada), a **ferramenta de carga MySQL → SQL Server** (`tools/Techub.BaseInstalada.DataLoad`) e a **suíte de testes em SQL Server real**
(`tests/Techub.BaseInstalada.SqlServer.Tests`) (ADR-026).

**Etapa 10b (último alinhamento de código):** as correções do Node de 30/11 nos defeitos da etapa 9b — webhooks com a **mesma política de destino**
(internos bloqueados por padrão nos dois, recusa = 400 no campo `targetUrl`), **sem seguir redirecionamento**, **o mesmo protocolo de reserva atômica**
(despachantes Node e .NET podem rodar juntos — condições abaixo), recuperação das entregas presas em IN_FLIGHT (`WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS`),
2xx = entregue, filtro/cabeçalhos/estratégia gravados uma vez e lidos de forma tolerante às linhas antigas, segredo ilegível = letra morta, assinatura
inativa cancela a fila, reprocessar zera as tentativas, erro inesperado `INTERNAL_ERROR` —, o cadastro público com a trilha na transação, aprovações que
recusam perfil/BU excluídos, a leitura da senha forte, a URL LDAP inválida como erro de regra e o item da integração que passa para a importação atual
(ADR-027).

**Bloco B01 das histórias (Épico 1 — Empresa e administrador global, ADR-028):** a Business Unit passa a ser a **Empresa** do Novo OE (tela e modelo;
os nomes técnicos `business_units`/`business_unit_id` continuam), com cadastro, edição, situação (bloquear, inativar, reativar, encerrar), consulta,
histórico e a conversão das BUs (`/api/v1/empresas`), e o **privilégio de administrador global** (`users.is_global_admin`) no lugar das passagens do
`master` e do Administrador sem empresa. Primeira migration depois da base: `B01_EmpresasAdminGlobal`. O Node está congelado: o esquema evolui pelas
migrations do .NET. Situação de cada história em [docs/historias.md](docs/historias.md).

**Bloco B02 (Épico 1 — Filial, ADR-029):** a filial no modelo do Novo OE (FIL-01: Código da Filial no ERP único na empresa sem diferenciar maiúsculas,
Descrição, campos fiscais, CNPJ alfanumérico, inativação e reativação com justificativa no lugar da exclusão, histórico e a conversão das filiais atuais)
e a filial nas NFs do ciclo (AJ-BI-03: só as Ativas nas opções, a gravada aparece mesmo Inativa, a filial de entrada da NF de devolução conferida).
Migration só de dados: `B02_Filiais`.

**Bloco B03 (Épico 2 — Gestão de Projetos, ADR-030):** o Projeto no modelo do Novo OE (PRJ-01 a PRJ-05): código até 10 em maiúsculas e nome únicos na
empresa, Segmento em lista, Data de Início obrigatória, origem (Interno/Integração), as cinco situações (Ativo, Inativo, Bloqueado, Encerrado,
Cancelado) por ações próprias com justificativa e as travas do encerramento/cancelamento, a verificação "Projeto aceita inclusão" em Contratos,
vínculos de cliente, ciclos e na importação do escopo, a exclusão lógica só sem relacionamento, a lista/detalhe pela abrangência e as conversões dos
projetos atuais. Migration `B03_Projetos`.

**Bloco B04 (Épico 1, EMP.2 — Contexto da sessão, ADR-031):** a empresa e o Projeto ativos passam a ficar na **sessão do servidor** (`user_sessions`,
ligada ao refresh token; o token de acesso leva só o id da sessão, `sid`) e são conferidos a cada requisição — o cabeçalho `x-business-unit-id` deixou de
ser lido (CTX-02). Login só com empresa disponível e abrangência explícita de Projetos (AJ-USR-02), tela "Selecione a empresa" (CTX-01), Projeto ativo e
"Todos os Projetos" (CTX-03), troca de empresa ou Projeto no cabeçalho (CTX-04), trilha do contexto (CTX-05) e isolamento por empresa com testes que
reprovam o build (CTX-06). Migration `B04_ContextoSessao` (só esquema).

**Bloco B05 (Épico 3 — Catálogo de Equipamentos, ADR-032):** Fabricante, Tecnologia de Equipamento e Tipo de Ativo com nome único na empresa pela
forma normalizada (inclusive entre Inativos), inativação/reativação com justificativa no lugar da exclusão e histórico (CAT-01); Modelo com Part Number
e Código do Produto únicos, Part Number imutável e a trava do Modelo em uso (CAT-02); o relatório de verificação e a conversão do catálogo atual, com o
índice único e os tamanhos novos no banco (CAT-05); a réplica entre empresas — Fabricante/Tecnologia/Tipo de Ativo (CAT-03) e Modelo com prévia e
dependências (CAT-04), a única exceção ao isolamento por empresa. Migration `B05_CatalogoEquipamentos`.

**Bloco B06 (Épico 4, CLI.1 — Cliente (loja), ADR-033):** cada loja é um Cliente, com o endereço em campos, o Código de Terceiros `CCCCCC/LL`
obrigatório (completado com zeros) e único na empresa, Tipo e Responsável opcionais, CNPJ + endereço únicos (inclusive contra inativos) e sem Projetos e
Contratos no cadastro (CLI-01); edição com a trava do Código de Terceiros e o histórico anterior/novo (CLI-02); busca única, rede, UF, situação, Projeto e
Contrato, e o detalhe com os vínculos, os ciclos e o histórico (CLI-03); a origem Interno/Integração e a trava do código na origem Integração (CLI-08).
Migration `B06_ClienteLoja` (só esquema e catálogo; nenhuma conversão).

**Bloco B07 (Épico 4, CLI.2 — Vínculo de Cliente, ADR-034):** a loja ligada a um Projeto e, opcionalmente, a um Contrato do Projeto, com vigência — cadastro,
edição só do Contrato e das vigências, duplicidade por vigências que se cruzam e a tela "Vínculos de Clientes" (CLI-04); encerramento com data e
justificativa, recusado se algum ciclo não encerrado da loja ficar sem cobertura, com as operações simultâneas sobre a mesma loja serializadas (CLI-05);
inativação do cliente por situação, sem excluir, recusada com ciclo não encerrado e encerrando os vínculos Ativos, e a reativação (CLI-06); a CLI-03 passou
aos Vínculos de Cliente (vigência no detalhe, permissão `vinculos_clientes`, atalho para a tela). Migration `B07_VinculoCliente` (as tabelas do vínculo e da
cobertura, o módulo `vinculos_clientes` com o Administrador e os clientes inativados com exclusão lógica de volta como Inativos).

**Bloco B08 (Épico 4, CLI.3 — Conversão das Localidades e ajustes, ADR-035):** o relatório de verificação e a conversão das Localidades em Clientes
(lojas) e das ligações antigas em Vínculos de Cliente, com a retirada da tela, das rotas e da permissão de Localidades (CLI-07); a loja no ciclo com o
Vínculo de Cliente vigente conferido, no lugar do par Cliente + Localidade (AJ-BI-01); o Projeto sem escolha de clientes e com as lojas pelos vínculos
(AJ-PRJ-01); o encerramento dos vínculos com o Contrato (AJ-CTR-01); e a importação do escopo contratado com a loja (AJ-API-01). Migration
`B08_ConversaoLocalidades` (as colunas da conversão em `clientes`, a tabela `vinculos_clientes_origens` e a conversão, que só roda com o relatório sem
impedimento).

**Bloco B09 (Épico 1, EMP.2 — telas que seguem o Projeto ativo, ADR-036):** Contratos, Base Instalada, Dashboard, importação do escopo, Clientes e Vínculos de
Clientes seguem o Projeto ativo da sessão (403 `projeto-fora-do-contexto`). Sem migration.

**Bloco B10 (Épico 5 — primeiro bloco da integração com o Novo OE, ADR-037):** o evento de domínio gravado **na mesma transação** da operação (falha = 503
`OPERACAO_NAO_REGISTRADA`, nada gravado), a **versão do ciclo** (começa em 1; edição, transição, encerramento e cancelamento conferem a versão carregada —
409 "O ciclo foi alterado por {usuário} em {data e hora}…") e o **estado operacional do ciclo** nos eventos de ciclo, com o bloco `cadastros` (ABI-14);
o Código do Produto no bloco do Modelo (AJ-ABI-01); número do Contrato até 50 e único no Projeto sem caixa, número de série normalizado até 100 e único na
empresa, Ativo só Ativo/Baixado (baixa por situação, recusada com ciclo não encerrado) e a operação "Reverter baixa" (ABI-12). Migration
`B10_EventosVersaoCodigosAtivo` (CHECKs WITH NOCHECK, módulo `ativos_reversao_baixa` e a conversão, só com o relatório vazio).

**Bloco B11 (Épico 5 — máquina de estados, Conferência para o OE e Aditivo com Contrato pai, ADR-038):** a máquina de estados do ciclo igual à do OE
(sem o legado Inativo, com Em movimentação; encerrar = Encerrado, cancelar = Cancelado só de Pendente/Em implantação, com motivo e sem exclusão lógica; um
ciclo vigente por Ativo pelo status — ABI-07); os obrigatórios por status de destino, a Data de Implantação informada, as datas coerentes e o painel
"Conferência para o OE" com o filtro de pendência e a tela "Pendências para o OE" (ABI-10); o Contrato pai do Aditivo e o ciclo no Contrato de origem com o
Aditivo (ABI-13). Migration `B11_MaquinaEstadosConferenciaAditivo` (colunas, CHECKs WITH NOCHECK conferidos de novo e as conversões).

**Bloco B12 (Épico 5 — movimentações do ciclo, ADR-039):** a Troca de Endereço por ciclo novo, com conclusão, desistência e conversão em devolução, e a
devolução com ciclo novo (ABI-08); Mudar Contrato ou Projeto por ciclo novo e os vínculos travados no próprio ciclo a partir de Ativo (ABI-09); a troca técnica
numa só operação, com a desistência pelo cancelamento do ciclo novo (ABI-17). Cada operação passa pela máquina de estados no modo dela, numa transação, com um
só evento e o estado operacional dos dois ciclos. Migration `B12_MovimentacoesTrocaTecnica` (só esquema: origem, motivo e Data de Saída no ciclo).

**Bloco B13 (Épico 5 — Solicitações de Conciliação do OE, ADR-040):** a configuração da integração com o OE (única para a aplicação, só do administrador
global: habilitação, chave de acesso e segredo de assinatura gerados e mostrados uma vez, horário do estado diário) e a **rota de entrada** das Solicitações
de Conciliação, autenticada por credencial técnica (chave, carimbo de tempo de 5 minutos e assinatura do corpo), com a idempotência por Tenant + Nº +
versão, as versões (Substituída, Conflito de versão), as dependências, a desistência da Troca de Endereço e o aviso de reanálise (ABI-01); a fila "Solicitações
do OE" com os contadores, os filtros, os modos Por Projeto/Por ciclo/Todas, a exportação CSV, o aviso no ciclo, o cartão da página Início e o módulo de
permissão `solicitacoes_oe` (ABI-02). Migration `B13_SolicitacoesConciliacaoOe` (quatro tabelas novas e o módulo de permissão).

**Bloco B14 (Épico 5 — análise e decisão das Solicitações de Conciliação, ADR-041):** a tela de análise (`/solicitacoes-oe/:id`) com a comparação, as
verificações recalculadas (Impede/Alerta), a prévia dos cadastros que a confirmação cria, as dependências, as alterações desde a abertura, os documentos, as
versões e o histórico (ABI-03); a confirmação numa só transação — os cadastros que faltam, a operação pelos serviços da aplicação, a decisão e a resposta ao OE
pelo outbox (`conciliacao.confirmada`) — e a recusa com o estado que deve prevalecer (`conciliacao.recusada`) e as dependentes em reanálise; a situação da
entrega da resposta (Aceita pelo middleware pelo despachante; Entregue ao OE pela rota do middleware); o conflito de versão (consulta, resultado da
conciliação e "Registrar regularização") (ABI-04). Migration `B14_DecisaoSolicitacoesOe` (dez colunas em `oe_solicitacoes`). Veja:

**B15 parte 2 (desligar o backend antigo, ADR-043):** configuração de desenvolvimento nos user-secrets da Api e do Worker (cópia do `backend/.env` por
`npm run config:migrar`), `dev:all` sem ler `backend/`, anexos em `backend-dotnet/uploads`, teste de fumaça (`tools/Techub.BaseInstalada.Smoke`), retenção
em T-SQL (`docs/retencao.sql`), geradores do Node aposentados (`tools/README.md`) e o mapa Node → .NET. Sem migration.

- [docs/historias.md](docs/historias.md) — histórias implementadas (situação, migration, rotas, telas, testes)
- [docs/mapa-node-dotnet.md](docs/mapa-node-dotnet.md) — onde ficou cada arquivo do Node citado na especificação e o inventário dos scripts do Node
- [docs/decisoes.md](docs/decisoes.md) — decisões de arquitetura (ADR) e diferenças intencionais em relação ao Node
- [docs/arquitetura.md](docs/arquitetura.md) — camadas, projetos Core e o guia para portar os próximos módulos
- [docs/portabilidade.md](docs/portabilidade.md) — inventário dos endpoints do Node (portado/pendente) e particularidades MySQL
- [docs/migration-vs-mssql.md](docs/migration-vs-mssql.md) — migration do EF × `generated/mssql.sql` do Node
- [docs/carga-ciclo-codigo.sql](docs/carga-ciclo-codigo.sql) — inicialização da SEQUENCE do código do ciclo depois da carga (ADR-019; a ferramenta de carga já faz)

## Pré-requisitos

- .NET SDK **10.0.400** ou superior da faixa 10.0.4xx (`global.json`, `rollForward: latestFeature`).
- SQL Server 2016+ (ou Azure SQL) para rodar a Api. Os testes não precisam de banco (EF InMemory), salvo a suíte opcional em SQL Server real
  (`tests/Techub.BaseInstalada.SqlServer.Tests`, ver [Testes](#testes)).
- Ferramenta do EF local: `dotnet tool restore` (manifesto em `.config/dotnet-tools.json`, `dotnet-ef` 10.0.13).

## Configuração (variáveis de ambiente)

Os nomes são os do antigo backend Node (os tokens, os hashes e os segredos cifrados já gravados continuam valendo com os mesmos valores). Nada de
segredo em `appsettings.json`. Fontes, da mais fraca para a mais forte (B15 parte 2, ADR-043):

1. `appsettings.json` (sem segredo);
2. **user-secrets**, só em Development — `UserSecretsId` `techub-base-instalada-api` (Api) e `techub-base-instalada-worker` (Worker), fora do
   repositório (`%APPDATA%\Microsoft\UserSecrets\<id>\secrets.json`). O ambiente de testes (`NODE_ENV=test`, o `ApiFactory`) **descarta** essa fonte
   (`ApiHostingExtensions.RemoveUserSecretsInTests`): os testes não herdam a configuração de quem os roda;
3. **variáveis de ambiente** (prevalecem; em homologação/produção são a fonte);
4. linha de comando.

**Desenvolvimento sem `backend/`.** Uma vez, na raiz e **antes de apagar `backend/`**:

```bash
npm run config:migrar                   # lê backend/.env e grava, com dotnet user-secrets set, só as chaves que cada projeto usa (nunca mostra valores)
npm run config:migrar -- --dry-run      # só mostra os nomes que seriam gravados
npm run config:migrar -- --env <arquivo>   # a partir de uma cópia de segurança do .env
npm run config:conferir                 # o que está definido na Api e no Worker (só nomes)
npm run dev:all                         # sobe Api + Worker + front; sem JWT_* para com "Configuração ausente ... npm run config:migrar"
```

O script (`scripts/migrar-config-para-dotnet.js`) é idempotente, ignora as chaves só do Node (`DB_*` do MySQL, `RETENTION_*`, `SMOKE_*`), avisa segredo JWT
com menos de 32 bytes e converte o `UPLOAD_DIR`: relativo (o Node resolvia a partir de `backend/`) ou dentro de `backend/` → `backend-dotnet/...`; ausente →
`backend-dotnet/uploads`; absoluto fora de `backend/` → mantido. Trocar uma chave depois: `dotnet user-secrets set <CHAVE> <valor> --project
src/Techub.BaseInstalada.Api` (as `WEBHOOK_*` e `DOMAIN_EVENTS_STRICT_MODE` também no Worker). A connection string continua na variável de usuário
`ConnectionStrings__BaseInstalada`. Procedimento completo: `../docs/configuracao-env.md`.

**Anexos.** Pasta padrão em desenvolvimento: `backend-dotnet/uploads` (no `.gitignore`; criada no primeiro anexo). O `dev:all` resolve `UPLOAD_DIR` relativo a
partir de `backend-dotnet/`. No `baseinstalada_dev` (07/12) a tabela `attachments` está vazia (0 registros): não houve arquivo a copiar nem caminho a converter;
o `storage_path` gravado é relativo à pasta (`ciclo/<id>/<uuid>.<ext>`), então mudar a pasta não exige conversão no banco — só copiar os arquivos.

| Variável | Obrigatória | Exemplo / padrão | Uso |
|---|---|---|---|
| `ConnectionStrings__BaseInstalada` | sim | `Server=srv;Database=base_instalada;User Id=app;Password=***;TrustServerCertificate=True` | Banco SQL Server |
| `JWT_SECRET` | sim | (mín. 32 caracteres) | Assinatura do token de acesso (HS256) |
| `JWT_EXPIRES_IN` | sim | `15m` | Validade padrão do acesso (`system_configs.JWT_EXPIRATION_MINUTES` prevalece) |
| `REFRESH_TOKEN_SECRET` | sim | (mín. 32 caracteres) | Assinatura do refresh token |
| `REFRESH_TOKEN_EXPIRES_IN` | sim | `7d` | Validade do refresh (formato do `jsonwebtoken`) |
| `NODE_ENV` / `APP_ENV` | não | `production`, `homologation`, `development` | Ambiente (health, eventos, CORS de localhost) |
| `CORS_ORIGINS` | não | `https://base.tecnoset.com.br,https://hml...` | Origens do front (em desenvolvimento, localhost é liberado) |
| `APP_PORT` | não | `3001` | Porta HTTP quando `ASPNETCORE_URLS` não é informado |
| `MAX_JSON_PAYLOAD_MB` | não | `5` | Limite do corpo da requisição |
| `Database__ApplyMigrationsOnStartup` | não | `false` | Aplica as migrations do EF na subida (use só em desenvolvimento) |
| `DOMAIN_EVENTS_STRICT_MODE` | não | `false` | `true`: evento fora do catálogo (ou operacional sem BU) não é gravado, como no Node |
| `UPLOAD_DIR` | não | `./uploads` (no `dev:all`: `backend-dotnet/uploads`) | Pasta dos anexos (`ciclo/<id>/<uuid>.<ext>`; o banco grava o caminho relativo a ela). Relativa à pasta de trabalho; o `dev:all` a resolve a partir de `backend-dotnet/`. Em homologação/produção, um caminho absoluto com backup |
| `FRONTEND_URL` | não | `http://localhost:5173` | Endereço do front nos links dos e-mails (aprovação, rejeição, redefinição de senha); a barra final é ignorada |
| `EXPOSE_PASSWORD_RESET_TOKEN` | não | `false` | `true`/`1`/`yes`/`y`/`on`: a recuperação de senha devolve o token (`dev_reset_token`). **Só em desenvolvimento** |
| `EXPOSE_APPROVAL_TOKEN` | não | `false` | Idem para o token de aprovação na resposta do cadastro. **Nunca em produção**: com o token, quem se cadastrou poderia se aprovar (ADR-023) |
| `SMTP_HOST`, `SMTP_PORT`, `SMTP_USER`, `SMTP_PASSWORD`, `SMTP_FROM_EMAIL`, `SMTP_FROM_NAME` | não | `587`, `no-reply@tecnoset.com.br`, `Gestao Base Instalada` | Reserva do SMTP quando a tela de configurações não gravou nada em `system_configs` (o banco prevalece, como no Node) |
| `SMTP_TLS_REJECT_UNAUTHORIZED` | não | `true` | Só do .NET: `false` aceita certificado não confiável no SMTP (o Node sempre aceita). Deixe `true` salvo servidor interno com certificado próprio |
| `LDAP_URL`, `LDAP_BASE_DN`, `LDAP_BIND_DN`, `LDAP_BIND_PASSWORD`, `LDAP_TIMEOUT_MS`, `LDAP_TLS_REJECT_UNAUTHORIZED`, `LDAP_TLS_USE_SYSTEM_CA`, `LDAP_TLS_CA_PEM`, `LDAP_TLS_SERVER_NAME`, `LDAP_TLS_SKIP_HOSTNAME_CHECK` | não | `5000`, `true`, `false`... | Reserva do AD/LDAP quando a tela não gravou nada (o banco prevalece). Mesmos nomes e padrões do Node. Usados também no login de conta AD (etapa 9a) |
| `LDAP_AUTH_USERNAME`, `LDAP_AUTH_PASSWORD` | não | — | Conta de consulta do AD vinda do ambiente quando o banco não tem nenhuma (vazias = `LDAP_BIND_DN`/`LDAP_BIND_PASSWORD`), como o `env.ts` do Node (etapa 9b) |
| `WEBHOOK_ENCRYPTION_KEY` | sim, para webhooks | 64 caracteres hex (ou base64 de 32 bytes) | Chave AES-256 dos segredos das assinaturas. **Mantenha a mesma usada até hoje** (a do antigo `backend/.env`, copiada pelo `config:migrar`): os segredos já gravados no banco só são decifrados com ela. Api (inclusão/alteração) e Worker (envio). Sem ela, a inclusão responde 500 com a mensagem da chave e o despachante põe as entregas em **DEAD_LETTER na hora** (segredo ilegível — reprocesse depois de corrigir). Bloco B13: cifra também o segredo de assinatura da integração com o OE (sem ela, gerar a chave e o segredo responde 503 e a rota de entrada recusa as chamadas com 401) |
| `WEBHOOK_WORKER_ENABLED` | não | `false` | Só o texto `true` liga o despachante (no Worker). Desde a etapa 10b Node e .NET usam o mesmo protocolo de reserva atômica: os dois lados (e várias instâncias) podem ficar ligados juntos — veja as condições em "Worker". Na Api, entra no `worker_enabled` do `/webhooks/health` |
| `WEBHOOK_WORKER_INTERVAL_MS`, `WEBHOOK_WORKER_BATCH_SIZE` | não | `5000`, `20` | Intervalo entre ciclos (de 1 s a 1 h) e tamanho do lote (eventos e entregas por ciclo, de 1 a 500); valor inválido = o padrão, fora da faixa = o limite (como o Node de 30/11; não impede a subida) |
| `WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS` | não | `600000` (10 min) | Entrega IN_FLIGHT há mais que isso (o processo caiu no meio do envio) volta para RETRY_SCHEDULED, vencida, a cada ciclo. De 1 min a 24 h (inválido = o padrão). **Maior que o maior `timeout_ms` das assinaturas com folga**, e o mesmo valor no Node e no .NET se os dois despachantes estiverem ligados |
| `WEBHOOK_ALLOW_PRIVATE_TARGETS` | não | `false` | `true`/`1`/`yes`/`y`/`on` libera destinos internos (loopback, redes privadas, CGNAT) — use em desenvolvimento/homologação (ex.: a assinatura "Middleware Local" em `localhost:3002`, recusada por padrão nos dois backends desde 30/11). Link-local/metadados (169.254.x), multicast e reservados continuam bloqueados. Mesma variável do Node |
| `WEBHOOK_ALLOWED_TARGET_NETWORKS` | não | `10.0.5.20, 192.168.10.0/24` | IPs/redes internas liberadas como destino (assinantes legítimos na rede interna, ex.: o Techub Middleware; `localhost` = `127.0.0.1` e `::1`), separados por vírgula, ponto e vírgula ou espaço. Item inválido = a Api/Worker não sobe (como o Node). **Configure antes de ligar em produção** — a mesma lista no Node e no .NET |
| `RATE_LIMIT_ENABLED` | não | `true` | Limite de requisições ligado (`false`/`0`/`no`... desliga), como o Node |
| `RATE_LIMIT_MAX`, `RATE_LIMIT_WINDOW_MS` | não | `300`, `60000` | Limite geral em `/api/v1` (menos o health), por IP e caminho; inteiro positivo (inválido = a Api não sobe, como o `env.ts`) |
| `AUTH_RATE_LIMIT_MAX`, `AUTH_RATE_LIMIT_WINDOW_MS` | não | `20`, `60000` | Limite estrito por IP e rota no login, troca obrigatória de senha, cadastro, recuperação/redefinição de senha, check-ad e no link de aprovação |
| `TRUST_PROXY` | não | `false` | O `trust proxy` do Express: `true` (primeiro IP do `X-Forwarded-For`), número de proxies à frente ou lista de redes (`loopback, 10.0.0.0/8`). **Atrás de proxy reverso, configure**: senão todos os usuários dividem o IP do proxy no limite de requisições (e a trilha grava o IP do proxy) |

O segredo precisa ter ao menos 32 bytes (exigência do HS256 no .NET). Se o segredo copiado do antigo `.env` for curto, o `config:migrar` avisa: grave
um valor longo com `dotnet user-secrets set` (as sessões abertas caem).

As senhas de SMTP e da conta de consulta do AD gravadas pela tela de configurações ficam em texto puro em `system_configs`, como o Node
grava (os dois backends leem a mesma tabela) — proteja o acesso ao banco e aos backups (ADR-023).

## Banco de dados

Crie o banco vazio com collation insensível a caixa e acento (o mesmo comportamento do `utf8mb4_0900_ai_ci` do MySQL):

```sql
CREATE DATABASE [base_instalada] COLLATE Latin1_General_CI_AI;   -- ou Latin1_General_100_CI_AI (a versão nova; a suíte de testes usa esta)
```

Migrations (em ordem): `20261126182703_InitialCreate` e `20261129195149_AddCicloCodigoSequence` (a **base**: o mesmo esquema do banco do Node) e,
desde as histórias, `20261130194643_B01_EmpresasAdminGlobal` (Empresa e administrador global, com as conversões de dados — ADR-028) e
`20261130205812_B02_Filiais` (só dados: o módulo `filiais` no catálogo e a conversão das filiais — ADR-029) e `20261130221628_B03_Projetos` (nome com 255,
origem, situações do Novo OE e as conversões da PRJ-01/PRJ-03 — ADR-030) e `20261130232340_B04_ContextoSessao` (a sessão do servidor com o contexto e
`refresh_tokens.session_id`, só esquema — ADR-031) e `20261201032513_B05_CatalogoEquipamentos` (catálogo de equipamentos: o nome do Modelo pode
repetir, a coluna `nome_normalizado`, o catálogo de permissões e a conversão da CAT-05 com as regras no banco — ADR-032) e
`20261201043249_B06_ClienteLoja` (Cliente (loja): endereço em campos, Tipo, Responsável, origem, as unicidades da CLI-01 em índices filtrados e o módulo
`clientes` no catálogo, sem conversão — ADR-033) e `20261201114656_B07_VinculoCliente` (Vínculo de Cliente: `vinculos_clientes` e
`vinculos_clientes_cobertura`, o módulo `vinculos_clientes` com o papel Administrador e os clientes excluídos logicamente de volta como Inativos — ADR-034)
e `20261201131347_B08_ConversaoLocalidades` (as colunas `codigo_loja_planilha`, `localidade_origem_id` e `observacao` em `clientes`, a tabela
`vinculos_clientes_origens` e a conversão da CLI-07 quando o relatório de verificação está sem impedimento — ADR-035).
A carga do MySQL é feita na base, antes das posteriores
([Carga dos dados](#carga-dos-dados-mysql--sql-server)).

Depois crie a estrutura por **um** dos caminhos (dentro de `backend-dotnet`):

```bash
# a) Migrations do EF (cria também a __EFMigrationsHistory)
dotnet tool restore
export ConnectionStrings__BaseInstalada="Server=...;Database=base_instalada;..."
dotnet ef database update --project src/Techub.BaseInstalada.Data --startup-project src/Techub.BaseInstalada.Data

# b) Script revisado (o mesmo conteúdo da migration), aplicado pelo DBA
#    docs/migration-initialcreate.sql  (gerado por `dotnet ef migrations script`)
```

A estrutura é idêntica à do `generated/mssql.sql` do antigo backend Node (0 diferenças, ver
`docs/migration-vs-mssql.md`), então a carga de dados do MySQL é cópia direta, tabela a tabela, na ordem das FKs, com os ids preservados e
`DBCC CHECKIDENT ('dbo.tabela', RESEED)` no fim — **use a ferramenta de carga** ([Carga dos dados](#carga-dos-dados-mysql--sql-server)), que faz isso, ajusta
a SEQUENCE do código do ciclo (o mesmo cálculo do `docs/carga-ciclo-codigo.sql`: maior sufixo existente + 1) e valida cada tabela. Numa carga manual, **depois
de copiar `base_instalada_ciclos`, rode `docs/carga-ciclo-codigo.sql`** (a migration `AddCicloCodigoSequence` já faz isso se a carga vier antes dela). Se o banco for criado pelo `mssql.sql` do Node
em vez da migration, registre a InitialCreate como aplicada e aplique a `AddCicloCodigoSequence`
(`docs/migration-addciclocodigosequence.sql`):

```sql
INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES (N'20261126182703_InitialCreate', N'10.0.13');
```

### Administrador global (bloco B01)

A migration `B01_EmpresasAdminGlobal` concede o privilégio de administrador global **só à conta `master`** (login aparado, sem caixa), com a concessão na
trilha. Os usuários com o perfil Administrador em alguma empresa não recebem o privilégio: aparecem em Administração Global › Relatório de
administradores (`GET /api/v1/admin-global/relatorio-administradores`), onde o administrador global concede a quem precisar. **Banco sem a conta
`master`** (caso do `baseinstalada_dev` em 30/11): ninguém fica com o privilégio — o DBA designa o primeiro administrador global com
[docs/conceder-admin-global.sql](docs/conceder-admin-global.sql) (troque o login; a concessão vai para a trilha). Depois, a concessão e a retirada são
pela tela (Gerenciar conta › "Administrador global" ou o relatório). O último administrador global ativo não perde o privilégio nem sai de ATIVO.

### Conversão das Business Units em empresas (EMP-05)

A migration B01 converte as BUs (código em maiúsculas, início da vigência = data de cadastro, Razão Social e CNPJ vazios) **só se o relatório de
tamanhos e formatos do código estiver vazio** (código com mais de 10 caracteres, com caractere fora de A-Z/a-z/0-9 ou repetido sem diferenciar
maiúsculas, nas BUs não excluídas). Com algum código no relatório, a migration aplica o esquema e não converte nada. Então:

1. O administrador global abre Administração Global › Empresas › "Conversão das Business Units" (ou `GET /api/v1/empresas/relatorios/codigo`).
2. Corrige cada código listado na edição da empresa ("Corrigir"): até a conversão, a trava do código não vale para as empresas listadas. A edição pede
   também Razão Social e CNPJ (cadastro completo).
3. Com o relatório vazio, aciona "Executar conversão" (`POST /api/v1/empresas/conversao`; com código ainda no relatório: 409 e nada gravado).
4. Completa as empresas do relatório de pendências do cadastro (sem Razão Social ou sem CNPJ) — elas continuam Ativas enquanto isso.

A marca da conversão fica em `system_configs` (`EMPRESAS_CONVERSAO_BU`); depois dela, a trava do código volta para todas as empresas.

### Conversão das filiais (FIL-01, bloco B02)

A migration `B02_Filiais` converte as filiais **só se o relatório estiver sem pendência**. O relatório olha as filiais não excluídas e as excluídas
logicamente que viram Inativas e lista: código com mais de 30 caracteres, código repetido na empresa sem diferenciar maiúsculas (a comparação é a da
collation do banco, a mesma do índice único — sem caixa, sem acento e sem os espaços à direita) e descrição com mais de 120 caracteres. A filial
excluída que repete o código de outra e **não tem uso** (nenhum ciclo, mesmo excluído, a usa como filial de saída ou de entrada) continua excluída,
fora do relatório e da unicidade; a que tem uso entra no relatório. A conversão: a excluída vira Inativa (`deleted_at` nulo, trilha `conversao_filial`
com a justificativa), o Código passa a Código da Filial no ERP e o Nome a Descrição (as colunas continuam `codigo`/`nome`, com 50/200: os limites de
30/120 são da aplicação), marca `FILIAIS_CONVERSAO_FIL01` em `system_configs`. Com pendência, a migration não falha e não converte nada:

1. O administrador global abre Administração Global › Conversão das filiais (ou `GET /api/v1/filiais/conversao`).
2. Corrige o código ou a descrição na edição da filial, na empresa dela (a edição já exige 30/120). A pendência de uma filial excluída com uso que não
   cabe nos limites só se corrige no banco (ela não aparece na tela até a conversão).
3. Aciona "Executar conversão" (`POST /api/v1/filiais/conversao`; com pendência: 409 `CONVERSION_BLOCKED_BY_REPORT` e nada gravado; já executada:
   409 `CONVERSION_ALREADY_EXECUTED`).

### Conversões dos projetos (PRJ-01 e PRJ-03, bloco B03)

A migration `B03_Projetos` aplica sempre o esquema (nome com 255, coluna `origem` com padrão INTERNO — os projetos atuais ficam Interno —, e o CHECK das
situações aceitando as cinco do Novo OE **e** as antigas CONCLUIDO/PAUSADO até a conversão). As duas conversões rodam na migration **só sem pendência**
no relatório de cada uma; com pendência, a migration não falha e não converte:

- **Segmento (PRJ-01):** pendência = projeto não excluído com Segmento diferente de Corporativo e de Governo (sem caixa e sem acento). A conversão grava o
  valor igual a um da lista na forma da lista (trilha `conversao_segmento_projeto`), marca `PROJETOS_SEGMENTO_PRJ01`.
- **Situações (PRJ-03):** pendências entre os não excluídos = nome repetido na empresa, código com mais de 10, código repetido, sem Data de Início. A
  conversão: CONCLUIDO → ENCERRADO, PAUSADO → BLOQUEADO, o excluído com CANCELADO (a "inativação" antiga) → INATIVO sem `deleted_at` — salvo o que repete
  o código ou o nome de outro projeto da empresa, ou voltaria com código acima de 10 ou sem Data de Início (continua excluído e aparece no relatório) —,
  códigos em maiúsculas (trilha `conversao_projeto`), marca `PROJETOS_CONVERSAO_PRJ03` e, na mesma transação, **as regras no banco**: CHECK das cinco
  situações, `chk_projetos_codigo_tamanho` (até 10 para os não excluídos), `chk_projetos_data_inicio_obrigatoria` e o índice único
  `ux_projetos_bu_nome_active` (nome na empresa, sem caixa nem acento, entre os não excluídos).

Depois da correção:

1. O administrador global abre Administração Global › Conversão dos projetos (ou `GET /api/v1/projetos/conversao/segmento` e `/situacoes`).
2. Corrige na edição do projeto, na empresa dele: Segmento (Corporativo, Governo ou vazio), nome, Data de Início e código — até a conversão das
   situações, a trava do código (PRJ-02) não vale para o projeto listado com código acima de 10 ou repetido.
3. Aciona "Executar conversão" (`POST /api/v1/projetos/conversao/segmento` e `/situacoes`; com pendência: 409 `CONVERSION_BLOCKED_BY_REPORT`, nada
   gravado; já executada: 409 `CONVERSION_ALREADY_EXECUTED`). **A conversão das situações executa DDL** (CHECKs e índice): o login da aplicação precisa
   de `ALTER` na tabela `projetos` nesse momento — sem ele, a transação inteira é desfeita e nada muda (alternativa: o DBA roda a conversão pela
   migration em outro banco ou concede a permissão só para a execução).

### Sessão do servidor e contexto (bloco B04)

A migration `B04_ContextoSessao` só cria a tabela `user_sessions` (vazia) e `refresh_tokens.session_id`. Na virada:

- **Tokens de acesso anteriores ao B04** (sem `sid`) respondem 401 `INVALID_SESSION`; a tela renova a sessão sozinha e o refresh token antigo ganha uma
  sessão nova, **sem empresa** (com uma só empresa disponível, ela é assumida; com mais, a tela "Selecione a empresa").
- **Logout, troca de senha e o encerramento das sessões pelo administrador** apagam os refresh tokens: a sessão deixa de valer na hora (o token de acesso
  dela passa a 401), não mais só no fim dos minutos do token.
- **Integrações que chamam a Api com usuário e senha** (o escopo contratado, enquanto a credencial técnica da ABI-01 não existe): o cabeçalho
  `x-business-unit-id` é ignorado. Com uma só empresa disponível para o usuário da integração, a sessão a assume na primeira chamada; com mais, chame
  `POST /api/v1/auth/active-business-unit` `{ "businessUnitId": N }` (ou `PUT /api/auth/context`) logo depois do login.
- **Vínculos sem abrangência** (AJ-USR-02): o vínculo sem nenhuma linha de `user_project_access` deixou de valer a empresa inteira — não dá acesso a
  nenhum Projeto até o administrador definir "Todos os Projetos da empresa" ou "Projetos selecionados" (Configurações › Usuários › "Vínculos sem
  abrangência" ou Gerenciar conta). No `baseinstalada_dev`: 8 de 13 vínculos em 30/11; **resolvido em 07/12** — 0 vínculos sem abrangência e 0 usuários
  ativos sem empresa disponível (abrangência definida pelo serviço; contas sem papel claro inativadas). Evidência em
  `Avaliacao/evidencias/conversoes/correcoes-dev-2026-12-07.md`.
- **Login sem empresa disponível** (não administrador global, sem vínculo vigente com empresa Ativa): recusado com "Não foi possível concluir a autenticação.
  Entre em contato com o administrador." (403 `LOGIN_NOT_ALLOWED`, trilha `falha_login` "sem empresa disponível").

### Conversão do catálogo de equipamentos (CAT-05, bloco B05)

A migration `B05_CatalogoEquipamentos` aplica sempre: a saída do índice único do nome do Modelo (`ux_modelos_ativo_bu_nome_active`), a coluna computada
`nome_normalizado` (forma normalizada do nome) em `fabricantes`, `tecnologias` e `tipos_ativo` e os quatro módulos no catálogo de permissões. A
**conversão** roda na migration só com o relatório de verificação sem pendência (Modelo sem Part Number ou sem Código de Terceiros; Part Number ou
Código de Terceiros repetido na empresa; Part Number acima de 60; Código de Terceiros acima de 40; nome acima de 120; nome repetido pela forma
normalizada — inclusive com o excluído que tem uso). O excluído logicamente sem uso que repete outro (ou que voltaria fora das regras) continua excluído;
os demais excluídos voltam como Inativos (trilha `conversao_<tabela>`); marca `CATALOGO_CONVERSAO_CAT05`; e, na mesma transação, as regras no banco: nome
com 120, Part Number com 60, Código do Produto (a coluna `codigo_terceiros` do Modelo) com 40, os índices únicos `ux_<tabela>_bu_nome_normalizado`,
`ux_modelos_ativo_bu_part_number` e `ux_modelos_ativo_bu_codigo_produto` e o CHECK `chk_modelos_ativo_pn_codigo_obrigatorios`. Com pendência, nada é
convertido nem aplicado (a migration não falha). Depois:

1. Quem tem `modelos_ativo` consultar vê as pendências da empresa em Cadastros › Catálogo de Equipamentos › Modelos › "Relatório de verificação"
   (`GET /api/v1/cadastros/modelos-ativo/relatorio-conversao`) e corrige pela tela ("Corrigir"). Antes da conversão, a edição aceita a correção do Part
   Number e o preenchimento/correção do Código do Produto do Modelo listado, mesmo em uso.
2. O administrador global confere o relatório de todas as empresas em Administração Global › "Conversão do catálogo" (`GET /api/v1/cadastros/conversao`)
   e aciona "Executar conversão" (`POST /api/v1/cadastros/conversao`; com pendência: 409 `CONVERSION_BLOCKED_BY_REPORT` com as pendências nos detalhes,
   nada gravado; já executada: 409 `CONVERSION_ALREADY_EXECUTED`). **A conversão executa DDL** (tamanhos, índices, CHECK): o login da aplicação precisa de
   `ALTER` em `fabricantes`, `tecnologias`, `tipos_ativo` e `modelos_ativo` nesse momento — sem ele, a transação inteira é desfeita e nada muda.
3. Depois da conversão, a **integração do escopo contratado** que criar Modelo sem Código do Produto (`modelo.codigoTerceiros`) tem o item recusado pelo
   banco (CHECK dos obrigatórios) — a conferência e a mensagem são da ABI-12/AJ-ABI-01.

No `baseinstalada_dev`: em 01/12, 1 Modelo sem Part Number e sem Código de Terceiros; **convertido em 07/12** — o Modelo foi corrigido pelo serviço,
a conversão foi executada (marca `CATALOGO_CONVERSAO_CAT05`, relatório com 0 pendências) e os CHECKs/índices ficaram confiáveis. Evidência em
`Avaliacao/evidencias/conversoes/correcoes-dev-2026-12-07.md`.

### Conversão das Localidades e dos vínculos atuais (CLI-07, bloco B08)

A migration `20261201131347_B08_ConversaoLocalidades` cria as colunas da conversão em `clientes` e a tabela `vinculos_clientes_origens` e **converte** só
com o relatório de verificação **sem impedimento** (com impedimento, nada é convertido e a migration não falha). Impedimentos: Código de Terceiros da
Localidade fora de `CCCCCC/LL` ou repetido na empresa depois de completado com zeros (inclusive com Localidades excluídas e clientes atuais); CNPJ +
endereço de outro cliente; Número acima de 10; nome acima do Nome Fantasia; Localidade Inativa/excluída com ciclo não encerrado; ligação antiga com Aditivo
(até a ABI-13); ligações sobrepostas com coberturas diferentes; vigência invertida. Pendências (não impedem): código pendente (com o `codigo_localidade`),
loja sem Data de Envio/Implantação nos ciclos do Projeto (o vínculo não é criado), CNPJ inválido, endereço incompleto, código do cliente atual fora do
formato. A conversão: cada Localidade vira Cliente (loja), com a Razão Social do pai, o nome como Nome Fantasia, o código completado e conferido (sem
código: pendente, "Código da loja na planilha" = `codigo_localidade`) e a Localidade de origem; o pai com Localidades e sem ciclo próprio fica Inativo com
"Convertido em lojas"; os ciclos passam à loja (o `localidade_id` fica); cada ligação antiga vira Vínculo de Cliente das lojas com ciclo no Projeto/Contrato
(Vigência Inicial = menor Data de Envio ou de Implantação; desativada = Encerrado na data da desativação; de cliente inativado = Encerrado na data da
inativação), com as origens; o módulo `localidades` sai do catálogo; marca `CLIENTES_CONVERSAO_CLI07`. Tudo numa transação, com a trilha
`conversao_*`. As tabelas antigas ficam preservadas. Depois:

1. A correção dos impedimentos é na origem: Localidades pela tela de Localidades (que continua até a conversão), clientes pela tela de Clientes, ciclos pela
   Base Instalada. As ligações antigas não têm mais tela (correção por script de dados aprovado).
2. O administrador global confere o relatório de todas as empresas em Administração Global › "Conversão das Localidades"
   (`GET /api/v1/clientes/conversao-localidades`) e aciona "Executar conversão" (`POST`; com impedimento: 409 `CONVERSION_BLOCKED_BY_REPORT` com os
   impedimentos nos detalhes, nada gravado; já executada: 409 `CONVERSION_ALREADY_EXECUTED`). **Sem DDL**: só dados.
3. Depois da marca, `/api/v1/localidades*` responde 404 "Rota não encontrada." e a tela de Localidades avisa onde ficaram as lojas.
4. Os scripts de carga da planilha do Node (`import_base_instalada.js` e `cleanup_and_localidades.js`, em `backend/scripts`) ficam **aposentados**; com o
   backend Node desligado (B15 parte 2) eles saem junto com a pasta — tinham credenciais do MySQL no código ([docs/mapa-node-dotnet.md](docs/mapa-node-dotnet.md)). A carga passa a ser a importação do escopo contratado (AJ-API-01) ou a integração.

No `baseinstalada_dev`: em 01/12, não convertido (2 impedimentos — Código de Terceiros fora do formato nas duas Localidades de teste); **convertido em
07/12** — impedimentos corrigidos e conversão executada (marca `CLIENTES_CONVERSAO_CLI07`: 2 lojas criadas, 8 ciclos repontados, 6 Vínculos de Cliente;
`/api/v1/localidades*` passou a responder 404). Evidência em `Avaliacao/evidencias/conversoes/correcoes-dev-2026-12-07.md`.

### Conversão de Contratos e Ativos (ABI-12, bloco B10)

A migration `20261201160914_B10_EventosVersaoCodigosAtivo` aplica sempre: o padrão 1 da versão do ciclo e as versões atuais + 1 (ABI-14); os CHECKs
`CK_ativos_status` (só ATIVO/BAIXADO), `chk_ativos_numero_serie_tamanho` (≤ 100) e `chk_contratos_numero_tamanho` (≤ 50) **WITH NOCHECK** — as linhas
antigas não são conferidas, toda gravação nova é — e o módulo `ativos_reversao_baixa` com o papel Administrador. A **conversão** roda na migration só com o
relatório de verificação vazio (número do Contrato acima de 50 ou repetido no Projeto sem diferenciar maiúsculas; número de série acima de 100 ou repetido na
empresa depois da normalização — Contratos e Ativos não excluídos): número do Contrato sem os espaços das pontas, número de série sem espaços nas pontas, em
maiúsculas e com espaços simples, INATIVO/DESCARTADO → BAIXADO, EM_MANUTENCAO → ATIVO com o status operacional EM_MANUTENCAO no ciclo vigente, trilha por
registro e a marca `ATIVOS_CONVERSAO_ABI12`. No fim, cada CHECK é conferido de novo quando nenhuma linha o viola. Com pendência, nada é convertido (a
migration não falha). Depois:

1. Corrija os registros pelas telas (o número do Contrato em Contratos, o número de série em Ativos, na empresa de cada um).
2. O administrador global confere o relatório em Administração Global › "Conversão de Contratos e Ativos" (`GET /api/v1/ativos/conversao`) e aciona
   "Executar conversão" (`POST`; com pendência: 409 `CONVERSION_BLOCKED_BY_REPORT`; já executada: 409 `CONVERSION_ALREADY_EXECUTED`). **Sem DDL**: só dados.
   Nenhum valor é truncado.

No `baseinstalada_dev` (01/12): relatório vazio — a migration converteu (nada a converter) e os três CHECKs ficaram confiáveis (evidência em
`Avaliacao/evidencias/conversoes/`).

### Conversão dos ciclos Inativos, da exclusão lógica e dos ciclos de Aditivo (ABI-07 e ABI-13, bloco B11)

A migration `20261201173413_B11_MaquinaEstadosConferenciaAditivo` converte sempre (não há pendência que impeça): o ciclo **Inativo** não excluído passa a
**Encerrado** com o motivo "Inativo na Base Instalada", a data de encerramento = a data registrada da inativação (`data_fim`; sem ela, fica sem data), o
histórico `INATIVO → ENCERRADO` e a trilha `conversao_ciclo_inativo`; o **Cancelado com exclusão lógica** volta a aparecer (trilha
`conversao_ciclo_exclusao_logica`); o ciclo que aponta para um **Aditivo com Contrato pai** passa ao Contrato pai com o Aditivo no campo novo (trilha
`conversao_ciclo_aditivo`; na migration a coluna nasce vazia — a mesma conversão roda pela aplicação quando o Contrato pai do Aditivo antigo é informado pela
primeira vez). Marca `CICLOS_CONVERSAO_ABI07`. O CHECK do status (sem INATIVO) nasce WITH NOCHECK e é conferido de novo quando nada o viola. O que a
conversão não resolve aparece no relatório (`GET /api/v1/base-instalada/conversao/relatorio`, administrador global): Inativos com exclusão lógica,
convertidos sem data, ciclos excluídos em outro status e ciclos em Aditivo sem Contrato pai — corrija o Contrato pai em Contratos; os ciclos encerrados
são somente leitura (regularização por script). No `baseinstalada_dev` (01/12): relatório vazio, 3 Cancelados voltaram a aparecer, CHECKs e FKs confiáveis
(evidência em `Avaliacao/evidencias/conversoes/`).

## Carga dos dados (MySQL → SQL Server)

`tools/Techub.BaseInstalada.DataLoad` copia os dados do MySQL atual (Node) para o SQL Server **criado pelas migrations até a de base**
(`20261129195149_AddCicloCodigoSequence`, o mesmo esquema do Node — ADR-026/ADR-028). A ferramenta lê a estrutura do modelo-alvo dessa migration (não do
modelo atual, que já tem as colunas das histórias) e recusa um destino com migrations posteriores. Depois da carga, o `database update` aplica as
migrations posteriores, que trazem as conversões de dados (ex.: a B01 converte as BUs em empresas e concede o privilégio ao `master`). Ordem pelas FKs do modelo
do EF, ids preservados (`SqlBulkCopy` com `KeepIdentity`, FKs e CHECKs conferidos), uma transação por tabela, colunas geradas do MySQL (`active_*_key`,
`single_active_cycle_key`) não copiadas (o SQL Server calcula), `tinyint(1)` → `bit`, enum/JSON/texto → `nvarchar` (tamanho conferido em UTF-16), DECIMAL exato,
horários copiados como estão (a sessão do MySQL usa `time_zone = '-03:00'`, o horário de parede de São Paulo que os dois backends gravam), datas zero/inválidas
relatadas, **linhas órfãs** (FK apontando para pai inexistente) conferidas antes de gravar. Depois: `DBCC CHECKIDENT`, SEQUENCE do código do ciclo e validação
por tabela (contagem, somas das colunas-chave e hash do conteúdo lido de volta, contra a origem filtrada quando há órfãs puladas/anuladas). As tabelas de controle
do Knex ficam de fora.

```bash
cd backend-dotnet
export BI_DATALOAD_MYSQL="Server=mysql;Port=3306;Database=<banco do Node>;User ID=leitura;Password=***"   # login só com SELECT
export ConnectionStrings__BaseInstalada="Server=sql;Database=base_instalada;User Id=carga;Password=***;TrustServerCertificate=True"
# sem as duas variáveis, a ferramenta para com "Configuração ausente: defina a(s) variável(is) de ambiente ..." (código 3) — nunca passe a conexão na linha de comando

# 0) Banco novo SÓ até a migration de base (o esquema do Node):
dotnet ef database update 20261129195149_AddCicloCodigoSequence --project src/Techub.BaseInstalada.Data --startup-project src/Techub.BaseInstalada.Data

# 1) Dry-run: só lê (nada é gravado). Contagens, colunas origem × destino, valores que não cabem/convertem, duplicidades prováveis nos índices únicos,
#    linhas órfãs por FK, situação do destino e o número da SEQUENCE.
dotnet run --project tools/Techub.BaseInstalada.DataLoad -- --dry-run
#    a base tem órfãs conhecidas (sobras de limpezas de teste): o mesmo dry-run tratando-as (pula/anula, com aviso) — confira o relatório
dotnet run --project tools/Techub.BaseInstalada.DataLoad -- --dry-run --skip-orphans

# 2) Execute: confere tudo de novo e só grava se não houver erro.
dotnet run --project tools/Techub.BaseInstalada.DataLoad -- --execute
#    destino com linhas (ex.: um teste anterior): recusa; para APAGAR tudo antes e copiar de novo
dotnet run --project tools/Techub.BaseInstalada.DataLoad -- --execute --truncate-target
#    a carga do corte, com as órfãs puladas/anuladas (o MySQL não é alterado)
dotnet run --project tools/Techub.BaseInstalada.DataLoad -- --execute --truncate-target --skip-orphans

# 3) Depois da carga, as migrations posteriores à base (com as conversões de dados) — a ferramenta lembra no fim do --execute:
dotnet ef database update --project src/Techub.BaseInstalada.Data --startup-project src/Techub.BaseInstalada.Data
```

Num banco que já passou da base (B01 aplicada), a carga recusa ("migrations que esta ferramenta não conhece como base da carga"): recrie o banco até
a base e carregue de novo (`--truncate-target` não desfaz migrations).

- **Linhas órfãs** (filho com FK apontando para um pai que não existe — sobras de limpezas feitas no MySQL com a checagem de FK desligada): a conferência
  verifica **todas as FKs do modelo** contra as linhas **mantidas** do pai, **em cascata** (linha de pai pulada deixa os filhos órfãos; valor NULL não é
  conferido, como no SQL Server). **Sem `--skip-orphans`, qualquer órfã é erro**: o dry-run termina BLOQUEADO (saída 1) e o `--execute` recusa sem gravar
  nada (antes ele gravava tabela a tabela e quebrava no meio, na FK do SQL Server). **Com `--skip-orphans`** (aviso no relatório):
  - FK em coluna **NOT NULL** com pai inexistente/pulado → a linha é **pulada** (e os filhos dela, em cascata);
  - FK em coluna **anulável** → a linha é copiada com a coluna **anulada** — salvo se um CHECK da tabela exige a coluna preenchida (`[coluna] is not null`,
    caso do `chk_user_project_access_scope`: acesso `PROJECT_RESTRICTED` sem projeto seria recusado pelo banco, e virar `GLOBAL_BU` ampliaria o acesso), aí
    a linha é **pulada**;
  - a FK para a própria tabela (`base_instalada_ciclos.ciclo_substituto_id`, gravada no fim) segue a regra da anulável: ciclo referenciado pulado ou
    inexistente → coluna anulada.

  As linhas puladas não entram nos outros achados (conversões, duplicidades) nem no cálculo da SEQUENCE (só os ciclos que vão para o destino). A validação
  compara o destino com a origem **filtrada**: contagem e somas do MySQL menos as linhas puladas e os valores anulados; hash das linhas gravadas × lido de
  volta. Na base de 30/11 a varredura achou 1.188 órfãs — `ciclo_status_history.ciclo_id` (1.141), `cliente_contratos.cliente_id`/`contrato_id` (20 + 20,
  em boa parte as mesmas linhas) e `user_project_access.projeto_id` (7) —, todas **puladas** com a opção (as três primeiras são NOT NULL; a última, pelo CHECK).

- Opções: `--skip-orphans` (acima), `--batch-size N` (5000), `--timeout S` (600 s por comando), `--report-dir PASTA` (`./dataload-reports`). **Connection string só por variável de
  ambiente** (nunca na linha de comando); nenhuma é escrita no console nem no relatório.
- Relatórios `dataload-<modo>-<data>.txt` e `.json`: por tabela, linhas na origem/destino, órfãs puladas, colunas puladas, achados (erro/aviso, quantidade e
  até 10 chaves primárias de exemplo — **nunca os valores**, que podem ser dados pessoais), as **órfãs por FK** (ação, linhas puladas e anuladas, quantas por
  pai pulado em cascata, quantos valores ausentes no pai e até 20 deles — só ids) e a validação; no resumo, o total de linhas órfãs puladas e de valores de FK
  anulados. Saída: `0` ok, `1` bloqueado (erros nos dados, inclusive órfãs sem `--skip-orphans`: nada gravado), `2` recusado (destino não pronto ou com linhas
  sem `--truncate-target`), `3` uso inválido, `4` falha na cópia/validação.
- **Recusa** (nada é gravado): destino sem as migrations do EF desta versão (ou com migrations que ela não conhece), sem a SEQUENCE, sem alguma
  tabela/coluna do modelo; destino com linhas sem `--truncate-target`; qualquer erro na conferência (tabela/coluna obrigatória ausente na origem, tipo
  incompatível, texto maior que a coluna, inteiro fora da faixa, DECIMAL que não cabe, data zero em coluna obrigatória, JSON inválido, valor fora do CHECK,
  NULL em coluna obrigatória, linha órfã sem `--skip-orphans`). Falha no meio da cópia: a tabela é desfeita, as anteriores ficam — rode de novo com
  `--execute --truncate-target`.
- Permissões: no MySQL, `SELECT` no esquema (e leitura do `information_schema`). No SQL Server, `SELECT`/`INSERT`/`DELETE` nas tabelas, `ALTER` nas tabelas
  (o `KeepIdentity`, o `TableLock` e o `DBCC CHECKIDENT` exigem) e `ALTER` na SEQUENCE `dbo.seq_base_instalada_ciclo_codigo` — na prática, `db_owner` do banco
  durante a carga (ou `db_datareader` + `db_datawriter` + `db_ddladmin`).
- **Anexos**: os arquivos não estão no banco. Copie a pasta `UPLOAD_DIR` de origem (no corte do Node: a pasta de anexos dele; em desenvolvimento o destino é `backend-dotnet/uploads`) (subpastas `ciclo/<id do ciclo>/<uuid>.<ext>`, os caminhos gravados em
  `attachments.storage_path`) para o `UPLOAD_DIR` do .NET, preservando a estrutura (ex.: `robocopy <origem> <destino> /E` ou `rsync -a`). As fotos de perfil
  estão no banco (`user_profile_photos.content`) e vêm na carga.
- Roteiro do corte: parar as gravações do Node (janela de manutenção), banco até a migration de base, `--dry-run --skip-orphans` até ficar sem erros (e
  as órfãs relatadas conferidas), `--execute --truncate-target --skip-orphans`, `dotnet ef database update` (migrations posteriores: conversões — conferir o
  relatório de código das empresas e o administrador global, seções acima), copiar os anexos, subir a Api/Worker .NET e conferir (login, uma listagem, um
  anexo, o `/webhooks/health`).

## Rodar

```bash
cd backend-dotnet
dotnet build                                   # sem warnings (TreatWarningsAsErrors)
dotnet run --project src/Techub.BaseInstalada.Api
# GET http://localhost:<porta>/api/health  →  { success: true, message: "Health check", data: { status: "ok", ... } }
```

Em desenvolvimento, use `npm run dev:all` na raiz (Api na porta 3000, a que o front chama, Worker e front). Depois de subir, o teste de fumaça confere a
Api no ar: `dotnet run --project tools/Techub.BaseInstalada.Smoke -- --url http://localhost:3000` ([Ferramentas](#ferramentas)).

### Worker (despachante de webhooks)

```bash
cd backend-dotnet
export ConnectionStrings__BaseInstalada="Server=...;Database=base_instalada;..."   # o mesmo banco da Api
export WEBHOOK_ENCRYPTION_KEY="<a mesma chave da Api>"
export WEBHOOK_WORKER_ENABLED=true
export WEBHOOK_ALLOWED_TARGET_NETWORKS="10.0.5.20/32"   # se houver assinante em IP interno (a mesma lista da Api)
dotnet run --project src/Techub.BaseInstalada.Worker
# log: "[WebhookWorker] Starting — interval 5000ms, batch 20, IN_FLIGHT recovery after 600000ms";
# a tela de webhooks mostra "Envio automático em execução"
```

O Worker é um processo separado da Api (host genérico, sem HTTP de entrada): recupera as entregas presas em IN_FLIGHT, lê os eventos de domínio gravados
(`domain_events`), cria as entregas de cada assinatura e envia com a assinatura HMAC, as tentativas e os atrasos do Node (sem seguir redirecionamento). A
cada 30 s ele registra um batimento em `system_configs` (`WEBHOOK_WORKER_HEARTBEAT`), que a Api usa no `GET /api/v1/webhooks/health`.

**Estado diário dos ciclos (bloco B15, ABI-15).** No mesmo laço, a cada minuto, o Worker confere a rotina diária: com a integração com o OE habilitada
(Configurações › Integração com o OE) e depois do horário `OE_HORARIO_ESTADO_DIARIO`, roda uma execução Diária por dia em cada empresa Ativa; os lotes
vão para o outbox e o próprio despachante os entrega. Não há agendador separado — sem `WEBHOOK_WORKER_ENABLED=true`, a rotina diária não roda (o
"Executar agora" e a carga inicial pela tela continuam funcionando, e as entregas ficam esperando o despachante).

**Node e .NET juntos (histórico: valeu até a B15 parte 2, quando o Node foi desligado; as condições continuam valendo para várias instâncias do Worker .NET).** O Node de 30/11 reserva cada entrega com o mesmo `UPDATE ... SET status = 'IN_FLIGHT', updated_at =
agora WHERE id = ? AND (PENDING ou RETRY_SCHEDULED vencida)` + linhas afetadas do .NET: despachantes dos dois lados — e várias instâncias de cada um —
podem ficar ligados sobre o mesmo banco sem enviar a mesma entrega duas vezes, desde que:

1. o Node esteja na versão de 30/11 ou posterior (as anteriores gravavam IN_FLIGHT sem condição e podem enviar em dobro — nesse caso, **um lado só**);
2. os dois usem o **mesmo banco** (a coordenação é só pela linha de `webhook_deliveries`);
3. `WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS` seja **o mesmo nos dois** e maior que o maior `timeout_ms` das assinaturas com folga (padrão 10 min) — senão a
   recuperação de um lado devolve à fila uma entrega que o outro ainda está enviando — e os relógios dos servidores estejam sincronizados (NTP);
4. a `WEBHOOK_ENCRYPTION_KEY` seja **a mesma** (com outra chave, o lado que reservar põe a entrega em DEAD_LETTER: segredo ilegível);
5. a política de destino seja **a mesma** (`WEBHOOK_ALLOW_PRIVATE_TARGETS` e `WEBHOOK_ALLOWED_TARGET_NETWORKS`) — senão a mesma entrega vira FAILED ou é
   enviada conforme o lado que a reservar.

A criação das entregas (fase A) é idempotente nos dois (`idempotency_key` único); a contagem de falhas seguidas de um evento (5 = ERROR) é de cada processo.

## Rotas novas das histórias (bloco B01)

| Rota | Quem | Faz |
|---|---|---|
| `GET /api/v1/empresas?search&cnpj&status=ATIVA,INATIVA&sort&order&page&pageSize` | administrador global | lista das empresas (todas as situações) |
| `GET /api/v1/empresas/export` | administrador global | a lista em .xlsx (mesmos filtros) |
| `GET /api/v1/empresas/:id` · `GET /api/v1/empresas/:id/alteracoes` | administrador global | detalhe (com `codigo_editavel`, `cnpj_editavel`, `acoes_situacao`) e histórico |
| `POST /api/v1/empresas` · `PUT /api/v1/empresas/:id` | administrador global | cadastro (EMP-01) e edição com `version` (EMP-02) |
| `POST /api/v1/empresas/:id/situacao` `{ acao, justificativa }` | administrador global | BLOQUEAR, INATIVAR, REATIVAR, ENCERRAR (EMP-03) |
| `GET /api/v1/empresas/relatorios/codigo` · `/relatorios/pendencias` · `POST /api/v1/empresas/conversao` | administrador global | relatórios e conversão das BUs (EMP-05) |
| `PUT /api/users/:id/global-admin` `{ is_global_admin }` | administrador global | concessão/retirada do privilégio (AJ-USR-01) |
| `GET /api/v1/admin-global/relatorio-administradores` | administrador global | Administradores sem o privilégio (AJ-USR-01) |

Sem o privilégio: 403 `GLOBAL_ADMIN_REQUIRED` ("Acesso restrito ao administrador global."), com a negação na trilha. `GET /api/auth/me` e
`GET /api/users/:id` trazem `isGlobalAdmin`. Mudanças em rotas antigas: `GET /api/business-units` exige a leitura de `usuarios` (vincular usuários) e
`POST /api/business-units` saiu (o módulo `business_units` saiu do catálogo); sem o cabeçalho de empresa, as rotas administrativas são só do
administrador global (os demais: 400 `BUSINESS_UNIT_HEADER_MISSING`, com a trilha — desde o bloco B04, sem empresa ativa na sessão: 403 genérico, ver abaixo).

## Rotas das histórias (bloco B02)

| Rota | Quem | Faz |
|---|---|---|
| `POST /api/v1/filiais` · `PUT/PATCH /api/v1/filiais/:id` | `filiais` incluir / alterar | cadastro e edição no modelo do OE (FIL-01); a situação enviada é ignorada; erros todos de uma vez, um por campo |
| `POST /api/v1/filiais/:id/inativar` `{ justificativa, version? }` | `filiais` excluir | inativação; 409 `FILIAL_EM_USO` com os ciclos não encerrados nos detalhes |
| `POST /api/v1/filiais/:id/reativar` `{ justificativa, version? }` | `filiais` alterar | reativação |
| `GET /api/v1/filiais/conversao` · `POST /api/v1/filiais/conversao` | administrador global | relatório e execução da conversão das filiais atuais |
| `DELETE /api/v1/filiais/:id` | — | **saiu** (404 "Rota não encontrada."): não há exclusão de filial |

Mudanças em rotas existentes (AJ-BI-03): `GET /api/v1/lookups/filiais` devolve só as Ativas com o rótulo "Código - Descrição"; `GET /api/v1/base-instalada/:id`
traz `filial_saida_status` e a NF de devolução (`nf_devolucao_*`, com `nf_devolucao_filial_entrada_codigo/_nome/_status`); a inclusão do ciclo confere a
filial de saída e a alteração só quando o valor muda (erro no campo `filial_saida_id`), e a transição para DEVOLVIDO confere a filial de entrada
("Filial de entrada não está ativa." / "Filial não encontrada ou não pertence à empresa ativa.").

## Rotas das histórias (bloco B03)

| Rota | Quem | Faz |
|---|---|---|
| `GET /api/v1/projetos?search&status=ATIVO,BLOQUEADO&segmento&periodo_inicio&periodo_fim&sort&order&page&pageSize` | `projetos` consultar | lista (PRJ-05): busca única por código ou nome sem acento/caixa, várias situações, Segmento, período de vigência (cruza o período), pela abrangência do usuário; traz `origem` |
| `GET /api/v1/projetos/export` | `projetos` consultar | a lista em .xlsx (com a Origem) |
| `GET /api/v1/projetos/:id` | `projetos` consultar | detalhe com `acoes_situacao`, `somente_leitura`, `codigo_editavel`/`motivo_codigo_bloqueado`, `pode_excluir`/`motivo_exclusao_bloqueada`, `relacionamentos`, `contratos` e `lojas`; fora da abrangência: 403 `projeto-fora-do-contexto` (com a negação na trilha) |
| `POST /api/v1/projetos` · `PUT/PATCH /api/v1/projetos/:id` | `projetos` incluir / alterar | cadastro (PRJ-01) e edição com `version` (PRJ-02); situação, origem e empresa enviadas são ignoradas; erros todos de uma vez, um por campo |
| `POST /api/v1/projetos/:id/inativar` · `/bloquear` · `/encerrar` · `/cancelar` `{ justificativa, version? }` | `projetos` excluir | situação (PRJ-03); encerrar/cancelar recusados com 409 `PROJETO_COM_PENDENCIAS` (ciclos não encerrados e Contratos Ativos nos detalhes) |
| `POST /api/v1/projetos/:id/reativar` `{ justificativa, version? }` | `projetos` alterar | reativação (PRJ-03) |
| `DELETE /api/v1/projetos/:id` | `projetos` excluir | **exclusão lógica** só sem relacionamento (PRJ-04): 409 `PROJETO_COM_VINCULOS`; não cancela mais |
| `GET`/`POST /api/v1/projetos/conversao/segmento` · `/situacoes` | administrador global | relatórios e execução das conversões dos projetos atuais |

Mudanças em rotas existentes: Contratos, vínculos cliente × projeto (`/clientes/:id/projetos/:projetoId`, formulário do cliente e do projeto) e
ciclos recusam o projeto que não está Ativo com "O Projeto {código} está {situação} e não aceita {Contrato|Vínculo de Cliente|ciclo} novo." (o ciclo da
Troca Técnica de equipamento já instalado no mesmo projeto continua aceito no Inativo/Bloqueado); a importação do escopo contratado põe o item em erro
com a mesma mensagem e, no projeto novo, confere código até 10, nome único, Data de Início e Segmento da lista.

## Rotas das histórias (bloco B04)

| Rota | Quem | Faz |
|---|---|---|
| `GET /api/auth/context/empresas` | autenticado | empresas disponíveis para a sessão (CTX-01): `{ id, codigo, nome, status, somente_consulta, role_name, label }` ("CÓDIGO - Nome", "(somente consulta)" para o administrador global na Inativa/Encerrada; a Bloqueada para ninguém) |
| `GET /api/auth/context/projetos?business_unit_id=` | autenticado | Projetos disponíveis (CTX-03): Ativos da empresa (disponível para o usuário; sem o parâmetro, a ativa) e, para quem não é administrador global, só os da abrangência |
| `PUT /api/auth/context` `{ business_unit_id, projeto_id }` | autenticado | troca da empresa e do Projeto juntos (CTX-03/CTX-04; `projeto_id` nulo = "Todos os Projetos"); indisponível = 403 `CONTEXT_NOT_AVAILABLE` no campo, nada muda; o mesmo contexto = "Contexto mantido.", sem trilha |
| `POST /api/auth/active-business-unit` (e `/api/v1/...`) `{ businessUnitId }` | autenticado | escolha da empresa com "Todos os Projetos" (a tela "Selecione a empresa") |
| `GET /api/v1/admin/relatorios/vinculos-sem-abrangencia` | `usuarios` consultar | vínculos atuais sem abrangência (AJ-USR-02): usuário, empresa e papel; quem não é administrador global vê só a empresa ativa |

Mudanças em rotas existentes:

- **Toda rota autenticada:** o contexto vem só da sessão (o cabeçalho `x-business-unit-id` é ignorado). A cada requisição: empresa que deixou de estar
  disponível ou vínculo inativado = a empresa sai do contexto e as rotas que dependem dela respondem **409 `context_invalidated`** ("A empresa selecionada
  deixou de estar disponível para você. Selecione a empresa para continuar."); Projeto ativo que deixou de ser Ativo ou saiu da abrangência = o contexto
  passa a "Todos os Projetos" com 409 e a mensagem do Projeto; sem nenhuma empresa disponível = **401 `NO_COMPANY_AVAILABLE`** e a sessão é encerrada. As
  rotas que não dependem da empresa (Administração Global, dados da própria conta, `/auth/me`, contexto) seguem com o aviso nos cabeçalhos
  `x-context-notice` (mensagem, URI-encoded) e `x-context-notice-code` (`context_invalidated:empresa|projeto` ou `context_read_only:empresa` — a passagem
  da empresa do administrador global para Inativa/Encerrada).
- **Sem empresa ativa:** rota operacional (e administrativa, para quem não é administrador global) = **403 genérico** (`FORBIDDEN`, detalhe
  `ACTIVE_BUSINESS_UNIT_REQUIRED`) com a tentativa na trilha (`violacao_isolamento`) — antes era 400 do cabeçalho ausente.
- **Somente consulta** (empresa Inativa/Encerrada do administrador global): toda gravação nas rotas operacionais = 403 "Empresa {Inativa|Encerrada}: somente
  consulta." (também nas rotas sem módulo por método diferente de GET/HEAD); a Administração Global não segue a regra.
- **Manutenção de usuários (CTX-02):** quem não é administrador global vincula/vê só a empresa ativa (`PUT /api/v1/admin/users/:id/access`, `POST /api/users`,
  `POST /api/users/:id/business-units`, aprovação administrativa); outra empresa = 403 genérico + trilha; `GET /access`, `GET /api/business-units` e
  `GET /v1/admin/projects-by-bu` mostram só a empresa ativa.
- **Abrangência (AJ-USR-02):** o vínculo exige `accessMode` também no cadastro (`POST /api/users`); faltando = "Escolha a abrangência: Todos os Projetos da
  empresa ou Projetos selecionados."; "Projetos selecionados" sem projeto = "Selecione ao menos um Projeto ou escolha Todos os Projetos da empresa."; o
  `GET /access` traz `accessMode: null` no vínculo sem abrangência.
- **Login:** sem empresa disponível = 403 `LOGIN_NOT_ALLOWED`; o token de acesso traz `sid`; `GET /api/auth/me` traz `activeProject`, `somenteConsulta` e
  `contextNotice`.
- **`GET /api/auth/business-units` (pública):** só `{ code, name }` das empresas Ativas; a aprovação por link envia `business_unit_code` (o
  `business_unit_id` continua aceito).
- **Registro de outra empresa pelo id (CTX-06):** continua 404 (o mesmo "não encontrado" do registro inexistente) e a tentativa vai para a trilha
  (`violacao_isolamento`).

## Rotas das histórias (bloco B05)

`{tipo}` = `fabricantes`, `tecnologias` ou `tipos-ativo` (permissões `fabricantes`, `tecnologias`, `tipos_ativo`); o Modelo em `modelos-ativo`
(`modelos_ativo`). Todas sob `/api/v1/cadastros`.

| Rota | Quem | Faz |
|---|---|---|
| `POST /{tipo}` `{ nome, codigo_terceiros, replicar_para? }` | incluir | cadastro (CAT-01: nome até 120, único pela forma normalizada, inclusive entre Inativos; nasce Ativo); com `replicar_para`, a réplica roda depois da origem gravada e a resposta traz `replica` (resultado por empresa) |
| `PUT/PATCH /{tipo}/:id` `{ nome?, codigo_terceiros? }` | alterar | edição; cada campo conferido no valor alterado (o nome atual repetido/acima de 120 continua aceito até a CAT-05); a situação enviada é ignorada |
| `POST /{tipo}/:id/inativar` · `/reativar` `{ justificativa }` | excluir · alterar | situação (CAT-01): só a transição que cabe ("Transição de situação não permitida para o fabricante."), justificativa obrigatória até 1000 ("Informe a justificativa.") |
| `GET /{tipo}/:id/alteracoes` | consultar | histórico (inclusão, também a criada pela réplica; alteração; inativação e reativação com a justificativa) |
| `GET /{tipo}/:id/empresas` | consultar | "Empresas com este cadastro" (CAT-03): as outras empresas disponíveis para o usuário com o mesmo nome normalizado |
| `GET /{tipo}/replica/destinos?nome=` | incluir | empresas de destino para "Replicar também para" (antes de gravar) |
| `GET /{tipo}/:id/replica/destinos` | consultar | empresas de destino da réplica: administrador global, toda empresa Ativa; demais, as Ativas com vínculo vigente (sem a ação incluir: desabilitada, "Empresa fora da sua administração."); a que já tem o nome, desabilitada ("(já possui fabricante com este nome)"); nunca a ativa |
| `POST /{tipo}/:id/replicar` `{ empresas }` | consultar (incluir conferido em cada destino) | réplica (CAT-03): cada destino numa transação própria; resultado por empresa `criado`/`impedido`/`nao_permitido`/`negado`/`falha`; trilha `criacao_replica_<tabela>` no destino e `replica_negada_<tabela>`/`replica_falha_<tabela>` na origem |
| `POST /modelos-ativo` `{ fabricante_id, tecnologia_id, tipo_ativo_id, nome, part_number, codigo_produto, descricao }` | incluir | Modelo (CAT-02): relações Ativas da empresa, nome até 120 (pode repetir), Part Number até 60 e Código do Produto até 40 únicos na empresa, Descrição até 500 |
| `GET /modelos-ativo/:id` | consultar | detalhe com `em_uso` (tem Ativo, em qualquer situação) e `travas` (`part_number`, `codigo_produto`, `relacoes`: nulo = editável, senão o motivo) |
| `PUT/PATCH /modelos-ativo/:id` | alterar | edição: Part Number gravado não muda (o vazio recebe uma vez; o listado no relatório da CAT-05 corrige antes da conversão); Modelo em uso sem troca de Fabricante/Tecnologia/Tipo de Ativo e de Código do Produto (salvo o listado no relatório, antes da conversão) |
| `POST /modelos-ativo/:id/inativar` · `/reativar` `{ justificativa }` | excluir · alterar | situação do Modelo ("Transição de situação não permitida para o modelo.") |
| `GET /modelos-ativo/:id/replica/previa` | consultar | prévia por empresa (CAT-04): impedida (Part Number/Código do Produto existentes, dependência Inativa ou com Código de Terceiros diferente, falta de permissão) ou disponível com as dependências que cria |
| `POST /modelos-ativo/:id/replicar` `{ empresas, confirmar_dependencias }` | consultar (incluir conferido em cada destino) | réplica do Modelo com as dependências que faltam, na transação do destino; nunca copia Ativo |
| `GET /modelos-ativo/relatorio-conversao` | `modelos_ativo` consultar | relatório de verificação da empresa ativa (CAT-05) |
| `GET`/`POST /conversao` | administrador global | relatório de todas as empresas e execução da conversão do catálogo |

Mudanças em rotas existentes: as rotas `DELETE` dos quatro cadastros saíram (404 "Rota não encontrada."); o Modelo usa `codigo_produto` no corpo e na
resposta (a coluna continua `codigo_terceiros`; o lookup `GET /api/v1/lookups/modelos-ativo` mantém `meta.codigo_terceiros`); o detalhe dos cadastros
simples não traz mais `deleted_at`/`active_unique_key`; a inativação não exclui (o Inativo continua na lista, fora das opções); a edição do Ativo só
confere o Modelo quando ele muda (o Modelo gravado e Inativo não impede gravar o Ativo).

## Rotas das histórias (bloco B06)

Todas sob `/api/v1/clientes`, permissão `clientes` (já existia no catálogo; a migration só garante o módulo — nenhum perfil recebe ação nova).

| Rota | Quem | Faz |
|---|---|---|
| `POST /` `{ razao_social, nome_fantasia, cnpj, endereco, numero, complemento, bairro, cidade, uf, cep, codigo_terceiros, tipo, responsavel_nome, responsavel_email, responsavel_telefone }` | incluir | Cliente (loja) (CLI-01): todos os erros de uma vez, um por campo ("O campo {campo} é obrigatório.", "…no máximo {n} caracteres.", "O CNPJ informado é inválido."); CNPJ numérico ou alfanumérico sem máscara e em maiúsculas; `codigo_terceiros` no formato `CCCCCC/LL` completado com zeros ("244/4" → "000244/04"), único na empresa entre todos os clientes ("O Código de Terceiros {código} já pertence ao cliente {Razão Social – Nome Fantasia}."); CNPJ + logradouro/número/complemento/CEP únicos na empresa, sem acento, sem caixa e sem espaços extras, inclusive contra inativos ("Já existe cliente cadastrado com o CNPJ e endereço informados.", no campo `cnpj`); nasce Ativo, origem Interno, na empresa do contexto — empresa, situação, origem e os antigos `projetoIds`/`contratoIds` enviados são ignorados; trilha `criacao_cliente` como antes |
| `PUT/PATCH /:id` (os mesmos campos + `version`) | alterar | edição (CLI-02): só os campos enviados mudam, com as regras da inclusão no valor enviado; o cliente precisa ficar com os obrigatórios da CLI-01 preenchidos (o cliente com o endereço numa linha só completa o endereço para gravar); trava do Código de Terceiros — o código igual ao gravado é aceito (também o antigo fora do formato), o primeiro preenchimento é liberado, a troca é recusada com vínculo (até a CLI-04, ligação `cliente_projetos`/`cliente_contratos` em qualquer situação) ou ciclo (em qualquer situação) e sempre na origem Integração (CLI-08); trilha `edicao_cliente` só com os campos que mudaram (anterior e novo) e evento `cliente.alterado`; nada mudou = nada gravado |
| `GET /?search=&rede=&uf=&status=&projeto_id=&contrato_id=&sort=&order=&page=&pageSize=` | consultar | lista da empresa, ativos e inativos (CLI-03): busca única em Razão Social, Nome Fantasia, CNPJ (com ou sem máscara), Código de Terceiros e Cidade, todas as palavras; rede = código do cliente (até 6 dígitos, completado) ou raiz do CNPJ (8 primeiros); UF uma ou várias (`SP,RJ`); Projeto/Contrato pela ligação ativa (até a CLI-04) e vazia quando fora dos Projetos permitidos |
| `GET /:id` | consultar | detalhe (CLI-03/CLI-08): dados cadastrais e `origem`; `codigo_terceiros_bloqueado` + `motivo_codigo_terceiros_bloqueado`; `vinculos` (Projeto, Contrato, Vigência Inicial/Final — nulas até a CLI-04 —, status, em ordem cronológica) e `ciclos` (+ `ciclos_total`, até 200) só dos Projetos permitidos |
| `GET /export` | consultar | planilha com as colunas da lista e o endereço em campos |

Mudanças em rotas existentes: o detalhe não traz mais `projetoIds`/`contratoIds` (no lugar, `vinculos`); a inclusão e a edição não aceitam mais
`projetoIds`/`contratoIds` (as rotas antigas `POST/DELETE /:id/projetos/:projetoId` e `/:id/contratos/:contratoId` continuam até a CLI-07; as consultas
`GET /:id/projetos` e `/contratos`, até a AJ-BI-01); a situação enviada na edição é ignorada (CLI-02); o evento `cliente.alterado` traz
`clienteLogradouro`, `clienteNumero`, `clienteComplemento`, `clienteBairro`, `clienteCidade`, `clienteUf`, `clienteCep` e `clienteOrigem` no lugar de
`clienteEndereco`; o detalhe do ciclo (`GET /api/v1/base-instalada/:id`) traz `cliente_codigo_terceiros`. A inativação continua a de antes
(`DELETE /:id`, exclusão lógica) até a CLI-06 — **trocada no bloco B07** (abaixo).

## Rotas das histórias (bloco B07)

Vínculo de Cliente sob `/api/v1/vinculos-clientes`, permissão `vinculos_clientes` (**módulo novo no catálogo**; a migration dá as quatro ações ao papel
Administrador e nada aos demais — o administrador atribui). Datas da vigência em "AAAA-MM-DD".

| Rota | Quem | Faz |
|---|---|---|
| `GET /?cliente_id=&cliente=&projeto_id=&contrato_id=&status=&periodo_inicio=&periodo_fim=&sort=&order=&page=&pageSize=` | consultar | lista (CLI-04): Cliente (Razão Social, Nome Fantasia, endereço, código), Projeto, Contrato, vigências, situação, `encerrado_antes_do_inicio`, `vigente_hoje`; ordem inicial Vigência Inicial crescente; `cliente` = texto (Razão Social, Nome Fantasia, CNPJ com ou sem máscara, Código de Terceiros, logradouro, cidade — todas as palavras, sem acento/caixa); período = vigência que cruza; só os Projetos permitidos (fora = lista vazia) |
| `GET /:id`, `GET /:id/alteracoes` | consultar | detalhe (campos, justificativa, `vigente_hoje`, `somente_leitura`, `version`) e histórico; Projeto fora da abrangência = 403 `projeto-fora-do-contexto` + trilha |
| `GET /opcoes/clientes?search=&todos=&id=`, `/opcoes/projetos?search=&todos=`, `/opcoes/contratos?projeto_id=&todos=` | consultar | escolhas da tela: clientes Ativos (novo vínculo; `todos=true` no filtro; `id` = a etiqueta "Razão Social (Nome Fantasia) — endereço"), Projetos Ativos entre os permitidos, Contratos Ativos do tipo Contrato (sem Aditivos); `todos=true` inclui os não Ativos para o filtro |
| `POST /` `{ cliente_id, projeto_id, contrato_id?, vigencia_inicial, vigencia_final?, justificativa? }` | incluir | novo vínculo Ativo: cliente Ativo, Projeto Ativo ("O Projeto {código} está {situação} e não aceita Vínculo de Cliente novo."), Contrato Ativo do Projeto e do tipo Contrato ("Aditivo não recebe vínculo: informe o Contrato de origem."), Final ≥ Inicial; todos os erros de uma vez, por campo; duplicidade 409 `VINCULO_CLIENTE_DUPLICADO` ("Já existe vínculo deste Cliente com o mesmo Projeto e Contrato na vigência informada."); trilha `criacao_vinculo_cliente`, evento `vinculo_cliente.criado` |
| `PUT/PATCH /:id` `{ contrato_id, vigencia_inicial, vigencia_final, version? }` | alterar | edição só do vínculo Ativo ("Vínculo encerrado é somente leitura."); Cliente/Projeto diferentes recusados no campo; 409 `VINCULO_CLIENTE_SEM_COBERTURA` se deixar ciclo não encerrado da loja sem vínculo (com a lista); trilha `edicao_vinculo_cliente`, evento `vinculo_cliente.alterado` |
| `POST /:id/encerrar` `{ data_encerramento, justificativa, version? }` | alterar | encerramento (CLI-05): data entre a Vigência Inicial e a Final; justificativa até 500 ("Informe a justificativa."); 409 `VINCULO_CLIENTE_SEM_COBERTURA` ("O vínculo não pode ser encerrado: os ciclos {IDs} ficariam sem vínculo. Encerre os ciclos ou crie outro vínculo antes."); trilha `encerramento_vinculo_cliente`, evento `vinculo_cliente.encerrado` |

Clientes (permissão `clientes`): `POST /api/v1/clientes/:id/inativar` `{ justificativa, version? }` (excluir) e `POST /:id/reativar` (alterar) — CLI-06:
"Transição de situação não permitida para o cliente."; justificativa obrigatória até 1000 ("Informe a justificativa."); a inativação muda só a situação, é
recusada com ciclo não encerrado (409 `CLIENTE_COM_CICLOS_NAO_ENCERRADOS`, "O cliente não pode ser inativado: tem os ciclos {IDs} não encerrados.") e
encerra os Vínculos de Cliente Ativos na mesma gravação; a reativação confere de novo as unicidades (409 `CLIENTE_REATIVACAO_RECUSADA`).

Mudanças em rotas existentes: **sai `DELETE /api/v1/clientes/:id`** (404 "Rota não encontrada."); `GET /api/v1/clientes/:id` traz `vinculos_visiveis` e os
`vinculos` do Vínculo de Cliente (sem `fonte` e `created_at`; com `vigencia_inicial`/`vigencia_final` "AAAA-MM-DD" e `encerrado_antes_do_inicio`), vazios sem
`vinculos_clientes` consultar; os filtros `projeto_id`/`contrato_id` da lista usam o Vínculo de Cliente Ativo (o vínculo sem Contrato entra no filtro do
Contrato do seu Projeto); a trava do Código de Terceiros usa o Vínculo de Cliente. As ligações antigas (`/clientes/:id/projetos|contratos`) continuam como
estavam, sem se misturar com o vínculo novo, até a CLI-07/AJ-BI-01. Encerrar/cancelar Projeto encerra também os Vínculos de Cliente Ativos dele (trilha
`vinculos_clientes_encerrados` no `encerramento_projeto`/`cancelamento_projeto`); o "Vínculo de Cliente" das travas da PRJ-02/PRJ-04 conta a tabela nova.

## Rotas das histórias (bloco B08)

| Rota | Quem | Faz |
|---|---|---|
| `GET /api/v1/clientes/conversao-localidades` | administrador global | relatório da CLI-07 (todas as empresas): `conversao_executada`, `conversao_executada_em`, `resumo` (`clientes_a_criar`, `clientes_pai_a_inativar`, `codigos_a_completar`, `ciclos_a_repontar`, `vinculos_a_criar`, `vinculos_juntados`), `impedimentos` e `pendencias` (origem `localidade`/`cliente`/`cliente_projetos`/`cliente_contratos`, id, empresa, descrição, loja, Projeto, Contrato, motivo e a descrição do motivo) |
| `POST /api/v1/clientes/conversao-localidades` | administrador global | executa a conversão numa transação e devolve `clientes_criados`, `clientes_pai_inativados`, `codigos_completados`, `ciclos_repontados`, `vinculos_criados`, `vinculos_juntados`, `executada_em`; 409 `CONVERSION_BLOCKED_BY_REPORT` (impedimentos nos detalhes) ou `CONVERSION_ALREADY_EXECUTED` |
| `GET /api/v1/lookups/lojas-ciclo?projeto_id=&contrato_id=&data=&search=&pageSize=&id=` | `base_instalada` consultar | lojas do formulário do ciclo (AJ-BI-01): Clientes Ativos com Vínculo de Cliente vigente na `data` (padrão: hoje) no Projeto, sem Contrato ou com o Contrato; busca por Código de Terceiros, Nome Fantasia ou cidade; rótulo "código — Nome Fantasia — cidade", `meta` com código, Nome Fantasia, Razão Social, cidade, UF e situação; com `id`, só essa loja (o rótulo da já gravada); sem Projeto (ou fora da abrangência), lista vazia |

Mudanças em rotas existentes:

- **Saem** `POST/DELETE /api/v1/clientes/:id/projetos/:projetoId` e `/contratos/:contratoId` (CLI-07), `GET /api/v1/clientes/:id/projetos`,
  `GET /api/v1/clientes/:id/contratos` e `GET /api/v1/lookups/localidades` (AJ-BI-01) — 404 "Rota não encontrada.". `/api/v1/localidades*` responde 404
  depois da conversão (antes, continua para a correção dos impedimentos).
- `GET /api/v1/clientes` e `/export`: filtro `sem_codigo_terceiros=true`; a lista traz `avisos`. `GET /api/v1/clientes/:id`: `codigo_loja_planilha`,
  `localidade_origem_id`, `observacao` e `avisos` ("Endereço a completar", "Código de Terceiros obrigatório").
- Ciclo (`/api/v1/base-instalada`): `localidade_id` ignorado na inclusão e na alteração e fora das leituras (lista, detalhe, ciclos do ativo, exportação,
  dossiês); os campos da Localidade deram lugar a `cliente_nome_fantasia`, `cliente_codigo_terceiros`, `cliente_cidade`, `cliente_uf`; o filtro
  `localidade_id` saiu. Recusa no campo `cliente_id`: "A loja não tem Vínculo de Cliente vigente com o Projeto {código} {e o Contrato {número}} em
  {dd/MM/aaaa}." (inclusão com loja, troca de loja/Projeto/Contrato, `transicionar-status` para Em implantação com loja e Ativo) e "A loja {Nome Fantasia}
  não tem Código de Terceiros." (Ativo). A exportação ganhou "Código de Terceiros"; "Loja (Nome Fantasia)" e "Cidade/UF" vêm da loja. O seletor do ciclo
  substituído (`/lookups/ciclos-substituiveis`) traz `loja_nome`. Ativos: `loja_atual` no lugar de `localidade_atual_nome`. Dossiê do ativo: `lojaAtual`,
  `relacionamentos.lojas`; do contrato: `summary.lojas`, `lojas`.
- Projetos: `clienteIds` ignorado em `POST/PUT`; o detalhe sai sem `clienteIds` e traz `lojas` (Vínculos de Cliente: loja, Contrato, vigência, situação,
  `encerrado_antes_do_inicio`) e `lojas_visiveis` (só com `vinculos_clientes` consultar); `GET /api/v1/projetos/:id/clientes` = as lojas pelos vínculos.
- Contratos: status Encerrado/Cancelado (`PUT/PATCH`) e o cancelamento (`DELETE`) encerram os Vínculos de Cliente Ativos com o Contrato (trilha
  `vinculos_clientes_encerrados` na do Contrato; trilha e evento por vínculo).
- Integrações (`POST /api/v1/integracoes/escopo-contratado`): cada item traz `loja` (`codigoTerceiros`, `razaoSocial`, `nomeFantasia`, `cnpj`, `endereco`,
  `numero`, `complemento`, `bairro`, `cidade`, `uf`, `cep`, `tipo`, `responsavelNome/Email/Telefone`) no lugar de `localidade` (o formato antigo é recusado no
  item); o resultado traz `lojaId`, `lojaCodigoTerceiros`, `lojaCriada`, `vinculoCriado` e `avisos`. Itens/diagnóstico com os campos da loja; o filtro
  `localidade_id`, o KPI `itensSemLocalidade` e o alerta `LOCALIDADE_NAO_RESOLVIDA` saíram.
- Catálogo de eventos: saem `localidade.criada`, `localidade.alterada`, `projeto.cliente_vinculado`, `projeto.cliente_desvinculado` e
  `projeto.clientes_sincronizados` (57 tipos); `ciclo.localidade_alterada` registra a troca da loja (`lojaAnterior`/`lojaNova`).


## Rotas das histórias (bloco B09)

Sem rota nova, sem migration e sem permissão nova: as rotas existentes de Contratos, Base Instalada, Dashboard, integração do escopo contratado, Clientes e
Vínculos de Clientes passam a seguir o **Projeto ativo** da sessão (CTX-03). Com "Todos os Projetos", o contexto é a abrangência do usuário (como antes).
Registro de Projeto fora do contexto = **403 `projeto-fora-do-contexto`** ("O registro é de um Projeto fora do contexto da sessão.") com a negação na trilha
(`acesso_negado_operacional`) — também para a abrangência, onde antes vinha o 403 genérico (`FORBIDDEN`, "Acesso não autorizado a …").

| Rotas | Com Projeto ativo |
|---|---|
| `GET /api/v1/contratos`, `/export`, `GET /api/v1/lookups/contratos` | só os Contratos e Aditivos do Projeto ativo; `projeto_id` de outro Projeto = vazio |
| `GET/PUT/PATCH/DELETE /api/v1/contratos/:id`, `GET /:id/alteracoes`, `GET /api/v1/contratos/:id/dossie` | Contrato de outro Projeto = 403 (o dossiê responde `{ error }` com "Acesso não autorizado a este contrato.") |
| `POST /api/v1/contratos` | sem `projeto_id`, assume o Projeto ativo; outro Projeto = 403 |
| `GET /api/v1/base-instalada`, `/ciclos-por-ativo`, `/export`, `/projetos-ativos`, `GET /api/v1/lookups/lojas-ciclo`, `/ciclos-substituiveis` | só os ciclos do Projeto ativo (sem os ciclos sem Projeto; no agrupado, só os ciclos dele de cada ativo); `projeto_id` de outro Projeto = vazio |
| `GET /api/v1/base-instalada/:id`, `/historico`, `/timeline`, `/alteracoes`, `/attachments*`, `/danfe`, `/proximas-transicoes`, `/status-history`, `PUT/PATCH/DELETE /:id`, `POST /:id/encerrar`, `POST /:id/transicionar-status`, `GET /projetos/:projectId/overview` | ciclo (ou visão) de outro Projeto = 403; a transição (fora do envelope) traz `{ success: false, message, code }`; o DANFE mantém `{ success: false, message }` com a mensagem da rota; o ciclo sem Projeto continua aberto |
| `POST /api/v1/base-instalada` | sem `projeto_id`, assume o Projeto ativo; outro Projeto = 403 |
| `GET /api/v1/dashboard/base-instalada` | os números são só do Projeto ativo (ciclos dele; Projetos ativos = ele; Contratos ativos dele; Clientes Ativos com Vínculo de Cliente Ativo nele; Ativos com ciclo nele) |
| `GET /api/v1/ativos` | **não muda**: os Ativos da empresa toda |
| `POST /api/v1/integracoes/escopo-contratado` | Projeto do cabeçalho de outro Projeto (ou que seria criado) = 403 antes de gravar qualquer coisa (nem importação, nem `integration_logs`) |
| `GET /api/v1/integracoes/importacoes`, `/escopo-contratado/itens` | só as importações com item do Projeto ativo (e nenhum de outro) e só os itens dele; detalhe/diagnóstico/reparo de outra = 403 "Acesso não autorizado a esta importação." |
| `GET /api/v1/clientes` (e `/export`), `GET /api/v1/clientes/:id` | a lista é da empresa toda; `projeto_id`/`contrato_id` de outro Projeto = vazio, sem erro; o detalhe traz só os vínculos e os ciclos do Projeto ativo |
| `GET /api/v1/vinculos-clientes`, `/opcoes/projetos`, `/opcoes/contratos`, `POST`, `GET/PUT/PATCH /:id`, `POST /:id/encerrar`, `GET /:id/alteracoes` | só os vínculos e as opções do Projeto ativo; vínculo (ou inclusão) de outro Projeto = 403 |

## Rotas das histórias (bloco B10)

| Rota | Quem | Faz |
|---|---|---|
| `POST /api/v1/ativos/:id/reverter-baixa` `{ justificativa, version? }` | `ativos_reversao_baixa` alterar | o Ativo Baixado volta a Ativo (ABI-12): justificativa obrigatória até 1000; recusada com ciclo não encerrado (409 `ATIVO_COM_CICLO_NAO_ENCERRADO`) ou com o número de série já de outro Ativo da empresa (409 `ATIVO_NUMERO_SERIE_EM_USO`); trilha `reversao_baixa_ativo` |
| `GET /api/v1/ativos/conversao` · `POST /api/v1/ativos/conversao` | administrador global | relatório de verificação (empresa, cadastro, identificador, campo, valor, motivos) e a conversão de Contratos e Ativos (ABI-12) |

Mudanças em rotas existentes:

- **Eventos (ABI-14):** toda gravação que gera evento responde **503 `OPERACAO_NAO_REGISTRADA`** ("Não foi possível registrar a operação. Tente de novo.")
  quando o evento não pode ser gravado — nada da operação fica. O `data` dos eventos de ciclo passou a ser `operacao` + identificadores + campos do evento +
  `estadoOperacional` (identificação, Ativo, vínculos, status, datas e documentos, relacionamentos, controle com a `versao` e o bloco `cadastros`); o XML das
  NFs vai só no evento que registra ou altera a NF (`xmlNf`/`nfDevolucaoXml`); o estado e o XML vão sem a máscara de dados sensíveis. Catálogo: 47 tipos (saem
  os 12 de ciclo retirados; entram `base_instalada.estado_ciclos` e `base_instalada.carga_inicial`).
- **Ciclo (ABI-14):** a versão começa em 1; `POST /api/v1/base-instalada/:id/transicionar-status` e `/encerrar` aceitam `version` no corpo e `DELETE /:id`
  aceita `?version=`; com a edição, a versão carregada diferente da atual = 409 `CONCURRENCY_CONFLICT` "O ciclo foi alterado por {usuário} em {dd/MM/aaaa
  HH:mm}. Recarregue antes de salvar." (a transição, fora do envelope, traz `code`).
- **Ativos (ABI-12):** status só `ATIVO`/`BAIXADO` ("Status inválido. Use: ATIVO, BAIXADO.", no campo `status`); `DELETE /api/v1/ativos/:id` é a baixa por
  situação (sem `deleted_at`; o Ativo continua na lista), recusada com ciclo não encerrado (409 com os ciclos nos detalhes), evento `ativo.baixado`; o Baixado
  não volta pela edição ("O Ativo Baixado só volta a Ativo pela operação Reverter baixa."); número de série normalizado, até 100 ("Número de série permite no
  máximo 100 caracteres."), único na empresa nessa forma.
- **Contratos (ABI-12):** número até 50 ("Número do Contrato permite no máximo 50 caracteres.") e único no Projeto sem diferenciar maiúsculas.
- **Importação do escopo contratado:** Contrato novo até 50; cadastro novo do catálogo com nome até 120; Modelo novo exige Part Number (≤ 60) e Código do
  Produto (≤ 40) — senão o item fica com erro. Evento de item que não grava desfaz o item (antes: melhor esforço).

## Rotas das histórias (bloco B11)

| Rota | Quem | Faz |
|---|---|---|
| `GET /api/v1/base-instalada/:id/conferencia-oe` | `base_instalada` consultar | o painel "Conferência para o OE" (ABI-10): `{ ciclo_id, ciclo_codigo, status, projeto_id, projeto_codigo, pendencias: [{ codigo, verificacao, mensagem, link: { tipo, id, projeto_id } }], total }`; segue a abrangência (não o Projeto ativo) |
| `GET /api/v1/base-instalada/conversao/relatorio` | administrador global | o que a conversão da ABI-07/ABI-13 não resolve: `inativos_nao_convertidos`, `convertidos_sem_data_encerramento`, `excluidos_fora_de_cancelado`, `ciclos_em_aditivo_sem_contrato_pai` e `convertido_em` (a marca) |
| `GET /api/v1/contratos/opcoes-contrato-pai?projeto_id=&excluir_id=` | `contratos` consultar | as opções de Contrato pai do Aditivo: Contratos do tipo Contrato do Projeto, não Cancelados (ABI-13) |

Mudanças em rotas existentes:

- **Transição do ciclo (ABI-07/ABI-10):** `POST /api/v1/base-instalada/:id/transicionar-status` segue a tabela do OE ("A passagem de {X} para {Y} não é
  permitida."; Em movimentação só pela Troca de Endereço); `CANCELADO` exige `base_instalada` excluir (403); os obrigatórios do destino vêm todos de uma vez
  ("{Campo} é obrigatório para {Status}.", em `details`); na passagem a Ativo, `data_evento` é a Data de Implantação, obrigatória e não futura.
- **Encerrar e cancelar (ABI-07):** `POST /:id/encerrar` passa a Encerrado (`statusFinal` só `ENCERRADO`, opcional; sem NF de devolução; motivo até 500);
  `DELETE /:id` é a passagem para Cancelado (`{ motivo, version }` no corpo ou `?motivo=&version=`; motivo obrigatório até 500; só Pendente e Em implantação;
  o ciclo continua na consulta); `POST /encerrar-lote` sem status final nem NF.
- **Inclusão e edição do ciclo:** inclusão só em Pendente, Em implantação ou Ativo, com os obrigatórios (Pendente também exige Projeto); `data_ativacao`
  (Ativo) e `aditivo_id` (Aditivo do Contrato do ciclo; o Contrato só do tipo Contrato); um ciclo vigente por Ativo ("O Ativo {série} já tem o ciclo vigente
  {código}."). Lista com `?pendencia_oe=1` e a coluna `pendencias_oe`; detalhe e listas com `aditivo_id`, `numero_aditivo` e `data_ativacao`.
- **Contratos (ABI-13):** `contrato_pai_id` obrigatório no Aditivo ("Contrato pai é obrigatório para o Aditivo."); tipo e Contrato pai travados com ligações
  (409 `CONTRATO_COM_LIGACOES`), exceto o primeiro preenchimento do Aditivo antigo (converte os ciclos); lista/exportação com `?sem_contrato_pai=1`,
  `contrato_pai_id`, `numero_contrato_pai` e `aviso`; detalhe com `tipo_bloqueado`; dossiê com `aditivos`; `GET /api/v1/lookups/contratos?tipo=&contrato_pai_id=`.
- **Vínculo de Cliente:** o Contrato Aditivo recusado diz o Contrato de origem ("Aditivo não recebe vínculo: informe o Contrato de origem {número}.").
- **Importação do escopo contratado:** Aditivo novo recusado no item; ciclo de Aditivo existente com Contrato pai gravado no pai com o Aditivo; Aditivo sem
  Contrato pai = erro do item.

## Rotas das histórias (bloco B12)

| Rota | Quem | Faz |
|---|---|---|
| `POST /api/v1/base-instalada/:id/troca-endereco` | `base_instalada` alterar (Projeto do ciclo) | ABI-08: `{ cliente_id, data_saida, status_destino?, data_ativacao?, version? }` — a origem Ativa passa a Em movimentação e nasce o destino (Pendente ou Ativo) na loja nova; evento `ciclo.troca_endereco_iniciada`; resposta `{ operacao, ciclo, outro, evento }` |
| `POST /api/v1/base-instalada/:id/troca-endereco/concluir` | `base_instalada` alterar | ABI-08: `{ observacao?, version? }` — a origem Em movimentação passa a Encerrado ("Troca de Endereço"), só com o destino Ativo; evento `ciclo.troca_endereco_concluida` (o `POST /:id/encerrar` da origem Em movimentação faz o mesmo) |
| `POST /api/v1/base-instalada/:id/troca-endereco/desistir` | `base_instalada` alterar (não exige excluir) | ABI-08: `{ justificativa, version? }` (`:id` = a origem ou o destino) — antes da efetivação, o destino passa a Cancelado ("Movimentação desistida") e a origem volta a Ativo; evento `ciclo.troca_endereco_desistida` |
| `POST /api/v1/base-instalada/:id/troca-endereco/converter-devolucao` | `base_instalada` alterar | ABI-08: `{ motivo, data_evento?, version? }` — a origem Em movimentação passa a Em processo de devolução; evento `ciclo.troca_endereco_convertida_devolucao` |
| `POST /api/v1/base-instalada/:id/mudar-vinculo` | `base_instalada` alterar; os dois Projetos pela abrangência | ABI-09: `{ projeto_id?, contrato_id, aditivo_id?, data_efetiva, version? }` — o ciclo Ativo passa a Encerrado ("Mudança de Contrato"/"Mudança de Projeto") e nasce o ciclo Ativo no vínculo novo; evento `ciclo.mudanca_vinculo_registrada`; Projeto fora da abrangência = 403 `projeto-fora-do-contexto` |
| `POST /api/v1/base-instalada/:id/troca-tecnica` | `base_instalada` incluir **e** alterar | ABI-17: o corpo da inclusão do ciclo novo (`ativo_id`, `status`, `data_troca`, campos do status, `version` do substituído) — `:id` = o substituído (Ativo, sem substituto); o ciclo novo herda loja, Projeto, Contrato e Aditivo; o substituído passa a Em processo de devolução ("Troca técnica"); evento `ciclo.troca_tecnica_registrada`; 201 `{ id, ciclo_codigo }` |

Mudanças em rotas existentes:

- **Inclusão (ABI-17 e ABI-08):** `POST /api/v1/base-instalada` com `troca_tecnica` = sim e `ciclo_substituto_id` faz a troca técnica (exige também
  `base_instalada` alterar; `data_troca` opcional — sem ela, a Data de Início ou hoje); sem o substituído, a troca técnica é recusada ("Informe o ciclo
  substituído da troca técnica."). O ciclo novo de um Ativo cujo último ciclo (sem os Cancelados) está Em processo de devolução ou Devolvido guarda a origem e
  o motivo `DEVOLUCAO_CICLO_NOVO`.
- **Edição (ABI-09 e ABI-17):** a partir de Ativo, a troca da loja = "Para mudar a loja, use a Troca de Endereço." e a do Projeto/Contrato/Aditivo = "Para mudar
  o Projeto ou o Contrato, use Mudar Contrato ou Projeto." (cada campo em `details`); o destino de Troca de Endereço não efetivada não troca loja, Projeto nem
  Contrato; em Pendente/Em implantação o Projeto novo segue a abrangência (não o Projeto ativo). A referência ao substituído não é removida nem trocada, e a
  troca técnica nova não é marcada pela edição.
- **Passagens e cancelamento (ABI-08 e ABI-17):** o destino de Troca de Endereço não efetivada só passa a Em implantação e a Ativo (transição, encerramento,
  cancelamento e próximas transições); o cancelamento (`DELETE /:id` ou transição para `CANCELADO`) do ciclo novo de troca técnica antes de Ativo é a
  desistência da troca (o substituído volta a Ativo; evento `ciclo.troca_tecnica_desistida`), recusada com NF de devolução, Devolvido, Ativo Baixado ou outro
  ciclo vigente do Ativo.
- **Leitura:** detalhe com `ciclo_origem_id`, `ciclo_origem_codigo`, `motivo_movimentacao`, `data_saida_localidade_origem`, `ciclos_derivados`,
  `substituido_por_id`/`substituido_por_codigo` e `troca_endereco` (papel, origem, destino, efetivada e o aviso "Troca de Endereço: destino ativo — encerre o
  ciclo de origem"); `ciclos-por-ativo` com a origem, o motivo e a Data de Saída; `GET /api/v1/lookups/ciclos-substituiveis` só com ciclos Ativos sem
  substituto. O estado operacional dos eventos preenche `cicloOrigemId`, `motivoMovimentacao` e `dataSaidaLocalidadeOrigem`; o catálogo de eventos tem 54 tipos.

## Rotas das histórias (bloco B13)

| Rota | Quem | Faz |
|---|---|---|
| `POST /api/v1/integracoes/oe/solicitacoes` | **credencial técnica** (sem token de usuário; `[AllowAnonymous]` + conferência no serviço) | ABI-01: recebimento da Solicitação de Conciliação. Cabeçalhos `x-oe-access-key` (a chave), `x-oe-timestamp` (segundos Unix ou ISO 8601 com fuso; até 5 minutos de diferença) e `x-oe-signature` (`sha256=` + HMAC-SHA256 de `"{x-oe-timestamp}.{corpo}"` com o segredo — o formato da assinatura dos webhooks de saída). A empresa vem do `codigoTenant` (código da empresa). Respostas: 201 `{ numeroSolicitacao, versao, codigoTenant, resultado, situacao, situacaoVersao, versaoVigente, recebidaEm, indicadores }` (a repetição da mesma versão devolve a mesma resposta); 409 `SOLICITACAO_JA_DECIDIDA` (versão nova de solicitação Confirmada/Recusada, gravada em Conflito de versão; `details[0].versaoDecidida`); 400 `ESTRUTURA_INVALIDA` (a lista dos erros por campo, nada gravado); 422 `EMPRESA_NAO_ENCONTRADA` ("Empresa não encontrada para o Tenant {código}") e `EMPRESA_NAO_ATIVA` ("Empresa {situação} na Base Instalada"); 401 `CREDENCIAL_INTEGRACAO_INVALIDA` (nada gravado, tentativa na trilha `acesso_negado_integracao_oe`); 503 `INTEGRACAO_OE_DESABILITADA` ("Integração com o OE desabilitada na aplicação de Base Instalada"). Todo recebimento vai para a trilha (`recebimento_solicitacao_oe`) e para `integration_logs` (`flow_type` `OE_SOLICITACAO_CONCILIACAO`) |
| `GET /api/v1/integracoes/oe/configuracao` | administrador global | ABI-01: `{ habilitada, credenciais_geradas, credenciais_geradas_em, horario_estado_diario }` (nunca a chave nem o segredo) |
| `PUT /api/v1/integracoes/oe/configuracao` | administrador global | ABI-01: `{ habilitada, horario_estado_diario }` (HH:mm, padrão 02:00); na primeira habilitação gera a chave e o segredo e devolve `credenciais { chave_acesso, segredo_assinatura }` uma vez; trilha `alteracao_configuracao_integracao_oe` e `geracao_credenciais_integracao_oe`, sem os valores |
| `POST /api/v1/integracoes/oe/configuracao/credenciais` | administrador global | ABI-01: gera de novo a chave e o segredo (os anteriores deixam de valer), mostrados uma vez |
| `GET /api/v1/solicitacoes-oe` | `solicitacoes_oe` consultar (abrangência, não o Projeto ativo) | ABI-02: `?modo=projeto\|ciclo\|todas&situacao&tipo&indicador&projeto_id&projeto_codigo&contrato&loja&ciclo&numero_serie&numero&aberta_de&aberta_ate&somente_atrasadas&page&pageSize` — `{ modo, contadores, total, page, page_size, limite_atingido, grupos, itens }`; sem `situacao`, as quatro em aberto (Aguardando análise, Em reanálise, Aguardando correção no OE, Conflito de versão); `situacao=todas` = sem filtro; atrasadas primeiro e da mais antiga para a mais nova; nos modos agrupados até 500 linhas |
| `GET /api/v1/solicitacoes-oe/resumo` | `solicitacoes_oe` consultar | ABI-02: `{ aguardando_analise, em_reanalise, atrasadas }` (o contador do menu e o cartão da página Início); bloco B14: também `proximas` (até três Aguardando análise ou Em reanálise, na ordem da fila, com o link do cartão para a análise) |
| `GET /api/v1/solicitacoes-oe/export` | `solicitacoes_oe` consultar | ABI-02: a lista filtrada em CSV (UTF-8 com BOM, separador `;`), com as colunas da fila; até 10.000 linhas |
| `GET /api/v1/base-instalada/:id/solicitacoes-oe` | `base_instalada` consultar (Projeto ativo, como o detalhe) | ABI-02: as Solicitações do OE não decididas do ciclo ou do Ativo dele, cada uma com o `aviso` "Há Solicitação do OE em análise para este ciclo: nº {Nº} ({tipo})" |

Corpo da solicitação (camelCase — contrato proposto para a especificação do middleware, Épico 6): `numeroSolicitacao`, `versao`, `tipoOperacao`
(`INCLUSAO_CICLO`, `MUDANCA_STATUS`, `DEVOLUCAO`, `ENCERRAMENTO`, `CANCELAMENTO`, `TROCA_TECNICA`, `RETIRADA_COBRANCA`, `CORRECAO_DADOS`, `MUDANCA_VINCULO`,
`TROCA_ENDERECO`, `DESISTENCIA_TROCA_ENDERECO`), `codigoTenant`, `responsavelOe { nome, login }`, `abertaEm`, `versaoRegistradaEm`, `justificativa`,
`dependeDe` (Nºs), `solicitacaoRelacionada`, `itens [{ idCicloOe, cicloId?, numeroSerie, ativoId?, papel? }]`, `dadosPropostos` (campos de cada tipo — os
obrigatórios estão em `SolicitacaoOeLeitor`), `valoresAnterioresOe` (opcional), `documentos [{ tipo: NF_ENVIO_XML|NF_DEVOLUCAO_XML, nomeArquivo?, conteudo }]` e
`cadastros` (Projeto, Contrato, loja e Modelo citados). O aviso de reanálise vai para o outbox como `conciliacao.reanalise` (catálogo: 55 tipos), entregue pelos
webhooks a quem assinar o tipo (o middleware). Telas: Configurações › Integração com o OE (só o administrador global), menu "Solicitações do OE" (depois de
Base Instalada, com o contador), o aviso no detalhe do ciclo e o cartão na página Início.

## Rotas das histórias (bloco B14)

| Rota | Quem | Faz |
|---|---|---|
| `GET /api/v1/solicitacoes-oe/:id` | `solicitacoes_oe` consultar (abrangência, não o Projeto ativo; fora dela 403 `projeto-fora-do-contexto`) | ABI-03: a análise — `?versao` (a substituída só para leitura) e `?tipo_ativo_id` (o Tipo de Ativo do Modelo a criar). Cabeçalho, `comparacao` (blocos por ciclo; linhas `MUDA`/`IGUAL`/`DIVERGENTE`), `verificacoes` (`IMPEDE`/`ALERTA`, recalculadas a cada chamada), `pode_confirmar` e `motivos_que_impedem`, `cadastros` (prévia: `EXISTE`/`CRIAR`/`INSUFICIENTE`, com os dados, os motivos, as diferenças e o link), `tipos_ativo`, `dependencias`, `alteracoes`, `documentos`, `versoes`, `historico`, `estado_que_deve_prevalecer` e `acoes` |
| `GET /api/v1/solicitacoes-oe/:id/documentos/:indice` | `solicitacoes_oe` consultar | ABI-03: `?formato=xml` (o XML recebido) ou `danfe` (o PDF), `?versao` |
| `POST /api/v1/solicitacoes-oe/:id/confirmar` | `solicitacoes_oe` alterar (abrangência) | ABI-04: `{ versao, ciente_alertas, regularizacao_fiscal, observacao, tipo_ativo_id }`. Numa transação: os cadastros que faltam, a operação (Inclusão, passagem de status, troca técnica, Correção de dados, Mudança de vínculo antes de Ativo; a Retirada da cobrança não muda o ciclo), a decisão e o `conciliacao.confirmada`. Recusas: 409 `SOLICITACAO_JA_DECIDIDA` ("Solicitação já decidida por {usuário} em {data e hora}."), 409 `VERSAO_SUBSTITUIDA` ("Esta versão foi substituída pela versão {n}."), 409 `SOLICITACAO_NAO_DECIDIVEL`, 422 `VERIFICACAO_IMPEDE` (os motivos nos `details`), 400 `CIENCIA_ALERTAS`/`REGULARIZACAO_FISCAL`, 503 `OPERACAO_NAO_REGISTRADA` (nada gravado) e as recusas da operação |
| `POST /api/v1/solicitacoes-oe/:id/recusar` | `solicitacoes_oe` alterar | ABI-04: `{ versao, motivo }` (obrigatório). Não muda o ciclo; o `conciliacao.recusada` leva o estado atual dos ciclos envolvidos (ou `semCicloNaBaseInstalada`); as dependentes diretas passam a Em reanálise com o `conciliacao.reanalise` |
| `POST /api/v1/solicitacoes-oe/:id/regularizar` | `solicitacoes_oe` alterar | ABI-04: `{ justificativa }` (obrigatória), só no conflito Pendente de regularização (409 `CONFLITO_NAO_PENDENTE`); o conflito volta a Em conciliação e vai o `conciliacao.regularizada` |
| `GET /api/v1/integracoes/oe/solicitacoes/:numero` | **credencial técnica** (como a rota de entrada) + `X-Tenant-Id` | ABI-04: `{ numeroSolicitacao, codigoTenant, tipoOperacao, situacao, versaoVigente, versaoDecidida, decisao, motivo, decididaEm, conflito, resposta, estadosOperacionais }`. Assinatura de `"{carimbo}.{tenant}.GET {caminho}"`. Sem `X-Tenant-Id`: 400 `TENANT_OBRIGATORIO`; Tenant sem empresa: 422; Nº sem solicitação na empresa: 404 `SOLICITACAO_NAO_ENCONTRADA` |
| `POST /api/v1/integracoes/oe/conciliacoes` | credencial técnica + `X-Tenant-Id` | ABI-04: `{ numeroSolicitacao, versaoDecidida, versaoVigenteOe, resultado: CONSISTENTE\|NAO_CONSISTENTE, divergencias }` — consistente = conflito Conciliado e a solicitação volta à situação da decisão; não consistente = Pendente de regularização com as divergências; a repetição igual não muda nada (`repetida: true`). Assinatura de `"{carimbo}.{tenant}.{corpo}"`. 409 `SEM_CONFLITO_VERSAO`/`VERSAO_DECIDIDA_DIFERENTE` |
| `POST /api/v1/integracoes/oe/entregas` | credencial técnica | ABI-04: `{ eventId, resultado: ENTREGUE\|NAO_ACEITA, entregueEm }` — Entregue ao OE com a data e a hora; "não aceita" = Conflito de versão Em conciliação. Assinatura de `"{carimbo}.{corpo}"`. Evento que não é resposta de solicitação: 404 `EVENTO_NAO_E_RESPOSTA`, nada muda |

Os cabeçalhos, o conteúdo assinado e os corpos das rotas do middleware são proposta para a especificação do Épico 6. O despachante de webhooks atualiza a
situação da entrega da resposta (Aceita pelo middleware no 2xx/409; Falha na entrega com as tentativas esgotadas ou falha definitiva). Catálogo de eventos:
58 tipos. Telas: a análise `/solicitacoes-oe/:id` (o Nº da fila, o aviso do ciclo e as próximas do cartão da página Início levam a ela) e os diálogos de
Confirmar, Recusar, Registrar regularização e "Iniciar devolução deste ciclo".

## Rotas das histórias (bloco B15)

| Rota | Quem | Faz |
|---|---|---|
| `POST /api/v1/solicitacoes-oe/:id/pedir-correcao` | `solicitacoes_oe` alterar (abrangência) | ABI-05: `{ versao, inconsistencia, o_que_corrigir, campos_afetados }` (os dois textos obrigatórios; os campos, da lista `campos_da_solicitacao` da análise). Só Em reanálise (409 `PEDIDO_CORRECAO_NAO_DISPONIVEL`); a solicitação passa a Aguardando correção do OE e vai o `conciliacao.correcao_solicitada`. A versão corrigida que chegar volta a Aguardando análise com o indicador `NOVA_VERSAO_APOS_CORRECAO` |
| `POST /api/v1/solicitacoes-oe/:id/confirmar` e `/recusar` | `solicitacoes_oe` alterar | ABI-06: passam a decidir também a Troca de Endereço, a desistência, a mudança de vínculo a partir de Ativo e as saídas de Em movimentação (conclusão, conversão em devolução), chamando as operações do B12 na transação da decisão. `GET /api/v1/solicitacoes-oe/:id` traz `acoes.efeito_confirmacao` (o efeito do caso) e `acoes.pode_pedir_correcao` |
| `GET /api/v1/integracoes/oe/estado-diario` | `integracoes` consultar | ABI-15: o histórico das execuções da empresa ativa (`page`, `page_size`) com a situação da integração e o horário da rotina |
| `POST /api/v1/integracoes/oe/estado-diario/executar` | `integracoes` alterar | ABI-15: "Executar agora" — a mesma rotina da diária, na hora (409 `EXECUCAO_EM_ANDAMENTO`: "Já há execução em andamento") |
| `GET /api/v1/integracoes/oe/estado-diario/carga-inicial/verificacao?encerrados_desde=` e `.../verificacao/export` | `integracoes` alterar | ABI-15: a verificação da carga inicial (ciclos a enviar, lotes, pendências como no painel "Conferência para o OE") e a lista em CSV |
| `POST /api/v1/integracoes/oe/estado-diario/carga-inicial` | `integracoes` alterar | ABI-15: `{ encerrados_desde }` — envia todos os ciclos não finais e os encerrados ou cancelados desde a data, em lotes de 500 (o evento `base_instalada.carga_inicial` pelo outbox) |
| `GET /api/v1/integracoes/pendencias/resumo` | qualquer uma das abas abaixo (sem nenhuma: 403) | ABI-16: os contadores por aba (o total sem ciência vai para o menu) |
| `GET /api/v1/integracoes/pendencias/entregas` · `/eventos` · `/importacoes` · `/recebimentos` | `webhook_events` · `eventos_dominio` · `integracoes` · `integracoes` (consultar) | ABI-16: entregas com falha (FAILED/DEAD_LETTER, inclusive a resposta ao OE), eventos com erro ou ignorados, itens de importação com erro e recusas no recebimento das solicitações do OE. Filtros `de`, `ate`, `tipo_evento`, `projeto_id`, `ciclo`, `ativo`, `com_ciencia`; o Projeto do item é derivado e a abrangência vale |
| `POST /api/v1/integracoes/pendencias/{entregas\|eventos\|recebimentos}/:id/ciencia` | entregas e eventos: `webhook_events` alterar (`eventos_dominio` é só consulta); recebimentos: `integracoes` alterar | ABI-16: `{ observacao }` — a ciência (uma por item; não reenvia nem apaga). Reenviar e Cancelar continuam nas rotas dos webhooks; o item de importação abre o Escopo contratado para reparar |

Sem permissão nova (os módulos já existiam). Catálogo de eventos: 59 tipos (`conciliacao.correcao_solicitada`). Telas: o pedido de correção na análise
`/solicitacoes-oe/:id`, Configurações › Integração com o OE › Estado diário e Integrações › Pendências de integração (`/integracoes/pendencias`).

## Testes

```bash
dotnet test                       # todos (Microsoft.Testing.Platform, xUnit v3)
dotnet test --project tests/Techub.BaseInstalada.Api.Tests
```

Sem SQL Server: Api com `WebApplicationFactory` + EF InMemory; o modelo EF é conferido com o catálogo do Node sem
conexão. A ferramenta de carga é testada com origem e destino em memória (`tests/Techub.BaseInstalada.DataLoad.Tests`). A compatibilidade com o Node usa tokens e hashes gerados pelas próprias bibliotecas do Node. SMTP e AD são dublês
(`FakeEmailTransport`, `FakeLdapConnector`): nenhum teste envia e-mail nem conecta em LDAP. O limite de requisições fica desligado no `ApiFactory`
(`RATE_LIMIT_ENABLED=false`) e tem testes próprios (`RateLimitApiTests`). Webhooks: DNS e HTTP por dublês (`FakeHostResolver`, `HttpMessageHandler` de
mentira) e a chave de teste `ApiFactory.WebhookTestKey` — nenhum teste consulta DNS nem faz HTTP; o despachante é testado em
`tests/Techub.BaseInstalada.Worker.Tests` (EF InMemory e relógio ajustável).

### Suíte em SQL Server real (opcional)

`tests/Techub.BaseInstalada.SqlServer.Tests` cobre o que o InMemory não cobre (migrations, collation, índices únicos filtrados, SEQUENCE, gravações
condicionais com corrida real, reserva de webhooks entre instâncias, recuperação das presas em IN_FLIGHT e reprocessar com as tentativas zeradas (UPDATEs
condicionais), consultas traduzidas, transações da integração e a gravação da ferramenta de carga). **Só
roda com a variável `BI_SQLSERVER_TEST_CONNECTION`**; sem ela os testes aparecem como ignorados e o `dotnet test` continua verde.

```bash
export BI_SQLSERVER_TEST_CONNECTION="Server=sql-testes;User Id=bi_tests;Password=***;TrustServerCertificate=True"   # o Database é ignorado
dotnet test --project tests/Techub.BaseInstalada.SqlServer.Tests
```

- A suíte cria um banco **dedicado** `bi_tests_<yyyyMMddHHmmss>_<8 hex>` (`COLLATE Latin1_General_100_CI_AI`), aplica as migrations, roda e **apaga o banco no
  fim** (só apaga nomes nesse formato; um teste da carga cria um segundo banco do mesmo jeito). Se o processo for interrompido, apague à mão os `bi_tests_*`
  que sobrarem.
- O login precisa criar e apagar banco: papel de servidor `dbcreator` (ou `CREATE ANY DATABASE`; quem cria vira dono e pode apagar). Use um **servidor de
  testes** — nunca o de produção — e não aponte para o banco de desenvolvimento.

## Ferramentas

| Comando | Faz |
|---|---|
| `dotnet run --project tools/Techub.BaseInstalada.Smoke -- --url <Api>` | Teste de fumaça da Api no ar (B15 parte 2; porte do `smoke-homolog.ts`): health, correlação, CORS, login (credencial só por `SMOKE_LOGIN`/`SMOKE_PASSWORD` ou `SMOKE_TOKEN`), contexto da sessão, listagens e logout. Saída 0/1/3. `../docs/smoke-homologacao.md` |
| `docs/retencao.sql` (SSMS/sqlcmd) | Retenção dos dados técnicos (B15 parte 2; porte do `retention.ts`): só conta por padrão (`@Executar = 0`). `../docs/retencao-dados.md` |
| `npm run config:migrar` / `npm run config:conferir` (raiz) | Cópia única do `backend/.env` para os user-secrets / conferência dos nomes ([Configuração](#configuração-variáveis-de-ambiente)) |
| `tools/catalog-to-ef/*.mjs`, `tools/domain-event-catalog/generate.mjs` | **Aposentados** na B15 parte 2 (geradores e comparador a partir dos arquivos do Node; sem os caminhos explícitos, só explicam e saem): `tools/README.md` |
| `dotnet run --project tools/Techub.BaseInstalada.DataLoad -- --dry-run` (ou `--execute`) | Carga dos dados do MySQL para o SQL Server já migrado ([Carga dos dados](#carga-dos-dados-mysql--sql-server)) |
| `dotnet ef migrations add <Nome> --project src/Techub.BaseInstalada.Data --startup-project src/Techub.BaseInstalada.Data` | Nova migration (uma por bloco das histórias; registre as mudanças de esquema em `tests/Techub.BaseInstalada.Data.Tests/Schema/dotnet-evolucoes.json`) |
| `dotnet pack src/Shared/Techub.Core.Domain -c Release` (idem para os outros Core) | Pacotes NuGet internos |

## Estrutura

```
backend-dotnet/
├── Techub.BaseInstalada.slnx, Directory.Build.props, Directory.Packages.props, global.json
├── src/
│   ├── Shared/Techub.Core.{Domain,Application,Data,Api}   comuns às aplicações Techub (NuGet interno; planilhas: export/import)
│   ├── Techub.BaseInstalada.Domain                        entidades (uma por tabela) e regras
│   ├── Techub.BaseInstalada.Application                   services por módulo, DTOs, validadores, portas
│   ├── Techub.BaseInstalada.Data                          DbContext, Map/, repositórios, migrations
│   ├── Techub.BaseInstalada.Api                           controllers, autenticação JWT, hosting, SMTP (MailKit) e AD (Novell)
│   └── Techub.BaseInstalada.Worker                        despachante de webhooks (e o esqueleto da fila de e-mails)
├── tests/                                                 Domain, Application, Data, Api, Worker, Architecture, DataLoad e SqlServer (opcional)
├── tools/Techub.BaseInstalada.DataLoad/                   ferramenta de carga MySQL → SQL Server (ADR-026)
├── tools/Techub.BaseInstalada.Smoke/                      teste de fumaça da Api no ar (B15 parte 2)
├── tools/catalog-to-ef/, tools/domain-event-catalog/      geradores da fase 1, aposentados (tools/README.md)
└── docs/                                                  ADR, arquitetura, portabilidade, migration × mssql.sql
```
