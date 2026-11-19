import { createHmac, timingSafeEqual } from 'crypto';

// Produces: "sha256=<hex>"
// Verified with timing-safe comparison to prevent timing attacks.
export class WebhookSignatureService {
  static sign(rawBody: string, secret: string): string {
    const hmac = createHmac('sha256', secret);
    hmac.update(rawBody, 'utf8');
    return 'sha256=' + hmac.digest('hex');
  }

  static verify(rawBody: string, signature: string, secret: string): boolean {
    try {
      const expected = WebhookSignatureService.sign(rawBody, secret);
      const expectedBuf = Buffer.from(expected, 'utf8');
      const actualBuf = Buffer.from(signature, 'utf8');
      if (expectedBuf.length !== actualBuf.length) return false;
      return timingSafeEqual(expectedBuf, actualBuf);
    } catch {
      return false;
    }
  }
}
