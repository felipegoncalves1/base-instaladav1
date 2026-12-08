import React, { useState } from 'react';
import { Check, Circle, Eye, EyeOff } from 'lucide-react';
import { IconButton } from '../ui/IconButton';
import { Input, type InputProps } from '../ui/Field';
import { cn } from '../../lib/utils';
import { CHANGE_PASSWORD_TEXTS as T } from './profileTexts';
import type { PasswordRule } from './passwordPolicy';

export interface PasswordInputProps extends Omit<InputProps, 'type'> {
  /** Nome do botão de mostrar/ocultar (ex.: "Mostrar nova senha"); o estado vai em aria-pressed. */
  toggleLabel: string;
}

/**
 * Campo de senha com botão "mostrar senha" (aria-pressed). Dentro de um Field/FormField
 * recebe id, rótulo e aria-describedby do campo; aria-describedby extra (ex.: as regras)
 * é somado ao do campo.
 */
export const PasswordInput = React.forwardRef<HTMLInputElement, PasswordInputProps>(
  ({ toggleLabel, className, disabled, ...props }, ref) => {
    const [visible, setVisible] = useState(false);
    return (
      <div className="relative">
        <Input
          ref={ref}
          {...props}
          disabled={disabled}
          type={visible ? 'text' : 'password'}
          autoCapitalize="none"
          spellCheck={false}
          className={cn('pr-11', className)}
        />
        <IconButton
          label={toggleLabel}
          aria-pressed={visible}
          icon={visible ? <EyeOff /> : <Eye />}
          size="md"
          tooltip={false}
          disabled={disabled}
          className="absolute right-1 top-1/2 -translate-y-1/2"
          onClick={() => setVisible((v) => !v)}
        />
      </div>
    );
  },
);
PasswordInput.displayName = 'PasswordInput';

export interface PasswordRulesProps {
  /** Ligado ao campo da nova senha por aria-describedby. */
  id: string;
  value: string;
  rules: PasswordRule[];
  title?: string;
}

/** Regras da nova senha, conferidas enquanto a pessoa digita (ícone + texto, não só cor). */
export const PasswordRules: React.FC<PasswordRulesProps> = ({ id, value, rules, title = T.rulesTitle }) => (
  <div id={id} className="rounded-lg border border-slate-200 bg-slate-50 p-2.5 text-xs">
    <p className="font-semibold text-slate-700">{title}</p>
    <ul className="mt-1 space-y-1">
      {rules.map((rule) => {
        const ok = rule.test(value);
        return (
          <li key={rule.id} className={cn('flex items-center gap-1.5', ok ? 'text-success-fg' : 'text-slate-600')}>
            {ok
              ? <Check className="h-3.5 w-3.5 flex-shrink-0" aria-hidden="true" />
              : <Circle className="h-3 w-3 flex-shrink-0" aria-hidden="true" />}
            <span className="sr-only">{ok ? T.met : T.pending}</span>
            <span>{rule.label}</span>
          </li>
        );
      })}
    </ul>
  </div>
);
