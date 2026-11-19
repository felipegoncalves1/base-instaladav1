import { WebhookSignatureService } from '../services/WebhookSignatureService';

describe('WebhookSignatureService', () => {
  const body   = '{"eventId":"abc-123","eventType":"ciclo.criado"}';
  const secret = 'my-webhook-secret';

  describe('sign', () => {
    it('returns signature prefixed with sha256=', () => {
      const sig = WebhookSignatureService.sign(body, secret);
      expect(sig).toMatch(/^sha256=[0-9a-f]{64}$/);
    });

    it('produces deterministic output for same input', () => {
      const s1 = WebhookSignatureService.sign(body, secret);
      const s2 = WebhookSignatureService.sign(body, secret);
      expect(s1).toBe(s2);
    });

    it('produces different signature for different body', () => {
      const s1 = WebhookSignatureService.sign(body, secret);
      const s2 = WebhookSignatureService.sign(body + ' ', secret);
      expect(s1).not.toBe(s2);
    });

    it('produces different signature for different secret', () => {
      const s1 = WebhookSignatureService.sign(body, 'secret-a');
      const s2 = WebhookSignatureService.sign(body, 'secret-b');
      expect(s1).not.toBe(s2);
    });
  });

  describe('verify', () => {
    it('returns true for correct signature', () => {
      const sig = WebhookSignatureService.sign(body, secret);
      expect(WebhookSignatureService.verify(body, sig, secret)).toBe(true);
    });

    it('returns false for wrong secret', () => {
      const sig = WebhookSignatureService.sign(body, secret);
      expect(WebhookSignatureService.verify(body, sig, 'wrong-secret')).toBe(false);
    });

    it('returns false for tampered body', () => {
      const sig = WebhookSignatureService.sign(body, secret);
      expect(WebhookSignatureService.verify(body + 'x', sig, secret)).toBe(false);
    });

    it('returns false for malformed signature', () => {
      expect(WebhookSignatureService.verify(body, 'sha256=invalidhex', secret)).toBe(false);
    });
  });
});
