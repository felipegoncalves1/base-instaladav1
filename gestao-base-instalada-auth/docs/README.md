# Documentação funcional e operacional (raiz)

Desde a **B15 parte 2** (07/12/2026, ADR-043) o sistema roda só com o backend **.NET** (`backend-dotnet/`) e o front (`frontend/`); o backend Node
(`backend/`) foi desligado. Estes documentos nasceram no tempo do Node: os de **operação** foram reescritos para o .NET e o SQL Server; os
**funcionais** continuam valendo como descrição do comportamento (com os caminhos de código apontando para o .NET); os que descrevem algo que
mudou ou saiu estão marcados como histórico/obsoleto, com o motivo no topo. Documentação técnica do .NET: `backend-dotnet/README.md` e
`backend-dotnet/docs/` (decisões, arquitetura, histórias e o [mapa Node → .NET](../backend-dotnet/docs/mapa-node-dotnet.md)).

| Documento | Situação |
|---|---|
| [backup-restore.md](backup-restore.md) | **Reescrito** — backup e restauração no SQL Server (T-SQL) |
| [retencao-dados.md](retencao-dados.md) | **Reescrito** — retenção pelo `backend-dotnet/docs/retencao.sql` |
| [configuracao-env.md](configuracao-env.md) | **Reescrito** — user-secrets, variáveis de ambiente e a migração do `backend/.env` |
| [seguranca-operacional.md](seguranca-operacional.md) | **Reescrito** — proteções HTTP no .NET |
| [smoke-homologacao.md](smoke-homologacao.md) | **Reescrito** — teste de fumaça `tools/Techub.BaseInstalada.Smoke` |
| [backend-integration-tests.md](backend-integration-tests.md) | **Reescrito** — testes do .NET |
| [seeds.md](seeds.md) | **Reescrito** — dados iniciais por migrations e pela carga |
| [smoke-test.md](smoke-test.md) | Roteiro manual de homologação (pré-requisitos atualizados; telas mudaram nas histórias — nota no topo) |
| [banco-performance-indexacao.md](banco-performance-indexacao.md) | **Histórico** (MySQL/Knex), com as consultas de diagnóstico do SQL Server no topo |
| [evidencias-homologacao.md](evidencias-homologacao.md) | **Histórico** — homologação de 02/06/2026 com o Node |
| [homologacao-perfis.md](homologacao-perfis.md) | **Histórico** quanto ao seed; a matriz de permissões continua como referência |
| [maquina-estados-ciclo.md](maquina-estados-ciclo.md) | **Histórico** — a máquina de estados mudou no B11 (ADR-038) |
| [localidades.md](localidades.md) | **Obsoleto** — Localidades convertidas em Clientes (loja) na CLI-07 (B08) |
| [architecture/webhook-dispatcher-implementation.md](architecture/webhook-dispatcher-implementation.md) | **Obsoleto** como guia de operação (implementação do Node); despachante no Worker .NET (ADR-025) |
| [architecture/webhook-dispatcher-sdd.md](architecture/webhook-dispatcher-sdd.md) | Especificação válida (portada para o .NET) |
| [architecture/domain-events.md](architecture/domain-events.md) | Conceitos válidos; catálogo no `DomainEventCatalog.json` do .NET |
| [operational-scope-foundation.md](operational-scope-foundation.md) | Funcional, com a nota do contexto da sessão (B04) e os arquivos do .NET |
| [lgpd-mascaramento.md](lgpd-mascaramento.md), [sessao-timeout.md](sessao-timeout.md), [dossie-ativo.md](dossie-ativo.md), [dossie-contrato.md](dossie-contrato.md), [documentos-fiscais-ciclo.md](documentos-fiscais-ciclo.md) | Funcionais; caminhos de código apontam para o .NET |
| [filiais.md](filiais.md), [produto-modelo-part-number.md](produto-modelo-part-number.md), [integracao-escopo-contratado.md](integracao-escopo-contratado.md), [base-instalada-projeto.md](base-instalada-projeto.md) | Funcionais; as regras foram atualizadas pelas histórias (Filial no B02, catálogo no B05, loja no escopo no B08, Projeto no B03) — prevalecem `backend-dotnet/docs/historias.md` e os ADRs |
| [aprovacao-email.md](aprovacao-email.md), [auditoria-eventos-logs.md](auditoria-eventos-logs.md), [autorizacao-e-menus.md](autorizacao-e-menus.md), [eventos-dominio.md](eventos-dominio.md), [home-operacional.md](home-operacional.md) | Funcionais (comportamento mantido no .NET) |
| [frontend-layout-guidelines.md](frontend-layout-guidelines.md), [frontend-loading-guidelines.md](frontend-loading-guidelines.md), [selects-autocomplete.md](selects-autocomplete.md) | Guias do front (válidos) |
