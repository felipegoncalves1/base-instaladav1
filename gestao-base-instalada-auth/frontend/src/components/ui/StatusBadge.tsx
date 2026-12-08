import React from 'react';
import { cn } from '../../lib/utils';
import { getStatus, TONE_CLASSES, type StatusDomain, type StatusTone } from '../../utils/statusRegistry';

const SIZES = {
  sm: 'gap-1.5 px-2 py-0.5 text-xs',
  md: 'gap-1.5 px-2.5 py-1 text-xs',
} as const;

export interface StatusBadgeProps {
  /** Domínio do status (ciclo, ativo, contrato, usuario…). Ver utils/statusRegistry. */
  domain: StatusDomain;
  /** Código vindo da API (ex.: "EM_MANUTENCAO"). */
  status: string | null | undefined;
  /** Mostra o ícone do status no lugar do ponto. */
  showIcon?: boolean;
  /** Esconde o ponto/ícone (só texto). */
  plain?: boolean;
  size?: keyof typeof SIZES;
  className?: string;
}

/**
 * Status com rótulo pt-BR e cor semântica do registro único (UX-033).
 * Sempre texto + ponto (nunca só cor); contraste do texto ≥ 4,5:1.
 */
export const StatusBadge: React.FC<StatusBadgeProps> = ({
  domain,
  status,
  showIcon = false,
  plain = false,
  size = 'sm',
  className,
}) => {
  const def = getStatus(domain, status);
  const tone = TONE_CLASSES[def.tone];
  const Icon = def.icon;
  return (
    <span
      className={cn('inline-flex max-w-full items-center whitespace-nowrap rounded-full font-medium', tone.badge, SIZES[size], className)}
      data-status={status ?? ''}
      data-tone={def.tone}
    >
      {!plain && (showIcon ? (
        <Icon className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
      ) : (
        <span
          aria-hidden="true"
          className={cn('h-1.5 w-1.5 shrink-0 rounded-full', tone.dot, def.live && 'status-pulse')}
        />
      ))}
      <span className="truncate">{def.label}</span>
    </span>
  );
};

export interface BadgeProps {
  tone?: StatusTone;
  children: React.ReactNode;
  icon?: React.ReactNode;
  size?: keyof typeof SIZES;
  className?: string;
}

/** Selo genérico com tom semântico (para rótulos que não são status de domínio). */
export const Badge: React.FC<BadgeProps> = ({ tone = 'neutral', children, icon, size = 'sm', className }) => (
  <span className={cn('inline-flex max-w-full items-center whitespace-nowrap rounded-full font-medium', TONE_CLASSES[tone].badge, SIZES[size], className)}>
    {icon}
    <span className="truncate">{children}</span>
  </span>
);
