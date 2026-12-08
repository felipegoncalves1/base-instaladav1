# Política de retenção de dados técnicos (SQL Server)

> Reescrito na **B15 parte 2** (ADR-043). Substitui os comandos `retention:dry-run`/`retention:apply` do backend Node (desligado) pelo script
> T-SQL [`backend-dotnet/docs/retencao.sql`](../backend-dotnet/docs/retencao.sql). As variáveis `RETENTION_*` do `.env` do Node não são lidas pelo
> .NET: os prazos ficam no topo do script.

## O que o script faz

- **Por padrão só conta** (`@Executar = 0`): para cada tabela, o corte (hoje menos o prazo) e quantas linhas seriam apagadas. Nada é alterado.
- Com `@Executar = 1`, apaga **em lotes** (`@Lote`, padrão 1000), uma transação por lote, **sem TRUNCATE e sem desligar FK** — como o Node.
- Nunca toca em dados operacionais (empresas, usuários, clientes, projetos, contratos, ativos, ciclos, solicitações do OE, importações...).

| Tabela | Prazo padrão | Regra no .NET | Diferença em relação ao Node |
|---|---|---|---|
| `webhook_delivery_attempts` | 30 dias | Tentativas das entregas **finais** (DELIVERED, CANCELED) | O Node apagava todas as tentativas antigas |
| `webhook_deliveries` | 30 dias | Entregas **finais** (DELIVERED, CANCELED) sem tentativa restante | FAILED/DEAD_LETTER são as Pendências de integração (ABI-16) e PENDING/RETRY_SCHEDULED/IN_FLIGHT ainda vão ser enviadas: ficam |
| `integration_logs` | 180 dias | Todos os anteriores ao corte | Igual |
| `domain_events` | 365 dias | **Só contagem** | O Node apagava. No .NET é o outbox e a referência das respostas e lotes enviados ao OE (conciliação, estado diário) |
| `audit_logs` | 365 dias | **Só contagem** | O Node apagava. No .NET é a trilha que alimenta o "Histórico de alterações" das telas |
| `dead_letter_events` | — | Não existe no modelo do .NET | Opcional no Node |

**Decisão pendente:** a retenção de `domain_events` e `audit_logs` depende de definição de negócio (LGPD, auditoria, prazo de consulta do histórico
e das respostas ao OE). Até lá o script só informa o volume.

## Como rodar

1. Abra `backend-dotnet/docs/retencao.sql` no SSMS/Azure Data Studio conectado ao banco da Base Instalada (ou `sqlcmd -S <servidor> -E -d <banco>
   -i backend-dotnet\docs\retencao.sql`). Ajuste os prazos no topo, se a política aprovada for outra.
2. Rode como está (**só contagem**) e revise a tabela de resultado (`elegiveis`).
3. Faça um backup completo ([backup-restore.md](backup-restore.md)).
4. Troque `@Executar` para `1`, rode de novo e confira a coluna `apagadas`. Volte `@Executar` para `0` no arquivo.

Permissões: `SELECT` nas tabelas para contar; `DELETE` nas três tabelas técnicas para aplicar. Os horários gravados são o horário de parede de São
Paulo; o corte usa o relógio do servidor (com servidor em UTC, o corte anda até 3 horas — irrelevante para prazos em dias).

## Checklist antes de aplicar

- [ ] Política aprovada (prazos) e o ambiente certo (`SELECT DB_NAME()`).
- [ ] Backup completo feito e conferido (`RESTORE VERIFYONLY`).
- [ ] Contagem revisada; nenhuma entrega em FAILED/DEAD_LETTER esperando tratamento nas Pendências de integração que deveria ter sido resolvida antes.
- [ ] Execução fora do horário de pico (os lotes seguram bloqueios curtos nas tabelas de webhook).
