import React from 'react';
import { SkeletonKpiCard } from './SkeletonCard';
import { Skeleton } from './Skeleton';
import type { SkeletonAnimation } from './Skeleton';

// ─── SkeletonKpiGrid — Dashboard ──────────────────────────────────────────────

export interface SkeletonKpiGridProps {
  cards?: number;
  animation?: SkeletonAnimation;
  className?: string;
}

export const SkeletonKpiGrid: React.FC<SkeletonKpiGridProps> = ({
  cards = 9,
  animation = 'pulse',
  className = '',
}) => (
  <div className={`space-y-6 ${className}`} aria-hidden="true" role="presentation">
    {/* KPI cards */}
    <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-4 xl:grid-cols-5 gap-3">
      {Array.from({ length: cards }).map((_, i) => (
        <SkeletonKpiCard key={i} animation={animation} />
      ))}
    </div>

    {/* Distribution tables */}
    <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
      {[0, 1].map(i => (
        <div key={i} className="bg-white rounded-xl border border-border p-4 space-y-3">
          <div className="flex items-center justify-between">
            <Skeleton variant="text"    width="40%" height="14px" animation={animation} />
            <Skeleton variant="rounded" width={48}  height={20}   animation={animation} />
          </div>
          <div className="space-y-2">
            {Array.from({ length: 5 }).map((_, r) => (
              <div key={r} className="flex items-center justify-between gap-3">
                <Skeleton variant="text"    width="55%" height="12px" animation={animation} />
                <Skeleton variant="rounded" width={36}  height={18}   animation={animation} />
              </div>
            ))}
          </div>
        </div>
      ))}
    </div>

    {/* Alerts / Recent area */}
    <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
      {[0, 1].map(i => (
        <div key={i} className="bg-white rounded-xl border border-border p-4 space-y-2">
          <Skeleton variant="text" width="35%" height="14px" animation={animation} />
          {Array.from({ length: 4 }).map((_, r) => (
            <div key={r} className="flex items-center gap-3 py-1.5">
              <Skeleton variant="rounded" width={32} height={32} animation={animation} className="flex-shrink-0" />
              <div className="flex-1 space-y-1">
                <Skeleton variant="text" width="70%" height="12px" animation={animation} />
                <Skeleton variant="text" width="45%" height="10px" animation={animation} />
              </div>
            </div>
          ))}
        </div>
      ))}
    </div>
  </div>
);

// ─── SkeletonTimelineEntry — per-ciclo timeline ───────────────────────────────

export const SkeletonTimelineEntry: React.FC<{ animation?: SkeletonAnimation }> = ({
  animation = 'pulse',
}) => (
  <div className="p-4 space-y-3" aria-hidden="true" role="presentation">
    {/* Summary header */}
    <div className="flex items-center gap-3">
      <Skeleton variant="rounded" width={80} height={22} animation={animation} />
      <Skeleton variant="text"    width="30%" height="12px" animation={animation} />
    </div>
    {/* Timeline events */}
    <div className="space-y-2 pl-4 border-l-2 border-slate-100">
      {[0, 1, 2].map(i => (
        <div key={i} className="flex items-start gap-3">
          <Skeleton variant="circular" width={10} height={10} animation={animation} className="mt-1 flex-shrink-0" />
          <div className="flex-1 space-y-1">
            <Skeleton variant="text" width="25%" height="11px" animation={animation} />
            <Skeleton variant="text" width="55%" height="13px" animation={animation} />
          </div>
          <Skeleton variant="text" width="75px" height="11px" animation={animation} />
        </div>
      ))}
    </div>
  </div>
);
