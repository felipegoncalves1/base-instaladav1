/**
 * DomainEventService — Unit tests
 *
 * Coverage targets:
 *   - maskSensitiveData  (pure, no DB)
 *   - buildEventPayload  (pure, no DB)
 *   - validateEvent      (catalog lookup, no DB)
 *   - recordEvent        (DB mock — success + failure paths)
 */

import { DomainEventService } from '../services/DomainEventService';
import { isKnownEventType, listEventTypes } from '../services/DomainEventCatalog';

// ─── DB mock ──────────────────────────────────────────────────────────────────

const dbChain: any = {
  where:    jest.fn().mockReturnThis(),
  insert:   jest.fn().mockResolvedValue([1]),
  first:    jest.fn(),
  select:   jest.fn().mockReturnThis(),
  orderBy:  jest.fn().mockReturnThis(),
  limit:    jest.fn().mockReturnThis(),
};

jest.mock('../config/db', () => {
  const fn: any = jest.fn(() => dbChain);
  return fn;
});

beforeEach(() => {
  jest.clearAllMocks();
  dbChain.insert.mockResolvedValue([1]);
});

// ─── maskSensitiveData ────────────────────────────────────────────────────────

describe('DomainEventService.maskSensitiveData', () => {
  it('redacts top-level sensitive keys', () => {
    const result = DomainEventService.maskSensitiveData({
      cicloId: 1,
      password: 'secret123',
      token: 'Bearer abc',
    });
    expect(result.cicloId).toBe(1);
    expect(result.password).toBe('***MASKED***');
    expect(result.token).toBe('***MASKED***');
  });

  it('redacts nested sensitive keys', () => {
    const result = DomainEventService.maskSensitiveData({
      ativo: { id: 55, secret: 'x', nome: 'NB' },
    });
    expect((result.ativo as any).id).toBe(55);
    expect((result.ativo as any).nome).toBe('NB');
    expect((result.ativo as any).secret).toBe('***MASKED***');
  });

  it('is case-insensitive for key names', () => {
    const result = DomainEventService.maskSensitiveData({ Authorization: 'token123' });
    expect(result.Authorization).toBe('***MASKED***');
  });

  it('preserves non-sensitive data unchanged', () => {
    const input = { cicloId: 10, status: 'ATIVO', ids: [1, 2, 3] };
    const result = DomainEventService.maskSensitiveData(input);
    expect(result).toEqual(input);
  });

  it('handles empty object', () => {
    expect(DomainEventService.maskSensitiveData({})).toEqual({});
  });

  it('redacts cookie and cookies', () => {
    const result = DomainEventService.maskSensitiveData({
      cookie: 'session=abc123',
      cookies: 'auth=xyz',
      id: 10,
    });
    expect(result.cookie).toBe('***MASKED***');
    expect(result.cookies).toBe('***MASKED***');
    expect(result.id).toBe(10);
  });
});

// ─── buildEventPayload ────────────────────────────────────────────────────────

describe('DomainEventService.buildEventPayload', () => {
  const base = {
    eventType: 'ciclo.status_alterado',
    aggregateType: 'ciclo',
    aggregateId: 123,
    businessUnitId: 1,
    actorUserId: 10,
    actorType: 'USER' as const,
    source: 'WEB_APP' as const,
    payload: { statusAnterior: 'PENDENTE', statusNovo: 'ATIVO' },
  };

  it('builds envelope with correct top-level fields', () => {
    const env = DomainEventService.buildEventPayload(base, 'evt-uuid-1');
    expect(env.eventId).toBe('evt-uuid-1');
    expect(env.eventType).toBe('ciclo.status_alterado');
    expect(env.schemaVersion).toBe('1.0');
    expect(env.sourceSystem).toBe('BASE_INSTALADA');
    expect(env.aggregate).toEqual({ type: 'ciclo', id: 123 });
  });

  it('maps businessUnitId to businessUnit object when businessUnit not provided', () => {
    const env = DomainEventService.buildEventPayload(base, 'evt-2');
    expect(env.businessUnit).toEqual({ id: 1, codigo: null, nome: null });
  });

  it('uses provided businessUnit object over businessUnitId', () => {
    const params = {
      ...base,
      businessUnit: { id: 1, codigo: 'TECNOSET', nome: 'TechHub' },
    };
    const env = DomainEventService.buildEventPayload(params, 'evt-3');
    expect(env.businessUnit).toEqual({ id: 1, codigo: 'TECNOSET', nome: 'TechHub' });
  });

  it('sets triggeredBy from actorType and actorUserId', () => {
    const env = DomainEventService.buildEventPayload(base, 'evt-4');
    expect(env.triggeredBy).toEqual({ type: 'user', id: 10, name: null });
  });

  it('maps INTEGRATION actor type to "integration"', () => {
    const env = DomainEventService.buildEventPayload(
      { ...base, actorType: 'INTEGRATION' }, 'evt-5',
    );
    expect(env.triggeredBy.type).toBe('integration');
  });

  it('maps WEB_APP source to origin "ui"', () => {
    const env = DomainEventService.buildEventPayload(base, 'evt-6');
    expect(env.metadata.origin).toBe('ui');
  });

  it('maps INTEGRATION source to origin "integration"', () => {
    const env = DomainEventService.buildEventPayload(
      { ...base, source: 'INTEGRATION' }, 'evt-7',
    );
    expect(env.metadata.origin).toBe('integration');
  });

  it('preserves data payload in envelope', () => {
    const env = DomainEventService.buildEventPayload(base, 'evt-8');
    expect(env.data).toEqual({ statusAnterior: 'PENDENTE', statusNovo: 'ATIVO' });
  });

  it('defaults schemaVersion to "1.0" when not provided', () => {
    const env = DomainEventService.buildEventPayload(base, 'evt-9');
    expect(env.schemaVersion).toBe('1.0');
  });

  it('uses custom schemaVersion when provided', () => {
    const env = DomainEventService.buildEventPayload(
      { ...base, schemaVersion: '2.0' }, 'evt-10',
    );
    expect(env.schemaVersion).toBe('2.0');
  });

  it('sets businessUnit null when no buId and no businessUnit', () => {
    const params = { ...base, businessUnitId: undefined };
    const env = DomainEventService.buildEventPayload(params, 'evt-11');
    expect(env.businessUnit).toBeNull();
  });
});

// ─── validateEvent ────────────────────────────────────────────────────────────

describe('DomainEventService.validateEvent', () => {
  it('returns known=true for registered event types', () => {
    const { known, entry } = DomainEventService.validateEvent('ciclo.status_alterado');
    expect(known).toBe(true);
    expect(entry).not.toBeNull();
    expect(entry?.aggregateType).toBe('ciclo');
  });

  it('returns known=false for unregistered event types', () => {
    const { known, entry } = DomainEventService.validateEvent('foo.bar_inventado');
    expect(known).toBe(false);
    expect(entry).toBeNull();
  });

  it('can look up integration events', () => {
    const { known } = DomainEventService.validateEvent('integracao.escopo_contratado_processado');
    expect(known).toBe(true);
  });

  it('can look up ativo events', () => {
    const { known } = DomainEventService.validateEvent('ativo.criado_pendente_por_integracao');
    expect(known).toBe(true);
  });
});

// ─── DomainEventCatalog helpers ───────────────────────────────────────────────

describe('DomainEventCatalog helpers', () => {
  it('isKnownEventType returns true for catalog entries', () => {
    expect(isKnownEventType('ciclo.criado')).toBe(true);
    expect(isKnownEventType('ativo.baixado')).toBe(true);
    expect(isKnownEventType('localidade.criada')).toBe(true);
  });

  it('isKnownEventType returns false for unknown types', () => {
    expect(isKnownEventType('xyz.nao_existe')).toBe(false);
  });

  it('listEventTypes returns a non-empty sorted array', () => {
    const types = listEventTypes();
    expect(types.length).toBeGreaterThan(10);
    expect(types).toEqual([...types].sort());
  });

  it('catalog covers all required integration event types', () => {
    const required = [
      'integracao.escopo_contratado_recebido',
      'integracao.escopo_contratado_processado',
      'integracao.escopo_contratado_processado_com_erros',
    ];
    required.forEach((t) => expect(isKnownEventType(t)).toBe(true));
  });

  it('catalog covers all required ciclo event types', () => {
    const required = [
      'ciclo.criado', 'ciclo.criado_pendente_por_integracao', 'ciclo.status_alterado',
      'ciclo.encerrado', 'ciclo.cancelado', 'ciclo.devolvido',
      'ciclo.localidade_alterada', 'ciclo.troca_tecnica_vinculada',
    ];
    required.forEach((t) => expect(isKnownEventType(t)).toBe(true));
  });

  it('catalog covers all required cadastro event types', () => {
    const required = [
      'cliente.criado', 'projeto.criado', 'contrato.criado',
      'localidade.criada', 'filial.criada', 'fabricante.criado',
      'tecnologia.criada', 'tipo_ativo.criado', 'modelo_ativo.criado',
    ];
    required.forEach((t) => expect(isKnownEventType(t)).toBe(true));
  });
});

// ─── recordEvent ─────────────────────────────────────────────────────────────

describe('DomainEventService.recordEvent', () => {
  it('inserts a row in domain_events and returns event_id', async () => {
    const result = await DomainEventService.recordEvent({
      eventType: 'ciclo.status_alterado',
      aggregateType: 'ciclo',
      aggregateId: 123,
      businessUnitId: 1,
      actorUserId: 10,
      actorType: 'USER',
      source: 'WEB_APP',
      payload: { statusAnterior: 'PENDENTE', statusNovo: 'ATIVO' },
    });
    expect(typeof result).toBe('string');
    expect(result).toHaveLength(36); // UUID format
    expect(dbChain.insert).toHaveBeenCalledTimes(1);
    const inserted = dbChain.insert.mock.calls[0][0];
    expect(inserted.event_type).toBe('ciclo.status_alterado');
    expect(inserted.schema_version).toBe('1.0');
    expect(inserted.status).toBe('RECORDED');
  });

  it('stores full canonical envelope (not just data) in payload_json', async () => {
    await DomainEventService.recordEvent({
      eventType: 'ciclo.criado',
      aggregateType: 'ciclo',
      aggregateId: 5,
      businessUnitId: 1,
      payload: { cicloId: 5 },
    });
    const inserted = dbChain.insert.mock.calls[0][0];
    const envelope = JSON.parse(inserted.payload_json);
    expect(envelope).toHaveProperty('eventId');
    expect(envelope).toHaveProperty('eventType', 'ciclo.criado');
    expect(envelope).toHaveProperty('schemaVersion', '1.0');
    expect(envelope).toHaveProperty('sourceSystem', 'BASE_INSTALADA');
    expect(envelope).toHaveProperty('data');
    expect(envelope).toHaveProperty('metadata');
  });

  it('masks sensitive data in payload before persisting', async () => {
    await DomainEventService.recordEvent({
      eventType: 'usuario.aprovado',
      aggregateType: 'usuario',
      payload: { userId: 100, password: 'do-not-store', email: 'u@e.com' },
    });
    const inserted = dbChain.insert.mock.calls[0][0];
    const envelope = JSON.parse(inserted.payload_json);
    expect(envelope.data.password).toBe('***MASKED***');
    expect(envelope.data.email).toBe('u***@*.com');
  });

  it('logs warning for unknown event type but still records', async () => {
    const warnSpy = jest.spyOn(console, 'warn').mockImplementation(() => {});
    const result = await DomainEventService.recordEvent({
      eventType: 'tipo.nao_catalogado',
      aggregateType: 'tipo',
    });
    expect(warnSpy).toHaveBeenCalledWith(
      expect.stringContaining('[DomainEventService]'),
      'tipo.nao_catalogado',
    );
    expect(result).not.toBeNull();
    warnSpy.mockRestore();
  });

  it('returns null and logs error when DB insert fails', async () => {
    dbChain.insert.mockRejectedValueOnce(new Error('DB down'));
    const errSpy = jest.spyOn(console, 'error').mockImplementation(() => {});
    const result = await DomainEventService.recordEvent({
      eventType: 'ciclo.cancelado',
      aggregateType: 'ciclo',
    });
    expect(result).toBeNull();
    expect(errSpy).toHaveBeenCalledWith(
      expect.stringContaining('[DomainEventService]'),
      'ciclo.cancelado',
      'DB down',
    );
    errSpy.mockRestore();
  });

  it('uses custom schemaVersion when provided', async () => {
    await DomainEventService.recordEvent({
      eventType: 'ciclo.cancelado',
      aggregateType: 'ciclo',
      schemaVersion: '2.0',
    });
    const inserted = dbChain.insert.mock.calls[0][0];
    expect(inserted.schema_version).toBe('2.0');
    const envelope = JSON.parse(inserted.payload_json);
    expect(envelope.schemaVersion).toBe('2.0');
  });

  it('masks sensitive data in metadata extra fields', async () => {
    await DomainEventService.recordEvent({
      eventType: 'ciclo.criado',
      aggregateType: 'ciclo',
      businessUnitId: 1,
      payload: { cicloId: 10 },
      metadata: { requestId: 'req-1', token: 'should-be-redacted', ip: '10.0.0.1' },
    });
    const envelope = JSON.parse(dbChain.insert.mock.calls[0][0].payload_json);
    expect(envelope.metadata.token).toBe('***MASKED***');
    expect(envelope.metadata.ip).toBe('10.0.0.1');
    expect(envelope.metadata.requestId).toBe('req-1');
  });

  it('warns when businessUnitId is missing for an operational event (non-strict)', async () => {
    const warnSpy = jest.spyOn(console, 'warn').mockImplementation(() => {});
    delete process.env.DOMAIN_EVENTS_STRICT_MODE;
    await DomainEventService.recordEvent({
      eventType: 'ciclo.criado',
      aggregateType: 'ciclo',
      // businessUnitId intentionally omitted — requiresBusinessUnit: true
    });
    expect(warnSpy).toHaveBeenCalledWith(
      expect.stringContaining('businessUnitId'),
      'ciclo.criado',
    );
    expect(dbChain.insert).toHaveBeenCalledTimes(1); // still recorded
    warnSpy.mockRestore();
  });
});

// ─── DOMAIN_EVENTS_STRICT_MODE ────────────────────────────────────────────────

describe('DOMAIN_EVENTS_STRICT_MODE', () => {
  beforeEach(() => {
    process.env.DOMAIN_EVENTS_STRICT_MODE = 'true';
  });

  afterEach(() => {
    delete process.env.DOMAIN_EVENTS_STRICT_MODE;
  });

  it('returns null and does NOT insert for unknown event types', async () => {
    const errSpy = jest.spyOn(console, 'error').mockImplementation(() => {});
    const result = await DomainEventService.recordEvent({
      eventType: 'tipo.completamente_desconhecido',
      aggregateType: 'tipo',
      businessUnitId: 1,
    });
    expect(result).toBeNull();
    expect(dbChain.insert).not.toHaveBeenCalled();
    expect(errSpy).toHaveBeenCalledWith(
      expect.stringContaining('STRICT'),
      'tipo.completamente_desconhecido',
    );
    errSpy.mockRestore();
  });

  it('returns null and does NOT insert when BU missing for operational event', async () => {
    const errSpy = jest.spyOn(console, 'error').mockImplementation(() => {});
    const result = await DomainEventService.recordEvent({
      eventType: 'ciclo.criado',
      aggregateType: 'ciclo',
      // businessUnitId intentionally omitted
    });
    expect(result).toBeNull();
    expect(dbChain.insert).not.toHaveBeenCalled();
    expect(errSpy).toHaveBeenCalledWith(
      expect.stringContaining('STRICT'),
      'ciclo.criado',
    );
    errSpy.mockRestore();
  });

  it('allows known events without BU when catalog does not require it', async () => {
    // modelo_ativo.criado has requiresBusinessUnit: false
    const result = await DomainEventService.recordEvent({
      eventType: 'modelo_ativo.criado',
      aggregateType: 'modelo_ativo',
      aggregateId: 8,
      // no businessUnitId — fine for non-operational events
    });
    expect(result).not.toBeNull();
    expect(dbChain.insert).toHaveBeenCalledTimes(1);
  });

  it('records known events with BU normally in strict mode', async () => {
    const result = await DomainEventService.recordEvent({
      eventType: 'ciclo.status_alterado',
      aggregateType: 'ciclo',
      aggregateId: 123,
      businessUnitId: 1,
      payload: { statusAnterior: 'PENDENTE', statusNovo: 'ATIVO' },
    });
    expect(result).not.toBeNull();
    expect(dbChain.insert).toHaveBeenCalledTimes(1);
  });
});
