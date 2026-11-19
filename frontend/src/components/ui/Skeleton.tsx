import React from 'react';

// ─── Types ────────────────────────────────────────────────────────────────────

export type SkeletonVariant  = 'text' | 'circular' | 'rectangular' | 'rounded';
export type SkeletonAnimation = 'pulse' | 'wave' | 'none';

export interface SkeletonProps {
  variant?: SkeletonVariant;
  width?: string | number;
  height?: string | number;
  className?: string;
  animation?: SkeletonAnimation;
}

// ─── Skeleton (base primitive) ────────────────────────────────────────────────

export const Skeleton: React.FC<SkeletonProps> = ({
  variant = 'rectangular',
  width,
  height,
  className = '',
  animation = 'pulse',
}) => {
  const variantCls: Record<SkeletonVariant, string> = {
    text:        'rounded block',
    circular:    'rounded-full block',
    rectangular: 'block',
    rounded:     'rounded-lg block',
  };

  const animCls: Record<SkeletonAnimation, string> = {
    pulse: 'animate-pulse',
    wave:  'skeleton-wave',
    none:  '',
  };

  const style: React.CSSProperties = {};
  if (width  !== undefined) style.width  = typeof width  === 'number' ? `${width}px`  : width;
  if (height !== undefined) style.height = typeof height === 'number' ? `${height}px` : height;
  if (variant === 'text' && height === undefined) style.height = '0.875em';
  if (variant === 'circular' && width !== undefined && height === undefined) style.height = style.width;

  return (
    <span
      data-skeleton
      className={`bg-slate-200 ${variantCls[variant]} ${animCls[animation]} ${className}`}
      style={style}
      aria-hidden="true"
      role="presentation"
      tabIndex={-1}
    />
  );
};

// ─── SkeletonText — multiple lines ────────────────────────────────────────────

const DEFAULT_WIDTHS = ['100%', '85%', '70%', '90%', '60%'];

export interface SkeletonTextProps {
  lines?: number;
  widths?: (string | number)[];
  className?: string;
  animation?: SkeletonAnimation;
  lineHeight?: string;
}

export const SkeletonText: React.FC<SkeletonTextProps> = ({
  lines = 1,
  widths,
  className = '',
  animation = 'pulse',
  lineHeight = '0.875em',
}) => (
  <div className={`space-y-2 ${className}`} aria-hidden="true">
    {Array.from({ length: lines }).map((_, i) => (
      <Skeleton
        key={i}
        variant="text"
        width={widths?.[i] ?? DEFAULT_WIDTHS[i % DEFAULT_WIDTHS.length]}
        height={lineHeight}
        animation={animation}
      />
    ))}
  </div>
);
