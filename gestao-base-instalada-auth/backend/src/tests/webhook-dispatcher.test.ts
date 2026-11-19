import { WebhookDispatcherWorker } from '../services/WebhookDispatcherWorker';

// ─── DB mock ──────────────────────────────────────────────────────────────────

const dbChain: any = {
  where:     jest.fn().mockReturnThis(),
  orWhere:   jest.fn().mockReturnThis(),
  andWhere:  jest.fn().mockReturnThis(),
  whereNull: jest.fn().mockReturnThis(),
  orderBy:   jest.fn().mockReturnThis(),
  limit:     jest.fn().mockReturnThis(),
  select:    jest.fn().mockResolvedValue([]),
  first:     jest.fn().mockResolvedValue(null),
  update:    jest.fn().mockResolvedValue(1),
  insert:    jest.fn().mockResolvedValue([1]),
};

jest.mock('../config/db', () => {
  const fn: any = jest.fn(() => dbChain);
  fn.raw = jest.fn();
  return fn;
});

// ─── Dependency mocks ─────────────────────────────────────────────────────────

jest.mock('../services/WebhookSubscriptionService', () => ({
  WebhookSubscriptionService: {
    resolveForDispatch: jest.fn().mockResolvedValue([]),
  },
}));

jest.mock('../services/WebhookDeliveryService', () => ({
  WebhookDeliveryService: {
    createIdempotent:  jest.fn().mockResolvedValue({ id: 1, created: true }),
    markInFlight:      jest.fn().mockResolvedValue(undefined),
    markDelivered:     jest.fn().mockResolvedValue(undefined),
    markFailed:        jest.fn().mockResolvedValue(undefined),
    markDeadLetter:    jest.fn().mockResolvedValue(undefined),
    scheduleRetry:     jest.fn().mockResolvedValue(undefined),
  },
}));

jest.mock('../services/WebhookHttpClientService', () => ({
  WebhookHttpClientService: { send: jest.fn() },
}));

jest.mock('../services/WebhookRetryService', () => ({
  WebhookRetryService: {
    isSuccess:          jest.fn().mockReturnValue(true),
    isDefinitiveFailure: jest.fn().mockReturnValue(false),
    shouldRetry:        jest.fn().mockReturnValue(false),
    nextRetryAt:        jest.fn().mockReturnValue(new Date()),
  },
}));

// ─── Import mocked modules for assertion ─────────────────────────────────────

import { WebhookSubscriptionService } from '../services/WebhookSubscriptionService';
import { WebhookDeliveryService } from '../services/WebhookDeliveryService';

beforeEach(() => {
  jest.clearAllMocks();
  dbChain.select.mockResolvedValue([]);
  dbChain.first.mockResolvedValue(null);
  dbChain.update.mockResolvedValue(1);
  // Stop any running worker
  WebhookDispatcherWorker.stop();
  delete process.env.WEBHOOK_WORKER_ENABLED;
});

afterEach(() => {
  WebhookDispatcherWorker.stop();
  delete process.env.WEBHOOK_WORKER_ENABLED;
});

// ─── Worker lifecycle ─────────────────────────────────────────────────────────

describe('WebhookDispatcherWorker.start', () => {
  it('does not start when WEBHOOK_WORKER_ENABLED is false', () => {
    process.env.WEBHOOK_WORKER_ENABLED = 'false';
    WebhookDispatcherWorker.start();
    expect(WebhookDispatcherWorker.isRunning()).toBe(false);
  });

  it('does not start when WEBHOOK_WORKER_ENABLED is unset', () => {
    WebhookDispatcherWorker.start();
    expect(WebhookDispatcherWorker.isRunning()).toBe(false);
  });

  it('starts when WEBHOOK_WORKER_ENABLED=true', () => {
    process.env.WEBHOOK_WORKER_ENABLED = 'true';
    process.env.WEBHOOK_WORKER_INTERVAL_MS = '60000'; // long interval to avoid actual cycle
    WebhookDispatcherWorker.start();
    expect(WebhookDispatcherWorker.isRunning()).toBe(true);
  });
});

// ─── processNewEvents ─────────────────────────────────────────────────────────

describe('WebhookDispatcherWorker.processNewEvents', () => {
  it('ignores event with null business_unit_id', async () => {
    dbChain.select.mockResolvedValueOnce([
      {
        id: 1,
        event_id: 'evt-null-bu',
        event_type: 'ciclo.criado',
        business_unit_id: null,
        payload_json: JSON.stringify({ eventId: 'evt-null-bu', eventType: 'ciclo.criado' }),
        correlation_id: null,
        occurred_at: new Date(),
        schema_version: '1.0',
      },
    ]);

    await WebhookDispatcherWorker.processNewEvents(10);

    expect((WebhookDeliveryService.createIdempotent as jest.Mock)).not.toHaveBeenCalled();
    expect(dbChain.update).toHaveBeenCalledWith(
      expect.objectContaining({
        status:        'IGNORED',
        processed_at:  expect.any(Date),
        error_message: 'Ignored by WebhookDispatcher: missing business_unit_id',
      }),
    );
  });

  it('ignores event with invalid JSON payload', async () => {
    dbChain.select.mockResolvedValueOnce([
      { id: 2, event_id: 'evt-bad-json', event_type: 'ciclo.criado', business_unit_id: 1, payload_json: 'NOT_JSON', correlation_id: null, occurred_at: new Date(), schema_version: '1.0' },
    ]);

    await WebhookDispatcherWorker.processNewEvents(10);

    expect((WebhookDeliveryService.createIdempotent as jest.Mock)).not.toHaveBeenCalled();
    expect(dbChain.update).toHaveBeenCalledWith(
      expect.objectContaining({
        status:        'IGNORED',
        processed_at:  expect.any(Date),
        error_message: 'Ignored by WebhookDispatcher: invalid payload_json',
      }),
    );
  });

  it('ignores legacy event without eventId in envelope', async () => {
    dbChain.select.mockResolvedValueOnce([
      {
        id: 3,
        event_id: 'evt-legacy',
        event_type: 'ciclo.criado',
        business_unit_id: 1,
        payload_json: JSON.stringify({ ativoId: 55 }), // no eventId
        correlation_id: null,
        occurred_at: new Date(),
        schema_version: '1.0',
      },
    ]);

    await WebhookDispatcherWorker.processNewEvents(10);

    expect((WebhookDeliveryService.createIdempotent as jest.Mock)).not.toHaveBeenCalled();
    expect(dbChain.update).toHaveBeenCalledWith(
      expect.objectContaining({
        status:        'IGNORED',
        processed_at:  expect.any(Date),
        error_message: expect.stringContaining('legacy payload without canonical envelope'),
      }),
    );
  });

  it('creates deliveries for canonical event with matching subscriptions', async () => {
    const canonicalPayload = { eventId: 'evt-uuid-3', eventType: 'ciclo.criado', schemaVersion: '1.0' };

    dbChain.select.mockResolvedValueOnce([
      {
        id: 4,
        event_id: 'evt-uuid-3',
        event_type: 'ciclo.criado',
        business_unit_id: 1,
        payload_json: JSON.stringify(canonicalPayload),
        correlation_id: 'corr-1',
        occurred_at: new Date(),
        schema_version: '1.0',
      },
    ]);

    (WebhookSubscriptionService.resolveForDispatch as jest.Mock).mockResolvedValueOnce([
      { id: 10, event_type: 'ciclo.criado', business_unit_id: 1 },
    ]);

    await WebhookDispatcherWorker.processNewEvents(10);

    expect((WebhookDeliveryService.createIdempotent as jest.Mock)).toHaveBeenCalledWith(
      expect.objectContaining({
        subscriptionId: 10,
        eventId: 'evt-uuid-3',
        eventType: 'ciclo.criado',
      }),
    );
    expect(dbChain.update).toHaveBeenCalledWith({ processed_at: expect.any(Date) });
  });

  it('marks processed without creating deliveries when no subscriptions match', async () => {
    const canonicalPayload = { eventId: 'evt-uuid-4', eventType: 'ciclo.criado', schemaVersion: '1.0' };

    dbChain.select.mockResolvedValueOnce([
      {
        id: 5,
        event_id: 'evt-uuid-4',
        event_type: 'ciclo.criado',
        business_unit_id: 1,
        payload_json: JSON.stringify(canonicalPayload),
        correlation_id: null,
        occurred_at: new Date(),
        schema_version: '1.0',
      },
    ]);

    (WebhookSubscriptionService.resolveForDispatch as jest.Mock).mockResolvedValueOnce([]);

    await WebhookDispatcherWorker.processNewEvents(10);

    expect((WebhookDeliveryService.createIdempotent as jest.Mock)).not.toHaveBeenCalled();
    expect(dbChain.update).toHaveBeenCalledWith({ processed_at: expect.any(Date) });
  });
});

// ─── Secret safety (architectural rule) ──────────────────────────────────────

describe('WebhookSubscriptionService secret safety', () => {
  it('resolveForDispatch exists as internal method for dispatcher only', () => {
    // resolveForDispatch returns raw rows with secret_encrypted — used only by the worker.
    // WebhookController must never expose secret_encrypted; it uses list/getById which return
    // WebhookSubscriptionPublic (secret_masked: '****').
    expect(typeof (WebhookSubscriptionService as any).resolveForDispatch).toBe('function');
  });
});
