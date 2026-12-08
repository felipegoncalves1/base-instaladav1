// ─── Busca sem diferenciar acentos e maiúsculas (UX-031) ─────────────────────

/** "São Paulo" → "sao paulo". Remove acentos, espaços extras e caixa. */
export function normalizeText(value: string | number | null | undefined): string {
  if (value === null || value === undefined) return '';
  return String(value)
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .toLowerCase()
    .replace(/\s+/g, ' ')
    .trim();
}

/** True quando `text` contém `query`, ignorando acentos e caixa. Query vazia sempre casa. */
export function matchesSearch(text: string | number | null | undefined, query: string | null | undefined): boolean {
  const q = normalizeText(query);
  if (!q) return true;
  return normalizeText(text).includes(q);
}

/**
 * Filtra uma lista pelos campos informados, ignorando acentos e caixa.
 * Todas as palavras da busca precisam aparecer em algum dos campos.
 */
export function filterBySearch<T>(
  items: T[],
  query: string | null | undefined,
  fields: (item: T) => Array<string | number | null | undefined>,
): T[] {
  const terms = normalizeText(query).split(' ').filter(Boolean);
  if (terms.length === 0) return items;
  return items.filter(item => {
    const haystack = normalizeText(fields(item).filter(v => v !== null && v !== undefined).join(' '));
    return terms.every(term => haystack.includes(term));
  });
}

export { useDebouncedValue, DEFAULT_SEARCH_DEBOUNCE_MS } from '../hooks/useDebouncedValue';
