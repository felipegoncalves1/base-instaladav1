import React, { useEffect, useId, useState } from 'react';
import { useNavigate, Link } from 'react-router-dom';
import { z } from 'zod';
import { CheckCircle, Eye, EyeOff } from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import TechubLogo from '../components/TechubLogo';
import bgImg from '../assets/Fundopagelogin.jpg';
import { getAndClearSessionExpiredMessage } from '../hooks/useSessionTimeout';
import { useDocumentTitle } from '../hooks/useDocumentTitle';
import { Button } from '../components/ui/Button';
import { IconButton } from '../components/ui/IconButton';
import { FormAlert, Input } from '../components/ui/Field';
import { Form, FormErrorSummary, FormField, useZodForm } from '../components/ui/form';
import { toApiError } from '../services/apiError';
import { RequiredPasswordChange } from '../components/profile/RequiredPasswordChange';
import { policyFromApiDetails, type PasswordPolicy } from '../components/profile/passwordPolicy';

/** Login aceito com senha provisória: dados da etapa "Defina sua nova senha" (só em memória). */
interface PendingPasswordChange {
  login: string;
  password: string;
  policy: PasswordPolicy;
}

const loginSchema = z.object({
  login: z.string().trim().min(1, 'Informe o login.'),
  password: z.string().min(1, 'Informe a senha.'),
});

type LoginValues = z.output<typeof loginSchema>;

export const Login: React.FC = () => {
  useDocumentTitle('Entrar');
  const { login, completeRequiredPasswordChange } = useAuth();
  const navigate = useNavigate();
  const adHelpId = useId();

  const form = useZodForm(loginSchema, { defaultValues: { login: '', password: '' } });
  const [showPassword, setShowPassword] = useState(false);
  // Senha provisória: login e senha ficam só aqui (memória da tela) até a troca terminar.
  const [pendingChange, setPendingChange] = useState<PendingPasswordChange | null>(null);

  const [loading, setLoading] = useState(false);
  const [loadingMessage, setLoadingMessage] = useState('');
  const [errorMsg, setErrorMsg] = useState('');
  const [successMsg, setSuccessMsg] = useState('');
  const [sessionExpiredMsg, setSessionExpiredMsg] = useState<string | null>(null);

  // Show session expired message when redirected from inactivity logout
  useEffect(() => {
    const msg = getAndClearSessionExpiredMessage();
    if (msg) setSessionExpiredMsg(msg);
  }, []);

  const triggerLoading = (msg: string) => {
    setLoadingMessage(msg);
    setLoading(true);
  };

  const stopLoading = () => {
    setLoading(false);
    setLoadingMessage('');
  };

  const handleSubmit = async (values: LoginValues) => {
    triggerLoading('Aguarde, autenticando na rede corporativa...');
    setErrorMsg('');
    setSuccessMsg('');

    try {
      const response = await login(values.login, values.password);
      if (response && response.accessToken) {
        navigate('/');
      } else if (response?.message) {
        setSuccessMsg(response.message);
      }
    } catch (err: any) {
      // Login e senha conferem, mas a senha é provisória: etapa "Defina sua nova senha".
      const apiError = toApiError(err);
      if (apiError.code === 'PASSWORD_CHANGE_REQUIRED') {
        setPendingChange({ login: values.login, password: values.password, policy: policyFromApiDetails(apiError.details) });
        form.setValue('password', '');
        return;
      }

      const isNetworkError =
        err?.message === 'Network Error' ||
        err?.code === 'ERR_NETWORK' ||
        (!err?.response && !err?.status);

      const rawMsg: string =
        err.response?.data?.message ||
        err.response?.data?.error ||
        err.message ||
        '';

      // Nunca exibir SQL, stack trace ou mensagens técnicas ao usuário
      const looksLikeSql = /^(select|insert|update|delete|create|drop|alter)\s/i.test(rawMsg);
      const looksLikeInfra = /ECONNRESET|ETIMEDOUT|ECONNREFUSED|EPIPE|PROTOCOL_|read ECONN/i.test(rawMsg);

      const userMsg = isNetworkError
        ? 'Não foi possível conectar ao servidor. Verifique sua conexão ou contate o suporte.'
        : looksLikeSql || looksLikeInfra
          ? 'Serviço temporariamente indisponível. Tente novamente em instantes.'
          : rawMsg || 'Erro ao efetuar login. Verifique suas credenciais.';

      setErrorMsg(userMsg);
    } finally {
      stopLoading();
    }
  };

  return (
    <div className="relative flex min-h-screen items-center justify-center overflow-hidden bg-slate-100 px-4 py-8 font-sans antialiased">
      {/* Fundo decorativo (fora da árvore de acessibilidade) */}
      <div className="pointer-events-none absolute inset-0 z-0 select-none" aria-hidden="true">
        <img src={bgImg} alt="" className="h-full w-full object-cover opacity-[0.35] grayscale" />
        <div className="absolute inset-0 bg-gradient-to-b from-slate-100/50 via-transparent to-slate-100/80" />
      </div>

      {loading && (
        <div role="status" aria-live="polite" className="fixed inset-0 z-50 flex flex-col items-center justify-center space-y-4 bg-white/80 backdrop-blur-sm">
          <div className="h-12 w-12 animate-spin rounded-full border-4 border-primary border-t-transparent" aria-hidden="true" />
          <p className="text-sm font-semibold text-slate-800">{loadingMessage}</p>
        </div>
      )}

      <main className="relative z-10 w-full max-w-md space-y-6 overflow-hidden rounded-lg border border-slate-200 bg-white p-8 shadow-sm animate-fade-in">
        <div className="absolute left-0 right-0 top-0 h-1.5 bg-brand" aria-hidden="true" />

        <div className="text-center">
          <div className="mb-3 inline-flex items-center justify-center">
            <TechubLogo showBackground={true} className="mb-1" />
          </div>
          <h1 className="text-xl font-bold text-slate-900">Gestão de Base Instalada</h1>
          <p className="mt-1 text-sm text-slate-600">Conecte-se com seu login de rede corporativo</p>
        </div>

        {pendingChange ? (
          /* Senha provisória: sem sessão (nem acesso às telas) até definir a nova senha. */
          <RequiredPasswordChange
            login={pendingChange.login}
            currentPassword={pendingChange.password}
            policy={pendingChange.policy}
            onSubmit={(newPassword) => completeRequiredPasswordChange(pendingChange.login, pendingChange.password, newPassword)}
            onDone={() => {
              setPendingChange(null);
              navigate('/');
            }}
            onCancel={() => setPendingChange(null)}
          />
        ) : (
        <>
        {/* Session expired message — shown when redirected by inactivity logout */}
        {sessionExpiredMsg && <FormAlert tone="warning">{sessionExpiredMsg}</FormAlert>}

        {errorMsg && <FormAlert>{errorMsg}</FormAlert>}

        {successMsg && (
          <div role="status" className="flex items-start gap-2 rounded-lg border border-success-border bg-success-bg px-3 py-2.5 text-sm text-success-fg">
            <CheckCircle className="mt-0.5 h-4 w-4 flex-shrink-0" aria-hidden="true" />
            <span>{successMsg}</span>
          </div>
        )}

        <Form form={form} onSubmit={handleSubmit} className="space-y-4">
          <FormErrorSummary />

          <FormField name="login" label="Login" description="Use seu login de rede (ex.: nome.sobrenome) ou o e-mail corporativo.">
            {(f) => (
              <Input
                {...f}
                type="text"
                autoComplete="username"
                autoCapitalize="none"
                spellCheck={false}
                disabled={loading}
              />
            )}
          </FormField>

          <FormField name="password" label="Senha">
            {(f) => (
              <div className="relative">
                <Input
                  {...f}
                  type={showPassword ? 'text' : 'password'}
                  autoComplete="current-password"
                  disabled={loading}
                  className="pr-11"
                />
                <IconButton
                  label="Mostrar senha"
                  aria-pressed={showPassword}
                  icon={showPassword ? <EyeOff /> : <Eye />}
                  size="md"
                  tooltip={false}
                  className="absolute right-1 top-1/2 -translate-y-1/2"
                  onClick={() => setShowPassword(v => !v)}
                />
              </div>
            )}
          </FormField>

          <Button type="submit" fullWidth loading={loading} loadingText="Autenticando...">
            Entrar
          </Button>

          <div className="space-y-1 text-center">
            <Link to="/forgot-password" aria-describedby={adHelpId} className="text-sm font-semibold text-primary hover:underline">
              Esqueceu a senha?
            </Link>
            <p id={adHelpId} className="text-xs text-slate-600">
              Usuários de rede (AD) alteram a senha pelo procedimento da TI.
            </p>
          </div>
        </Form>

        <div className="border-t border-slate-200 pt-4 text-center">
          <p className="text-sm text-slate-600">
            Ainda não possui acesso?{' '}
            <Link to="/register" className="font-semibold text-primary hover:underline">
              Solicitar cadastro
            </Link>
          </p>
        </div>
        </>
        )}
      </main>
    </div>
  );
};
