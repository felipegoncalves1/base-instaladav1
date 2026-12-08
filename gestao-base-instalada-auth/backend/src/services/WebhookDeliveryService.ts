import db from '../config/db';
import type {
  CreateDeliveryParams,
  ListDeliveriesParams,
  WebhookDeliveryRow,
  WebhookDeliveryAttemptRow,
  WebhookDeliveryStatus,
} from '../types/webhook.types';

const REPROCESSABLE_STATUSES: WebhookDeliveryStatus[] = ['FAILED', 'DEAD_LETTER'];
const CANCELABLE_STATUSES: WebhookDeliveryStatus[] = ['PENDING', 'RETRY_SCHEDULED'];

export const WEBHOOK_STUCK_IN_FLIGHT_MESSAGE =
  'Envio interrompido: a entrega ficou em IN_FLIGHT além do limite (queda do processo durante o envio) e foi reagendada.';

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

    // Ordem de gravação (id): depois de um reprocessamento a numeração recomeça em 1
    // (a contagem é zerada) e as tentativas novas ficam depois das antigas.
    const attempts: WebhookDeliveryAttemptRow[] = await db('webhook_delivery_attempts')
      .where({ delivery_id: id })
      .orderBy('id', 'asc');

    return { ...delivery, attempts };
  }

  // ── Reprocess: FAILED or DEAD_LETTER → PENDING ───────────────────────────────
  // Zera a contagem de tentativas: o reprocessamento manual ganha de novo todas as
  // `max_retries` (antes uma entrega em DEAD_LETTER ganhava uma tentativa só). A troca é
  // condicional à situação: se o despachante mexeu nela no meio, responde como não encontrada.

  static async reprocess(id: number, businessUnitId: number): Promise<boolean> {
    const delivery: WebhookDeliveryRow | undefined = await db('webhook_deliveries')
      .where({ id, business_unit_id: businessUnitId })
      .first();

    if (!delivery) return false;
    if (!REPROCESSABLE_STATUSES.includes(delivery.status)) return false;

    const updated = await db('webhook_deliveries')
      .where({ id, business_unit_id: businessUnitId })
      .whereIn('status', REPROCESSABLE_STATUSES)
      .update({
        status:         'PENDING',
        attempts_count: 0,
        next_retry_at:  null,
        last_error:     null,
        updated_at:     new Date(),
      });

    return Number(updated) === 1;
  }

  // ── Cancel: PENDING or RETRY_SCHEDULED → CANCELED ────────────────────────────
  // Condicional à situação (o despachante pode ter reservado a entrega entre a leitura e a gravação).

  static async cancel(id: number, businessUnitId: number): Promise<boolean> {
    const delivery: WebhookDeliveryRow | undefined = await db('webhook_deliveries')
      .where({ id, business_unit_id: businessUnitId })
      .first();

    if (!delivery) return false;
    if (!CANCELABLE_STATUSES.includes(delivery.status)) return false;

    const updated = await db('webhook_deliveries')
      .where({ id, business_unit_id: businessUnitId })
      .whereIn('status', CANCELABLE_STATUSES)
      .update({ status: 'CANCELED' });

    return Number(updated) === 1;
  }

  // ── Internal status helpers used by dispatcher ────────────────────────────────

  /**
   * Reserva atômica para envio — o mesmo protocolo do .NET (ADR-025):
   * `UPDATE webhook_deliveries SET status = 'IN_FLIGHT' WHERE id = ? AND (status = 'PENDING'
   * OR (status = 'RETRY_SCHEDULED' AND next_retry_at <= agora))` + linhas afetadas. No MySQL o
   * UPDATE trava a linha e o segundo despachante reavalia a condição e afeta 0 linhas: dois
   * processos Node, ou Node e .NET sobre o mesmo banco, nunca enviam a mesma entrega.
   * `updated_at` marca a reserva (recuperação de entrega presa — `recoverStuckInFlight`).
   * Devolve false quando outro despachante pegou antes.
   */
  static async markInFlight(id: number, now: Date = new Date()): Promise<boolean> {
    const updated = await db('webhook_deliveries')
      .where({ id })
      .andWhere(function () {
        this.where({ status: 'PENDING' }).orWhere(function () {
          this.where({ status: 'RETRY_SCHEDULED' }).andWhere('next_retry_at', '<=', now);
        });
      })
      .update({ status: 'IN_FLIGHT', updated_at: now });
    return Number(updated) === 1;
  }

  /**
   * Entregas IN_FLIGHT reservadas antes de `cutoff` (o processo caiu no meio do envio) voltam
   * para RETRY_SCHEDULED, vencidas agora. Antes ficavam IN_FLIGHT para sempre (nem o
   * despachante nem reprocessar/cancelar as pegavam). Devolve quantas foram recuperadas.
   */
  static async recoverStuckInFlight(cutoff: Date, now: Date = new Date()): Promise<number> {
    const recovered = await db('webhook_deliveries')
      .where({ status: 'IN_FLIGHT' })
      .andWhere('updated_at', '<', cutoff)
      .update({
        status:        'RETRY_SCHEDULED',
        next_retry_at: now,
        last_error:    WEBHOOK_STUCK_IN_FLIGHT_MESSAGE,
        updated_at:    now,
      });
    return Number(recovered) || 0;
  }

  /** Cancelada sem envio (ex.: assinatura inativada com a entrega já na fila), com o motivo. */
  static async markCanceled(id: number, attemptsCount: number, reason: string): Promise<void> {
    await db('webhook_deliveries').where({ id }).update({
      status:         'CANCELED',
      attempts_count: attemptsCount,
      last_error:     reason,
    });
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
