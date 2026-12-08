// ─── CNPJ numérico e alfanumérico (Receita Federal, IN RFB 2.229/2024) ────────
// Formato: 12 caracteres [A-Z0-9] (raiz + ordem) + 2 dígitos verificadores [0-9].
// O DV usa o módulo 11 de sempre, com o valor de cada caractere = código ASCII − 48
// ('0'…'9' → 0…9, 'A' → 17 … 'Z' → 42). CNPJs só numéricos continuam válidos.

const PUNCTUATION_RE = /[.\-/\s]/g;
const FORMAT_RE = /^[A-Z0-9]{12}\d{2}$/;
const DV1_WEIGHTS = [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
const DV2_WEIGHTS = [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];

/** Sem pontuação e em maiúsculas ("12.abc.345/01de-35" → "12ABC34501DE35"). */
export function normalizeCnpj(value: string): string {
  return String(value ?? '').replace(PUNCTUATION_RE, '').toUpperCase();
}

/** 12 letras ou números + 2 dígitos (não confere o DV). */
export function isCnpjFormat(value: string): boolean {
  return FORMAT_RE.test(normalizeCnpj(value));
}

function checkDigit(chars: string, weights: number[]): number {
  const sum = weights.reduce((acc, weight, i) => acc + (chars.charCodeAt(i) - 48) * weight, 0);
  const remainder = sum % 11;
  return remainder < 2 ? 0 : 11 - remainder;
}

/** Formato + dígitos verificadores. Recusa sequências repetidas ("00000000000000"). */
export function isValidCnpj(value: string): boolean {
  const cnpj = normalizeCnpj(value);
  if (!FORMAT_RE.test(cnpj) || /^(.)\1{13}$/.test(cnpj)) return false;
  const dv1 = checkDigit(cnpj.slice(0, 12), DV1_WEIGHTS);
  const dv2 = checkDigit(cnpj.slice(0, 12) + dv1, DV2_WEIGHTS);
  return cnpj.endsWith(`${dv1}${dv2}`);
}

/** "12ABC34501DE35" → "12.ABC.345/01DE-35"; valores fora do formato voltam como vieram. */
export function formatCnpj(value: string | null | undefined): string | null {
  if (!value) return null;
  const cnpj = normalizeCnpj(value);
  if (!FORMAT_RE.test(cnpj)) return value;
  return `${cnpj.slice(0, 2)}.${cnpj.slice(2, 5)}.${cnpj.slice(5, 8)}/${cnpj.slice(8, 12)}-${cnpj.slice(12)}`;
}

export const CNPJ_FORMAT_MESSAGE = 'CNPJ inválido. Informe 14 caracteres: 12 letras ou números e 2 dígitos finais.';
export const CNPJ_DV_MESSAGE = 'CNPJ inválido: os dígitos verificadores não conferem.';
