import { useEffect } from 'react';

// Contador global: diálogos aninhados (ex.: confirmação sobre drawer) só
// devolvem a rolagem quando o último fecha.
let locks = 0;
let previous: { body: string; html: string } | null = null;

/** Trava a rolagem da página enquanto `active` for true. */
export function useBodyScrollLock(active: boolean): void {
  useEffect(() => {
    if (!active || typeof document === 'undefined') return;
    if (locks === 0) {
      previous = { body: document.body.style.overflow, html: document.documentElement.style.overflow };
      document.body.style.overflow = 'hidden';
      document.documentElement.style.overflow = 'hidden';
    }
    locks += 1;
    return () => {
      locks = Math.max(0, locks - 1);
      if (locks === 0) {
        document.body.style.overflow = previous?.body ?? '';
        document.documentElement.style.overflow = previous?.html ?? '';
        previous = null;
      }
    };
  }, [active]);
}
