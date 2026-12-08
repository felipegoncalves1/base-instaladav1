import React, { useEffect, useId, useMemo, useRef } from 'react';
import { KeyRound } from 'lucide-react';
import { Button } from '../ui/Button';
import { notify } from '../ui/Toast';
import { applyApiErrors, Form, FormErrorSummary, FormField, FormRootError, useZodForm } from '../ui/form';
import { CHANGE_PASSWORD_TEXTS as T } from './profileTexts';
import { passwordRules, requiredPasswordSchema, type PasswordPolicy } from './passwordPolicy';
import { PasswordInput, PasswordRules } from './PasswordFields';

export interface RequiredPasswordChangeProps {
  /** Login digitado na tela de entrada (mostrado e usado no campo oculto do gerenciador de senhas). */
  login: string;
  /** Senha provisória digitada no login: fica só na memória da tela, nunca no navegador. */
  currentPassword: string;
  policy: PasswordPolicy;
  /** Grava a nova senha e abre a sessão (POST /auth/login/change-password). */
  onSubmit: (newPassword: string) => Promise<unknown>;
  /** Depois de gravar: segue o login normal (ir para a Início). */
  onDone: () => void;
  /** "Voltar para o login": descarta a senha provisória da memória. */
  onCancel: () => void;
}

const safeId = (raw: string) => raw.replace(/[^a-zA-Z0-9_-]/g, '');

/**
 * Etapa obrigatória do primeiro acesso com senha provisória: a sessão só abre depois
 * de definir a nova senha (o servidor não entrega tokens antes disso). O foco vai
 * para o título ao abrir, para o leitor de tela anunciar a mudança de etapa.
 */
export const RequiredPasswordChange: React.FC<RequiredPasswordChangeProps> = ({
  login,
  currentPassword,
  policy,
  onSubmit,
  onDone,
  onCancel,
}) => {
  const baseId = `troca-obrigatoria-${safeId(useId())}`;
  const headingId = `${baseId}-titulo`;
  const rulesId = `${baseId}-regras`;
  const headingRef = useRef<HTMLHeadingElement>(null);

  const schema = useMemo(() => requiredPasswordSchema(policy, currentPassword), [policy, currentPassword]);
  const form = useZodForm(schema, { defaultValues: { newPassword: '', confirmPassword: '' } });
  const newPassword = form.watch('newPassword') ?? '';
  const rules = passwordRules(policy, currentPassword);
  const submitting = form.formState.isSubmitting;

  useEffect(() => {
    headingRef.current?.focus();
  }, []);

  const submit = async (values: { newPassword: string; confirmPassword: string }) => {
    try {
      await onSubmit(values.newPassword);
      notify.success(T.requiredSaved);
      onDone();
    } catch (err) {
      applyApiErrors(form, err, T.requiredError);
    }
  };

  return (
    <section aria-labelledby={headingId} className="space-y-4">
      <div className="text-center">
        <div className="mb-3 inline-flex h-12 w-12 items-center justify-center rounded-lg bg-slate-100 text-slate-700" aria-hidden="true">
          <KeyRound className="h-6 w-6" />
        </div>
        <h2 id={headingId} ref={headingRef} tabIndex={-1} className="text-lg font-bold text-slate-900 focus:outline-none">
          {T.requiredTitle}
        </h2>
        <p className="mt-1 text-sm text-slate-600">{T.requiredHelp}</p>
        <p className="mt-1 text-xs font-medium text-slate-600">{T.requiredAccount(login)}</p>
      </div>

      <Form form={form} onSubmit={submit} className="space-y-4">
        <input type="text" name="username" autoComplete="username" value={login} readOnly hidden />
        <FormErrorSummary />
        <FormRootError />

        <FormField name="newPassword" label={T.newPassword} required>
          {(f) => <PasswordInput {...f} toggleLabel={T.showNew} autoComplete="new-password" aria-describedby={rulesId} />}
        </FormField>
        <PasswordRules id={rulesId} value={newPassword} rules={rules} />

        <FormField name="confirmPassword" label={T.confirmPassword} required description={T.confirmHelp}>
          {(f) => <PasswordInput {...f} toggleLabel={T.showConfirm} autoComplete="new-password" />}
        </FormField>

        <Button type="submit" fullWidth loading={submitting} loadingText={T.saving}>
          {T.requiredSubmit}
        </Button>
        <Button type="button" variant="ghost" fullWidth onClick={onCancel} disabled={submitting}>
          {T.requiredBack}
        </Button>
      </Form>
    </section>
  );
};
