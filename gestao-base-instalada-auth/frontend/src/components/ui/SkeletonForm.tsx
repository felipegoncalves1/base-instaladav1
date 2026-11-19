import React from 'react';
import { Skeleton } from './Skeleton';
import type { SkeletonAnimation } from './Skeleton';

// ─── SkeletonField (internal) ─────────────────────────────────────────────────

const SkeletonField: React.FC<{ animation: SkeletonAnimation }> = ({ animation }) => (
  <div>
    <Skeleton variant="text" width="40%" height="10px" animation={animation} className="mb-1.5" />
    <Skeleton variant="rounded" width="100%" height="38px" animation={animation} />
  </div>
);

// ─── SkeletonForm ─────────────────────────────────────────────────────────────

export interface SkeletonFormProps {
  rows?: number;
  columns?: number;
  withFooter?: boolean;
  withSectionHeader?: boolean;
  animation?: SkeletonAnimation;
  className?: string;
}

export const SkeletonForm: React.FC<SkeletonFormProps> = ({
  rows = 3,
  columns = 2,
  withFooter = true,
  withSectionHeader = false,
  animation = 'pulse',
  className = '',
}) => (
  <div className={`space-y-4 ${className}`} aria-hidden="true" role="presentation">
    {withSectionHeader && (
      <div className="flex items-center justify-between pb-3 border-b border-border">
        <Skeleton variant="text" width="30%" height="16px" animation={animation} />
        <Skeleton variant="rounded" width={80} height={28} animation={animation} />
      </div>
    )}

    {Array.from({ length: rows }).map((_, rowIdx) => (
      <div key={rowIdx} className={`grid gap-3 ${columns === 2 ? 'grid-cols-2' : 'grid-cols-1'}`}>
        {Array.from({ length: columns }).map((_, colIdx) => (
          <SkeletonField key={colIdx} animation={animation} />
        ))}
      </div>
    ))}

    {withFooter && (
      <div className="flex justify-end gap-2 pt-3 border-t border-border">
        <Skeleton variant="rounded" width={80}  height={36} animation={animation} />
        <Skeleton variant="rounded" width={100} height={36} animation={animation} />
      </div>
    )}
  </div>
);

// ─── SkeletonUserAccessCard — UserAccessDrawer ───────────────────────────────

export const SkeletonUserAccessCard: React.FC<{ animation?: SkeletonAnimation }> = ({
  animation = 'pulse',
}) => (
  <div className="space-y-5" aria-hidden="true" role="presentation">
    {/* Avatar + identidade */}
    <div className="flex flex-col items-center gap-3 pt-2 pb-4 border-b border-slate-100">
      <Skeleton variant="circular" width={64} height={64} animation={animation} />
      <div className="space-y-2 w-full text-center">
        <Skeleton variant="text" width="50%" height="16px" animation={animation} className="mx-auto" />
        <Skeleton variant="text" width="35%" height="12px" animation={animation} className="mx-auto" />
        <div className="flex justify-center gap-2 mt-1">
          <Skeleton variant="rounded" width={80}  height={22} animation={animation} />
          <Skeleton variant="rounded" width={90}  height={22} animation={animation} />
        </div>
      </div>
    </div>

    {/* Informações */}
    <div className="space-y-2">
      <Skeleton variant="text" width="30%" height="10px" animation={animation} />
      {[1, 2, 3].map(i => (
        <div key={i} className="flex items-center gap-3 p-3 bg-[#f8fafc] rounded-lg border border-slate-100">
          <Skeleton variant="rounded" width={16} height={16} animation={animation} />
          <div className="flex-1 space-y-1">
            <Skeleton variant="text" width="25%" height="9px"  animation={animation} />
            <Skeleton variant="text" width="60%" height="13px" animation={animation} />
          </div>
        </div>
      ))}
    </div>

    {/* Business Units */}
    <div className="space-y-2">
      <Skeleton variant="text" width="35%" height="10px" animation={animation} />
      {[1, 2].map(i => (
        <div key={i} className="flex items-center justify-between p-3 bg-[#f8fafc] rounded-lg border border-slate-100">
          <div className="flex items-center gap-2.5">
            <Skeleton variant="rounded" width={16} height={16} animation={animation} />
            <div className="space-y-1">
              <Skeleton variant="text" width="100px" height="12px" animation={animation} />
              <Skeleton variant="text" width="60px"  height="10px" animation={animation} />
            </div>
          </div>
          <Skeleton variant="rounded" width={70} height={22} animation={animation} />
        </div>
      ))}
    </div>
  </div>
);
