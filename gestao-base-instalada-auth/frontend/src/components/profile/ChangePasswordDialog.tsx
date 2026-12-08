import React, { useEffect, useId, useMemo } from 'react';
import { AppModal } from '../AppModal';
import { Button } from '../ui/Button';
import { DialogCancelButton } from '../ui/DialogParts';
import { notify } from '../ui/Toast';
import { applyApiErrors, Form, FormErrorSummary, FormField, FormRootError, useZodForm } from '../ui/form';
import { CHANGE_PASSWORD_TEXTS as T } from './profileTexts';
import { changePasswordSchema, normalizePasswordPolicy, passwordRules, type PasswordPolicy } from './passwordPolicy';
import { PasswordInput, PasswordRules } from './PasswordFields';

export interface ChangePasswordDialogProps {
  open: boolean;
  onClose: () => void;
  /** Regras vindas de /auth/me (sem elas, a política forte, que é o padrão). */
  policy?: PasswordPolicy | null;
  /** Login da conta: vai num campo oculto para o gerenciador de senhas associar a senha nova. */
  login?: string;
  /** Grava a troca (PUT /auth/me/password). Recusa da API → erros nos campos. */
  onSubmit: (currentPassword: string, newPassword: string) => Promise<unknown>;
}

const EMPTY = { currentPassword: '', newPassword: '', confirmPassword: '' };
const safeId = (raw: string) => raw.replace(/[^a-zA-Z0-9_-]/g, '');

/**
 * Janela "Alterar senha" (conta local), aberta pelo menu da conta: senha atual, nova e
 * confirmação, com mostrar/ocultar e as regras visíveis. Erros da API vão para o campo
 * (applyApiErrors); sucesso fecha e avisa. Os campos são limpos ao abrir e ao fechar.
 */
export const ChangePasswordDialog: React.FC<ChangePasswordDialogProps> = ({ open, onClose, policy, login, onSubmit }) => {
  const { strong, minLength, maxLength } = normalizePasswordPolicy(policy);
  const effectivePolicy = useMemo(() => ({ strong, minLength, maxLength }), [strong, minLength, maxLength]);
  const schema = useMemo(() => changePasswordSchema(effectivePolicy), [effectivePolicy]);
  const form = useZodForm(schema, { defaultValues: EMPTY });
  const formId = `alterar-senha-${safeId(useId())}`;
  const rulesId = `${formId}-regras`;

  // Senha não fica na memória do formulário entre uma abertura e outra.
  useEffect(() => {
    form.reset(EMPTY);
  }, [open, form]);

  const currentPassword = form.watch('currentPassword') ?? '';
  const newPassword = form.watch('newPassword') ?? '';
  const rules = passwordRules(effectivePolicy, currentPassword || undefined);
  const submitting = form.formState.isSubmitting;

  const submit = async (values: typeof EMPTY) => {
    try {
      await onSubmit(values.currentPassword, values.newPassword);
      notify.success(T.saved);
      onClose();
    } catch (err) {
      applyApiErrors(form, err, T.error);
    }
  };

  return (
    <AppModal
      open={open}
      onClose={onClose}
      title={T.title}
      description={T.help}
      size="md"
      confirmOnClose={false}
      footer={(
        <>
          <DialogCancelButton disabled={submitting}>{T.cancel}</DialogCancelButton>
          <Button type="submit" form={formId} loading={submitting} loadingText={T.saving}>{T.save}</Button>
        </>
      )}
    >
      <Form form={form} onSubmit={submit} id={formId} className="space-y-4">
        {login && <input type="text" name="username" autoComplete="username" value={login} readOnly hidden />}
        <FormErrorSummary />
        <FormRootError />

        <FormField name="currentPassword" label={T.currentPassword} required>
          {(f) => <PasswordInput {...f} toggleLabel={T.showCurrent} autoComplete="current-password" />}
        </FormField>

        <FormField name="newPassword" label={T.newPassword} required>
          {(f) => (
            <PasswordInput
              {...f}
              toggleLabel={T.showNew}
              autoComplete="new-password"
              aria-describedby={rulesId}
            />
          )}
        </FormField>
        <PasswordRules id={rulesId} value={newPassword} rules={rules} />

        <FormField name="confirmPassword" label={T.confirmPassword} required description={T.confirmHelp}>
          {(f) => <PasswordInput {...f} toggleLabel={T.showConfirm} autoComplete="new-password" />}
        </FormField>
      </Form>
    </AppModal>
  );
};
