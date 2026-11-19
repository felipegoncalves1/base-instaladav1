# Backup e Restore do Banco de Dados

## Visão Geral

Os scripts `db:backup` e `db:restore` fornecem um wrapper seguro sobre `mysqldump` e `mysql`, garantindo que a **senha do banco nunca seja exposta na linha de comando** (protege contra `ps aux`, logs de processo, histórico de shell).

---

## Armazenamento de Backups

Os backups são salvos em:

```
<raiz-do-projeto>/backups/base_instalada_YYYYMMDD_HHmmss.sql
```

Exemplo: `backups/base_instalada_20260619_143000.sql`

> **Importante**: o diretório `backups/` e arquivos `*.sql`, `*.dump`, `*.backup` estão no `.gitignore`. **Nunca versionar backups.**

---

## db:backup

### Pré-requisito

`mysqldump` no PATH do sistema:

```bash
mysqldump --version
# mysqldump  Ver 8.0.x ...
```

### Uso

```bash
# Backup completo (todas as tabelas)
npm --prefix backend run db:backup

# Apenas tabelas específicas
npm --prefix backend run db:backup -- --tables integration_logs domain_events audit_logs

# Apenas estrutura (sem dados)
npm --prefix backend run db:backup -- --no-data
```

### Saída de exemplo

```
╔══════════════════════════════════════════════════════════════╗
║           DB:BACKUP — Base Instalada Auth                    ║
╚══════════════════════════════════════════════════════════════╝

  Banco:     base_instalada_auth
  Host:      10.10.10.166:3306
  Usuário:   admin
  Destino:   /projeto/backups/base_instalada_20260619_143000.sql

  Iniciando mysqldump...
  ✅  Backup concluído em 3.2s
  Arquivo: base_instalada_20260619_143000.sql
  Tamanho: 45.7 MB
```

### Flags mysqldump utilizadas

| Flag | Motivo |
|------|--------|
| `--single-transaction` | Snapshot consistente sem lock de tabela (InnoDB) |
| `--routines` | Inclui stored procedures e funções |
| `--triggers` | Inclui triggers |
| `--set-gtid-purged=OFF` | Evita problemas ao restaurar em réplicas GTID |
| `--default-character-set=utf8mb4` | Preserva caracteres especiais |

### Segurança da senha

A senha é passada via variável de ambiente `MYSQL_PWD` no processo filho do mysqldump. Ela **nunca** aparece como argumento na linha de comando, não fica visível em `ps aux`, logs de processo ou histórico do shell.

---

## db:restore

### Pré-requisito

`mysql` (client) no PATH:

```bash
mysql --version
# mysql  Ver 8.0.x ...
```

### Checklist antes de restaurar

Antes de executar `db:restore` em produção, confirme:

- [ ] Backup novo tirado do estado atual (`npm --prefix backend run db:backup`) — em caso de engano, você poderá desfazer
- [ ] Arquivo de restore identificado e caminho anotado
- [ ] Janela de manutenção comunicada ao time (restore é destrutivo e requer downtime)
- [ ] Backend **parado** (evitar escrita concorrente durante a restauração)
- [ ] Credenciais de banco conferidas no `.env`
- [ ] Confirmação explícita preparada: `--confirm CONFIRMAR_RESTORE`

### Uso

```bash
# Argumento posicional (forma curta)
npm --prefix backend run db:restore -- backups/base_instalada_20260619_143000.sql --confirm CONFIRMAR_RESTORE

# Flag nomeada (forma explícita)
npm --prefix backend run db:restore -- \
  --file backups/base_instalada_20260619_143000.sql \
  --confirm CONFIRMAR_RESTORE
```

> **ATENÇÃO**: operação destrutiva. Os dados atuais do banco serão sobrescritos pelo conteúdo do arquivo.

### Validações executadas antes da restauração

1. `--confirm CONFIRMAR_RESTORE` presente na linha de comando
2. `--file` informado e com extensão `.sql`
3. Arquivo existe no disco
4. Arquivo não está vazio
5. `mysql` client disponível no PATH

Se qualquer validação falhar, o script aborta **sem tocar no banco**.

### Saída de exemplo

```
╔══════════════════════════════════════════════════════════════╗
║           DB:RESTORE — Base Instalada Auth                   ║
╚══════════════════════════════════════════════════════════════╝

  ⚠️  OPERAÇÃO DESTRUTIVA: os dados atuais do banco serão substituídos.
      Esta ação não pode ser desfeita.

  Banco:     base_instalada_auth
  Host:      10.10.10.166:3306
  Usuário:   admin
  Arquivo:   /projeto/backups/20260619_143000_base_instalada_auth.sql
  Tamanho:   45.7 MB

  Iniciando restauração...
  ✅  Restauração concluída em 12.4s
```

### Checklist após restaurar

- [ ] Execute as migrations pendentes: `npm --prefix backend run db:migrate`
- [ ] Reinicie o backend
- [ ] Verifique a saúde da API: `GET /api/health`
- [ ] Execute o smoke test: `npm --prefix backend run smoke:homolog`
- [ ] Confirme que usuários e permissões estão corretos
- [ ] Notifique o time que o sistema voltou ao ar

---

## Fluxo Recomendado

### Antes de aplicar retenção

```bash
# 1. Fazer backup
npm --prefix backend run db:backup

# 2. Verificar dry-run da retenção
npm --prefix backend run retention:dry-run

# 3. Aplicar retenção
npm --prefix backend run retention:apply -- --confirm CONFIRMAR_RETENCAO
```

### Antes de migração em produção

```bash
# 1. Backup completo
npm --prefix backend run db:backup

# 2. Aplicar migrações
npm --prefix backend run db:migrate

# 3. Em caso de problema, restaurar
npm --prefix backend run db:restore -- \
  --file backups/base_instalada_<YYYYMMDD_HHmmss>.sql \
  --confirm CONFIRMAR_RESTORE
```

### Backup seletivo de tabelas de auditoria

```bash
npm --prefix backend run db:backup -- \
  --tables audit_logs domain_events integration_logs
```

---

## Organização dos Backups

O diretório `backups/` não é versionado. Rotacionar manualmente ou via cron externo ao sistema:

```bash
# Listar backups por data
ls -lh backups/

# Remover backups com mais de 30 dias (exemplo Linux)
find backups/ -name "*.sql" -mtime +30 -delete
```

---

## Limitações

- O `mysqldump` lê o banco inteiro em memória por padrão — em produção com dezenas de GB, usar `--single-transaction` (já incluído) e garantir RAM suficiente
- Backups de bancos com dados de blob/attachment podem ser grandes — monitorar espaço em disco
- O script não faz compressão automática — comprimir manualmente com `gzip` se necessário
- Não há upload automático para S3/GCS — integrar via pipeline CI/CD externo se necessário
