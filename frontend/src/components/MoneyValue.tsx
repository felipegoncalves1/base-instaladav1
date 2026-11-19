import React from 'react';

interface Props {
  value: number | null | undefined;
  currency?: string;
  /** Show abbreviated form for large numbers (1k, 1M) */
  abbreviate?: boolean;
  className?: string;
  /** Font size class — responsive by default */
  sizeClass?: string;
  fallback?: string;
}

function formatBRL(value: number): string {
  return value.toLocaleString('pt-BR', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
}

function abbreviate(value: number, currency: string): { short: string; full: string } {
  const full = `${currency} ${formatBRL(value)}`;
  if (Math.abs(value) >= 1_000_000) {
    const m = value / 1_000_000;
    return { short: `${currency} ${formatBRL(m)}M`, full };
  }
  if (Math.abs(value) >= 1_000) {
    const k = value / 1_000;
    return { short: `${currency} ${m2str(k)}K`, full };
  }
  return { short: full, full };
}

function m2str(n: number): string {
  return n.toLocaleString('pt-BR', { minimumFractionDigits: 1, maximumFractionDigits: 1 });
}

/**
 * Safe currency display. Never overflows its container.
 * Shows full value in title/tooltip.
 * Optionally abbreviates large numbers.
 */
export const MoneyValue: React.FC<Props> = ({
  value,
  currency = 'R$',
  abbreviate: doAbbreviate = false,
  className = '',
  sizeClass = 'text-xl',
  fallback = 'R$ 0,00',
}) => {
  if (value == null || isNaN(value)) {
    return (
      <span className={`block truncate font-bold ${sizeClass} ${className}`}>
        {fallback}
      </span>
    );
  }

  const { short, full } = doAbbreviate
    ? abbreviate(value, currency)
    : { short: `${currency} ${formatBRL(value)}`, full: `${currency} ${formatBRL(value)}` };

  const isAbbreviated = short !== full;

  return (
    <span
      className={`block truncate font-bold leading-tight ${sizeClass} ${className}`}
      title={full}
      aria-label={full}
    >
      {short}
      {isAbbreviated && (
        <span className="sr-only">{full}</span>
      )}
    </span>
  );
};
