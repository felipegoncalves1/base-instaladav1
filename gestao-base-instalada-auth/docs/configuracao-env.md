# Configuração do ambiente (backend .NET)

> Reescrito na **B15 parte 2** (ADR-043). O backend Node e o `backend/.env` foram desligados; a tabela completa das variáveis está em
> [`backend-dotnet/README.md`, "Configuração"](../backend-dotnet/README.md). Os nomes das variáveis são os mesmos de antes.

## De onde a configuração vem

O .NET lê, em ordem (a de baixo prevalece):

1. `appsettings.json` da Api/Worker — **sem segredo nenhum** (só logs e `Database:ApplyMigrationsOnStartup=false`);
2. **user-secrets** do projeto — **só em Development** (`UserSecretsId` `techub-base-instalada-api` e `techub-base-instalada-worker`); ficam no perfil
   do usuário (`%APPDATA%\Microsoft\UserSecrets\<id>\secrets.json`), fora do repositório;
3. **variáveis de ambiente** — prevalecem sobre os user-secrets; em homologação/produção são a fonte (ou o cofre de segredos do servidor);
4. argumentos de linha de comando.

A connection string do SQL Server (`ConnectionStrings__BaseInstalada`) continua na **variável de ambiente do usuário** do Windows (gravada pelo
comando de credenciais); o `npm run dev:all` a lê de lá. Os testes automatizados (`NODE_ENV=test`) **ignoram os user-secrets** de quem os roda.

## Desenvolvimento: primeira vez (vindo do `backend/.env`)

Rode **uma vez**, na raiz, **antes de apagar `backend/`**:

```bash
npm run config:migrar                 # copia o backend/.env para os user-secrets da Api e do Worker (só as chaves que cada um usa)
npm run config:migrar -- --dry-run    # só mostra o que seria gravado
npm run config:migrar -- --env <arquivo>   # a partir de uma cópia de segurança do .env
npm run config:conferir               # confere o que está definido (só nomes, nunca valores)
```

O script nunca mostra valores (só os nomes gravados, ignorados e ausentes), é idempotente e converte o `UPLOAD_DIR` relativo (que o Node resolvia a
partir de `backend/`) para `backend-dotnet/uploads`. As chaves do MySQL do Node (`DB_*`) e as `RETENTION_*`/`SMOKE_*` são ignoradas.

## Trocar ou incluir uma chave

```bash
dotnet user-secrets set JWT_EXPIRES_IN 15m --project backend-dotnet/src/Techub.BaseInstalada.Api
dotnet user-secrets set WEBHOOK_WORKER_ENABLED true --project backend-dotnet/src/Techub.BaseInstalada.Worker   # e também na Api (vai para o /webhooks/health)
dotnet user-secrets remove SMTP_HOST --project backend-dotnet/src/Techub.BaseInstalada.Api
```

`dotnet user-secrets list` mostra os **valores** — cuidado ao compartilhar a tela. As chaves de webhook (`WEBHOOK_*`) e `DOMAIN_EVENTS_STRICT_MODE`
valem para os dois projetos: grave nos dois.

## O que é conferido na subida

- `JWT_SECRET`, `JWT_EXPIRES_IN`, `REFRESH_TOKEN_SECRET`, `REFRESH_TOKEN_EXPIRES_IN` obrigatórias; os dois segredos com **pelo menos 32 bytes** (HS256).
  Sem elas, o `npm run dev:all` para com a mensagem "Configuração ausente ... npm run config:migrar".
- `RATE_LIMIT_*` e `AUTH_RATE_LIMIT_*`: inteiros positivos (inválido = a Api não sobe).
- `WEBHOOK_ALLOWED_TARGET_NETWORKS` com item inválido = a Api/Worker não sobe.
- Worker com `WEBHOOK_WORKER_ENABLED=true` e sem `WEBHOOK_ENCRYPTION_KEY`: o `dev:all` não sobe o Worker (as entregas iriam para DEAD_LETTER).

## Anexos

`UPLOAD_DIR` padrão em desenvolvimento: `backend-dotnet/uploads` (criada no primeiro anexo; ignorada no versionamento). Caminho relativo é resolvido a
partir de `backend-dotnet/`. Em homologação/produção, use um caminho absoluto com backup.

## Ambientes

`NODE_ENV` ou `APP_ENV`: `development`, `homologation` (ou `staging`), `production`, `test`. Em produção, configure `CORS_ORIGINS` explicitamente, gere
segredos aleatórios (nunca os de homologação) e trate erro de subida como incidente de configuração.
