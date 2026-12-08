import React from 'react';
import { Loader2 } from 'lucide-react';
import { cn } from '../../lib/utils';

interface SpinnerProps {
  className?: string;
  /** Texto para leitor de tela; sem ele o ícone é decorativo. */
  label?: string;
}

/** Indicador de carregamento. Com `label`, anuncia o estado (`role="status"`). */
export const Spinner: React.FC<SpinnerProps> = ({ className, label }) => (
  <span role={label ? 'status' : undefined} className="inline-flex items-center">
    <Loader2 aria-hidden="true" className={cn('h-4 w-4 animate-spin', className)} />
    {label && <span className="sr-only">{label}</span>}
  </span>
);
