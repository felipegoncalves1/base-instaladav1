import React from 'react';
import { Slot } from '@radix-ui/react-slot';
import { cva, type VariantProps } from 'class-variance-authority';
import { Loader2 } from 'lucide-react';
import { cn } from '../../lib/utils';

// Alturas (raiz 12 px): sm 30 px · md 36 px · lg 44 px (toque).
export const buttonVariants = cva(
  'inline-flex items-center justify-center gap-2 whitespace-nowrap rounded-lg font-semibold transition-colors select-none disabled:cursor-not-allowed disabled:opacity-50 [&_svg]:shrink-0',
  {
    variants: {
      variant: {
        /** Ação principal da tela — no máximo uma por tela/rodapé. */
        primary: 'bg-primary text-white shadow-sm hover:bg-primary-hover',
        /** Ações secundárias e ações destrutivas na tela (D-09: vermelho só no diálogo). */
        secondary: 'border border-slate-300 bg-white text-slate-700 hover:border-slate-400 hover:bg-slate-50',
        /** Ações terciárias, barras de ferramenta. */
        ghost: 'text-slate-700 hover:bg-slate-100',
        /** Só dentro de diálogos de confirmação destrutiva. */
        danger: 'bg-danger-solid text-white shadow-sm hover:bg-danger-hover',
        /** Ação em forma de link. */
        link: 'text-primary underline-offset-4 hover:underline',
      },
      size: {
        sm: 'h-10 px-3 text-sm',
        md: 'h-12 px-4 text-sm',
        lg: 'h-[3.6667rem] px-5 text-base',
        'icon-sm': 'h-8 w-8 p-0',
        icon: 'h-10 w-10 p-0',
        'icon-lg': 'h-12 w-12 p-0',
      },
      fullWidth: {
        true: 'w-full',
      },
    },
    compoundVariants: [
      { variant: 'link', size: ['sm', 'md', 'lg'], className: 'h-auto px-0' },
    ],
    defaultVariants: {
      variant: 'primary',
      size: 'md',
    },
  },
);

export interface ButtonProps
  extends React.ButtonHTMLAttributes<HTMLButtonElement>,
    VariantProps<typeof buttonVariants> {
  /** Mostra indicador, desabilita e marca `aria-busy`. */
  loading?: boolean;
  /** Texto exibido durante o carregamento (padrão: mantém o rótulo). */
  loadingText?: string;
  /** Ícone à esquerda do rótulo. */
  leftIcon?: React.ReactNode;
  /** Ícone à direita do rótulo. */
  rightIcon?: React.ReactNode;
  /** Renderiza o filho (ex.: <Link>) com o visual do botão. */
  asChild?: boolean;
}

export const Button = React.forwardRef<HTMLButtonElement, ButtonProps>(
  (
    {
      className,
      variant,
      size,
      fullWidth,
      loading = false,
      loadingText,
      leftIcon,
      rightIcon,
      asChild = false,
      disabled,
      type,
      children,
      ...props
    },
    ref,
  ) => {
    const classes = cn(buttonVariants({ variant, size, fullWidth }), className);

    if (asChild) {
      return (
        <Slot ref={ref} className={classes} {...props}>
          {children}
        </Slot>
      );
    }

    return (
      <button
        ref={ref}
        type={type ?? 'button'}
        className={classes}
        disabled={disabled || loading}
        aria-busy={loading || undefined}
        {...props}
      >
        {loading ? <Loader2 aria-hidden="true" className="h-4 w-4 animate-spin" /> : leftIcon}
        {loading && loadingText ? loadingText : children}
        {!loading && rightIcon}
      </button>
    );
  },
);
Button.displayName = 'Button';
