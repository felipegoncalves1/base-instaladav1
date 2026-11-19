# Backend — Testes de Integração

## Visão geral

Os testes de integração do backend operam diretamente no banco de dados MySQL de desenvolvimento (`.env.test`). Eles validam o comportamento real dos services e controllers, incluindo FK constraints, lógica de negócio e trilha de auditoria.

## Pré-requisitos

| Requisito | Detalhe |
|---|---|
| VPN ativa | O banco de desenvolvimento é acessível apenas via VPN corporativa |
| `.env.test` configurado | Variáveis `DB_HOST`, `DB_USER`, `DB_PASS`, `DB_NAME` apontando para o banco de teste |
| Migration C4 aplicada | `npm run db:migrate` deve ter rodado a migration `ciclo_status_history` |

## Executando os testes

```bash
# Apenas testes unitários (sem banco)
npm --prefix backend run test:unit

# Testes de integração (requer banco)
npm --prefix backend run test:integration

# Todos os testes
npm --prefix backend test
```

Os testes de integração rodam com `--runInBand` (sequencial) para evitar conflitos de dados entre suites paralelas.

## Estrutura

```
backend/
  src/tests/        ← Testes unitários (sem banco, sem I/O)
  tests/            ← Testes de integração (com banco)
    helpers/
      waitForDatabase.ts   ← Helper de espera pela DB
    *.test.ts        ← Suites de integração
```

## Padrões obrigatórios

### buildFixture — pre-cleanup

Todo `buildFixture` deve fazer um pre-cleanup dos dados de teste antes de inserir, para garantir idempotência mesmo que o `afterAll` não tenha rodado na execução anterior:

```typescript
async function buildFixture(prefix: string): Promise<Fixture> {
  // 1. Pre-cleanup de dados órfãos
  const stale = await db('business_units').whereIn('code', [`XXBU${prefix}`]).select('id');
  if (stale.length > 0) {
    const ids = stale.map((r: any) => r.id);
    await db('ciclo_status_history').whereIn('ciclo_id',
      db('base_instalada_ciclos').whereIn('business_unit_id', ids).select('id')
    ).del().catch(() => {});
    await db('base_instalada_ciclos').whereIn('business_unit_id', ids).del().catch(() => {});
    // ... demais tabelas ...
    await db('business_units').whereIn('id', ids).del().catch(() => {});
  }
  // 2. Inserção normal dos dados
  // ...
}
```

### destroyFixture — ordem de deleção

Por causa das FK constraints introduzidas no C4, a ordem de deleção deve ser:

```
1. audit_logs (onde entity = 'base_instalada_ciclos')
2. ciclo_status_history  ← FK para base_instalada_ciclos (C4)
3. base_instalada_ciclos
4. cliente_contratos, cliente_projetos
5. contratos, clientes, projetos
6. ativos, modelos_ativo, tipos_ativo, tecnologias, fabricantes
7. business_units
```

### forceStatus — mudança de status sem state machine

Para simular mudanças de status nos fixtures de teste sem passar pela máquina de estados (o que causaria rejeição), use o helper `forceStatus`:

```typescript
async function forceStatus(cicloId: number, fromStatus: string, toStatus: string, actorId: number): Promise<void> {
  await db('base_instalada_ciclos').where('id', cicloId).update({
    status: toStatus,
    situacao: ['CANCELADO', 'ENCERRADO', 'INATIVO'].includes(toStatus) ? 'ENCERRADO' : 'ATIVO',
  });
  await db('audit_logs').insert({
    actor_user_id: actorId,
    business_unit_id: null,
    action: 'edicao_ciclo',
    entity: 'base_instalada_ciclos',
    record_id: cicloId,
    result: 'SUCCESS',
    old_values: JSON.stringify({ status: fromStatus }),
    new_values: JSON.stringify({ status: toStatus }),
    created_at: new Date(),
  }).catch(() => {});
}
```

**Nunca use** `BaseInstaladaService.updateCiclo({ status: X })` nos fixtures — desde o C4, qualquer mudança direta de status via `updateCiclo` é bloqueada. Use `forceStatus` para setup e `transicionarStatusCiclo` para testar o fluxo real.

### waitForDatabase

Para suites que precisam garantir conectividade antes de rodar:

```typescript
import { waitForDatabase } from './helpers/waitForDatabase';

beforeAll(async () => {
  await waitForDatabase(); // lança se DB não responder em 30s
  f = await buildFixture('XXX');
});
```

## Problemas comuns

| Erro | Causa | Solução |
|---|---|---|
| `Duplicate entry 'XXBU' for key 'business_units_code_unique'` | `afterAll` não rodou na execução anterior | Pre-cleanup em `buildFixture` |
| `Cannot delete or update a parent row: a foreign key constraint fails (ciclo_status_history)` | C4 adicionou FK de `ciclo_status_history` → `base_instalada_ciclos` | Deletar `ciclo_status_history` antes de `base_instalada_ciclos` em `destroyFixture` |
| `Transição de status inválida` em `beforeAll` | `updateCiclo({status: X})` bloqueado pela state machine C4 | Substituir por `forceStatus` |
| `ECONNREFUSED` / timeout | VPN desconectada ou `.env.test` incorreto | Reconectar VPN; verificar variáveis de ambiente |

## Isolamento de dados

Cada suite usa um prefixo único (ex: `'TLAC'`, `'TLEV'`) para gerar códigos de BU e outros identificadores. Isso garante que suites paralelas não colidam. O `--runInBand` evita execução paralela no Jest, mas o isolamento por prefixo é uma camada adicional de segurança.

## Relação com C4 — Ciclo State Machine

A partir do C4, `base_instalada_ciclos` não aceita mudança de campo `status` via `updateCiclo`. Use:

- `BaseInstaladaService.transicionarStatusCiclo(...)` — fluxo real com validação
- `forceStatus(...)` — apenas em fixtures de teste, bypass direto no banco

A tabela `ciclo_status_history` registra cada transição com FK para o ciclo. Todo teardown deve limpar essa tabela antes de `base_instalada_ciclos`.
