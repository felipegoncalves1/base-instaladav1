import React from 'react';
import { Loader2 } from 'lucide-react';

/** Esqueleto exibido enquanto o código da tela carrega (rotas sob demanda). */
export const PageSkeleton: React.FC = () => (
  <div role="status" aria-live="polite" className="space-y-5">
    <span className="sr-only">Carregando a página...</span>
    <div className="space-y-2" aria-hidden="true">
      <div className="skeleton-wave h-7 w-56 rounded-md" />
      <div className="skeleton-wave h-4 w-80 max-w-full rounded-md" />
    </div>
    <div className="rounded-xl border border-slate-200 bg-white p-4" aria-hidden="true">
      <div className="skeleton-wave mb-4 h-10 w-full rounded-lg" />
      {Array.from({ length: 6 }).map((_, i) => (
        <div key={i} className="skeleton-wave mb-2 h-8 w-full rounded-md last:mb-0" />
      ))}
    </div>
  </div>
);

/** Carregamento de página inteira (sessão, telas públicas). */
export const FullPageLoader: React.FC<{ message?: string }> = ({ message = 'Carregando...' }) => (
  <div role="status" aria-live="polite" className="flex min-h-screen items-center justify-center gap-2 bg-white text-sm text-slate-600">
    <Loader2 className="h-4 w-4 animate-spin text-primary" aria-hidden="true" />
    {message}
  </div>
);
