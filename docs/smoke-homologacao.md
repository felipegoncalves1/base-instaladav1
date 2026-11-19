# Smoke Test de Homologação

## Visão Geral

O `smoke:homolog` é um script de validação operacional que verifica se o sistema está funcionando corretamente em ambiente de homologação ou produção. Ele faz chamadas HTTP reais à API em execução, verificando saúde, autenticação, endpoints principais e conformidade de segurança.

> **Pré-requisito**: a API precisa estar em execução (`npm --prefix backend run dev` ou `npm --prefix backend start`).

---

## O que é validado

| Categoria | Verificações |
|-----------|-------------|
| **Health** | `GET /api/health` retorna 200 com `status:ok` |
| | `GET /api/v1/health` retorna 200 com `status:ok` |
| **Autenticação** | Login com credenciais retorna `accessToken` |
| | Acesso sem token retorna 401 |
| | Token inválido retorna 401 |
| | Seleção de Business Unit ativa |
| **requestId** | Resposta de login contém `requestId` |
| **Endpoints** | `GET /api/auth/me` acessível com token |
| | `GET /api/v1/ativos` retorna 200 ou 403 |
| | `GET /api/v1/clientes` retorna 200 ou 403 |
| | `GET /api/v1/projetos` retorna 200 ou 403 |
| | `GET /api/v1/contratos` retorna 200 ou 403 |
| | `GET /api/v1/base-instalada` retorna 200 ou 403 |
| | `GET /api/v1/domain-events` retorna 200 ou 403 |
| **Mascaramento (LGPD)** | `password` não exposto em `/auth/me` |
| | `password_hash` não exposto em `/auth/me` |
| | `refresh_token` não exposto em `/auth/me` |

> Endpoints de acesso restrito (403 por falta de permissão) são tratados como **aprovados** — o sistema respondeu corretamente; a permissão é uma questão de configuração do usuário de teste.

---

## Uso

```bash
# Com API rodando em localhost:3000 (padrão)
npm --prefix backend run smoke:homolog -- \
  --user admin@empresa.com \
  --password MinhaSenh@123

# Especificando URL e BU
npm --prefix backend run smoke:homolog -- \
  --url http://homologacao.empresa.com:3000 \
  --user admin@empresa.com \
  --password MinhaSenh@123 \
  --bu-id 2

# Modo verbose (exibe detalhes das respostas)
npm --prefix backend run smoke:homolog -- \
  --user admin@empresa.com \
  --password MinhaSenh@123 \
  --verbose
```

### Parâmetros

| Parâmetro | Obrigatório | Default | Descrição |
|-----------|-------------|---------|-----------|
| `--url` | Não | `http://localhost:<APP_PORT>` | URL base da API |
| `--user` | Sim | — | Email do usuário de teste |
| `--password` | Sim | — | Senha do usuário de teste |
| `--bu-id` | Não | `1` | ID da Business Unit para seleção |
| `--verbose` | Não | falso | Exibe detalhes completos das respostas |

---

## Saída de exemplo

```
╔══════════════════════════════════════════════════════════════╗
║        SMOKE:HOMOLOG — Smoke Test Operacional                ║
╚══════════════════════════════════════════════════════════════╝

  URL:        http://localhost:3000
  Usuário:    admin@empresa.com
  BU ID:      1
  Modo:       padrão

  ── Health ──────────────────────────────────────────────────
  ✅  GET /api/health retorna 200
  ✅  Health retorna status:ok
  ✅  GET /api/v1/health retorna 200

  ── Autenticação ─────────────────────────────────────────────
  ✅  POST /api/auth/login retorna 200
  ✅  Login retorna accessToken
  ✅  Login: requestId presente
  ✅  Acesso sem token retorna 401
  ✅  Token inválido retorna 401
  ✅  POST active-business-unit (BU 1) retorna 200

  ── Endpoints principais ─────────────────────────────────────
  ✅  GET /api/auth/me retorna 200 ou 403
  ✅  GET /api/v1/ativos retorna 200 ou 403
  ✅  GET /api/v1/clientes retorna 200 ou 403
  ✅  GET /api/v1/projetos retorna 200 ou 403
  ✅  GET /api/v1/contratos retorna 200 ou 403
  ✅  GET /api/v1/base-instalada retorna 200 ou 403
  ✅  GET /api/v1/domain-events retorna 200 ou 403
  ✅  GET /api/audit-logs retorna 200 ou 403

  ── Mascaramento de dados (LGPD) ─────────────────────────────
  ✅  Password não exposto em /auth/me
  ✅  Password hash não exposto em /auth/me
  ✅  refresh_token não exposto em /auth/me

  ── Resultado ────────────────────────────────────────────────
  Aprovados: 20
  Falhas:    0

  ✅  Smoke test concluído sem falhas.
```

---

## Interpretando falhas

| Falha | Causa provável |
|-------|----------------|
| `GET /api/health retorna 200` falhou | API não está rodando na URL informada |
| `POST /api/auth/login retorna 200` falhou | Credenciais inválidas ou usuário inativo |
| `Acesso sem token retorna 401` falhou | Middleware de autenticação removido/desabilitado |
| `Password não exposto em /auth/me` falhou | Serializador/serializer expondo campos sensíveis |
| `requestId presente` falhou | Middleware `requestContextMiddleware` não está rodando |

---

## Integração com CI/CD

O script retorna **código de saída 0** em sucesso e **1** em falha, compatível com pipelines CI:

```yaml
# Exemplo GitHub Actions
- name: Smoke test homologação
  run: npm --prefix backend run smoke:homolog -- --user ${{ secrets.SMOKE_USER }} --password ${{ secrets.SMOKE_PASSWORD }}
```

---

## Segurança

- A senha **nunca é logada** — nem no output padrão nem em modo verbose
- O token de acesso é exibido apenas truncado em modo verbose (`abc123...xyz9`)
- O script não armazena credenciais em arquivo
- Em caso de falha de conexão, o script sai com código 1 (não expõe stack trace sensível)
