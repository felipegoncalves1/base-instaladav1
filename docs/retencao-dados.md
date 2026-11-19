# Política de Retenção de Dados

## Visão Geral

A política de retenção define por quanto tempo dados técnicos e de auditoria são mantidos no banco. Por padrão está **desabilitada** (`RETENTION_ENABLED=false`) — nenhum dado é excluído automaticamente.

A retenção é **sempre manual e sob demanda**: requer variável de ambiente ativa **e** confirmação explícita na linha de comando.

---

## Tabelas Elegíveis

Apenas dados técnicos/auditoria são elegíveis. **Dados operacionais nunca são excluídos.**

| Tabela                    | Padrão | Variável de Ambiente                  | Descrição                          |
|---------------------------|--------|---------------------------------------|------------------------------------|
| `audit_logs`              | 365 d  | `RETENTION_AUDIT_LOGS_DAYS`           | Trilha de auditoria de usuários    |
| `domain_events`           | 365 d  | `RETENTION_DOMAIN_EVENTS_DAYS`        | Eventos de domínio (negócio)       |
| `integration_logs`        | 180 d  | `RETENTION_INTEGRATION_LOGS_DAYS`     | Logs de importação/integração      |
| `webhook_deliveries`      | 30 d   | `RETENTION_WEBHOOK_DELIVERIES_DAYS`   | Entregas de webhook                |
| `webhook_delivery_attempts` | 30 d | `RETENTION_WEBHOOK_ATTEMPTS_DAYS`     | Tentativas de entrega webhook      |

### Tabelas NUNCA elegíveis

Os seguintes dados **jamais** passam pela retenção:

- `users`, `business_units`, `roles`, `permissions`, `role_permissions`
- `clientes`, `projetos`, `contratos`, `localidades`, `filiais`
- `ativos`, `base_instalada_ciclos`, `fabricantes`, `tecnologias`, `tipos_ativo`, `modelos_ativo`
- `integration_imports`, `escopo_contratado_itens`
- Qualquer configuração do sistema (SMTP, LDAP, segurança)

---

## Configuração no `.env`

```env
# Retenção de dados (desabilitada por padrão)
RETENTION_ENABLED=false

# Dias de retenção por tabela (defaults seguros)
RETENTION_AUDIT_LOGS_DAYS=365
RETENTION_DOMAIN_EVENTS_DAYS=365
RETENTION_INTEGRATION_LOGS_DAYS=180
RETENTION_WEBHOOK_DELIVERIES_DAYS=30
RETENTION_WEBHOOK_ATTEMPTS_DAYS=30

# Tamanho dos lotes de exclusão (padrão: 1000)
RETENTION_BATCH_SIZE=1000
```

> **Importante**: `RETENTION_ENABLED=false` (padrão) bloqueia completamente o `retention:apply`, mesmo com confirmação.

---

## Comandos

### Dry-run (leitura apenas)

Exibe contagens sem modificar nenhum dado:

```bash
npm --prefix backend run retention:dry-run
```

Saída de exemplo:

```
  ┌─────────────────────────────────────────────────────────────┐
  │  Tabela                    │  Dias  │  Corte             │  Elegíveis  │
  ├─────────────────────────────────────────────────────────────┤
  │  webhook_delivery_attempts  │   30   │  2026-05-20 09:00  │       1.234 │
  │  webhook_deliveries         │   30   │  2026-05-20 09:00  │         456 │
  │  integration_logs           │   90   │  2026-03-21 09:00  │      12.000 │
  │  domain_events              │  180   │  2025-12-21 09:00  │       8.500 │
  │  audit_logs                 │  365   │  2025-06-20 09:00  │      45.000 │
  └─────────────────────────────────────────────────────────────┘
```

### Aplicar retenção

Requer **dois** requisitos simultâneos:

1. `RETENTION_ENABLED=true` no `.env`
2. Flag `--confirm CONFIRMAR_RETENCAO` na linha de comando

```bash
npm --prefix backend run retention:apply -- --confirm CONFIRMAR_RETENCAO
```

**Nenhuma** dessas condições sozinha é suficiente. Isso previne execução acidental.

---

## Comportamento Técnico

- **Exclusão em lotes**: `RETENTION_BATCH_SIZE` registros por ciclo (padrão 1000; evita lock de tabela)
- **Por data de criação**: campo `created_at` em todas as tabelas elegíveis
- **Ordem de exclusão**: `webhook_delivery_attempts` antes de `webhook_deliveries` (segurança de FK futura)
- **Sem TRUNCATE**: nunca usado; apenas `DELETE ... WHERE id IN (...)`
- **Sem desabilitar FKs**: todas as constraints permanecem ativas
- **Sem execução automática**: não há cron, scheduler ou trigger — sempre manual

---

## Estimativa de Volume

Para estimar o volume antes de aplicar, use o dry-run com o banco em produção:

```bash
# Veja o tamanho atual das tabelas elegíveis
npm --prefix backend run db:performance-report
```

---

## Checklist antes de aplicar retenção

Antes de executar `retention:apply` em produção, confirme:

- [ ] Backup completo realizado (`npm --prefix backend run db:backup`)
- [ ] Dry-run executado e volumes revisados (`npm --prefix backend run retention:dry-run`)
- [ ] Volumes de exclusão estão dentro do esperado (sem surpresas)
- [ ] Janela de manutenção acordada com o time (evitar horário de pico)
- [ ] `RETENTION_ENABLED=true` definido no `.env` de forma temporária e controlada
- [ ] Confirmação explícita preparada: `--confirm CONFIRMAR_RETENCAO`
- [ ] Equipe ciente de que a operação é irreversível sem backup

---

## Integração com Backup

Recomendação antes de qualquer `retention:apply`:

```bash
# 1. Fazer backup completo
npm --prefix backend run db:backup

# 2. Verificar dry-run
npm --prefix backend run retention:dry-run

# 3. Aplicar (somente se volumes estiverem corretos)
npm --prefix backend run retention:apply -- --confirm CONFIRMAR_RETENCAO
```

Consulte [backup-restore.md](backup-restore.md) para detalhes do backup.
