# Filiais

Cadastro de filiais de saída utilizadas na emissão de notas fiscais por ciclo da base instalada.

## Visão geral

- Entidade BU-scoped: cada filial pertence a uma `business_unit_id`
- Usada como referência no campo "Filial de Saída" dos ciclos (FK `base_instalada_ciclos.filial_saida_id`)
- Não integra diretamente com Protheus neste lote; o campo `codigo_terceiros` é reservado para sincronização futura

## Modelo de dados

Tabela: `filiais`

| Coluna              | Tipo         | Notas                                |
|---------------------|--------------|--------------------------------------|
| id                  | int PK AI    |                                      |
| business_unit_id    | int FK       | `business_units.id`                  |
| codigo              | varchar(20)  | Unique por BU; código ERP/SAP/TOTVS  |
| nome                | varchar(120) |                                      |
| codigo_terceiros    | varchar(50)  | Código no sistema externo (Protheus) |
| cnpj                | varchar(18)  | Formato `XX.XXX.XXX/XXXX-XX`         |
| inscricao_estadual  | varchar(30)  |                                      |
| cidade              | varchar(80)  |                                      |
| estado              | char(2)      | Sigla UF                             |
| status              | enum         | `ATIVO` / `INATIVO`                  |
| created_at          | timestamp    |                                      |
| updated_at          | timestamp    |                                      |
| deleted_at          | timestamp    | Soft delete                          |

Constraint: `ux_filiais_bu_codigo` — (`business_unit_id`, `codigo`) unique.

## Endpoints REST

Base: `/api/v1/filiais`  
Autenticação: Bearer JWT + header `x-business-unit-id`

| Método | Rota                      | Permissão         | Descrição                         |
|--------|---------------------------|-------------------|-----------------------------------|
| GET    | `/v1/filiais`             | filiais.can_read  | Lista paginada com filtros        |
| GET    | `/v1/filiais/:id`         | filiais.can_read  | Detalhe de uma filial             |
| POST   | `/v1/filiais`             | filiais.can_create| Criar filial                      |
| PATCH  | `/v1/filiais/:id`         | filiais.can_update| Atualizar filial                  |
| DELETE | `/v1/filiais/:id`         | filiais.can_delete| Remover filial (soft delete)      |
| GET    | `/v1/lookups/filiais`     | (qualquer read)   | Lookup compacto para selects      |

### Parâmetros de listagem (`GET /v1/filiais`)

| Param     | Tipo   | Descrição                                |
|-----------|--------|------------------------------------------|
| page      | int    | Página (default 1)                       |
| pageSize  | int    | Itens por página (default 15, max 200)   |
| search    | string | Busca em `codigo`, `nome`, `cnpj`        |
| status    | string | `ATIVO` ou `INATIVO`                     |
| estado    | string | Sigla UF (ex: `SP`)                      |

### Lookup (`GET /v1/lookups/filiais`)

Retorna lista compacta para SearchableSelect no frontend.

```json
{
  "success": true,
  "data": [
    { "id": 1, "label": "SP01 — Filial São Paulo" }
  ]
}
```

## Regras de negócio

- **BU isolation**: todos os endpoints filtram por `business_unit_id` do token
- **Unique por BU**: `codigo` deve ser único dentro de uma BU
- **Soft delete**: `DELETE` faz soft delete (sets `deleted_at`); filiais com ciclos ativos vinculados ainda podem ser removidas (a FK é nullable e usa `ON DELETE SET NULL`)
- **validateForCiclo**: método de serviço que verifica se uma filial existe e pertence à BU antes de vinculá-la a um ciclo

## Permissões

Módulo: `filiais`  
Catálogo: o módulo veio na carga do banco do Node e a migration `B02_Filiais` do .NET o garante (ADR-029)

| Perfil          | read | create | update | delete |
|-----------------|------|--------|--------|--------|
| Administrador   | ✓    | ✓      | ✓      | ✓      |
| Gestor          | ✓    | ✓      | ✓      | ✗      |
| Analista        | ✓    | ✗      | ✗      | ✗      |
| Técnico         | ✗    | ✗      | ✗      | ✗      |

## Frontend

Página: `/filiais` — componente `src/pages/Filiais.tsx`  
Service: `src/services/filiaisService.ts`

Funcionalidades:
- Listagem com filtros (busca, status, estado)
- Formulário em drawer (criar/editar)
- Confirmação de exclusão
- Paginação

O seletor de "Filial de Saída" nos formulários de ciclo usa `SearchableSelect` com lookup via `GET /v1/lookups/filiais`.
