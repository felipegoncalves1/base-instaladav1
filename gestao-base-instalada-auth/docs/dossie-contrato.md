# Dossiê do Contrato — Gestão Base Instalada

## Visão Geral

O Dossiê do Contrato consolida **todos os ativos da base instalada vinculados, clientes, localidades, eventos de domínio e histórico de auditoria** de um contrato em um único painel operacional.

**Acesso:** `/contratos/:id/dossie`

---

## Permissões

| Permissão | Obrigatória |
|---|---|
| `contratos.can_read` | Sim |
| `base_instalada.can_read` | Sim |

Ambas as permissões são exigidas simultaneamente. O usuário vê somente contratos da sua **BU ativa**.

**PROJECT_RESTRICTED:** O contrato é acessível se o `projeto_id` do contrato estiver na lista de projetos autorizados do usuário. Se a lista estiver vazia, o acesso é negado (403).

---

## Endpoint Backend

```
GET /v1/contratos/:id/dossie
```

**Middlewares:** `auth` → `activeBu` → `requireOperationalPermission('contratos', 'read')` → `requireOperationalPermission('base_instalada', 'read')`

**Response 200:**
```json
{
  "data": {
    "contrato": {
      "id": 30,
      "numero_contrato": "CTR-XYZ-001",
      "tipo": "SERVICO",
      "status": "ATIVO",
      "descricao": "Contrato principal",
      "data_inicio": "2026-01-01",
      "data_fim": "2026-12-31",
      "projeto_id": 20,
      "codigo_projeto": "ALPHA-001",
      "nome_projeto": "Projeto Alpha"
    },
    "summary": {
      "totalCiclos": 5,
      "ciclosAtivos": 3,
      "emImplantacao": 1,
      "emDevolucao": 0,
      "devolvidos": 1,
      "clientes": 2,
      "localidades": 3,
      "diasParaVencimento": 60
    },
    "baseInstalada": [ /* até 50 ciclos, ordenados por data_inicio desc */ ],
    "clientes": [{ "id": 10, "nome": "Empresa XYZ", "ciclosCount": 4 }],
    "localidades": [{ "id": 40, "nome": "SP-001", "ciclosCount": 2 }],
    "aditivos": [],
    "eventos": [ /* últimos 50 domain_events do contrato */ ],
    "auditoria": [ /* últimas 20 entradas de audit_logs para entity='contratos' */ ]
  }
}
```

**Response 404:** contrato não encontrado ou de outra BU  
**Response 403:** contrato de projeto não autorizado (PROJECT_RESTRICTED)

---

## Estrutura da Página Frontend

A página está dividida em:

1. **Header** — número do contrato, badge de status, tipo, projeto, alerta de vencimento, botão voltar e refresh
2. **KPI Cards** — Total, Ativos, Em Implantação, Em Devolução, Devolvidos, Clientes, Localidades
3. **Dados do Contrato** — card com todos os campos (tipo, status, projeto, datas, etc.)
4. **Tabs:**
   - **Base Instalada (N)** — tabela de ativos/ciclos vinculados (máx. 50, aviso se há mais)
   - **Vínculos** — clientes únicos, localidades únicas, placeholder de aditivos
   - **Eventos (N)** — tabela dos últimos 50 domain events
   - **Auditoria (N)** — tabela das últimas 20 entradas de auditoria

---

## Alerta de Vencimento

| Condição | Exibição |
|---|---|
| `diasParaVencimento > 30` | Sem alerta |
| `0 < diasParaVencimento <= 30` | Chip amarelo: "Vence em N dia(s)" |
| `diasParaVencimento <= 0` | Chip vermelho: "Contrato vencido" |
| `data_fim = null` | Sem alerta |

---

## Acesso pela interface

O botão **"Ver dossiê"** (ícone `BookOpen`) aparece na tabela de:

| Tela | Condição |
|---|---|
| `/contratos` | `contratos.can_read` |

---

## Segurança

- **Cross-BU impossível:** `WHERE ctr.business_unit_id = :buId` em todas as queries
- **PROJECT_RESTRICTED:** valida que `contrato.projeto_id` está em `allowedProjectIds`
- **Limites:** baseInstalada máx. 50; eventos máx. 50; auditoria máx. 20
- **Aditivos:** reservado para lote futuro (retorna `[]`)

---

## Arquivo de serviço

`backend-dotnet/src/Techub.BaseInstalada.Application/Dossie/DossieService.cs` → método `GetContratoAsync(contratoId)` (empresa e abrangência pelo contexto da sessão); rota em `Api/Controllers/DossieController.cs`
