// ─── Máscaras de entrada — sem dependências externas ─────────────────────────

// ── CNPJ: ##.###.###/####-## — numérico ou alfanumérico (Receita, 2026) ─────
// As 12 primeiras posições aceitam letras ou números; as 2 últimas (DV), só números.
const CNPJ_RE = /^[A-Z0-9]{12}\d{2}$/;

/** Sem pontuação e em maiúsculas ("12.abc.345/01de-35" → "12ABC34501DE35"). */
export function normalizeCNPJ(value: string): string {
  return String(value ?? '').toUpperCase().replace(/[^A-Z0-9]/g, '');
}

/** 12 letras ou números + 2 dígitos (o DV é conferido pela API). */
export function isCNPJFormat(value: string): boolean {
  return CNPJ_RE.test(normalizeCNPJ(value));
}

export function maskCNPJ(value: string): string {
  let d = '';
  for (const ch of normalizeCNPJ(value)) {
    if (d.length >= 14) break;
    if (d.length >= 12 && !/\d/.test(ch)) continue; // DV: só números
    d += ch;
  }
  if (d.length <= 2) return d;
  if (d.length <= 5) return `${d.slice(0, 2)}.${d.slice(2)}`;
  if (d.length <= 8) return `${d.slice(0, 2)}.${d.slice(2, 5)}.${d.slice(5)}`;
  if (d.length <= 12) return `${d.slice(0, 2)}.${d.slice(2, 5)}.${d.slice(5, 8)}/${d.slice(8)}`;
  return `${d.slice(0, 2)}.${d.slice(2, 5)}.${d.slice(5, 8)}/${d.slice(8, 12)}-${d.slice(12, 14)}`;
}

/** CNPJ sem máscara, para enviar à API (letras e números). */
export function rawCNPJ(masked: string): string {
  return normalizeCNPJ(masked);
}

// ── CPF: ###.###.###-## ──────────────────────────────────────────────────────
export function maskCPF(value: string): string {
  const d = value.replace(/\D/g, '').slice(0, 11);
  if (d.length <= 3) return d;
  if (d.length <= 6) return `${d.slice(0, 3)}.${d.slice(3)}`;
  if (d.length <= 9) return `${d.slice(0, 3)}.${d.slice(3, 6)}.${d.slice(6)}`;
  return `${d.slice(0, 3)}.${d.slice(3, 6)}.${d.slice(6, 9)}-${d.slice(9, 11)}`;
}

// ── Celular: (##) #####-#### ou Telefone: (##) ####-#### ────────────────────
export function maskPhone(value: string): string {
  const d = value.replace(/\D/g, '').slice(0, 11);
  if (d.length <= 2) return d.length ? `(${d}` : '';
  if (d.length <= 6) return `(${d.slice(0, 2)}) ${d.slice(2)}`;
  if (d.length <= 10) return `(${d.slice(0, 2)}) ${d.slice(2, 6)}-${d.slice(6)}`;
  // Celular com 11 dígitos: (##) #####-####
  return `(${d.slice(0, 2)}) ${d.slice(2, 7)}-${d.slice(7, 11)}`;
}

// ── CEP: #####-### ──────────────────────────────────────────────────────────
export function maskCEP(value: string): string {
  const d = value.replace(/\D/g, '').slice(0, 8);
  if (d.length <= 5) return d;
  return `${d.slice(0, 5)}-${d.slice(5)}`;
}

// ── Moeda BRL: R$ #.###,## (preenchimento da direita para esquerda) ──────────
//
// Comportamento: o usuário digita dígitos e eles preenchem da direita.
// Ex: digitar "1" → "R$ 0,01" | "12" → "R$ 0,12" | "1234" → "R$ 12,34"
//
// Para COLAR um valor já formatado (ex: "1234.56"), os dígitos são "123456"
// → "R$ 1.234,56". Para colar um inteiro "1234" → "R$ 12,34" (comportamento
// intencional do modelo de preenchimento R→L).
export function maskBRL(value: string): string {
  const digits = value.replace(/\D/g, '');
  if (!digits) return '';
  const padded = digits.padStart(3, '0');
  const cents = padded.slice(-2);
  const reais = parseInt(padded.slice(0, -2), 10);
  const reaisFormatted = reais.toLocaleString('pt-BR');
  return `R$ ${reaisFormatted},${cents}`;
}

// Converte número para string BRL formatada (para carregar valores da API)
// Ex: numberToBRL(1234.56) → "R$ 1.234,56"
export function numberToBRL(value: number | string | null | undefined): string {
  if (value == null || value === '') return '';
  const n = Number(value);
  if (isNaN(n)) return '';
  const cents = Math.round(n * 100);
  return maskBRL(cents.toString());
}

// Converte string BRL formatada de volta para número (para enviar ao backend)
// Ex: parseBRL("R$ 1.234,56") → 1234.56
export function parseBRL(masked: string): number | null {
  if (!masked || !masked.trim()) return null;
  const cleaned = masked
    .replace(/R\$\s*/g, '')
    .replace(/\./g, '')      // remove thousand separators
    .replace(',', '.');       // decimal comma → point
  const n = parseFloat(cleaned);
  return isNaN(n) ? null : n;
}

// Formata número para exibição em tela (somente leitura / tabelas)
// Ex: 1234.56 → "R$ 1.234,56"
export function formatBRLDisplay(value: number | string | null | undefined): string {
  if (value == null || value === '') return '—';
  const n = Number(value);
  if (isNaN(n)) return '—';
  return new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' }).format(n);
}

// ── Placa veicular BR: AAA-0000 ou AAA-0A00 (Mercosul) ──────────────────────
export function maskPlaca(value: string): string {
  const d = value.toUpperCase().replace(/[^A-Z0-9]/g, '').slice(0, 7);
  if (d.length <= 3) return d;
  return `${d.slice(0, 3)}-${d.slice(3)}`;
}
