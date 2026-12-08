# Dossiê do Ativo — Gestão Base Instalada

## Visão Geral

O Dossiê do Ativo é uma página consolidada que reúne **todos os dados operacionais, histórico, vínculos, eventos e auditoria** de um ativo em um único painel. É gerado sob demanda e não possui paginação própria — sempre exibe o estado completo do ativo.

**Acesso:** `/ativos/:id/dossie`

---

## Permissões

| Permissão | Obrigatória |
|---|---|
| `ativos.can_read` | Sim |
| `base_instalada.can_read` | Sim |

Ambas as permissões são exigidas simultaneamente. O usuário vê somente ativos da sua **BU ativa**.

**PROJECT_RESTRICTED:** Se o usuário tem acesso restrito por projeto, apenas os ciclos dos projetos autorizados são incluídos. O ativo em si é acessível (pertence à BU), mas os ciclos são filtrados.

---

## Endpoint Backend

```
GET /v1/ativos/:id/dossie
```

**Middlewares:** `auth` → `activeBu` → `requireOperationalPermission('ativos', 'read')` → `requireOperationalPermission('base_instalada', 'read')`

**Response 200:**
```json
{
  "data": {
    "ativo": {
      "id": 42,
      "descricao": "Notebook Dell",
      "numero_serie": "SN-001",
      "patrimonio": "PAT-001",
      "status": "ATIVO",
      "codigo_terceiros": null,
      "fabricante_nome": "Dell",
      "tecnologia_nome": "Computador",
      "modelo_nome": "Latitude 5520",
      "tipo_ativo_nome": "Notebook",
      "created_at": "2026-01-01T00:00:00Z"
    },
    "summary": {
      "totalCiclos": 3,
      "hasCicloAtual": true,
      "clienteAtual": "Empresa XYZ",
      "projetoAtual": "Projeto Alpha",
      "contratoAtual": "CTR-001",
      "localidadeAtual": "SP-001",
      "ultimaMovimentacao": "2026-05-01T10:00:00Z",
      "statusOperacionalAtual": "ATIVO"
    },
    "cicloAtual": { /* ciclo com situacao=ATIVO, ou null */ },
    "historicoCiclos": [ /* todos os ciclos, ordenados por data_inicio desc */ ],
    "relacionamentos": {
      "clientes": [{ "id": 10, "nome": "Empresa XYZ" }],
      "projetos": [{ "id": 20, "codigo": "ALPHA-001", "nome": "Projeto Alpha" }],
      "contratos": [{ "id": 30, "numero": "CTR-001" }],
      "localidades": [{ "id": 40, "nome": "SP-001", "cidade": "São Paulo", "estado": "SP" }]
    },
    "eventos": [ /* últimos 50 domain_events do ativo */ ],
    "auditoria": [ /* últimas 20 entradas de audit_logs para entity='ativos' */ ]
  }
}
```

**Response 404:** ativo não encontrado ou de outra BU

---

## Troca Técnica nos Ciclos

Os campos `troca_tecnica` (boolean) e `ciclo_substituto_id` (FK para outro ciclo) fazem parte da entidade ciclo e são incluídos nos arrays `cicloAtual` e `historicoCiclos` retornados pelo dossiê. Eventos de domínio relacionados (`ciclo.troca_tecnica_iniciada`, `ciclo.troca_tecnica_alterada`, `ciclo.troca_tecnica_removida`) aparecem na aba **Eventos** do dossiê quando o ativo foi envolvido em uma troca técnica.

---

## Localidade Atual — Regra

> **A Localidade Atual do Ativo é sempre derivada do ciclo ativo. O Ativo não possui Localidade fixa.**

- O campo `localidade_atual_nome` retornado pela API de listagem (`GET /v1/ativos`) e de detalhe (`GET /v1/ativos/:id`) é uma **subquery SQL** que busca o `localidades.nome` do ciclo com `situacao = 'ATIVO'` e `deleted_at IS NULL` pertencente ao mesmo ativo e BU.
- Se não houver ciclo ativo, o campo retorna `null` e a UI exibe `"-"`.
- Se o ciclo ativo não tiver `localidade_id` preenchido, o campo também retorna `null`.
- Em caso de inconsistência (múltiplos ciclos ATIVO), é retornado o ciclo mais recente por `data_inicio DESC, id DESC`.
- O formulário de Cadastro/Edição de Ativo **não possui campo de Localidade**. Localidade é gerenciada exclusivamente via ciclo da Base Instalada.

---

## Estrutura da Página Frontend

A página está dividida em:

1. **Header** — nome do ativo, ID, número de série, patrimônio, botão voltar e botão refresh
2. **KPI Cards** — Total de Ciclos, Status Atual, Cliente Atual, Localidade Atual
3. **Dados Cadastrais** — card com todos os campos do ativo (fabricante, modelo, tipo, etc.)
4. **Tabs:**
   - **Ciclo Atual** — card detalhado do ciclo ativo (se houver)
   - **Histórico (N)** — lista de todos os ciclos em cards
   - **Vínculos** — clientes, projetos, contratos e localidades únicos
   - **Eventos (N)** — tabela dos últimos 50 domain events
   - **Auditoria (N)** — tabela das últimas 20 entradas de auditoria

---

## Acesso pela interface

O botão **"Ver dossiê"** (ícone `BookOpen`) aparece nas tabelas de:

| Tela | Condição |
|---|---|
| `/ativos` | `ativos.can_read` |
| `/base-instalada/geral` | `base_instalada.can_read` |
| `/base-instalada/projeto/:id` | sempre (linha do ativo) |

---

## Comportamento por Status do Ciclo

| Status | Badge |
|---|---|
| PENDENTE | Amarelo |
| EM_IMPLANTACAO | Azul |
| ATIVO | Verde |
| EM_PROCESSO_DEVOLUCAO | Laranja |
| DEVOLVIDO | Cinza |
| ENCERRADO | Cinza claro |
| CANCELADO | Vermelho |

---

## Segurança

- **Cross-BU impossível:** `WHERE a.business_unit_id = :buId` em todas as queries
- **PROJECT_RESTRICTED:** ciclos filtrados por `projeto_id IN (allowedProjectIds)` — o ativo em si permanece visível
- **Sem paginação de dados sensíveis:** eventos limitados a 50, auditoria a 20

---

## Arquivo de serviço

`backend-dotnet/src/Techub.BaseInstalada.Application/Dossie/DossieService.cs` → método `GetAtivoAsync(ativoId)` (empresa e abrangência pelo contexto da sessão); rota em `Api/Controllers/DossieController.cs`
