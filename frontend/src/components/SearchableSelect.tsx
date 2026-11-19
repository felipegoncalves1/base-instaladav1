import React, { useRef, useState, useEffect } from 'react';
import { ChevronDown, X, Search } from 'lucide-react';

export interface SearchableSelectOption {
  value: string;
  label: string;
}

interface Props {
  options: SearchableSelectOption[];
  value: string;
  onChange: (value: string) => void;
  placeholder?: string;
  emptyLabel?: string;
  loading?: boolean;
  disabled?: boolean;
  className?: string;
}

export const SearchableSelect: React.FC<Props> = ({
  options,
  value,
  onChange,
  placeholder = 'Selecione...',
  emptyLabel,
  loading,
  disabled,
  className = '',
}) => {
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState('');
  // 0 = the "clear" row, 1..n = filtered[0..n-1] — keeps keyboard nav and mouse
  // selection sharing one index space.
  const [highlighted, setHighlighted] = useState(0);
  const containerRef = useRef<HTMLDivElement>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const optionRefs = useRef<(HTMLButtonElement | null)[]>([]);

  const selected = options.find(o => o.value === value);
  const filtered = query.trim()
    ? options.filter(o => o.label.toLowerCase().includes(query.toLowerCase()))
    : options;

  useEffect(() => {
    const handler = (e: MouseEvent) => {
      if (containerRef.current && !containerRef.current.contains(e.target as Node)) {
        setOpen(false);
        setQuery('');
      }
    };
    document.addEventListener('mousedown', handler);
    return () => document.removeEventListener('mousedown', handler);
  }, []);

  useEffect(() => { setHighlighted(0); }, [query, open]);

  useEffect(() => {
    optionRefs.current[highlighted]?.scrollIntoView({ block: 'nearest' });
  }, [highlighted]);

  const handleOpen = () => {
    if (disabled || loading) return;
    setOpen(v => !v);
    if (!open) setTimeout(() => inputRef.current?.focus(), 30);
  };

  const handleSelect = (optValue: string) => {
    onChange(optValue);
    setOpen(false);
    setQuery('');
  };

  const handleClear = (e: React.MouseEvent) => {
    e.stopPropagation();
    onChange('');
    setOpen(false);
    setQuery('');
  };

  const handleKeyDown = (e: React.KeyboardEvent) => {
    const maxIndex = filtered.length; // 0 = clear row, 1..maxIndex = options
    if (e.key === 'ArrowDown') {
      e.preventDefault();
      setHighlighted(i => Math.min(i + 1, maxIndex));
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      setHighlighted(i => Math.max(i - 1, 0));
    } else if (e.key === 'Enter') {
      e.preventDefault();
      if (highlighted === 0) handleSelect('');
      else handleSelect(filtered[highlighted - 1].value);
    } else if (e.key === 'Escape') {
      e.preventDefault();
      setOpen(false);
      setQuery('');
    }
  };

  return (
    <div ref={containerRef} className={`relative ${className}`}>
      {/* Trigger */}
      <button
        type="button"
        onClick={handleOpen}
        disabled={disabled}
        aria-haspopup="listbox"
        aria-expanded={open}
        className={`w-full flex items-center justify-between px-3 py-2.5 text-sm rounded-lg bg-white text-left transition-all duration-150 ${
          disabled ? 'opacity-60 cursor-not-allowed border border-slate-200' : 'cursor-pointer'
        } ${
          open
            ? 'border border-primary/60 ring-2 ring-primary/25'
            : 'border border-slate-200 hover:border-slate-300'
        }`}
      >
        <span className={`truncate ${selected ? 'text-slate-700' : 'text-slate-400'}`}>
          {loading ? 'Carregando...' : selected ? selected.label : placeholder}
        </span>
        <span className="flex items-center gap-1 flex-shrink-0 ml-2">
          {value && !disabled && (
            <span
              role="button"
              aria-label="Limpar"
              onClick={handleClear}
              className="p-0.5 rounded text-slate-400 hover:text-slate-600 hover:bg-slate-100"
            >
              <X className="w-3.5 h-3.5" />
            </span>
          )}
          <ChevronDown className={`w-3.5 h-3.5 text-slate-400 transition-transform duration-150 ${open ? 'rotate-180' : ''}`} />
        </span>
      </button>

      {/* Dropdown */}
      {open && (
        <div className="absolute z-30 mt-1 w-full bg-white border border-slate-200 rounded-lg shadow-lg overflow-hidden">
          {/* Search */}
          <div className="p-2 border-b border-slate-100">
            <div className="relative">
              <Search className="absolute left-2 top-1/2 -translate-y-1/2 w-3.5 h-3.5 text-slate-400" />
              <input
                ref={inputRef}
                type="text"
                value={query}
                onChange={e => setQuery(e.target.value)}
                onKeyDown={handleKeyDown}
                placeholder="Pesquisar..."
                className="w-full pl-7 pr-3 py-1.5 text-xs border border-slate-200 rounded focus:outline-none focus:ring-1 focus:ring-primary/30 focus:border-primary/50"
              />
            </div>
          </div>

          {/* Options */}
          <div className="overflow-y-auto max-h-52" role="listbox">
            <button
              ref={el => { optionRefs.current[0] = el; }}
              type="button"
              onClick={() => handleSelect('')}
              className={`w-full text-left px-3 py-2 text-xs text-slate-400 italic transition-colors border-b border-slate-50 ${
                highlighted === 0 ? 'bg-slate-50' : 'hover:bg-slate-50'
              }`}
            >
              {emptyLabel || placeholder}
            </button>
            {filtered.length === 0 ? (
              <div className="px-3 py-3 text-xs text-slate-400 text-center">Nenhum resultado</div>
            ) : (
              filtered.map((opt, i) => (
                <button
                  key={opt.value}
                  ref={el => { optionRefs.current[i + 1] = el; }}
                  type="button"
                  role="option"
                  aria-selected={value === opt.value}
                  onClick={() => handleSelect(opt.value)}
                  onMouseEnter={() => setHighlighted(i + 1)}
                  className={`w-full text-left px-3 py-2 text-sm transition-colors ${
                    value === opt.value
                      ? 'bg-primary/8 text-primary font-medium'
                      : highlighted === i + 1
                        ? 'bg-slate-50 text-slate-700'
                        : 'text-slate-700 hover:bg-slate-50'
                  }`}
                >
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
