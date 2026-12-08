import { useSyncExternalStore } from 'react';

/**
 * Acompanha uma media query CSS. Sem `matchMedia` (testes/SSR), usa `fallback`.
 * Ex.: `const isDesktop = useMediaQuery('(min-width: 1024px)', true)`.
 */
export function useMediaQuery(query: string, fallback = false): boolean {
  const supported = typeof window !== 'undefined' && typeof window.matchMedia === 'function';

  return useSyncExternalStore(
    (onChange) => {
      if (!supported) return () => {};
      const mql = window.matchMedia(query);
      mql.addEventListener?.('change', onChange);
      return () => mql.removeEventListener?.('change', onChange);
    },
    () => (supported ? window.matchMedia(query).matches : fallback),
    () => fallback,
  );
}

/** Breakpoint do shell: sidebar fixa a partir de 1024 px (UX-001). */
export const DESKTOP_QUERY = '(min-width: 1024px)';
