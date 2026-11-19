# Base Instalada por Projeto — Gestão Base Instalada

## Diferença: Base Instalada Geral vs Base Instalada por Projeto

| | Base Instalada Geral | Base Instalada por Projeto |
|---|---|---|
| Rota | `/base-instalada` | `/base-instalada/projeto/:id` |
| Contexto | Todos os projetos da BU | Projeto específico (fixo) |
| Filtro de projeto | Visível e editável | **Oculto e bloqueado** |
| Cabeçalho | Genérico | Dedicado ao projeto |
| KPIs | Não exibe | Exibe métricas do projeto |
| Estado vazio | Nenhum resultado | Orientativo com CTA |
| Novo Ciclo | Projeto selecionável | Projeto pré-preenchido e bloqueado |

---

## Projeto como Contexto Fixo

Quando o usuário acessa `/base-instalada/projeto/:id`:

1. O projeto é determinado pelo `:id` da URL
2. O filtro de projeto **não é exibido** na tela
3. Todos os dados (lista, KPIs) são filtrados por `projeto_id`
4. O usuário não pode trocar o projeto nessa tela
5. Para mudar de projeto, deve usar: "Voltar para Projetos" ou navegar pelo menu

---

## Filtros disponíveis na tela por projeto

| Filtro | Disponível | Nota |
|---|---|---|
| Busca textual | ✅ | Via botão Pesquisar / Enter |
| Status do ciclo | ✅ | PENDENTE, EM_IMPLANTACAO, etc. |
| Situação | ✅ | ATIVO / ENCERRADO |
| Cliente | ✅ | Filtrado por clientes do projeto |
| Contrato | ✅ | Filtrado por contratos do projeto |
| Data início de/até | ✅ | |
| **Projeto** | ❌ | **Bloqueado — projeto é o contexto** |

---

## Indicadores do Projeto

Os KPI cards exibidos no topo:

| Card | Fonte | Clicável |
|---|---|---|
| Total de Ativos | COUNT DISTINCT ativo_id em ciclos do projeto | — |
| Ciclos Ativos | COUNT ciclos com status = ATIVO | — |
| **Pendentes** | COUNT ciclos com status = PENDENTE | **Sim — aplica filtro PENDENTE** |
| Em Implantação | COUNT ciclos com status = EM_IMPLANTACAO | — |
| Em Devolução | COUNT ciclos com status = EM_PROCESSO_DEVOLUCAO | — |
| Devolvidos | COUNT ciclos com status = DEVOLVIDO | — |
| Clientes | COUNT via cliente_projetos.projeto_id | — |
| Contratos | COUNT contratos.projeto_id | — |

**Atalho de pendências:** o card "Pendentes" é clicável e ao ser acionado aplica automaticamente o filtro `status = PENDENTE` na lista de ciclos, sem necessidade de usar o dropdown de filtros.

---

## Comportamento do Novo Ciclo

Na tela por projeto:
- O botão "Novo Ciclo" abre o formulário com o **Projeto pré-preenchido e bloqueado**
- O campo de projeto é exibido como informação (não select editável)
- Clientes disponíveis no form: apenas clientes vinculados ao projeto
- Contratos disponíveis no form: apenas contratos do projeto

Na tela geral (/base-instalada):
- Comportamento inalterado — projeto selecionável no form

---

## Projeto Novo Sem Ciclos

A tela por projeto funciona mesmo para projetos recém-criados:

1. Projeto criado → `/base-instalada/projeto/:id` abre normalmente
2. A lista aparece vazia com mensagem orientativa
3. Se não houver clientes vinculados, exibe aviso adicional
4. Botão "Novo Ciclo" aparece no estado vazio (se `can_create`)

**Fluxo recomendado para novo projeto:**
1. Criar Cliente
2. Criar Projeto (vincular Cliente)
3. Criar Contrato (vincular ao Projeto)
4. Acessar Base Instalada do Projeto
5. Criar primeiro Ciclo

---

## Regras de Permissão

| Ação | Permissão necessária |
|---|---|
| Ver tela | `base_instalada.can_read` |
| Ver KPIs | `base_instalada.can_read` |
| Novo Ciclo | `base_instalada.can_create` |
| Editar Ciclo | `base_instalada.can_update` |
| Encerrar Ciclo | `base_instalada.can_update` |
| Cancelar Ciclo | `base_instalada.can_delete` |
| Ver Timeline | `base_instalada.can_read` |

**PROJECT_RESTRICTED:**
- Backend valida que o `projectId` da URL está em `allowedProjectIds` do usuário
- Se não estiver, retorna 403
- O frontend exibe mensagem: "Você não possui acesso a este projeto."

**BU ativa:**
- Backend valida que `projetos.business_unit_id = buId` da requisição
- Projetos de outra BU retornam 404

---

## Endpoint de Overview (Leitura/UX)

```
GET /v1/base-instalada/projetos/:projectId/overview
```

Este endpoint é de **leitura/UX** — não substitui endpoints de integração.

**Proteção:** `requireOperationalPermission('base_instalada', 'read')`

**Validações:**
1. Projeto existe e pertence à BU ativa
2. Usuário tem acesso (PROJECT_RESTRICTED ou GLOBAL_BU)
3. Retorna 404 se projeto não existe ou de outra BU
4. Retorna 403 se PROJECT_RESTRICTED sem acesso

**Retorno:**
```json
{
  "project": { "id", "codigo_projeto", "nome_projeto", "status", "segmento", "data_inicio", "data_fim", "business_unit_id" },
  "summary": { "totalAtivos", "totalCiclos", "ciclosAtivos", "pendentes", "emImplantacao", "emDevolucao", "devolvidos", "semMonitoramento", "clientes", "contratos" }
}
```

## Compatibilidade com Endpoints de Integração

Os endpoints existentes **não foram alterados**:

| Endpoint | Uso | Compatibilidade |
|---|---|---|
| `GET /v1/base-instalada/ciclos-por-ativo?projeto_id=X` | Lista paginada | ✅ Inalterado |
| `POST /v1/base-instalada` | Criar ciclo | ✅ Inalterado |
| `PUT /v1/base-instalada/:id` | Editar ciclo | ✅ Inalterado |
| `GET /v1/base-instalada/:id` | Detalhe do ciclo | ✅ Inalterado |
| `GET /v1/projetos` | Listar projetos | ✅ Inalterado |
| `GET /v1/clientes?projeto_id=X` | Clientes do projeto | ✅ Já suportado |
| `GET /v1/contratos?projeto_id=X` | Contratos do projeto | ✅ Já suportado |

O novo endpoint `/v1/base-instalada/projetos/:id/overview` é **aditivo** — não substitui nenhum endpoint existente.

---

## Troca Técnica

O formulário de ciclo inclui o campo **Troca Técnica** nas duas telas (geral e por projeto):

| Campo | Tipo | Comportamento |
|---|---|---|
| `troca_tecnica` | Select (Sim/Não) | Padrão: Não |
| `ciclo_substituto_id` | Autocomplete async | Visível apenas quando Sim; busca por série, patrimônio, código ou ativo |

**Comportamento do autocomplete:**
- Busca em `/v1/lookups/ciclos-substituiveis` com debounce de 300ms
- Filtra por BU, situação ATIVO, status ≠ DEVOLVIDO/INATIVO/CANCELADO
- Respeita PROJECT_RESTRICTED
- Ao selecionar, exibe card de resumo somente leitura com: código do ciclo, ativo, série, patrimônio, cliente, projeto, contrato, localidade e status
- Botão X remove a seleção

**Validações no backend:**
- Se `troca_tecnica = true`, então `ciclo_substituto_id` é obrigatório
- O ciclo substituído deve ser da mesma BU
- Deve estar com `situacao = ATIVO` e status compatível
- Não pode ser o próprio ciclo (auto-referencial)

**Eventos de domínio gerados:**
- `ciclo.troca_tecnica_iniciada` — ao criar ou ao mudar de NAO → SIM com substituído
- `ciclo.troca_tecnica_alterada` — ao trocar o ciclo substituído mantendo troca ativa
- `ciclo.troca_tecnica_removida` — ao desativar a troca técnica

---

## Localidade no Formulário

O formulário de ciclo (ambas as telas) inclui o campo **Localidade**:

- Seletor (select nativo) carregado via `/v1/lookups/localidades?cliente_id=X`
- Desabilitado enquanto nenhum cliente estiver selecionado
- Limpo automaticamente quando o cliente muda
- Exibe mensagem de aviso se o cliente não possuir localidades cadastradas
- Não é obrigatório — ciclos sem localidade são válidos

**Visualização no painel de detalhes:**
- Exibe `localidade_nome` quando preenchido
- Exibe `localizacao` (texto legado) como fallback se `localidade_nome` for nulo
- O campo de texto livre "Localização" foi removido do formulário

---

## Performance e Escalabilidade

- **Paginação:** lista usa `pageSize=15` com paginação server-side
- **Filtros:** todos enviados ao backend (sem filtro no frontend para grandes massas)
- **Overview:** usa uma aggregate query + 2 count queries em parallel (`Promise.all`)
- **Índices relevantes:** `base_instalada_ciclos(projeto_id)`, `base_instalada_ciclos(business_unit_id)`, `contratos(projeto_id)`, `cliente_projetos(projeto_id)`
- **Skeleton:** exibido durante carregamento inicial do overview e da lista
- **Sem atualização automática:** dados atualizados manualmente via botão atualizar
