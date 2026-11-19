# Aprovação de Usuários e E-mail — Gestão Base Instalada

## Dois fluxos coexistentes

### A) Aprovação administrativa autenticada

- Acesso: menu Configurações → Aprovação de Usuários
- Permissão necessária: `aprovacao_usuarios.read` (ver) e `aprovacao_usuarios.update` (aprovar/rejeitar)
- Endpoints: `GET /v1/admin/approval/pending`, `POST /v1/admin/approval/:id/approve`, `POST /v1/admin/approval/:id/reject`
- Não exige token por e-mail — usa JWT do admin logado

### B) Aprovação pública por token/e-mail

- Acesso: link enviado por e-mail após cadastro
- Não exige login — o token é a autorização
- Endpoints: `GET /approval/validate/:token`, `POST /approval/approve/:token`, `POST /approval/reject/:token`
- Token expira em 48 horas e é de uso único

---

## Fluxo de cadastro completo

```
1. Usuário acessa /register e preenche dados
2. POST /auth/register → cria usuário com status PENDENTE
3. Cria approval_request com status PENDENTE
4. Gera approval_token (UUID, expira em 48h)
5. Tenta enviar e-mail para APPROVAL_EMAIL (system_configs)
   ├── Se SMTP configurado e APPROVAL_EMAIL definido: envia e-mail com link
   └── Se não: loga auditoria (não falha o cadastro)
6. Retorna mensagem: "Cadastro solicitado com sucesso."
7. No fluxo admin: acessa Configurações → Aprovação de Usuários
   └── Aprova ou rejeita diretamente
8. No fluxo por e-mail: clica no link → GET /approve/:token → tela de aprovação
   └── Aprovar → usuário ATIVO | Rejeitar → usuário INATIVO
```

---

## Configuração necessária

### SMTP (envio de e-mails)

**Via UI:** Configurações → E-mail/SMTP

| Campo | Descrição | Exemplo |
|---|---|---|
| Servidor SMTP | Host do servidor | `smtp.gmail.com` |
| Porta SMTP | Porta do servidor | `587` (TLS) ou `465` (SSL) |
| Usuário SMTP | Login do servidor | `user@empresa.com` |
| Senha SMTP | Senha do servidor | `****` |
| E-mail remetente | From: do e-mail | `no-reply@empresa.com` |
| Nome remetente | Nome exibido no From | `Gestão Base Instalada` |

### E-mail do aprovador

**Via banco (system_configs):**
```sql
INSERT INTO system_configs (config_key, config_value)
VALUES ('APPROVAL_EMAIL', 'admin@empresa.com')
ON DUPLICATE KEY UPDATE config_value = 'admin@empresa.com';
```

**Comportamento se não configurado:**
- O cadastro é criado normalmente com status PENDENTE
- Um log de auditoria registra `email_aprovacao_nao_enviado`
- Admin deve aprovar manualmente via Configurações → Aprovação de Usuários

### FRONTEND_URL

**Via variável de ambiente no backend:**
```env
FRONTEND_URL=https://app.empresa.com
```

**Padrão:** `http://localhost:5173`

O link de aprovação é construído como: `${FRONTEND_URL}/approve/${token}`

---

## Tokens de aprovação

| Propriedade | Valor |
|---|---|
| Geração | `crypto.randomUUID()` — UUID v4 aleatório |
| Validade | 48 horas |
| Uso | Único — marcado como `used_at` após uso |
| Armazenamento | Tabela `approval_tokens` |

**Token expirado:** retorna erro "Este link de aprovação expirou."
**Token já usado:** retorna erro "Este link de aprovação já foi utilizado."
**Token inválido:** retorna erro "Link de aprovação inválido."

---

## Troubleshooting

### E-mail não chega

1. Verificar se SMTP está configurado: Configurações → E-mail/SMTP → clicar "Testar"
2. Verificar se `APPROVAL_EMAIL` está configurado em `system_configs`
3. Verificar `email_logs` table: `SELECT * FROM email_logs ORDER BY sent_at DESC LIMIT 10`
4. Verificar se o servidor SMTP aceita conexões (firewall, autenticação)

### Teste de SMTP com Gmail

```
Servidor: smtp.gmail.com
Porta: 587
Usuário: seu@gmail.com
Senha: senha de app (não a senha normal — gere em Conta Google → Segurança → Senhas de app)
```

### Ambiente de desenvolvimento

Adicionar ao `.env`:
```env
EXPOSE_APPROVAL_TOKEN=true
FRONTEND_URL=http://localhost:5173
```

Com `EXPOSE_APPROVAL_TOKEN=true`, o token é retornado na resposta de `/auth/register` para facilitar testes sem SMTP configurado.

---

## Auditoria registrada

| Evento | Ação registrada |
|---|---|
| Cadastro solicitado | `recuperacao_senha_solicitada` |
| E-mail de aprovação enviado | `email_aprovacao_enviado` |
| E-mail de aprovação falhou | `email_aprovacao_falhou` |
| APPROVAL_EMAIL não configurado | `email_aprovacao_nao_enviado` |
| Aprovação administrativa | `aprovacao_usuario_admin` |
| Rejeição administrativa | `rejeicao_usuario_admin` |

---

## Tabelas envolvidas

| Tabela | Uso |
|---|---|
| `users` | Status: PENDENTE → ATIVO (aprovado) ou INATIVO (rejeitado) |
| `approval_requests` | Status: PENDENTE → APROVADO ou REJEITADO |
| `approval_tokens` | Token UUID, expires_at, used_at |
| `email_logs` | Registro de tentativas de envio (SUCCESS/FAILED) |
| `system_configs` | SMTP_HOST, SMTP_PORT, SMTP_USER, SMTP_PASSWORD, SMTP_FROM_EMAIL, SMTP_FROM_NAME, APPROVAL_EMAIL |
