import { createCipheriv, createDecipheriv, randomBytes } from 'crypto';

const ALGORITHM = 'aes-256-gcm';
const IV_LENGTH = 12;   // 96-bit IV recommended for GCM
const TAG_LENGTH = 16;  // 128-bit auth tag

function getKey(): Buffer {
  const raw = process.env.WEBHOOK_ENCRYPTION_KEY;
  if (!raw || raw.trim() === '') {
    throw new Error('[WebhookSecretCrypto] WEBHOOK_ENCRYPTION_KEY is not set');
  }
  let buf: Buffer;
  if (/^[0-9a-fA-F]{64}$/.test(raw.trim())) {
    buf = Buffer.from(raw.trim(), 'hex');
  } else {
    buf = Buffer.from(raw.trim(), 'base64');
  }
  if (buf.length !== 32) {
    throw new Error(
      '[WebhookSecretCrypto] WEBHOOK_ENCRYPTION_KEY must be 32 bytes (64 hex chars or 44 base64 chars)',
    );
  }
  return buf;
}

// Stored format: "<iv_hex>:<authTag_hex>:<ciphertext_hex>"
export class WebhookSecretCryptoService {
  static encrypt(plaintext: string): string {
    const key = getKey();
    const iv = randomBytes(IV_LENGTH);
    const cipher = createCipheriv(ALGORITHM, key, iv);
    const encrypted = Buffer.concat([cipher.update(plaintext, 'utf8'), cipher.final()]);
    const authTag = cipher.getAuthTag();
    return `${iv.toString('hex')}:${authTag.toString('hex')}:${encrypted.toString('hex')}`;
  }

  static decrypt(ciphertext: string): string {
    const key = getKey();
    const parts = ciphertext.split(':');
    if (parts.length !== 3) {
      throw new Error('[WebhookSecretCrypto] Invalid ciphertext format — expected iv:authTag:ciphertext');
    }
    const [ivHex, authTagHex, encryptedHex] = parts;
    const iv = Buffer.from(ivHex, 'hex');
    const authTag = Buffer.from(authTagHex, 'hex');
    const encrypted = Buffer.from(encryptedHex, 'hex');
    const decipher = createDecipheriv(ALGORITHM, key, iv);
    decipher.setAuthTag(authTag);
    const decrypted = Buffer.concat([decipher.update(encrypted), decipher.final()]);
    return decrypted.toString('utf8');
  }

  static isValidFormat(ciphertext: string): boolean {
    const parts = ciphertext.split(':');
    if (parts.length !== 3) return false;
    const [ivHex, authTagHex, encryptedHex] = parts;
    return (
      ivHex.length === IV_LENGTH * 2 &&
      authTagHex.length === TAG_LENGTH * 2 &&
      /^[0-9a-f]+$/i.test(encryptedHex)
    );
  }
}
