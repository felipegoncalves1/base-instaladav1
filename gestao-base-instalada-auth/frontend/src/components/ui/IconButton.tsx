import React from 'react';
import { Button, type ButtonProps } from './Button';
import { Tooltip } from './Tooltip';
import { cn } from '../../lib/utils';

export interface IconButtonProps
  extends Omit<ButtonProps, 'children' | 'size' | 'leftIcon' | 'rightIcon' | 'loadingText' | 'asChild' | 'fullWidth'> {
  /** Nome acessível obrigatório (vira aria-label e dica). Ex.: "Editar ativo SN-123". */
  label: string;
  /** Ícone (lucide). Recebe tamanho padrão de 16 px. */
  icon: React.ReactNode;
  /** sm = 24 px (mínimo WCAG 2.5.8) · md = 30 px · lg = 36 px. */
  size?: 'sm' | 'md' | 'lg';
  /** Mostrar dica no hover/foco (padrão: true). */
  tooltip?: boolean;
  /** Texto da dica, quando diferente do label. */
  tooltipContent?: React.ReactNode;
  tooltipSide?: 'top' | 'right' | 'bottom' | 'left';
}

const SIZE_MAP = { sm: 'icon-sm', md: 'icon', lg: 'icon-lg' } as const;

/** Botão só com ícone: sempre com nome acessível, área mínima de 24×24 px e dica. */
export const IconButton = React.forwardRef<HTMLButtonElement, IconButtonProps>(
  ({ label, icon, size = 'md', variant = 'ghost', tooltip = true, tooltipContent, tooltipSide, className, ...props }, ref) => {
    const button = (
      <Button
        ref={ref}
        variant={variant}
        size={SIZE_MAP[size]}
        aria-label={label}
        className={cn('text-slate-600 hover:text-slate-900 [&_svg]:h-4 [&_svg]:w-4', className)}
        {...props}
      >
        {icon}
      </Button>
    );
    return (
      <Tooltip content={tooltipContent ?? label} side={tooltipSide} disabled={!tooltip}>
        {button}
      </Tooltip>
    );
  },
);
IconButton.displayName = 'IconButton';
