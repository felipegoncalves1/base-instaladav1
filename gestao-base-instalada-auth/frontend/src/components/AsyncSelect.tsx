import React, { useCallback, useEffect, useRef, useState } from 'react';
import { ChevronDown, X, Search, Loader2 } from 'lucide-react';
import type { LookupOption } from '../services/lookupService';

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
}

export const AsyncSelect: React.FC<Props> = ({
  value,
  onChange,
  fetcher,
  placeholder = 'Selecione...',
  disabled,
  debounceMs = 300,
  className = '',
  initialLabel,
}) => {
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState('');
  const [options, setOptions] = useState<LookupOption[]>([]);
  const [loading, setLoading] = useState(false);
  const [selectedLabel, setSelectedLabel] = useState(initialLabel ?? '');
  const containerRef = useRef<HTMLDivElement>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const debounceRef = useRef<ReturnType<typeof setTimeout> | null>(null);

  const selected = value ? (options.find(o => String(o.id) === value) ?? null) : null;

  // Keep selectedLabel in sync when options contain the selected item
  useEffect(() => {
    if (selected) setSelectedLabel(selected.label);
  }, [selected]);

  // Close on outside click
  useEffect(() => {
    const h = (e: MouseEvent) => {
      if (containerRef.current && !containerRef.current.contains(e.target as Node)) {
        setOpen(false);
      }
    };
    document.addEventListener('mousedown', h);
    return () => document.removeEventListener('mousedown', h);
  }, []);

  // Fetch when query changes
  const doFetch = useCallback(async (q: string) => {
    setLoading(true);
    try {
      const data = await fetcher(q);
      setOptions(data);
    } catch {
      setOptions([]);
    } finally {
      setLoading(false);
    }
  }, [fetcher]);

  // Initial fetch (empty query) when opening
  const handleOpen = () => {
    if (disabled) return;
    setOpen(v => {
      if (!v) {
        doFetch('');
        setTimeout(() => inputRef.current?.focus(), 30);
      }
      return !v;
    });
  };

  // Debounced search
  const handleQueryChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const q = e.target.value;
    setQuery(q);
    if (debounceRef.current) clearTimeout(debounceRef.current);
    debounceRef.current = setTimeout(() => doFetch(q), debounceMs);
  };

  const handleSelect = (opt: LookupOption) => {
    onChange(String(opt.id));
    setSelectedLabel(opt.label);
    setOpen(false);
    setQuery('');
  };

  const handleClear = (e: React.MouseEvent) => {
    e.stopPropagation();
    onChange('');
    setSelectedLabel('');
    setOpen(false);
    setQuery('');
    setOptions([]);
  };

  const displayLabel = value ? (selected?.label ?? selectedLabel ?? placeholder) : placeholder;
  const hasValue = !!value;

  return (
    <div ref={containerRef} className={`relative ${className}`}>
      {/* Trigger */}
      <button
        type="button"
        onClick={handleOpen}
        disabled={disabled}
        className={`w-full flex items-center justify-between px-3 py-2.5 text-sm rounded-lg bg-white text-left transition-all ${
          disabled ? 'opacity-60 cursor-not-allowed border border-slate-200' : 'cursor-pointer'
        } ${open ? 'border border-primary/60 ring-2 ring-primary/25' : 'border border-slate-200 hover:border-slate-300'}`}
      >
        <span className={`truncate ${hasValue ? 'text-slate-700' : 'text-slate-400'}`}>{displayLabel}</span>
        <span className="flex items-center gap-1 flex-shrink-0 ml-2">
          {hasValue && !disabled && (
            <span role="button" aria-label="Limpar" onClick={handleClear}
              className="p-0.5 rounded text-slate-400 hover:text-slate-600 hover:bg-slate-100">
              <X className="w-3.5 h-3.5" />
            </span>
          )}
          <ChevronDown className={`w-3.5 h-3.5 text-slate-400 transition-transform ${open ? 'rotate-180' : ''}`} />
        </span>
      </button>

      {/* Dropdown */}
      {open && (
        <div className="absolute z-30 mt-1 w-full bg-white border border-slate-200 rounded-lg shadow-lg overflow-hidden">
          {/* Search */}
          <div className="p-2 border-b border-slate-100">
            <div className="relative">
              {loading
                ? <Loader2 className="absolute left-2 top-1/2 -translate-y-1/2 w-3.5 h-3.5 text-slate-400 animate-spin" />
                : <Search className="absolute left-2 top-1/2 -translate-y-1/2 w-3.5 h-3.5 text-slate-400" />}
              <input
                ref={inputRef}
                type="text"
                value={query}
                onChange={handleQueryChange}
                placeholder="Buscar..."
                className="w-full pl-7 pr-3 py-1.5 text-xs border border-slate-200 rounded focus:outline-none focus:ring-1 focus:ring-primary/30"
              />
            </div>
          </div>
          {/* Options */}
          <div className="overflow-y-auto max-h-52">
            <button type="button" onClick={() => { onChange(''); setSelectedLabel(''); setOpen(false); setQuery(''); }}
              className="w-full text-left px-3 py-2 text-xs text-slate-400 italic hover:bg-slate-50 border-b border-slate-50">
              {placeholder}
            </button>
            {loading && options.length === 0 ? (
              <div className="px-3 py-3 text-xs text-slate-400 text-center">Buscando...</div>
            ) : options.length === 0 ? (
              <div className="px-3 py-3 text-xs text-slate-400 text-center">Nenhum resultado</div>
            ) : (
              options.map(opt => (
                <button key={opt.id} type="button" onClick={() => handleSelect(opt)}
                  className={`w-full text-left px-3 py-2 text-sm transition-colors ${
                    String(opt.id) === value ? 'bg-primary/8 text-primary font-medium' : 'text-slate-700 hover:bg-slate-50'
                  }`}>
                  {opt.label}
                </button>
              ))
            )}
          </div>
        </div>
      )}
    </div>
  );
};
