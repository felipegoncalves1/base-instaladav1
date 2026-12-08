# Documentos Fiscais do Ciclo

Campos fiscais e anexos de documentos vinculados a cada ciclo da base instalada.

## Visão geral

Cada ciclo pode conter:
1. **Campos fiscais estruturados** na tabela `base_instalada_ciclos`
2. **Arquivos anexados** (NF PDF, XML, carta, comprovante, outros) via tabela `attachments`

Esses dados são opcionais — ciclos existentes não são impactados.

---

## Campos fiscais no ciclo

Colunas adicionadas em `base_instalada_ciclos`:

| Coluna                | Tipo         | Descrição                                 |
|-----------------------|--------------|-------------------------------------------|
| nf_saida              | varchar(30)  | Número da NF de saída                     |
| nf_saida_serie        | varchar(5)   | Série da NF                               |
| filial_saida_id       | int FK       | `filiais.id` — filial emissora            |
| data_nf_saida         | date         | Data de emissão da NF                     |
| chave_acesso_nf_saida | char(44)     | Chave de acesso NFe (44 dígitos numéricos)|
| observacao_fiscal     | text         | Observações fiscais livres                |

### Validação da chave de acesso

A `chave_acesso_nf_saida` deve conter exatamente **44 dígitos numéricos** (não-dígitos são removidos antes de contar). Validação aplicada tanto no `createCiclo` quanto no `updateCiclo`.

### Domain event

Quando campos fiscais são alterados via `updateCiclo`, é emitido o evento:

```
ciclo.dados_fiscais_alterados
```

Campos monitorados: `nf_saida`, `nf_saida_serie`, `filial_saida_id`, `data_nf_saida`, `chave_acesso_nf_saida`, `observacao_fiscal`.

---

## Sistema de anexos

### Tabela `attachments`

| Coluna           | Tipo        | Descrição                                       |
|------------------|-------------|-------------------------------------------------|
| id               | int PK AI   |                                                 |
| business_unit_id | int FK      | BU de quem fez o upload                         |
| entity_type      | enum        | `CICLO` (extensível para outros tipos)          |
| entity_id        | int         | ID da entidade (ex: `base_instalada_ciclos.id`) |
| category         | enum        | Ver categorias abaixo                           |
| original_name    | varchar(255)| Nome original do arquivo                        |
| storage_path     | varchar(512)| Caminho relativo em `UPLOAD_DIR`                |
| file_name        | varchar(255)| Nome salvo no disco (UUID + extensão)           |
| mime_type        | varchar(100)|                                                 |
| size_bytes       | int         |                                                 |
| checksum_sha256  | varchar(64) | SHA-256 do conteúdo                             |
| uploaded_by      | int FK      | `users.id`                                      |
| deleted_at       | timestamp   | Soft delete                                     |

### Categorias e MIMEs permitidos

| Categoria   | MIMEs aceitos                                                  |
|-------------|----------------------------------------------------------------|
| NF_XML      | `application/xml`, `text/xml`                                  |
| NF_PDF      | `application/pdf`                                              |
| CARTA       | `application/pdf`, `application/msword`, `application/vnd.openxmlformats-officedocument.wordprocessingml.document` |
| COMPROVANTE | `application/pdf`, `image/jpeg`, `image/png`, `image/webp`     |
| OUTRO       | `application/pdf`, `application/zip`, `image/jpeg`, `image/png`|

Tamanho máximo: **10 MB** por arquivo.

### Armazenamento

Implementado no .NET pela porta de armazenamento (`backend-dotnet/src/Shared/Techub.Core.Application/Storage/FileStorage.cs`) com o disco local (`Shared/Techub.Core.Api/Storage/LocalFileStorage.cs`):
- Backend padrão: **disco local** em `UPLOAD_DIR` (variável de ambiente; em desenvolvimento `backend-dotnet/uploads` — ADR-043)
- Subdiretório por entidade: `ciclo/<cicloId>/<uuid>.<ext>`
- Swappável para S3 no futuro (mesma interface)

### Endpoints REST

Base: `/api/v1/ciclos/:cicloId/attachments`

| Método | Rota                                    | Permissão              | Descrição                   |
|--------|-----------------------------------------|------------------------|-----------------------------|
| POST   | `/:cicloId/attachments`                 | base_instalada.can_create | Upload de arquivo (multipart/form-data) |
| GET    | `/:cicloId/attachments`                 | base_instalada.can_read   | Listar anexos do ciclo      |
| GET    | `/:cicloId/attachments/:attId/download` | base_instalada.can_read   | Download do arquivo         |
| DELETE | `/:cicloId/attachments/:attId`          | base_instalada.can_delete | Remover anexo (soft delete) |

#### Upload (`POST /:cicloId/attachments`)

Form-data fields:
- `file` — arquivo (obrigatório)
- `category` — categoria (obrigatório): `NF_XML`, `NF_PDF`, `CARTA`, `COMPROVANTE`, `OUTRO`

#### Listagem (`GET /:cicloId/attachments`)

Query params:
- `category` — filtrar por categoria (opcional)

Resposta inclui: `id`, `category`, `original_name`, `mime_type`, `size_bytes`, `uploaded_by_nome`, `created_at`.

### Isolamento BU

- Upload: valida que o ciclo pertence à BU do token
- Download: valida BU antes de servir o stream
- Delete: valida BU antes de fazer soft delete
- Não há endpoint público — todos os anexos passam por validação de acesso

---

## Reflexo no Dossiê

### DossieAtivo (`GET /v1/ativos/:id/dossie`)

A resposta inclui em cada ciclo:
- Campos fiscais: `nf_saida`, `nf_saida_serie`, `filial_saida_codigo`, `filial_saida_nome`, `data_nf_saida`, `chave_acesso_nf_saida`, `observacao_fiscal`
- Contagem de anexos: `total_anexos` (calculado via `AttachmentsService.countByEntity`)

### DossieContrato (`GET /v1/contratos/:id/dossie`)

A tabela de ciclos inclui colunas "NF Saída" e "Docs" (badge com contagem de anexos).

---

## Frontend

### Formulário de ciclo (BaseInstalada / BaseInstaladaProjeto)

Seção "Dados Fiscais" no formulário de criação/edição de ciclo:
- NF Saída + Série (lado a lado)
- Filial de Saída (`SearchableSelect` com lookup `/v1/lookups/filiais`)
- Data NF (date input)
- Chave de Acesso NFe (input `font-mono`, `maxLength=44`)
- Observação Fiscal (textarea)
- Informativo: "Anexos ficam disponíveis após criar o ciclo" (só na criação)

### DossieAtivo

O `CicloCard` exibe seção "Dados Fiscais" quando qualquer campo fiscal está preenchido ou há anexos:
- NF Saída / Série
- Filial (código — nome)
- Data NF (formatada dd/mm/aaaa)
- Chave de Acesso NFe (monoespaçado, break-all)
- Obs. Fiscal
- Badge azul com contagem de anexos

---

## Restrições desta fase (P2-C2)

- Integração com Protheus: **não implementada** neste lote
- S3/AWS: **não implementado** — FileStorageService usa disco local
- DANFE completo: **não implementado**
- Campos fiscais são todos opcionais — ciclos antigos não são impactados
