const MASKED_VALUE = '***MASKED***';
const INLINE_SENSITIVE_PATTERN = /\b(authorization|token|access_token|refresh_token|password|senha|secret|client_secret|api[_-]?key|x-api-key|cookie|set-cookie|credential|credentials|bearer|jwt|private_key)\b\s*[:=]\s*([^\s,;]+)/gi;

const SENSITIVE_KEYS = new Set([
  'authorization',
  'token',
  'access_token',
  'refresh_token',
  'password',
  'senha',
  'secret',
  'client_secret',
  'apikey',
  'api_key',
  'x-api-key',
  'cookie',
  'cookies',
  'set-cookie',
  'encrypted_secret_json',
  'credential',
  'credentials',
  'bearer',
  'jwt',
  'private_key',
  'password_hash',
  'password_salt',
  'token_hash',
  'ldap_bind_password',
  'ldap_auth_password',
  'smtp_password',
  'webhook_encryption_key',
]);

const EMAIL_REGEX = /\b([A-Z0-9._%+-]{1,64})@([A-Z0-9.-]+\.[A-Z]{2,})\b/gi;

function digitsOnly(value: string): string {
  return value.replace(/\D/g, '');
}

function looksLikeCpf(value: string): boolean {
  return digitsOnly(value).length === 11;
}

function looksLikeCnpj(value: string): boolean {
  return digitsOnly(value).length === 14;
}

function looksLikePhone(value: string): boolean {
  const length = digitsOnly(value).length;
  return length >= 10 && length <= 13;
}

function maskDigitsPreservingTail(value: string, tailLength: number): string {
  const digits = digitsOnly(value);
  if (digits.length <= tailLength) {
    return MASKED_VALUE;
  }

  const maskedDigits = `${'*'.repeat(Math.max(digits.length - tailLength, 0))}${digits.slice(-tailLength)}`;
  let index = 0;

  return value.replace(/\d/g, () => maskedDigits[index++] || '*');
}

function maskEmail(value: string): string {
  return value.replace(EMAIL_REGEX, (_match, localPart: string, domain: string) => {
    const [domainName, ...suffixParts] = domain.split('.');
    const safeLocal = localPart.length <= 2
      ? `${localPart[0] || '*'}***`
      : `${localPart.slice(0, 2)}***`;
    const safeDomain = domainName.length <= 1
      ? '*'
      : `${domainName[0]}***`;

    return `${safeLocal}@${safeDomain}.${suffixParts.join('.') || '***'}`;
  });
}

function maskStringValue(key: string, value: string): string {
  const normalizedKey = key.toLowerCase();

  if (SENSITIVE_KEYS.has(normalizedKey)) {
    return MASKED_VALUE;
  }

  let nextValue = value.replace(INLINE_SENSITIVE_PATTERN, (_match, sensitiveKey) => `${sensitiveKey}=${MASKED_VALUE}`);
  if (/^bearer\s+.+/i.test(nextValue)) {
    nextValue = `Bearer ${MASKED_VALUE}`;
  }
  if (EMAIL_REGEX.test(nextValue)) {
    EMAIL_REGEX.lastIndex = 0;
    nextValue = maskEmail(nextValue);
  }

  if (normalizedKey.includes('cpf') || looksLikeCpf(nextValue)) {
    return maskDigitsPreservingTail(nextValue, 2);
  }

  if (normalizedKey.includes('cnpj') || looksLikeCnpj(nextValue)) {
    return maskDigitsPreservingTail(nextValue, 4);
  }

  if (
    normalizedKey.includes('telefone') ||
    normalizedKey.includes('phone') ||
    normalizedKey.includes('celular') ||
    looksLikePhone(nextValue)
  ) {
    return maskDigitsPreservingTail(nextValue, 2);
  }

  return nextValue;
}

function sanitizeValue(value: unknown, key = ''): unknown {
  if (Array.isArray(value)) {
    return value.map((item) => sanitizeValue(item, key));
  }

  if (value && typeof value === 'object') {
    const output: Record<string, unknown> = {};

    for (const [childKey, childValue] of Object.entries(value as Record<string, unknown>)) {
      const normalizedChildKey = childKey.toLowerCase();
      output[childKey] = SENSITIVE_KEYS.has(normalizedChildKey)
        ? MASKED_VALUE
        : sanitizeValue(childValue, childKey);
    }

    return output;
  }

  if (typeof value === 'string') {
    return maskStringValue(key, value);
  }

  return value;
}

export function maskSensitiveData<T>(data: T): T {
  return sanitizeValue(data) as T;
}

export function sanitizeForLog<T>(data: T): T {
  return maskSensitiveData(data);
}

export function sanitizePayload<T>(data: T): T {
  return maskSensitiveData(data);
}

export function sanitizeHeaders(headers: Record<string, unknown> | undefined | null): Record<string, unknown> {
  return maskSensitiveData(headers || {});
}

export { MASKED_VALUE };
