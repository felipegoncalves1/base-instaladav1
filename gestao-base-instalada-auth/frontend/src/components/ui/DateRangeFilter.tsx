import React, { useId } from 'react';
import { cn } from '../../lib/utils';
import { Field, Input } from './Field';

export interface DateRange {
  from: string; // aaaa-MM-dd ou ''
  to: string;
}

export interface DateRangeFilterProps {
  value: DateRange;
  onChange: (next: DateRange) => void;
  /** Título do grupo (ex.: "Período de início"). Visível por padrão. */
  legend?: string;
  hideLegend?: boolean;
  /** Rótulos visíveis dos campos (textos existentes nas telas). */
  fromLabel?: string;
  toLabel?: string;
  min?: string;
  max?: string;
  disabled?: boolean;
  className?: string;
}

/**
 * Par de datas "de/até" com rótulos visíveis e quebra de linha (UX-022):
 * lado a lado a partir de 640 px, empilhado no celular. Valida "até ≥ de".
 */
export const DateRangeFilter: React.FC<DateRangeFilterProps> = ({
  value,
  onChange,
  legend,
  hideLegend = false,
  fromLabel = 'Data início (de)',
  toLabel = 'Data fim (até)',
  min,
  max,
  disabled,
  className,
}) => {
  const uid = useId().replace(/[^a-zA-Z0-9_-]/g, '');
  const invalidRange = !!value.from && !!value.to && value.to < value.from;

  return (
    <fieldset className={cn('min-w-0', className)}>
      {legend && (
        <legend className={cn('mb-1.5 text-sm font-medium text-slate-700', hideLegend && 'sr-only')}>{legend}</legend>
      )}
      <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
        <Field label={fromLabel} id={`periodo-de-${uid}`} disabled={disabled}>
          <Input
            type="date"
            value={value.from}
            min={min}
            max={value.to || max}
            onChange={e => onChange({ ...value, from: e.target.value })}
          />
        </Field>
        <Field
          label={toLabel}
          id={`periodo-ate-${uid}`}
          disabled={disabled}
          error={invalidRange ? 'A data final deve ser igual ou posterior à inicial.' : undefined}
        >
          <Input
            type="date"
            value={value.to}
            min={value.from || min}
            max={max}
            onChange={e => onChange({ ...value, to: e.target.value })}
          />
        </Field>
      </div>
    </fieldset>
  );
};
