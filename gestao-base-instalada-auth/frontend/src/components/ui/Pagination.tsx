import React, { useId, useState } from 'react';
import { ChevronLeft, ChevronRight, ChevronsLeft, ChevronsRight } from 'lucide-react';
import { cn } from '../../lib/utils';

interface PaginationProps {
  page: number;
  totalPages: number;
  total: number;
  pageSize?: number;
  onPageChange: (page: number) => void;
  onPageSizeChange?: (size: number) => void;
  pageSizeOptions?: number[];
  showGoTo?: boolean;
  compact?: boolean;
  className?: string;
  /** Nome dos itens na contagem (padrão: item/itens). Ex.: { singular: 'filial', plural: 'filiais' }. */
  itemLabel?: { singular: string; plural: string };
  /** Nome acessível da navegação (padrão: "Paginação"). */
  'aria-label'?: string;
}

function getPages(current: number, total: number): (number | '...')[] {
  if (total <= 7) return Array.from({ length: total }, (_, i) => i + 1);
  const left = Math.max(2, current - 1);
  const right = Math.min(total - 1, current + 1);
  const pages: (number | '...')[] = [1];
  if (left > 2) pages.push('...');
  for (let i = left; i <= right; i++) pages.push(i);
  if (right < total - 1) pages.push('...');
  pages.push(total);
  return pages;
}

/** Paginação acessível: <nav>, página atual com aria-current e rótulos nos campos. */
export const Pagination: React.FC<PaginationProps> = ({
  page,
  totalPages,
  total,
  pageSize,
  onPageChange,
  onPageSizeChange,
  pageSizeOptions = [10, 15, 20, 50],
  showGoTo = false,
  compact = false,
  className = '',
  itemLabel = { singular: 'item', plural: 'itens' },
  'aria-label': ariaLabel = 'Paginação',
}) => {
  const [goToValue, setGoToValue] = useState('');
  const uid = useId().replace(/[^a-zA-Z0-9_-]/g, '');

  if (totalPages <= 1 && total <= (pageSize ?? 10)) return null;

  const pages = getPages(page, totalPages);
  const rangeStart = (page - 1) * (pageSize ?? 10) + 1;
  const rangeEnd = Math.min(page * (pageSize ?? 10), total);

  const btnBase =
    'inline-flex items-center justify-center h-8 min-w-[2rem] px-1.5 text-xs font-medium rounded-md border transition select-none';
  const btnIdle =
    'border-slate-300 text-slate-700 bg-white hover:bg-slate-50 hover:border-slate-400 disabled:opacity-40 disabled:cursor-not-allowed disabled:hover:bg-white';
  const btnActive = 'border-primary bg-primary text-white shadow-sm hover:bg-primary-hover';
  const btnDots = 'border-transparent bg-transparent text-slate-500 cursor-default min-w-0 px-0.5';

  const handleGoTo = (e: React.KeyboardEvent<HTMLInputElement>) => {
    if (e.key !== 'Enter') return;
    const n = parseInt(goToValue, 10);
    if (!isNaN(n) && n >= 1 && n <= totalPages) { onPageChange(n); setGoToValue(''); }
  };

  const pageButtons = pages.map((p, i) =>
    p === '...' ? (
      <span key={`d${i}`} aria-hidden="true" className={cn(btnBase, btnDots)}>…</span>
    ) : (
      <button
        key={p}
        type="button"
        onClick={() => onPageChange(p as number)}
        aria-label={`Página ${p}`}
        aria-current={p === page ? 'page' : undefined}
        className={cn(btnBase, p === page ? btnActive : btnIdle)}
      >
        {p}
      </button>
    ),
  );

  const navButton = (target: number, disabled: boolean, label: string, icon: React.ReactNode) => (
    <button
      type="button"
      onClick={() => onPageChange(target)}
      disabled={disabled}
      title={label}
      aria-label={label}
      className={cn(btnBase, btnIdle)}
    >
      {icon}
    </button>
  );

  if (compact) {
    return (
      <nav aria-label={ariaLabel} className={cn('flex items-center justify-between gap-1', className)}>
        {navButton(1, page === 1, 'Primeira página', <ChevronsLeft className="h-3.5 w-3.5" aria-hidden="true" />)}
        {navButton(page - 1, page === 1, 'Página anterior', <ChevronLeft className="h-3.5 w-3.5" aria-hidden="true" />)}
        <div className="flex items-center gap-0.5 overflow-hidden">{pageButtons}</div>
        {navButton(page + 1, page === totalPages, 'Próxima página', <ChevronRight className="h-3.5 w-3.5" aria-hidden="true" />)}
        {navButton(totalPages, page === totalPages, 'Última página', <ChevronsRight className="h-3.5 w-3.5" aria-hidden="true" />)}
      </nav>
    );
  }

  return (
    <nav aria-label={ariaLabel} className={cn('flex flex-wrap items-center gap-x-4 gap-y-2', className)}>
      {/* Range info */}
      {pageSize && total > 0 && (
        <span data-testid="pagination-info" className="flex-shrink-0 text-xs text-slate-600">
          {rangeStart}–{rangeEnd} de {total} {total === 1 ? itemLabel.singular : itemLabel.plural}
        </span>
      )}

      {/* Controls */}
      <div className="flex items-center gap-1">
        {navButton(1, page === 1, 'Primeira página', <ChevronsLeft className="h-3.5 w-3.5" aria-hidden="true" />)}
        {navButton(page - 1, page === 1, 'Anterior', <ChevronLeft className="h-3.5 w-3.5" aria-hidden="true" />)}
        {pageButtons}
        {navButton(page + 1, page === totalPages, 'Próxima', <ChevronRight className="h-3.5 w-3.5" aria-hidden="true" />)}
        {navButton(totalPages, page === totalPages, 'Última página', <ChevronsRight className="h-3.5 w-3.5" aria-hidden="true" />)}
      </div>

      {/* Page-size selector */}
      {onPageSizeChange && (
        <select
          value={pageSize}
          onChange={e => onPageSizeChange(Number(e.target.value))}
          aria-label="Itens por página"
          className="h-8 cursor-pointer rounded-md border border-slate-300 bg-white pl-2 pr-6 text-xs text-slate-700"
        >
          {pageSizeOptions.map(s => (
            <option key={s} value={s}>{s} / página</option>
          ))}
        </select>
      )}

      {/* Go-to page */}
      {showGoTo && (
        <div className="flex items-center gap-1.5 text-xs text-slate-600">
          <label htmlFor={`ir-para-${uid}`}>Ir para a página</label>
          <input
            id={`ir-para-${uid}`}
            type="number" min={1} max={totalPages}
            value={goToValue}
            onChange={e => setGoToValue(e.target.value)}
            onKeyDown={handleGoTo}
            placeholder="—"
            className="h-8 w-14 rounded-md border border-slate-300 bg-white px-2 text-center text-xs"
          />
        </div>
      )}
    </nav>
  );
};
