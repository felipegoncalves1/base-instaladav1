import React, { useState } from 'react';
import api from '../services/api';
import { Link, useSearchParams } from 'react-router-dom';
import { z } from 'zod';
import { ArrowLeft, CheckCircle } from 'lucide-react';
import TechubLogo from '../components/TechubLogo';
import bgImg from '../assets/Fundopagelogin.jpg';
import { useDocumentTitle } from '../hooks/useDocumentTitle';
import { Button } from '../components/ui/Button';
import { FormAlert, Input, Select } from '../components/ui/Field';
import { Form, FormErrorSummary, FormField, useZodForm } from '../components/ui/form';
import { AUTH_TYPE_OPTIONS } from '../utils/enumLabels';
import { EMAIL_REGEX, PASSWORD_RULE_MESSAGE, PasswordRequirements, STRONG_PASSWORD_REGEX } from './ResetPassword';

const DEPARTAMENTOS_LISTA = ['Operações', 'Comercial', 'TI', 'Backoffice', 'Financeiro', 'Compras', 'RH', 'Administração', 'Auditoria', 'Outro'];
const CARGOS_LISTA = ['Estagiário', 'Assistente', 'Analista', 'Especialista', 'Coordenador', 'Supervisor', 'Gestor', 'Gerente', 'Diretor', 'Administrador', 'Outro'];

const checkSchema = z.object({
  login: z.string().trim().min(1, 'Informe o login de rede.'),
});

const registerSchema = z.object({
  name: z.string().trim().min(1, 'Informe o nome completo.'),
  email: z.string().trim().min(1, 'Informe o e-mail corporativo.').regex(EMAIL_REGEX, 'Informe um e-mail válido.'),
  login: z.string().trim().min(1, 'Informe o login.'),
  authType: z.enum(['local', 'ad']),
  department: z.string(),
  position: z.string(),
  password: z.string(),
}).superRefine((v, ctx) => {
  if (v.authType !== 'local') return;
  if (!v.password) {
    ctx.addIssue({ code: 'custom', path: ['password'], message: 'Informe a senha.' });
  } else if (!STRONG_PASSWORD_REGEX.test(v.password)) {
    ctx.addIssue({ code: 'custom', path: ['password'], message: PASSWORD_RULE_MESSAGE });
  }
});

type RegisterValues = z.input<typeof registerSchema>;

const EMPTY_FORM: RegisterValues = {
  name: '', email: '', login: '', authType: 'local', department: '', position: '', password: '',
};

const readOnlyClass = 'read-only:bg-slate-50 read-only:text-slate-600';

export const Register: React.FC = () => {
  useDocumentTitle('Solicitar acesso');
  const [searchParams] = useSearchParams();
  const initialLogin = searchParams.get('login') || '';

  const [step, setStep] = useState<'check' | 'form'>('check');
  const [existsInAd, setExistsInAd] = useState(false);

  const checkForm = useZodForm(checkSchema, { defaultValues: { login: initialLogin } });
  const form = useZodForm(registerSchema, { defaultValues: EMPTY_FORM });
  const authType = form.watch('authType');
  const password = form.watch('password') ?? '';
  // Campos vindos da rede (AD) ficam só para leitura (antes: desabilitados).
  const [adFilled, setAdFilled] = useState<{ name: boolean; email: boolean }>({ name: false, email: false });

  const [loading, setLoading] = useState(false);
  const [loadingMessage, setLoadingMessage] = useState('');
  const [errorMsg, setErrorMsg] = useState('');
  const [successMsg, setSuccessMsg] = useState('');
  const [adWarningMsg, setAdWarningMsg] = useState('');
  const [adNotFound, setAdNotFound] = useState(false);

  const triggerLoading = (msg: string) => {
    setLoadingMessage(msg);
    setLoading(true);
  };

  const stopLoading = () => {
    setLoading(false);
    setLoadingMessage('');
  };

  const checkADUser = async ({ login: typedLogin }: z.output<typeof checkSchema>) => {
    triggerLoading('Aguarde, consultando o usuário na rede (AD)...');
    setErrorMsg('');
    setSuccessMsg('');
    setAdWarningMsg('');
    setAdNotFound(false);
    try {
      const res = await api.post('/auth/check-ad', { login: typedLogin });
      if (res.data?.success && res.data.data.existsInAd) {
        const normalized = res.data.data || {};
        const fullName = normalized.fullName || normalized.name || '';
        const usernameFromAd = normalized.username || normalized.login || typedLogin;
        const corporateEmail = normalized.email || '';
        const dept = normalized.department || '';
        const role = normalized.position || normalized.title || '';

        form.reset({
          name: fullName,
          email: corporateEmail,
          login: usernameFromAd,
          authType: 'ad',
          department: dept,
          position: role,
          password: '',
        });
        setAdFilled({ name: !!fullName, email: !!corporateEmail });
        setExistsInAd(true);
        setStep('form');

        const missingFields: string[] = [];
        if (!fullName) missingFields.push('Nome completo');
        if (!corporateEmail) missingFields.push('E-mail corporativo');
        if (!dept) missingFields.push('Departamento / setor');
        if (!role) missingFields.push('Cargo / função');

        if (missingFields.length > 0) {
          setAdWarningMsg(`Alguns campos não vieram do AD (${missingFields.join(', ')}). Você pode completar manualmente antes de solicitar.`);
        }

        setSuccessMsg('Usuário localizado na rede (AD). Confira os dados e clique em "Solicitar acesso".');
      } else {
        form.reset({ ...EMPTY_FORM, login: typedLogin, authType: 'ad' });
        setExistsInAd(false);
        setStep('check');
        setAdNotFound(true);
        setErrorMsg('Usuário não localizado na rede (AD). Corrija o login de rede e tente novamente.');
      }
    } catch (err: any) {
      setAdNotFound(true);
      setErrorMsg(
        err.response?.data?.message ||
        err.response?.data?.error ||
        'Erro ao consultar o login na rede (AD).'
      );
    } finally {
      stopLoading();
    }
  };

  const startLocalRegistration = () => {
    form.reset({ ...EMPTY_FORM, login: checkForm.getValues('login').trim(), authType: 'local' });
    setAdFilled({ name: false, email: false });
    setExistsInAd(false);
    setStep('form');
    setErrorMsg('');
    setSuccessMsg('');
    setAdNotFound(false);
  };

  const backToCheck = () => {
    setStep('check');
    setSuccessMsg('');
    setErrorMsg('');
    setAdWarningMsg('');
  };

  const handleSubmit = async (values: z.output<typeof registerSchema>) => {
    triggerLoading('Aguarde, processando sua solicitação de cadastro...');
    setErrorMsg('');
    setSuccessMsg('');

    try {
      const response = await api.post('/auth/register', {
        name: String(values.name).trim(),
        email: String(values.email).trim(),
        login: String(values.login).trim(),
        auth_type: values.authType,
        password: values.authType === 'local' ? values.password : null,
        position: values.position || null,
        department: values.department || null
      });

      if (response.data && response.data.success) {
        setSuccessMsg(response.data.data.message || 'Solicitação de cadastro enviada para análise.');
        form.reset(EMPTY_FORM);
        checkForm.reset({ login: '' });
        setStep('check');
        setAdWarningMsg('');
      }
    } catch (err: any) {
      setErrorMsg(err.response?.data?.error || 'Erro ao submeter solicitação de cadastro.');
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

        <Link to="/login" className="inline-flex items-center gap-1 text-sm font-semibold text-slate-600 transition-colors hover:text-slate-900">
          <ArrowLeft className="h-4 w-4" aria-hidden="true" />
          Voltar para o login
        </Link>

        <div className="text-center">
          <div className="mb-3 inline-flex items-center justify-center">
            <TechubLogo showBackground={true} className="mb-1" />
          </div>
          <h1 className="text-xl font-bold text-slate-900">Solicitar acesso</h1>
          <p className="mt-1 text-sm text-slate-600">Preencha sua ficha para liberação do cadastro corporativo</p>
        </div>

        {errorMsg && <FormAlert>{errorMsg}</FormAlert>}

        {successMsg && (
          <div role="status" className="flex items-start gap-2 rounded-lg border border-success-border bg-success-bg px-3 py-2.5 text-sm text-success-fg">
            <CheckCircle className="mt-0.5 h-4 w-4 flex-shrink-0" aria-hidden="true" />
            <span>{successMsg}</span>
          </div>
        )}

        {adWarningMsg && <FormAlert tone="warning">{adWarningMsg}</FormAlert>}

        {step === 'check' ? (
          <div className="space-y-4">
            <Form form={checkForm} onSubmit={checkADUser} className="space-y-4">
              <FormField
                name="login"
                label="Login de rede"
                required
                description="A consulta usa a conta de serviço de rede (AD) configurada no sistema."
              >
                {(f) => <Input {...f} type="text" autoComplete="username" autoCapitalize="none" spellCheck={false} disabled={loading} placeholder="Ex.: nome.sobrenome" />}
              </FormField>
              <Button type="submit" fullWidth loading={loading}>
                Consultar dados no AD
              </Button>
            </Form>

            {adNotFound && (
              <div className="mt-2 flex flex-col items-center gap-2 border-t border-slate-200 pt-4">
                <p className="text-center text-sm text-slate-600">
                  Não tem conta de rede (AD)? Solicite o cadastro com login local.
                </p>
                <Button variant="secondary" fullWidth onClick={startLocalRegistration}>
                  Solicitar cadastro com login local
                </Button>
              </div>
            )}
          </div>
        ) : (
          <Form form={form} onSubmit={handleSubmit} className="space-y-4">
            <FormErrorSummary />

            <FormField name="login" label="Login">
              {(f) => <Input {...f} type="text" readOnly className={readOnlyClass} />}
            </FormField>

            <FormField name="name" label="Nome completo" required>
              {(f) => (
                <Input
                  {...f}
                  type="text"
                  autoComplete="name"
                  readOnly={existsInAd && adFilled.name}
                  disabled={loading}
                  className={readOnlyClass}
                />
              )}
            </FormField>

            <FormField name="email" label="E-mail corporativo" required>
              {(f) => (
                <Input
                  {...f}
                  type="email"
                  autoComplete="email"
                  readOnly={existsInAd && adFilled.email}
                  disabled={loading}
                  className={readOnlyClass}
                />
              )}
            </FormField>

            <FormField name="authType" label="Tipo de login">
              {(f) => <Select {...f} disabled options={AUTH_TYPE_OPTIONS} />}
            </FormField>

            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <FormField name="department" label="Departamento / setor" optional>
                {(f) => (
                  <Select {...f} disabled={loading} placeholder="Selecione...">
                    {DEPARTAMENTOS_LISTA.map(d => <option key={d} value={d}>{d}</option>)}
                  </Select>
                )}
              </FormField>

              <FormField name="position" label="Cargo / função" optional>
                {(f) => (
                  <Select {...f} disabled={loading} placeholder="Selecione...">
                    {CARGOS_LISTA.map(c => <option key={c} value={c}>{c}</option>)}
                  </Select>
                )}
              </FormField>
            </div>

            {authType === 'local' && (
              <>
                <FormField name="password" label="Nova senha" required>
                  {(f) => (
                    <Input {...f} type="password" autoComplete="new-password" disabled={loading} aria-describedby="requisitos-senha-cadastro" />
                  )}
                </FormField>
                <PasswordRequirements id="requisitos-senha-cadastro" value={password} />
              </>
            )}

            <div className="flex flex-col gap-3 pt-2">
              <Button type="submit" fullWidth loading={loading}>
                Solicitar acesso
              </Button>
              <Button variant="link" onClick={backToCheck} className="self-center">
                Voltar e alterar o login de rede
              </Button>
            </div>
          </Form>
        )}
      </main>
    </div>
  );
};
