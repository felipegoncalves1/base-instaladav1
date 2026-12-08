export type WebhookDeliveryStatus =
  | 'PENDING'
  | 'IN_FLIGHT'
  | 'DELIVERED'
  | 'FAILED'
  | 'RETRY_SCHEDULED'
  | 'DEAD_LETTER'
  | 'CANCELED';

export interface WebhookSubscriptionRow {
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
  secret_encrypted: string;
  signature_algorithm: string;
  is_active: boolean;
  timeout_ms: number;
  max_retries: number;
  retry_strategy_json: string | null;
  created_by: number | null;
  updated_by: number | null;
  created_at: Date;
  updated_at: Date;
  deleted_at: Date | null;
}

export interface WebhookSubscriptionPublic extends Omit<WebhookSubscriptionRow, 'secret_encrypted'> {
  secret_masked: string;
}

export interface WebhookDeliveryRow {
  id: number;
  subscription_id: number;
  business_unit_id: number;
  domain_event_id: number;
  event_id: string;
  event_type: string;
  payload_json: string;
  payload_schema_version: string;
  status: WebhookDeliveryStatus;
  attempts_count: number;
  next_retry_at: Date | null;
  last_error: string | null;
  correlation_id: string | null;
  idempotency_key: string;
  dispatched_at: Date | null;
  created_at: Date;
  updated_at: Date;
}

export interface WebhookDeliveryAttemptRow {
  id: number;
  delivery_id: number;
  attempt_number: number;
  request_url: string;
  request_headers_masked: string | null;
  response_status: number | null;
  response_headers_masked: string | null;
  response_body_truncated: string | null;
  duration_ms: number | null;
  retry_after_ms: number | null;
  error_message: string | null;
  created_at: Date;
}

export interface CreateSubscriptionParams {
  businessUnitId: number;
  name: string;
  description?: string | null;
  eventType: string;
  statusFilter?: string | null;
  filterJson?: Record<string, unknown> | null;
  targetUrl: string;
  httpMethod?: string;
  headersJson?: Record<string, string> | null;
  secret: string;
  signatureAlgorithm?: string;
  isActive?: boolean;
  timeoutMs?: number;
  maxRetries?: number;
  retryStrategyJson?: Record<string, unknown> | null;
  createdBy?: number | null;
}

export interface UpdateSubscriptionParams {
  name?: string;
  description?: string | null;
  statusFilter?: string | null;
  filterJson?: Record<string, unknown> | null;
  targetUrl?: string;
  httpMethod?: string;
  headersJson?: Record<string, string> | null;
  secret?: string;
  isActive?: boolean;
  timeoutMs?: number;
  maxRetries?: number;
  retryStrategyJson?: Record<string, unknown> | null;
  updatedBy?: number | null;
}

export interface ListSubscriptionsParams {
  page?: number;
  pageSize?: number;
  isActive?: boolean;
  eventType?: string;
}

export interface CreateDeliveryParams {
  subscriptionId: number;
  businessUnitId: number;
  domainEventId: number;
  eventId: string;
  eventType: string;
  payloadJson: string;
  payloadSchemaVersion: string;
  correlationId: string | null;
}

export interface ListDeliveriesParams {
  page?: number;
  pageSize?: number;
  status?: WebhookDeliveryStatus;
  eventType?: string;
  subscriptionId?: number;
  correlationId?: string;
  createdAtFrom?: Date;
  createdAtTo?: Date;
}

export interface HttpDispatchResult {
  responseStatus: number | null;
  requestHeadersMasked: Record<string, string>;
  responseHeaders: Record<string, string>;
  responseBodyTruncated: string;
  durationMs: number;
  retryAfterMs: number | null;
  errorMessage: string | null;
  /** Destino recusado na conexão (DNS resolvido para endereço bloqueado): nada foi enviado. */
  blockedTarget?: boolean;
}

export interface SendWebhookParams {
  targetUrl: string;
  httpMethod: string;
  headersJson: string | null;
  secretEncrypted: string;
  signatureAlgorithm: string;
  timeoutMs: number;
  payloadJson: string;
  eventId: string;
  eventType: string;
  schemaVersion: string;
  correlationId: string | null;
  idempotencyKey: string;
  occurredAt: string;
}
