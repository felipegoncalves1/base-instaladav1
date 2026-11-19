# Guia de Seeds — Gestão Base Instalada

## Estratégia de seeds

O projeto possui dois tipos de seed:

| Arquivo | Tipo | Ambiente | Comportamento |
|---|---|---|---|
| `00_system_seed.ts` | Sistema | Qualquer | **SEGURO** — idempotente, nunca apaga dados |
| `initial_seed.ts` | Desenvolvimento | Apenas banco novo/local | **DESTRUTIVO** — apaga tudo antes de inserir |
| `20260528180000_operational_permissions_seed.ts` | Permissões operacionais | Qualquer | **SEGURO** — idempotente |
| `20260529100000_sample_operational_data.ts` | Dados de demo | Dev/homologação | Dados de exemplo para demonstração |

---

## Banco de dados novo (desenvolvimento local)

Use quando o banco está vazio ou pode ser recriado do zero:

```bash
# 1. Rodar migrations
node_modules/.bin/knex --knexfile knexfile.ts migrate:latest

# 2. Seed destrutivo (apenas em banco novo)
node_modules/.bin/knex --knexfile knexfile.ts seed:run --specific initial_seed.ts

# 3. Seed de permissões operacionais
node_modules/.bin/knex --knexfile knexfile.ts seed:run --specific 20260528180000_operational_permissions_seed.ts

# 4. (Opcional) Dados de demo
node_modules/.bin/knex --knexfile knexfile.ts seed:run --specific 20260529100000_sample_operational_data.ts
```

---

## Banco persistente (produção / homologação / dados reais)

Use apenas o seed idempotente — **nunca `initial_seed.ts`**:

```bash
# 1. Rodar migrations (sempre seguro)
node_modules/.bin/knex --knexfile knexfile.ts migrate:latest

# 2. Seed idempotente do sistema (roles, permissions, usuário admin se não existir)
node_modules/.bin/knex --knexfile knexfile.ts seed:run --specific 00_system_seed.ts

# 3. Seed de permissões operacionais (idempotente)
node_modules/.bin/knex --knexfile knexfile.ts seed:run --specific 20260528180000_operational_permissions_seed.ts
```

**O que `00_system_seed.ts` faz (e NÃO faz):**
- ✅ Cria roles que não existem
- ✅ Cria módulos/permissões que não existem
- ✅ Cria BU padrão se não existir
- ✅ Cria usuário admin se não existir
- ✅ Cria config SMTP se não existir
- ❌ **NUNCA** apaga dados existentes
- ❌ **NUNCA** sobrescreve usuários, BUs ou permissões customizadas

---

## Adicionar novo módulo em produção

```bash
# Adicionar permission e role_permissions para novo módulo
# 1. Atualizar 00_system_seed.ts (adicionar módulo em ALL_MODULES)
# 2. Rodar apenas o seed seguro
node_modules/.bin/knex --knexfile knexfile.ts seed:run --specific 00_system_seed.ts
```

---

## Credenciais padrão (apenas dev)

| Usuário | Login | Senha |
|---|---|---|
| Administrador Techub | admin | admin_password_123 |
| Master User | master | master_password_123 |

⚠️ **Altere as senhas antes de qualquer deploy em ambiente externo.**
