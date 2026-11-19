# Eventos de Domínio — Gestão Base Instalada

## Diferença entre Auditoria e Evento de Domínio

| Aspecto | Auditoria (`audit_logs`) | Evento de Domínio (`domain_events`) |
|---|---|---|
| Pergunta | "Quem fez o quê?" | "O que aconteceu no negócio?" |
| Foco | Ação do usuário/sistema | Acontecimento do negócio |
| Granularidade | Técnica (actor, entity, old/new values) | Negocial (payload estruturado) |
| Destino futuro | Trilha de auditoria | Notificações, dossiês, integrações |
| Exemplo | `edicao_ciclo por Felipe às 10:00` | `ciclo.status_alterado: PENDENTE → ATIVO` |

**Auditoria e eventos coexistem — não se substituem.**

---

## Tabela `domain_events`

| Campo | Tipo | Descrição |
|---|---|---|
| `event_id` | UUID único | Identificador global do evento |
| `event_type` | VARCHAR(100) | Ex: `ciclo.status_alterado` |
| `aggregate_type` | VARCHAR(100) | Entidade principal: `ciclo`, `ativo`, etc. |
| `aggregate_id` | INT | ID da entidade |
| `business_unit_id` | FK nullable | BU do evento |
| `cliente_id` / `projeto_id` / etc. | FK nullable | Vínculos para consultas contextuais |
| `actor_user_id` | FK nullable | Quem causou o evento |
| `actor_type` | ENUM | USER / SYSTEM / INTEGRATION / JOB |
| `source` | ENUM | WEB_APP / API / SYSTEM_JOB / IMPORT / INTEGRATION |
| `correlation_id` | UUID nullable | Liga eventos de uma mesma operação |
| `causation_id` | UUID nullable | Event_id que causou este evento |
| `payload_json` | TEXT | Dados funcionais do evento |
| `metadata_json` | TEXT | Dados técnicos adicionais |
| `occurred_at` | TIMESTAMP | Momento real do acontecimento |
| `status` | ENUM | RECORDED / PROCESSED / IGNORED / ERROR |

---

## Lista inicial de eventos

### Ciclos (Base Instalada)
| Evento | Quando |
|---|---|
| `ciclo.criado` | Novo ciclo criado |
| `ciclo.alterado` | Ciclo editado (sem mudança de status) |
| `ciclo.status_alterado` | Status do ciclo mudou |
| `ciclo.localidade_alterada` | Localidade do ciclo mudou |
| `ciclo.encerrado` | Ciclo encerrado com status final |
| `ciclo.cancelado` | Ciclo cancelado/deletado |
| `ciclo.devolucao_iniciada` | Status → EM_PROCESSO_DEVOLUCAO |
| `ciclo.devolvido` | Status → DEVOLVIDO |
| `ciclo.troca_tecnica_iniciada` | Troca técnica habilitada e ciclo substituído definido |
| `ciclo.troca_tecnica_alterada` | Ciclo substituído alterado (troca técnica já estava ativa) |
| `ciclo.troca_tecnica_removida` | Troca técnica desativada (`troca_tecnica` voltou a falso) |
| `ciclo.dados_fiscais_alterados` | Campos fiscais do ciclo foram alterados (`nf_saida`, `nf_saida_serie`, `filial_saida_id`, `data_nf_saida`, `chave_acesso_nf_saida`, `observacao_fiscal`) |

### Ativos
| Evento | Quando |
|---|---|
| `ativo.criado` | Novo ativo cadastrado |
| `ativo.alterado` | Ativo editado |
| `ativo.modelo_alterado` | `modelo_id` do ativo foi alterado (re-deriva fabricante/tipo/tecnologia) |
| `ativo.codigo_terceiros_alterado` | `codigo_terceiros` do ativo foi alterado |
| `ativo.criado_pendente_por_integracao` | Ativo planejado criado por integração (`numero_serie = null`, `origem_integracao = 'ESCOPO_CONTRATADO'`) |

### Ciclos (Base Instalada) — por integração
| Evento | Quando |
|---|---|
| `ciclo.criado_pendente_por_integracao` | Ciclo PENDENTE criado por integração de Escopo Contratado |

### Modelos de Ativo (P2-C3)
| Evento | Quando |
|---|---|
| `modelo_ativo.criado` | Novo modelo de ativo cadastrado |
| `modelo_ativo.alterado` | Modelo de ativo editado (sem mudança de part_number ou codigo_terceiros) |
| `modelo_ativo.part_number_alterado` | `part_number` do modelo foi alterado |
| `modelo_ativo.codigo_terceiros_alterado` | `codigo_terceiros` do modelo foi alterado |

### Integrações — Escopo Contratado
| Evento | Quando |
|---|---|
| `integracao.escopo_contratado_recebido` | Lote recebido (antes do processamento) |
| `integracao.escopo_contratado_processado` | Lote processado sem erros |
| `integracao.escopo_contratado_processado_com_erros` | Lote com falhas parciais |
| `integracao.escopo_contratado_item_criado` | Item de escopo criado com sucesso |
| `integracao.escopo_contratado_item_atualizado` | Item de escopo atualizado (idempotência) |
| `integracao.escopo_contratado_item_rejeitado` | Item rejeitado por erro de validação |
| `integracao.escopo_contratado_ciclos_pendentes_criados` | Item com `ciclosCreated > 0` (resumo dos ciclos criados por item) |

### Cadastros Auxiliares — Código de Terceiros (P2-C3)
| Evento | Quando |
|---|---|
| `fabricante.codigo_terceiros_alterado` | `codigo_terceiros` do fabricante foi alterado |
| `tecnologia.codigo_terceiros_alterado` | `codigo_terceiros` da tecnologia foi alterada |
| `tipo_ativo.codigo_terceiros_alterado` | `codigo_terceiros` do tipo de ativo foi alterado |

### Localidades
| `localidade.criada` | Nova localidade criada |

### Projetos — Vínculos com Clientes
| Evento | Quando |
|---|---|
| `projeto.cliente_vinculado` | Um cliente foi associado a um projeto |
| `projeto.cliente_desvinculado` | Um cliente foi removido de um projeto |
| `projeto.clientes_sincronizados` | Sincronização completa de clientes de um projeto (create/update com clienteIds) |

### Usuários/Aprovação
| `usuario.aprovado` | Usuário aprovado administrativamente |
| `usuario.rejeitado` | Usuário rejeitado administrativamente |

---

## Payloads padrão

### `ciclo.status_alterado`
```json
{
  "cicloId": 123,
  "cicloCodigo": "BI-2026-000123",
  "ativoId": 55,
  "clienteId": 10,
  "projetoId": 20,
  "contratoId": 30,
  "localidadeId": 40,
  "statusAnterior": "PENDENTE",
  "statusNovo": "EM_IMPLANTACAO"
}
```

### `ciclo.troca_tecnica_iniciada`
```json
{
  "novoCicloId": 124,
  "novoCicloCodigo": "BI-2026-000124",
  "novoAtivoId": 56,
  "cicloSubstituidoId": 123,
  "clienteId": 10,
  "projetoId": 20,
  "contratoId": 30,
  "localidadeId": 40
}
```

### `ciclo.troca_tecnica_alterada`
```json
{
  "cicloId": 124,
  "cicloCodigo": "BI-2026-000124",
  "cicloSubstituidoAnteriorId": 123,
  "cicloSubstituidoNovoId": 125
}
```

### `ciclo.troca_tecnica_removida`
```json
{
  "cicloId": 124,
  "cicloCodigo": "BI-2026-000124",
  "cicloSubstituidoRemovidoId": 123
}
```

### `ativo.criado`
```json
{
  "ativoId": 55,
  "descricao": "Notebook Dell",
  "fabricanteId": 2,
  "modeloId": 8
}
```

### `projeto.cliente_vinculado`
```json
{
  "projetoId": 20,
  "clienteId": 10,
  "businessUnitId": 1,
  "actorUserId": 5
}
```

### `projeto.cliente_desvinculado`
```json
{
  "projetoId": 20,
  "clienteId": 10,
  "businessUnitId": 1,
  "actorUserId": 5
}
```

### `projeto.clientes_sincronizados`
```json
{
  "projetoId": 20,
  "clienteIdsAntes": [10],
  "clienteIdsDepois": [10, 15],
  "adicionados": [15],
  "removidos": [],
  "businessUnitId": 1,
  "actorUserId": 5
}
```

### `usuario.aprovado`
```json
{
  "userId": 100,
  "email": "user@empresa.com",
  "authType": "local",
  "roleId": 2,
  "buId": 1
}
```

---

## Segurança e escopo

- **BU ativa**: todos os endpoints filtram por `business_unit_id = buId`
- **GLOBAL_BU**: vê todos os eventos da BU
- **PROJECT_RESTRICTED**: vê apenas eventos com `projeto_id IN (allowedProjectIds)` ou `projeto_id IS NULL`
- **Permissão**: módulo `eventos_dominio.can_read` (Administrador apenas por padrão)
- **Cross-BU**: impossível — a listagem sempre filtra por `business_unit_id`

---

## Relação com Notificações (futuro)

Eventos registrados podem acionar regras de notificação. Exemplos:

| Evento | Possível notificação |
|---|---|
| `ciclo.status_alterado` (→ EM_PROCESSO_DEVOLUCAO) | Avisar gestor sobre início de devolução |
| `ciclo.encerrado` | Atualizar relatório do contrato |
| `usuario.aprovado` | Notificar usuário por e-mail |

---

## Relação com Dossiê do Ativo (futuro)

```
Dossiê do Ativo #55:
  ativo.criado                  2026-01-01
  ciclo.criado (ciclo 100)      2026-01-15 → Cliente ABC / Projeto Alpha / Localidade SP-001
  ciclo.status_alterado         2026-02-01 → ATIVO
  ciclo.localidade_alterada     2026-03-01 → Localidade SP-002
  ciclo.encerrado (DEVOLVIDO)   2026-12-31
```

---

## Relação com Integrações Futuras

Os campos `event_id`, `correlation_id`, `causation_id` e `payload_json` foram projetados para alimentar:

- **Integration Outbox** (tabela futura): eventos aguardando envio para fila
- **SQS / RabbitMQ**: mensagens de domínio para outros sistemas
- **n8n / webhooks**: triggers para automações
- **Lambda**: processamento serverless de eventos

**Nenhuma dessas integrações está implementada neste lote.** O sistema registra os eventos internamente, prontos para quando as integrações forem necessárias.

---

## Endpoints

| Rota | Método | Permissão | Descrição |
|---|---|---|---|
| `/v1/domain-events` | GET | `eventos_dominio.read` | Lista paginada |
| `/v1/domain-events/:id` | GET | `eventos_dominio.read` | Detalhe com payload |
| `/v1/domain-events/entity/:type/:id` | GET | `eventos_dominio.read` | Eventos de uma entidade |

---

## Como criar novos eventos

```typescript
// Dentro de qualquer service, após a operação:
const { DomainEventService } = await import('./DomainEventService');
await DomainEventService.recordEvent({
  eventType:     'minha_entidade.acao',   // snake_case com ponto
  aggregateType: 'minha_entidade',
  aggregateId:   id,
  businessUnitId: buId,
  clienteId:     clienteId ?? null,
  projetoId:     projetoId ?? null,
  actorUserId:   actorId,
  payload: { /* dados do negócio */ },
});
```

**Regras:**
- `eventType` em formato `entidade.verbo_passado` (ex: `ciclo.status_alterado`)
- Payload deve ter dados suficientes para reconstruir o evento sem consulta ao banco
- `recordEvent` nunca lança exceção — falha silenciosa com log
- Use `import()` dinâmico para evitar circular dependencies
