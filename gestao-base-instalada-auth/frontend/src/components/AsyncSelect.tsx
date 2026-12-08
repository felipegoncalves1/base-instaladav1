import React, { useCallback, useEffect, useId, useRef, useState } from 'react';
import { Check, ChevronDown, Loader2, Search, X } from 'lucide-react';
import type { LookupOption } from '../services/lookupService';
import { cn } from '../lib/utils';
import { useFieldContext, fieldControlClasses } from './ui/Field';

export type AsyncSelectFetcher = (search: string) => Promise<LookupOption[]>;

interface Props {
  value: string;           // selected id as string
  onChange: (value: string) => void;
  fetcher: AsyncSelectFetcher;
  placeholder?: string;
  disabled?: boolean;
  debounceMs?: number;
  className?: string;
  /** Initial label to show for preloaded value (avoids an extra fetch) */
  initialLabel?: string;
  /** Id do botão (padrão: id do <Field> ou gerado). */
  id?: string;
  /** Nome acessível quando não está dentro de um <Field>. */
  label?: string;
  'aria-label'?: string;
  'aria-labelledby'?: string;
  'aria-describedby'?: string;
  'aria-invalid'?: boolean;
  required?: boolean;
  onBlur?: () => void;
}

/**
 * Seleção com busca no servidor (debounce). Mesmo padrão ARIA e de teclado do
 * SearchableSelect; mostra "Buscando...", "Nenhum resultado" e erro de busca.
 */
export const AsyncSelect = React.forwardRef<HTMLButtonElement, Props>(({
  value,
  onChange,
  fetcher,
  placeholder = 'Selecione...',
  disabled,
  debounceMs = 300,
  className = '',
  initialLabel,
  id,
  label,
  'aria-label': ariaLabel,
  'aria-labelledby': ariaLabelledBy,
  'aria-describedby': ariaDescribedBy,
  'aria-invalid': ariaInvalid,
  required,
  onBlur,
}, forwardedRef) => {
  const field = useFieldContext();
  const uid = useId().replace(/[^a-zA-Z0-9_-]/g, '');
  const triggerId = id ?? field?.id ?? `busca-${uid}`;
  const valueId = `${triggerId}-valor`;
  const ownLabelId = `${triggerId}-nome`;
  const listboxId = `${triggerId}-lista`;
  const optionId = (index: number) => `${triggerId}-opcao-${index}`;
  const labelledBy = ariaLabelledBy ?? field?.labelId ?? (label ? ownLabelId : undefined);
  const describedBy = [ariaDescribedBy, field?.descriptionId, field?.invalid ? field.errorId : undefined]
    .filter(Boolean).join(' ') || undefined;
  const isDisabled = disabled ?? field?.disabled;

  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState('');
  const [options, setOptions] = useState<LookupOption[]>([]);
  const [loading, setLoading] = useState(false);
  const [failed, setFailed] = useState(false);
  const [highlighted, setHighlighted] = useState(0);
  const [selectedLabel, setSelectedLabel] = useState(initialLabel ?? '');
  const containerRef = useRef<HTMLDivElement>(null);
  const triggerRef = useRef<HTMLButtonElement | null>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const debounceRef = useRef<ReturnType<typeof setTimeout> | null>(null);
  const requestRef = useRef(0);

  const setTriggerRef = useCallback((el: HTMLButtonElement | null) => {
    triggerRef.current = el;
    if (typeof forwardedRef === 'function') forwardedRef(el);
    else if (forwardedRef) forwardedRef.current = el;
  }, [forwardedRef]);

  const selected = value ? (options.find(o => String(o.id) === value) ?? null) : null;

  useEffect(() => {
    if (selected) setSelectedLabel(selected.label);
  }, [selected]);

  useEffect(() => {
    if (initialLabel !== undefined && !selected) setSelectedLabel(initialLabel);
  }, [initialLabel]);

  const close = useCallback((focusTrigger = false) => {
    setOpen(false);
    setQuery('');
    if (focusTrigger) triggerRef.current?.focus();
  }, []);

  useEffect(() => {
    if (!open) return;
    const h = (e: MouseEvent) => {
      if (containerRef.current && !containerRef.current.contains(e.target as Node)) close();
    };
    document.addEventListener('mousedown', h);
    return () => document.removeEventListener('mousedown', h);
  }, [open, close]);

  useEffect(() => () => { if (debounceRef.current) clearTimeout(debounceRef.current); }, []);

  // Só a resposta da última busca é exibida (respostas fora de ordem são ignoradas).
  const doFetch = useCallback(async (q: string) => {
    const requestId = ++requestRef.current;
    setLoading(true);
    setFailed(false);
    try {
      const data = await fetcher(q);
      if (requestId === requestRef.current) setOptions(data);
    } catch {
      if (requestId === requestRef.current) { setOptions([]); setFailed(true); }
    } finally {
      if (requestId === requestRef.current) setLoading(false);
    }
  }, [fetcher]);

  const openPanel = () => {
    if (isDisabled) return;
    setOpen(true);
    setHighlighted(0);
    doFetch('');
    setTimeout(() => inputRef.current?.focus(), 0);
  };

  const handleQueryChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const q = e.target.value;
    setQuery(q);
    setHighlighted(q.trim() ? 1 : 0);
    if (debounceRef.current) clearTimeout(debounceRef.current);
    debounceRef.current = setTimeout(() => doFetch(q), debounceMs);
  };

  const handleSelect = (opt: LookupOption | null) => {
    onChange(opt ? String(opt.id) : '');
    setSelectedLabel(opt?.label ?? '');
    close(true);
  };

  const handleInputKeyDown = (e: React.KeyboardEvent<HTMLInputElement>) => {
    const maxIndex = options.length;
    if (e.key === 'ArrowDown') { e.preventDefault(); setHighlighted(i => Math.min(i + 1, maxIndex)); }
    else if (e.key === 'ArrowUp') { e.preventDefault(); setHighlighted(i => Math.max(i - 1, 0)); }
    else if (e.key === 'Enter') {
      e.preventDefault();
      if (highlighted === 0) handleSelect(null);
      else if (options[highlighted - 1]) handleSelect(options[highlighted - 1]);
    } else if (e.key === 'Escape') {
      e.preventDefault();
      e.stopPropagation();
      close(true);
    }
  };

  const handleContainerBlur = (e: React.FocusEvent<HTMLDivElement>) => {
    const next = e.relatedTarget as Node | null;
    if (next && containerRef.current?.contains(next)) return;
    if (open && next) close();
    onBlur?.();
  };

  const displayLabel = value ? (selected?.label ?? (selectedLabel || placeholder)) : placeholder;
  const hasValue = !!value;

  return (
    <div ref={containerRef} className={cn('relative min-w-0', className)} onBlur={handleContainerBlur}>
      {label && !ariaLabelledBy && !field && <span id={ownLabelId} className="sr-only">{label}</span>}
      <button
        ref={setTriggerRef}
        id={triggerId}
        type="button"
        data-field-control=""
        onClick={() => (open ? close() : openPanel())}
        onKeyDown={e => { if (!open && (e.key === 'ArrowDown' || e.key === 'ArrowUp')) { e.preventDefault(); openPanel(); } }}
        disabled={isDisabled}
        aria-haspopup="listbox"
        aria-expanded={open}
        aria-controls={open ? listboxId : undefined}
        aria-labelledby={labelledBy ? `${labelledBy} ${valueId}` : undefined}
        aria-label={!labelledBy ? ariaLabel : undefined}
        aria-describedby={describedBy}
        aria-invalid={ariaInvalid ?? (field?.invalid || undefined)}
        aria-required={(required ?? field?.required) || undefined}
        className={cn(
          fieldControlClasses,
          'flex h-12 items-center justify-between gap-2 px-3 text-left',
          isDisabled ? 'cursor-not-allowed' : 'cursor-pointer hover:border-slate-500',
          hasValue && !isDisabled && 'pr-16',
        )}
      >
        <span id={valueId} className={cn('truncate', hasValue ? 'text-slate-800' : 'text-slate-500')}>{displayLabel}</span>
        <ChevronDown aria-hidden="true" className={cn('h-4 w-4 flex-shrink-0 text-slate-500 transition-transform', open && 'rotate-180')} />
      </button>

      {hasValue && !isDisabled && (
        <button
          type="button"
          onClick={() => handleSelect(null)}
          aria-label={label ? `Limpar ${label}` : 'Limpar seleção'}
          className="absolute right-8 top-1/2 inline-flex h-7 w-7 -translate-y-1/2 items-center justify-center rounded-md text-slate-500 hover:bg-slate-100 hover:text-slate-800"
        >
          <X className="h-3.5 w-3.5" aria-hidden="true" />
        </button>
      )}

      {open && (
        <div data-nested-popup="" className="absolute z-dropdown mt-1 w-full min-w-[14rem] overflow-hidden rounded-lg border border-slate-200 bg-white shadow-lg">
          <div className="border-b border-slate-100 p-2">
            <div className="relative">
              {loading
                ? <Loader2 className="absolute left-2.5 top-1/2 h-3.5 w-3.5 -translate-y-1/2 animate-spin text-slate-500" aria-hidden="true" />
                : <Search className="absolute left-2.5 top-1/2 h-3.5 w-3.5 -translate-y-1/2 text-slate-500" aria-hidden="true" />}
              <input
                ref={inputRef}
                type="text"
                role="combobox"
                aria-expanded="true"
                aria-controls={listboxId}
                aria-activedescendant={optionId(highlighted)}
                aria-autocomplete="list"
                aria-busy={loading || undefined}
                aria-label={label ? `Buscar ${label}` : 'Buscar opções'}
                autoComplete="off"
                value={query}
                onChange={handleQueryChange}
                onKeyDown={handleInputKeyDown}
                placeholder="Buscar..."
                className="h-10 w-full rounded-md border border-slate-300 pl-8 pr-3 text-sm text-slate-800"
              />
            </div>
          </div>
          <div id={listboxId} role="listbox" aria-labelledby={labelledBy} aria-label={!labelledBy ? (label ?? ariaLabel ?? 'Opções') : undefined} className="max-h-60 overflow-y-auto py-1">
            <div
              id={optionId(0)}
              role="option"
              aria-selected={!value}
              onMouseDown={e => e.preventDefault()}
              onClick={() => handleSelect(null)}
              onMouseEnter={() => setHighlighted(0)}
              className={cn('cursor-pointer border-b border-slate-100 px-3 py-2 text-sm italic text-slate-600', highlighted === 0 && 'bg-slate-100')}
            >
              {placeholder}
            </div>
            {options.map((opt, i) => {
              const isSelected = String(opt.id) === value;
              return (
                <div
                  key={opt.id}
                  id={optionId(i + 1)}
                  role="option"
                  aria-selected={isSelected}
                  onMouseDown={e => e.preventDefault()}
                  onClick={() => handleSelect(opt)}
                  onMouseEnter={() => setHighlighted(i + 1)}
                  className={cn(
                    'flex cursor-pointer items-center gap-2 px-3 py-2 text-sm text-slate-800',
                    highlighted === i + 1 && 'bg-slate-100',
                    isSelected && 'font-semibold text-brand-700',
                  )}
                >
                  <span className="min-w-0 flex-1 break-words">{opt.label}</span>
                  {isSelected && <Check className="h-4 w-4 flex-shrink-0" aria-hidden="true" />}
                </div>
              );
            })}
          </div>
          <p role="status" className={cn('px-3 text-center text-sm text-slate-600', (loading && options.length === 0) || failed || (!loading && options.length === 0) ? 'py-3' : 'sr-only')}>
            {loading && options.length === 0
              ? 'Buscando...'
              : failed
                ? 'Não foi possível buscar. Tente novamente.'
                : options.length === 0
                  ? 'Nenhum resultado'
                  : `${options.length} ${options.length === 1 ? 'resultado' : 'resultados'}`}
          </p>
        </div>
      )}
    </div>
  );
});
AsyncSelect.displayName = 'AsyncSelect';
