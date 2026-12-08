# Homologação Funcional por Perfil de Usuário

> **Nota (B15 parte 2, 07/12/2026 — ADR-043):** os perfis abaixo vinham do seed de homologação do Knex (backend Node, desligado). No .NET os perfis e contas vêm da carga do banco e da tela de usuários ([seeds.md](seeds.md)); a matriz de permissões continua válida como referência. Equivalências Node → .NET: [backend-dotnet/docs/mapa-node-dotnet.md](../backend-dotnet/docs/mapa-node-dotnet.md).

## Perfis testados

| Perfil | Papel (role) | Escopo | Seed |
|---|---|---|---|
| Administrador | Administrador | GLOBAL_BU | admin / hlg_admin |
| Operador | Operador | GLOBAL_BU | hlg_operador |
| Visualizador | Visualizador | GLOBAL_BU | hlg_viewer |
| Multi-BU | Administrador | 2 BUs | hlg_multibu |
| PROJECT_RESTRICTED | Operador | PROJECT_RESTRICTED | hlg_restricted |

---

## Massa de dados necessária

Execute o seed seguro de homologação:

```bash
node_modules/.bin/knex --knexfile knexfile.ts seed:run --specific 01_homologacao_seed.ts
```

Dados criados (idempotente):
- BU "HLG Principal" (code: HLG_MAIN)
- BU "HLG Secundária" (code: HLG_SEC) — para testes multi-BU
- Usuários: hlg_admin, hlg_operador, hlg_viewer, hlg_multibu, hlg_restricted
- 3 Projetos: PJ-HLG-001, PJ-HLG-002, PJ-HLG-RESTRITO
- 2 Clientes, 3 Contratos, 5 Ativos
- 3 Ciclos: 1 ATIVO, 1 ENCERRADO, 1 EM_IMPLANTACAO

---

## Roteiro por Perfil

### Perfil 1 — Administrador

**Login:** hlg_admin / Hlg@Admin123

| # | Ação | Módulo | Esperado | Status |
|---|---|---|---|---|
| 1 | Fazer login | Auth | Sessão iniciada, BU ativa | [ ] |
| 2 | Ver sidebar completa | UI | Todos os menus visíveis | [ ] |
| 3 | Criar Fabricante | Cadastros | Cria com sucesso | [ ] |
| 4 | Editar Fabricante | Cadastros | Edita com sucesso | [ ] |
| 5 | Criar Ativo | Ativos | Cria com sucesso | [ ] |
| 6 | Editar Ativo | Ativos | Edita com sucesso | [ ] |
| 7 | Criar Projeto | Projetos | Cria com sucesso | [ ] |
| 8 | Criar Contrato | Contratos | Cria vinculado ao projeto | [ ] |
| 9 | Criar Cliente + vínculos | Clientes | Cria + vincula projeto e contrato | [ ] |
| 10 | Criar Ciclo | Base Instalada | Cria ciclo PENDENTE | [ ] |
| 11 | Editar Ciclo → EM_IMPLANTACAO | Base Instalada | Transição aceita | [ ] |
| 12 | Editar Ciclo → ATIVO | Base Instalada | Transição aceita | [ ] |
| 13 | Ver Timeline | Base Instalada | Mostra períodos e eventos | [ ] |
| 14 | Encerrar Ciclo | Base Instalada | Ciclo encerrado com DEVOLVIDO | [ ] |
| 15 | Ver Dashboard | Dashboard | KPIs, distribuições e alertas | [ ] |
| 16 | Criar 2º ciclo (mesmo ativo) | Base Instalada | Permite após encerramento | [ ] |
| 17 | Tentar ciclo com ativo outra BU | Base Instalada | Erro 400 | [ ] |

---

### Perfil 2 — Operador

**Login:** hlg_operador / Hlg@Oper123

| # | Ação | Módulo | Esperado | Status |
|---|---|---|---|---|
| 1 | Fazer login | Auth | Sessão iniciada | [ ] |
| 2 | Ver sidebar | UI | Menus operacionais visíveis | [ ] |
| 3 | Criar Ativo | Ativos | Cria com sucesso (can_create=true) | [ ] |
| 4 | Editar Ativo | Ativos | Edita com sucesso (can_update=true) | [ ] |
| 5 | Tentar inativar Ativo | Ativos | Botão ausente / 403 na API | [ ] |
| 6 | Criar Projeto | Projetos | Cria com sucesso | [ ] |
| 7 | Editar Projeto | Projetos | Edita com sucesso | [ ] |
| 8 | Tentar cancelar Projeto | Projetos | Botão ausente / 403 na API | [ ] |
| 9 | Criar Ciclo | Base Instalada | Cria com sucesso | [ ] |
| 10 | Editar Ciclo | Base Instalada | Edita com sucesso | [ ] |
| 11 | Tentar cancelar Ciclo | Base Instalada | Botão ausente / 403 na API | [ ] |
| 12 | Fazer chamada DELETE direta | API | Resposta 403 | [ ] |

---

### Perfil 3 — Visualizador

**Login:** hlg_viewer / Hlg@View123

| # | Ação | Módulo | Esperado | Status |
|---|---|---|---|---|
| 1 | Fazer login | Auth | Sessão iniciada | [ ] |
| 2 | Ver listagem de Ativos | Ativos | Lista carrega normalmente | [ ] |
| 3 | Ver detalhe de Ciclo | Base Instalada | Timeline visível | [ ] |
| 4 | Ver Dashboard | Dashboard | KPIs carregam | [ ] |
| 5 | Botão "Novo Ativo" | Ativos | **Ausente** | [ ] |
| 6 | Botão "Editar" | Ativos | **Ausente** | [ ] |
| 7 | Botão "Novo Ciclo" | Base Instalada | **Ausente** | [ ] |
| 8 | Botão "Encerrar" ciclo | Base Instalada | **Ausente** | [ ] |
| 9 | POST /v1/ativos (direto) | API | **403** | [ ] |
| 10 | PUT /v1/ativos/:id (direto) | API | **403** | [ ] |
| 11 | DELETE /v1/ativos/:id (direto) | API | **403** | [ ] |
| 12 | POST /v1/base-instalada (direto) | API | **403** | [ ] |

---

### Perfil 4 — Multi-BU

**Login:** hlg_multibu / Hlg@Multi123

| # | Ação | Módulo | Esperado | Status |
|---|---|---|---|---|
| 1 | Login | Auth | Tela de seleção de BU aparece | [ ] |
| 2 | Selecionar BU Principal | Auth | Dados da BU Principal carregam | [ ] |
| 3 | Ver Ativos | Ativos | Apenas ativos da BU Principal | [ ] |
| 4 | Ver Dashboard | Dashboard | Dados da BU Principal | [ ] |
| 5 | Trocar para BU Secundária | Seletor | Dados mudam para BU Secundária | [ ] |
| 6 | Ver Ativos (BU Secundária) | Ativos | Apenas ativos da BU Secundária | [ ] |
| 7 | Filtros limpos após troca | Base Instalada | Filtros de Cliente/Projeto zerados | [ ] |
| 8 | API retorna somente BU ativa | API | 0 itens da BU anterior | [ ] |

---

### Perfil 5 — PROJECT_RESTRICTED

**Login:** hlg_restricted / Hlg@Rest123

| # | Ação | Módulo | Esperado | Status |
|---|---|---|---|---|
| 1 | Login | Auth | Sessão com escopo restrito | [ ] |
| 2 | Ver Projetos | Projetos | Apenas PJ-HLG-001 (autorizado) | [ ] |
| 3 | Acesso GET /v1/projetos | API | Retorna apenas projeto autorizado | [ ] |
| 4 | GET /v1/projetos/:id (não autorizado) | API | 403 ou 404 | [ ] |
| 5 | Ver Base Instalada | Base Instalada | Apenas ciclos do projeto autorizado | [ ] |
| 6 | Dashboard | Dashboard | KPIs filtrados pelo escopo | [ ] |
| 7 | Lookup de projetos | Lookups | Apenas projetos autorizados | [ ] |
| 8 | Criar Ciclo (projeto autorizado) | Base Instalada | Permite | [ ] |
| 9 | Criar Ciclo (projeto não autorizado) | Base Instalada | 403 | [ ] |

---

## Severidade de Bugs

| Severidade | Descrição |
|---|---|
| **P0** | Bloqueador — impede homologação. Ex: 403 indevido, dados vazando entre BUs |
| **P1** | Crítico — funcionalidade core quebrada. Ex: botão presente quando não deveria |
| **P2** | Importante — comportamento inesperado, mas tem contorno |
| **P3** | Cosmético — visual, texto, formato |

---

## Checklist Final

- [ ] Administrador: todos os CRUDs funcionando
- [ ] Operador: leitura + create/update; delete bloqueado via API
- [ ] Visualizador: apenas leitura; POST/PUT/DELETE retornam 403
- [ ] Multi-BU: troca de BU limpa contexto; sem vazamento
- [ ] PROJECT_RESTRICTED: apenas projetos autorizados; 403 nos demais
- [ ] Dashboard: KPIs corretos por BU e escopo
- [ ] Overflow cards/tabelas: nenhum valor vaza do container
- [ ] Modais via Portal: overlay full-screen em qualquer página
- [ ] Timeline: vigência de status com início/fim corretos
