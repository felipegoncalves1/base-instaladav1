import React, { useState } from 'react';
import api from '../services/api';
import { useNavigate, useSearchParams, Link } from 'react-router-dom';
import { z } from 'zod';
import { ArrowLeft, Check, CheckCircle, Circle, Info, Key } from 'lucide-react';
import TechubLogo from '../components/TechubLogo';
import { useDocumentTitle } from '../hooks/useDocumentTitle';
import { Button } from '../components/ui/Button';
import { FormAlert, Input } from '../components/ui/Field';
import { Form, FormErrorSummary, FormField, useZodForm } from '../components/ui/form';
import { cn } from '../lib/utils';

// ─── Regras de senha (compartilhadas com o cadastro) ──────────────────────────

export const STRONG_PASSWORD_REGEX = /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[@$!%*?&#])[A-Za-z\d@$!%*?&#]{8,}$/;
export const PASSWORD_RULE_MESSAGE =
  'A senha deve possuir pelo menos 8 caracteres, incluindo uma letra maiúscula, uma minúscula, um número e um caractere especial (ex: !, @, #, $, %).';
export const EMAIL_REGEX = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

const PASSWORD_RULES: Array<{ label: string; test: (v: string) => boolean }> = [
  { label: 'Mínimo de 8 caracteres', test: v => v.length >= 8 },
  { label: 'Pelo menos uma letra maiúscula', test: v => /[A-Z]/.test(v) },
  { label: 'Pelo menos uma letra minúscula', test: v => /[a-z]/.test(v) },
  { label: 'Pelo menos um número', test: v => /[0-9]/.test(v) },
  { label: 'Pelo menos um caractere especial (ex: !, @, #, $, %)', test: v => /[@$!%*?&#]/.test(v) },
];

/** Lista de requisitos da senha: cada item com ícone e texto (não só cor). */
export const PasswordRequirements: React.FC<{ value: string; id?: string; title?: string }> = ({ value, id, title = 'Requisitos da senha:' }) => (
  <div id={id} className="space-y-1 rounded-lg border border-slate-200 bg-slate-50 p-2.5 text-xs">
    <p className="font-semibold text-slate-700">{title}</p>
    <ul className="space-y-1">
      {PASSWORD_RULES.map(rule => {
        const ok = rule.test(value);
        return (
          <li key={rule.label} className={cn('flex items-center gap-1.5', ok ? 'text-success-fg' : 'text-slate-600')}>
            {ok ? <Check className="h-3.5 w-3.5 flex-shrink-0" aria-hidden="true" /> : <Circle className="h-3 w-3 flex-shrink-0" aria-hidden="true" />}
            <span className="sr-only">{ok ? 'Atendido: ' : 'Pendente: '}</span>
            <span>{rule.label}</span>
          </li>
        );
      })}
    </ul>
  </div>
);

// ─── Schemas ──────────────────────────────────────────────────────────────────

const forgotSchema = z.object({
  email: z.string().trim().min(1, 'Informe o e-mail corporativo.').regex(EMAIL_REGEX, 'Informe um e-mail válido.'),
});

const resetSchema = z.object({
  newPassword: z.string(),
  confirmPassword: z.string(),
}).superRefine((v, ctx) => {
  if (!v.newPassword) {
    ctx.addIssue({ code: 'custom', path: ['newPassword'], message: 'Informe a nova senha.' });
  } else if (!STRONG_PASSWORD_REGEX.test(v.newPassword)) {
    ctx.addIssue({ code: 'custom', path: ['newPassword'], message: PASSWORD_RULE_MESSAGE });
  }
  if (!v.confirmPassword) {
    ctx.addIssue({ code: 'custom', path: ['confirmPassword'], message: 'Confirme a nova senha.' });
  } else if (v.newPassword && v.confirmPassword !== v.newPassword) {
    ctx.addIssue({ code: 'custom', path: ['confirmPassword'], message: 'As senhas digitadas não coincidem.' });
  }
});

const AD_PASSWORD_HINT = 'Usuários de rede (AD) alteram a senha pelo procedimento da TI.';

const SuccessAlert: React.FC<{ children: React.ReactNode }> = ({ children }) => (
  <div role="status" className="flex items-start gap-2 rounded-lg border border-success-border bg-success-bg px-3 py-2.5 text-sm text-success-fg">
    <CheckCircle className="mt-0.5 h-4 w-4 flex-shrink-0" aria-hidden="true" />
    <span>{children}</span>
  </div>
);

export const ResetPassword: React.FC = () => {
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const token = searchParams.get('token');
  useDocumentTitle(token ? 'Definir nova senha' : 'Recuperar senha');

  // Loading overlay states
  const [loading, setLoading] = useState(false);
  const [loadingMessage, setLoadingMessage] = useState('');

  // Forgot password states
  const forgotForm = useZodForm(forgotSchema, { defaultValues: { email: '' } });
  const [forgotSuccess, setForgotSuccess] = useState('');
  const [forgotError, setForgotError] = useState('');

  // Reset password states
  const resetForm = useZodForm(resetSchema, { defaultValues: { newPassword: '', confirmPassword: '' } });
  const newPassword = resetForm.watch('newPassword') ?? '';
  const confirmPassword = resetForm.watch('confirmPassword') ?? '';
  const [resetSuccess, setResetSuccess] = useState('');
  const [resetError, setResetError] = useState('');

  const triggerLoading = (msg: string) => {
    setLoadingMessage(msg);
    setLoading(true);
  };

  const stopLoading = () => {
    setLoading(false);
    setLoadingMessage('');
  };

  const handleForgotSubmit = async ({ email }: z.output<typeof forgotSchema>) => {
    triggerLoading('Aguarde, enviando e-mail de redefinição de senha...');
    setForgotError('');
    setForgotSuccess('');

    try {
      const response = await api.post('/auth/forgot-password', { email });
      if (response.data && response.data.success) {
        setForgotSuccess('Instruções encaminhadas com sucesso. Verifique sua caixa de e-mail.');
        forgotForm.reset({ email: '' });
      }
    } catch (err: any) {
      setForgotError(err.response?.data?.error || 'Erro ao processar solicitação de redefinição.');
    } finally {
      stopLoading();
    }
  };

  const handleResetSubmit = async (values: z.output<typeof resetSchema>) => {
    triggerLoading('Aguarde, salvando sua nova senha...');
    setResetError('');
    setResetSuccess('');

    try {
      const response = await api.post('/auth/reset-password', {
        token,
        new_password: values.newPassword
      });

      if (response.data && response.data.success) {
        setResetSuccess('Sua senha foi redefinida com sucesso! Você será redirecionado para o login.');
        setTimeout(() => {
          navigate('/login');
        }, 3000);
      }
    } catch (err: any) {
      setResetError(err.response?.data?.error || 'Erro ao redefinir a senha. O link pode ser inválido ou expirado.');
    } finally {
      stopLoading();
    }
  };

  const passwordsMatch = !!confirmPassword && confirmPassword === newPassword;

  return (
    <div className="relative flex min-h-screen items-center justify-center bg-slate-100 px-4 py-8 font-sans antialiased">
      {loading && (
        <div role="status" aria-live="polite" className="fixed inset-0 z-50 flex flex-col items-center justify-center space-y-4 bg-white/80 backdrop-blur-sm">
          <div className="h-12 w-12 animate-spin rounded-full border-4 border-primary border-t-transparent" aria-hidden="true" />
          <p className="text-sm font-semibold text-slate-800">{loadingMessage}</p>
        </div>
      )}

      <main className="relative w-full max-w-md space-y-6 overflow-hidden rounded-lg border border-slate-200 bg-white p-8 shadow-sm animate-fade-in">
        <div className="absolute left-0 right-0 top-0 h-1.5 bg-brand" aria-hidden="true" />

        <Link to="/login" className="inline-flex items-center gap-1 text-sm font-semibold text-slate-600 transition-colors hover:text-slate-900">
          <ArrowLeft className="h-4 w-4" aria-hidden="true" />
          Voltar para o login
        </Link>

        {/* IF TOKEN IS PRESENT: RESET PASSWORD MODE */}
        {token ? (
          <>
            <div className="text-center">
              <div className="mb-3 inline-flex h-12 w-12 items-center justify-center rounded-lg bg-slate-100 text-slate-700" aria-hidden="true">
                <Key className="h-6 w-6" />
              </div>
              <h1 className="text-xl font-bold text-slate-900">Definir nova senha</h1>
              <p className="mt-1 text-sm text-slate-600">Crie uma senha de acesso forte</p>
            </div>

            {resetError && <FormAlert>{resetError}</FormAlert>}
            {resetSuccess && <SuccessAlert>{resetSuccess}</SuccessAlert>}

            <Form form={resetForm} onSubmit={handleResetSubmit} className="space-y-4">
              <FormErrorSummary />

              <FormField name="newPassword" label="Nova senha" required>
                {(f) => (
                  <Input {...f} type="password" autoComplete="new-password" disabled={loading} aria-describedby="requisitos-nova-senha" />
                )}
              </FormField>
              <PasswordRequirements id="requisitos-nova-senha" value={newPassword} />

              <FormField name="confirmPassword" label="Confirmar senha" required>
                {(f) => <Input {...f} type="password" autoComplete="new-password" disabled={loading} />}
              </FormField>
              <p className={cn('flex items-center gap-1.5 text-xs', passwordsMatch ? 'text-success-fg' : 'text-slate-600')}>
                {passwordsMatch ? <Check className="h-3.5 w-3.5" aria-hidden="true" /> : <Circle className="h-3 w-3" aria-hidden="true" />}
                <span className="sr-only">{passwordsMatch ? 'Atendido: ' : 'Pendente: '}</span>
                As senhas digitadas devem coincidir
              </p>

              <Button type="submit" fullWidth loading={loading}>
                Atualizar minha senha
              </Button>
            </Form>
          </>
        ) : (
          /* OTHERWISE: REQUEST RECOVERY MODE */
          <>
            <div className="text-center">
              <div className="mb-3 inline-flex items-center justify-center">
                <TechubLogo showBackground={true} className="mb-1" />
              </div>
              <h1 className="text-xl font-bold text-slate-900">Recuperar minha senha</h1>
              <p className="mt-1 text-sm text-slate-600">Enviaremos as instruções de redefinição por e-mail</p>
            </div>

            {/* D-19: orientação para usuário de rede */}
            <div role="note" className="flex items-start gap-2 rounded-lg border border-info-border bg-info-bg px-3 py-2.5 text-sm text-info-fg">
              <Info className="mt-0.5 h-4 w-4 flex-shrink-0" aria-hidden="true" />
              <p>
                {AD_PASSWORD_HINT} A recuperação por e-mail vale apenas para contas com login local.
              </p>
            </div>

            {forgotError && <FormAlert>{forgotError}</FormAlert>}
            {forgotSuccess && <SuccessAlert>{forgotSuccess}</SuccessAlert>}

            <Form form={forgotForm} onSubmit={handleForgotSubmit} className="space-y-4">
              <FormErrorSummary />
              <FormField name="email" label="E-mail corporativo" required>
                {(f) => (
                  <Input {...f} type="email" autoComplete="email" placeholder="nome.sobrenome@empresa.com.br" disabled={loading} />
                )}
              </FormField>

              <Button type="submit" fullWidth loading={loading}>
                Enviar link de redefinição
              </Button>
            </Form>
          </>
        )}
      </main>
    </div>
  );
};
