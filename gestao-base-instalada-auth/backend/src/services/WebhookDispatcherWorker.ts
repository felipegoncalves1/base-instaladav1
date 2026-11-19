import db from '../config/db';
import { WebhookSubscriptionService } from './WebhookSubscriptionService';
import { WebhookDeliveryService } from './WebhookDeliveryService';
import { WebhookHttpClientService } from './WebhookHttpClientService';
import { WebhookRetryService } from './WebhookRetryService';
import { assertSafeTargetUrl } from '../utils/ssrfGuard';

let _running = false;
let _intervalHandle: ReturnType<typeof setInterval> | null = null;

export class WebhookDispatcherWorker {
  // ── Lifecycle ─────────────────────────────────────────────────────────────────

  static start(): void {
    const enabled = process.env.WEBHOOK_WORKER_ENABLED === 'true';
    if (!enabled) {
      console.log('[WebhookWorker] Disabled (WEBHOOK_WORKER_ENABLED != true). Skipping startup.');
      return;
    }

    const intervalMs = parseInt(process.env.WEBHOOK_WORKER_INTERVAL_MS || '5000', 10);
    console.log(`[WebhookWorker] Starting — interval ${intervalMs}ms`);

    _intervalHandle = setInterval(() => {
      if (_running) return; // prevent overlapping cycles
      _running = true;
      WebhookDispatcherWorker.runCycle()
        .catch((err: any) =>
          console.error('[WebhookWorker] Unhandled cycle error:', err?.message),
        )
        .finally(() => { _running = false; });
    }, intervalMs);
  }

  static stop(): void {
    if (_intervalHandle !== null) {
      clearInterval(_intervalHandle);
      _intervalHandle = null;
      console.log('[WebhookWorker] Stopped.');
    }
  }

  static isRunning(): boolean {
    return _intervalHandle !== null;
  }

  // ── Main cycle ────────────────────────────────────────────────────────────────

  static async runCycle(): Promise<void> {
    const batchSize = parseInt(process.env.WEBHOOK_WORKER_BATCH_SIZE || '20', 10);
    let processed = 0;
    let dispatched = 0;

    try {
      processed = await WebhookDispatcherWorker.processNewEvents(batchSize);
    } catch (err: any) {
      console.error('[WebhookWorker] processNewEvents error:', err?.message);
    }

    try {
      dispatched = await WebhookDispatcherWorker.dispatchPendingDeliveries(batchSize);
    } catch (err: any) {
      console.error('[WebhookWorker] dispatchPendingDeliveries error:', err?.message);
    }

    if (processed > 0 || dispatched > 0) {
      console.log(`[WebhookWorker] Cycle: ${processed} event(s) processed, ${dispatched} delivery(ies) dispatched`);
    }
  }

  // ── Phase A: scan domain_events RECORDED → create deliveries ─────────────────

  // ── Mark a domain_event as ignored with reason ───────────────────────────────

  private static async markIgnored(id: number, reason: string): Promise<void> {
    await db('domain_events').where({ id }).update({
      status:        'IGNORED',
      processed_at:  new Date(),
      error_message: reason,
    });
  }

  static async processNewEvents(batchSize: number): Promise<number> {
    const events = await db('domain_events')
      .where({ status: 'RECORDED' })
      .whereNull('processed_at')
      .orderBy('id', 'asc')
      .limit(batchSize)
      .select(
        'id', 'event_id', 'event_type', 'business_unit_id',
        'payload_json', 'correlation_id', 'occurred_at', 'schema_version',
      );

    for (const event of events) {
      try {
        // Validate business_unit_id: cannot dispatch without a BU
        if (event.business_unit_id === null || event.business_unit_id === undefined) {
          console.warn(
            `[WebhookWorker] event ${event.event_id}: missing business_unit_id — ignoring`,
          );
          await WebhookDispatcherWorker.markIgnored(
            event.id,
            'Ignored by WebhookDispatcher: missing business_unit_id',
          );
          continue;
        }

        // Validate canonical envelope: must have eventId at top level
        let envelope: any;
        try {
          envelope = JSON.parse(event.payload_json);
        } catch {
          console.warn(
            `[WebhookWorker] event ${event.event_id}: invalid JSON in payload_json — ignoring`,
          );
          await WebhookDispatcherWorker.markIgnored(
            event.id,
            'Ignored by WebhookDispatcher: invalid payload_json',
          );
          continue;
        }

        if (!envelope || typeof envelope.eventId !== 'string') {
          console.warn(
            `[WebhookWorker] event ${event.event_id}: legacy payload (no eventId) — ignoring`,
          );
          await WebhookDispatcherWorker.markIgnored(
            event.id,
            'Ignored by WebhookDispatcher: legacy payload without canonical envelope (missing eventId)',
          );
          continue;
        }

        // Resolve active subscriptions for this event_type + BU, narrowed by
        // each subscription's status_filter/filter_json against the event data
        const subscriptions = await WebhookSubscriptionService.resolveForDispatch(
          event.event_type,
          event.business_unit_id,
          envelope.data ?? null,
        );

        if (subscriptions.length === 0) {
          await db('domain_events').where({ id: event.id }).update({ processed_at: new Date() });
          continue;
        }

        // Create one delivery per subscription (idempotent)
        for (const sub of subscriptions) {
          await WebhookDeliveryService.createIdempotent({
            subscriptionId:       sub.id,
            businessUnitId:       event.business_unit_id,
            domainEventId:        event.id,
            eventId:              event.event_id,
            eventType:            event.event_type,
            payloadJson:          event.payload_json,
            payloadSchemaVersion: event.schema_version ?? '1.0',
            correlationId:        event.correlation_id ?? null,
          });
        }

        await db('domain_events').where({ id: event.id }).update({ processed_at: new Date() });

      } catch (err: any) {
        console.error(
          `[WebhookWorker] Error processing domain_event ${event.event_id}:`,
          err?.message,
        );
      }
    }
    return events.length;
  }

  // ── Phase B: dispatch PENDING / due RETRY_SCHEDULED deliveries ────────────────

  static async dispatchPendingDeliveries(batchSize: number): Promise<number> {
    const now = new Date();

    const deliveries = await db('webhook_deliveries')
      .where(function () {
        this.where({ status: 'PENDING' }).orWhere(function () {
          this.where({ status: 'RETRY_SCHEDULED' }).andWhere('next_retry_at', '<=', now);
        });
      })
      .orderBy('id', 'asc')
      .limit(batchSize)
      .select('*');

    for (const delivery of deliveries) {
      try {
        await WebhookDispatcherWorker.dispatchDelivery(delivery);
      } catch (err: any) {
        console.error(
          `[WebhookWorker] Error dispatching delivery ${delivery.id}:`,
          err?.message,
        );
      }
    }
    return deliveries.length;
  }

  // ── Dispatch a single delivery ────────────────────────────────────────────────

  static async dispatchDelivery(delivery: any): Promise<void> {
    // Mark as IN_FLIGHT to prevent concurrent processing
    await WebhookDeliveryService.markInFlight(delivery.id);

    // Load subscription (needs secret_encrypted)
    const sub = await db('webhook_subscriptions')
      .where({ id: delivery.subscription_id })
      .whereNull('deleted_at')
      .first();

    if (!sub) {
      await WebhookDeliveryService.markFailed(delivery.id, delivery.attempts_count, 'Subscription not found or deleted');
      return;
    }

    // Re-validate target on every attempt (defense-in-depth against DNS rebinding
    // between subscription creation and dispatch time). A blocked target will
    // never succeed, so this is a definitive failure, not a retryable one.
    try {
      await assertSafeTargetUrl(sub.target_url);
    } catch (err: any) {
      await WebhookDeliveryService.markFailed(delivery.id, delivery.attempts_count, err?.message ?? 'URL de destino não permitida');
      return;
    }

    // x-bi-timestamp reflects when this HTTP attempt was actually sent — used by
    // receivers for replay-window checks. The business event time already travels
    // separately inside the envelope body (payload_json.occurredAt); reusing it here
    // would make any delayed/retried delivery permanently rejectable once it ages
    // past the receiver's tolerance window, no matter how many times it's retried.
    const dispatchedAt = new Date().toISOString();

    // Send HTTP request
    let result;
    try {
      result = await WebhookHttpClientService.send({
        targetUrl:           sub.target_url,
        httpMethod:          sub.http_method,
        headersJson:         sub.headers_json,
        secretEncrypted:     sub.secret_encrypted,
        signatureAlgorithm:  sub.signature_algorithm,
        timeoutMs:           sub.timeout_ms,
        payloadJson:         delivery.payload_json,
        eventId:             delivery.event_id,
        eventType:           delivery.event_type,
        schemaVersion:       delivery.payload_schema_version,
        correlationId:       delivery.correlation_id,
        idempotencyKey:      delivery.idempotency_key,
        occurredAt:          dispatchedAt,
      });
    } catch (err: any) {
      result = {
        responseStatus:       null,
        requestHeadersMasked: {},
        responseHeaders:      {},
        responseBodyTruncated: '',
        durationMs:           0,
        retryAfterMs:         null,
        errorMessage:         err?.message ?? 'Unknown dispatch error',
      };
    }

    const newAttemptsCount = delivery.attempts_count + 1;

    // Record attempt
    await db('webhook_delivery_attempts').insert({
      delivery_id:              delivery.id,
      attempt_number:           newAttemptsCount,
      request_url:              sub.target_url,
      request_headers_masked:   JSON.stringify(result.requestHeadersMasked),
      response_status:          result.responseStatus,
      response_headers_masked:  JSON.stringify(result.responseHeaders),
      response_body_truncated:  result.responseBodyTruncated || null,
      duration_ms:              result.durationMs,
      retry_after_ms:           result.retryAfterMs,
      error_message:            result.errorMessage,
    });

    // Determine outcome
    if (WebhookRetryService.isSuccess(result.responseStatus)) {
      await WebhookDeliveryService.markDelivered(delivery.id, newAttemptsCount);
      return;
    }

    if (WebhookRetryService.isDefinitiveFailure(result.responseStatus)) {
      await WebhookDeliveryService.markFailed(
        delivery.id,
        newAttemptsCount,
        `HTTP ${result.responseStatus}`,
      );
      return;
    }

    if (!WebhookRetryService.shouldRetry(result.responseStatus, newAttemptsCount, sub.max_retries)) {
      // Exhausted retries
      await WebhookDeliveryService.markDeadLetter(
        delivery.id,
        newAttemptsCount,
        result.errorMessage ?? `HTTP ${result.responseStatus ?? 'unknown'}`,
      );
      return;
    }

    // Schedule next retry
    const nextRetryAt = WebhookRetryService.nextRetryAt(
      newAttemptsCount,
      sub.retry_strategy_json,
      result.retryAfterMs,
    );
    await WebhookDeliveryService.scheduleRetry(
      delivery.id,
      newAttemptsCount,
      nextRetryAt,
      result.errorMessage ?? `HTTP ${result.responseStatus ?? 'unknown'}`,
    );
  }
}
