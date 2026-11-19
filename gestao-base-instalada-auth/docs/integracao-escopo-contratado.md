# Integração de Escopo Contratado

## Objetivo

Permitir que qualquer origem externa autorizada envie, em uma única chamada, o escopo contratado de equipamentos por cliente, projeto, localidade, modelo e quantidade — sem precisar chamar múltiplos CRUDs em sequência.

---

## Por que o endpoint é genérico

O endpoint `POST /api/v1/integracoes/escopo-contratado` não está acoplado a nenhum sistema específico. A origem se identifica pelo campo `sourceSystem`, que é apenas um metadado. O mesmo endpoint aceita múltiplas origens (ERP, planilha, portal externo) sem alteração de rota, tabelas ou código.

---

## Diferença entre sourceSystem e flowType

| Campo | Significado |
|---|---|
| `flowType` | Tipo do fluxo no sistema (`ESCOPO_CONTRATADO`). Fixo, definido pelo sistema. |
| `sourceSystem` | Identificador da origem externa. Livre, informado pelo chamador. Ex: `SISTEMA_A`, `PLANILHA_IMPLANTACAO` |

---

## Diferença entre Escopo Contratado, Ativo e Ciclo

| Conceito | O que representa | Tem número de série? | Cria Ciclo? |
|---|---|---|---|
| **Escopo Contratado** | Quantidade prevista/contratada por localidade/modelo | Não | Indiretamente |
| **Ativo planejado** | Equipamento previsto, sem SN ainda — criado pela integração com `numero_serie = null` | Não (planejado) | Sim (PENDENTE) |
| **Ativo físico** | Equipamento com número de série real (implantado) | Sim | Sim (ATIVO/EM_IMPLANTACAO) |
| **Ciclo PENDENTE** | Reserva de vaga — gerada pela integração, aguarda implantação real | — | — |

**Regra fundamental:** o endpoint cria ativos **planejados** (sem número de série) e ciclos **PENDENTES**. Nunca cria um ciclo com status ATIVO sem implantação real.

---

## Materialização de Ativos Planejados e Ciclos PENDENTES

Ao processar cada item com sucesso, o sistema materializa automaticamente `quantidade` ativos planejados e `quantidade` ciclos PENDENTES:

### Ativos planejados
- `numero_serie = null` (não é um ativo físico)
- `status = 'ATIVO'`
- `origem_integracao = 'ESCOPO_CONTRATADO'`
- `escopo_contratado_item_id` → liga ao item de escopo
- `descricao` gerado: `"Ativo pendente - {modelo} - {localidade} - {seq}/{total}"`

### Ciclos PENDENTES
- `status = 'PENDENTE'`, `situacao = 'ATIVO'`
- `ciclo_codigo` formato: `BI-{ANO}-{000001}`
- `origem_integracao = 'ESCOPO_CONTRATADO'`
- `escopo_contratado_item_id` → liga ao item de escopo
- `data_inicio` = data de criação

### Regras de quantidade

| Situação | Ação |
|---|---|
| `existingCount < targetCount` | Cria a diferença (novos ativos + ciclos) |
| `existingCount == targetCount` | Idempotente — nada é criado |
| `existingCount > targetCount` | Cancela o excesso: ciclos ficam `CANCELADO/ENCERRADO`, ativos são soft-deleted |

O reenvio é seguro: reprocessar um item com a mesma quantidade não duplica ativos nem ciclos.

---

## Payload completo

```json
{
  "sourceSystem": "SISTEMA_EXTERNO",
  "externalId": "EXT-2026-000123",
  "description": "Escopo contratado do projeto",
  "cliente": {
    "codigoTerceiros": "CLI-001",
    "cnpj": "00000000000100",
    "razaoSocial": "Cliente Exemplo S.A.",
    "nomeFantasia": "Cliente Exemplo"
  },
  "projeto": {
    "codigoProjeto": "PROJ-001",
    "nomeProjeto": "Projeto Exemplo",
    "segmento": "Varejo"
  },
  "contrato": {
    "numeroContrato": "CT-001",
    "descricao": "Contrato Principal"
  },
  "itens": [
    {
      "externalItemId": "ITEM-001",
      "localidade": {
        "codigoLocalidade": "LOJA-001",
        "nome": "Loja 001",
        "cidade": "São Paulo",
        "estado": "SP"
      },
      "fabricante": {
        "nome": "Fabricante Exemplo",
        "codigoTerceiros": "FAB-001"
      },
      "tipoAtivo": {
        "nome": "Tipo Exemplo",
        "codigoTerceiros": "TIPO-001"
      },
      "tecnologia": {
        "nome": "Tecnologia Exemplo",
        "codigoTerceiros": "TEC-001"
      },
      "modelo": {
        "nome": "Modelo Exemplo",
        "partNumber": "PN-123",
        "codigoTerceiros": "MOD-001"
      },
      "quantidade": 10,
      "observacao": "Escopo inicial"
    }
  ]
}
```

---

## Headers obrigatórios

| Header | Obrigatório | Descrição |
|---|---|---|
| `Authorization` | Sim | `Bearer <jwt_token>` |
| `x-business-unit-id` | Sim | ID da BU ativa |
| `Content-Type` | Sim | `application/json` |
| `x-correlation-id` | Não | UUID de rastreamento distribuído |
| `Idempotency-Key` | Não | Chave para garantir idempotência do lote |

---

## Idempotência

O sistema verifica duplicidade em duas camadas:

1. **`Idempotency-Key`**: se já existe um import com a mesma chave e status `PROCESSADO` ou `IGNORADO_POR_IDEMPOTENCIA`, retorna o resultado anterior com status `IGNORADO_POR_IDEMPOTENCIA`.
2. **`sourceSystem` + `externalId` + `business_unit_id`**: mesma verificação por identificador externo único, para origens que não enviam `Idempotency-Key`.

**Apenas os status `PROCESSADO` e `IGNORADO_POR_IDEMPOTENCIA` bloqueiam reprocessamento.** Importações com status `ERRO` ou `PROCESSADO_COM_ERROS` permitem reenvio — as partes que falharam serão processadas novamente sem duplicar o que já foi criado.

Itens dentro do mesmo lote são idempotentes por `externalItemId`: se o item já existe na importação, ele é atualizado em vez de inserido.

---

## Regras de upsert (critérios de match)

### Cliente
1. CNPJ (normalizado, sem pontuação)
2. `codigoTerceiros` + BU
3. `razaoSocial` (case-insensitive) + BU

### Projeto
1. `codigoProjeto` + BU

### Contrato
1. `numeroContrato` + `projeto_id` + BU

### Localidade
1. `codigoLocalidade` + `cliente_id` + BU
2. `nome` (case-insensitive) + `cliente_id` + BU

### Fabricante
1. `codigoTerceiros` + BU
2. `nome` (case-insensitive) + BU

### Tipo de Ativo
1. `codigoTerceiros` + BU
2. `nome` (case-insensitive) + BU

### Tecnologia
1. `codigoTerceiros` + BU
2. `nome` (case-insensitive) + BU

### Modelo de Ativo
1. `partNumber` + `fabricante_id` + BU
2. `codigoTerceiros` + BU
3. `nome` (case-insensitive) + `fabricante_id` + `tipo_ativo_id` + BU

---

## Processamento por item

Cada item é processado em uma transação independente. Se um item falhar:
- é marcado com `status = ERRO` e `error_message`
- os demais itens continuam sendo processados
- o lote retorna `PROCESSADO_COM_ERROS` ao invés de `ERRO`

---

## Retorno do endpoint

**HTTP 201** — Lote totalmente processado  
**HTTP 207** — Lote processado com erros parciais  
**HTTP 200** — Lote ignorado por idempotência  
**HTTP 422** — Todos os itens falharam  
**HTTP 400** — Erro estrutural (payload inválido)  
**HTTP 413** — Payload excede 2MB

```json
{
  "success": true,
  "data": {
    "importId": 123,
    "flowType": "ESCOPO_CONTRATADO",
    "sourceSystem": "SISTEMA_EXTERNO",
    "externalId": "EXT-2026-000123",
    "status": "PROCESSADO",
    "totalItems": 10,
    "processedItems": 10,
    "failedItems": 0,
    "items": [
      {
        "externalItemId": "ITEM-001",
        "status": "VALIDADO",
        "action": "CREATED",
        "clienteId": 1,
        "projetoId": 2,
        "contratoId": 3,
        "localidadeId": 4,
        "modeloAtivoId": 5,
        "quantidadeContratada": 10,
        "quantidadeImplantada": 0,
        "quantidadePendente": 10,
        "ativosCreated": 10,
        "ciclosCreated": 10
      }
    ]
  }
}
```

### `action` por item

| Valor | Significado |
|---|---|
| `CREATED` | Item criado pela primeira vez |
| `UPDATED` | Item já existia (mesmo `externalItemId`), foi atualizado |
| `REJECTED` | Item falhou na validação, não foi persistido |

---

## Endpoints de consulta

```
GET /api/v1/integracoes/importacoes
GET /api/v1/integracoes/importacoes/:id
GET /api/v1/integracoes/escopo-contratado/itens
```

### Filtros disponíveis — `/importacoes`

| Parâmetro | Tipo | Descrição |
|---|---|---|
| `flow_type` | string | Filtrar por tipo de fluxo |
| `source_system` | string | Filtrar por origem |
| `external_id` | string | Filtrar por ID externo (like) |
| `status` | string | Status da importação |
| `data_inicio` | date | Data de recebimento a partir de |
| `data_fim` | date | Data de recebimento até |
| `page` | number | Página (padrão: 1) |
| `pageSize` | number | Itens por página (máx: 100) |

### Filtros disponíveis — `/escopo-contratado/itens`

| Parâmetro | Tipo | Descrição |
|---|---|---|
| `import_id` | number | Filtrar por importação |
| `cliente_id` | number | Filtrar por cliente |
| `projeto_id` | number | Filtrar por projeto |
| `contrato_id` | number | Filtrar por contrato |
| `localidade_id` | number | Filtrar por localidade |
| `modelo_ativo_id` | number | Filtrar por modelo |
| `status` | string | Status do item |
| `search` | string | Busca por modelo/cliente/projeto/external_item_id/part_number |

---

## Segurança

- Autenticação JWT obrigatória
- `x-business-unit-id` obrigatório — sem cross-BU
- Permissão `integracoes.can_create` para receber
- Permissão `integracoes.can_read` para consultar
- Payload limitado a 2MB
- Lote limitado a 500 itens
- `sourceSystem` registrado em todos os logs e eventos
- `requested_by` (user ID) registrado no import
- Dados sensíveis mascarados no `AuditService`

---

## Logs técnicos

Registrados na tabela `integration_logs` (separado de auditoria e eventos de domínio).

| Campo | Descrição |
|---|---|
| `flow_type` | `ESCOPO_CONTRATADO` |
| `source_system` | Origem informada no payload |
| `endpoint` | `/api/v1/integracoes/escopo-contratado` |
| `method` | `POST` |
| `correlation_id` | Header `x-correlation-id` |
| `idempotency_key` | Header `Idempotency-Key` |
| `http_status` | Status HTTP da resposta |
| `status` | Status interno do processamento |
| `request_summary` | Resumo do payload (sem dados sensíveis) |
| `response_summary` | Resumo do resultado |
| `started_at` / `finished_at` | Timestamps de execução |
| `duration_ms` | Tempo de processamento |

---

## Eventos de domínio emitidos

| Evento | Quando |
|---|---|
| `integracao.escopo_contratado_recebido` | Ao receber o lote (antes do processamento) |
| `integracao.escopo_contratado_processado` | Quando todos os itens são processados com sucesso |
| `integracao.escopo_contratado_processado_com_erros` | Quando há falhas parciais |
| `integracao.escopo_contratado_item_criado` | Por item criado com sucesso |
| `integracao.escopo_contratado_item_atualizado` | Por item atualizado (idempotência) |
| `integracao.escopo_contratado_item_rejeitado` | Por item com erro de validação |
| `ativo.criado_pendente_por_integracao` | Por ativo planejado criado (um por unidade de quantidade) |
| `ciclo.criado_pendente_por_integracao` | Por ciclo PENDENTE criado (um por unidade de quantidade) |
| `integracao.escopo_contratado_ciclos_pendentes_criados` | Por item com ciclosCreated > 0 (resumo do lote de ciclos) |

---

## Auditoria registrada

| Ação | Entidade | Quando |
|---|---|---|
| `criacao_cliente_integracao` | `clientes` | Novo cliente criado |
| `edicao_cliente_integracao` | `clientes` | Cliente atualizado |
| `criacao_projeto_integracao` | `projetos` | Novo projeto criado |
| `criacao_contrato_integracao` | `contratos` | Novo contrato criado |
| `criacao_localidade_integracao` | `localidades` | Nova localidade criada |
| `criacao_fabricante_integracao` | `fabricantes` | Novo fabricante criado |
| `criacao_tecnologia_integracao` | `tecnologias` | Nova tecnologia criada |
| `criacao_tipo_ativo_integracao` | `tipos_ativo` | Novo tipo criado |
| `criacao_modelo_integracao` | `modelos_ativo` | Novo modelo criado |
| `criacao_ativo_integracao` | `ativos` | Ativo planejado criado |
| `criacao_ciclo_integracao` | `base_instalada_ciclos` | Ciclo PENDENTE criado |

---

## Tabelas criadas

### `integration_imports`

Registra cada lote recebido. Um lote = uma chamada ao endpoint.

### `escopo_contratado_itens`

Registra cada item de escopo dentro de um lote. Referencia cliente, projeto, contrato, localidade, fabricante, tecnologia, tipo e modelo resolvidos.

### `integration_logs`

Log técnico de execução da chamada HTTP. Não substitui auditoria nem eventos de domínio.

---

## Tabelas adicionadas às entidades existentes

A migration `20260615120000_add_integration_fields_to_ativos_ciclos` adicionou às tabelas `ativos` e `base_instalada_ciclos`:

| Campo | Tipo | Descrição |
|---|---|---|
| `escopo_contratado_item_id` | INT UNSIGNED NULL | FK para `escopo_contratado_itens.id` |
| `integration_import_id` | INT UNSIGNED NULL | FK para `integration_imports.id` |
| `origem_integracao` | VARCHAR(50) NULL | Ex: `ESCOPO_CONTRATADO` |

Índices criados: `idx_ativos_escopo_item(business_unit_id, escopo_contratado_item_id)` e `idx_ciclos_escopo_item`.

---

## Consulta de KPIs

Os endpoints de consulta retornam contadores calculados por subquery:

- `GET /importacoes` → `total_ativos_criados`, `total_ciclos_criados` por importação
- `GET /escopo-contratado/itens` → `ativos_count`, `ciclos_count` por item de escopo

---

## Relação com Base Instalada

O escopo contratado cria ativos **planejados** (sem SN) e ciclos **PENDENTES**. A progressão natural é:

1. Integração cria ativo planejado + ciclo PENDENTE
2. Campo em campo, o ativo recebe número de série quando o equipamento é entregue fisicamente
3. O ciclo é avançado de PENDENTE → EM_IMPLANTACAO → ATIVO após implantação real

A atualização automática de `quantidade_implantada` ao avançar um ciclo PENDENTE para ATIVO está pendente para implementação futura.

---

## Limitações deste lote

- Quantidade máxima por chamada: **500 itens**
- Payload máximo: **2MB**
- A atualização automática de `quantidade_implantada` ao implantar ciclos está pendente
- Reprocessamento manual de um lote está pendente (futuro: `PUT /api/v1/integracoes/importacoes/:id/reprocessar`)
- A tela frontend exibe apenas consulta — não permite envio manual de payload pela interface
