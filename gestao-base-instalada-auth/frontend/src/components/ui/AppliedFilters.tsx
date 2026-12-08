import React from 'react';
import { X } from 'lucide-react';
import { cn } from '../../lib/utils';

// ─── Etiquetas dos filtros aplicados ("Status: Pendente ×") ───────────────────
// Mostram o que está filtrando a lista mesmo com o painel de filtros recolhido.
// Sempre o TEXTO da opção (nunca o id). Cada etiqueta remove só o seu filtro.

export interface AppliedFilter {
  key: string;
  label: string;
  /** Texto da opção escolhida (ex.: nome do cliente, "01/01/2026 a 31/01/2026"). */
  value: string;
  onRemove: () => void;
}

export interface AppliedFiltersProps {
  filters: AppliedFilter[];
  className?: string;
}

export const AppliedFilters: React.FC<AppliedFiltersProps> = ({ filters, className }) => {
  if (filters.length === 0) return null;
  return (
    <ul aria-label="Filtros aplicados" className={cn('flex flex-wrap gap-1.5', className)}>
      {filters.map(filter => (
        <li key={filter.key}>
          <span className="inline-flex max-w-full items-center gap-1 rounded-full border border-slate-300 bg-slate-50 py-0.5 pl-2.5 pr-1 text-xs text-slate-700">
            <span className="truncate">
              <span className="font-medium text-slate-600">{filter.label}:</span> {filter.value}
            </span>
            <button
              type="button"
              onClick={filter.onRemove}
              aria-label={`Remover filtro ${filter.label}: ${filter.value}`}
              className="inline-flex h-6 w-6 flex-shrink-0 items-center justify-center rounded-full text-slate-500 hover:bg-slate-200 hover:text-slate-900"
            >
              <X className="h-3.5 w-3.5" aria-hidden="true" />
            </button>
          </span>
        </li>
      ))}
    </ul>
  );
};

/** Texto do período para a etiqueta ("01/01/2026 a 31/01/2026", "a partir de …", "até …"). */
export function periodLabel(from: string, to: string, format: (iso: string) => string): string {
  if (from && to) return `${format(from)} a ${format(to)}`;
  if (from) return `a partir de ${format(from)}`;
  return `até ${format(to)}`;
}
