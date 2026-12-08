import { WebhookDeliveryService } from '../services/WebhookDeliveryService';

// ─── DB mock ──────────────────────────────────────────────────────────────────

const dbChain: any = {
  where:    jest.fn().mockReturnThis(),
  whereIn:  jest.fn().mockReturnThis(),
  andWhere: jest.fn().mockReturnThis(),
  first:    jest.fn(),
  insert:   jest.fn().mockResolvedValue([1]),
  update:   jest.fn().mockResolvedValue(1),
  select:   jest.fn().mockReturnThis(),
  orderBy:  jest.fn().mockReturnThis(),
  limit:    jest.fn().mockReturnThis(),
  offset:   jest.fn().mockReturnThis(),
  count:    jest.fn().mockReturnThis(),
  groupBy:  jest.fn().mockReturnThis(),
  clone:    jest.fn().mockReturnThis(),
  whereNull: jest.fn().mockReturnThis(),
};

jest.mock('../config/db', () => {
  const fn: any = jest.fn(() => dbChain);
  fn.raw = jest.fn();
  return fn;
});

beforeEach(() => {
  jest.clearAllMocks();
  dbChain.insert.mockResolvedValue([42]);
  dbChain.update.mockResolvedValue(1);
  dbChain.first.mockResolvedValue(null);
});

// ─── createIdempotent ─────────────────────────────────────────────────────────

describe('WebhookDeliveryService.createIdempotent', () => {
  const base = {
    subscriptionId: 10,
    businessUnitId: 1,
    domainEventId: 99,
    eventId: 'evt-uuid-1',
    eventType: 'ciclo.criado',
    payloadJson: '{}',
    payloadSchemaVersion: '1.0',
    correlationId: null,
  };

  it('creates new delivery when none exists', async () => {
    dbChain.first.mockResolvedValueOnce(null); // no existing delivery
    const result = await WebhookDeliveryService.createIdempotent(base);
    expect(result.created).toBe(true);
    expect(result.id).toBe(42);
    expect(dbChain.insert).toHaveBeenCalledWith(
      expect.objectContaining({
        idempotency_key: 'evt-uuid-1_10',
        status: 'PENDING',
        attempts_count: 0,
      }),
    );
  });

  it('returns existing delivery without inserting (idempotent)', async () => {
    dbChain.first.mockResolvedValueOnce({ id: 77 }); // already exists
    const result = await WebhookDeliveryService.createIdempotent(base);
    expect(result.created).toBe(false);
    expect(result.id).toBe(77);
    expect(dbChain.insert).not.toHaveBeenCalled();
  });

  it('idempotency_key is event_id + _ + subscription_id', async () => {
    dbChain.first.mockResolvedValueOnce(null);
    await WebhookDeliveryService.createIdempotent({ ...base, eventId: 'my-evt', subscriptionId: 5 });
    expect(dbChain.insert).toHaveBeenCalledWith(
      expect.objectContaining({ idempotency_key: 'my-evt_5' }),
    );
  });
});

// ─── reprocess ────────────────────────────────────────────────────────────────

describe('WebhookDeliveryService.reprocess', () => {
  it('returns false when delivery not found', async () => {
    dbChain.first.mockResolvedValueOnce(null);
    expect(await WebhookDeliveryService.reprocess(1, 1)).toBe(false);
  });

  it('returns false when status is not FAILED or DEAD_LETTER', async () => {
    dbChain.first.mockResolvedValueOnce({ id: 1, business_unit_id: 1, status: 'DELIVERED' });
    expect(await WebhookDeliveryService.reprocess(1, 1)).toBe(false);
    expect(dbChain.update).not.toHaveBeenCalled();
  });

  it('resets FAILED delivery to PENDING', async () => {
    dbChain.first.mockResolvedValueOnce({ id: 1, business_unit_id: 1, status: 'FAILED' });
    const ok = await WebhookDeliveryService.reprocess(1, 1);
    expect(ok).toBe(true);
    expect(dbChain.update).toHaveBeenCalledWith(
      expect.objectContaining({ status: 'PENDING', last_error: null }),
    );
  });

  it('resets DEAD_LETTER delivery to PENDING', async () => {
    dbChain.first.mockResolvedValueOnce({ id: 1, business_unit_id: 1, status: 'DEAD_LETTER' });
    const ok = await WebhookDeliveryService.reprocess(1, 1);
    expect(ok).toBe(true);
  });
});

// ─── cancel ───────────────────────────────────────────────────────────────────

describe('WebhookDeliveryService.cancel', () => {
  it('returns false when delivery not found', async () => {
    dbChain.first.mockResolvedValueOnce(null);
    expect(await WebhookDeliveryService.cancel(1, 1)).toBe(false);
  });

  it('cancels PENDING delivery', async () => {
    dbChain.first.mockResolvedValueOnce({ id: 1, business_unit_id: 1, status: 'PENDING' });
    const ok = await WebhookDeliveryService.cancel(1, 1);
    expect(ok).toBe(true);
    expect(dbChain.update).toHaveBeenCalledWith({ status: 'CANCELED' });
  });

  it('cancels RETRY_SCHEDULED delivery', async () => {
    dbChain.first.mockResolvedValueOnce({ id: 1, business_unit_id: 1, status: 'RETRY_SCHEDULED' });
    expect(await WebhookDeliveryService.cancel(1, 1)).toBe(true);
  });

  it('cannot cancel DELIVERED delivery', async () => {
    dbChain.first.mockResolvedValueOnce({ id: 1, business_unit_id: 1, status: 'DELIVERED' });
    const ok = await WebhookDeliveryService.cancel(1, 1);
    expect(ok).toBe(false);
    expect(dbChain.update).not.toHaveBeenCalled();
  });
});
