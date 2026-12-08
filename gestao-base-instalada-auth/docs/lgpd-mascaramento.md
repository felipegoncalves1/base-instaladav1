# LGPD Operacional e Mascaramento

## Objetivo

O sistema agora mascara dados sensiveis antes de persistir logs tecnicos, auditoria, eventos de dominio e telas de suporte. A regra e centralizada para reduzir divergencia entre backend e frontend.

## Utilitarios centrais

- Backend: `backend-dotnet/src/Shared/Techub.Core.Application/Security/SensitiveDataMasker.cs` (porta fiel do utilitário do Node)
- Frontend: `frontend/src/utils/security.ts`

## Campos e padroes protegidos

Os utilitarios mascaram chaves como:

- `authorization`
- `token`
- `access_token`
- `refresh_token`
- `password`
- `senha`
- `secret`
- `client_secret`
- `api_key`
- `x-api-key`
- `cookie`
- `cookies`
- `set-cookie`
- `credential`
- `credentials`
- `jwt`
- `private_key`
- `password_hash`
- `token_hash`
- segredos operacionais de LDAP, SMTP e webhook

Tambem existe mascaramento parcial para:

- e-mail
- CPF
- CNPJ
- telefone

Strings com padroes inline como `authorization=...`, `token=...` e `Bearer ...` tambem sao sanitizadas.

## Onde o mascaramento passa a valer

### Persistencia

- `audit_logs.old_values`
- `audit_logs.new_values`
- `audit_logs.request_id`
- `audit_logs.correlation_id`
- `domain_events.payload_json`
- `domain_events.metadata_json`
- `integration_imports.raw_payload_json`
- `integration_imports.result_json` — exceto `sourceSystem`, `externalId` e `externalItemId`,
  que ficam sem máscara (já estão sem máscara nas colunas `source_system`, `external_id` e
  `external_item_id`; mascarados, ids de 10 a 14 dígitos viravam "********90" e o reenvio
  idempotente devolvia o resultado estragado ao cliente da integração)
- `integration_logs.request_summary`
- `integration_logs.response_summary`

### APIs e telas

- detalhe de Eventos de Dominio
- detalhe tecnico de Integracoes de Escopo
- trilha de auditoria em Settings
- payloads tecnicos em Webhooks/Eventos

## Regra pratica

- O backend mascara primeiro.
- O frontend mascara novamente antes de exibir JSON tecnico.
- Se um payload historico nao tiver sido sanitizado na origem, a tela ainda tenta protege-lo na renderizacao.

## Observacoes operacionais

- `requestId` e `correlationId` nao sao segredos; eles devem aparecer para suporte.
- Mensagens de erro podem ser exibidas ao usuario, mas tokens e credenciais nao.
- Novos pontos de log devem reutilizar `sanitizePayload`, `sanitizeForLog` ou `sanitizeDisplayData`.
