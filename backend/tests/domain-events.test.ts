/**
 * domain-events.test.ts
 * Tests for DomainEventService
 */
import db from '../src/config/db';
import { DomainEventService } from '../src/services/DomainEventService';

jest.setTimeout(20000);

let buId: number;
let projetoId: number;

beforeAll(async () => {
  const stale = await db('business_units').where({ code: 'DE_TST1' }).select('id');
  if (stale.length) {
    await db('domain_events').whereIn('business_unit_id', stale.map((r: any) => r.id)).del().catch(() => {});
    await db('projetos').whereIn('business_unit_id', stale.map((r: any) => r.id)).del().catch(() => {});
    await db('business_units').whereIn('id', stale.map((r: any) => r.id)).del().catch(() => {});
  }
  [buId]      = await db('business_units').insert({ name: 'DE Test BU', code: 'DE_TST1' });
  [projetoId] = await db('projetos').insert({ nome_projeto: 'DE Proj', codigo_projeto: 'DEP-001', business_unit_id: buId, status: 'ATIVO' });
});

afterAll(async () => {
  await db('domain_events').where({ business_unit_id: buId }).del().catch(() => {});
  await db('projetos').where({ id: projetoId }).del().catch(() => {});
  await db('business_units').where({ id: buId }).del().catch(() => {});
  await db.destroy();
});

// ─── recordEvent ─────────────────────────────────────────────────────────────

describe('DomainEventService.recordEvent', () => {
  test('cria evento com event_id único (UUID)', async () => {
    const eventId = await DomainEventService.recordEvent({
      eventType: 'ciclo.criado', aggregateType: 'ciclo', aggregateId: 1,
      businessUnitId: buId, payload: { test: true },
    });
    expect(eventId).not.toBeNull();
    expect(typeof eventId).toBe('string');
    expect(eventId!.length).toBe(36); // UUID length
  });

  test('armazena corretamente no banco', async () => {
    const eventId = await DomainEventService.recordEvent({
      eventType: 'ativo.criado', aggregateType: 'ativo', aggregateId: 55,
      businessUnitId: buId, actorUserId: 1, actorType: 'USER', source: 'WEB_APP',
      payload: { ativoId: 55, descricao: 'Notebook' },
    });
    const row = await db('domain_events').where({ event_id: eventId }).first();
    expect(row).toBeDefined();
    expect(row.event_type).toBe('ativo.criado');
    expect(row.aggregate_type).toBe('ativo');
    expect(row.aggregate_id).toBe(55);
    expect(row.status).toBe('RECORDED');
    // payload_json stores the full canonical envelope; business data is under .data
    expect(JSON.parse(row.payload_json).data).toMatchObject({ ativoId: 55 });
  });

  test('nunca lança exceção (graceful failure)', async () => {
    // Even with invalid data, should not throw
    const result = await DomainEventService.recordEvent({
      eventType: 'test.event', aggregateType: 'test', businessUnitId: buId,
    });
    // Returns eventId or null — must not throw
    expect(typeof result === 'string' || result === null).toBe(true);
  });

  test('event_id é único entre chamadas', async () => {
    const id1 = await DomainEventService.recordEvent({ eventType: 'e1', aggregateType: 'test', businessUnitId: buId });
    const id2 = await DomainEventService.recordEvent({ eventType: 'e2', aggregateType: 'test', businessUnitId: buId });
    expect(id1).not.toBe(id2);
  });
});

// ─── listEvents ───────────────────────────────────────────────────────────────

describe('DomainEventService.listEvents', () => {
  beforeAll(async () => {
    await DomainEventService.recordEvent({ eventType: 'ciclo.criado', aggregateType: 'ciclo', aggregateId: 100, businessUnitId: buId, projetoId, cicloId: 100 });
    await DomainEventService.recordEvent({ eventType: 'ativo.criado', aggregateType: 'ativo', aggregateId: 200, businessUnitId: buId });
  });

  test('retorna eventos da BU — GLOBAL_BU (allowedProjectIds=null)', async () => {
    const result = await DomainEventService.listEvents(null, { businessUnitId: buId });
    expect(result.total).toBeGreaterThan(0);
    expect(result.data.every((e: any) => e.business_unit_id === buId)).toBe(true);
  });

  test('não vaza eventos de outra BU', async () => {
    const result = await DomainEventService.listEvents(null, { businessUnitId: buId + 9999 });
    expect(result.total).toBe(0);
  });

  test('PROJECT_RESTRICTED: retorna eventos de projeto autorizado', async () => {
    const result = await DomainEventService.listEvents([projetoId], { businessUnitId: buId });
    // Should include events with projeto_id = projetoId OR projeto_id IS NULL
    expect(result.data.length).toBeGreaterThan(0);
  });

  test('PROJECT_RESTRICTED sem projetos: retorna vazio', async () => {
    const result = await DomainEventService.listEvents([], { businessUnitId: buId });
    expect(result.total).toBe(0);
  });

  test('filtra por eventType', async () => {
    const result = await DomainEventService.listEvents(null, { businessUnitId: buId, eventType: 'ciclo.criado' });
    expect(result.data.every((e: any) => e.event_type.includes('ciclo.criado'))).toBe(true);
  });

  test('filtra por aggregateType', async () => {
    const result = await DomainEventService.listEvents(null, { businessUnitId: buId, aggregateType: 'ativo' });
    expect(result.data.every((e: any) => e.aggregate_type === 'ativo')).toBe(true);
  });

  test('paginação funciona', async () => {
    const result = await DomainEventService.listEvents(null, { businessUnitId: buId, pageSize: 2 });
    expect(result.data.length).toBeLessThanOrEqual(2);
    expect(typeof result.total).toBe('number');
    expect(result.page).toBe(1);
  });
});

// ─── getEventById ─────────────────────────────────────────────────────────────

describe('DomainEventService.getEventById', () => {
  test('retorna evento com payload completo', async () => {
    const eventId = await DomainEventService.recordEvent({
      eventType: 'contrato.criado', aggregateType: 'contrato', aggregateId: 300,
      businessUnitId: buId, payload: { contratoId: 300, numero: 'CTR-001' },
    });
    const row = await db('domain_events').where({ event_id: eventId }).first();
    const detail = await DomainEventService.getEventById(row.id);
    expect(detail).not.toBeNull();
    expect(detail!.payload_json).toContain('CTR-001');
  });

  test('retorna null para id inexistente', async () => {
    const result = await DomainEventService.getEventById(999999);
    expect(result).toBeNull();
  });
});

// ─── findEventsByAggregate ────────────────────────────────────────────────────

describe('DomainEventService.findEventsByAggregate', () => {
  test('retorna eventos do agregado', async () => {
    await DomainEventService.recordEvent({ eventType: 'ativo.alterado', aggregateType: 'ativo', aggregateId: 999, businessUnitId: buId });
    const events = await DomainEventService.findEventsByAggregate('ativo', 999, buId);
    expect(events.length).toBeGreaterThan(0);
    expect(events.every((e: any) => e.aggregate_type === 'ativo' && e.aggregate_id === 999)).toBe(true);
  });
});

// ─── markProcessed / markError ───────────────────────────────────────────────

describe('DomainEventService status management', () => {
  test('markProcessed atualiza status e processed_at', async () => {
    const eventId = await DomainEventService.recordEvent({ eventType: 'test.mark', aggregateType: 'test', businessUnitId: buId });
    await DomainEventService.markProcessed(eventId!);
    const row = await db('domain_events').where({ event_id: eventId }).first();
    expect(row.status).toBe('PROCESSED');
    expect(row.processed_at).not.toBeNull();
  });

  test('markError atualiza status e error_message', async () => {
    const eventId = await DomainEventService.recordEvent({ eventType: 'test.error', aggregateType: 'test', businessUnitId: buId });
    await DomainEventService.markError(eventId!, 'Integration failed');
    const row = await db('domain_events').where({ event_id: eventId }).first();
    expect(row.status).toBe('ERROR');
    expect(row.error_message).toContain('Integration failed');
  });
});
