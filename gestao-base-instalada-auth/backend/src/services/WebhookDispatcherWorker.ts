import db from '../config/db';
import { resolveWebhookTargetPolicy, resolveWebhookWorkerSettings } from '../config/webhookSettings';
import { WebhookSubscriptionService } from './WebhookSubscriptionService';
import { WebhookDeliveryService } from './WebhookDeliveryService';
import { WebhookHttpClientService } from './WebhookHttpClientService';
import { WebhookRetryService } from './WebhookRetryService';
import { assertSafeTargetUrl } from '../utils/ssrfGuard';
import type { HttpDispatchResult } from '../types/webhook.types';

let _running = false;
let _intervalHandle: ReturnType<typeof setInterval> | null = null;

/**
 * Falhas seguidas de um evento na fase A antes de marcá-lo como ERROR. Antes o evento que
 * sempre falhava ficava RECORDED e voltava a cada ciclo — e um lote inteiro deles (a fase A lê
 * os primeiros WEBHOOK_WORKER_BATCH_SIZE pelo id) parava o Outbox.
 */
export const MAX_EVENT_PROCESSING_FAILURES = 5;
const _eventFailures = new Map<number, number>();

export const WEBHOOK_SUBSCRIPTION_INACTIVE_MESSAGE =
  'Assinatura inativa: entrega cancelada sem envio (estava na fila quando a assinatura foi inativada).';

function eventErrorMessage(failures: number, err: any): string {
  const detail = String(err?.message ?? err ?? 'erro desconhecido').slice(0, 500);
  return `Erro no WebhookDispatcher após ${failures} tentativas seguidas; evento não será reprocessado automaticamente: ${detail}`;
}

export class WebhookDispatcherWorker {
  // ── Lifecycle ─────────────────────────────────────────────────────────────────

  static start(): void {
    const settings = resolveWebhookWorkerSettings();
    if (!settings.enabled) {
      console.log('[WebhookWorker] Disabled (WEBHOOK_WORKER_ENABLED != true). Skipping startup.');
      return;
    }

    const policy = resolveWebhookTargetPolicy();
    console.log(
      `[WebhookWorker] Starting — interval ${settings.intervalMs}ms, batch ${settings.batchSize}, `
      + `IN_FLIGHT recovery after ${settings.inFlightTimeoutMs}ms`,
    );
    console.log(
      `[WebhookWorker] Destinos internos (loopback/rede privada/CGNAT): ${policy.allowPrivateTargets ? 'LIBERADOS (WEBHOOK_ALLOW_PRIVATE_TARGETS)' : 'bloqueados'}`
      + (policy.allowedNetworkList.length > 0 ? `; redes liberadas: ${policy.allowedNetworkList.join(', ')}` : ''),
    );

    _intervalHandle = setInterval(() => {
      if (_running) return; // prevent overlapping cycles
      _running = true;
      WebhookDispatcherWorker.runCycle()
        .catch((err: any) =>
          console.error('[WebhookWorker] Unhandled cycle error:', err?.message),
        )
        .finally(() => { _running = false; });
    }, settings.intervalMs);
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
    const settings = resolveWebhookWorkerSettings();
    let recovered = 0;
    let processed = 0;
    let dispatched = 0;

    try {
      recovered = await WebhookDispatcherWorker.recoverStuckDeliveries(settings.inFlightTimeoutMs);
    } catch (err: any) {
      console.error('[WebhookWorker] recoverStuckDeliveries error:', err?.message);
    }

    try {
      processed = await WebhookDispatcherWorker.processNewEvents(settings.batchSize);
    } catch (err: any) {
      console.error('[WebhookWorker] processNewEvents error:', err?.message);
    }

    try {
      dispatched = await WebhookDispatcherWorker.dispatchPendingDeliveries(settings.batchSize);
    } catch (err: any) {
      console.error('[WebhookWorker] dispatchPendingDeliveries error:', err?.message);
    }

    if (recovered > 0) {
      console.warn(`[WebhookWorker] ${recovered} delivery(ies) stuck in IN_FLIGHT rescheduled`);
    }
    if (processed > 0 || dispatched > 0) {
      console.log(`[WebhookWorker] Cycle: ${processed} event(s) processed, ${dispatched} delivery(ies) dispatched`);
    }
  }

  // ── Recovery: IN_FLIGHT left behind by a crashed process ──────────────────────

  static async recoverStuckDeliveries(inFlightTimeoutMs: number, now: Date = new Date()): Promise<number> {
    const cutoff = new Date(now.getTime() - inFlightTimeoutMs);
    return WebhookDeliveryService.recoverStuckInFlight(cutoff, now);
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

  private static async markEventError(id: number, reason: string): Promise<void> {
    await db('domain_events').where({ id }).update({
      status:        'ERROR',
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
        await WebhookDispatcherWorker.processEvent(event);
        _eventFailures.delete(event.id);
      } catch (err: any) {
        console.error(
          `[WebhookWorker] Error processing domain_event ${event.event_id}:`,
          err?.message,
        );
        // Marca e segue: depois de N falhas seguidas o evento sai da fila (ERROR, com o motivo)
        // e não bloqueia mais o lote.
        const failures = (_eventFailures.get(event.id) ?? 0) + 1;
        if (failures < MAX_EVENT_PROCESSING_FAILURES) {
          _eventFailures.set(event.id, failures);
          continue;
        }
        try {
          await WebhookDispatcherWorker.markEventError(event.id, eventErrorMessage(failures, err));
          _eventFailures.delete(event.id);
        } catch (markErr: any) {
          console.error(`[WebhookWorker] Could not mark domain_event ${event.event_id} as ERROR:`, markErr?.message);
        }
      }
    }
    return events.length;
  }

  private static async processEvent(event: any): Promise<void> {
    // Validate business_unit_id: cannot dispatch without a BU
    if (event.business_unit_id === null || event.business_unit_id === undefined) {
      console.warn(
        `[WebhookWorker] event ${event.event_id}: missing business_unit_id — ignoring`,
      );
      await WebhookDispatcherWorker.markIgnored(
        event.id,
        'Ignored by WebhookDispatcher: missing business_unit_id',
      );
      return;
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
      return;
    }

    if (!envelope || typeof envelope.eventId !== 'string') {
      console.warn(
        `[WebhookWorker] event ${event.event_id}: legacy payload (no eventId) — ignoring`,
      );
      await WebhookDispatcherWorker.markIgnored(
        event.id,
        'Ignored by WebhookDispatcher: legacy payload without canonical envelope (missing eventId)',
      );
      return;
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
      return;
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

    let dispatched = 0;
    for (const delivery of deliveries) {
      try {
        if (await WebhookDispatcherWorker.dispatchDelivery(delivery)) dispatched += 1;
      } catch (err: any) {
        console.error(
          `[WebhookWorker] Error dispatching delivery ${delivery.id}:`,
          err?.message,
        );
      }
    }
    return dispatched;
  }

  // ── Dispatch a single delivery ────────────────────────────────────────────────
  // Devolve false quando outro despachante (outra instância Node ou o Worker .NET) reservou antes.

  static async dispatchDelivery(snapshot: any): Promise<boolean> {
    // Reserva atômica (UPDATE condicional + linhas afetadas): só um despachante envia.
    const reserved = await WebhookDeliveryService.markInFlight(snapshot.id, new Date());
    if (!reserved) return false;

    // A linha atual (o retrato da fase B pode estar velho: ex. reprocessada no meio).
    const delivery = (await db('webhook_deliveries').where({ id: snapshot.id }).first()) ?? snapshot;
    const attemptsCount = Number(delivery.attempts_count) || 0;

    // Load subscription (needs secret_encrypted)
    const sub = await db('webhook_subscriptions')
      .where({ id: delivery.subscription_id })
      .whereNull('deleted_at')
      .first();

    if (!sub) {
      await WebhookDeliveryService.markFailed(delivery.id, attemptsCount, 'Subscription not found or deleted');
      return true;
    }

    // Assinatura inativada com a entrega já na fila: não envia (antes enviava mesmo assim).
    if (!sub.is_active) {
      await WebhookDeliveryService.markCanceled(delivery.id, attemptsCount, WEBHOOK_SUBSCRIPTION_INACTIVE_MESSAGE);
      return true;
    }

    // Re-validate target on every attempt (defense-in-depth against DNS rebinding
    // between subscription creation and dispatch time). A blocked target will
    // never succeed, so this is a definitive failure, not a retryable one.
    try {
      await assertSafeTargetUrl(sub.target_url);
    } catch (err: any) {
      await WebhookDeliveryService.markFailed(delivery.id, attemptsCount, err?.message ?? 'URL de destino não permitida');
      return true;
    }

    // x-bi-timestamp reflects when this HTTP attempt was actually sent — used by
    // receivers for replay-window checks. The business event time already travels
    // separately inside the envelope body (payload_json.occurredAt); reusing it here
    // would make any delayed/retried delivery permanently rejectable once it ages
    // past the receiver's tolerance window, no matter how many times it's retried.
    const dispatchedAt = new Date().toISOString();

    // Send HTTP request
    let result: HttpDispatchResult;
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
      // Segredo que não decifra: falha de configuração, nunca dá certo sozinha — letra morta
      // na hora, sem tentativa registrada (nada foi enviado).
      if (err?.name === 'WebhookSecretError') { // WebhookSecretError (WebhookHttpClientService)
        await WebhookDeliveryService.markDeadLetter(delivery.id, attemptsCount, err.message);
        return true;
      }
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

    const newAttemptsCount = attemptsCount + 1;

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

    // Destino bloqueado na conexão (o nome passou a resolver para endereço bloqueado): definitivo.
    if (result.blockedTarget) {
      await WebhookDeliveryService.markFailed(
        delivery.id,
        newAttemptsCount,
        result.errorMessage ?? 'URL de destino não permitida',
      );
      return true;
    }

    // Determine outcome
    if (WebhookRetryService.isSuccess(result.responseStatus)) {
      await WebhookDeliveryService.markDelivered(delivery.id, newAttemptsCount);
      return true;
    }

    if (WebhookRetryService.isDefinitiveFailure(result.responseStatus)) {
      await WebhookDeliveryService.markFailed(
        delivery.id,
        newAttemptsCount,
        `HTTP ${result.responseStatus}`,
      );
      return true;
    }

    if (!WebhookRetryService.shouldRetry(result.responseStatus, newAttemptsCount, sub.max_retries)) {
      // Exhausted retries
      await WebhookDeliveryService.markDeadLetter(
        delivery.id,
        newAttemptsCount,
        result.errorMessage ?? `HTTP ${result.responseStatus ?? 'unknown'}`,
      );
      return true;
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
    return true;
  }
}
