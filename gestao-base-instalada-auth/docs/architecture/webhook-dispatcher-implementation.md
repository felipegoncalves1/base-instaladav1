# Webhook Dispatcher — Guia de Implementação e Operação

> **Nota (B15 parte 2, 07/12/2026 — ADR-043):** guia da implementação no backend Node (desligado) — **obsoleto como guia de operação**. O despachante roda no Worker .NET (ADR-025, ADR-027): operação em `backend-dotnet/README.md`, "Worker"; código em `Application/Webhooks/` e `Worker/Workers.cs`. O script de normalização citado abaixo não foi portado (motivo no mapa). Equivalências Node → .NET: [backend-dotnet/docs/mapa-node-dotnet.md](../../backend-dotnet/docs/mapa-node-dotnet.md).

**Projeto:** Gestão Base Instalada  
**Data:** 2026-06-16

---

## 1. O Que Foi Implementado

### Migrations
| Arquivo | Tabela |
|---|---|
| `20260616210000_create_webhook_subscriptions.ts` | `webhook_subscriptions` |
| `20260616220000_create_webhook_deliveries.ts` | `webhook_deliveries` |
| `20260616230000_create_webhook_delivery_attempts.ts` | `webhook_delivery_attempts` |

### Services
| Service | Responsabilidade |
|---|---|
| `WebhookSecretCryptoService` | Criptografia AES-256-GCM do secret |
| `WebhookSignatureService` | Geração e verificação de HMAC-SHA256 |
| `WebhookRetryService` | Lógica de retry, backoff, classificação de HTTP status |
| `WebhookSubscriptionService` | CRUD de subscriptions, resolve subscriptions para dispatcher |
| `WebhookDeliveryService` | CRUD de deliveries, status transitions, health stats |
| `WebhookHttpClientService` | Envio HTTP com HMAC, mascaramento de headers, timeout |
| `WebhookDispatcherWorker` | Worker polling: processa domain_events e dispatcha deliveries |

### Controller e Rotas
- `WebhookController` — 11 endpoints sob `/api/v1/webhooks/`
- Rotas adicionadas em `src/api/routes/index.ts`

### Seed
- `20260616000001_webhook_permissions_seed.ts` — módulo `webhook_events` com CRUD para Administrador

### Variáveis de Ambiente Adicionadas em `env.ts`
```
WEBHOOK_ENCRYPTION_KEY=      # 64 hex chars (32 bytes) — necessário para criar/usar subscriptions
WEBHOOK_WORKER_ENABLED=false # 'true' para iniciar o worker no boot
WEBHOOK_WORKER_INTERVAL_MS=5000    # intervalo entre ciclos do worker
WEBHOOK_WORKER_BATCH_SIZE=20       # máximo de eventos/deliveries por ciclo
```

---

## 2. Como Ativar o Worker

### 1. Gerar WEBHOOK_ENCRYPTION_KEY
```bash
# Gera 32 bytes em hex (64 caracteres):
node -e "console.log(require('crypto').randomBytes(32).toString('hex'))"
```

### 2. Adicionar ao .env
```
WEBHOOK_ENCRYPTION_KEY=<64 hex chars gerados acima>
WEBHOOK_WORKER_ENABLED=true
WEBHOOK_WORKER_INTERVAL_MS=5000
WEBHOOK_WORKER_BATCH_SIZE=20
```

### 3. Executar migrations
```bash
cd backend
npm run db:migrate
```

### 4. Executar seed de permissões
```bash
npm run db:seed
```

### 5. Reiniciar o servidor
O worker inicia automaticamente após o `server.listen()` se `WEBHOOK_WORKER_ENABLED=true`.

---

## 3. Como Criar uma Subscription de Teste

### Pré-requisitos
- Usuário com role Administrador
- Business Unit ativa (x-business-unit-id)
- WEBHOOK_ENCRYPTION_KEY configurada

### Request
```http
POST /api/v1/webhooks/subscriptions
Authorization: Bearer <JWT>
x-business-unit-id: 1
Content-Type: application/json

{
  "name": "Middleware Teste — ciclos",
  "description": "Envia ciclo.criado para o Middleware em ambiente de teste",
  "eventType": "ciclo.criado",
  "targetUrl": "https://webhook.site/<seu-id>",
  "secret": "meu-segredo-forte-aqui",
  "timeoutMs": 10000,
  "maxRetries": 5,
  "isActive": true
}
```

### Response
```json
{
  "success": true,
  "data": {
    "id": 1,
    "business_unit_id": 1,
    "name": "Middleware Teste — ciclos",
    "event_type": "ciclo.criado",
    "target_url": "https://webhook.site/<seu-id>",
    "secret_masked": "****",
    "is_active": true,
    "signature_algorithm": "HMAC-SHA256",
    "timeout_ms": 10000,
    "max_retries": 5
  }
}
```

---

## 4. Como Simular Envio para Endpoint Mock

### Opção A — webhook.site (sem instalação)
1. Acesse https://webhook.site e copie sua URL única.
2. Use como `targetUrl` na subscription.
3. O site mostra os headers `x-bi-*` e o body recebidos.

### Opção B — servidor local mock com Node.js
```javascript
// mock-endpoint.js
const http = require('http');
http.createServer((req, res) => {
  let body = '';
  req.on('data', c => body += c);
  req.on('end', () => {
    console.log('[HEADERS]', req.headers);
    console.log('[BODY]', body);
    // Verificar assinatura HMAC:
    const crypto = require('crypto');
    const secret = 'meu-segredo-forte-aqui';
    const expected = 'sha256=' + crypto.createHmac('sha256', secret).update(body).digest('hex');
    console.log('[SIG MATCH]', expected === req.headers['x-bi-signature']);
    res.writeHead(202); // responder 202 para indicar sucesso
    res.end('OK');
  });
}).listen(4000, () => console.log('Mock em http://localhost:4000'));
```

Use `http://localhost:4000` como `targetUrl` (deve ser acessível pelo servidor backend).

### Opção C — ngrok (servidor local exposto)
```bash
ngrok http 4000
# Use a URL gerada como targetUrl na subscription
```

---

## 5. Consultar Status das Deliveries

### Health geral da BU
```http
GET /api/v1/webhooks/health
Authorization: Bearer <JWT>
x-business-unit-id: 1
```

```json
{
  "success": true,
  "data": {
    "worker_enabled": true,
    "worker_running": true,
    "deliveries": {
      "DELIVERED": 42,
      "PENDING": 0,
      "FAILED": 2,
      "DEAD_LETTER": 1
    }
  }
}
```

### Listar deliveries com filtros
```http
GET /api/v1/webhooks/deliveries?status=FAILED&eventType=ciclo.criado
Authorization: Bearer <JWT>
x-business-unit-id: 1
```

### Ver detalhe com tentativas
```http
GET /api/v1/webhooks/deliveries/5
Authorization: Bearer <JWT>
x-business-unit-id: 1
```

### Reprocessar delivery FAILED
```http
POST /api/v1/webhooks/deliveries/5/retry
Authorization: Bearer <JWT>
x-business-unit-id: 1
```

### Cancelar delivery PENDING
```http
POST /api/v1/webhooks/deliveries/5/cancel
Authorization: Bearer <JWT>
x-business-unit-id: 1
```

---

## 6. Verificar Assinatura no Receptor (Middleware)

```javascript
const crypto = require('crypto');

function verifyWebhookSignature(rawBody, signatureHeader, secret) {
  const expected = 'sha256=' + crypto.createHmac('sha256', secret)
    .update(rawBody, 'utf8')
    .digest('hex');
  // Timing-safe comparison
  const expectedBuf = Buffer.from(expected);
  const actualBuf = Buffer.from(signatureHeader);
  if (expectedBuf.length !== actualBuf.length) return false;
  return crypto.timingSafeEqual(expectedBuf, actualBuf);
}
```

---

## 7. Rotas da API

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/v1/webhooks/subscriptions` | read | Listar subscriptions da BU |
| POST | `/v1/webhooks/subscriptions` | create | Criar subscription |
| GET | `/v1/webhooks/subscriptions/:id` | read | Detalhe da subscription |
| PUT | `/v1/webhooks/subscriptions/:id` | update | Editar subscription |
| PATCH | `/v1/webhooks/subscriptions/:id/toggle` | update | Ativar/inativar |
| DELETE | `/v1/webhooks/subscriptions/:id` | delete | Excluir (soft delete) |
| GET | `/v1/webhooks/deliveries` | read | Listar deliveries (filtros: status, eventType, subscriptionId, correlationId, datas) |
| GET | `/v1/webhooks/deliveries/:id` | read | Detalhe com attempts |
| POST | `/v1/webhooks/deliveries/:id/retry` | update | Reprocessar FAILED/DEAD_LETTER |
| POST | `/v1/webhooks/deliveries/:id/cancel` | update | Cancelar PENDING/RETRY_SCHEDULED |
| GET | `/v1/webhooks/health` | read | Contadores por status |

---

## 8. Considerações de Segurança

### O que nunca aparece em logs
- `secret_encrypted` (nunca logado)
- Secret decriptado (em memória apenas durante dispatch)
- Headers `Authorization`, `token`, `apikey`, `cookie` (mascarados como `[REDACTED]`)

### O que é armazenado mascarado em `webhook_delivery_attempts`
- `request_headers_masked`: `DomainEventService.maskSensitiveData()` aplicado
- `response_headers_masked`: mesma máscara

### Mudança de WEBHOOK_ENCRYPTION_KEY
A mudança invalida todos os `secret_encrypted` existentes (não há migração automática).  
Procedimento: desabilitar worker, re-criptografar cada subscription via API, reabilitar worker.

---

## 9. Tratamento de Eventos Legados

### Problema
Em ambiente de desenvolvimento (e possivelmente em homologação) existem `domain_events` com `status=RECORDED` e `processed_at=NULL` que não podem ser despachados:
- `business_unit_id = null` — sem BU não há subscription possível
- `payload_json` inválido (não é JSON)
- `payload_json` sem envelope canônico (`eventId` não presente no topo)

O worker processa por `ORDER BY id ASC`. Esses eventos ficam permanentemente na fila, consumindo ciclos sem nunca gerar deliveries.

### Solução Implementada

**No worker (`WebhookDispatcherWorker.processNewEvents`):**

Antes de resolver subscriptions, o worker agora valida cada evento na ordem:

1. `business_unit_id` presente (não null/undefined)
2. `payload_json` é JSON válido
3. `payload_json` contém `eventId` (string) no topo

Caso qualquer validação falhe, o evento é marcado como:
```
status        = 'IGNORED'
processed_at  = now()
error_message = 'Ignored by WebhookDispatcher: <motivo>'
```

Motivos possíveis:
- `Ignored by WebhookDispatcher: missing business_unit_id`
- `Ignored by WebhookDispatcher: invalid payload_json`
- `Ignored by WebhookDispatcher: legacy payload without canonical envelope (missing eventId)`

O worker continua para o próximo evento sem gerar delivery.

### Script de Normalização

**Localização:** `backend/scripts/normalize-legacy-domain-events-for-webhooks.ts`

**Modo dry-run (padrão) — sem alterações:**
```bash
npx ts-node scripts/normalize-legacy-domain-events-for-webhooks.ts
```

Saída de exemplo:
```
── Analysis ────────────────────────────────────────────
 Total RECORDED (processed_at IS NULL): 312
 Will be IGNORED: 29
   ├─ Missing business_unit_id : 10
   ├─ Invalid payload_json     : 0
   └─ Legacy (no eventId)      : 19
 Valid (kept RECORDED)         : 283
```

**Modo apply — aplica as mudanças:**
```bash
npx ts-node scripts/normalize-legacy-domain-events-for-webhooks.ts --apply
```

**Garantias do script:**
- Não deleta eventos
- Não altera `payload_json` original
- Seguro para rodar em homologação e produção
- Idempotente (rodar duas vezes não afeta eventos já IGNORED)
- Trabalha em sub-lotes de 100 para evitar queries pesadas

### Quando Rodar

Executar **antes** de ativar `WEBHOOK_WORKER_ENABLED=true` em qualquer ambiente com histórico de eventos (dev, homologação, produção).

---

## 10. Checklist Operacional — Antes de Ativar o Worker

Execute os itens abaixo em ordem antes de definir `WEBHOOK_WORKER_ENABLED=true` em homologação ou produção:

```
[ ] 1. Gerar e configurar WEBHOOK_ENCRYPTION_KEY (64 hex chars) no .env / secret manager
[ ] 2. Aplicar migrations: npm run db:migrate
[ ] 3. Aplicar seed de permissões: npm run db:seed
[ ] 4. Rodar script em dry-run:
        npx ts-node scripts/normalize-legacy-domain-events-for-webhooks.ts
[ ] 5. Avaliar resultado — conferir totais por categoria
[ ] 6. Rodar script com --apply:
        npx ts-node scripts/normalize-legacy-domain-events-for-webhooks.ts --apply
[ ] 7. Criar subscription para o Middleware via API ou tela Webhooks de Eventos
[ ] 8. Testar com mock receiver (webhook.site ou local) usando domain_event criado manualmente
[ ] 9. Verificar delivery DELIVERED e attempt HTTP 202 na tela de Entregas
[ ] 10. Ativar worker: WEBHOOK_WORKER_ENABLED=true + reiniciar servidor
[ ] 11. Monitorar GET /v1/webhooks/health — confirmar worker_running=true
[ ] 12. Monitorar deliveries — garantir que não há DEAD_LETTER inesperado após 1h
```

---

## 11. Tela Frontend — Webhooks de Eventos

**Localização:** `Configurações > Webhooks de Eventos` no sidebar do sistema.

**Rota:** `/webhooks/eventos`

**Arquivos:**
- `frontend/src/pages/WebhooksEventos.tsx` — página principal
- `frontend/src/services/webhookService.ts` — service HTTP

**Permissão necessária:** `webhook_events.read`

### Abas

| Aba | Conteúdo |
|---|---|
| **Webhooks** | Lista de subscriptions com filtros (nome, tipo, ativo/inativo). CRUD completo: criar, editar, ativar/inativar, excluir. Botão "Ver entregas" que navega filtrando por subscription_id. |
| **Entregas** | Lista de deliveries com filtros (status, tipo, subscription ID, event ID, período). Ações inline: ver detalhe, reprocessar (FAILED/DEAD_LETTER), cancelar (PENDING/RETRY_SCHEDULED). |
| **Health** | Cards com contadores por status + status do worker (habilitado/em execução). |

### Formulário de Webhook

- Campos: nome, descrição, tipo de evento (com datalist dos tipos conhecidos), URL destino, método HTTP, headers adicionais (JSON), secret, timeout, max retries, ativo.
- Secret: obrigatório na criação. Na edição, deixar em branco mantém o atual.
- Secret nunca exibido — o campo exibe apenas `****` via `secret_masked`.
- JSON de headers e retry strategy validados antes de enviar.

### Detalhe de Entrega

- Dados principais da delivery (status, event ID, subscription, tentativas, erros).
- Payload JSON formatado em bloco colapsável com scroll.
- Attempts expandíveis: número, HTTP status, duração, request/response headers mascarados, response body truncado.
- Botões de retry/cancel no footer do drawer.

### Regras de Permissão

| Ação | Permissão |
|---|---|
| Ver tela, listar subscriptions e deliveries | `webhook_events.read` |
| Criar subscription | `webhook_events.create` |
| Editar, ativar/inativar, reprocessar, cancelar | `webhook_events.update` |
| Excluir subscription | `webhook_events.delete` |

---

## 12. Pendências Futuras (não implementadas neste lote)

- **`filter_json`**: armazenado na subscription, mas sem engine de aplicação. Futura evolução para filtrar eventos por campos do payload.
- **`status_filter`**: armazenado na subscription, mas não aplicado durante dispatch. Permitiria filtrar por status do ciclo/ativo, por exemplo.
- **Catálogo de event_types**: endpoint `/v1/webhooks/event-types` para listar tipos disponíveis dinamicamente no formulário.

---

## 13. Estrutura de Arquivos Criados (todos os lotes)

```
backend/src/
├── types/
│   └── webhook.types.ts
├── database/
│   ├── migrations/
│   │   ├── 20260616210000_create_webhook_subscriptions.ts
│   │   ├── 20260616220000_create_webhook_deliveries.ts
│   │   └── 20260616230000_create_webhook_delivery_attempts.ts
│   └── seeds/
│       └── 20260616000001_webhook_permissions_seed.ts
├── services/
│   ├── WebhookSecretCryptoService.ts
│   ├── WebhookSignatureService.ts
│   ├── WebhookRetryService.ts
│   ├── WebhookSubscriptionService.ts
│   ├── WebhookDeliveryService.ts
│   ├── WebhookHttpClientService.ts
│   └── WebhookDispatcherWorker.ts
├── api/
│   └── controllers/
│       └── WebhookController.ts
└── tests/
    ├── webhook-crypto.test.ts
    ├── webhook-signature.test.ts
    ├── webhook-retry.test.ts
    ├── webhook-delivery.test.ts
    └── webhook-dispatcher.test.ts

docs/architecture/
├── webhook-dispatcher-sdd.md
└── webhook-dispatcher-implementation.md

backend/scripts/
└── normalize-legacy-domain-events-for-webhooks.ts  ← script de normalização

frontend/src/
├── pages/
│   └── WebhooksEventos.tsx          ← tela principal
├── services/
│   └── webhookService.ts            ← service HTTP
├── App.tsx                          ← rota /webhooks/eventos adicionada
└── layouts/
    └── AuthenticatedLayout.tsx      ← item Webhooks de Eventos no sidebar
```
