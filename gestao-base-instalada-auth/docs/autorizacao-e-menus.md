# Autorização e Menus — Gestão Base Instalada

## Regra de Autorização Efetiva

A autorização de qualquer operação é calculada combinando **todos** os fatores:

```
Autorização = usuário autenticado
            + BU ativa (x-business-unit-id header)
            + vínculo ativo user_business_units (user_id + business_unit_id)
            + papel/role daquele vínculo
            + permissões CRUD do papel (role_permissions)
            + escopo de projeto (PROJECT_RESTRICTED, quando aplicável)
```

**Nenhum fator isolado é suficiente.**

| Cenário | Resultado |
|---|---|
| Tem CRUD mas BU não autorizada | ❌ Negado (403) |
| BU autorizada mas sem CRUD | ❌ Negado (403) |
| Tem CRUD + BU mas projeto fora do escopo | ❌ Negado (403) |
| Tem CRUD + BU + projeto autorizado | ✅ Permitido |

---

## Papéis e Permissões CRUD

Os perfis padrão são:

| Papel | Escopo padrão | Operações padrão |
|---|---|---|
| Administrador | GLOBAL_BU | CRUD completo em todos os módulos admin e operacionais |
| Operador | GLOBAL_BU | Create/Read/Update nos módulos operacionais; sem Delete |
| Visualizador | GLOBAL_BU | Read only em tudo |

Administrador também recebe `aprovacao_usuarios` com `can_read=true` e `can_update=true`.

> ⚠️ Permissões podem ser personalizadas por papel via Configurações → Papéis e Permissões.

---

## Mapeamento: Menu → Permissão mínima

| Item de menu | Permissão mínima para aparecer |
|---|---|
| Dashboard | `dashboard.can_read` |
| Base Instalada | `base_instalada.can_read` |
| Ativos | `ativos.can_read` |
| Projetos | `projetos.can_read` |
| Contratos | `contratos.can_read` |
| Clientes | `clientes.can_read` |
| Cadastros (grupo) | qualquer filho visível |
| → Fabricantes | `fabricantes.can_read` |
| → Tecnologias | `tecnologias.can_read` |
| → Tipos de Ativo | `tipos_ativo.can_read` |
| → Modelos de Ativo | `modelos_ativo.can_read` |
| Integrações | `integracoes.can_read` |
| Configurações (grupo) | qualquer filho visível |
| → Usuários | `usuarios.can_read` |
| → Papéis e Permissões | `papeis_permissoes.can_read` |
| → Autenticação AD | `configuracoes_ldap.can_read` |
| → Business Units | `business_units.can_read` |
| → E-mail/SMTP | `smtp.can_read` |
| → Auditoria | `auditoria.can_read` |
| → Segurança/Sessão | `seguranca.can_read` |
| → Aprovação de Usuários | `aprovacao_usuarios.can_read` |

> Grupos (Cadastros, Configurações) só aparecem se ao menos um filho for visível.  
> Menus sem permissão ficam **ocultos** — nunca desabilitados.

---

## Mapeamento: Botões → Permissão CRUD

| Botão | Permissão necessária |
|---|---|
| Novo / Criar | `módulo.can_create` |
| Editar | `módulo.can_update` |
| Inativar / Cancelar / Excluir | `módulo.can_delete` |
| Encerrar Ciclo | `base_instalada.can_update` |
| Aprovar usuário | `aprovacao_usuarios.can_update` |
| Rejeitar usuário | `aprovacao_usuarios.can_update` |

---

## Permissão: `aprovacao_usuarios`

Módulo criado para controlar acesso à gestão de usuários pendentes.

| Flag | Significado |
|---|---|
| `can_read` | Pode listar e ver usuários PENDENTE na tela de Aprovação |
| `can_update` | Pode aprovar ou rejeitar usuários PENDENTE |
| `can_create` | Reservado para uso futuro |
| `can_delete` | Reservado para uso futuro |

**Fluxos de aprovação:**

1. **Link por email (público):** Recebe email com link criptografado → clica → aprova/rejeita sem login. Token tem validade de 48h e uso único.
2. **Admin in-app (autenticado):** Usuário com `aprovacao_usuarios.can_read` acessa Configurações → Aprovação de Usuários → vê lista PENDENTE. Com `can_update`, pode aprovar/rejeitar diretamente.

**Endpoints:**

| Rota | Proteção | Ação |
|---|---|---|
| GET /approval/validate/:token | Pública | Valida token de email |
| POST /approval/approve/:token | Pública | Aprova via token de email |
| POST /approval/reject/:token | Pública | Rejeita via token de email |
| GET /v1/admin/approval/pending | `aprovacao_usuarios.read` | Lista usuários PENDENTE |
| POST /v1/admin/approval/:id/approve | `aprovacao_usuarios.update` | Aprova in-app |
| POST /v1/admin/approval/:id/reject | `aprovacao_usuarios.update` | Rejeita in-app |

---

## Frontend vs Backend

| | Frontend | Backend |
|---|---|---|
| Menus condicionais | ✅ Ocultados | Não aplicável |
| Botões condicionais | ✅ Ocultados | Não aplicável |
| Listagem filtrada | ✅ Filtra por BU | ✅ Filtra por BU |
| Create/Update/Delete | ✅ Oculta botão | ✅ Rejeita 403 |
| Cross-BU | ✅ Não exibe | ✅ Valida BU em cada query |
| PROJECT_RESTRICTED | ✅ Filtra lookup | ✅ Valida allowedProjectIds |

> **O frontend é conveniência. O backend é a barreira real de segurança.**

---

## Configuração de Usuário por BU e Projeto

### BU e Papel
- Gerenciado via `user_business_units (user_id, business_unit_id, role_id)`
- Interface: Configurações → Usuários → Gerenciar → Mapear BU

### Escopo por Projeto
- Gerenciado via `user_project_access (user_id, business_unit_id, projeto_id, access_type)`
- `access_type = 'PROJECT_RESTRICTED'` ativa escopo restrito
- `ativo = true` + `deleted_at IS NULL` para vínculo ativo
- ⚠️ **Pendência:** Interface visual para configurar projetos específicos por usuário não implementada. Hoje só é possível via seed/SQL diretamente.

### Como definir PROJECT_RESTRICTED
```sql
INSERT INTO user_project_access (user_id, business_unit_id, projeto_id, access_type, ativo)
VALUES (USER_ID, BU_ID, PROJETO_ID, 'PROJECT_RESTRICTED', true);
```

Enquanto o usuário não tiver nenhum registro em `user_project_access`, recebe GLOBAL_BU (todos os projetos da BU).

---

## Recalcular Permissões

Após alterar permissões de um papel, o usuário precisa:
1. Relogar (novo token com permissões atualizadas)
2. OU: chamar `/auth/me` com BU ativa (o contexto é recalculado a cada request autenticado)

O endpoint `/auth/me` sempre busca as permissões atuais da BU ativa.

---

---

## Configuração de Acesso via Tela Gerenciar Conta (Lote 3B-B)

A tela **Configurações → Usuários → Gerenciar** agora permite configurar o acesso completo do usuário sem precisar de SQL/seed.

### Como configurar usuário por BU

1. Acesse **Configurações → Usuários**
2. Clique em **Gerenciar** no usuário desejado
3. O drawer "Gerenciar Conta" abre (portal-based, overlay full-screen)
4. Na seção **Acesso por Business Unit**, cada BU aparece como um card editável

### Como configurar papel por BU

- Em cada card de BU: selecione o papel no dropdown **Papel Funcional**
- Os papéis disponíveis são listados pelo endpoint `GET /roles`
- Ao trocar o papel, o resumo CRUD atualiza automaticamente

### Como configurar GLOBAL_BU

- No card da BU, selecione o radio **Todos os projetos da BU**
- O usuário verá todos os projetos ativos daquela BU
- Nenhum projeto específico precisa ser selecionado

### Como configurar PROJECT_RESTRICTED

- No card da BU, selecione o radio **Projetos específicos**
- Use o campo de busca para localizar projetos daquela BU
- Pressione Enter ou clique no botão de busca para listar resultados
- Clique no projeto para adicioná-lo à lista autorizada
- Use o X para remover um projeto autorizado
- **Pelo menos 1 projeto deve ser selecionado** antes de salvar
- Somente projetos da mesma BU aparecem na busca (sem cross-BU)

### Diferença entre CRUD do papel e escopo de dados

| Conceito | Origem | Quem configura |
|---|---|---|
| CRUD (Criar/Ler/Editar/Excluir) | Papel/perfil | Papéis e Permissões |
| Escopo de dados (BU/Projetos) | user_business_units + user_project_access | Gerenciar Conta |

> O CRUD define **quais operações** o usuário pode fazer.  
> O escopo define **sobre quais dados** ele opera.  
> Os dois devem estar corretos para que a ação seja permitida.

### Resumo CRUD informativo

No drawer, cada card de BU tem a seção **Permissões herdadas do papel**, colapsável.

- Exibe uma tabela C/R/U/D por módulo
- Derivado do papel selecionado naquela BU
- Não é editável nessa tela — apenas leitura
- Ao trocar o papel, o resumo é recarregado automaticamente

### Como funciona GLOBAL_BU

- Armazenado em `user_project_access` com `access_type = 'GLOBAL_BU'` e `projeto_id = NULL`
- `OperationalScopeService` detecta a entrada → `isGlobalBuAccess = true` → todos os projetos da BU
- Se não houver nenhuma entrada em `user_project_access` para (user, BU), o fallback também é `GLOBAL_BU` (compatibilidade)

### Como funciona PROJECT_RESTRICTED

- Armazenado em `user_project_access` com `access_type = 'PROJECT_RESTRICTED'` e `projeto_id = <id>` (uma linha por projeto)
- `OperationalScopeService` detecta entradas → `isGlobalBuAccess = false` → `allowedProjectIds = [...]`
- Qualquer operação que envolve um projeto não listado em `allowedProjectIds` retorna 403
- Cross-BU é prevenido pelo backend na validação dos projetos

### Comportamento após alteração de acesso em usuário logado

- Alterações nos acessos **não invalidam** a sessão imediatamente
- As mudanças refletem:
  1. No **próximo login** do usuário (novo JWT + permissões recalculadas)
  2. Ao recarregar o contexto via `POST /auth/active-business-unit` (força recálculo da `OperationalScope`)
  3. Via `GET /auth/me` — sempre busca permissões atuais da BU ativa
- Para invalidar imediatamente: altere o status do usuário para BLOQUEADO/INATIVO (revoga refresh tokens)
- O admin deve informar ao usuário para relogar após alterações significativas de acesso

### Como configurar acesso de usuário AD/LDAP

- Dados de perfil (nome, email, login, cargo, departamento) são **gerenciados pelo Active Directory**
- O drawer mostra aviso: "Usuários AD podem ter somente vínculos de acesso alterados nesta tela"
- É permitido alterar:
  - Status de acesso (ATIVO/BLOQUEADO/INATIVO)
  - Vínculos de BU
  - Papel por BU
  - Escopo de projetos por BU
- NÃO é permitido alterar senha, login ou outros dados de autenticação AD

### Como validar visualmente menus por permissão

1. Faça login com o usuário alvo
2. Os menus visíveis devem corresponder ao `can_read` de cada módulo no papel daquela BU
3. Para validar: acesse **Configurações → Papéis e Permissões** → selecione o papel → veja a matriz CRUD
4. Módulos sem `can_read = true` não aparecem no menu lateral
5. Grupos (Cadastros, Configurações) só aparecem se ao menos um filho for visível

---

## Endpoints de gestão de acesso (Lote 3B-B)

| Rota | Proteção | Ação |
|---|---|---|
| GET /v1/admin/users/:userId/access | `usuarios.read` | Retorna acesso completo do usuário |
| PUT /v1/admin/users/:userId/access | `usuarios.update` | Substitui toda a configuração de acesso |
| GET /v1/admin/projects-by-bu/:buId | `usuarios.read` | Lista projetos ativos de uma BU (busca admin) |

### GET /v1/admin/users/:userId/access — Resposta

```json
{
  "user": { "id": 1, "name": "...", "email": "...", "login": "...", "status": "ATIVO", "auth_type": "local" },
  "businessUnits": [
    {
      "businessUnitId": 1,
      "businessUnitName": "Techub Unidade Matriz",
      "roleId": 2,
      "roleName": "Operador",
      "accessMode": "GLOBAL_BU",
      "projectIds": [],
      "projects": [],
      "permissionsSummary": [ { "module_name": "ativos", "can_create": true, "can_read": true, "can_update": true, "can_delete": false } ]
    }
  ],
  "availableRoles": [{ "id": 1, "name": "Administrador" }],
  "availableBusinessUnits": [{ "id": 1, "name": "Techub Unidade Matriz", "code": "TH_MATRIZ" }]
}
```

### PUT /v1/admin/users/:userId/access — Entrada

```json
{
  "businessUnits": [
    { "businessUnitId": 1, "roleId": 2, "accessMode": "GLOBAL_BU", "projectIds": [] },
    { "businessUnitId": 2, "roleId": 3, "accessMode": "PROJECT_RESTRICTED", "projectIds": [10, 11] }
  ]
}
```

**Validações:**
- BU deve existir (`deleted_at IS NULL`)
- Role deve existir (`deleted_at IS NULL`)
- PROJECT_RESTRICTED requer `projectIds.length >= 1`
- Cada projeto deve pertencer à BU informada (sem cross-BU)
- Sem BUs duplicadas no payload

**Efeito:**
- BUs no payload: upserta `user_business_units`, substitui `user_project_access`
- BUs no estado atual mas ausentes do payload: soft-delete de `user_business_units` e `user_project_access`
- NÃO retorna o usuário para PENDENTE (é endpoint administrativo direto)
- Toda alteração é auditada em `audit_logs`

---

---

## Favoritos de Menu (Lote 3E)

### Regras de permissão para favoritos

- Um favorito só pode ser **criado** se o usuário tiver `can_read = true` para o `module_name` correspondente na BU ativa
- Um favorito **não aparece** na listagem se o usuário perdeu a permissão de leitura (papel alterado, BU removida)
- **Favoritos não burlam permissão** — são conveniência de navegação, não bypass de segurança
- O backend valida permissão ao criar e ao listar
- `module_name = null` em um favorito significa que não há restrição de módulo (favorito sem módulo específico)

### Ações rápidas são calculadas por CRUD

- Aparecem apenas se `can_create` ou `can_read` for `true` para o módulo
- Ações sem permissão ficam **ocultas** — não desabilitadas
- O cálculo ocorre no backend em `HomeService` usando as permissões da BU ativa
- O frontend confia no payload retornado pelo `GET /v1/home`

---

## Pendências Futuras

- [ ] Notificação ao usuário quando aprovado/rejeitado in-app
- [ ] Invalidação automática de sessão após alteração de acesso por admin
