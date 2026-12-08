import React, { useEffect, useId, useState } from 'react';
import { ChevronDown, Search, X } from 'lucide-react';
import { AppModal } from './AppModal';
import { Button } from './ui/Button';
import { useFieldContext, fieldControlClasses } from './ui/Field';
import { cn } from '../lib/utils';
import { matchesSearch } from '../utils/search';

export interface SearchableMultiSelectOption {
  value: string;
  label: string;
  description?: string;
}

interface Props {
  options: SearchableMultiSelectOption[];
  values: string[];
  onChange: (values: string[]) => void;
  placeholder?: string;
  title?: string;
  searchPlaceholder?: string;
  loading?: boolean;
  disabled?: boolean;
  className?: string;
  /** Id do botão que abre a seleção (padrão: id do <Field> ou gerado). */
  id?: string;
  /** Nome acessível quando não está dentro de um <Field>. */
  label?: string;
  'aria-labelledby'?: string;
  'aria-describedby'?: string;
}

/**
 * Seleção múltipla em diálogo (busca + caixas de seleção + Aplicar/Cancelar).
 * Os itens escolhidos aparecem como chips removíveis (botões reais, sem
 * aninhamento). O diálogo usa o AppModal: foco preso, Esc e devolução do foco.
 */
export const SearchableMultiSelect: React.FC<Props> = ({
  options,
  values,
  onChange,
  placeholder = 'Selecione...',
  title = 'Selecionar itens',
  searchPlaceholder = 'Pesquisar...',
  loading,
  disabled,
  className = '',
  id,
  label,
  'aria-labelledby': ariaLabelledBy,
  'aria-describedby': ariaDescribedBy,
}) => {
  const field = useFieldContext();
  const uid = useId().replace(/[^a-zA-Z0-9_-]/g, '');
  const triggerId = id ?? field?.id ?? `multi-${uid}`;
  const summaryId = `${triggerId}-resumo`;
  const ownLabelId = `${triggerId}-nome`;
  const labelledBy = ariaLabelledBy ?? field?.labelId ?? (label ? ownLabelId : undefined);
  const describedBy = [ariaDescribedBy, field?.descriptionId, field?.invalid ? field.errorId : undefined]
    .filter(Boolean).join(' ') || undefined;
  const isDisabled = disabled ?? field?.disabled;

  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState('');
  const [draft, setDraft] = useState<string[]>(values);

  useEffect(() => {
    if (open) { setDraft(values); setQuery(''); }
  }, [open]);

  const selectedOptions = options.filter(o => values.includes(o.value));
  const filtered = query.trim() ? options.filter(o => matchesSearch(`${o.label} ${o.description ?? ''}`, query)) : options;

  const toggleDraft = (value: string) => {
    setDraft(d => (d.includes(value) ? d.filter(v => v !== value) : [...d, value]));
  };

  const selectAllFiltered = () => {
    const filteredValues = filtered.map(o => o.value);
    setDraft(d => Array.from(new Set([...d, ...filteredValues])));
  };

  const apply = () => { onChange(draft); setOpen(false); };
  const openDialog = () => { if (!isDisabled && !loading) setOpen(true); };

  const summary = loading
    ? 'Carregando...'
    : selectedOptions.length === 0
      ? placeholder
      : `${selectedOptions.length} ${selectedOptions.length === 1 ? 'selecionado' : 'selecionados'}`;

  return (
    <div className={cn('relative min-w-0', className)}>
      {label && !ariaLabelledBy && !field && <span id={ownLabelId} className="sr-only">{label}</span>}

      <div
        onClick={(e) => { if (e.target === e.currentTarget) openDialog(); }}
        className={cn(
          fieldControlClasses,
          'flex h-auto min-h-12 flex-wrap items-center gap-1.5 py-1.5 pl-2 pr-11',
          isDisabled ? 'cursor-not-allowed bg-slate-100' : 'cursor-pointer',
        )}
      >
        {selectedOptions.length === 0 ? (
          <span className="pointer-events-none px-1 text-slate-500">{loading ? 'Carregando...' : placeholder}</span>
        ) : (
          selectedOptions.map(o => (
            <span key={o.value} className="inline-flex max-w-full items-center gap-1 rounded-md bg-brand-50 py-0.5 pl-2 pr-0.5 text-xs font-medium text-brand-800">
              <span className="truncate">{o.label}</span>
              {!isDisabled && (
                <button
                  type="button"
                  aria-label={`Remover ${o.label}`}
                  onClick={() => onChange(values.filter(v => v !== o.value))}
                  className="inline-flex h-6 w-6 items-center justify-center rounded hover:bg-brand-100"
                >
                  <X className="h-3 w-3" aria-hidden="true" />
                </button>
              )}
            </span>
          ))
        )}
      </div>

      <button
        id={triggerId}
        type="button"
        onClick={openDialog}
        disabled={isDisabled}
        aria-haspopup="dialog"
        aria-expanded={open}
        aria-labelledby={labelledBy ? `${labelledBy} ${summaryId}` : summaryId}
        aria-describedby={describedBy}
        className="absolute right-1 top-1.5 inline-flex h-9 w-9 items-center justify-center rounded-md text-slate-500 hover:bg-slate-100 hover:text-slate-800 disabled:cursor-not-allowed"
      >
        <ChevronDown className="h-4 w-4" aria-hidden="true" />
        <span id={summaryId} className="sr-only">{summary}</span>
      </button>

      <AppModal
        open={open}
        onClose={() => setOpen(false)}
        title={title}
        size="md"
        bodyClassName="p-0"
        footer={
          <>
            <Button variant="secondary" onClick={() => setOpen(false)}>Cancelar</Button>
            <Button onClick={apply}>Aplicar</Button>
          </>
        }
      >
        <div className="sticky top-0 z-[1] border-b border-slate-200 bg-white p-3">
          <div className="relative">
            <Search className="pointer-events-none absolute left-2.5 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-500" aria-hidden="true" />
            <input
              type="search"
              value={query}
              onChange={e => setQuery(e.target.value)}
              placeholder={searchPlaceholder}
              aria-label={searchPlaceholder.replace(/\.+$/, '') || 'Pesquisar'}
              className="h-10 w-full rounded-lg border border-input pl-8 pr-3 text-sm text-slate-800"
            />
          </div>
          <div className="mt-2 flex flex-wrap items-center gap-3">
            <button type="button" onClick={selectAllFiltered} className="text-sm font-semibold text-primary hover:underline">
              Selecionar {query.trim() ? 'filtrados' : 'todos'}
            </button>
            {draft.length > 0 && (
              <button type="button" onClick={() => setDraft([])} className="text-sm font-semibold text-slate-600 hover:text-slate-900 hover:underline">
                Limpar seleção
              </button>
            )}
            <span role="status" className="ml-auto text-xs text-slate-600">
              {draft.length} {draft.length === 1 ? 'selecionado' : 'selecionados'}
            </span>
          </div>
        </div>

        {filtered.length === 0 ? (
          <p className="px-3 py-8 text-center text-sm text-slate-600">Nenhum resultado</p>
        ) : (
          <ul aria-label={title} className="divide-y divide-slate-100">
            {filtered.map(opt => {
              const checked = draft.includes(opt.value);
              const optId = `${triggerId}-op-${opt.value}`;
              return (
                <li key={opt.value}>
                  <label htmlFor={optId} className="flex cursor-pointer items-start gap-2.5 px-4 py-2.5 hover:bg-slate-50">
                    <input
                      id={optId}
                      type="checkbox"
                      checked={checked}
                      onChange={() => toggleDraft(opt.value)}
                      className="mt-0.5 h-4 w-4 shrink-0 cursor-pointer rounded border-input accent-primary"
                    />
                    <span className="min-w-0">
                      <span className="block break-words font-mono text-sm font-medium text-slate-800">{opt.label}</span>
                      {opt.description && <span className="mt-0.5 block text-xs text-slate-600">{opt.description}</span>}
                    </span>
                  </label>
                </li>
              );
            })}
          </ul>
        )}
      </AppModal>
    </div>
  );
};
