# Localidades — Gestão Base Instalada

> **Nota (B15 parte 2, 07/12/2026 — ADR-043):** **obsoleto.** As Localidades foram convertidas em Clientes (loja) e Vínculos de Clientes na CLI-07
> (bloco B08, ADR-035); a tela, as rotas e a permissão de Localidades saíram (`/api/v1/localidades` responde 404). Fica como histórico do modelo
> anterior. Equivalências Node → .NET: [backend-dotnet/docs/mapa-node-dotnet.md](../backend-dotnet/docs/mapa-node-dotnet.md).

## Modelo conceitual

```
BU
├── Cliente
│   └── Localidade   ← entidade deste doc
├── Projeto
├── Contrato/Aditivo
├── Ativo (cadastro mestre)
└── Ciclo da Base Instalada
    ├── Cliente
    ├── Localidade   ← vínculo operacional
    ├── Projeto
    ├── Contrato/Aditivo
    └── Ativo
```

## Por que Localidade pertence ao Cliente

A Localidade é uma unidade física **do cliente** — uma loja, filial, CD, escritório. Ela existe independentemente de qual projeto ou contrato está vigente nela. O mesmo endereço pode receber equipamentos de vários projetos e contratos diferentes ao longo do tempo.

**Localidade ≠ endereço de entrega de um contrato.** É a localização física permanente do cliente.

## Por que o Ativo não pertence fixo à Localidade

O Ativo (notebook, impressora, scanner) é um bem corporativo do outsourcing. Ele pode ser:
- Instalado em uma localidade
- Devolvido
- Substituído por outro
- Realocado para outra localidade / cliente / projeto

A **localização operacional atual** do ativo é determinada pelo **Ciclo ativo** que o referencia.

## Ciclo como vínculo operacional

O Ciclo da Base Instalada é o registro operacional que responde:
> "Este ativo está alocado em qual cliente, projeto, contrato e localidade, desde quando?"

```
Ciclo = {
  ativo_id,          ← o equipamento
  cliente_id,        ← para quem está alocado
  projeto_id,        ← em qual projeto
  contrato_id,       ← sob qual contrato
  localidade_id,     ← em qual unidade física   ← NOVO (Lote 3H)
  status,            ← PENDENTE/EM_IMPLANTACAO/ATIVO/EM_PROCESSO_DEVOLUCAO/...
  situacao,          ← ATIVO (em uso) ou ENCERRADO
}
```

## Regras de BU

- Localidade **obrigatoriamente** pertence a uma BU
- Localidade **obrigatoriamente** pertence a um Cliente
- Cliente da localidade deve pertencer à **mesma BU**
- Ciclo com localidade: localidade deve ser da **mesma BU e mesmo cliente** do ciclo
- Não é possível usar localidade de outra BU ou de outro cliente

## Regras de PROJECT_RESTRICTED

Para a **tela de Localidades geral** (`/localidades`):
- `GLOBAL_BU`: vê todas as localidades da BU ativa
- `PROJECT_RESTRICTED`: vê apenas localidades de clientes vinculados aos projetos autorizados (via `cliente_projetos`)

Para o **formulário de ciclo**:
- Dropdown de localidade é filtrado pelo cliente selecionado
- Só aparece localidades daquele cliente na BU ativa

## Campos da Localidade

| Campo | Tipo | Obrigatório | Descrição |
|---|---|---|---|
| `business_unit_id` | FK | Sim | BU dona da localidade |
| `cliente_id` | FK | Sim | Cliente dono da localidade |
| `nome` | VARCHAR(255) | Sim | Nome da unidade |
| `codigo_localidade` | VARCHAR(50) | Não | Código único por cliente (ex: SP-001) |
| `tipo_localidade` | ENUM | Sim | MATRIZ/FILIAL/CD/LOJA/ESCRITORIO/UNIDADE/OUTRO |
| `cnpj_unidade` | VARCHAR(18) | Não | CNPJ da unidade (sem formatação no BD) |
| `endereco` | VARCHAR(255) | Não | Logradouro |
| `cep` | VARCHAR(9) | Não | CEP (sem formatação no BD) |
| `cidade` | VARCHAR(100) | Não | |
| `estado` | VARCHAR(2) | Não | UF |
| `responsavel_nome` | VARCHAR(150) | Não | Contato da localidade |
| `responsavel_email` | VARCHAR(150) | Não | |
| `responsavel_telefone` | VARCHAR(20) | Não | Sem formatação no BD |
| `status` | ENUM | Sim | ATIVO / INATIVO |

## Uso em Outsourcing

### Impressoras
```
Impressora HP A4  ← Ativo
  ↳ Ciclo atual → Cliente ATACADÃO / Contrato CTR-001 / Localidade Loja Guarulhos SP-GRU-001
  ↳ Ciclo anterior → Cliente ATACADÃO / Contrato CTR-001 / Localidade Loja Santo André
  (retirada e substituída)
```

### Notebooks / DaaS
```
Notebook Dell 15"  ← Ativo
  ↳ Ciclo 1 → Projeto Alpha / Localidade Escritório Central
  ↳ Ciclo 2 (após devolução) → Projeto Beta / Localidade Filial Sul
```

### Scanners
- Mesmo modelo de ciclo
- Localidade informa onde o scanner está fisicamente instalado

## Endpoints

| Rota | Método | Permissão | Descrição |
|---|---|---|---|
| `/v1/localidades` | GET | `localidades.read` | Lista paginada com filtros |
| `/v1/localidades/:id` | GET | `localidades.read` | Detalhe |
| `/v1/localidades` | POST | `localidades.create` | Criar |
| `/v1/localidades/:id` | PUT/PATCH | `localidades.update` | Atualizar |
| `/v1/localidades/:id` | DELETE | `localidades.delete` | Inativar (soft delete) |
| `/v1/lookups/localidades?cliente_id=X` | GET | `localidades.read` | Lookup para dropdown |

## Permissões

| Perfil | can_create | can_read | can_update | can_delete |
|---|---|---|---|---|
| Administrador | ✅ | ✅ | ✅ | ✅ |
| Operador | ✅ | ✅ | ✅ | ❌ |
| Visualizador | ❌ | ✅ | ❌ | ❌ |

## Base Instalada — impacto

### Filtro de localidade
- Tela geral: aparece quando um cliente está selecionado
- Tela por projeto: aparece quando um cliente dos clientes do projeto está selecionado

### Formulário de ciclo
- Campo `Localidade` (select) aparece quando cliente está selecionado
- Lista localidades do cliente via `/v1/lookups/localidades?cliente_id=X`
- Mensagem amigável se cliente não tiver localidades cadastradas
- O campo de texto livre "Localização" (`localizacao`) foi removido do formulário de criação/edição; os dados legados continuam sendo preservados no banco e exibidos como fallback no painel de detalhes

### Endpoint de lookup
`GET /v1/lookups/localidades?cliente_id=X[&search=Y]`
- `cliente_id` é obrigatório
- Retorna `{ id, label, meta: { cidade, estado, tipo } }`
- Retorna apenas localidades ativas (`status = ATIVO`) do cliente e da BU ativa

## Importação futura

Template esperado:
```csv
cliente_cnpj,codigo_localidade,nome,tipo,cnpj_unidade,endereco,numero,complemento,bairro,cidade,estado,cep,responsavel_nome,responsavel_email,responsavel_telefone,status
```

## Pendências futuras

- [ ] Aba "Localidades" no detalhe do Cliente
- [ ] Obrigatoriedade de localidade por configuração
- [ ] Múltiplas localidades em um ciclo (uso futuro)
- [ ] Relatório de localidades por projeto
