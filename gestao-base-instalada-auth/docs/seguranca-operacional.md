# Segurança operacional (backend .NET)

> Reescrito na **B15 parte 2** (ADR-043): as proteções que ficavam no `app.ts`/`httpSecurity.ts` do backend Node (desligado) estão no .NET com o
> mesmo comportamento, salvo o anotado.

## Onde está

| Proteção | .NET |
|---|---|
| `x-request-id` / `x-correlation-id` (gera ou reaproveita; voltam nos cabeçalhos e no `metadata` do envelope) | `Shared/Techub.Core.Api/Http/RequestContextMiddleware.cs` |
| Cabeçalhos defensivos e exigência de `application/json` em POST/PUT/PATCH (multipart só nas rotas de upload) | `Shared/Techub.Core.Api/Http/HttpSecurityMiddleware.cs` |
| Limite de requisições (geral em `/api/v1`, menos o health; estrito nas rotas públicas de autenticação) | `Shared/Techub.Core.Api/Http/RateLimiting.cs` (`RATE_LIMIT_*`, `AUTH_RATE_LIMIT_*`) |
| IP real atrás de proxy | `Shared/Techub.Core.Api/Http/TrustProxy.cs` (`TRUST_PROXY`) |
| Erro sem detalhe técnico para o cliente | `Shared/Techub.Core.Api/Errors/ApiExceptionHandler.cs` (500 `INTERNAL_ERROR`) |
| CORS por ambiente e limite do corpo | `src/Techub.BaseInstalada.Api/Hosting/ApiHostingExtensions.cs` (`CORS_ORIGINS`, `MAX_JSON_PAYLOAD_MB`) |
| Destino dos webhooks (SSRF) | `src/Techub.BaseInstalada.Application/Webhooks/WebhookTargetGuard.cs` (`WEBHOOK_ALLOW_PRIVATE_TARGETS`, `WEBHOOK_ALLOWED_TARGET_NETWORKS`) |

## Cabeçalhos aplicados

`X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, `X-DNS-Prefetch-Control: off`,
`Permissions-Policy: camera=(), geolocation=(), microphone=()`, `Cross-Origin-Resource-Policy: same-origin`, `Cross-Origin-Opener-Policy: same-origin`,
`Content-Security-Policy: default-src 'none'; frame-ancestors 'none'; base-uri 'none'`.

## CORS

Em produção e homologação, as origens vêm de `CORS_ORIGINS`; em desenvolvimento e teste, `localhost`/`127.0.0.1` são aceitos. **Diferença:** origem
não aceita não recebe os cabeçalhos CORS (o navegador bloqueia), em vez do 403 `CORS_ORIGIN_DENIED` do Node.

## Erros

Envelope `{ success: false, error: { code, message, details }, message, metadata: { requestId, correlationId } }`. Códigos: `INVALID_JSON`,
`PAYLOAD_TOO_LARGE` (413), `UNSUPPORTED_MEDIA_TYPE`, `RATE_LIMIT_EXCEEDED` (429, com `Retry-After`), `ROUTE_NOT_FOUND` (404 "Rota não encontrada."),
`INTERNAL_ERROR`. O cliente nunca recebe stack trace; o log do servidor leva o `requestId`/`correlationId`.

## Health

`GET /api/health` e `GET /api/v1/health` → `{ status: "ok", environment }`, fora do limite de requisições. A conferência completa de um ambiente no ar
é o teste de fumaça ([smoke-homologacao.md](smoke-homologacao.md)).

## Segredos

- Nenhum segredo em `appsettings.json` nem no repositório. Desenvolvimento: user-secrets; homologação/produção: variáveis de ambiente ou cofre
  ([configuracao-env.md](configuracao-env.md)).
- O .NET não imprime o "resumo de subida" do Node; `npm run config:conferir` mostra **só os nomes** das chaves definidas.
- Os scripts de migração da configuração, de carga (`DataLoad`) e de fumaça (`Smoke`) nunca escrevem valores; conexões e senhas só por variável de
  ambiente.
- As senhas de SMTP e da conta de consulta do AD gravadas pela tela ficam em texto puro em `system_configs` (ADR-023): proteja o acesso ao banco e
  aos backups ([backup-restore.md](backup-restore.md)).
