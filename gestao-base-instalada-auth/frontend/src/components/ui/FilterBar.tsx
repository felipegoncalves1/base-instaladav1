import React, { useId, useState } from 'react';
import { ChevronDown, Search, SlidersHorizontal, X } from 'lucide-react';
import { cn } from '../../lib/utils';
import { useRestorableState } from '../../hooks/useRestorableState';
import { NavCountBadge } from '../../layouts/NavCountBadge';
import { AppliedFilters, type AppliedFilter } from './AppliedFilters';
import { Button } from './Button';
import { Field, Input } from './Field';
import { IconButton } from './IconButton';

// ─── Cabeçalho de filtros das listas (padrão global, 07/12/2026) ──────────────
// Para toda lista com mais de 3 campos no cabeçalho:
//   • um campo de busca único (procura em todos os campos de nome da entidade);
//   • no máximo 1 filtro exposto ao lado da busca (o mais usado da tela);
//   • "Mais filtros" abre e recolhe, na própria página, o painel com os demais;
//     com filtro do painel aplicado, o botão mostra quantos (também recolhido);
//   • "Limpar todos os filtros" aparece com qualquer coisa aplicada e limpa tudo,
//     inclusive a busca.
// Filtros salvos, Exportar e Exibição continuam nas ações da tela (`actions`).
//
//   <FilterBar
//     restoreKey="ativos"
//     search={{ label: 'Buscar ativos', value: search, onChange: setSearch, placeholder: '…' }}
//     primary={<Field label="Status"><Select … /></Field>}
//     moreCount={n}
//     hasFilters={hasFilters}
//     onClear={clearFilters}
//   >
//     <Field label="Fabricante">…</Field>
//   </FilterBar>

export interface FilterBarSearch {
  /** Nome acessível do campo (ex.: "Buscar ativos"). */
  label: string;
  value: string;
  onChange: (value: string) => void;
  /** Dica dos campos procurados (ex.: "Descrição, número de série, patrimônio…"). */
  placeholder?: string;
  /** Enter aplica na hora (sem esperar o atraso da digitação). */
  onSubmit?: () => void;
  /** Com `onSubmit`: mostra o botão da lupa com este nome (ex.: "Pesquisar"). */
  submitLabel?: string;
}

export interface FilterBarProps {
  /** Campo de busca único. */
  search?: FilterBarSearch;
  /** O filtro exposto ao lado da busca (no máximo 1), já com o seu <Field>. */
  primary?: React.ReactNode;
  /** Os demais filtros: vão para o painel "Mais filtros". */
  children?: React.ReactNode;
  /** Quantos filtros do painel estão aplicados (o contador do botão). */
  moreCount?: number;
  /** Há busca, filtro exposto ou filtro do painel aplicado: mostra "Limpar todos os filtros". */
  hasFilters: boolean;
  /** Limpa tudo de uma vez (busca, filtro exposto e painel). */
  onClear: () => void;
  /** Ações da lista à direita (Filtros salvos, Exportar). */
  actions?: React.ReactNode;
  /** Etiquetas do que está aplicado no painel (ex.: a loja escolhida). */
  applied?: AppliedFilter[];
  /**
   * Chave da lista (a mesma do useRestorableState da tela): ao VOLTAR para a tela, o painel reabre como estava.
   * Sem chave, o painel começa recolhido a cada abertura.
   */
  restoreKey?: string;
  /** Empilhado (coluna estreita, ex.: a lista lateral da Base Instalada). */
  stacked?: boolean;
  /** Classes da grade do painel (padrão: 1 → 2 → 4 colunas). */
  panelClassName?: string;
  className?: string;
}

const filtrosAplicadosTexto = (count: number) => (count === 1 ? 'filtro aplicado' : 'filtros aplicados');

export const FilterBar: React.FC<FilterBarProps> = ({ restoreKey, ...props }) =>
  restoreKey ? <RestorableFilterBar restoreKey={restoreKey} {...props} /> : <LocalFilterBar {...props} />;

const RestorableFilterBar: React.FC<Omit<FilterBarProps, 'restoreKey'> & { restoreKey: string }> = ({ restoreKey, ...props }) => {
  const [expanded, setExpanded] = useRestorableState(restoreKey, 'maisFiltros', false);
  return <FilterBarView {...props} expanded={expanded} onToggle={() => setExpanded(v => !v)} />;
};

const LocalFilterBar: React.FC<Omit<FilterBarProps, 'restoreKey'>> = props => {
  const [expanded, setExpanded] = useState(false);
  return <FilterBarView {...props} expanded={expanded} onToggle={() => setExpanded(v => !v)} />;
};

const FilterBarView: React.FC<Omit<FilterBarProps, 'restoreKey'> & { expanded: boolean; onToggle: () => void }> = ({
  search,
  primary,
  children,
  moreCount = 0,
  hasFilters,
  onClear,
  actions,
  applied,
  stacked = false,
  panelClassName,
  className,
  expanded,
  onToggle,
}) => {
  const uid = useId().replace(/[^a-zA-Z0-9_-]/g, '');
  const panelId = `mais-filtros-${uid}`;
  const hasPanel = React.Children.toArray(children).some(Boolean);

  const searchField = search && (
    <Field label={search.label} hideLabel className={cn('min-w-0', stacked ? 'w-full' : 'w-full sm:min-w-[16rem] sm:flex-1 lg:max-w-xl')}>
      {p => (
        <form
          role="search"
          className="flex gap-1.5"
          onSubmit={e => { e.preventDefault(); search.onSubmit?.(); }}
        >
          <div className="relative min-w-0 flex-1">
            <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-500" aria-hidden="true" />
            <Input
              {...p}
              type="search"
              value={search.value}
              onChange={e => search.onChange(e.target.value)}
              placeholder={search.placeholder}
              className="pl-9"
            />
          </div>
          {search.onSubmit && search.submitLabel && (
            <IconButton type="submit" label={search.submitLabel} icon={<Search />} variant="secondary" size="lg" />
          )}
        </form>
      )}
    </Field>
  );

  const moreButton = hasPanel && (
    <Button
      type="button"
      variant="secondary"
      aria-expanded={expanded}
      aria-controls={panelId}
      onClick={onToggle}
      leftIcon={<SlidersHorizontal className="h-4 w-4" aria-hidden="true" />}
      rightIcon={<ChevronDown aria-hidden="true" className={cn('h-4 w-4 transition-transform', expanded && 'rotate-180')} />}
    >
      Mais filtros
      {moreCount > 0 && (
        <NavCountBadge tone="surface" badge={{ count: moreCount, noun: filtrosAplicadosTexto(moreCount) }} />
      )}
    </Button>
  );

  const clearButton = hasFilters && (
    <Button type="button" variant="ghost" onClick={onClear} leftIcon={<X className="h-4 w-4" aria-hidden="true" />}>
      Limpar todos os filtros
    </Button>
  );

  return (
    <div className={cn('space-y-3', className)}>
      <div className={cn('flex flex-wrap items-end gap-3', stacked && 'flex-col items-stretch')}>
        {searchField}
        {primary && <div className={cn('min-w-0', stacked ? 'w-full' : 'w-full sm:w-56')}>{primary}</div>}
        {(moreButton || clearButton || actions) && (
          <div className={cn('flex flex-wrap items-center gap-2', !stacked && 'sm:contents')}>
            {moreButton}
            {clearButton}
            {actions && <div className={cn('flex flex-wrap items-center gap-2', !stacked && 'sm:ml-auto')}>{actions}</div>}
          </div>
        )}
      </div>

      {hasPanel && (
        <div
          id={panelId}
          role="group"
          aria-label="Mais filtros"
          hidden={!expanded}
          className={cn(
            'grid grid-cols-1 items-end gap-3 rounded-xl border border-slate-200 bg-slate-50 p-4',
            !stacked && 'sm:grid-cols-2 lg:grid-cols-4',
            panelClassName,
          )}
        >
          {expanded && children}
        </div>
      )}

      {applied && applied.length > 0 && <AppliedFilters filters={applied} />}
    </div>
  );
};
