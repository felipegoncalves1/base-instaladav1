import { WebhookRetryService } from '../services/WebhookRetryService';

describe('WebhookRetryService', () => {
  describe('isSuccess', () => {
    it('202 is success', () => expect(WebhookRetryService.isSuccess(202)).toBe(true));
    it('409 is success (idempotent)', () => expect(WebhookRetryService.isSuccess(409)).toBe(true));
    it('200 is success (any 2xx — etapa 9b, item 5)', () => expect(WebhookRetryService.isSuccess(200)).toBe(true));
    it('204 and 299 are success; 300 is not', () => {
      expect(WebhookRetryService.isSuccess(204)).toBe(true);
      expect(WebhookRetryService.isSuccess(299)).toBe(true);
      expect(WebhookRetryService.isSuccess(300)).toBe(false);
    });
    it('null is not success', () => expect(WebhookRetryService.isSuccess(null)).toBe(false));
  });

  describe('isDefinitiveFailure', () => {
    it.each([400, 401, 403, 422])('%i is definitive failure', (status) => {
      expect(WebhookRetryService.isDefinitiveFailure(status)).toBe(true);
    });
    it('500 is not definitive failure (retryable)', () => {
      expect(WebhookRetryService.isDefinitiveFailure(500)).toBe(false);
    });
    it('null is not definitive failure (timeout → retry)', () => {
      expect(WebhookRetryService.isDefinitiveFailure(null)).toBe(false);
    });
  });

  describe('shouldRetry', () => {
    const maxRetries = 5;

    it('null (timeout) → should retry', () => {
      expect(WebhookRetryService.shouldRetry(null, 1, maxRetries)).toBe(true);
    });
    it('429 → should retry', () => {
      expect(WebhookRetryService.shouldRetry(429, 1, maxRetries)).toBe(true);
    });
    it('500 → should retry', () => {
      expect(WebhookRetryService.shouldRetry(500, 1, maxRetries)).toBe(true);
    });
    it('502, 503 → should retry', () => {
      expect(WebhookRetryService.shouldRetry(502, 2, maxRetries)).toBe(true);
      expect(WebhookRetryService.shouldRetry(503, 3, maxRetries)).toBe(true);
    });
    it('400 → should NOT retry (definitive failure)', () => {
      expect(WebhookRetryService.shouldRetry(400, 1, maxRetries)).toBe(false);
    });
    it('202 → should NOT retry (success)', () => {
      expect(WebhookRetryService.shouldRetry(202, 1, maxRetries)).toBe(false);
    });
    it('attemptsCount >= maxRetries → should NOT retry', () => {
      expect(WebhookRetryService.shouldRetry(500, 5, maxRetries)).toBe(false);
      expect(WebhookRetryService.shouldRetry(500, 6, maxRetries)).toBe(false);
    });
  });

  describe('nextRetryAt', () => {
    const before = Date.now();

    it('attempt 1 → delay ~1 min', () => {
      const next = WebhookRetryService.nextRetryAt(1, null, null);
      const diffMs = next.getTime() - Date.now();
      expect(diffMs).toBeGreaterThan(55_000);
      expect(diffMs).toBeLessThan(65_000);
    });

    it('attempt 2 → delay ~5 min', () => {
      const next = WebhookRetryService.nextRetryAt(2, null, null);
      const diffMs = next.getTime() - Date.now();
      expect(diffMs).toBeGreaterThan(295_000);
      expect(diffMs).toBeLessThan(305_000);
    });

    it('attempt 4 → delay ~1 hour', () => {
      const next = WebhookRetryService.nextRetryAt(4, null, null);
      const diffMs = next.getTime() - Date.now();
      expect(diffMs).toBeGreaterThan(3_595_000);
      expect(diffMs).toBeLessThan(3_605_000);
    });

    it('Retry-After takes priority over default delay', () => {
      const next = WebhookRetryService.nextRetryAt(1, null, 120_000); // 2 min
      const diffMs = next.getTime() - Date.now();
      expect(diffMs).toBeGreaterThan(115_000);
      expect(diffMs).toBeLessThan(125_000);
    });

    it('custom retry_strategy_json is respected', () => {
      const strategy = JSON.stringify({ delays: [0, 10_000, 20_000] });
      const next = WebhookRetryService.nextRetryAt(1, strategy, null);
      const diffMs = next.getTime() - Date.now();
      expect(diffMs).toBeGreaterThan(9_000);
      expect(diffMs).toBeLessThan(11_000);
    });

    it('falls back to last delay when index exceeds array', () => {
      const strategy = JSON.stringify({ delays: [0, 10_000] });
      const next = WebhookRetryService.nextRetryAt(5, strategy, null);
      const diffMs = next.getTime() - Date.now();
      expect(diffMs).toBeGreaterThan(9_000);
      expect(diffMs).toBeLessThan(11_000);
    });

    it('jitter is off by default (no retry_strategy_json) — exact table value, unchanged from before', () => {
      const next = WebhookRetryService.nextRetryAt(1, null, null);
      const diffMs = next.getTime() - Date.now();
      expect(diffMs).toBeGreaterThan(55_000);
      expect(diffMs).toBeLessThan(65_000);
    });

    it('applies jitter when jitterPercent is set in retry_strategy_json', () => {
      const strategy = JSON.stringify({ delays: [0, 60_000], jitterPercent: 20 });
      const next = WebhookRetryService.nextRetryAt(1, strategy, null);
      const diffMs = next.getTime() - Date.now();
      expect(diffMs).toBeGreaterThanOrEqual(47_000);
      expect(diffMs).toBeLessThanOrEqual(73_000);
    });

    it('never jitters a Retry-After-driven delay, even if jitterPercent is set', () => {
      const strategy = JSON.stringify({ jitterPercent: 50 });
      const next = WebhookRetryService.nextRetryAt(1, strategy, 120_000);
      const diffMs = next.getTime() - Date.now();
      expect(diffMs).toBeGreaterThan(115_000);
      expect(diffMs).toBeLessThan(125_000);
    });
  });

  describe('applyJitter', () => {
    it('returns the exact delay when jitterPercent is 0', () => {
      expect(WebhookRetryService.applyJitter(60_000, 0)).toBe(60_000);
    });

    it('returns 0 when delayMs is 0 (immediate first attempt)', () => {
      expect(WebhookRetryService.applyJitter(0, 20)).toBe(0);
    });

    it('stays within ± jitterPercent of the base delay', () => {
      for (let i = 0; i < 200; i++) {
        const result = WebhookRetryService.applyJitter(60_000, 20);
        expect(result).toBeGreaterThanOrEqual(48_000);
        expect(result).toBeLessThanOrEqual(72_000);
      }
    });

    it('never returns a negative delay even at 100% jitter', () => {
      for (let i = 0; i < 200; i++) {
        expect(WebhookRetryService.applyJitter(1_000, 100)).toBeGreaterThanOrEqual(0);
      }
    });
  });
});
