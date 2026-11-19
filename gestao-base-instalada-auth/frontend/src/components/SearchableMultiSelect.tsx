import React, { useEffect, useState } from 'react';
import { ChevronDown, Search, X, Check } from 'lucide-react';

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
}

/**
 * Multi-select as an overlay dialog (search + checkbox list + Aplicar/Cancelar)
 * instead of an inline dropdown — better for selecting several items out of a
 * long list. Selected items are shown as removable chips on the trigger once
 * applied, so the current choice stays visible without reopening the dialog.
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
}) => {
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState('');
  const [draft, setDraft] = useState<string[]>(values);

  useEffect(() => {
    if (open) { setDraft(values); setQuery(''); }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);

  const selectedOptions = options.filter(o => values.includes(o.value));
  const filtered = query.trim()
    ? options.filter(o => o.label.toLowerCase().includes(query.toLowerCase()))
    : options;

  const toggleDraft = (value: string) => {
    setDraft(d => (d.includes(value) ? d.filter(v => v !== value) : [...d, value]));
  };

  const selectAllFiltered = () => {
    const filteredValues = filtered.map(o => o.value);
    setDraft(d => Array.from(new Set([...d, ...filteredValues])));
  };

  const clearAll = () => setDraft([]);

  const apply = () => { onChange(draft); setOpen(false); };
  const cancel = () => setOpen(false);

  const removeChip = (value: string, e: React.MouseEvent) => {
    e.stopPropagation();
    onChange(values.filter(v => v !== value));
  };

  return (
    <div className={`relative ${className}`}>
      {/* Trigger */}
      <button
        type="button"
        onClick={() => { if (!disabled && !loading) setOpen(true); }}
        disabled={disabled}
        className={`w-full min-h-[42px] flex items-center justify-between gap-2 px-3 py-2 text-sm rounded-lg bg-white text-left transition-all duration-150 border ${
          disabled ? 'opacity-60 cursor-not-allowed border-slate-200' : 'cursor-pointer border-slate-200 hover:border-slate-300'
        }`}
      >
        {selectedOptions.length === 0 ? (
          <span className="text-slate-400 truncate">{loading ? 'Carregando...' : placeholder}</span>
        ) : (
          <span className="flex flex-wrap gap-1.5 py-0.5">
            {selectedOptions.map(o => (
              <span key={o.value}
                className="flex items-center gap-1 bg-primary/8 text-primary text-xs font-medium pl-2 pr-1 py-0.5 rounded-md">
                {o.label}
                <span
                  role="button" aria-label={`Remover ${o.label}`}
                  onClick={(e) => removeChip(o.value, e)}
                  className="p-0.5 rounded hover:bg-primary/15"
                >
                  <X className="w-3 h-3" />
                </span>
              </span>
            ))}
          </span>
        )}
        <ChevronDown className="w-3.5 h-3.5 text-slate-400 flex-shrink-0" />
      </button>

      {/* Dialog */}
      {open && (
        <div className="fixed inset-0 bg-slate-950/40 flex items-center justify-center z-50 p-4" onClick={cancel}>
          <div
            className="bg-white rounded-2xl shadow-2xl border border-border w-full max-w-md flex flex-col max-h-[80vh]"
            onClick={e => e.stopPropagation()}
          >
            {/* Header */}
            <div className="p-4 border-b border-border flex items-center justify-between flex-shrink-0">
              <h2 className="text-sm font-bold text-foreground">{title}</h2>
              <button onClick={cancel} className="p-1 text-muted-foreground hover:text-foreground hover:bg-slate-100 rounded-md">
                <X className="w-4 h-4" />
              </button>
            </div>

            {/* Search */}
            <div className="p-3 border-b border-border flex-shrink-0">
              <div className="relative">
                <Search className="absolute left-2.5 top-1/2 -translate-y-1/2 w-3.5 h-3.5 text-slate-400" />
                <input
                  type="text" autoFocus value={query} onChange={e => setQuery(e.target.value)}
                  placeholder={searchPlaceholder}
                  className="w-full pl-8 pr-3 py-2 text-xs border border-slate-200 rounded-lg focus:outline-none focus:ring-1 focus:ring-primary/30 focus:border-primary/50"
                />
              </div>
              <div className="flex items-center gap-3 mt-2">
                <button type="button" onClick={selectAllFiltered} className="text-[11px] font-semibold text-primary hover:text-primary/80">
                  Selecionar {query.trim() ? 'filtrados' : 'todos'}
                </button>
                {draft.length > 0 && (
                  <button type="button" onClick={clearAll} className="text-[11px] font-semibold text-muted-foreground hover:text-danger">
                    Limpar seleção
                  </button>
                )}
                <span className="text-[11px] text-muted-foreground ml-auto">{draft.length} selecionado{draft.length !== 1 ? 's' : ''}</span>
              </div>
            </div>

            {/* List */}
            <div className="overflow-y-auto flex-1">
              {filtered.length === 0 ? (
                <div className="px-3 py-8 text-xs text-slate-400 text-center">Nenhum resultado</div>
              ) : (
                filtered.map(opt => {
                  const checked = draft.includes(opt.value);
                  return (
                    <label key={opt.value}
                      className="flex items-start gap-2.5 px-4 py-2.5 hover:bg-slate-50 cursor-pointer border-b border-slate-50 last:border-b-0">
                      <span className={`mt-0.5 w-4 h-4 flex-shrink-0 rounded border flex items-center justify-center transition-colors ${
                        checked ? 'bg-primary border-primary' : 'border-slate-300 bg-white'
                      }`}>
                        {checked && <Check className="w-3 h-3 text-white" strokeWidth={3} />}
                      </span>
                      <input type="checkbox" checked={checked} onChange={() => toggleDraft(opt.value)} className="sr-only" />
                      <span className="min-w-0">
                        <span className="block text-xs font-medium text-slate-700 font-mono">{opt.label}</span>
                        {opt.description && <span className="block text-[10px] text-muted-foreground mt-0.5">{opt.description}</span>}
                      </span>
                    </label>
                  );
                })
              )}
            </div>

            {/* Footer */}
            <div className="p-3 border-t border-border flex justify-end gap-2 flex-shrink-0">
              <button onClick={cancel} className="px-4 py-2 text-xs font-semibold border border-border rounded-lg hover:bg-slate-50">
                Cancelar
              </button>
              <button onClick={apply} className="px-5 py-2 text-xs font-bold bg-primary hover:bg-primary/90 text-white rounded-lg">
                Aplicar
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
};
