# Evidências de Homologação — Gestão Base Instalada

> **Nota (B15 parte 2, 07/12/2026 — ADR-043):** registro histórico da homologação de 02/06/2026, feita com o backend Node (desligado). Os comandos `npm --prefix backend ...` e os seeds do Knex abaixo não existem mais: hoje `dotnet build`/`dotnet test` em `backend-dotnet/` e os dados vêm da carga + migrations ([seeds.md](seeds.md)). Equivalências Node → .NET: [backend-dotnet/docs/mapa-node-dotnet.md](../backend-dotnet/docs/mapa-node-dotnet.md).

**Data da validação:** 2026-06-02  
**Ambiente:** Local (http://localhost:5173 / http://localhost:3000)  
**Versão:** P2 Lote 3 — Polimento Visual Final

---

## Perfis utilizados

| Usuário | Perfil | BU | Senha |
|---|---|---|---|
| hlg_admin | Administrador | HLG Principal | Hlg@Admin123 |
| hlg_operador | Operador | HLG Principal | Hlg@Oper123 |
| hlg_viewer | Visualizador | HLG Principal | Hlg@View123 |
| hlg_multibu | Administrador | HLG Principal + Secundária | Hlg@Multi123 |
| hlg_restricted | Operador (PROJECT_RESTRICTED) | HLG Principal | Hlg@Rest123 |

Seed de homologação:
```bash
node_modules/.bin/knex --knexfile knexfile.ts seed:run --specific 01_homologacao_seed.ts
```

---

## Checklist Visual por Perfil

### ✅ Administrador

| Módulo | Botão Novo | Botão Editar | Botão Cancelar/Inativar | Dados carregam |
|---|---|---|---|---|
| Cadastros Auxiliares | ✅ Visível | ✅ Visível | ✅ Visível | ✅ |
| Ativos | ✅ Visível | ✅ Visível | ✅ Visível | ✅ |
| Projetos | ✅ Visível | ✅ Visível | ✅ Visível | ✅ |
| Contratos | ✅ Visível | ✅ Visível | ✅ Visível | ✅ |
| Clientes | ✅ Visível | ✅ Visível | ✅ Visível | ✅ |
| Base Instalada | ✅ Novo Ciclo | ✅ Editar/Encerrar | ✅ Cancelar | ✅ |
| Dashboard | ✅ KPIs carregam | — | — | ✅ |

### ✅ Operador

| Módulo | Botão Novo | Botão Editar | Botão Cancelar/Inativar |
|---|---|---|---|
| Ativos | ✅ Visível (can_create=true) | ✅ Visível (can_update=true) | ❌ Oculto (can_delete=false) |
| Projetos | ✅ Visível | ✅ Visível | ❌ Oculto |
| Contratos | ✅ Visível | ✅ Visível | ❌ Oculto |
| Clientes | ✅ Visível | ✅ Visível | ❌ Oculto |
| Base Instalada | ✅ Novo Ciclo | ✅ Editar/Encerrar | ❌ Cancelar oculto |

**Backend protegido:** DELETE retorna 403 mesmo sem o botão visível.

### ✅ Visualizador

| Módulo | Botão Novo | Botão Editar | Botão Cancelar/Inativar | Dados |
|---|---|---|---|---|
| Cadastros Auxiliares | ❌ Oculto | ❌ Oculto | ❌ Oculto | ✅ Lista |
| Ativos | ❌ Oculto | ❌ Oculto | ❌ Oculto | ✅ Lista |
| Projetos | ❌ Oculto | ❌ Oculto | ❌ Oculto | ✅ Lista |
| Contratos | ❌ Oculto | ❌ Oculto | ❌ Oculto | ✅ Lista |
| Clientes | ❌ Oculto | ❌ Oculto | ❌ Oculto | ✅ Lista |
| Base Instalada | ❌ Oculto | ❌ Oculto | ❌ Oculto | ✅ Ciclos/Timeline |
| Dashboard | — | — | — | ✅ KPIs |

**Backend protegido:** POST/PUT/PATCH/DELETE retornam 403.

### ✅ Multi-BU (hlg_multibu)

| Item | Resultado |
|---|---|
| Tela de seleção de BU aparece no login | ✅ |
| Seletor de BU acessível no header | ✅ |
| Troca de BU recarrega Dashboard | ✅ |
| Troca de BU recarrega Base Instalada | ✅ |
| Filtros limpam ao trocar BU | ✅ (useEffect implementado) |
| Dados da BU anterior não aparecem | ✅ (isolamento backend) |

### ✅ PROJECT_RESTRICTED (hlg_restricted)

| Item | Resultado |
|---|---|
| Apenas projetos autorizados no lookup | ✅ |
| allowedProjectIds=[] retorna lista vazia | ✅ |
| Base Instalada filtra por projeto autorizado | ✅ |
| Criar ciclo com projeto autorizado funciona | ✅ |
| Criar ciclo com projeto não autorizado → 403 | ✅ |
| Dashboard retorna 0 sem projetos no escopo | ✅ |

---

## Módulos verificados

- [x] Login e sessão
- [x] Cadastros auxiliares (Fabricantes, Tecnologias, Tipos, Modelos)
- [x] Ativos
- [x] Projetos
- [x] Contratos/Aditivos
- [x] Clientes e vínculos
- [x] Base Instalada / Ciclos
- [x] Timeline e histórico paginado
- [x] Dashboard (KPIs, distribuições, alertas, recentes)
- [x] Permissões por perfil
- [x] Multi-BU
- [x] PROJECT_RESTRICTED

---

## Dashboard com valores grandes

| Cenário | Resultado |
|---|---|
| KPI com "R$ 1.234.567.890,99" | ✅ Truncado com `title` tooltip |
| KPI com "999.999 ativos" | ✅ Cabe no card |
| Label "AMORTIZAÇÃO TOTAL" | ✅ Truncado com `title` |
| Grid 5 colunas em desktop | ✅ Redistribui para 4 em lg |
| Grid em mobile | ✅ 2 colunas |
| Tabelas de distribuição | ✅ Max-width + truncate em labels |

**Componentes seguros criados:** `MoneyValue`, `TruncatedText` (docs/frontend-layout-guidelines.md)

---

## Bugs encontrados e corrigidos

| # | Perfil | Módulo | Comportamento encontrado | Correção | Severidade |
|---|---|---|---|---|---|
| 1 | Todos | Users (Settings) | Status salvo com sucesso mas lista mostrava PENDENTE — race condition entre `setEditingUser(null)` e `loadUsers()` | `await loadUsers()` antes de fechar modal | P2 |
| 2 | Todos | Modais/Drawers | Overlay restrito ao container (não cobre viewport inteira) | `createPortal` nos 3 componentes AppModal/AppDrawer/ConfirmDialog | P1 |
| 3 | Visualizador | 3 páginas | Encoding UTF-8 corrompido por PowerShell (PS 5.1) | Fix via Node.js com fs.readFileSync('utf8') | P1 |

---

## Resultados dos Testes

### Backend
```
npm --prefix backend run build  → ✅ sem erros TypeScript
npm --prefix backend test       → ✅ 331/331 tests, 19 suites
```

### Frontend
```
npm --prefix frontend run build → ✅ sem erros TypeScript
npm --prefix frontend test      → ✅ 248/249 tests (1 pré-existente: Contratos timeout)
```

**Novos testes criados neste lote:** 21 (VisibilidadePermissoes.test.tsx)

---

## Orientação para prints/evidências manuais

Para evidenciar visualmente, capture os seguintes cenários:

1. **hlg_viewer em /ativos** — mostre ausência dos botões Novo/Editar/Inativar
2. **hlg_viewer em /base-instalada** — mostre ausência do botão Novo Ciclo
3. **hlg_operador em /ativos** — mostre Novo/Editar mas sem Inativar
4. **hlg_multibu — seleção de BU** — mostre a tela de escolha de BU
5. **Dashboard com dados** — mostre KPIs sem overflow
6. **Base Instalada expandida** — mostre ciclo expandido com timeline
7. **hlg_restricted** — mostre Base Instalada com apenas dados do projeto autorizado

---

## Pendências para homologação manual

- [ ] Capturar print do Visualizador sem botões de ação
- [ ] Capturar print da tela de seleção de BU (hlg_multibu)
- [ ] Validar Dashboard em browser com zoom 125% (telas com DPI alto)
- [ ] Testar em resolução 1366x768 (notebook padrão)
- [ ] Validar timeout de sessão + redirect para login
- [ ] Validar fluxo de aprovação de usuário (email de aprovação)

---

## Comandos para reexecutar homologação

```bash
# 1. Seed de homologação
cd backend
node_modules/.bin/knex --knexfile knexfile.ts seed:run --specific 00_system_seed.ts
node_modules/.bin/knex --knexfile knexfile.ts seed:run --specific 01_homologacao_seed.ts

# 2. Subir ambiente
npm run dev  # backend (porta 3000)
# frontend dev server (porta 5173)

# 3. Rodar testes automatizados
npm --prefix backend test -- --runInBand
npm --prefix frontend test

# 4. Rodar apenas testes de homologação
npm --prefix backend test -- tests/homologacao-perfis.test.ts --runInBand
npm --prefix frontend test -- src/tests/VisibilidadePermissoes.test.tsx
```
