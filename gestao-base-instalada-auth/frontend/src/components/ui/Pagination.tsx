import React, { useState } from 'react';
import { ChevronLeft, ChevronRight, ChevronsLeft, ChevronsRight } from 'lucide-react';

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
}) => {
  const [goToValue, setGoToValue] = useState('');

  if (totalPages <= 1 && total <= (pageSize ?? 10)) return null;

  const pages = getPages(page, totalPages);
  const rangeStart = (page - 1) * (pageSize ?? 10) + 1;
  const rangeEnd = Math.min(page * (pageSize ?? 10), total);

  const btnBase =
    'inline-flex items-center justify-center h-8 min-w-[2rem] px-1.5 text-xs font-medium rounded-md border transition select-none';
  const btnIdle =
    'border-border text-slate-600 bg-white hover:bg-slate-50 hover:border-slate-300 disabled:opacity-35 disabled:cursor-not-allowed disabled:hover:bg-white disabled:hover:border-border';
  const btnActive = 'border-primary bg-primary text-white shadow-sm hover:bg-primary/90';
  const btnDots = 'border-transparent bg-transparent text-slate-400 cursor-default hover:bg-transparent hover:border-transparent min-w-0 px-0.5';

  const handleGoTo = (e: React.KeyboardEvent<HTMLInputElement>) => {
    if (e.key !== 'Enter') return;
    const n = parseInt(goToValue, 10);
    if (!isNaN(n) && n >= 1 && n <= totalPages) { onPageChange(n); setGoToValue(''); }
  };

  if (compact) {
    return (
      <div className={`flex items-center justify-between gap-1 ${className}`}>
        <button type="button" onClick={() => onPageChange(1)} disabled={page === 1}
          className={`${btnBase} ${btnIdle}`} title="Primeira página">
          <ChevronsLeft className="w-3.5 h-3.5" />
        </button>
        <button type="button" onClick={() => onPageChange(page - 1)} disabled={page === 1}
          className={`${btnBase} ${btnIdle}`} title="Página anterior">
          <ChevronLeft className="w-3.5 h-3.5" />
        </button>

        <div className="flex items-center gap-0.5 overflow-hidden">
          {pages.map((p, i) =>
            p === '...' ? (
              <span key={`d${i}`} className={`${btnBase} ${btnDots}`}>…</span>
            ) : (
              <button key={p} type="button" onClick={() => onPageChange(p as number)}
                className={`${btnBase} ${p === page ? btnActive : btnIdle}`}>
                {p}
              </button>
            )
          )}
        </div>

        <button type="button" onClick={() => onPageChange(page + 1)} disabled={page === totalPages}
          className={`${btnBase} ${btnIdle}`} title="Próxima página">
          <ChevronRight className="w-3.5 h-3.5" />
        </button>
        <button type="button" onClick={() => onPageChange(totalPages)} disabled={page === totalPages}
          className={`${btnBase} ${btnIdle}`} title="Última página">
          <ChevronsRight className="w-3.5 h-3.5" />
        </button>
      </div>
    );
  }

  return (
    <div className={`flex items-center flex-wrap gap-x-4 gap-y-2 ${className}`}>
      {/* Range info */}
      {pageSize && total > 0 && (
        <span className="text-xs text-slate-500 flex-shrink-0">
          {rangeStart}–{rangeEnd} de {total} {total === 1 ? 'item' : 'itens'}
        </span>
      )}

      {/* Controls */}
      <div className="flex items-center gap-1">
        <button type="button" onClick={() => onPageChange(1)} disabled={page === 1}
          className={`${btnBase} ${btnIdle}`} title="Primeira página">
          <ChevronsLeft className="w-3.5 h-3.5" />
        </button>
        <button type="button" onClick={() => onPageChange(page - 1)} disabled={page === 1}
          className={`${btnBase} ${btnIdle}`} title="Anterior">
          <ChevronLeft className="w-3.5 h-3.5" />
        </button>

        {pages.map((p, i) =>
          p === '...' ? (
            <span key={`d${i}`} className={`${btnBase} ${btnDots}`}>…</span>
          ) : (
            <button key={p} type="button" onClick={() => onPageChange(p as number)}
              className={`${btnBase} ${p === page ? btnActive : btnIdle}`}>
              {p}
            </button>
          )
        )}

        <button type="button" onClick={() => onPageChange(page + 1)} disabled={page === totalPages}
          className={`${btnBase} ${btnIdle}`} title="Próxima">
          <ChevronRight className="w-3.5 h-3.5" />
        </button>
        <button type="button" onClick={() => onPageChange(totalPages)} disabled={page === totalPages}
          className={`${btnBase} ${btnIdle}`} title="Última página">
          <ChevronsRight className="w-3.5 h-3.5" />
        </button>
      </div>

      {/* Page-size selector */}
      {onPageSizeChange && (
        <select value={pageSize} onChange={e => onPageSizeChange(Number(e.target.value))}
          className="h-8 pl-2 pr-6 text-xs border border-border rounded-md bg-white text-slate-700 focus:outline-none focus:ring-1 focus:ring-primary/30 focus:border-primary/60 cursor-pointer">
          {pageSizeOptions.map(s => (
            <option key={s} value={s}>{s} / página</option>
          ))}
        </select>
      )}

      {/* Go-to page */}
      {showGoTo && (
        <div className="flex items-center gap-1.5 text-xs text-slate-500">
          <span>Vá até</span>
          <input
            type="number" min={1} max={totalPages}
            value={goToValue}
            onChange={e => setGoToValue(e.target.value)}
            onKeyDown={handleGoTo}
            placeholder="—"
            className="w-14 h-8 px-2 text-center text-xs border border-border rounded-md bg-white focus:outline-none focus:ring-1 focus:ring-primary/30 focus:border-primary/60"
          />
          <span>Página</span>
        </div>
      )}
    </div>
  );
};
