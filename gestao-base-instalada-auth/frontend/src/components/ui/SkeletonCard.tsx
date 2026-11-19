import React from 'react';
import { Skeleton } from './Skeleton';
import type { SkeletonAnimation } from './Skeleton';

// ─── SkeletonKpiCard — Dashboard KPI card ────────────────────────────────────

export const SkeletonKpiCard: React.FC<{ animation?: SkeletonAnimation; className?: string }> = ({
  animation = 'pulse', className = '',
}) => (
  <div
    className={`bg-white rounded-xl border border-border p-4 flex flex-col gap-3 ${className}`}
    aria-hidden="true" role="presentation"
  >
    <div className="flex items-start justify-between">
      <Skeleton variant="rounded" width={36} height={36} animation={animation} />
      <Skeleton variant="rounded" width={56} height={18} animation={animation} />
    </div>
    <div className="space-y-1.5">
      <Skeleton variant="text" width="55%" height="26px" animation={animation} />
      <Skeleton variant="text" width="75%" height="11px" animation={animation} />
    </div>
  </div>
);

// ─── SkeletonListCard — generic list item ────────────────────────────────────

export const SkeletonListCard: React.FC<{
  showAvatar?: boolean;
  lines?: number;
  animation?: SkeletonAnimation;
  className?: string;
}> = ({ showAvatar = true, lines = 2, animation = 'pulse', className = '' }) => (
  <div
    className={`bg-white rounded-xl border border-border p-4 flex items-start gap-3 ${className}`}
    aria-hidden="true" role="presentation"
  >
    {showAvatar && (
      <Skeleton variant="rounded" width={40} height={40} animation={animation} className="flex-shrink-0" />
    )}
    <div className="flex-1 space-y-2 min-w-0">
      <Skeleton variant="text" width="70%" height="14px" animation={animation} />
      {lines > 1 && <Skeleton variant="text" width="50%" height="12px" animation={animation} />}
      {lines > 2 && <Skeleton variant="text" width="40%" height="12px" animation={animation} />}
    </div>
    <Skeleton variant="rounded" width={60} height={22} animation={animation} className="flex-shrink-0" />
  </div>
);

// ─── SkeletonProjectCard — BaseInstaladaHome cards ───────────────────────────

export const SkeletonProjectCard: React.FC<{ animation?: SkeletonAnimation; className?: string }> = ({
  animation = 'pulse', className = '',
}) => (
  <div
    className={`bg-white rounded-xl border border-border p-5 space-y-3 ${className}`}
    aria-hidden="true" role="presentation"
  >
    {/* Header: icon + code + name */}
    <div className="flex items-start justify-between gap-3">
      <div className="flex items-center gap-2.5 min-w-0">
        <Skeleton variant="rounded" width={36} height={36} animation={animation} className="flex-shrink-0" />
        <div className="space-y-1.5 min-w-0">
          <Skeleton variant="text" width="80px" height="10px" animation={animation} />
          <Skeleton variant="text" width="140px" height="14px" animation={animation} />
        </div>
      </div>
      <Skeleton variant="rounded" width={14} height={14} animation={animation} />
    </div>
    {/* Count */}
    <div className="flex items-baseline gap-1.5">
      <Skeleton variant="text" width="36px" height="28px" animation={animation} />
      <Skeleton variant="text" width="80px" height="12px" animation={animation} />
    </div>
    {/* Status chips */}
    <div className="flex gap-1.5 flex-wrap">
      <Skeleton variant="rounded" width={68} height={20} animation={animation} />
      <Skeleton variant="rounded" width={80} height={20} animation={animation} />
    </div>
  </div>
);
