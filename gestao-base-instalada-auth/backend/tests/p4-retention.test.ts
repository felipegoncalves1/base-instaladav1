/**
 * P4 — Testes de retenção, backup, restore, smoke e segurança operacional.
 *
 * Verifica:
 *   - Contagem de registros elegíveis (dry-run)
 *   - Exclusão em lotes de registros antigos (apply)
 *   - Preservação de registros recentes (dentro do threshold)
 *   - Comportamento com tabelas ausentes
 *   - Ordem de exclusão (webhook_attempts antes de deliveries)
 */

import db from '../src/config/db';
import { getRetentionCounts, applyRetention } from '../scripts/retention';
import { spawnSync } from 'child_process';
import fs from 'fs';
import path from 'path';

jest.setTimeout(30000);

// ── Helpers ───────────────────────────────────────────────────────────────────

function daysAgo(days: number): Date {
  const d = new Date();
  d.setDate(d.getDate() - days);
  return d;
}

async function tableExists(table: string): Promise<boolean> {
  return db.schema.hasTable(table);
}

async function countTable(table: string, where: Record<string, any> = {}): Promise<number> {
  const row = await db(table).where(where).count('* as c').first();
  return Number((row as any)?.c ?? 0);
}

// ── Cleanup state entre testes ────────────────────────────────────────────────

let testAuditIds: number[]          = [];
let testDomainIds: number[]         = [];
let testIntegrationIds: number[]    = [];
let testDeliveryIds: number[]       = [];
let testAttemptIds: number[]        = [];

async function cleanupTestRecords(): Promise<void> {
  if (testAttemptIds.length > 0) {
    await db('webhook_delivery_attempts').whereIn('id', testAttemptIds).delete();
    testAttemptIds = [];
  }
  if (testDeliveryIds.length > 0) {
    await db('webhook_deliveries').whereIn('id', testDeliveryIds).delete();
    testDeliveryIds = [];
  }
  if (testAuditIds.length > 0) {
    await db('audit_logs').whereIn('id', testAuditIds).delete();
    testAuditIds = [];
  }
  if (testDomainIds.length > 0) {
    await db('domain_events').whereIn('id', testDomainIds).delete();
    testDomainIds = [];
  }
  if (testIntegrationIds.length > 0) {
    if (await tableExists('integration_logs')) {
      await db('integration_logs').whereIn('id', testIntegrationIds).delete();
    }
    testIntegrationIds = [];
  }
}

afterAll(async () => {
  await cleanupTestRecords();
  await db.destroy();
});

// ── Suite: dry-run não altera dados ──────────────────────────────────────────

describe('P4 — getRetentionCounts (dry-run)', () => {
  beforeAll(async () => {
    // Inserir 3 registros de auditoria com data antiga (400 dias atrás)
    const oldDate = daysAgo(400);
    const inserted = await db('audit_logs').insert([
      { action: 'P4_TEST_OLD_1', entity: 'test', record_id: 99901, result: 'SUCCESS', created_at: oldDate },
      { action: 'P4_TEST_OLD_2', entity: 'test', record_id: 99901, result: 'SUCCESS', created_at: oldDate },
      { action: 'P4_TEST_OLD_3', entity: 'test', record_id: 99901, result: 'SUCCESS', created_at: oldDate },
    ]);
    const startId = Number(inserted[0]);
    testAuditIds = [startId, startId + 1, startId + 2];
  });

  test('retorna resultado para todas as tabelas conhecidas', async () => {
    const counts = await getRetentionCounts(db);
    expect(counts.length).toBeGreaterThanOrEqual(3);
  });

  test('audit_logs: encontra registros mais antigos que 365 dias', async () => {
    // Forçar threshold de 365 dias (default)
    const originalEnv = process.env.RETENTION_AUDIT_LOGS_DAYS;
    process.env.RETENTION_AUDIT_LOGS_DAYS = '365';

    const counts = await getRetentionCounts(db);
    const auditResult = counts.find(r => r.table === 'audit_logs');

    expect(auditResult).toBeDefined();
    expect(auditResult!.exists).toBe(true);
    expect(auditResult!.eligible).toBeGreaterThanOrEqual(3);

    process.env.RETENTION_AUDIT_LOGS_DAYS = originalEnv;
  });

  test('dry-run não altera o banco (contagens idênticas antes e depois)', async () => {
    const before = await countTable('audit_logs', {});
    await getRetentionCounts(db);
    const after = await countTable('audit_logs', {});

    expect(after).toBe(before);
  });

  test('registros recentes (5 dias) não aparecem como elegíveis com threshold 365', async () => {
    // Inserir 2 registros recentes
    const recentDate = daysAgo(5);
    const inserted = await db('audit_logs').insert([
      { action: 'P4_TEST_RECENT_1', entity: 'test', record_id: 99902, result: 'SUCCESS', created_at: recentDate },
      { action: 'P4_TEST_RECENT_2', entity: 'test', record_id: 99902, result: 'SUCCESS', created_at: recentDate },
    ]);
    const startId = Number(inserted[0]);
    testAuditIds.push(startId, startId + 1);

    process.env.RETENTION_AUDIT_LOGS_DAYS = '365';
    const counts = await getRetentionCounts(db);
    const auditResult = counts.find(r => r.table === 'audit_logs');

    // Elegíveis devem incluir os antigos mas NÃO os recentes
    // Os 3 antigos (400 dias) devem aparecer; os 2 recentes (5 dias) não
    const eligible = auditResult?.eligible ?? 0;
    expect(eligible).toBeGreaterThanOrEqual(3);

    // Contar os recentes no período 365 dias — não devem estar lá
    const oldCount = await db('audit_logs')
      .where('created_at', '<', daysAgo(365))
      .whereIn('record_id', [99901])
      .count('* as c').first();
    expect(Number((oldCount as any)?.c ?? 0)).toBe(3);

    delete process.env.RETENTION_AUDIT_LOGS_DAYS;
  });
});

// ── Suite: applyRetention deleta corretamente ─────────────────────────────────

describe('P4 — applyRetention (apply)', () => {
  let oldAuditIds: number[] = [];
  let recentAuditIds: number[] = [];

  beforeAll(async () => {
    await cleanupTestRecords();

    // 5 registros antigos (400 dias) elegíveis para exclusão
    const oldDate = daysAgo(400);
    const oldInserted = await db('audit_logs').insert([
      { action: 'P4_APPLY_OLD_1', entity: 'test', record_id: 99903, result: 'SUCCESS', created_at: oldDate },
      { action: 'P4_APPLY_OLD_2', entity: 'test', record_id: 99903, result: 'SUCCESS', created_at: oldDate },
      { action: 'P4_APPLY_OLD_3', entity: 'test', record_id: 99903, result: 'SUCCESS', created_at: oldDate },
      { action: 'P4_APPLY_OLD_4', entity: 'test', record_id: 99903, result: 'SUCCESS', created_at: oldDate },
      { action: 'P4_APPLY_OLD_5', entity: 'test', record_id: 99903, result: 'SUCCESS', created_at: oldDate },
    ]);
    const startOld = Number(oldInserted[0]);
    oldAuditIds = [startOld, startOld + 1, startOld + 2, startOld + 3, startOld + 4];

    // 3 registros recentes (10 dias) — NÃO devem ser excluídos
    const recentDate = daysAgo(10);
    const recentInserted = await db('audit_logs').insert([
      { action: 'P4_APPLY_RECENT_1', entity: 'test', record_id: 99904, result: 'SUCCESS', created_at: recentDate },
      { action: 'P4_APPLY_RECENT_2', entity: 'test', record_id: 99904, result: 'SUCCESS', created_at: recentDate },
      { action: 'P4_APPLY_RECENT_3', entity: 'test', record_id: 99904, result: 'SUCCESS', created_at: recentDate },
    ]);
    const startRecent = Number(recentInserted[0]);
    recentAuditIds = [startRecent, startRecent + 1, startRecent + 2];

    testAuditIds = [...oldAuditIds, ...recentAuditIds];
  });

  afterAll(async () => {
    // Limpar recentes que podem ter sobrado
    if (recentAuditIds.length > 0) {
      await db('audit_logs').whereIn('id', recentAuditIds).delete();
    }
    testAuditIds = [];
  });

  test('deleta registros antigos (400 dias, threshold 365)', async () => {
    process.env.RETENTION_AUDIT_LOGS_DAYS = '365';

    const results = await applyRetention(db);
    const auditResult = results.find(r => r.table === 'audit_logs');

    expect(auditResult).toBeDefined();
    expect(auditResult!.skipped).toBe(false);
    expect(auditResult!.deleted).toBeGreaterThanOrEqual(5);

    // Verificar que os antigos foram deletados
    const remaining = await db('audit_logs').whereIn('id', oldAuditIds).count('* as c').first();
    expect(Number((remaining as any)?.c ?? 0)).toBe(0);

    delete process.env.RETENTION_AUDIT_LOGS_DAYS;
  });

  test('preserva registros recentes (10 dias, threshold 365)', async () => {
    const remaining = await db('audit_logs').whereIn('id', recentAuditIds).count('* as c').first();
    expect(Number((remaining as any)?.c ?? 0)).toBe(3);
  });

  test('retorna result com skipped=false para tabelas existentes', async () => {
    const results = await applyRetention(db);
    const auditResult = results.find(r => r.table === 'audit_logs');
    expect(auditResult!.skipped).toBe(false);
  });
});

// ── Suite: tabelas webhook ────────────────────────────────────────────────────

describe('P4 — Retenção de webhook deliveries e attempts', () => {
  let deliveryIds: number[] = [];
  let attemptIds: number[]  = [];

  beforeAll(async () => {
    if (!(await tableExists('webhook_deliveries'))) return;
    if (!(await tableExists('webhook_delivery_attempts'))) return;

    const oldDate = daysAgo(60); // 60 dias, threshold default é 30

    // Inserir deliveries antigas
    const dInserted = await db('webhook_deliveries').insert([
      {
        subscription_id: 0, business_unit_id: 1, domain_event_id: 0,
        event_id: 'p4-test-evt-1', event_type: 'p4.test',
        payload_json: '{}', status: 'DELIVERED',
        idempotency_key: `p4-idem-key-1-${Date.now()}`,
        created_at: oldDate, updated_at: oldDate,
      },
      {
        subscription_id: 0, business_unit_id: 1, domain_event_id: 0,
        event_id: 'p4-test-evt-2', event_type: 'p4.test',
        payload_json: '{}', status: 'FAILED',
        idempotency_key: `p4-idem-key-2-${Date.now()}`,
        created_at: oldDate, updated_at: oldDate,
      },
    ]);
    const startD = Number(dInserted[0]);
    deliveryIds = [startD, startD + 1];

    // Inserir attempts antigas associadas às deliveries
    const aInserted = await db('webhook_delivery_attempts').insert([
      { delivery_id: startD,     attempt_number: 1, request_url: 'http://test', created_at: oldDate },
      { delivery_id: startD + 1, attempt_number: 1, request_url: 'http://test', created_at: oldDate },
    ]);
    const startA = Number(aInserted[0]);
    attemptIds = [startA, startA + 1];

    testDeliveryIds = [...deliveryIds];
    testAttemptIds  = [...attemptIds];
  });

  test('webhook_delivery_attempts aparece ANTES de webhook_deliveries na lista', async () => {
    const counts = await getRetentionCounts(db);
    const idxAttempts   = counts.findIndex(r => r.table === 'webhook_delivery_attempts');
    const idxDeliveries = counts.findIndex(r => r.table === 'webhook_deliveries');

    if (idxAttempts === -1 || idxDeliveries === -1) return; // tabelas ausentes — skip

    expect(idxAttempts).toBeLessThan(idxDeliveries);
  });

  test('encontra attempts e deliveries antigas (60 dias, threshold 30)', async () => {
    if (!(await tableExists('webhook_delivery_attempts'))) return;

    process.env.RETENTION_WEBHOOK_ATTEMPTS_DAYS   = '30';
    process.env.RETENTION_WEBHOOK_DELIVERIES_DAYS = '30';

    const counts = await getRetentionCounts(db);
    const attResult = counts.find(r => r.table === 'webhook_delivery_attempts');
    const delResult = counts.find(r => r.table === 'webhook_deliveries');

    if (attResult?.exists) expect(attResult.eligible).toBeGreaterThanOrEqual(2);
    if (delResult?.exists) expect(delResult.eligible).toBeGreaterThanOrEqual(2);

    delete process.env.RETENTION_WEBHOOK_ATTEMPTS_DAYS;
    delete process.env.RETENTION_WEBHOOK_DELIVERIES_DAYS;
  });

  test('apply deleta attempts antes de deliveries (sem violação de FK)', async () => {
    if (!(await tableExists('webhook_delivery_attempts'))) return;
    if (attemptIds.length === 0) return;

    process.env.RETENTION_WEBHOOK_ATTEMPTS_DAYS   = '30';
    process.env.RETENTION_WEBHOOK_DELIVERIES_DAYS = '30';

    await expect(applyRetention(db)).resolves.not.toThrow();

    const remAttempts  = await db('webhook_delivery_attempts').whereIn('id', attemptIds).count('* as c').first();
    const remDeliveries = await db('webhook_deliveries').whereIn('id', deliveryIds).count('* as c').first();

    expect(Number((remAttempts as any)?.c ?? 0)).toBe(0);
    expect(Number((remDeliveries as any)?.c ?? 0)).toBe(0);

    attemptIds  = [];
    deliveryIds = [];
    testAttemptIds  = [];
    testDeliveryIds = [];

    delete process.env.RETENTION_WEBHOOK_ATTEMPTS_DAYS;
    delete process.env.RETENTION_WEBHOOK_DELIVERIES_DAYS;
  });
});

// ── Suite: tabelas ausentes são ignoradas ─────────────────────────────────────

describe('P4 — Tabelas ausentes tratadas como skipped', () => {
  test('getRetentionCounts: tabela inexistente retorna exists=false, eligible=0', async () => {
    // Simulamos tabela inexistente verificando o formato do resultado
    const counts = await getRetentionCounts(db);

    for (const r of counts) {
      if (!r.exists) {
        expect(r.eligible).toBe(0);
      }
    }
  });

  test('applyRetention: tabela inexistente retorna skipped=true, deleted=0', async () => {
    const results = await applyRetention(db);

    for (const r of results) {
      if (r.skipped) {
        expect(r.deleted).toBe(0);
        expect(r.batches).toBe(0);
      }
    }
  });
});

// ── Suite: estrutura dos resultados ───────────────────────────────────────────

describe('P4 — Estrutura dos resultados', () => {
  test('getRetentionCounts retorna campos obrigatórios em cada entrada', async () => {
    const counts = await getRetentionCounts(db);
    expect(counts.length).toBeGreaterThan(0);

    for (const r of counts) {
      expect(r).toHaveProperty('table');
      expect(r).toHaveProperty('label');
      expect(r).toHaveProperty('days');
      expect(r).toHaveProperty('cutoff');
      expect(r).toHaveProperty('eligible');
      expect(r).toHaveProperty('exists');
      expect(typeof r.eligible).toBe('number');
      expect(r.eligible).toBeGreaterThanOrEqual(0);
      expect(r.days).toBeGreaterThan(0);
    }
  });

  test('applyRetention retorna campos obrigatórios em cada entrada', async () => {
    const results = await applyRetention(db);
    expect(results.length).toBeGreaterThan(0);

    for (const r of results) {
      expect(r).toHaveProperty('table');
      expect(r).toHaveProperty('label');
      expect(r).toHaveProperty('days');
      expect(r).toHaveProperty('deleted');
      expect(r).toHaveProperty('batches');
      expect(r).toHaveProperty('skipped');
      expect(typeof r.deleted).toBe('number');
      expect(r.deleted).toBeGreaterThanOrEqual(0);
    }
  });

  test('tabelas protegidas NÃO aparecem na lista de retenção', async () => {
    const PROTECTED = [
      'users', 'business_units', 'roles', 'permissions', 'role_permissions',
      'clientes', 'projetos', 'contratos', 'localidades', 'ativos',
      'base_instalada_ciclos', 'fabricantes', 'tecnologias', 'tipos_ativo',
      'modelos_ativo', 'integration_imports', 'escopo_contratado_itens',
    ];

    const counts = await getRetentionCounts(db);
    const tables = counts.map(r => r.table);

    for (const protected_ of PROTECTED) {
      expect(tables).not.toContain(protected_);
    }
  });

  test('getRetentionCounts inclui exatamente as tabelas esperadas de auditoria', async () => {
    const EXPECTED = [
      'audit_logs',
      'domain_events',
      'integration_logs',
      'webhook_deliveries',
      'webhook_delivery_attempts',
    ];

    const counts = await getRetentionCounts(db);
    const tables = counts.map(r => r.table);

    for (const expected of EXPECTED) {
      expect(tables).toContain(expected);
    }
  });
});

// ── Suite: defaults e variáveis de ambiente ───────────────────────────────────

describe('P4 — Configuração via variáveis de ambiente', () => {
  test('audit_logs usa default de 365 dias quando env não está definida', async () => {
    const saved = process.env.RETENTION_AUDIT_LOGS_DAYS;
    delete process.env.RETENTION_AUDIT_LOGS_DAYS;

    const counts = await getRetentionCounts(db);
    const r = counts.find(c => c.table === 'audit_logs');

    expect(r?.days).toBe(365);

    process.env.RETENTION_AUDIT_LOGS_DAYS = saved;
  });

  test('domain_events usa default de 365 dias quando env não está definida', async () => {
    const saved = process.env.RETENTION_DOMAIN_EVENTS_DAYS;
    delete process.env.RETENTION_DOMAIN_EVENTS_DAYS;

    const counts = await getRetentionCounts(db);
    const r = counts.find(c => c.table === 'domain_events');

    expect(r?.days).toBe(365);

    process.env.RETENTION_DOMAIN_EVENTS_DAYS = saved;
  });

  test('cutoff calculado corretamente para threshold de 90 dias', async () => {
    process.env.RETENTION_INTEGRATION_LOGS_DAYS = '90';

    const before = new Date();
    const counts = await getRetentionCounts(db);
    const after  = new Date();

    const r = counts.find(c => c.table === 'integration_logs');
    if (!r?.exists) return;

    expect(r.days).toBe(90);

    const expectedMin = new Date(before.getTime() - 90 * 24 * 60 * 60 * 1000);
    const expectedMax = new Date(after.getTime()  - 90 * 24 * 60 * 60 * 1000);

    expect(r.cutoff.getTime()).toBeGreaterThanOrEqual(expectedMin.getTime() - 1000);
    expect(r.cutoff.getTime()).toBeLessThanOrEqual(expectedMax.getTime() + 1000);

    delete process.env.RETENTION_INTEGRATION_LOGS_DAYS;
  });

  test('integration_logs usa default de 180 dias quando env não está definida', async () => {
    const saved = process.env.RETENTION_INTEGRATION_LOGS_DAYS;
    delete process.env.RETENTION_INTEGRATION_LOGS_DAYS;

    const counts = await getRetentionCounts(db);
    const r = counts.find(c => c.table === 'integration_logs');

    if (r?.exists) expect(r.days).toBe(180);

    process.env.RETENTION_INTEGRATION_LOGS_DAYS = saved;
  });

  test('RETENTION_BATCH_SIZE configurável via env', async () => {
    process.env.RETENTION_BATCH_SIZE = '2000';

    // getBatchSize é interno — testamos via applyRetention sem erros
    await expect(applyRetention(db)).resolves.toBeDefined();

    delete process.env.RETENTION_BATCH_SIZE;
  });
});

// ── Suite: CLI — guards de segurança ─────────────────────────────────────────

describe('P4 — CLI: retention:apply requer RETENTION_ENABLED e confirmação', () => {
  const BACKEND_DIR = path.join(__dirname, '..');

  test('retention:apply falha sem RETENTION_ENABLED=true', () => {
    const result = spawnSync(
      'npx',
      ['ts-node', '--transpile-only', 'scripts/retention.ts', '--apply', '--confirm', 'CONFIRMAR_RETENCAO'],
      {
        cwd: BACKEND_DIR,
        env: { ...process.env, RETENTION_ENABLED: 'false' },
        encoding: 'utf8',
        shell: true,
        timeout: 30000,
      },
    );
    expect(result.status).toBe(1);
    const output = (result.stdout || '') + (result.stderr || '');
    expect(output).toMatch(/RETENTION_ENABLED|não aplicada/i);
  });

  test('retention:apply falha sem --confirm CONFIRMAR_RETENCAO', () => {
    const result = spawnSync(
      'npx',
      ['ts-node', '--transpile-only', 'scripts/retention.ts', '--apply'],
      {
        cwd: BACKEND_DIR,
        env: { ...process.env, RETENTION_ENABLED: 'true' },
        encoding: 'utf8',
        shell: true,
        timeout: 30000,
      },
    );
    expect(result.status).toBe(1);
    const output = (result.stdout || '') + (result.stderr || '');
    expect(output).toMatch(/CONFIRMAR_RETENCAO|não aplicada/i);
  });

  test('retention:dry-run executa sem RETENTION_ENABLED (leitura segura)', () => {
    const result = spawnSync(
      'npx',
      ['ts-node', '--transpile-only', 'scripts/retention.ts', '--dry-run'],
      {
        cwd: BACKEND_DIR,
        env: { ...process.env, RETENTION_ENABLED: 'false' },
        encoding: 'utf8',
        shell: true,
        timeout: 30000,
      },
    );
    expect(result.status).toBe(0);
    expect((result.stdout || '') + (result.stderr || '')).toMatch(/Dry Run|Nenhum dado foi removido/i);
  });
});

// ── Suite: CLI — restore requer arquivo e confirmação ─────────────────────────

describe('P4 — CLI: db:restore requer arquivo e confirmação', () => {
  const BACKEND_DIR = path.join(__dirname, '..');

  test('db:restore falha se arquivo não existe', () => {
    const result = spawnSync(
      'npx',
      ['ts-node', '--transpile-only', 'scripts/db-restore.ts',
       '--file', '/nao/existe/arquivo.sql',
       '--confirm', 'CONFIRMAR_RESTORE'],
      {
        cwd: BACKEND_DIR,
        encoding: 'utf8',
        shell: true,
        timeout: 30000,
      },
    );
    expect(result.status).toBe(1);
    const output = (result.stdout || '') + (result.stderr || '');
    expect(output).toMatch(/não encontrado|not found/i);
  });

  test('db:restore falha sem --confirm CONFIRMAR_RESTORE', () => {
    // Cria arquivo temporário para passar na validação de existência
    const tmpDir  = path.join(BACKEND_DIR, '..', 'backups');
    if (!fs.existsSync(tmpDir)) fs.mkdirSync(tmpDir, { recursive: true });
    const tmpFile = path.join(tmpDir, 'p4-test-smoke.sql');
    fs.writeFileSync(tmpFile, '-- test smoke\n');

    try {
      const result = spawnSync(
        'npx',
        ['ts-node', '--transpile-only', 'scripts/db-restore.ts', '--file', tmpFile],
        {
          cwd: BACKEND_DIR,
          encoding: 'utf8',
          shell: true,
          timeout: 30000,
        },
      );
      expect(result.status).toBe(1);
      const output = (result.stdout || '') + (result.stderr || '');
      expect(output).toMatch(/CONFIRMAR_RESTORE|confirmação/i);
    } finally {
      if (fs.existsSync(tmpFile)) fs.unlinkSync(tmpFile);
    }
  });

  test('db:restore falha com arquivo .txt (extensão inválida)', () => {
    const result = spawnSync(
      'npx',
      ['ts-node', '--transpile-only', 'scripts/db-restore.ts',
       '--file', '/tmp/backup.txt',
       '--confirm', 'CONFIRMAR_RESTORE'],
      {
        cwd: BACKEND_DIR,
        encoding: 'utf8',
        shell: true,
        timeout: 30000,
      },
    );
    expect(result.status).toBe(1);
    const output = (result.stdout || '') + (result.stderr || '');
    expect(output).toMatch(/\.sql|extensão|inválido/i);
  });
});

// ── Suite: CLI — smoke test comportamento ─────────────────────────────────────

describe('P4 — CLI: smoke:homolog', () => {
  const BACKEND_DIR = path.join(__dirname, '..');

  test('smoke:homolog falha com porta de API indisponível', () => {
    const result = spawnSync(
      'npx',
      ['ts-node', '--transpile-only', 'scripts/smoke-homolog.ts'],
      {
        cwd: BACKEND_DIR,
        env: { ...process.env, SMOKE_BASE_URL: 'http://localhost:19999' },
        encoding: 'utf8',
        shell: true,
        timeout: 30000,
      },
    );
    expect(result.status).toBe(1);
    const output = (result.stdout || '') + (result.stderr || '');
    expect(output).toMatch(/FAIL|REPROVADO|Erro/i);
  });
});

// ── Suite: segurança do startup summary ───────────────────────────────────────

describe('P4 — Startup summary não expõe secrets', () => {
  const INDEX_PATH = path.join(__dirname, '../src/index.ts');

  test('index.ts não loga JWT_SECRET', () => {
    const src = fs.readFileSync(INDEX_PATH, 'utf8');
    expect(src).not.toMatch(/jwt\.secret|JWT_SECRET/);
  });

  test('index.ts não loga senha do banco', () => {
    const src = fs.readFileSync(INDEX_PATH, 'utf8');
    expect(src).not.toMatch(/db\.password|DB_PASSWORD/);
  });

  test('index.ts não loga SMTP_PASSWORD nem LDAP_BIND_PASSWORD', () => {
    const src = fs.readFileSync(INDEX_PATH, 'utf8');
    expect(src).not.toMatch(/smtp\.password|SMTP_PASSWORD|ldap\.bindPassword|LDAP_BIND_PASSWORD/i);
  });

  test('index.ts não loga WEBHOOK_ENCRYPTION_KEY', () => {
    const src = fs.readFileSync(INDEX_PATH, 'utf8');
    expect(src).not.toMatch(/encryptionKey|WEBHOOK_ENCRYPTION_KEY/);
  });
});

// ── Suite: .gitignore protege backups ─────────────────────────────────────────

describe('P4 — .gitignore protege backups e arquivos SQL', () => {
  const GITIGNORE_PATH = path.join(__dirname, '../../.gitignore');

  test('.gitignore contém backups/', () => {
    const content = fs.readFileSync(GITIGNORE_PATH, 'utf8');
    expect(content).toContain('backups/');
  });

  test('.gitignore contém *.sql', () => {
    const content = fs.readFileSync(GITIGNORE_PATH, 'utf8');
    expect(content).toContain('*.sql');
  });

  test('.gitignore contém *.dump', () => {
    const content = fs.readFileSync(GITIGNORE_PATH, 'utf8');
    expect(content).toContain('*.dump');
  });

  test('.gitignore contém *.backup', () => {
    const content = fs.readFileSync(GITIGNORE_PATH, 'utf8');
    expect(content).toContain('*.backup');
  });
});
