import { WebhookSecretCryptoService } from '../services/WebhookSecretCryptoService';

// 32 bytes = 64 hex chars
const TEST_KEY = 'a'.repeat(64);

beforeEach(() => {
  process.env.WEBHOOK_ENCRYPTION_KEY = TEST_KEY;
});

afterEach(() => {
  delete process.env.WEBHOOK_ENCRYPTION_KEY;
});

describe('WebhookSecretCryptoService', () => {
  describe('encrypt / decrypt roundtrip', () => {
    it('decrypts to original plaintext', () => {
      const plain = 'my-super-secret-value';
      const encrypted = WebhookSecretCryptoService.encrypt(plain);
      expect(WebhookSecretCryptoService.decrypt(encrypted)).toBe(plain);
    });

    it('produces different ciphertext for same plaintext (random IV)', () => {
      const plain = 'same-secret';
      const c1 = WebhookSecretCryptoService.encrypt(plain);
      const c2 = WebhookSecretCryptoService.encrypt(plain);
      expect(c1).not.toBe(c2);
    });

    it('ciphertext format is iv:authTag:ciphertext (3 parts)', () => {
      const encrypted = WebhookSecretCryptoService.encrypt('test');
      const parts = encrypted.split(':');
      expect(parts).toHaveLength(3);
      // IV = 12 bytes = 24 hex chars
      expect(parts[0]).toHaveLength(24);
      // authTag = 16 bytes = 32 hex chars
      expect(parts[1]).toHaveLength(32);
      // ciphertext is non-empty
      expect(parts[2].length).toBeGreaterThan(0);
    });

    it('isValidFormat returns true for correctly formatted ciphertext', () => {
      const encrypted = WebhookSecretCryptoService.encrypt('test');
      expect(WebhookSecretCryptoService.isValidFormat(encrypted)).toBe(true);
    });

    it('isValidFormat returns false for arbitrary string', () => {
      expect(WebhookSecretCryptoService.isValidFormat('not:valid')).toBe(false);
      expect(WebhookSecretCryptoService.isValidFormat('abc')).toBe(false);
    });
  });

  describe('error handling', () => {
    it('throws when WEBHOOK_ENCRYPTION_KEY is not set', () => {
      delete process.env.WEBHOOK_ENCRYPTION_KEY;
      expect(() => WebhookSecretCryptoService.encrypt('test')).toThrow('WEBHOOK_ENCRYPTION_KEY');
    });

    it('throws when WEBHOOK_ENCRYPTION_KEY has wrong length', () => {
      process.env.WEBHOOK_ENCRYPTION_KEY = 'tooshort';
      expect(() => WebhookSecretCryptoService.encrypt('test')).toThrow('32 bytes');
    });

    it('throws when decrypting invalid format', () => {
      expect(() => WebhookSecretCryptoService.decrypt('bad:format')).toThrow('Invalid ciphertext format');
    });

    it('throws when decrypting with wrong key', () => {
      const encrypted = WebhookSecretCryptoService.encrypt('secret');
      process.env.WEBHOOK_ENCRYPTION_KEY = 'b'.repeat(64);
      expect(() => WebhookSecretCryptoService.decrypt(encrypted)).toThrow();
    });
  });
});
