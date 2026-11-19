// Default delay after each failed attempt (indexed by newAttemptsCount).
// Attempt 1 fires immediately (PENDING → first pick-up by worker).
// After attempt 1 fails → delay[1] = 1 min.
// After attempt 2 fails → delay[2] = 5 min. Etc.
const DEFAULT_DELAYS_MS = [0, 60_000, 300_000, 900_000, 3_600_000];

export class WebhookRetryService {
  // 400, 401, 403, 422 — no point retrying
  static isDefinitiveFailure(httpStatus: number | null): boolean {
    if (httpStatus === null) return false;
    return [400, 401, 403, 422].includes(httpStatus);
  }

  // 202 Accepted, 409 Conflict (idempotent) — treat as success
  static isSuccess(httpStatus: number | null): boolean {
    return httpStatus === 202 || httpStatus === 409;
  }

  // null = timeout/network error → retry
  // 429 Too Many Requests → retry (with Retry-After if present)
  // 5xx → retry
  static shouldRetry(
    httpStatus: number | null,
    newAttemptsCount: number,
    maxRetries: number,
  ): boolean {
    if (newAttemptsCount >= maxRetries) return false;
    if (WebhookRetryService.isSuccess(httpStatus)) return false;
    if (WebhookRetryService.isDefinitiveFailure(httpStatus)) return false;
    return true; // null (timeout), 429, 5xx
  }

  static nextRetryAt(
    newAttemptsCount: number,
    retryStrategyJson: string | null,
    retryAfterMs: number | null,
  ): Date {
    // 429 Retry-After header takes priority — it's an explicit instruction from
    // the destination, so it is honored exactly and never jittered.
    if (retryAfterMs && retryAfterMs > 0) {
      return new Date(Date.now() + retryAfterMs);
    }

    let delays = DEFAULT_DELAYS_MS;
    let jitterPercent = 0; // opt-in per subscription — off preserves today's exact timings

    if (retryStrategyJson) {
      try {
        const parsed = JSON.parse(retryStrategyJson) as { delays?: number[]; jitterPercent?: number };
        if (Array.isArray(parsed.delays) && parsed.delays.length > 0) {
          delays = parsed.delays;
        }
        if (typeof parsed.jitterPercent === 'number' && parsed.jitterPercent > 0) {
          jitterPercent = Math.min(parsed.jitterPercent, 100);
        }
      } catch {
        // use defaults
      }
    }

    const baseDelayMs = delays[newAttemptsCount] ?? delays[delays.length - 1] ?? 3_600_000;
    const delayMs = WebhookRetryService.applyJitter(baseDelayMs, jitterPercent);
    return new Date(Date.now() + delayMs);
  }

  // Spreads retries scheduled for the same attempt number across a window
  // (± jitterPercent%) so a burst of failures doesn't all come due — and get
  // retried — at the exact same instant (thundering herd).
  static applyJitter(delayMs: number, jitterPercent: number): number {
    if (jitterPercent <= 0 || delayMs <= 0) return delayMs;
    const spread = delayMs * (jitterPercent / 100);
    const offset = (Math.random() * 2 - 1) * spread; // uniform in [-spread, +spread]
    return Math.max(0, Math.round(delayMs + offset));
  }
}
