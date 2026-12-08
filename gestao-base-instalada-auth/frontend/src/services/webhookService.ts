import api from './api';

// ── Types ──────────────────────────────────────────────────────────────────────

export interface WebhookSubscription {
  id: number;
  business_unit_id: number;
  name: string;
  description: string | null;
  event_type: string;
  status_filter: string | null;
  filter_json: string | null;
  target_url: string;
  http_method: string;
  headers_json: string | null;
  secret_masked: string;
  signature_algorithm: string;
  is_active: boolean;
  timeout_ms: number;
  max_retries: number;
  retry_strategy_json: string | null;
  created_by: number | null;
  updated_by: number | null;
  deleted_at: string | null;
  created_at: string;
  updated_at: string;
}

export interface WebhookDelivery {
  id: number;
  subscription_id: number;
  business_unit_id: number;
  domain_event_id: number | null;
  event_id: string;
  event_type: string;
  payload_schema_version: string;
  status: string;
  attempts_count: number;
  next_retry_at: string | null;
  last_error: string | null;
  correlation_id: string | null;
  idempotency_key: string;
  dispatched_at: string | null;
  created_at: string;
  updated_at: string;
}

export interface WebhookDeliveryAttempt {
  id: number;
  delivery_id: number;
  attempt_number: number;
  request_url: string;
  request_headers_masked: string | null;
  response_status: number | null;
  response_headers_masked: string | null;
  response_body_truncated: string | null;
  duration_ms: number;
  retry_after_ms: number | null;
  error_message: string | null;
  created_at: string;
}

export interface WebhookDeliveryDetail extends WebhookDelivery {
  payload_json: string;
  attempts: WebhookDeliveryAttempt[];
}

export interface WebhookHealth {
  worker_enabled: boolean;
  worker_running: boolean;
  deliveries: Record<string, number>;
}

export interface EventCatalogEntry {
  eventType: string;
  description: string;
  aggregateType: string;
}

export interface ListSubscriptionsParams {
  page?: number;
  pageSize?: number;
  isActive?: boolean;
  eventType?: string;
}

export interface ListDeliveriesParams {
  page?: number;
  pageSize?: number;
  status?: string;
  /** Busca única (contém): tipo do evento, ID do evento e nome do webhook. */
  search?: string;
  /** Filtro antigo de texto (o servidor ainda aceita; a tela usa a busca única). */
  eventType?: string;
  subscriptionId?: number;
  correlationId?: string;
  createdAtFrom?: string;
  createdAtTo?: string;
  eventId?: string;
}

export interface CreateSubscriptionPayload {
  name: string;
  description?: string | null;
  eventType: string;
  targetUrl: string;
  httpMethod?: string;
  headersJson?: string | null;
  secret: string;
  signatureAlgorithm?: string;
  isActive?: boolean;
  timeoutMs?: number;
  maxRetries?: number;
  retryStrategyJson?: string | null;
  statusFilter?: string | null;
  filterJson?: string | null;
}

export interface UpdateSubscriptionPayload {
  name?: string;
  description?: string | null;
  targetUrl?: string;
  httpMethod?: string;
  headersJson?: string | null;
  secret?: string;
  isActive?: boolean;
  timeoutMs?: number;
  maxRetries?: number;
  retryStrategyJson?: string | null;
  statusFilter?: string | null;
  filterJson?: string | null;
}

function buildParams(obj: Record<string, any>) {
  const result: Record<string, any> = {};
  for (const [k, v] of Object.entries(obj)) {
    if (v !== undefined && v !== null && v !== '') result[k] = v;
  }
  return result;
}

// ── Subscriptions ──────────────────────────────────────────────────────────────

export const webhookService = {
  listSubscriptions: (params?: ListSubscriptionsParams) =>
    api.get('/v1/webhooks/subscriptions', { params: buildParams(params ?? {}) }),

  getSubscription: (id: number) =>
    api.get(`/v1/webhooks/subscriptions/${id}`),

  createSubscription: (payload: CreateSubscriptionPayload) =>
    api.post('/v1/webhooks/subscriptions', payload),

  updateSubscription: (id: number, payload: UpdateSubscriptionPayload) =>
    api.put(`/v1/webhooks/subscriptions/${id}`, payload),

  toggleSubscription: (id: number) =>
    api.patch(`/v1/webhooks/subscriptions/${id}/toggle`),

  deleteSubscription: (id: number) =>
    api.delete(`/v1/webhooks/subscriptions/${id}`),

  // ── Deliveries ─────────────────────────────────────────────────────────────

  listDeliveries: (params?: ListDeliveriesParams) =>
    api.get('/v1/webhooks/deliveries', { params: buildParams(params ?? {}) }),

  getDelivery: (id: number) =>
    api.get(`/v1/webhooks/deliveries/${id}`),

  retryDelivery: (id: number) =>
    api.post(`/v1/webhooks/deliveries/${id}/retry`),

  cancelDelivery: (id: number) =>
    api.post(`/v1/webhooks/deliveries/${id}/cancel`),

  // ── Health ─────────────────────────────────────────────────────────────────

  getHealth: () =>
    api.get('/v1/webhooks/health'),

  // ── Event catalog ──────────────────────────────────────────────────────────

  getEventCatalog: () =>
    api.get('/v1/webhooks/event-catalog'),
};
