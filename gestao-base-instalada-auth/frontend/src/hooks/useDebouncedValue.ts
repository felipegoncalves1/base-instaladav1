import { useEffect, useState } from 'react';

/** Debounce padrão das buscas textuais (UX-031). */
export const DEFAULT_SEARCH_DEBOUNCE_MS = 300;

/**
 * Devolve `value` só depois que ele para de mudar por `delayMs`.
 * Uso típico: `const debounced = useDebouncedValue(search)` e consultar a API com `debounced`.
 */
export function useDebouncedValue<T>(value: T, delayMs: number = DEFAULT_SEARCH_DEBOUNCE_MS): T {
  const [debounced, setDebounced] = useState(value);

  useEffect(() => {
    const timer = setTimeout(() => setDebounced(value), delayMs);
    return () => clearTimeout(timer);
  }, [value, delayMs]);

  return debounced;
}
