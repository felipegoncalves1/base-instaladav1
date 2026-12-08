# Máquina de Estados do Ciclo (P2-C4)

> **Nota (B15 parte 2, 07/12/2026 — ADR-043):** a máquina de estados mudou no bloco B11 (ADR-038): igual à do OE, sem o legado Inativo, com Em movimentação; a regra vigente está em `backend-dotnet/src/Techub.BaseInstalada.Domain/Ciclos/CicloStateMachine.cs`. Este documento descreve a versão do Node e vale como histórico. Equivalências Node → .NET: [backend-dotnet/docs/mapa-node-dotnet.md](../backend-dotnet/docs/mapa-node-dotnet.md).

## Visão geral

Cada ciclo da base instalada possui um campo `status` controlado por uma máquina de estados formal. Alterações diretas via PATCH/PUT são bloqueadas — toda mudança de status passa obrigatoriamente pelo endpoint `POST /v1/base-instalada/:id/transicionar-status`.

---

## Status disponíveis

| Status | Label exibida | Terminal? |
|--------|--------------|-----------|
| `PENDENTE` | Pendente | Não |
| `EM_IMPLANTACAO` | Em implantação | Não |
| `ATIVO` | Ativo | Não |
| `EM_PROCESSO_DEVOLUCAO` | Em processo de devolução | Não |
| `DEVOLVIDO` | Devolvido | Não |
| `CANCELADO` | Cancelado | **Sim** |
| `ENCERRADO` | Encerrado | **Sim** |
| `INATIVO` | Inativo | Sim (legado) |

O campo `situacao` (ATIVO / ENCERRADO) é derivado automaticamente: statuses terminais (`CANCELADO`, `ENCERRADO`, `INATIVO`) resultam em `situacao = 'ENCERRADO'`; todos os demais em `situacao = 'ATIVO'`.

---

## Diagrama de transições

```
PENDENTE ──────────────► EM_IMPLANTACAO ──► PENDENTE (voltar)
    │                          │
    ├──────────────────────────┤
    │                          ▼
    ▼                        ATIVO ──────────► EM_PROCESSO_DEVOLUCAO ──► DEVOLVIDO
  CANCELADO ◄── PENDENTE        │                     │                       │
                               │                     └─► ATIVO (reverter)    │
                               └──────────────────────────────────────────────┤
                                                                               ▼
INATIVO (legado) ───────────────────────────────────────────────────────► ENCERRADO
```

### Mapa detalhado

| De | Para | Requer |
|----|------|--------|
| PENDENTE | EM_IMPLANTACAO | ativo_id, cliente_id, projeto_id |
| PENDENTE | ATIVO | ativo_id, cliente_id, projeto_id, localidade_id |
| PENDENTE | CANCELADO | motivo |
| EM_IMPLANTACAO | ATIVO | ativo_id, cliente_id, projeto_id, localidade_id |
| EM_IMPLANTACAO | PENDENTE | — |
| EM_IMPLANTACAO | CANCELADO | motivo |
| ATIVO | EM_PROCESSO_DEVOLUCAO | motivo |
| ATIVO | ENCERRADO | motivo |
| EM_PROCESSO_DEVOLUCAO | DEVOLVIDO | motivo |
| EM_PROCESSO_DEVOLUCAO | ATIVO | ativo_id, cliente_id, projeto_id, localidade_id |
| EM_PROCESSO_DEVOLUCAO | ENCERRADO | motivo |
| DEVOLVIDO | ENCERRADO | motivo |
| CANCELADO | — | (terminal) |
| ENCERRADO | — | (terminal) |
| INATIVO | ENCERRADO | motivo (caminho legado) |

**Nota:** `ATIVO → CANCELADO` **não** é permitido. Para cancelar um ciclo ativo é necessário passar por `EM_PROCESSO_DEVOLUCAO` ou `ENCERRADO`.

---

## Troca técnica

Quando `ciclo.troca_tecnica = true`, a transição para `ATIVO` exige que `ciclo_substituto_id` esteja preenchido.

---

## Campos complementares

Cada transição pode preencher campos adicionais automaticamente:

| Transição → | Campo preenchido |
|-------------|-----------------|
| → ATIVO | `data_ativacao` |
| → EM_IMPLANTACAO | `data_prevista_implantacao` (via payload) |
| → EM_PROCESSO_DEVOLUCAO | `data_solicitacao_devolucao`, `motivo_devolucao` |
| → DEVOLVIDO | `data_devolucao`, `motivo_devolucao` |
| → CANCELADO | `data_cancelamento`, `motivo_cancelamento`, `data_fim`, `situacao=ENCERRADO` |
| → ENCERRADO | `data_encerramento`, `motivo_encerramento`, `data_fim`, `situacao=ENCERRADO` |

Todos os ciclos existentes (`INATIVO` ou legados sem esses campos) continuam funcionando — os campos são nullable e somente exigidos na transição específica.

---

## Histórico de status

Toda transição é registrada na tabela `ciclo_status_history`:

```sql
ciclo_status_history (
  id, ciclo_id, business_unit_id,
  status_anterior, status_novo,
  motivo, justificativa,
  changed_by (→ users.id), changed_at,
  metadata (JSON)
)
```

### Endpoint de consulta

```
GET /v1/base-instalada/:id/status-history
Authorization: Bearer <token>
```

Retorna array ordenado por `changed_at DESC` com dados do usuário que realizou a mudança.

---

## Endpoints

### POST /v1/base-instalada/:id/transicionar-status

Executa uma transição de status.

**Body:**
```json
{
  "status": "EM_PROCESSO_DEVOLUCAO",
  "motivo": "Contrato encerrado pelo cliente",
  "justificativa": "Informações adicionais opcionais",
  "data_evento": "2026-06-09"
}
```

**Resposta 200:**
```json
{
  "data": {
    "id": 1,
    "status": "EM_PROCESSO_DEVOLUCAO",
    "situacao": "ATIVO",
    "proximas_transicoes": [
      { "status": "DEVOLVIDO", "label": "Devolvido", "enabled": false, "reason": "Requer motivo" },
      { "status": "ATIVO", "label": "Ativo", "enabled": true },
      { "status": "ENCERRADO", "label": "Encerrado", "enabled": false, "reason": "Requer motivo" }
    ]
  }
}
```

**Resposta 400 (transição inválida):**
```json
{ "message": "Transição inválida: ATIVO não pode ir para CANCELADO." }
```

### GET /v1/base-instalada/:id/proximas-transicoes

Retorna as transições disponíveis para o status atual do ciclo, incluindo quais estão habilitadas e por quê.

### GET /v1/base-instalada/:id/status-history

Retorna o histórico completo de mudanças de status do ciclo.

---

## Eventos de domínio emitidos

| Evento | Quando |
|--------|--------|
| `ciclo.status_alterado` | Toda transição bem-sucedida |
| `ciclo.ativado` | → ATIVO |
| `ciclo.devolucao_solicitada` | → EM_PROCESSO_DEVOLUCAO |
| `ciclo.devolvido` | → DEVOLVIDO |
| `ciclo.cancelado` | → CANCELADO |
| `ciclo.encerrado` | → ENCERRADO |
| `ciclo.transicao_rejeitada` | Transição inválida tentada |

---

## Frontend

### CicloActionsBar

Componente que exibe botões de ação disponíveis para o status atual. Usa `getLocalNextTransitions` (espelho frontend do mapa de transições) para renderização otimista. Oculto quando `situacao = 'ENCERRADO'` ou sem permissão `can_update`.

### StatusTransitionModal

Modal de confirmação que coleta motivo, justificativa e data do evento, depois chama `POST /transicionar-status`. Exibe aviso de irreversibilidade para ações de variante `danger` (CANCELADO).

---

## Migração (C4)

Origem: migration C4 do Knex (hoje parte da migration de base `InitialCreate` do .NET; a regra vigente é de `B11_MaquinaEstadosConferenciaAditivo`)

- Adiciona `ENCERRADO` ao enum `status` da tabela `base_instalada_ciclos`
- Adiciona 12 campos complementares nullable
- Cria tabela `ciclo_status_history`

Para aplicar (em `backend-dotnet/`, com a conexão só no processo):
```bash
dotnet ef database update --project src/Techub.BaseInstalada.Data --startup-project src/Techub.BaseInstalada.Data
```
