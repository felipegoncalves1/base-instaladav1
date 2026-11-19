# Auditoria, Eventos e Logs

## Diferenca entre trilhas

- `audit_logs`: quem fez o que.
- `domain_events`: o que aconteceu no negocio.
- `integration_logs`: como a chamada tecnica executou.

## Rastreabilidade adicionada neste lote

### Audit logs

`AuditService` agora grava:

- `request_id`
- `correlation_id`
- `old_values` mascarado
- `new_values` mascarado

### Domain events

`DomainEventService` agora:

- reutiliza `requestId` e `correlationId` do contexto da requisicao
- mascara `payload_json`
- mascara `metadata_json`
- herda `userId`, `businessUnitId`, `ip` e `userAgent` quando disponiveis

### Integration logs

`IntegracaoEscopoService` agora:

- grava `request_id` em `integration_logs`
- sanitiza `request_summary`
- sanitiza `response_summary`
- persiste `raw_payload_json` e `result_json` ja mascarados em `integration_imports`

## Uso em suporte

1. Pegue `requestId` ou `correlationId` na resposta da API ou na tela.
2. Cruze esse identificador com auditoria, evento de dominio e log tecnico.
3. Nunca solicite ao usuario token, cookie ou payload cru para investigacao se o rastreamento ja for suficiente.
