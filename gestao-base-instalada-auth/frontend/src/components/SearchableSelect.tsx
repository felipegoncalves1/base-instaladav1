import React, { useCallback, useEffect, useId, useRef, useState } from 'react';
import * as Popover from '@radix-ui/react-popover';
import { Check, ChevronDown, Search, X } from 'lucide-react';
import { cn } from '../lib/utils';
import { matchesSearch } from '../utils/search';
import { useFieldContext, fieldControlClasses } from './ui/Field';

export interface SearchableSelectOption {
  value: string;
  label: string;
  /** Texto secundário exibido abaixo do rótulo. */
  description?: string;
  disabled?: boolean;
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
  /** Id do botão (padrão: id do <Field> ou gerado). */
  id?: string;
  /** Nome acessível quando não está dentro de um <Field>. */
  label?: string;
  'aria-label'?: string;
  'aria-labelledby'?: string;
  'aria-describedby'?: string;
  'aria-invalid'?: boolean;
  required?: boolean;
  /**
   * Seleção que pode ficar vazia (padrão: true): mostra o botão "Limpar seleção" quando há valor e, no topo da lista, a linha "nenhum"
   * (`emptyLabel` ou `placeholder`). Com false (escolha obrigatória), nem o botão nem essa linha aparecem.
   */
  clearable?: boolean;
  /**
   * Painel fora do contêiner (portal, Radix Popover), com a largura do campo e altura máxima de 60% da janela com rolagem própria: não é
   * cortado pela rolagem de um modal ou cartão. Use dentro de AppModal/cartões com `overflow` (ex.: "Trocar empresa ou Projeto").
   */
  portal?: boolean;
  searchPlaceholder?: string;
  noResultsText?: string;
  /** Chamado quando o foco sai do componente (react-hook-form). */
  onBlur?: () => void;
  name?: string;
}

/**
 * Seleção com busca (sem diferenciar acentos). Padrão ARIA: botão com
 * aria-haspopup="listbox" abre um painel com campo de busca (combobox) e
 * lista (listbox/option). Teclado: ↓/↑ abrem e navegam, Enter seleciona,
 * Esc fecha e devolve o foco ao botão.
 */
export const SearchableSelect = React.forwardRef<HTMLButtonElement, Props>(({
  options,
  value,
  onChange,
  placeholder = 'Selecione...',
  emptyLabel,
  loading,
  disabled,
  className = '',
  id,
  label,
  'aria-label': ariaLabel,
  'aria-labelledby': ariaLabelledBy,
  'aria-describedby': ariaDescribedBy,
  'aria-invalid': ariaInvalid,
  required,
  clearable = true,
  portal = false,
  searchPlaceholder = 'Pesquisar...',
  noResultsText = 'Nenhum resultado',
  onBlur,
  name,
}, forwardedRef) => {
  const field = useFieldContext();
  const uid = useId().replace(/[^a-zA-Z0-9_-]/g, '');
  const triggerId = id ?? field?.id ?? `selecao-${uid}`;
  const valueId = `${triggerId}-valor`;
  const ownLabelId = `${triggerId}-nome`;
  const listboxId = `${triggerId}-lista`;
  const optionId = (index: number) => `${triggerId}-opcao-${index}`;

  const labelledBy = ariaLabelledBy ?? field?.labelId ?? (label ? ownLabelId : undefined);
  const describedBy = [ariaDescribedBy, field?.descriptionId, field?.invalid ? field.errorId : undefined]
    .filter(Boolean).join(' ') || undefined;
  const invalid = ariaInvalid ?? (field?.invalid || undefined);
  const isRequired = required ?? field?.required;
  const isDisabled = disabled ?? field?.disabled;

  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState('');
  // 0 = linha "nenhum" (só com clearable), 1..n = filtered[0..n-1]
  const hasEmptyRow = clearable;
  const minIndex = hasEmptyRow ? 0 : 1;
  const [highlighted, setHighlighted] = useState(minIndex);
  const containerRef = useRef<HTMLDivElement>(null);
  const panelRef = useRef<HTMLDivElement>(null);
  const triggerRef = useRef<HTMLButtonElement | null>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const optionRefs = useRef<(HTMLDivElement | null)[]>([]);
  /** O nó está no componente (gatilho ou painel — no portal, o painel fica fora do contêiner). */
  const isInside = (node: Node | null) => !!node && (!!containerRef.current?.contains(node) || !!panelRef.current?.contains(node));

  const setTriggerRef = useCallback((el: HTMLButtonElement | null) => {
    triggerRef.current = el;
    if (typeof forwardedRef === 'function') forwardedRef(el);
    else if (forwardedRef) forwardedRef.current = el;
  }, [forwardedRef]);

  const selected = options.find(o => o.value === value);
  const filtered = query.trim() ? options.filter(o => matchesSearch(o.label, query)) : options;

  const close = useCallback((focusTrigger = false) => {
    setOpen(false);
    setQuery('');
    if (focusTrigger) triggerRef.current?.focus();
  }, []);

  // Clique fora fecha
  useEffect(() => {
    if (!open) return;
    const handler = (e: MouseEvent) => {
      if (containerRef.current && !isInside(e.target as Node)) close();
    };
    document.addEventListener('mousedown', handler);
    return () => document.removeEventListener('mousedown', handler);
  }, [open, close]);

  // Ao abrir: foco na busca e destaque na opção selecionada
  useEffect(() => {
    if (!open) return;
    const idx = filtered.findIndex(o => o.value === value);
    setHighlighted(idx >= 0 ? idx + 1 : minIndex);
    const t = setTimeout(() => inputRef.current?.focus(), 0);
    return () => clearTimeout(t);
  }, [open]);

  useEffect(() => { if (open) setHighlighted(query.trim() ? 1 : minIndex); }, [query, open]);

  useEffect(() => {
    optionRefs.current[highlighted]?.scrollIntoView?.({ block: 'nearest' });
  }, [highlighted]);

  const openPanel = (initialQuery = '') => {
    if (isDisabled || loading) return;
    setQuery(initialQuery);
    setOpen(true);
  };

  const handleSelect = (optValue: string) => {
    onChange(optValue);
    close(true);
  };

  const handleClear = () => {
    onChange('');
    close(true);
  };

  const handleTriggerKeyDown = (e: React.KeyboardEvent<HTMLButtonElement>) => {
    if (open) return;
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault();
      openPanel();
    } else if (e.key.length === 1 && /\S/.test(e.key) && !e.ctrlKey && !e.metaKey && !e.altKey) {
      e.preventDefault();
      openPanel(e.key);
    }
  };

  const handleInputKeyDown = (e: React.KeyboardEvent<HTMLInputElement>) => {
    const maxIndex = filtered.length; // 0 = nenhum (com clearable), 1..maxIndex = opções
    if (e.key === 'ArrowDown') {
      e.preventDefault();
      setHighlighted(i => Math.max(Math.min(i + 1, maxIndex), minIndex));
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      setHighlighted(i => Math.max(i - 1, minIndex));
    } else if (e.key === 'PageDown') {
      e.preventDefault();
      setHighlighted(i => Math.max(Math.min(i + 8, maxIndex), minIndex));
    } else if (e.key === 'PageUp') {
      e.preventDefault();
      setHighlighted(i => Math.max(i - 8, minIndex));
    } else if (e.key === 'Enter') {
      e.preventDefault();
      if (highlighted === 0) {
        if (hasEmptyRow) handleSelect('');
      } else {
        const opt = filtered[highlighted - 1];
        if (opt && !opt.disabled) handleSelect(opt.value);
      }
    } else if (e.key === 'Escape') {
      e.preventDefault();
      e.stopPropagation(); // não fecha o drawer/modal por trás
      close(true);
    } else if (e.key === 'Tab' && portal) {
      // No portal o foco fica preso no painel: Tab fecha e segue do campo para o próximo (sem impedir o Tab).
      close(true);
    }
  };

  const handleContainerBlur = (e: React.FocusEvent<HTMLDivElement>) => {
    const next = e.relatedTarget as Node | null;
    if (isInside(next)) return;
    if (open && next) close();
    onBlur?.();
  };

  const showClear = clearable && !!value && !isDisabled;
  const highlightExists = highlighted === 0 ? hasEmptyRow : highlighted <= filtered.length;
  const activeDescendant = open && highlightExists ? optionId(highlighted) : undefined;

  // Busca, lista e estado vazio (o mesmo no painel comum e no portal).
  const panelContent = (listClassName: string) => (
    <>
      <div className="flex-shrink-0 border-b border-slate-100 p-2">
        <div className="relative">
          <Search className="pointer-events-none absolute left-2.5 top-1/2 h-3.5 w-3.5 -translate-y-1/2 text-slate-500" aria-hidden="true" />
          <input
            ref={inputRef}
            type="text"
            role="combobox"
            aria-expanded="true"
            aria-controls={listboxId}
            aria-activedescendant={activeDescendant}
            aria-autocomplete="list"
            aria-label={label ? `Pesquisar ${label}` : 'Pesquisar opções'}
            autoComplete="off"
            value={query}
            onChange={e => setQuery(e.target.value)}
            onKeyDown={handleInputKeyDown}
            placeholder={searchPlaceholder}
            className="h-10 w-full rounded-md border border-slate-300 pl-8 pr-3 text-sm text-slate-800"
          />
        </div>
      </div>

      <div
        id={listboxId}
        role="listbox"
        aria-labelledby={labelledBy}
        aria-label={!labelledBy ? (label ?? ariaLabel ?? 'Opções') : undefined}
        className={cn('overflow-y-auto py-1', listClassName)}
      >
        {hasEmptyRow && (
          <div
            ref={el => { optionRefs.current[0] = el; }}
            id={optionId(0)}
            role="option"
            aria-selected={!value}
            onMouseDown={e => e.preventDefault()}
            onClick={() => handleSelect('')}
            onMouseEnter={() => setHighlighted(0)}
            className={cn(
              'cursor-pointer border-b border-slate-100 px-3 py-2 text-sm italic text-slate-600',
              highlighted === 0 && 'bg-slate-100',
            )}
          >
            {emptyLabel || placeholder}
          </div>
        )}
        {filtered.map((opt, i) => {
          const isSelected = value === opt.value;
          return (
            <div
              key={opt.value}
              ref={el => { optionRefs.current[i + 1] = el; }}
              id={optionId(i + 1)}
              role="option"
              aria-selected={isSelected}
              aria-disabled={opt.disabled || undefined}
              onMouseDown={e => e.preventDefault()}
              onClick={() => { if (!opt.disabled) handleSelect(opt.value); }}
              onMouseEnter={() => setHighlighted(i + 1)}
              className={cn(
                'flex cursor-pointer items-start gap-2 px-3 py-2 text-sm text-slate-800',
                highlighted === i + 1 && 'bg-slate-100',
                isSelected && 'font-semibold text-brand-700',
                opt.disabled && 'cursor-not-allowed opacity-50',
              )}
            >
              <span className="min-w-0 flex-1">
                <span className="block break-words">{opt.label}</span>
                {opt.description && <span className="block text-xs font-normal text-slate-600">{opt.description}</span>}
              </span>
              {isSelected && <Check className="mt-0.5 h-4 w-4 flex-shrink-0" aria-hidden="true" />}
            </div>
          );
        })}
      </div>
      {/* Estado vazio: só quando nada sobra para mostrar (a busca não encontrou, ou não há opções). */}
      {filtered.length === 0 && (
        <p role="status" className="px-3 py-3 text-center text-sm text-slate-600">{noResultsText}</p>
      )}
    </>
  );

  const container = (
    <div ref={containerRef} className={cn('relative min-w-0', className)} onBlur={handleContainerBlur}>
      {label && !ariaLabelledBy && !field && <span id={ownLabelId} className="sr-only">{label}</span>}

      {/* Gatilho */}
      <button
        ref={setTriggerRef}
        id={triggerId}
        type="button"
        name={name}
        data-field-control=""
        onClick={() => (open ? close() : openPanel())}
        onKeyDown={handleTriggerKeyDown}
        disabled={isDisabled}
        aria-haspopup="listbox"
        aria-expanded={open}
        aria-controls={open ? listboxId : undefined}
        aria-labelledby={labelledBy ? `${labelledBy} ${valueId}` : undefined}
        aria-label={!labelledBy ? ariaLabel : undefined}
        aria-describedby={describedBy}
        aria-invalid={invalid}
        aria-required={isRequired || undefined}
        className={cn(
          fieldControlClasses,
          'flex h-12 items-center justify-between gap-2 px-3 text-left',
          isDisabled ? 'cursor-not-allowed' : 'cursor-pointer hover:border-slate-500',
          showClear && 'pr-16',
          open && 'border-[var(--ring)]',
        )}
      >
        <span id={valueId} className={cn('truncate', selected ? 'text-slate-800' : 'text-slate-500')}>
          {loading ? 'Carregando...' : selected ? selected.label : placeholder}
        </span>
        <ChevronDown
          aria-hidden="true"
          className={cn('h-4 w-4 flex-shrink-0 text-slate-500 transition-transform duration-150', open && 'rotate-180')}
        />
      </button>

      {/* Limpar (irmão do gatilho — nunca aninhado) */}
      {showClear && (
        <button
          type="button"
          onClick={handleClear}
          aria-label={label ? `Limpar ${label}` : 'Limpar seleção'}
          className="absolute right-8 top-1/2 inline-flex h-7 w-7 -translate-y-1/2 items-center justify-center rounded-md text-slate-500 hover:bg-slate-100 hover:text-slate-800"
        >
          <X className="h-3.5 w-3.5" aria-hidden="true" />
        </button>
      )}

      {/* Painel comum: abaixo do campo, dentro do contêiner */}
      {open && !portal && (
        <div ref={panelRef} data-nested-popup="" className="absolute z-dropdown mt-1 w-full min-w-[14rem] overflow-hidden rounded-lg border border-slate-200 bg-white shadow-lg">
          {panelContent('max-h-60')}
        </div>
      )}

      {/* Painel no portal (Radix Popover modal): fora da rolagem do modal/cartão, com a largura do campo e até 60% da altura da janela.
          Modal para a rolagem da lista funcionar dentro de um diálogo (o diálogo bloqueia a rolagem fora dele) e o foco ficar na busca. */}
      {open && portal && (
        <Popover.Portal>
          <Popover.Content
            ref={panelRef}
            data-nested-popup=""
            role="presentation"
            side="bottom"
            align="start"
            sideOffset={4}
            collisionPadding={8}
            onOpenAutoFocus={e => { e.preventDefault(); inputRef.current?.focus(); }}
            onCloseAutoFocus={e => {
              // Devolve o foco ao campo só se ele se perdeu (Esc e a escolha já o devolvem; Tab já o levou ao próximo campo).
              e.preventDefault();
              const active = document.activeElement;
              if (!active || active === document.body) triggerRef.current?.focus();
            }}
            style={{ width: 'var(--radix-popover-trigger-width)', maxHeight: 'min(60vh, var(--radix-popover-content-available-height))' }}
            className="z-popover flex flex-col overflow-hidden rounded-lg border border-slate-200 bg-white shadow-lg"
          >
            {panelContent('min-h-0 flex-1')}
          </Popover.Content>
        </Popover.Portal>
      )}
    </div>
  );

  if (!portal) return container;
  return (
    <Popover.Root open={open} onOpenChange={next => { if (!next) close(); }} modal>
      <Popover.Anchor asChild>{container}</Popover.Anchor>
    </Popover.Root>
  );
});
SearchableSelect.displayName = 'SearchableSelect';
