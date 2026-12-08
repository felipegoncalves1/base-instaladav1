import React, { createContext, useContext, useId } from 'react';
import { ChevronDown, CircleAlert } from 'lucide-react';
import { cn } from '../../lib/utils';

// ─── Campo de formulário acessível (UX-007, UX-015) ──────────────────────────
// <Field label="Descrição" required error={erro}><Input value… /></Field>
// - gera o id do controle e liga <label htmlFor>;
// - liga descrição e erro por aria-describedby; marca aria-invalid/aria-required;
// - o asterisco é visual (aria-hidden): o nome acessível é o rótulo.

export interface FieldContextValue {
  id: string;
  labelId: string;
  descriptionId?: string;
  errorId?: string;
  invalid: boolean;
  required: boolean;
  disabled?: boolean;
}

const FieldContext = createContext<FieldContextValue | null>(null);

/** Contexto do Field mais próximo (ou null fora de um Field). */
export function useFieldContext(): FieldContextValue | null {
  return useContext(FieldContext);
}

type AriaControlProps = {
  id?: string;
  'aria-describedby'?: string;
  'aria-invalid'?: boolean | 'true' | 'false' | 'grammar' | 'spelling';
  'aria-required'?: boolean | 'true' | 'false';
  'aria-labelledby'?: string;
  required?: boolean;
  disabled?: boolean;
};

const joinIds = (...ids: Array<string | undefined | false | null>) =>
  ids.filter(Boolean).join(' ') || undefined;

/**
 * Mescla as props de acessibilidade do Field com as do controle.
 * Use em controles próprios: `const a11y = useFieldControlProps(props)`.
 */
export function useFieldControlProps<T extends AriaControlProps>(props: T) {
  const field = useFieldContext();
  if (!field) {
    return {
      id: props.id,
      'aria-describedby': props['aria-describedby'],
      'aria-invalid': props['aria-invalid'],
      'aria-required': props['aria-required'] ?? (props.required || undefined),
      disabled: props.disabled,
    };
  }
  return {
    id: props.id ?? field.id,
    'aria-describedby': joinIds(props['aria-describedby'], field.descriptionId, field.invalid && field.errorId),
    'aria-invalid': props['aria-invalid'] ?? (field.invalid || undefined),
    'aria-required': props['aria-required'] ?? ((props.required ?? field.required) || undefined),
    disabled: props.disabled ?? field.disabled,
  };
}

export interface FieldProps {
  /** Rótulo visível (vira o nome acessível do controle). */
  label: React.ReactNode;
  /**
   * Controle do campo. Componentes do DS (Input, Select, SearchableSelect…)
   * leem o contexto sozinhos; <input>/<select>/<textarea> nativos recebem as
   * props automaticamente. Para estruturas compostas use a forma de função.
   */
  children: React.ReactNode | ((control: Required<Pick<FieldContextValue, 'id'>> & AriaControlProps) => React.ReactNode);
  /** Id do controle (padrão: gerado). */
  id?: string;
  /** Ajuda persistente abaixo do campo. */
  description?: React.ReactNode;
  /** Mensagem de erro (mostra borda, ícone e aria-invalid). */
  error?: React.ReactNode;
  required?: boolean;
  /** Mostra "(opcional)" ao lado do rótulo. */
  optional?: boolean;
  /** Rótulo só para leitor de tela (use com moderação, ex.: filtros com placeholder claro). */
  hideLabel?: boolean;
  disabled?: boolean;
  className?: string;
  labelClassName?: string;
}

const NATIVE_CONTROLS = new Set(['input', 'select', 'textarea']);

export const Field: React.FC<FieldProps> = ({
  label,
  children,
  id,
  description,
  error,
  required = false,
  optional = false,
  hideLabel = false,
  disabled,
  className,
  labelClassName,
}) => {
  const autoId = useId();
  const controlId = id ?? `campo-${autoId.replace(/[^a-zA-Z0-9_-]/g, '')}`;
  const labelId = `${controlId}-rotulo`;
  const descriptionId = description ? `${controlId}-ajuda` : undefined;
  const hasError = error !== undefined && error !== null && error !== false && error !== '';
  const errorId = hasError ? `${controlId}-erro` : undefined;

  const ctx: FieldContextValue = {
    id: controlId,
    labelId,
    descriptionId,
    errorId,
    invalid: hasError,
    required,
    disabled,
  };

  const controlProps: Required<Pick<FieldContextValue, 'id'>> & AriaControlProps = {
    id: controlId,
    'aria-describedby': joinIds(descriptionId, errorId),
    'aria-invalid': hasError || undefined,
    'aria-required': required || undefined,
    disabled,
  };

  let content: React.ReactNode;
  if (typeof children === 'function') {
    content = children(controlProps);
  } else if (React.isValidElement(children) && typeof children.type === 'string' && NATIVE_CONTROLS.has(children.type)) {
    const childProps = children.props as AriaControlProps;
    content = React.cloneElement(children as React.ReactElement<AriaControlProps>, {
      id: childProps.id ?? controlId,
      'aria-describedby': joinIds(childProps['aria-describedby'], descriptionId, errorId),
      'aria-invalid': childProps['aria-invalid'] ?? (hasError || undefined),
      'aria-required': childProps['aria-required'] ?? (required || undefined),
    });
  } else {
    content = children;
  }

  return (
    <div className={cn('flex min-w-0 flex-col gap-1.5', className)}>
      {/* Marcadores fora do <label>: o nome acessível é exatamente o rótulo. */}
      <div className={cn('flex flex-wrap items-baseline gap-x-1', hideLabel && 'sr-only')}>
        <label
          id={labelId}
          htmlFor={controlId}
          className={cn('text-sm font-medium text-slate-700', labelClassName)}
        >
          {label}
        </label>
        {required && <span aria-hidden="true" className="text-sm font-medium text-danger">*</span>}
        {optional && !required && <span className="text-xs text-slate-600">(opcional)</span>}
      </div>
      <FieldContext.Provider value={ctx}>{content}</FieldContext.Provider>
      {description && (
        <p id={descriptionId} className="text-xs text-slate-600">{description}</p>
      )}
      {hasError && (
        <p id={errorId} className="flex items-start gap-1 text-xs font-medium text-danger-fg">
          <CircleAlert className="mt-px h-3.5 w-3.5 shrink-0" aria-hidden="true" />
          <span>{error}</span>
        </p>
      )}
    </div>
  );
};

// ─── Controles ────────────────────────────────────────────────────────────────

/** Visual base dos campos (36 px, borda ≥ 3:1, erro em vermelho). */
export const fieldControlClasses =
  'block w-full rounded-lg border border-input bg-white text-sm text-slate-800 placeholder:text-slate-500 ' +
  'disabled:cursor-not-allowed disabled:bg-slate-100 disabled:text-slate-500 ' +
  'aria-[invalid=true]:border-danger';

const CONTROL_SIZES = {
  sm: 'h-10 px-2.5',
  md: 'h-12 px-3',
} as const;

export interface InputProps extends Omit<React.InputHTMLAttributes<HTMLInputElement>, 'size'> {
  size?: keyof typeof CONTROL_SIZES;
}

export const Input = React.forwardRef<HTMLInputElement, InputProps>(({ className, size = 'md', ...props }, ref) => {
  const a11y = useFieldControlProps(props);
  return (
    <input
      ref={ref}
      {...props}
      {...a11y}
      className={cn(fieldControlClasses, CONTROL_SIZES[size], className)}
    />
  );
});
Input.displayName = 'Input';

export type TextareaProps = React.TextareaHTMLAttributes<HTMLTextAreaElement>;

export const Textarea = React.forwardRef<HTMLTextAreaElement, TextareaProps>(({ className, rows = 3, ...props }, ref) => {
  const a11y = useFieldControlProps(props);
  return (
    <textarea
      ref={ref}
      rows={rows}
      {...props}
      {...a11y}
      className={cn(fieldControlClasses, 'px-3 py-2 leading-relaxed', className)}
    />
  );
});
Textarea.displayName = 'Textarea';

export interface SelectOption {
  value: string;
  label: string;
  disabled?: boolean;
}

export interface SelectProps extends Omit<React.SelectHTMLAttributes<HTMLSelectElement>, 'size'> {
  /** Opções (alternativa a passar <option> como filhos). */
  options?: SelectOption[];
  /** Primeira opção vazia (value=""), ex.: "Todos os status". */
  placeholder?: string;
  size?: keyof typeof CONTROL_SIZES;
  wrapperClassName?: string;
}

/**
 * <select> nativo com o mesmo visual do SearchableSelect (altura, borda e
 * chevron). Use para listas curtas (até ~10 opções) e filtros simples.
 */
export const Select = React.forwardRef<HTMLSelectElement, SelectProps>(
  ({ className, wrapperClassName, options, placeholder, size = 'md', children, ...props }, ref) => {
    const a11y = useFieldControlProps(props);
    return (
      <div className={cn('relative min-w-0', wrapperClassName)}>
        <select
          ref={ref}
          {...props}
          {...a11y}
          className={cn(fieldControlClasses, CONTROL_SIZES[size], 'cursor-pointer appearance-none pr-9', className)}
        >
          {placeholder !== undefined && <option value="">{placeholder}</option>}
          {options?.map(opt => (
            <option key={opt.value} value={opt.value} disabled={opt.disabled}>{opt.label}</option>
          ))}
          {children}
        </select>
        <ChevronDown
          aria-hidden="true"
          className="pointer-events-none absolute right-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-500"
        />
      </div>
    );
  },
);
Select.displayName = 'Select';

/** Banner de erro/aviso de formulário (ex.: erro devolvido pela API), anunciado. */
export const FormAlert: React.FC<{ children: React.ReactNode; tone?: 'danger' | 'warning' | 'info'; className?: string }> = ({
  children,
  tone = 'danger',
  className,
}) => {
  const tones = {
    danger: 'border-danger-border bg-danger-bg text-danger-fg',
    warning: 'border-warning-border bg-warning-bg text-warning-fg',
    info: 'border-info-border bg-info-bg text-info-fg',
  } as const;
  return (
    <div role={tone === 'danger' ? 'alert' : 'status'} className={cn('flex items-start gap-2 rounded-lg border px-3 py-2.5 text-sm', tones[tone], className)}>
      <CircleAlert className="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
      <div className="min-w-0">{children}</div>
    </div>
  );
};

export interface ErrorSummaryItem {
  /** Id do controle (para focar ao clicar). */
  fieldId?: string;
  message: string;
}

/**
 * Resumo de erros no topo do formulário (UX-015), para formulários sem
 * react-hook-form. Com RHF, use <FormErrorSummary /> de ./form.
 */
export const ErrorSummary: React.FC<{ errors: ErrorSummaryItem[]; className?: string }> = ({ errors, className }) => {
  if (errors.length === 0) return null;
  return (
    <div role="alert" className={cn('rounded-lg border border-danger-border bg-danger-bg px-3 py-2.5 text-sm text-danger-fg', className)}>
      <p className="font-semibold">
        {errors.length === 1 ? '1 campo precisa de atenção' : `${errors.length} campos precisam de atenção`}
      </p>
      <ul className="mt-1 list-disc space-y-0.5 pl-5">
        {errors.map((e, i) => (
          <li key={`${e.fieldId ?? 'erro'}-${i}`}>
            {e.fieldId ? (
              <button
                type="button"
                className="text-left underline underline-offset-2 hover:no-underline"
                onClick={() => document.getElementById(e.fieldId!)?.focus()}
              >
                {e.message}
              </button>
            ) : (
              e.message
            )}
          </li>
        ))}
      </ul>
    </div>
  );
};
