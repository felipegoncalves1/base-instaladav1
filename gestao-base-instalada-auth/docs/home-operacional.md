# Início Operacional — Gestão Base Instalada

## Diferença entre Início e Dashboard

| | Início | Dashboard |
|---|---|---|
| Pergunta | "O que eu posso fazer agora e o que precisa da minha atenção?" | "Como está a operação em números?" |
| Conteúdo | Ações rápidas, pendências, projetos, favoritos | KPIs, distribuições, alertas, gráficos |
| Personalização | Por usuário + BU ativa + permissões | Por BU ativa + filtros de data |
| Atualização | A cada acesso | Via botão atualizar ou filtros |

**Regra fundamental:** Início não duplica KPIs nem gráficos do Dashboard.

---

## Blocos da Home

### 1. Boas-vindas inteligente

Saudação contextual baseada no horário, com:
- Nome do usuário (primeiro nome)
- BU ativa + papel/perfil
- Escopo atual: GLOBAL_BU ou X projetos autorizados
- Chips compactos: perfil, BUs autorizadas, projetos, tipo de autenticação

### 2. Ações Rápidas

Grid de ações calculadas automaticamente conforme permissões do usuário na BU ativa.

| Ação | Permissão necessária | Rota |
|---|---|---|
| Dashboard | dashboard.can_read | /dashboard |
| Base Instalada | base_instalada.can_read | /base-instalada |
| Novo Ciclo | base_instalada.can_create | /base-instalada |
| Ativos | ativos.can_read | /ativos |
| Novo Ativo | ativos.can_create | /ativos?action=new |
| Clientes | clientes.can_read | /clientes |
| Novo Cliente | clientes.can_create | /clientes?action=new |
| Projetos | projetos.can_read | /projetos |
| Novo Projeto | projetos.can_create | /projetos?action=new |
| Contratos | contratos.can_read | /contratos |
| Novo Contrato | contratos.can_create | /contratos?action=new |
| Aprovar Usuários | aprovacao_usuarios.can_read | /settings/approvals |

**Ações sem permissão ficam ocultas** — não desabilitadas.

**`?action=new`:** As páginas Clientes, Ativos, Projetos e Contratos abrem o formulário de criação automaticamente quando navegadas com `?action=new`.

### 3. Pendências

Itens acionáveis calculados por permissão e escopo operacional:

| Pendência | Permissão | Filtro |
|---|---|---|
| Usuários aguardando aprovação | aprovacao_usuarios.can_read | users.status = PENDENTE |
| Ciclos em processo de devolução | base_instalada.can_read | status = EM_PROCESSO_DEVOLUCAO, situacao = ATIVO |
| Ciclos pendentes | base_instalada.can_read | status = PENDENTE, situacao = ATIVO |
| Ciclos em implantação | base_instalada.can_read | status = EM_IMPLANTACAO, situacao = ATIVO |
| Ciclos sem monitoramento | base_instalada.can_read | monitoramento = false, situacao = ATIVO |
| Ativos sem ciclo ativo | ativos.can_read + base_instalada.can_read | ativos sem ciclo situacao = ATIVO |
| Contratos próximos do vencimento | contratos.can_read | data_fim entre hoje e +60 dias |

- Todos respeitam BU ativa e PROJECT_RESTRICTED (projeto_id IN allowedProjectIds)
- Pendências com count = 0 não aparecem
- Clicar navega para a tela do módulo correspondente

### 4. Projetos Autorizados

**GLOBAL_BU:** Exibe os primeiros 10 projetos ativos da BU + mensagem informando acesso total.

**PROJECT_RESTRICTED:** Lista apenas os projetos autorizados via `user_project_access`. Clicar navega para a Base Instalada filtrada por projeto (`/base-instalada/projeto/:id`).

### 5. Meus Favoritos

Exibe favoritos do usuário que o usuário ainda tem permissão de leitura.

- Estado vazio: orienta a usar a estrela no topo das páginas
- Clicar navega para a rota
- Estrela ao lado permite remover (hover)

---

## Favoritos de Menu

### Componente `FavoritePageButton`

Adicionado no header das páginas prioritárias:
- Dashboard
- Base Instalada (Home)
- Ativos
- Clientes
- Projetos
- Contratos

**Comportamento:**
- Estrela vazia: não favoritado
- Estrela preenchida (âmbar): favoritado
- Clicar alterna via `POST /v1/favorites/toggle`
- Exibe spinner durante toggle
- Mostra mini-toast de confirmação
- Não renderiza se usuário não tem `can_read` no módulo

### Estrutura de dados: `user_favorites`

```sql
id, user_id, type ENUM('MENU','ACTION','FILTER'), key VARCHAR(100),
label VARCHAR(200), route VARCHAR(500), icon VARCHAR(100), module_name VARCHAR(100),
sort_order INT, is_active BOOLEAN, created_at, updated_at, deleted_at
```

Constraint: `ux_user_favorites_active` — único favorito ativo por `(user_id, type, key)`.

### Endpoints de favoritos

| Rota | Método | Proteção | Ação |
|---|---|---|---|
| /v1/favorites | GET | auth + activeBu | Lista favoritos permitidos |
| /v1/favorites/toggle | POST | auth + activeBu | Adiciona/remove favorito |
| /v1/favorites/:id | DELETE | auth + activeBu | Remove por ID |

**Regras de segurança:**
- Backend valida `module_name.can_read` antes de criar favorito
- Favoritos sem permissão são filtrados na listagem
- Usuário só pode remover próprios favoritos

---

## Endpoint da Home

```
GET /v1/home
```

Requer autenticação + BU ativa.

Retorna:
```json
{
  "welcome": { "userName", "activeBusinessUnit", "roleName", "authType", "businessUnitsCount", "accessMode", "authorizedProjectsCount" },
  "quickActions": [{ "key", "label", "route", "moduleName", "icon" }],
  "pending":     [{ "key", "label", "count", "description", "route", "severity" }],
  "authorizedProjects": { "mode", "message", "items" },
  "favorites":   [{ "id", "type", "key", "label", "route", "icon", "module_name" }]
}
```

---

## Regras de permissão

1. **Ação rápida** só aparece se permissão correspondente (`can_create` ou `can_read`) = true
2. **Pendência** só aparece se a permissão do módulo = true
3. **Projeto** só aparece se dentro do `user_project_access` (PROJECT_RESTRICTED) ou todos (GLOBAL_BU)
4. **Favorito** só aparece se `module_name.can_read` ainda é true (pode mudar se papel mudar)
5. **Nenhum item** deve aparecer sem permissão correspondente

---

## Fase 2 — Personalização de ações rápidas (pendente)

A tabela `user_favorites` tem `type ENUM('MENU', 'ACTION', 'FILTER')` preparada para Fase 2.

**Pendências documentadas:**
- [ ] Ações favoritas: `type = ACTION` — usuário pode marcar ações específicas como favoritas
- [ ] Filtros favoritos: `type = FILTER` — usuário pode salvar combinações de filtros
- [ ] "Personalizar Início" — drawer para reorganizar blocos e escolher ações
- [ ] Ação "Novo Ciclo" direto ao formulário (sem passar pela tela de seleção de projeto)
- [ ] Notificação in-app para pendências críticas

---

## Hooks e services frontend

| Arquivo | Descrição |
|---|---|
| `services/favoritesService.ts` | API calls para favorites (list, toggle, remove) |
| `hooks/useFavorites.ts` | Estado de favoritos com cache local e toggle otimista |
| `components/FavoritePageButton.tsx` | Estrela de favoritar no header das páginas |
