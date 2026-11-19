import React from 'react';
import { SkeletonProjectCard, SkeletonListCard } from './SkeletonCard';
import type { SkeletonAnimation } from './Skeleton';

// ─── SkeletonList ─────────────────────────────────────────────────────────────

export interface SkeletonListProps {
  items?: number;
  variant?: 'card' | 'project';
  animation?: SkeletonAnimation;
  className?: string;
  gridCols?: string;
}

export const SkeletonList: React.FC<SkeletonListProps> = ({
  items = 4,
  variant = 'card',
  animation = 'pulse',
  className = '',
  gridCols = 'grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4',
}) => {
  if (variant === 'project') {
    return (
      <div className={`grid ${gridCols} gap-4 ${className}`} aria-hidden="true" role="presentation">
        {Array.from({ length: items }).map((_, i) => (
          <SkeletonProjectCard key={i} animation={animation} />
        ))}
      </div>
    );
  }

  return (
    <div className={`space-y-2 ${className}`} aria-hidden="true" role="presentation">
      {Array.from({ length: items }).map((_, i) => (
        <SkeletonListCard key={i} animation={animation} />
      ))}
    </div>
  );
};
