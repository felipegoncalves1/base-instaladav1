# Webhook Dispatcher — SDD (Specification Driven Development)

> **Nota (B15 parte 2, 07/12/2026 — ADR-043):** especificação de junho (lote BI-02/03), implementada primeiro no Node e portada para o Worker .NET (ADR-025, ADR-027); o comportamento descrito continua valendo. Equivalências Node → .NET: [backend-dotnet/docs/mapa-node-dotnet.md](../../backend-dotnet/docs/mapa-node-dotnet.md).

**Projeto:** Gestão Base Instalada  
**Lote:** BI-02 / BI-03  
**Status:** Implementado  
**Data:** 2026-06-16

---

## 1. Objetivo

Permitir que o sistema publique eventos de domínio para sistemas externos (ex: Techub Middleware) de forma assíncrona, segura e idempotente, seguindo o padrão Outbox.

A Base Instalada **apenas publica fatos**. Transformação, roteamento e regras de sistemas externos são responsabilidade do Middleware receptor.

---

## 2. Princípios Arquiteturais

- **Outbox Pattern**: evento gravado em `domain_events` → worker lê → cria deliveries → envia HTTP.
- **Nunca síncrono**: nenhum envio HTTP ocorre dentro de transações de negócio.
- **Sem acoplamento**: nenhuma regra de Protheus, CAI, OE, BI ou similar no código.
- **Idempotência**: `idempotency_key = event_id + '_' + subscription_id` garante entrega única.
- **Secret nunca em log**: descriptografado apenas em memória para assinar o request.

---

## 3. Fluxo

```
[Service de negócio]
  └─ DomainEventService.recordEvent()
      └─ domain_events (status=RECORDED, processed_at=NULL)

[WebhookDispatcherWorker] — polling a cada WEBHOOK_WORKER_INTERVAL_MS
  Phase A: domain_events RECORDED
    └─ Verifica envelope canônico (tem eventId no topo)
    └─ Resolve webhook_subscriptions ativas por event_type + business_unit_id
    └─ Cria webhook_deliveries (idempotente)
    └─ Marca domain_events.processed_at

  Phase B: webhook_deliveries PENDING ou RETRY_SCHEDULED vencidas
    └─ Marca IN_FLIGHT
    └─ Busca subscription (com secret_encrypted)
    └─ WebhookHttpClientService.send() — POST com HMAC
    └─ Grava webhook_delivery_attempts
    └─ DELIVERED | RETRY_SCHEDULED | DEAD_LETTER | FAILED
```

---

## 4. Tabelas Criadas

### webhook_subscriptions
| Campo | Tipo | Obrigatório | Default |
|---|---|---|---|
| id | INT AUTO_INCREMENT | ✓ | — |
| business_unit_id | INT | ✓ | — |
| name | VARCHAR(255) | ✓ | — |
| description | VARCHAR(1000) | — | NULL |
| event_type | VARCHAR(200) | ✓ | — |
| status_filter | VARCHAR(200) | — | NULL |
| filter_json | TEXT | — | NULL |
| target_url | VARCHAR(2000) | ✓ | — |
| http_method | VARCHAR(10) | ✓ | 'POST' |
| headers_json | TEXT | — | NULL |
| secret_encrypted | TEXT | ✓ | — |
| signature_algorithm | VARCHAR(50) | ✓ | 'HMAC-SHA256' |
| is_active | BOOLEAN | ✓ | true |
| timeout_ms | INT | ✓ | 10000 |
| max_retries | INT | ✓ | 5 |
| retry_strategy_json | TEXT | — | NULL |
| created_by | INT | — | NULL |
| updated_by | INT | — | NULL |
| created_at / updated_at | TIMESTAMP | ✓ | — |
| deleted_at | TIMESTAMP | — | NULL (soft delete) |

### webhook_deliveries
| Campo | Tipo | Obrigatório | Default |
|---|---|---|---|
| id | INT AUTO_INCREMENT | ✓ | — |
| subscription_id | INT | ✓ | — |
| business_unit_id | INT | ✓ | — |
| domain_event_id | INT | ✓ | — |
| event_id | VARCHAR(36) | ✓ | — |
| event_type | VARCHAR(200) | ✓ | — |
| payload_json | TEXT | ✓ | — |
| payload_schema_version | VARCHAR(10) | ✓ | '1.0' |
| status | VARCHAR(30) | ✓ | 'PENDING' |
| attempts_count | INT | ✓ | 0 |
| next_retry_at | TIMESTAMP | — | NULL |
| last_error | TEXT | — | NULL |
| correlation_id | VARCHAR(200) | — | NULL |
| idempotency_key | VARCHAR(500) | ✓ | — |
| dispatched_at | TIMESTAMP | — | NULL |
| created_at / updated_at | TIMESTAMP | ✓ | — |

### webhook_delivery_attempts
| Campo | Tipo | Obrigatório |
|---|---|---|
| id | INT AUTO_INCREMENT | ✓ |
| delivery_id | INT | ✓ |
| attempt_number | INT | ✓ |
| request_url | VARCHAR(2000) | ✓ |
| request_headers_masked | TEXT | — |
| response_status | INT | — |
| response_headers_masked | TEXT | — |
| response_body_truncated | TEXT (≤10KB) | — |
| duration_ms | INT | — |
| retry_after_ms | INT | — |
| error_message | TEXT | — |
| created_at | TIMESTAMP | ✓ |

---

## 5. Estados de Delivery

```
PENDING ──→ IN_FLIGHT ──→ DELIVERED
                │
                ├──→ FAILED (400/401/403/422)
                │
                ├──→ RETRY_SCHEDULED (429/5xx/timeout)
                │         │
                │         └──→ IN_FLIGHT (quando next_retry_at <= now)
                │
                └──→ DEAD_LETTER (esgotou max_retries)

PENDING | RETRY_SCHEDULED ──→ CANCELED (por ação do usuário)
FAILED | DEAD_LETTER ──→ PENDING (reprocessamento manual)
```

---

## 6. Contrato HTTP

### Request
```
POST {target_url}
Content-Type: application/json
x-bi-event-id: <UUID do evento>
x-bi-event-type: <eventType>
x-bi-event-version: <schemaVersion>
x-bi-correlation-id: <correlationId ou vazio>
x-bi-timestamp: <occurredAt ISO 8601>
x-bi-idempotency-key: <event_id>_<subscription_id>
x-bi-signature: sha256=<hmac-hex>

{...envelope canônico do domain_events.payload_json}
```

### Respostas e Ações
| Status | Ação |
|---|---|
| 202 Accepted | DELIVERED |
| 409 Conflict | DELIVERED (idempotente) |
| 400 Bad Request | FAILED (definitivo) |
| 401 Unauthorized | FAILED (definitivo) |
| 403 Forbidden | FAILED (definitivo) |
| 422 Unprocessable Entity | FAILED (definitivo) |
| 429 Too Many Requests | RETRY_SCHEDULED (respeita Retry-After) |
| 5xx | RETRY_SCHEDULED |
| Timeout/Rede | RETRY_SCHEDULED |

---

## 7. HMAC

- Algoritmo: HMAC-SHA256
- Header: `x-bi-signature: sha256=<hex>`
- Base da assinatura: raw body string (JSON do payload_json)
- Implementação: `crypto.createHmac('sha256', secret).update(rawBody, 'utf8').digest('hex')`

---

## 8. Criptografia de Secret

- Algoritmo: AES-256-GCM
- Chave mestra: variável de ambiente `WEBHOOK_ENCRYPTION_KEY` (32 bytes: 64 hex ou 44 base64)
- Formato armazenado: `<iv_hex>:<authTag_hex>:<ciphertext_hex>`
- IV: 128 bits aleatórios por encrypt
- authTag: 128 bits
- Secret descriptografado apenas em memória durante o dispatch

---

## 9. Retry Policy (padrão)

| Após tentativa | Delay |
|---|---|
| 1 | +1 minuto |
| 2 | +5 minutos |
| 3 | +15 minutos |
| 4 | +1 hora |
| 5 (= max_retries) | DEAD_LETTER |

Customizável por subscription via `retry_strategy_json: { "delays": [0, 60000, ...] }`.

---

## 10. Permissões

Módulo: `webhook_events`

| Ação | Permissão |
|---|---|
| Listar subscriptions / deliveries / health | `read` |
| Criar subscription | `create` |
| Editar / ativar-inativar subscription | `update` |
| Excluir subscription | `delete` |
| Reprocessar / cancelar delivery | `update` |

---

## 11. Segurança

- `secret_encrypted` nunca retornado em API — substituído por `secret_masked: '****'`
- `request_headers_masked` e `response_headers_masked` passados por `DomainEventService.maskSensitiveData()`
- Headers customizados não podem sobrescrever: `Content-Type`, `x-bi-event-id`, `x-bi-event-type`, `x-bi-event-version`, `x-bi-correlation-id`, `x-bi-timestamp`, `x-bi-idempotency-key`, `x-bi-signature`
- `response_body_truncated` limitado a 10 KB
- `WEBHOOK_ENCRYPTION_KEY` obrigatória apenas em runtime (não no boot com worker desabilitado)

---

## 12. Eventos Legados

Eventos gravados antes do Lote 0 não têm `eventId` no `payload_json`. O dispatcher detecta isso e:
- Ignora o evento
- Marca `domain_events.processed_at` para evitar re-processamento
- Registra warn no log
- **Não** tenta reconstruir payload legado

---

## 13. Limitações deste Lote

- **Sem tela frontend** — gerenciamento só via API
- **Worker = polling simples** — sem BullMQ/Redis (pode ser adicionado em lote futuro se carga exigir)
- **`filter_json` armazenado** mas sem engine de filtragem — campo disponível para evolução futura
- `status_filter` armazenado mas não implementado como filtro de eventos — reservado para evolução
- Sem alerta automático de DEAD_LETTER — apenas status disponível via health endpoint
- Sem rotação automática de `WEBHOOK_ENCRYPTION_KEY` — mudança de chave invalida secrets existentes
