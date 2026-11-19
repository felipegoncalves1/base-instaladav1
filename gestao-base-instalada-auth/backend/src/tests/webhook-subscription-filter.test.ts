// ─── DB mock ──────────────────────────────────────────────────────────────────

const dbChain: any = {
  where:     jest.fn().mockReturnThis(),
  whereNull: jest.fn().mockReturnThis(),
  select:    jest.fn(),
};

jest.mock('../config/db', () => {
  const fn: any = jest.fn(() => dbChain);
  return fn;
});

import { WebhookSubscriptionService } from '../services/WebhookSubscriptionService';
import type { WebhookSubscriptionRow } from '../types/webhook.types';

function makeSub(overrides: Partial<WebhookSubscriptionRow> = {}): WebhookSubscriptionRow {
  return {
    id: 1,
    business_unit_id: 1,
    name: 'sub',
    description: null,
    event_type: 'ciclo.status_alterado',
    status_filter: null,
    filter_json: null,
    target_url: 'https://example.com/hook',
    http_method: 'POST',
    headers_json: null,
    secret_encrypted: 'enc',
    signature_algorithm: 'HMAC-SHA256',
    is_active: true,
    timeout_ms: 10000,
    max_retries: 5,
    retry_strategy_json: null,
    created_by: null,
    updated_by: null,
    created_at: new Date(),
    updated_at: new Date(),
    deleted_at: null,
    ...overrides,
  };
}

describe('WebhookSubscriptionService.resolveForDispatch — status_filter/filter_json', () => {
  beforeEach(() => {
    jest.clearAllMocks();
  });

  it('back-compat: returns all matching subscriptions when eventData is omitted', async () => {
    dbChain.select.mockResolvedValueOnce([makeSub({ status_filter: 'ATIVO' })]);
    const rows = await WebhookSubscriptionService.resolveForDispatch('ciclo.status_alterado', 1);
    expect(rows).toHaveLength(1);
  });

  it('status_filter: includes subscription when event status matches (case-insensitive)', async () => {
    dbChain.select.mockResolvedValueOnce([makeSub({ status_filter: 'ATIVO, EM_IMPLANTACAO' })]);
    const rows = await WebhookSubscriptionService.resolveForDispatch('ciclo.status_alterado', 1, { statusNovo: 'ativo' });
    expect(rows).toHaveLength(1);
  });

  it('status_filter: excludes subscription when event status does not match', async () => {
    dbChain.select.mockResolvedValueOnce([makeSub({ status_filter: 'ATIVO,EM_IMPLANTACAO' })]);
    const rows = await WebhookSubscriptionService.resolveForDispatch('ciclo.status_alterado', 1, { statusNovo: 'CANCELADO' });
    expect(rows).toHaveLength(0);
  });

  it('status_filter: does not exclude when the event carries no status-like field', async () => {
    dbChain.select.mockResolvedValueOnce([makeSub({ status_filter: 'ATIVO', event_type: 'ativo.criado' })]);
    const rows = await WebhookSubscriptionService.resolveForDispatch('ativo.criado', 1, { ativoId: 55 });
    expect(rows).toHaveLength(1);
  });

  it('filter_json: includes subscription when all conditions match', async () => {
    dbChain.select.mockResolvedValueOnce([makeSub({ filter_json: JSON.stringify({ projetoId: 123 }) })]);
    const rows = await WebhookSubscriptionService.resolveForDispatch('ciclo.status_alterado', 1, { projetoId: 123 });
    expect(rows).toHaveLength(1);
  });

  it('filter_json: excludes subscription when a condition fails', async () => {
    dbChain.select.mockResolvedValueOnce([makeSub({ filter_json: JSON.stringify({ projetoId: 123 }) })]);
    const rows = await WebhookSubscriptionService.resolveForDispatch('ciclo.status_alterado', 1, { projetoId: 999 });
    expect(rows).toHaveLength(0);
  });

  it('filter_json: supports array of accepted values', async () => {
    dbChain.select.mockResolvedValueOnce([makeSub({ filter_json: JSON.stringify({ projetoId: [1, 2, 3] }) })]);
    const rows = await WebhookSubscriptionService.resolveForDispatch('ciclo.status_alterado', 1, { projetoId: 2 });
    expect(rows).toHaveLength(1);
  });

  it('filter_json: excludes when the field is absent from event data', async () => {
    dbChain.select.mockResolvedValueOnce([makeSub({ filter_json: JSON.stringify({ projetoId: 123 }) })]);
    const rows = await WebhookSubscriptionService.resolveForDispatch('ciclo.status_alterado', 1, { outroCampo: 1 });
    expect(rows).toHaveLength(0);
  });

  it('malformed filter_json does not block delivery (fails open)', async () => {
    dbChain.select.mockResolvedValueOnce([makeSub({ filter_json: '{not valid json' })]);
    const rows = await WebhookSubscriptionService.resolveForDispatch('ciclo.status_alterado', 1, { projetoId: 123 });
    expect(rows).toHaveLength(1);
  });

  it('no filters configured: subscription is always included', async () => {
    dbChain.select.mockResolvedValueOnce([makeSub()]);
    const rows = await WebhookSubscriptionService.resolveForDispatch('ciclo.status_alterado', 1, { anything: true });
    expect(rows).toHaveLength(1);
  });
});
