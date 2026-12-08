import React from 'react';
import { CircleAlert, Compass, Inbox, RefreshCw } from 'lucide-react';
import { cn } from '../../lib/utils';
import { Button } from './Button';

// ─── Estados de bloco: vazio, erro e "não encontrado" (UX-024, UX-025) ───────

interface StateLayoutProps {
  icon: React.ReactNode;
  title: React.ReactNode;
  description?: React.ReactNode;
  action?: React.ReactNode;
  className?: string;
  compact?: boolean;
  role?: 'alert' | 'status';
  headingLevel?: 'h1' | 'h2' | 'h3';
}

const StateLayout: React.FC<StateLayoutProps> = ({
  icon,
  title,
  description,
  action,
  className,
  compact,
  role,
  headingLevel = 'h3',
}) => {
  const Heading = headingLevel;
  return (
    <div
      role={role}
      className={cn('flex flex-col items-center justify-center text-center', compact ? 'gap-2 px-4 py-6' : 'gap-3 px-6 py-12', className)}
    >
      <div className="flex h-12 w-12 items-center justify-center rounded-2xl bg-slate-100 text-slate-500" aria-hidden="true">
        {icon}
      </div>
      <Heading className={cn('font-semibold text-slate-800', headingLevel === 'h1' ? 'text-2xl' : 'text-base')}>{title}</Heading>
      {description && <p className="max-w-md text-sm text-slate-600">{description}</p>}
      {action && <div className="mt-1 flex flex-wrap items-center justify-center gap-2">{action}</div>}
    </div>
  );
};

export interface EmptyStateProps {
  /** Ícone neutro (lucide). */
  icon?: React.ReactNode;
  /** Ex.: "Nenhum ativo encontrado para os filtros aplicados." */
  title: React.ReactNode;
  description?: React.ReactNode;
  /** Ex.: <Button variant="secondary" onClick={limpar}>Limpar filtros</Button> */
  action?: React.ReactNode;
  compact?: boolean;
  className?: string;
}

/** Lista/bloco sem dados. Com filtros ativos, ofereça "Limpar filtros" na ação. */
export const EmptyState: React.FC<EmptyStateProps> = ({ icon, title, description, action, compact, className }) => (
  <StateLayout
    icon={icon ?? <Inbox className="h-6 w-6" />}
    title={title}
    description={description}
    action={action}
    compact={compact}
    className={className}
  />
);

export interface ErrorStateProps {
  /** Padrão: "Não foi possível carregar os dados." — prefira "Não foi possível carregar <entidade>." */
  title?: React.ReactNode;
  /** Detalhe (ex.: mensagem da API). */
  description?: React.ReactNode;
  /** Refaz a consulta com os mesmos filtros. */
  onRetry?: () => void;
  retryLabel?: string;
  retrying?: boolean;
  compact?: boolean;
  className?: string;
}

/** Falha de carregamento com saída "Tentar novamente", anunciada como alerta. */
export const ErrorState: React.FC<ErrorStateProps> = ({
  title = 'Não foi possível carregar os dados.',
  description,
  onRetry,
  retryLabel = 'Tentar novamente',
  retrying,
  compact,
  className,
}) => (
  <StateLayout
    role="alert"
    icon={<CircleAlert className="h-6 w-6 text-danger" />}
    title={title}
    description={description}
    compact={compact}
    className={className}
    action={onRetry && (
      <Button variant="secondary" onClick={onRetry} loading={retrying} leftIcon={<RefreshCw className="h-4 w-4" aria-hidden="true" />}>
        {retryLabel}
      </Button>
    )}
  />
);

export interface NotFoundStateProps {
  title?: React.ReactNode;
  description?: React.ReactNode;
  action?: React.ReactNode;
  /** h1 quando ocupa a página inteira (padrão), h2 dentro de uma tela. */
  headingLevel?: 'h1' | 'h2';
  className?: string;
}

/** Rota ou aba inexistente: nunca deixa a tela em branco (UX-024). */
export const NotFoundState: React.FC<NotFoundStateProps> = ({
  title = 'Página não encontrada',
  description = 'O endereço acessado não existe ou mudou de lugar.',
  action,
  headingLevel = 'h1',
  className,
}) => (
  <StateLayout
    icon={<Compass className="h-6 w-6" />}
    title={title}
    description={description}
    action={action}
    headingLevel={headingLevel}
    className={className}
  />
);
