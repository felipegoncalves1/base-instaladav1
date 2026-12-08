# Teste de fumaça (homologação, corte, depois de uma subida)

> Reescrito na **B15 parte 2** (ADR-043). Substitui o `smoke:homolog` do backend Node (desligado) pela ferramenta .NET
> `backend-dotnet/tools/Techub.BaseInstalada.Smoke` — só HTTP, sem acesso ao banco.

## O que confere

| Conferência | Ok quando |
|---|---|
| Health / Ambiente | `GET /api/health` = 200 com `status: "ok"`; o `environment` aparece no detalhe |
| Rota inexistente | 404 com o envelope de erro e os cabeçalhos `x-request-id` e `x-correlation-id` |
| CORS | o preflight a partir da origem do front (`--origin`) recebe `Access-Control-Allow-Origin` |
| POST aceito | um POST pequeno não recebe 413 |
| Login (com credencial) | `POST /api/auth/login` devolve o token |
| Sessão e dados sensíveis | `GET /api/auth/me` = 200 e sem campo de senha/hash/segredo |
| Contexto da sessão | com mais de uma empresa, escolhe a do `--empresa` (ou a primeira) por `PUT /api/auth/context` (bloco B04) |
| Listagens | Clientes, Projetos, Contratos, Ativos, Base Instalada, Integrações, Auditoria, Eventos de domínio e `/webhooks/health`: 200 = ok, **403 = pulada** (o usuário do teste não tem a permissão) |
| Encerrar a sessão | o logout da sessão aberta pelo login |

As conferências do Node "script de backup/retenção existe" saíram (agora são procedimentos e o `retencao.sql`).

## Uso

Na pasta `backend-dotnet` (a credencial **só por variável de ambiente**, nunca na linha de comando — `--password`/`--token` são recusados):

```powershell
$env:SMOKE_LOGIN = 'usuario.de.teste'
$env:SMOKE_PASSWORD = Read-Host 'Senha'            # ou $env:SMOKE_TOKEN = '<token de acesso>'
dotnet run --project tools/Techub.BaseInstalada.Smoke -- --url https://hml.exemplo.com --origin https://hml-front.exemplo.com
Remove-Item Env:SMOKE_PASSWORD
```

Sem credencial, roda só as conferências públicas. Opções: `--url` (padrão `SMOKE_BASE_URL` ou `http://localhost:3000`), `--origin` (padrão
`SMOKE_ORIGIN` ou `http://localhost:5173`), `--empresa <id>`, `--timeout <s>` (15), `--help`.

Saída: uma linha por conferência (`[OK]`, `[FALHOU]`, `[PULADO]`) e o resumo. Código de saída `0` tudo certo, `1` alguma falhou, `3` uso inválido.
Nenhuma senha ou token é escrito.

## Interpretando falhas

- **Health falhou / sem resposta:** a Api não está no ar, a porta ou o `--url` estão errados, ou o proxy não encaminha `/api`.
- **CORS falhou:** a origem do front não está em `CORS_ORIGINS` (em desenvolvimento, localhost é liberado).
- **Login 401:** credencial errada ou conta bloqueada; **429:** limite estrito das rotas de autenticação — espere a janela.
- **Contexto falhou:** o usuário não tem empresa disponível, ou o `--empresa` não está entre as dele.
- **Listagem com 5xx:** veja o log da Api pelo `x-request-id`.

## CI/CD

Guarde `SMOKE_LOGIN`/`SMOKE_PASSWORD` como segredos do pipeline e exporte-os como variáveis de ambiente do passo; use um usuário de teste com
permissão de consulta.
