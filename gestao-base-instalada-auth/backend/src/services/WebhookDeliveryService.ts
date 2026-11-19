import db from '../config/db';
import type {
  CreateDeliveryParams,
  ListDeliveriesParams,
  WebhookDeliveryRow,
  WebhookDeliveryAttemptRow,
} from '../types/webhook.types';

export class WebhookDeliveryService {
  // ── Create idempotent ─────────────────────────────────────────────────────────
  // idempotency_key = event_id + '_' + subscription_id
  // Returns { id, created: false } if already exists (idempotent).

  static async createIdempotent(
    params: CreateDeliveryParams,
  ): Promise<{ id: number; created: boolean }> {
    const idempotencyKey = `${params.eventId}_${params.subscriptionId}`;

    const existing: WebhookDeliveryRow | undefined = await db('webhook_deliveries')
      .where({ idempotency_key: idempotencyKey })
      .first();

    if (existing) return { id: existing.id, created: false };

    const [id] = await db('webhook_deliveries').insert({
      subscription_id:       params.subscriptionId,
      business_unit_id:      params.businessUnitId,
      domain_event_id:       params.domainEventId,
      event_id:              params.eventId,
      event_type:            params.eventType,
      payload_json:          params.payloadJson,
      payload_schema_version: params.payloadSchemaVersion,
      status:                'PENDING',
      attempts_count:        0,
      correlation_id:        params.correlationId,
      idempotency_key:       idempotencyKey,
    });

    return { id, created: true };
  }

  // ── List (paginated, BU-scoped) ──────────────────────────────────────────────

  static async list(
    businessUnitId: number,
    params: ListDeliveriesParams,
  ): Promise<{ data: WebhookDeliveryRow[]; total: number; page: number; pageSize: number }> {
    const page     = params.page     && params.page     > 0 ? params.page     : 1;
    const pageSize = params.pageSize && params.pageSize > 0 ? Math.min(params.pageSize, 100) : 20;
    const offset   = (page - 1) * pageSize;

    let q = db('webhook_deliveries as d').where('d.business_unit_id', businessUnitId);

    if (params.status)         q = q.where('d.status', params.status);
    if (params.eventType)      q = q.where('d.event_type', 'like', `%${params.eventType}%`);
    if (params.subscriptionId) q = q.where('d.subscription_id', params.subscriptionId);
    if (params.correlationId)  q = q.where('d.correlation_id', params.correlationId);
    if (params.createdAtFrom)  q = q.where('d.created_at', '>=', params.createdAtFrom);
    if (params.createdAtTo)    q = q.where('d.created_at', '<=', params.createdAtTo);

    const totalRes = await q.clone().count('d.id as cnt').first() as any;
    const total = Number(totalRes?.cnt ?? 0);

    const data: WebhookDeliveryRow[] = await q
      .select(
        'd.id', 'd.subscription_id', 'd.business_unit_id', 'd.domain_event_id',
        'd.event_id', 'd.event_type', 'd.payload_schema_version',
        'd.status', 'd.attempts_count', 'd.next_retry_at', 'd.last_error',
        'd.correlation_id', 'd.idempotency_key', 'd.dispatched_at',
        'd.created_at', 'd.updated_at',
      )
      .orderBy('d.created_at', 'desc')
      .limit(pageSize)
      .offset(offset);

    return { data, total, page, pageSize };
  }

  // ── Get by ID with attempts (BU-scoped) ──────────────────────────────────────

  static async getById(
    id: number,
    businessUnitId: number,
  ): Promise<(WebhookDeliveryRow & { attempts: WebhookDeliveryAttemptRow[] }) | null> {
    const delivery: WebhookDeliveryRow | undefined = await db('webhook_deliveries')
      .where({ id, business_unit_id: businessUnitId })
      .first();

    if (!delivery) return null;

    const attempts: WebhookDeliveryAttemptRow[] = await db('webhook_delivery_attempts')
      .where({ delivery_id: id })
      .orderBy('attempt_number', 'asc');

    return { ...delivery, attempts };
  }

  // ── Reprocess: FAILED or DEAD_LETTER → PENDING ───────────────────────────────

  static async reprocess(id: number, businessUnitId: number): Promise<boolean> {
    const delivery: WebhookDeliveryRow | undefined = await db('webhook_deliveries')
      .where({ id, business_unit_id: businessUnitId })
      .first();

    if (!delivery) return false;
    if (!['FAILED', 'DEAD_LETTER'].includes(delivery.status)) return false;

    await db('webhook_deliveries').where({ id }).update({
      status:        'PENDING',
      next_retry_at: null,
      last_error:    null,
    });

    return true;
  }

  // ── Cancel: PENDING or RETRY_SCHEDULED → CANCELED ────────────────────────────

  static async cancel(id: number, businessUnitId: number): Promise<boolean> {
    const delivery: WebhookDeliveryRow | undefined = await db('webhook_deliveries')
      .where({ id, business_unit_id: businessUnitId })
      .first();

    if (!delivery) return false;
    if (!['PENDING', 'RETRY_SCHEDULED'].includes(delivery.status)) return false;

    await db('webhook_deliveries').where({ id }).update({ status: 'CANCELED' });

    return true;
  }

  // ── Internal status helpers used by dispatcher ────────────────────────────────

  static async markInFlight(id: number): Promise<void> {
    await db('webhook_deliveries').where({ id }).update({ status: 'IN_FLIGHT' });
  }

  static async markDelivered(id: number, attemptsCount: number): Promise<void> {
    await db('webhook_deliveries').where({ id }).update({
      status:         'DELIVERED',
      attempts_count: attemptsCount,
      dispatched_at:  new Date(),
      last_error:     null,
    });
  }

  static async markFailed(id: number, attemptsCount: number, lastError: string): Promise<void> {
    await db('webhook_deliveries').where({ id }).update({
      status:         'FAILED',
      attempts_count: attemptsCount,
      last_error:     lastError,
    });
  }

  static async markDeadLetter(id: number, attemptsCount: number, lastError: string): Promise<void> {
    await db('webhook_deliveries').where({ id }).update({
      status:         'DEAD_LETTER',
      attempts_count: attemptsCount,
      last_error:     lastError,
    });
  }

  static async scheduleRetry(
    id: number,
    attemptsCount: number,
    nextRetryAt: Date,
    lastError: string,
  ): Promise<void> {
    await db('webhook_deliveries').where({ id }).update({
      status:         'RETRY_SCHEDULED',
      attempts_count: attemptsCount,
      next_retry_at:  nextRetryAt,
      last_error:     lastError,
    });
  }

  // ── Health stats for GET /v1/webhooks/health ──────────────────────────────────

  static async countByStatus(
    businessUnitId: number,
  ): Promise<Record<string, number>> {
    const rows = await db('webhook_deliveries')
      .where({ business_unit_id: businessUnitId })
      .groupBy('status')
      .select('status', db.raw('COUNT(*) as cnt'));

    const result: Record<string, number> = {};
    for (const row of rows) {
      result[row.status] = Number(row.cnt);
    }
    return result;
  }
}
