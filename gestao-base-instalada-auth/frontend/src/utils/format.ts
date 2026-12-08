// ─── Formatação pt-BR para exibição (UX-036) ─────────────────────────────────
// Sempre use estas funções para mostrar datas, valores e documentos.
// Não alteram o que é enviado à API.

import { format, formatDistanceToNow, isValid, parseISO } from 'date-fns';
import { ptBR } from 'date-fns/locale';
import { isCNPJFormat, maskCNPJ, maskCPF, maskPhone } from './masks';

export type DateInput = string | number | Date | null | undefined;

const EMPTY = '—';

// "2026-06-15" ou "2026-06-15T00:00:00(.000)(Z)" → data sem hora (sem fuso).
const DATE_ONLY_RE = /^(\d{4})-(\d{2})-(\d{2})(?:[T ]00:00:00(?:\.0+)?(?:Z|[+-]00:?00)?)?$/;

function toDate(value: DateInput): Date | null {
  if (value === null || value === undefined || value === '') return null;
  if (value instanceof Date) return isValid(value) ? value : null;
  if (typeof value === 'number') {
    const d = new Date(value);
    return isValid(d) ? d : null;
  }
  const trimmed = value.trim();
  const dateOnly = DATE_ONLY_RE.exec(trimmed);
  if (dateOnly) {
    const [, y, m, d] = dateOnly;
    const local = new Date(Number(y), Number(m) - 1, Number(d));
    return isValid(local) ? local : null;
  }
  // MySQL "2026-06-15 10:20:30" → ISO
  const iso = /^\d{4}-\d{2}-\d{2} \d{2}:\d{2}/.test(trimmed) ? trimmed.replace(' ', 'T') : trimmed;
  const parsed = parseISO(iso);
  if (isValid(parsed)) return parsed;
  const fallback = new Date(trimmed);
  return isValid(fallback) ? fallback : null;
}

/** True quando o valor representa só uma data (sem horário significativo). */
function isDateOnly(value: DateInput): boolean {
  return typeof value === 'string' && DATE_ONLY_RE.test(value.trim());
}

/**
 * Data no formato dd/MM/aaaa. Datas sem hora vindas da API ("2026-06-15")
 * nunca mudam de dia por causa do fuso.
 */
export function formatDate(value: DateInput, fallback: string = EMPTY): string {
  const d = toDate(value);
  return d ? format(d, 'dd/MM/yyyy', { locale: ptBR }) : fallback;
}

/** Data e hora no formato dd/MM/aaaa HH:mm (independente do idioma do navegador). */
export function formatDateTime(value: DateInput, fallback: string = EMPTY): string {
  if (isDateOnly(value)) return formatDate(value, fallback);
  const d = toDate(value);
  return d ? format(d, 'dd/MM/yyyy HH:mm', { locale: ptBR }) : fallback;
}

/** Data e hora com segundos (auditoria, logs): dd/MM/aaaa HH:mm:ss. */
export function formatDateTimeSeconds(value: DateInput, fallback: string = EMPTY): string {
  if (isDateOnly(value)) return formatDate(value, fallback);
  const d = toDate(value);
  return d ? format(d, 'dd/MM/yyyy HH:mm:ss', { locale: ptBR }) : fallback;
}

/** Tempo relativo em pt-BR: "há 3 dias". */
export function formatRelative(value: DateInput, fallback: string = EMPTY): string {
  const d = toDate(value);
  return d ? formatDistanceToNow(d, { addSuffix: true, locale: ptBR }) : fallback;
}

/** Valor para `<input type="date">` (aaaa-MM-dd) a partir de qualquer data da API. */
export function toDateInputValue(value: DateInput): string {
  const d = toDate(value);
  return d ? format(d, 'yyyy-MM-dd') : '';
}

// ─── Números e moeda ─────────────────────────────────────────────────────────

const toNumber = (value: number | string | null | undefined): number | null => {
  if (value === null || value === undefined || value === '') return null;
  const n = typeof value === 'number' ? value : Number(String(value).replace(',', '.'));
  return Number.isFinite(n) ? n : null;
};

/** Moeda em reais: R$ 1.234,56. */
export function formatMoney(value: number | string | null | undefined, fallback: string = EMPTY): string {
  const n = toNumber(value);
  return n === null ? fallback : new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' }).format(n);
}

/** Número com separadores pt-BR: 12.345 ou 12.345,67. */
export function formatNumber(
  value: number | string | null | undefined,
  options: { decimals?: number; fallback?: string } = {},
): string {
  const n = toNumber(value);
  if (n === null) return options.fallback ?? EMPTY;
  const { decimals } = options;
  return new Intl.NumberFormat('pt-BR', decimals === undefined
    ? undefined
    : { minimumFractionDigits: decimals, maximumFractionDigits: decimals }).format(n);
}

/** Pluralização simples: pluralize(1, 'item', 'itens') → "1 item". */
export function pluralize(count: number, singular: string, plural: string): string {
  return `${formatNumber(count)} ${count === 1 ? singular : plural}`;
}

// ─── Documentos ──────────────────────────────────────────────────────────────

const digits = (value: string) => value.replace(/\D/g, '');

/** CNPJ com máscara (99.888.777/0001-66 ou 12.ABC.345/01DE-35). Valores fora do formato voltam como vieram. */
export function formatCNPJ(value: string | null | undefined, fallback: string = EMPTY): string {
  if (!value) return fallback;
  return isCNPJFormat(value) ? maskCNPJ(value) : value;
}

/** CPF com máscara (123.456.789-01). Valores incompletos voltam como vieram. */
export function formatCPF(value: string | null | undefined, fallback: string = EMPTY): string {
  if (!value) return fallback;
  return digits(value).length === 11 ? maskCPF(value) : value;
}

/** CPF ou CNPJ conforme a quantidade de dígitos. */
export function formatDocument(value: string | null | undefined, fallback: string = EMPTY): string {
  if (!value) return fallback;
  const len = digits(value).length;
  if (len === 14) return maskCNPJ(value);
  if (len === 11) return maskCPF(value);
  return value;
}

/** Telefone: (11) 98765-4321. */
export function formatPhone(value: string | null | undefined, fallback: string = EMPTY): string {
  if (!value) return fallback;
  const len = digits(value).length;
  return len >= 10 && len <= 11 ? maskPhone(value) : value;
}
