# Seguranca Operacional

## Objetivo

Este lote endurece a superficie HTTP da aplicacao, padroniza erros operacionais e melhora a rastreabilidade de suporte sem expor segredos ou stack traces em producao.

## Backend HTTP

As protecoes ficam centralizadas em `backend/src/app.ts` e `backend/src/api/middlewares/httpSecurity.ts`.

- `requestContextMiddleware` gera ou reaproveita `x-request-id` e `x-correlation-id`.
- `securityHeadersMiddleware` aplica headers defensivos em todas as respostas.
- `createCorsMiddleware` valida origin por ambiente.
- `express.json({ limit })` aplica limite global de payload.
- `contentTypeGuard` exige `application/json` em `POST`, `PUT` e `PATCH`, com excecao das rotas multipart explicitamente permitidas.
- `rateLimitMiddleware` protege rotas `/api/v1/*`, exceto `/api/v1/health`.

## Headers aplicados

- `X-Content-Type-Options: nosniff`
- `X-Frame-Options: DENY`
- `Referrer-Policy: no-referrer`
- `X-DNS-Prefetch-Control: off`
- `Permissions-Policy: camera=(), geolocation=(), microphone=()`
- `Cross-Origin-Resource-Policy: same-origin`
- `Cross-Origin-Opener-Policy: same-origin`
- `Content-Security-Policy: default-src 'none'; frame-ancestors 'none'; base-uri 'none'`

## CORS por ambiente

- Em producao e homologacao, as origins validas devem vir de `CORS_ORIGINS`.
- Em ambiente de desenvolvimento e teste, `localhost` e `127.0.0.1` continuam aceitos para nao travar a rotina local.
- Origins negadas retornam `403` com codigo `CORS_ORIGIN_DENIED`.

## Limites operacionais

- Limite global de JSON: `MAX_JSON_PAYLOAD_MB` (padrao `5`).
- Rate limit global: `RATE_LIMIT_ENABLED`, `RATE_LIMIT_MAX` e `RATE_LIMIT_WINDOW_MS`.
- Quando o limite de payload e excedido, a API responde `413` com codigo `PAYLOAD_TOO_LARGE`.
- Quando o rate limit e excedido, a API responde `429` com codigo `RATE_LIMIT_EXCEEDED` e header `Retry-After`.

## Formato padrao de erro

Todas as respostas de erro padronizadas retornam:

```json
{
  "success": false,
  "error": {
    "code": "UNSUPPORTED_MEDIA_TYPE",
    "message": "Content-Type invalido. Utilize application/json nesta operacao.",
    "details": []
  },
  "message": "Content-Type invalido. Utilize application/json nesta operacao.",
  "metadata": {
    "requestId": "req_...",
    "correlationId": "corr_..."
  }
}
```

Codigos mais relevantes deste lote:

- `INVALID_JSON`
- `PAYLOAD_TOO_LARGE`
- `UNSUPPORTED_MEDIA_TYPE`
- `RATE_LIMIT_EXCEEDED`
- `CORS_ORIGIN_DENIED`
- `ROUTE_NOT_FOUND`
- `INTERNAL_ERROR`

## Erros internos

- O cliente nao recebe stack trace.
- Erros de banco e infraestrutura sao sanitizados antes de sair na resposta.
- O log tecnico continua no servidor com `requestId` e `correlationId`.
- Em `development` e `test`, o log pode incluir stack para diagnostico local.

## Health checks

As rotas de health ficam em:

- `GET /api/health`
- `GET /api/v1/health`

Elas retornam `metadata.requestId` e `metadata.correlationId`, mas ficam fora do rate limit.

## Startup summary (P4)

Ao iniciar, o backend exibe um resumo de configuracao no console sem expor segredos:

```
╔══════════════════════════════════════════════════════╗
║   Gestão de Base Instalada — Backend                 ║
╠══════════════════════════════════════════════════════╣
║  Porta:        3000                                  ║
║  Ambiente:     homologation                          ║
║  DB Host:      10.10.10.166:3306/base_instalada_auth ║
║  SMTP:         smtp.empresa.com                      ║
║  LDAP/AD:      ldap://ad.empresa.com                 ║
║  Webhook Wkr:  habilitado                            ║
║  Rate Limit:   300 req/min                           ║
║  Retenção:     desabilitada                          ║
╚══════════════════════════════════════════════════════╝
```

O que e exibido: porta, ambiente, host do DB (sem senha), host SMTP (sem senha), URL LDAP (sem credenciais), status do worker, rate limit, status da retencao.

O que **nunca** e exibido: `JWT_SECRET`, senha do DB, `SMTP_PASSWORD`, `LDAP_BIND_PASSWORD`, `WEBHOOK_ENCRYPTION_KEY`, tokens ou API keys de qualquer natureza.

## Seguranca de backup e restore (P4)

Os scripts `db:backup` e `db:restore` garantem que a senha do banco nao e exposta:

- A senha nao e passada como argumento CLI (nao aparece em `ps aux` ou logs de processo)
- E injetada como variavel de ambiente `MYSQL_PWD` no processo filho de `mysqldump`/`mysql`
- O diretorio `backups/` e os arquivos `*.sql`, `*.dump`, `*.backup` estao no `.gitignore`
- A restauracao requer confirmacao explicita `--confirm CONFIRMAR_RESTORE` antes de qualquer alteracao no banco

Consulte [backup-restore.md](backup-restore.md) para documentacao completa.
