# Configuracao de Ambiente

## Validacao no startup

O backend valida o ambiente ao iniciar usando `backend/src/config/env.ts`. Falhas de configuracao geram `EnvValidationError` e impedem o boot incompleto da aplicacao.

## Variaveis obrigatorias

Obrigatorias em qualquer ambiente:

- `DB_HOST`
- `DB_PORT`
- `DB_USER`
- `DB_NAME`
- `JWT_SECRET`
- `JWT_EXPIRES_IN`
- `REFRESH_TOKEN_SECRET`
- `REFRESH_TOKEN_EXPIRES_IN`

## Ambientes suportados

O runtime aceita `NODE_ENV` ou o legado `APP_ENV`.

Valores mapeados:

- `development`
- `homologation`
- `production`
- `test`

## Regras especificas de producao

Em `production`:

- `JWT_SECRET` deve ter no minimo 32 caracteres.
- `REFRESH_TOKEN_SECRET` deve ter no minimo 32 caracteres.
- segredos default como `default_*`, `changeme` e placeholders equivalentes sao rejeitados.
- `CORS_ORIGINS` deve ter pelo menos uma origin valida.

## Variaveis operacionais deste lote

### HTTP

- `CORS_ORIGINS`
- `MAX_JSON_PAYLOAD_MB`
- `RATE_LIMIT_ENABLED`
- `RATE_LIMIT_MAX`
- `RATE_LIMIT_WINDOW_MS`

### Exposicao controlada

- `EXPOSE_PASSWORD_RESET_TOKEN`
- `EXPOSE_APPROVAL_TOKEN`
- `DOMAIN_EVENTS_STRICT_MODE`

### Webhook

- `WEBHOOK_ENCRYPTION_KEY`
- `WEBHOOK_WORKER_ENABLED`
- `WEBHOOK_WORKER_INTERVAL_MS`
- `WEBHOOK_WORKER_BATCH_SIZE`

Se o worker de webhook estiver habilitado, `WEBHOOK_ENCRYPTION_KEY` passa a ser obrigatoria e precisa estar em formato hex de 64 caracteres ou base64 de 44 caracteres.

### LDAP

Se qualquer sinal de LDAP estiver preenchido, o backend exige:

- `LDAP_URL`
- `LDAP_BASE_DN`
- `LDAP_AUTH_USERNAME` ou `LDAP_BIND_DN`
- `LDAP_AUTH_PASSWORD` ou `LDAP_BIND_PASSWORD`

## Valores padrao relevantes

- `APP_PORT=3000`
- `MAX_JSON_PAYLOAD_MB=5`
- `RATE_LIMIT_ENABLED=true`
- `RATE_LIMIT_MAX=300`
- `RATE_LIMIT_WINDOW_MS=60000`
- `FRONTEND_URL=http://localhost:5173`

## Variaveis de Retencao (P4)

Configuracao da politica de retencao de dados tecnicos e de auditoria. Todas opcionais — defaults seguros aplicados automaticamente.

```env
# Habilita exclusao de dados via retention:apply (padrao: false)
RETENTION_ENABLED=false

# Periodo de retencao por tabela (em dias)
RETENTION_AUDIT_LOGS_DAYS=365
RETENTION_DOMAIN_EVENTS_DAYS=365
RETENTION_INTEGRATION_LOGS_DAYS=180
RETENTION_WEBHOOK_DELIVERIES_DAYS=30
RETENTION_WEBHOOK_ATTEMPTS_DAYS=30

# Tamanho dos lotes de exclusao (padrao: 1000)
RETENTION_BATCH_SIZE=1000
```

- `RETENTION_ENABLED=false` (padrao): bloqueia completamente o `retention:apply`, mesmo com confirmacao
- Para habilitar: defina `RETENTION_ENABLED=true` — mas somente em ambientes onde a retencao foi aprovada
- Os scripts de dry-run (`retention:dry-run`) funcionam independente de `RETENTION_ENABLED`

Variaveis de `RETENTION_*_DAYS` aceitam qualquer inteiro positivo. Se ausentes ou invalidas, o default e aplicado.

Consulte [retencao-dados.md](retencao-dados.md) para documentacao completa da politica de retencao.

## Variaveis de Smoke Test (P4)

Utilizadas pelo script `smoke:homolog` para validar a API em ambientes de homologacao e producao.

```env
# URL base da API (padrao: http://localhost:3000)
SMOKE_BASE_URL=http://localhost:3000

# Credenciais para autenticacao (opcional — apenas checks publicos se ausentes)
SMOKE_ADMIN_LOGIN=admin@empresa.com
SMOKE_ADMIN_PASSWORD=senha-do-admin

# Token pre-gerado para bypassar o login (opcional)
SMOKE_AUTH_TOKEN=

# Business Unit ID para selecionar apos o login (padrao: 1)
SMOKE_BU_ID=1

# Timeout em ms para cada requisicao (padrao: 10000)
SMOKE_TIMEOUT_MS=10000
```

- Se `SMOKE_AUTH_TOKEN` estiver preenchido, o login e bypasado e o token e usado diretamente
- Se nem credenciais nem token estiverem configurados, apenas checks publicos (health, CORS, etc.) sao executados
- `SMOKE_*` nao sao necessarias no `.env` de producao — usar apenas em pipelines CI/CD e homologacao

## Recomendacao de operacao

- Ajuste `CORS_ORIGINS` explicitamente por ambiente.
- Gere segredos aleatorios para JWT e refresh token.
- Nao reutilize segredos de homologacao em producao.
- Trate erro de startup como incidente de configuracao, nao como degradacao toleravel.
- `RETENTION_ENABLED` deve permanecer `false` por padrao — habilitar apenas com aprovacao formal.
