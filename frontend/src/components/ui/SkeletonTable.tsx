import React from 'react';
import { Skeleton } from './Skeleton';
import type { SkeletonAnimation } from './Skeleton';

// ─── SkeletonTable ────────────────────────────────────────────────────────────

export interface SkeletonTableProps {
  rows?: number;
  columns?: number;
  showHeader?: boolean;
  compact?: boolean;
  animation?: SkeletonAnimation;
  className?: string;
  columnWidths?: string[];
}

export const SkeletonTable: React.FC<SkeletonTableProps> = ({
  rows = 5,
  columns = 4,
  showHeader = true,
  compact = false,
  animation = 'pulse',
  className = '',
  columnWidths,
}) => {
  const cellPy = compact ? 'py-2' : 'py-3.5';

  // Column width helper: last column narrower (actions pattern)
  const colW = (i: number): string => {
    if (columnWidths?.[i]) return columnWidths[i];
    if (i === columns - 1 && columns > 1) return '56px';
    const pct = Math.floor(90 / Math.max(columns - 1, 1));
    return `${pct}%`;
  };

  return (
    <div
      className={`rounded-xl border border-border bg-white overflow-hidden ${className}`}
      aria-hidden="true"
      role="presentation"
    >
      {showHeader && (
        <div className={`flex items-center gap-3 px-4 py-3 border-b border-border bg-slate-50`}>
          {Array.from({ length: columns }).map((_, i) => (
            <Skeleton key={i} variant="text" height="10px" width={colW(i)} animation={animation} className="flex-shrink-0" />
          ))}
        </div>
      )}

      <div className="divide-y divide-border">
        {Array.from({ length: rows }).map((_, rowIdx) => (
          <div key={rowIdx} className={`flex items-center gap-3 px-4 ${cellPy}`}>
            {Array.from({ length: columns }).map((_, colIdx) => (
              <Skeleton
                key={colIdx}
                variant="rounded"
                height={compact ? '14px' : '16px'}
                width={colW(colIdx)}
                animation={animation}
                className="flex-shrink-0"
              />
            ))}
          </div>
        ))}
      </div>
    </div>
  );
};
