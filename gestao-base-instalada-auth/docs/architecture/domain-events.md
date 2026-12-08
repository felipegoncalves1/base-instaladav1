# Domain Events — Arquitetura

> **Nota (B15 parte 2, 07/12/2026 — ADR-043):** escrito para o backend Node (desligado). Os conceitos valem para o .NET (`DomainEventService`, evento gravado na mesma transação da operação desde o B10 — ADR-037). Equivalências Node → .NET: [backend-dotnet/docs/mapa-node-dotnet.md](../../backend-dotnet/docs/mapa-node-dotnet.md).

## 1. Objetivo

Os eventos de domínio registram **fatos de negócio** ocorridos no sistema Base Instalada. São a fonte oficial para rastreabilidade operacional e futura distribuição a sistemas externos (Webhook Dispatcher, Middleware, BI, ERP).

Um evento de domínio responde à pergunta: **"O que aconteceu no negócio?"**

---

## 2. Diferença entre domain_events, audit_logs e integration_logs

| Aspecto | `audit_logs` | `domain_events` | `integration_logs` / `integration_imports` |
|---|---|---|---|
| Pergunta | "Quem fez o quê?" | "O que aconteceu no negócio?" | "Como foi a execução técnica?" |
| Foco | Ação do ator (quem, quando, o quê) | Fato de negócio estruturado | Execução de API/importação/webhook |
| Granularidade | Técnica — old values / new values | Negocial — payload padronizado | Técnica — status HTTP, erros, retentativas |
| Mutabilidade | Imutável | Imutável (status pode ser atualizado) | Imutável |
| Destino | Trilha de auditoria interna | Notificações, Middleware, BI, dossiê | Diagnóstico e reparo de importações |
| Exemplo | `edicao_ciclo por Felipe às 10:00` | `ciclo.status_alterado: PENDENTE → ATIVO` | `POST /v1/integracao status=422 latency=50ms` |

**Regras:**
- Eventos de domínio **não substituem** audit_logs.
- Eventos de domínio **não substituem** integration_logs.
- Os três sistemas coexistem e se complementam.

---

## 3. Padrão de payload (envelope canônico)

Todo evento persiste o envelope completo em `payload_json`:

```json
{
  "eventId": "550e8400-e29b-41d4-a716-446655440000",
  "eventType": "ciclo.status_alterado",
  "schemaVersion": "1.0",
  "occurredAt": "2026-06-15T14:30:00.000Z",
  "sourceSystem": "BASE_INSTALADA",
  "businessUnit": {
    "id": 1,
    "codigo": "TECNOSET",
    "nome": "TechHub"
  },
  "aggregate": {
    "type": "ciclo",
    "id": 123
  },
  "correlationId": "corr_abc123",
  "causationId": "cmd_xyz789",
  "triggeredBy": {
    "type": "user",
    "id": 10,
    "name": "Felipe Carvalho"
  },
  "data": {
    "cicloId": 123,
    "cicloCodigo": "BI-2026-000123",
    "statusAnterior": "PENDENTE",
    "statusNovo": "EM_IMPLANTACAO"
  },
  "metadata": {
    "environment": "production",
    "origin": "ui",
    "requestId": "req_def456",
    "ip": "192.168.1.1",
    "userAgent": "Mozilla/5.0..."
  }
}
```

### Campos obrigatórios

| Campo | Tipo | Regra |
|---|---|---|
| `eventId` | UUID | Gerado automaticamente por `DomainEventService` |
| `eventType` | string | Formato `entidade.verbo_passado` (ex: `ciclo.status_alterado`) |
| `schemaVersion` | string | Default `"1.0"`. Incrementar em mudanças incompatíveis |
| `occurredAt` | ISO 8601 UTC | Momento real do acontecimento |
| `sourceSystem` | `"BASE_INSTALADA"` | Fixo para todos os eventos deste sistema |
| `aggregate.type` | string | Entidade principal: `ciclo`, `ativo`, `projeto`, etc. |
| `triggeredBy.type` | `user\|system\|integration\|job` | Quem disparou o evento |

### Campos opcionais mas recomendados

| Campo | Quando usar |
|---|---|
| `businessUnit` | Sempre que o evento for operacional (escopo BU) |
| `correlationId` | Quando faz parte de uma operação de mais de um evento |
| `causationId` | Quando causado por outro evento específico |
| `data.*` | Dados funcionais suficientes para reconstruir o fato |

---

## 4. Tabela `domain_events`

| Coluna | Tipo | Descrição |
|---|---|---|
| `event_id` | UUID único | Identificador global |
| `event_type` | VARCHAR(100) | Ex: `ciclo.status_alterado` |
| `schema_version` | VARCHAR(10) | Ex: `1.0` |
| `aggregate_type` | VARCHAR(100) | Entidade principal |
| `aggregate_id` | INT nullable | ID da entidade |
| `business_unit_id` | FK nullable | BU — para isolamento e filtragem |
| `cliente_id` / `projeto_id` / etc. | FK nullable | Vínculos para consultas contextuais |
| `actor_user_id` | FK nullable | Usuário que causou o evento |
| `actor_type` | ENUM | `USER\|SYSTEM\|INTEGRATION\|JOB` |
| `source` | ENUM | `WEB_APP\|API\|SYSTEM_JOB\|IMPORT\|INTEGRATION` |
| `correlation_id` | UUID nullable | Liga eventos de uma mesma operação |
| `causation_id` | UUID nullable | event_id que causou este evento |
| `payload_json` | TEXT | Envelope canônico completo (JSON) |
| `metadata_json` | TEXT | Metadados técnicos (espelho de `payload.metadata`) |
| `occurred_at` | TIMESTAMP | Momento do acontecimento |
| `status` | ENUM | `RECORDED\|PROCESSED\|IGNORED\|ERROR` |

> **Nota**: As colunas FK (`projeto_id`, `ciclo_id`, etc.) são redundantes com os dados dentro de `payload_json`, mas existem para permitir queries SQL eficientes sem necessidade de JSON parsing.

---

## 5. Catálogo oficial de eventos

O catálogo completo está em `backend-dotnet/src/Techub.BaseInstalada.Application/Eventos/DomainEventCatalog.json` (a fonte desde o B07; 59 tipos no B15).

### Integração — Escopo Contratado

| Evento | Quando |
|---|---|
| `integracao.escopo_contratado_recebido` | Lote recebido antes do processamento |
| `integracao.escopo_contratado_processado` | Lote processado sem erros |
| `integracao.escopo_contratado_processado_com_erros` | Lote com falhas parciais |
| `integracao.escopo_contratado_item_criado` | Item criado com sucesso |
| `integracao.escopo_contratado_item_atualizado` | Item atualizado por idempotência |
| `integracao.escopo_contratado_item_rejeitado` | Item rejeitado por validação |
| `integracao.escopo_contratado_ciclos_pendentes_criados` | Ciclos PENDENTE criados para um item |

### Ativo

| Evento | Quando |
|---|---|
| `ativo.criado` | Ativo cadastrado manualmente |
| `ativo.alterado` | Dados do ativo editados |
| `ativo.criado_pendente_por_integracao` | Ativo planejado criado por integração |
| `ativo.numero_serie_alterado` | Número de série físico alterado |
| `ativo.numero_serie_logico_alterado` | Número de série lógico alterado |
| `ativo.modelo_alterado` | Modelo do ativo alterado |
| `ativo.codigo_terceiros_alterado` | Código de terceiros alterado |
| `ativo.baixado` | Ativo baixado/desativado |

### Ciclo / Base Instalada

| Evento | Quando |
|---|---|
| `ciclo.criado` | Ciclo criado via UI ou API |
| `ciclo.criado_pendente_por_integracao` | Ciclo PENDENTE criado por integração |
| `ciclo.pendente_criado` | Ciclo criado com status PENDENTE (qualquer origem) |
| `ciclo.status_alterado` | Status do ciclo alterado |
| `ciclo.em_implantacao` | Ciclo avançou para EM_IMPLANTACAO |
| `ciclo.ativado` | Ciclo avançou para ATIVO |
| `ciclo.devolucao_solicitada` | Devolução iniciada |
| `ciclo.devolvido` | Ativo devolvido |
| `ciclo.encerrado` | Ciclo encerrado com status final |
| `ciclo.cancelado` | Ciclo cancelado |
| `ciclo.nf_envio_alterada` | NF de envio alterada |
| `ciclo.nf_devolucao_alterada` | NF de devolução alterada |
| `ciclo.dados_fiscais_alterados` | Campos fiscais alterados |
| `ciclo.localidade_alterada` | Localidade do ciclo alterada |
| `ciclo.troca_tecnica_vinculada` | Troca técnica vinculada |
| `ciclo.troca_tecnica_iniciada` | Troca técnica habilitada |
| `ciclo.troca_tecnica_alterada` | Ciclo substituído alterado |
| `ciclo.troca_tecnica_removida` | Troca técnica removida |

### Cadastros

| Evento | Quando |
|---|---|
| `cliente.criado` / `cliente.alterado` | Cliente criado ou editado |
| `projeto.criado` / `projeto.alterado` | Projeto criado ou editado |
| `projeto.cliente_vinculado` / `desvinculado` / `clientes_sincronizados` | Vínculo projeto-cliente |
| `contrato.criado` / `contrato.alterado` | Contrato criado ou editado |
| `localidade.criada` / `localidade.alterada` | Localidade criada ou editada |
| `filial.criada` / `filial.alterada` | Filial criada ou editada |
| `fabricante.criado` / `fabricante.codigo_terceiros_alterado` | Fabricante |
| `tecnologia.criada` / `tecnologia.codigo_terceiros_alterado` | Tecnologia |
| `tipo_ativo.criado` / `tipo_ativo.codigo_terceiros_alterado` | Tipo de ativo |
| `modelo_ativo.criado` / `modelo_ativo.alterado` / `part_number_alterado` / `codigo_terceiros_alterado` | Modelo de ativo |
| `usuario.aprovado` / `usuario.rejeitado` | Aprovação de usuário |

---

## 6. Como publicar novos eventos

```typescript
// Importação direta (sem dynamic import — DomainEventService não causa circular dependency)
import { DomainEventService } from './DomainEventService';

// Após a operação de negócio:
await DomainEventService.recordEvent({
  eventType:     'ciclo.status_alterado',   // deve estar no catálogo
  aggregateType: 'ciclo',
  aggregateId:   ciclo.id,
  businessUnitId: buId,
  projetoId:     ciclo.projeto_id,
  contratoId:    ciclo.contrato_id,
  cicloId:       ciclo.id,
  actorUserId:   actorId,
  actorType:     'USER',
  source:        'WEB_APP',
  payload: {
    cicloId:        ciclo.id,
    cicloCodigo:    ciclo.codigo,
    statusAnterior: 'PENDENTE',
    statusNovo:     'EM_IMPLANTACAO',
  },
}).catch(() => {}); // recordEvent já nunca lança — .catch() é opcional mas explícito
```

**Regras:**
- `eventType` deve seguir o formato `entidade.verbo_passado`
- Preferir tipos do catálogo — tipos fora do catálogo geram warning no log
- O campo `payload` deve ter dados suficientes para reconstruir o fato sem consulta ao banco
- `recordEvent` **nunca lança exceção** — falha silenciosa com log de erro
- Não incluir senhas, tokens, secrets ou headers de autenticação no payload

---

## 7. Regras de segurança e mascaramento

O `DomainEventService.maskSensitiveData()` aplica redaction automático em qualquer campo cujo nome (case-insensitive) seja:

```
password, senha, secret, token, apikey, api_key,
authorization, auth, credential, credencial, private_key,
privatekey, access_token, refresh_token, jwt, bearer
```

**Regras adicionais:**
- Segregação por BU: a listagem de eventos sempre filtra `business_unit_id`
- PROJECT_RESTRICTED: usuários veem apenas eventos com `projeto_id IN (allowedProjectIds)` ou `projeto_id IS NULL`
- Cross-BU: impossível por design — `business_unit_id` é sempre injetado pelo middleware de autenticação

---

## 8. Versionamento de schema

| Regra | Descrição |
|---|---|
| Nunca remover campo | Campos do payload existente não podem ser removidos |
| Nunca mudar semântica | O significado de um campo não pode mudar na mesma versão |
| Novos campos são opcionais | Adições backward-compatible mantêm `schemaVersion: "1.0"` |
| Mudanças incompatíveis | Exigem novo `schemaVersion` (ex: `"2.0"`) e documentação |
| Consumidor identifica versão | Middleware/Webhook usam `eventType + schemaVersion` para parsing |

**Como incrementar:**
1. Criar nova entrada no catálogo com `schemaVersion: "2.0"`
2. Atualizar o tipo TypeScript em `src/types/domain-events.types.ts`
3. Documentar a mudança e os campos removidos/alterados neste arquivo

---

## 9. O que NÃO deve ser feito na Base Instalada

- **Não implementar** lógica de transformação de payload para sistemas externos (Protheus, CAI, OE, BI, faturamento)
- **Não implementar** webhook_subscriptions, webhook_deliveries ou delivery_attempts
- **Não implementar** envio HTTP para fora desta aplicação
- **Não criar** projeto de middleware neste repositório
- **Não criar** regras que referenciem sistemas externos por nome dentro dos serviços da Base Instalada

A Base Instalada **registra fatos**. A distribuição e transformação são responsabilidade do Middleware externo.

---

## 10. Preparação para lotes futuros

### Lote 1 — Webhook Dispatcher (repositório separado)

Tabelas previstas (NÃO criar neste repositório):
- `webhook_subscriptions` — quais endpoints recebem quais event types
- `webhook_delivery_attempts` — retentativas por entrega

O Dispatcher consumirá `domain_events` via polling ou outbox pattern, transformará o payload conforme o destino, e registrará as entregas.

### Middleware externo

Projeto separado responsável por:
- Mapear `eventType` para payload específico de cada sistema (Protheus, CAI, etc.)
- Gerenciar erros e retentativas
- Expor status de entrega

### Outbox Pattern (futuro, opcional)

Se necessário garantia de exactly-once delivery:
- Adicionar coluna `dispatched_at` em `domain_events`
- Criar job que lê eventos `RECORDED` + `dispatched_at IS NULL` e os envia

---

## 11. Endpoints disponíveis

| Rota | Método | Permissão | Descrição |
|---|---|---|---|
| `/v1/domain-events` | GET | `eventos_dominio.read` | Lista paginada com filtros |
| `/v1/domain-events/:id` | GET | `eventos_dominio.read` | Detalhe com envelope completo |
| `/v1/domain-events/entity/:type/:id` | GET | `eventos_dominio.read` | Eventos de uma entidade |

---

## 12. Diferença entre este doc e docs/eventos-dominio.md

O arquivo `docs/eventos-dominio.md` é a documentação operacional (referência rápida para desenvolvedores). Este arquivo (`docs/architecture/domain-events.md`) é a documentação arquitetural, cobrindo decisões de design, versionamento, segurança, e roadmap de integração.
