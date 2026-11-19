# Produto, Modelo, Part Number e Códigos de Terceiros

**Lote:** P2-C3  
**Data:** 2026-06-09  
**Status:** Implementado

---

## Conceitos

### Modelo de Ativo como fonte de verdade do produto

O `modelo_id` é o campo **principal** de identificação de produto em um ativo. Quando um modelo é selecionado, os campos `fabricante_id`, `tecnologia_id` e `tipo_ativo_id` são **derivados automaticamente** pelo backend via `AtivosService.resolveModelo()` — o operador não pode defini-los independentemente no formulário de ativo.

Isso garante que um ativo nunca tenha `fabricante = Epson` com `modelo = Nokia Notebook`.

### Part Number

Campo técnico/comercial do produto, armazenado em `modelos_ativo.part_number`. Não é obrigatório (registros antigos podem não ter). Exibido como badge azul na tabela de ativos e no formulário quando presente.

### Código de Terceiros (`codigo_terceiros`)

Campo genérico para integração com sistemas externos (ERP, Protheus, Pricing, etc.). **Nunca chamado de "Código Protheus"** — é neutral para suportar qualquer sistema.

Presente em:
- `fabricantes.codigo_terceiros`
- `tecnologias.codigo_terceiros`
- `tipos_ativo.codigo_terceiros`
- `modelos_ativo.codigo_terceiros`
- `ativos.codigo_terceiros` (do ativo em si — editável independentemente)

### Tecnologia opcional em Modelos

`modelos_ativo.tecnologia_id` é **nullable**. Nem todo produto pertence a uma tecnologia específica (ex.: cabos, rack, hardware genérico).

---

## Banco de Dados

### Migration: `20260609200000_add_product_identifiers`

Adiciona:

| Tabela | Coluna | Tipo |
|---|---|---|
| `fabricantes` | `codigo_terceiros` | VARCHAR(120) NULL |
| `tecnologias` | `codigo_terceiros` | VARCHAR(120) NULL |
| `tipos_ativo` | `codigo_terceiros` | VARCHAR(120) NULL |
| `modelos_ativo` | `part_number` | VARCHAR(120) NULL |
| `modelos_ativo` | `codigo_terceiros` | VARCHAR(120) NULL |

Altera:
- `modelos_ativo.tecnologia_id` de `NOT NULL` para `NULL`

Índices adicionados:
- `idx_fabricantes_codigo_terceiros`
- `idx_tecnologias_codigo_terceiros`
- `idx_tipos_ativo_codigo_terceiros`
- `idx_modelos_ativo_part_number`
- `idx_modelos_ativo_codigo_terceiros`

---

## Backend

### AtivosService

- `resolveModelo(modeloId, buId)`: busca o modelo e retorna `{ fabricante_id, tecnologia_id, tipo_ativo_id, part_number, codigo_terceiros }`. Lança erro 400 se não encontrado ou inativo.
- `createAtivo`: recebe apenas `{ descricao, modelo_id, ... }` — deriva automaticamente fabricante/tipo/tecnologia do modelo.
- `updateAtivo`: se `modelo_id` mudar, re-deriva todos os campos e emite `ativo.modelo_alterado`.
- `ATIVO_SELECT`: constante centralizada com todas as colunas do SELECT (incluindo `modelo_part_number`, `modelo_codigo_terceiros`, todos os `*_codigo_terceiros`).

### CadastrosAuxService

- `createFabricante(buId, nome, codigoTerceiros, actorId)` — aceita código de terceiros.
- `updateFabricante(id, buId, { nome, status, codigo_terceiros }, actorId)` — propaga código.
- Mesmo padrão para tecnologias e tipos_ativo.
- `createModeloAtivo` / `updateModeloAtivo` — `tecnologia_id` opcional; `part_number` e `codigo_terceiros` incluídos.
- Pesquisa em `listSimple` também busca por `codigo_terceiros`.

### LookupController

- `modelosAtivo`: label inclui `[part_number]` e `(fabricante)`. `meta` retorna `fabricante_id`, `tecnologia_id`, `tipo_ativo_id`, `part_number`, todos os `*_codigo_terceiros`.
- `fabricantes`, `tecnologias`, `tiposAtivo`: `meta` inclui `codigo_terceiros`. Pesquisa busca em `nome` OU `codigo_terceiros`.
- `ativos`: pesquisa também inclui `m.part_number`.

### DossieService

`getAtivoDossie` retorna no objeto `ativo`:
- `fabricante_codigo_terceiros`
- `tecnologia_codigo_terceiros`
- `modelo_part_number`
- `modelo_codigo_terceiros`
- `tipo_ativo_codigo_terceiros`

---

## Frontend

### cadastrosService.ts

- `SimpleItem.codigo_terceiros?: string | null`
- `ModeloAtivo`: `tecnologia_id` nullable; `part_number`, `codigo_terceiros`, todos os `*_codigo_terceiros` adicionados.
- `CreateModeloPayload.tecnologia_id?: number | null`
- `ativosService.ts`: `CreateAtivoPayload` — apenas `descricao` + `modelo_id` obrigatórios. `fabricante_id`/`tecnologia_id`/`tipo_ativo_id` removidos.

### CadastrosAuxiliares.tsx

- `SimpleTab`: coluna "Código de Terceiros" na tabela; campo no formulário (não obrigatório).
- `ModelosAtivoTab`: colunas "Part Number" e "Código de Terceiros"; campo "Tecnologia" marcado como Opcional; campos no formulário.

### Ativos.tsx

- Formulário: `Modelo` é o campo primário (aparece primeiro).
- Após selecionar o modelo, exibe painel "Dados do Modelo" (read-only) com: fabricante, tipo, tecnologia, part number, código de terceiros do modelo.
- `ativo.codigo_terceiros` permanece editável independentemente.
- Tabela: exibe `modelo_part_number` como badge ao lado do nome do modelo.

### AtivoDossie.tsx

- Seção "Produto / Modelo" nos Dados Cadastrais:
  - Modelo + seu `codigo_terceiros`
  - Part Number (se existir)
  - Fabricante + seu `codigo_terceiros`
  - Tipo de Ativo + seu `codigo_terceiros`
  - Tecnologia + seu `codigo_terceiros` (apenas se preenchido)

---

## Eventos de Domínio

| Evento | Gatilho |
|---|---|
| `modelo_ativo.criado` | Novo modelo criado |
| `modelo_ativo.alterado` | Atualização de qualquer campo |
| `modelo_ativo.part_number_alterado` | `part_number` muda |
| `modelo_ativo.codigo_terceiros_alterado` | `codigo_terceiros` do modelo muda |
| `ativo.modelo_alterado` | `modelo_id` de um ativo é alterado |
| `ativo.codigo_terceiros_alterado` | `codigo_terceiros` do ativo muda |
| `fabricante.codigo_terceiros_alterado` | `codigo_terceiros` do fabricante muda |
| `tecnologia.codigo_terceiros_alterado` | `codigo_terceiros` da tecnologia muda |
| `tipo_ativo.codigo_terceiros_alterado` | `codigo_terceiros` do tipo_ativo muda |

---

## Restrições mantidas

- Integração real com Protheus/Pricing/OE **não** implementada neste lote.
- Código de Terceiros **não** obrigatório.
- Part Number **não** obrigatório para registros antigos.
- Número de Série permanece chave operacional.
- Registros antigos de Ativos não quebram (campos novos são nullable).
- Seed não é destrutivo.
