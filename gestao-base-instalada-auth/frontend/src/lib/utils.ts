import { clsx, type ClassValue } from 'clsx';
import { extendTailwindMerge } from 'tailwind-merge';

// Ensina ao tailwind-merge os tokens próprios do DS, para que `z-modal` e
// `max-w-content` sejam deduplicados corretamente.
const twMerge = extendTailwindMerge({
  extend: {
    classGroups: {
      z: [{ z: ['sticky', 'sidebar', 'dropdown', 'overlay', 'modal', 'popover', 'toast', 'tooltip'] }],
      'max-w': [{ 'max-w': ['content', 'form'] }],
    },
  },
});

/** Combina classes condicionais e resolve conflitos do Tailwind (a última vence). */
export function cn(...inputs: ClassValue[]): string {
  return twMerge(clsx(inputs));
}
