import { DomainEventService } from './DomainEventService';
import { WebhookSecretCryptoService } from './WebhookSecretCryptoService';
import { WebhookSignatureService } from './WebhookSignatureService';
import type { HttpDispatchResult, SendWebhookParams } from '../types/webhook.types';

const MAX_RESPONSE_BODY_BYTES = 10 * 1024; // 10 KB

// These headers are owned by the dispatcher and cannot be overridden by custom headers_json.
const PROTECTED_HEADERS = new Set([
  'content-type',
  'x-bi-event-id',
  'x-bi-event-type',
  'x-bi-event-version',
  'x-bi-correlation-id',
  'x-bi-timestamp',
  'x-bi-idempotency-key',
  'x-bi-signature',
]);

export class WebhookHttpClientService {
  static async send(params: SendWebhookParams): Promise<HttpDispatchResult> {
    const startedAt = Date.now();

    // Decrypt secret in memory — never log this value
    const secret = WebhookSecretCryptoService.decrypt(params.secretEncrypted);

    // Build canonical headers
    const headers: Record<string, string> = {
      'Content-Type':           'application/json',
      'x-bi-event-id':          params.eventId,
      'x-bi-event-type':        params.eventType,
      'x-bi-event-version':     params.schemaVersion,
      'x-bi-correlation-id':    params.correlationId ?? '',
      'x-bi-timestamp':         params.occurredAt,
      'x-bi-idempotency-key':   params.idempotencyKey,
    };

    // Merge custom headers (blocked from overriding protected ones)
    if (params.headersJson) {
      try {
        const custom = JSON.parse(params.headersJson) as Record<string, string>;
        for (const [k, v] of Object.entries(custom)) {
          if (typeof v === 'string' && !PROTECTED_HEADERS.has(k.toLowerCase())) {
            headers[k] = v;
          }
        }
      } catch {
        // malformed headers_json — ignore, proceed with canonical headers only
      }
    }

    // Sign body and add signature header
    const signature = WebhookSignatureService.sign(params.payloadJson, secret);
    headers['x-bi-signature'] = signature;

    // Mask request headers for logging (never log raw Authorization etc.)
    const requestHeadersMasked = DomainEventService.maskSensitiveData(
      headers as unknown as Record<string, unknown>,
    ) as Record<string, string>;

    let responseStatus: number | null = null;
    let responseHeaders: Record<string, string> = {};
    let responseBodyTruncated = '';
    let retryAfterMs: number | null = null;
    let errorMessage: string | null = null;

    const controller = new AbortController();
    const timeoutHandle = setTimeout(() => controller.abort(), params.timeoutMs);

    try {
      const response = await fetch(params.targetUrl, {
        method:  params.httpMethod.toUpperCase(),
        headers,
        body:    params.payloadJson,
        signal:  controller.signal,
      });

      responseStatus = response.status;

      // Collect response headers
      response.headers.forEach((value: string, key: string) => {
        responseHeaders[key] = value;
      });

      // Extract Retry-After (seconds)
      const retryAfterHeader = response.headers.get('retry-after');
      if (retryAfterHeader) {
        const seconds = parseInt(retryAfterHeader, 10);
        if (!isNaN(seconds) && seconds > 0) retryAfterMs = seconds * 1000;
      }

      // Read body (truncated to 10 KB)
      const text = await response.text();
      responseBodyTruncated =
        text.length > MAX_RESPONSE_BODY_BYTES
          ? text.slice(0, MAX_RESPONSE_BODY_BYTES) + '...[truncated]'
          : text;

    } catch (err: any) {
      errorMessage =
        err?.name === 'AbortError'
          ? `Request timeout after ${params.timeoutMs}ms`
          : (err?.message ?? 'Network error');
    } finally {
      clearTimeout(timeoutHandle);
    }

    const durationMs = Date.now() - startedAt;

    // Mask response headers before returning
    const maskedResponseHeaders = DomainEventService.maskSensitiveData(
      responseHeaders as unknown as Record<string, unknown>,
    ) as Record<string, string>;

    return {
      responseStatus,
      requestHeadersMasked,
      responseHeaders: maskedResponseHeaders,
      responseBodyTruncated,
      durationMs,
      retryAfterMs,
      errorMessage,
    };
  }
}
