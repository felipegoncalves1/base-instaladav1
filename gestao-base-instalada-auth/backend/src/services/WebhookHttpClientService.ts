import http from 'http';
import https from 'https';
import type { LookupFunction } from 'net';
import { DomainEventService } from './DomainEventService';
import { WebhookSecretCryptoService } from './WebhookSecretCryptoService';
import { WebhookSignatureService } from './WebhookSignatureService';
import { isJsonObject, readStoredJson } from '../utils/storedJson';
import {
  assertLiteralTargetAllowed,
  createSafeLookup,
  isWebhookTargetError,
} from '../utils/ssrfGuard';
import type { HttpDispatchResult, SendWebhookParams } from '../types/webhook.types';

const MAX_RESPONSE_BODY_BYTES = 10 * 1024; // 10 KB
// Lê no máximo isto do corpo da resposta (o suficiente para os 10 KB em qualquer UTF-8) e solta o resto.
const MAX_RESPONSE_READ_BYTES = MAX_RESPONSE_BODY_BYTES * 4 + 4;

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

// Cabeçalhos da própria conexão: o cliente HTTP cuida deles (o `fetch` recusava a maioria e a
// tentativa falhava sempre); um personalizado com esses nomes é ignorado.
const CONNECTION_HEADERS = new Set([
  'host',
  'content-length',
  'transfer-encoding',
  'connection',
  'keep-alive',
  'upgrade',
  'expect',
  'te',
  'trailer',
  'proxy-connection',
]);

/** Mesmo texto do `fetch` (o .NET reproduz): falha de rede/DNS/TLS sem detalhe técnico. */
export const WEBHOOK_NETWORK_ERROR = 'fetch failed';

export const WEBHOOK_SECRET_UNREADABLE_MESSAGE =
  'Não foi possível decifrar o segredo da assinatura (WEBHOOK_ENCRYPTION_KEY ausente ou diferente da usada ao salvar, ou segredo corrompido). '
  + 'Corrija a chave ou salve um novo segredo na assinatura e reprocesse a entrega.';

export function webhookRedirectMessage(status: number): string {
  return `Redirecionamento não seguido (HTTP ${status}): webhooks não seguem redirecionamento. Atualize a URL de destino da assinatura.`;
}

/**
 * Segredo que não decifra (chave ausente/trocada ou valor corrompido): falha de configuração —
 * o despachante põe a entrega em DEAD_LETTER na hora, sem novas tentativas. Antes caía no erro
 * de rede e era reagendada até `max_retries`.
 */
export class WebhookSecretError extends Error {
  constructor() {
    super(WEBHOOK_SECRET_UNREADABLE_MESSAGE);
    this.name = 'WebhookSecretError';
  }
}

export interface WebhookTransportRequest {
  url: URL;
  method: string;
  headers: Record<string, string>;
  body: string;
  timeoutMs: number;
  lookup: LookupFunction;
}

export interface WebhookTransportResponse {
  status: number;
  headers: Record<string, string>;
  body: string;
}

function flattenHeaders(raw: http.IncomingHttpHeaders): Record<string, string> {
  const result: Record<string, string> = {};
  for (const [key, value] of Object.entries(raw)) {
    if (value === undefined) continue;
    result[key] = Array.isArray(value) ? value.join(', ') : String(value);
  }
  return result;
}

function timeoutError(): Error {
  const err = new Error('Request timeout');
  err.name = 'AbortError';
  return err;
}

/**
 * Uma requisição HTTP/HTTPS sem seguir redirecionamento (o 3xx volta como resposta), com
 * conexão nova (sem reaproveitar sockets) aberta só nos endereços que o `lookup` aprovar, e
 * tempo limite cobrindo a resposta inteira (como o `AbortController` do `fetch` fazia).
 */
export function sendHttpRequest(request: WebhookTransportRequest): Promise<WebhookTransportResponse> {
  return new Promise((resolve, reject) => {
    const client = request.url.protocol === 'https:' ? https : http;
    let settled = false;
    let timer: ReturnType<typeof setTimeout> | undefined;
    const settle = (fn: () => void) => {
      if (settled) return;
      settled = true;
      if (timer) clearTimeout(timer);
      fn();
    };

    const req = client.request(
      request.url,
      {
        method: request.method,
        headers: request.headers,
        agent: false,
        lookup: request.lookup,
      },
      (res) => {
        const chunks: Buffer[] = [];
        let size = 0;
        const done = () => settle(() => resolve({
          status: res.statusCode ?? 0,
          headers: flattenHeaders(res.headers),
          body: Buffer.concat(chunks).toString('utf8'),
        }));
        res.on('data', (chunk: Buffer) => {
          if (settled) return;
          chunks.push(chunk);
          size += chunk.length;
          if (size > MAX_RESPONSE_READ_BYTES) {
            done();
            res.destroy();
          }
        });
        res.on('end', done);
        res.on('error', (err) => settle(() => reject(err)));
      },
    );

    timer = setTimeout(() => {
      const err = timeoutError();
      settle(() => reject(err));
      req.destroy(err);
    }, request.timeoutMs);

    req.on('error', (err) => settle(() => reject(err)));
    req.end(request.body);
  });
}

export class WebhookHttpClientService {
  /** Transporte HTTP (substituível nos testes — nenhum teste faz HTTP real). */
  static transport(request: WebhookTransportRequest): Promise<WebhookTransportResponse> {
    return sendHttpRequest(request);
  }

  static async send(params: SendWebhookParams): Promise<HttpDispatchResult> {
    const startedAt = Date.now();

    // Decrypt secret in memory — never log this value
    let secret: string;
    try {
      secret = WebhookSecretCryptoService.decrypt(params.secretEncrypted);
    } catch {
      throw new WebhookSecretError();
    }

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
      // readStoredJson tolera o texto gravado em dobro por versões anteriores (antes os
      // cabeçalhos personalizados viravam "0", "1", …); malformado = ignora.
      const custom = readStoredJson(params.headersJson);
      if (isJsonObject(custom)) {
        for (const [k, v] of Object.entries(custom)) {
          const name = k.toLowerCase();
          if (typeof v === 'string' && !PROTECTED_HEADERS.has(name) && !CONNECTION_HEADERS.has(name)) {
            headers[k] = v;
          }
        }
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
    let blockedTarget = false;

    try {
      const method = params.httpMethod.toUpperCase();
      if (method === 'GET' || method === 'HEAD') {
        // o mesmo erro do fetch (o .NET reproduz)
        throw new TypeError('Request with GET/HEAD method cannot have body.');
      }

      const url = new URL(params.targetUrl);
      // IP literal não passa pelo lookup: confere aqui (o nome é conferido na conexão).
      assertLiteralTargetAllowed(url);

      const wireHeaders: Record<string, string> = {
        Accept: '*/*',
        'User-Agent': 'node',
        ...headers,
        'Content-Length': String(Buffer.byteLength(params.payloadJson, 'utf8')),
      };

      const response = await WebhookHttpClientService.transport({
        url,
        method,
        headers: wireHeaders,
        body: params.payloadJson,
        timeoutMs: params.timeoutMs,
        lookup: createSafeLookup(),
      });

      responseStatus = response.status;
      responseHeaders = { ...response.headers };

      // Extract Retry-After (seconds)
      const retryAfterHeader = response.headers['retry-after'];
      if (retryAfterHeader) {
        const seconds = parseInt(retryAfterHeader, 10);
        if (!isNaN(seconds) && seconds > 0) retryAfterMs = seconds * 1000;
      }

      // Redirecionamento não é seguido (antes o fetch seguia para qualquer destino — SSRF):
      // a tentativa falha e o motivo fica registrado.
      if (response.status >= 300 && response.status < 400) {
        errorMessage = webhookRedirectMessage(response.status);
      }

      // Body (truncated to 10 KB)
      const text = response.body;
      responseBodyTruncated =
        text.length > MAX_RESPONSE_BODY_BYTES
          ? text.slice(0, MAX_RESPONSE_BODY_BYTES) + '...[truncated]'
          : text;

    } catch (err: any) {
      if (isWebhookTargetError(err)) {
        // Destino bloqueado na conexão (DNS trocado depois da conferência): nada foi enviado.
        blockedTarget = true;
        errorMessage = err.message;
      } else if (err?.name === 'AbortError') {
        errorMessage = `Request timeout after ${params.timeoutMs}ms`;
      } else if (err instanceof TypeError) {
        // GET/HEAD com corpo, URL inválida ou cabeçalho personalizado inválido (o fetch também recusava)
        errorMessage = err.message;
      } else {
        errorMessage = WEBHOOK_NETWORK_ERROR;
      }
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
      ...(blockedTarget ? { blockedTarget: true } : {}),
    };
  }
}
