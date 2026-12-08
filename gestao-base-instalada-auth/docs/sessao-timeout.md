# Sessão e Timeout por Inatividade — Gestão Base Instalada

## Dois mecanismos distintos de expiração

| Mecanismo | Controle | Configuração | Comportamento |
|---|---|---|---|
| **JWT expiration** | Backend | `JWT_EXPIRATION_MINUTES` | Access token expira após X minutos, renovado pelo refresh |
| **Inactivity timeout** | Frontend | `SESSION_INACTIVITY_MINUTES` | Logout automático após X minutos sem interação no app |

**Estes são independentes.** Um usuário pode ter um JWT válido mas ser deslogado por inatividade, e vice-versa.

---

## Quando começa a contar o timeout de inatividade

O contador inicia no momento em que o usuário faz login ou quando a última interação foi registrada.

O frontend rastreia o timestamp da última interação válida do usuário dentro da aplicação.

---

## O que conta como atividade (interação dentro do app)

Eventos registrados pelo `useSessionTimeout` hook:

| Evento | Descrição |
|---|---|
| `click` | Qualquer clique dentro da janela da aplicação |
| `keydown` | Qualquer tecla pressionada dentro da aplicação |
| `pointerdown` | Touch/mouse pointerdown (captura mobile e desktop) |
| `scroll` | Rolagem dentro da aplicação |

**Nota:** Atualizações de timestamp são throttled a **1 segundo** para evitar overhead.

---

## O que NÃO conta como atividade

| Situação | Motivo |
|---|---|
| Usuário mexendo em outra aba do navegador | Não gera eventos na aba da aplicação |
| Usuário usando Excel, Teams, outros programas | Sistema operacional — sem eventos na app |
| Polling automático em background | Requisições automáticas não são geradas por eventos do usuário |
| Refresh automático de token | Não aciona os listeners de atividade |
| Mouse parado sobre a janela sem clicar | Não capturado (não usamos `mousemove`) |

---

## Como o timer funciona

```
Login → lastActivity = agora

A cada 30 segundos (check interval):
  elapsed = agora - lastActivity
  if elapsed >= SESSION_INACTIVITY_MINUTES * 60:
    → chamar onExpire()

Qualquer evento (click/keydown/pointerdown/scroll):
  → lastActivity = agora (throttled a 1s)
```

**Check interval = 30 segundos** — o timeout pode ocorrer até 30 segundos depois do limite estrito.

---

## Comportamento ao expirar

1. Frontend detecta expiração (timer de 30s)
2. `setSessionExpiredMessage('Sua sessão expirou por inatividade...')` — armazenado em `sessionStorage`
3. `logout()` é chamado — tenta revogar o refresh token no backend
4. Estado local limpo (token, usuário, BU, permissões)
5. Redirecionamento para `/login`
6. Na tela de login, `getAndClearSessionExpiredMessage()` lê e exibe a mensagem
7. Mensagem é removida do `sessionStorage` após leitura

**Se a revogação falhar** (backend offline, rede falhando): o estado local é limpo de qualquer forma e o usuário é redirecionado ao login.

---

## Como configurar SESSION_INACTIVITY_MINUTES

**Via UI:** Configurações → Segurança/Sessão → "Tempo de inatividade (minutos)"

**Via banco:** `UPDATE system_configs SET config_value = '60' WHERE config_key = 'SESSION_INACTIVITY_MINUTES';`

**Limites aceitos:** 5 a 480 minutos.

**Fallback:** Se não configurado, o padrão é **30 minutos**.

**Quando a mudança é aplicada:** O frontend carrega o valor via `/auth/me` a cada login ou reload. Usuários já logados usam o valor que foi carregado no login. Um relogin é necessário para aplicar um novo valor imediatamente.

---

## Onde o valor é carregado no frontend

1. `GET /auth/me` retorna `sessionInactivityMinutes` (incluído no payload pela atualização do Lote 3B)
2. `AuthContext` armazena em estado (`sessionInactivityMinutes`)
3. `AuthenticatedLayout` passa para `useSessionTimeout(sessionInactivityMinutes, onExpire, !!user)`

---

## Como validar manualmente

```
1. Acesse Configurações → Segurança/Sessão
2. Configure SESSION_INACTIVITY_MINUTES = 1 (1 minuto)
3. Salve
4. Saia e faça login novamente (para carregar o novo valor)
5. Fique sem clicar/digitar na aplicação por 70-90 segundos
6. Deve ser redirecionado ao login com a mensagem de expiração
7. Faça login
8. Interaja normalmente (cliques, navegação)
9. Confirme que não é deslogado

Para testar inatividade real vs outra aba:
- Abra outra aba no navegador
- Use a outra aba por 2+ minutos
- Volte para a aplicação → deve estar expirado
- Na aplicação, use normalmente por 2 minutos → não deve expirar
```

---

## Pendências futuras

- [ ] Aviso de sessão prestes a expirar (1-2 minutos antes): modal com "Continuar sessão / Sair agora"
- [ ] Configuração de aviso antecipado via `SESSION_INACTIVITY_WARNING_MINUTES`
- [ ] Sincronização entre abas (BroadcastChannel API) para logout coordenado
- [ ] Registro de auditoria no backend para timeout por inatividade (atualmente frontend-only)

---

## Arquivos relevantes

| Arquivo | Função |
|---|---|
| `frontend/src/hooks/useSessionTimeout.ts` | Hook principal do timer de inatividade |
| `frontend/src/context/AuthContext.tsx` | Armazena `sessionInactivityMinutes` do backend |
| `frontend/src/layouts/AuthenticatedLayout.tsx` | Integra o hook de timeout |
| `frontend/src/pages/Login.tsx` | Exibe mensagem de sessão expirada |
| `backend-dotnet/src/Techub.BaseInstalada.Api/Controllers/SettingsController.cs` + `Application/Configuracoes/SecuritySettingsService.cs` | CRUD de SESSION_INACTIVITY_MINUTES |
| `backend-dotnet/src/Techub.BaseInstalada.Api/Controllers/AuthController.cs` (`me`) | Inclui `sessionInactivityMinutes` na resposta |
