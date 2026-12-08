# Banco de Dados — Performance, Indexação e Integridade

> **Nota (B15 parte 2, 07/12/2026 — ADR-043):** o lote P3 abaixo descreve o **MySQL/Knex** do backend Node (desligado) e os scripts
> `db:diagnostico`/`db:performance-report`/`db:seed-performance`, que **não foram portados** (motivo em
> [backend-dotnet/docs/mapa-node-dotnet.md](../backend-dotnet/docs/mapa-node-dotnet.md)). Vale como histórico das regras de unicidade e das
> consultas críticas. No SQL Server, os índices (inclusive os únicos filtrados) vêm das migrations do EF e são conferidos pela suíte
> `Techub.BaseInstalada.SqlServer.Tests`. Para diagnosticar no SQL Server:
>
> ```sql
> -- Tamanho e linhas por tabela
> SELECT t.name AS tabela, SUM(p.rows) AS linhas, SUM(a.total_pages) * 8 / 1024 AS mb
> FROM sys.tables t JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
> JOIN sys.allocation_units a ON a.container_id = p.partition_id
> GROUP BY t.name ORDER BY mb DESC;
> -- Índices pouco usados e índices sugeridos pelo otimizador (desde a última reinicialização do serviço)
> SELECT OBJECT_NAME(s.object_id) AS tabela, i.name AS indice, s.user_seeks, s.user_scans, s.user_updates
> FROM sys.dm_db_index_usage_stats s JOIN sys.indexes i ON i.object_id = s.object_id AND i.index_id = s.index_id
> WHERE s.database_id = DB_ID() ORDER BY s.user_seeks + s.user_scans;
> SELECT d.statement AS tabela, d.equality_columns, d.inequality_columns, d.included_columns, gs.avg_user_impact
> FROM sys.dm_db_missing_index_details d JOIN sys.dm_db_missing_index_groups g ON g.index_handle = d.index_handle
> JOIN sys.dm_db_missing_index_group_stats gs ON gs.group_handle = g.index_group_handle
> WHERE d.database_id = DB_ID() ORDER BY gs.avg_user_impact DESC;
> -- Consultas mais caras (Query Store, se ligado)
> SELECT TOP 20 qt.query_sql_text, rs.avg_duration / 1000 AS media_ms, rs.count_executions
> FROM sys.query_store_runtime_stats rs JOIN sys.query_store_plan p ON p.plan_id = rs.plan_id
> JOIN sys.query_store_query q ON q.query_id = p.query_id JOIN sys.query_store_query_text qt ON qt.query_text_id = q.query_text_id
> ORDER BY rs.avg_duration DESC;
> ```

Lote técnico P3 — Gestão de Base Instalada.

---

## Sumário

1. [Estratégia de Indexação](#1-estratégia-de-indexação)
2. [Índices por Tabela](#2-índices-por-tabela)
3. [Regras de Unicidade por BU](#3-regras-de-unicidade-por-bu)
4. [Queries Críticas Revisadas](#4-queries-críticas-revisadas)
5. [Paginação Obrigatória](#5-paginação-obrigatória)
6. [Integridade Relacional e Cross-BU](#6-integridade-relacional-e-cross-bu)
7. [Como Executar o Diagnóstico](#7-como-executar-o-diagnóstico)
8. [Como Executar o Relatório de Performance](#8-como-executar-o-relatório-de-performance)
9. [Como Usar EXPLAIN](#9-como-usar-explain)
10. [Boas Práticas para Novas Migrations](#10-boas-práticas-para-novas-migrations)
11. [Cuidados para Não Criar Índices Desnecessários](#11-cuidados-para-não-criar-índices-desnecessários)

---

## 1. Estratégia de Indexação

O sistema é multi-BU (Business Unit). Toda query operacional DEVE filtrar por `business_unit_id`. A estratégia de indexação segue três camadas:

**Camada 1 — BU solo**
Índice simples em `business_unit_id`. Útil como ponto de partida para qualquer scan.

**Camada 2 — BU + campo de filtro comum**
Índice composto `(business_unit_id, campo)`. Elimina full-scan em consultas como:
- `WHERE business_unit_id = ? AND status = ?`
- `WHERE business_unit_id = ? AND numero_serie = ?`
- `WHERE business_unit_id = ? AND projeto_id = ?`

**Camada 3 — BU + FK + status**
Índice triplo para queries de dashboard e dossiê:
- `(business_unit_id, projeto_id, status)` — dashboard por projeto
- `(business_unit_id, ativo_id, status)` — ciclo ativo do ativo
- `(business_unit_id, contrato_id, status)` — dossiê de contrato

**Índices de unicidade por soft-delete**
Colunas geradas (`active_unique_key`, `single_active_cycle_key`) são usadas para enforçar unicidade somente em registros não-deletados, sem bloquear soft-deletes.

---

## 2. Índices por Tabela

### clientes
| Índice | Colunas | Tipo |
|--------|---------|------|
| `idx_clientes_bu` | `business_unit_id` | INDEX |
| `idx_clientes_bu_status` | `business_unit_id, status` | INDEX |
| `idx_clientes_bu_cnpj` | `business_unit_id, cnpj` | INDEX |
| `idx_clientes_bu_razao_social` | `business_unit_id, razao_social(120)` | INDEX |
| `idx_clientes_bu_codigo_terceiros` | `business_unit_id, codigo_terceiros` | INDEX |
| `idx_clientes_status` | `status` | INDEX |
| `idx_clientes_cnpj` | `cnpj` | INDEX |
| `idx_clientes_razao_social` | `razao_social(100)` | INDEX |
| `ux_clientes_bu_cnpj_endereco_active` | `business_unit_id, cnpj, endereco, active_unique_key` | UNIQUE |

### projetos
| Índice | Colunas | Tipo |
|--------|---------|------|
| `idx_projetos_bu` | `business_unit_id` | INDEX |
| `idx_projetos_bu_status` | `business_unit_id, status` | INDEX |
| `idx_projetos_bu_codigo_projeto` | `business_unit_id, codigo_projeto` | INDEX |
| `idx_projetos_bu_nome` | `business_unit_id, nome_projeto(120)` | INDEX |
| `idx_projetos_bu_data_inicio` | `business_unit_id, data_inicio` | INDEX |
| `ux_projetos_bu_codigo_active` | `business_unit_id, codigo_projeto, active_unique_key` | UNIQUE |

### cliente_projetos
| Índice | Colunas | Tipo |
|--------|---------|------|
| `idx_cliente_projetos_bu` | `business_unit_id` | INDEX |
| `idx_cp_bu_cliente` | `business_unit_id, cliente_id` | INDEX |
| `idx_cp_bu_projeto` | `business_unit_id, projeto_id` | INDEX |
| `idx_cp_bu_ativo` | `business_unit_id, ativo` | INDEX |
| `ux_cliente_projetos_active` | `business_unit_id, cliente_id, projeto_id, active_link_key` | UNIQUE |

### contratos
| Índice | Colunas | Tipo |
|--------|---------|------|
| `idx_contratos_bu` | `business_unit_id` | INDEX |
| `idx_contratos_bu_status` | `business_unit_id, status` | INDEX |
| `idx_contratos_bu_projeto` | `business_unit_id, projeto_id` | INDEX |
| `idx_contratos_bu_numero` | `business_unit_id, numero_contrato` | INDEX |
| `idx_contratos_bu_tipo` | `business_unit_id, tipo` | INDEX |
| `idx_contratos_bu_data_inicio` | `business_unit_id, data_inicio` | INDEX |
| `idx_contratos_bu_data_fim` | `business_unit_id, data_fim` | INDEX |
| `ux_contratos_bu_projeto_numero_active` | `business_unit_id, projeto_id, numero_contrato, active_unique_key` | UNIQUE |

### localidades
| Índice | Colunas | Tipo |
|--------|---------|------|
| `idx_localidades_bu` | `business_unit_id` | INDEX |
| `idx_localidades_bu_cliente` | `business_unit_id, cliente_id` | INDEX |
| `idx_localidades_bu_status` | `business_unit_id, status` | INDEX |
| `idx_localidades_bu_cidade_estado` | `business_unit_id, cidade, estado` | INDEX |
| `idx_localidades_bu_codigo` | `business_unit_id, codigo_localidade` | INDEX |
| `idx_localidades_bu_codigo_terceiros` | `business_unit_id, codigo_terceiros` | INDEX |
| `ux_localidades_codigo_cliente_bu` | `business_unit_id, cliente_id, codigo_localidade, active_loc_key` | UNIQUE |

### ativos
| Índice | Colunas | Tipo |
|--------|---------|------|
| `idx_ativos_bu` | `business_unit_id` | INDEX |
| `idx_ativos_bu_status` | `business_unit_id, status` | INDEX |
| `idx_ativos_bu_modelo` | `business_unit_id, modelo_id` | INDEX |
| `idx_ativos_bu_numero_serie` | `business_unit_id, numero_serie` | INDEX |
| `idx_ativos_bu_numero_serie_logico` | `business_unit_id, numero_serie_logico` | INDEX |
| `idx_ativos_bu_patrimonio` | `business_unit_id, patrimonio` | INDEX |
| `idx_ativos_bu_codigo_terceiros` | `business_unit_id, codigo_terceiros` | INDEX |
| `idx_ativos_bu_created_at` | `business_unit_id, created_at` | INDEX |
| `ux_ativos_bu_numero_serie_active` | `business_unit_id, numero_serie, active_unique_key` | UNIQUE |
| `ux_ativos_bu_patrimonio_active` | `business_unit_id, patrimonio, active_unique_key` | UNIQUE |

### base_instalada_ciclos (tabela mais crítica)
| Índice | Colunas | Tipo |
|--------|---------|------|
| `idx_base_instalada_ciclos_bu` | `business_unit_id` | INDEX |
| `idx_ciclos_bu_status` | `business_unit_id, status` | INDEX |
| `idx_ciclos_bu_projeto` | `business_unit_id, projeto_id` | INDEX |
| `idx_ciclos_bu_cliente` | `business_unit_id, cliente_id` | INDEX |
| `idx_ciclos_bu_contrato` | `business_unit_id, contrato_id` | INDEX |
| `idx_ciclos_bu_ativo` | `business_unit_id, ativo_id` | INDEX |
| `idx_ciclos_bu_localidade` | `business_unit_id, localidade_id` | INDEX |
| `idx_ciclos_bu_data_inicio` | `business_unit_id, data_inicio` | INDEX |
| `idx_ciclos_bu_data_fim` | `business_unit_id, data_fim` | INDEX |
| `idx_ciclos_bu_created_at` | `business_unit_id, created_at` | INDEX |
| `idx_ciclos_bu_projeto_status` | `business_unit_id, projeto_id, status` | INDEX |
| `idx_ciclos_bu_cliente_status` | `business_unit_id, cliente_id, status` | INDEX |
| `idx_ciclos_bu_contrato_status` | `business_unit_id, contrato_id, status` | INDEX |
| `idx_ciclos_bu_ativo_status` | `business_unit_id, ativo_id, status` | INDEX |
| `idx_ciclos_bu_integration_import` | `business_unit_id, integration_import_id` | INDEX |
| `ux_base_instalada_single_active_cycle` | `ativo_id, single_active_cycle_key` | UNIQUE |

### integration_imports
| Índice | Colunas | Tipo |
|--------|---------|------|
| `idx_imports_bu` | `business_unit_id` | INDEX |
| `idx_imports_bu_status` | `business_unit_id, status` | INDEX |
| `idx_imports_bu_created_at` | `business_unit_id, created_at` | INDEX |
| `idx_imports_bu_flow_status` | `business_unit_id, flow_type, status` | INDEX |
| `idx_imports_idempotency` | `idempotency_key(200)` | INDEX |

### escopo_contratado_itens
| Índice | Colunas | Tipo |
|--------|---------|------|
| `idx_esc_bu_import` | `business_unit_id, integration_import_id` | INDEX |
| `idx_esc_bu_proj_status` | `business_unit_id, projeto_id, status` | INDEX |
| `idx_esc_bu_cliente` | `business_unit_id, cliente_id` | INDEX |
| `idx_esc_bu_contrato` | `business_unit_id, contrato_id` | INDEX |
| `idx_esc_bu_localidade` | `business_unit_id, localidade_id` | INDEX |
| `idx_esc_bu_modelo` | `business_unit_id, modelo_ativo_id` | INDEX |
| `idx_esc_bu_status` | `business_unit_id, status` | INDEX |

### domain_events
| Índice | Colunas | Tipo |
|--------|---------|------|
| `idx_de_bu` | `business_unit_id` | INDEX |
| `idx_de_bu_event_type` | `business_unit_id, event_type` | INDEX |
| `idx_de_bu_aggregate` | `business_unit_id, aggregate_type, aggregate_id` | INDEX |
| `idx_de_bu_created_at` | `business_unit_id, created_at` | INDEX |
| `idx_de_bu_correlation` | `business_unit_id, correlation_id` | INDEX |

### audit_logs
| Índice | Colunas | Tipo |
|--------|---------|------|
| `idx_audit_logs_bu` | `business_unit_id` | INDEX |
| `idx_audit_logs_bu_entity` | `business_unit_id, entity` | INDEX |
| `idx_audit_logs_bu_entity_record` | `business_unit_id, entity, record_id` | INDEX |
| `idx_audit_logs_bu_user` | `business_unit_id, actor_user_id` | INDEX |
| `idx_audit_logs_bu_action` | `business_unit_id, action` | INDEX |
| `idx_audit_logs_bu_created_at` | `business_unit_id, created_at` | INDEX |
| `idx_audit_logs_bu_correlation` | `business_unit_id, correlation_id` | INDEX |

---

## 3. Regras de Unicidade por BU

| Tabela | Regra | Implementação |
|--------|-------|---------------|
| `clientes` | CNPJ único por BU (ativos) | `ux_clientes_bu_cnpj_endereco_active` |
| `projetos` | `codigo_projeto` único por BU (ativos) | `ux_projetos_bu_codigo_active` |
| `contratos` | `numero_contrato` único por BU+projeto (ativos) | `ux_contratos_bu_projeto_numero_active` |
| `cliente_projetos` | Vínculo único por BU+cliente+projeto (ativos) | `ux_cliente_projetos_active` |
| `ativos` | `numero_serie` único por BU (ativos) | `ux_ativos_bu_numero_serie_active` |
| `ativos` | `patrimonio` único por BU (ativos) | `ux_ativos_bu_patrimonio_active` |
| `localidades` | `codigo_localidade` único por BU+cliente (ativos) | `ux_localidades_codigo_cliente_bu` |
| `base_instalada_ciclos` | Um ciclo ATIVO por ativo (situacao=ATIVO) | `ux_base_instalada_single_active_cycle` |

**Regras críticas:**
- Mesmo CNPJ pode existir em BUs diferentes — unicidade é sempre DENTRO da BU.
- `numero_serie` nullable: o unique parcial (com `active_unique_key`) não bloqueia múltiplos ativos sem serial.
- Soft-delete não viola unique: registros com `deleted_at IS NOT NULL` ficam fora do scope.

---

## 4. Queries Críticas Revisadas

### GET /api/v1/base-instalada
```sql
-- Usa: idx_ciclos_bu_status ou idx_base_instalada_ciclos_bu
SELECT bic.*, a.*, cli.*, p.*, c.*, loc.*
FROM base_instalada_ciclos bic
  LEFT JOIN ativos a ON bic.ativo_id = a.id
  ...
WHERE bic.business_unit_id = ?    -- index: idx_base_instalada_ciclos_bu
  AND bic.deleted_at IS NULL
  [AND bic.status = ?]            -- melhora: idx_ciclos_bu_status
LIMIT ? OFFSET ?
```

### GET /api/v1/base-instalada/projetos-ativos
```sql
-- Usa: idx_projetos_bu + idx_ciclos_bu_projeto_status
SELECT p.*, COUNT(c.id), SUM(CASE WHEN c.status = 'PENDENTE' ...)
FROM projetos p
  JOIN base_instalada_ciclos c ON c.projeto_id = p.id
WHERE p.business_unit_id = ?
  AND p.deleted_at IS NULL
  AND c.status NOT IN ('DEVOLVIDO', 'INATIVO', 'CANCELADO')
GROUP BY p.id
```

### GET /api/v1/dashboard
```sql
-- 16 queries paralelas em Promise.all
-- Usa: idx_ciclos_bu_status, idx_ativos_bu_status, idx_projetos_bu, etc.
SELECT status, COUNT(*) FROM base_instalada_ciclos
WHERE business_unit_id = ? AND deleted_at IS NULL
GROUP BY status
```

### GET /api/v1/ativos/:id/dossie
```sql
-- Usa: idx_ativos_bu + idx_ciclos_bu_ativo_status
SELECT bic.* FROM base_instalada_ciclos bic
WHERE bic.business_unit_id = ?
  AND bic.ativo_id = ?
  AND bic.deleted_at IS NULL
```

### GET /api/v1/contratos/:id/dossie
```sql
-- Usa: idx_ciclos_bu_contrato
SELECT bic.* FROM base_instalada_ciclos bic
WHERE bic.business_unit_id = ?
  AND bic.contrato_id = ?
  AND bic.deleted_at IS NULL
```

### GET /api/v1/audit-logs
```sql
-- Usa: idx_audit_logs_bu_created_at ou idx_audit_logs_bu_entity
SELECT * FROM audit_logs
WHERE business_unit_id = ?
ORDER BY created_at DESC
LIMIT ? OFFSET ?
```

### GET /api/v1/domain-events
```sql
-- Usa: idx_de_bu_event_type ou idx_de_bu_created_at
SELECT * FROM domain_events
WHERE business_unit_id = ?
  [AND event_type = ?]
ORDER BY created_at DESC
LIMIT ? OFFSET ?
```

---

## 5. Paginação Obrigatória

| Endpoint / Listagem | default limit | max limit |
|---------------------|--------------|-----------|
| Base Instalada / Ciclos | 10 | 100 |
| Ativos | 20 | 100 |
| Clientes | 20 | 100 |
| Projetos | 20 | 100 |
| Contratos | 20 | 100 |
| Localidades | 20 | 100 |
| Auditoria | 50 | 200 |
| Eventos de Domínio | 50 | 200 |
| Integrações | 20 | 100 |
| Logs Técnicos | 50 | 200 |

**Regra:** Listagens em tabelas grandes (> 10k registros) NUNCA retornam todos os registros.  
O `BaseInstaladaService.listCiclos` usa `resolvePageSize` que limita a 100.

---

## 6. Integridade Relacional e Cross-BU

### FKs ativas (cascades configurados)
- `localidades.business_unit_id` → `business_units.id` RESTRICT
- `localidades.cliente_id` → `clientes.id` RESTRICT
- `base_instalada_ciclos.business_unit_id` → `business_units.id`
- `domain_events.business_unit_id` → `business_units.id` SET NULL
- `audit_logs.business_unit_id` → `business_units.id` SET NULL

### Diagnóstico de cross-BU
O script `db:diagnostico` verifica ativamente:
- Ciclos com ativo de outra BU
- Ciclos com projeto de outra BU
- Ciclos com cliente de outra BU
- Ciclos com contrato de outra BU
- Modelos com fabricante de outra BU

### Prevenção no service layer
O `OperationalValidationService` valida que todas as entidades referenciadas num ciclo pertencem à mesma BU antes de qualquer insert/update.

---

## 7. Como Executar o Diagnóstico

```bash
# Diagnóstico geral (somente leitura)
npm --prefix backend run db:diagnostico
```

O script verifica:
- Tabelas sem índice em `business_unit_id`
- Índices compostos obrigatórios ausentes
- Registros órfãos (contrato sem projeto, localidade sem cliente, etc.)
- Vínculos cross-BU
- Duplicidades que deveriam ser únicas
- Contagem de registros por tabela
- Integridade da máquina de estados dos ciclos

---

## 8. Como Executar o Relatório de Performance

```bash
# Relatório completo de performance
npm --prefix backend run db:performance-report
```

O relatório inclui:
1. Tamanho das tabelas (linhas, dados, índices)
2. Todos os índices existentes por tabela
3. Índices esperados ausentes + SQL para criá-los
4. EXPLAIN das queries críticas
5. Análise de risco de paginação
6. Recomendações

### Seed de performance (apenas dev/homologação)

```bash
# Com parâmetros padrão (50 clientes, 100 projetos, 1000 ativos, 5000 ciclos)
npm --prefix backend run db:seed-performance

# Parâmetros customizados
npm --prefix backend run db:seed-performance -- --clientes 100 --projetos 500 --ativos 10000 --ciclos 50000 --bu-id 1

# Modo dry-run (apenas exibe o plano)
npm --prefix backend run db:seed-performance -- --dry-run
```

**Nunca executar em produção.** O script detecta NODE_ENV=production e aborta.

---

## 9. Como Usar EXPLAIN

Para analisar qualquer query diretamente:

```sql
-- Verificar se usa índice
EXPLAIN SELECT * FROM base_instalada_ciclos
WHERE business_unit_id = 1 AND status = 'ATIVO' AND deleted_at IS NULL
LIMIT 20;

-- Resultado esperado:
-- type: ref ou range (não ALL)
-- key: idx_ciclos_bu_status (ou similar)
-- rows: estimativa baixa
```

**Tipos bons:** `ref`, `eq_ref`, `range`, `index`  
**Tipos problemáticos:** `ALL` (full scan), `index` sem key

```sql
-- Verificar índices de uma tabela
SHOW INDEX FROM base_instalada_ciclos;

-- Ver estatísticas de uso de índice (MySQL 5.7+)
SELECT * FROM sys.schema_index_statistics
WHERE table_name = 'base_instalada_ciclos';
```

---

## 10. Boas Práticas para Novas Migrations

1. **Sempre criar índice em `business_unit_id`** ao criar tabela com essa coluna:
   ```typescript
   await addIndexIfMissing(knex, 'minha_tabela', 'idx_minha_tabela_bu', '`business_unit_id`');
   ```

2. **Sempre criar índice composto `(bu, status)`** em tabelas com coluna `status`:
   ```typescript
   await addIndexIfMissing(knex, 'minha_tabela', 'idx_minha_tabela_bu_status', '`business_unit_id`, `status`');
   ```

3. **Usar `addIndexIfMissing` (idempotente)** para que a migration possa ser re-executada com segurança:
   ```typescript
   async function addIndexIfMissing(knex: Knex, table: string, name: string, cols: string): Promise<void> {
     const [rows] = await knex.raw(`SHOW INDEX FROM \`${table}\` WHERE Key_name = ?`, [name]);
     if (Array.isArray(rows) && rows.length > 0) return;
     await knex.raw(`CREATE INDEX \`${name}\` ON \`${table}\` (${cols})`);
   }
   ```

4. **Testar com EXPLAIN** antes de criar índice: verifique se o MySQL realmente usa o índice.

5. **Nunca criar índice em campo booleano isolado** (`monitoramento`, `ativo`): cardinalidade baixa não ajuda.

6. **Verificar duplicatas antes de unique** em dados existentes:
   ```typescript
   const [dupes] = await knex.raw('SELECT bu, campo, COUNT(*) FROM tabela GROUP BY bu, campo HAVING COUNT(*) > 1');
   if (dupes.length === 0) { await knex.raw('CREATE UNIQUE INDEX ...'); }
   ```

---

## 11. Cuidados para Não Criar Índices Desnecessários

- **Não criar índice em coluna de alta atualização** (ex: `updated_at` sem query de range): o overhead de manutenção supera o benefício.
- **Não duplicar índice existente**: antes de criar, `SHOW INDEX FROM tabela`.
- **Não criar único em campo nullable sem entender o comportamento**: no MySQL, `NULL != NULL` em unique — múltiplos `NULL` são permitidos. Isso é intencional para `numero_serie` nullable.
- **Não criar índice prefixado (string) muito curto**: `razao_social(10)` pode não ser seletivo. Use pelo menos 100-120 chars.
- **Não criar índice triplo em tabelas pequenas** (< 1000 registros): o optimizer pode ignorar e fazer full-scan de qualquer forma.
- **Máximo 10-15 índices por tabela**: cada índice tem custo de escrita e espaço em disco.

---

*Gerado pelo Lote Técnico P3 — Performance, Indexação e Integridade — 2026-06-19*
