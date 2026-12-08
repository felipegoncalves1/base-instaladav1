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

/** CPF, CNPJ e telefone formatados dentro de texto livre ("Contato (11) 98765-4321"). */
const EMBEDDED_PII: Array<{ pattern: RegExp; tail: number }> = [
  { pattern: /\b\d{3}\.\d{3}\.\d{3}-\d{2}\b/g, tail: 2 },
  { pattern: /\b\d{2}\.\d{3}\.\d{3}\/\d{4}-\d{2}\b/g, tail: 4 },
  { pattern: /\(\d{2}\)\s?\d{4,5}-?\d{4}\b/g, tail: 2 },
];

/** Só dígitos e pontuação de documento/telefone — sem letras. */
function looksNumeric(value: string): boolean {
  return /^[\d\s().+\-/]+$/.test(value.trim());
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

  // Detecção pelo conteúdo só vale para texto numérico ("(11) 98765-4321",
  // "123.456.789-09"): o código "BI-2026-000001" tem 10 dígitos e era mascarado
  // como telefone na auditoria e nos eventos. Pelo nome do campo continua valendo.
  const numeric = looksNumeric(nextValue);

  if (normalizedKey.includes('cpf') || (numeric && looksLikeCpf(nextValue))) {
    return maskDigitsPreservingTail(nextValue, 2);
  }

  if (normalizedKey.includes('cnpj') || (numeric && looksLikeCnpj(nextValue))) {
    return maskDigitsPreservingTail(nextValue, 4);
  }

  if (
    normalizedKey.includes('telefone') ||
    normalizedKey.includes('phone') ||
    normalizedKey.includes('celular') ||
    (numeric && looksLikePhone(nextValue))
  ) {
    return maskDigitsPreservingTail(nextValue, 2);
  }

  // Texto livre (com letras): mascara só o que tem formato inequívoco de documento ou telefone.
  if (!numeric) {
    for (const { pattern, tail } of EMBEDDED_PII) {
      nextValue = nextValue.replace(pattern, (match) => maskDigitsPreservingTail(match, tail));
    }
  }

  return nextValue;
}

function sanitizeValue(value: unknown, key = ''): unknown {
  // Date é objeto sem chaves próprias: sem isto virava {} na auditoria e nos eventos.
  if (value instanceof Date) {
    return Number.isNaN(value.getTime()) ? null : value.toISOString();
  }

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

/** Senha mascarada que as telas de configuração (SMTP/LDAP) recebem no lugar da gravada. */
export const MASKED_SECRET_PLACEHOLDER = '********';

/**
 * Senha digitada na tela que pode ser usada como veio: texto não vazio e diferente do
 * marcador "********". Vazia ou mascarada = usar a senha gravada.
 */
export function isUsableSubmittedSecret(value: unknown): value is string {
  return typeof value === 'string' && value !== '' && value !== MASKED_SECRET_PLACEHOLDER;
}
