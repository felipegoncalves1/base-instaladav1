import React, { useCallback, useEffect, useId, useMemo, useRef, useState } from 'react';
import { Link, Navigate, useParams } from 'react-router-dom';
import { FormProvider, useFormContext } from 'react-hook-form';
import { z } from 'zod';
import {
  ChevronDown,
  ChevronRight,
  CircleCheck,
  Circle,
  Eye,
  MailCheck,
  Pencil,
  Plus,
  Search,
  ShieldCheck,
  Trash2,
  X,
} from 'lucide-react';
import api from '../services/api';
import { useAuth, type UserPermission } from '../context/AuthContext';
import { AppDrawer } from '../components/AppDrawer';
import { AppModal } from '../components/AppModal';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { SearchableSelect } from '../components/SearchableSelect';
import { UserAccessDrawer } from '../components/UserAccessDrawer';
import { ABRANGENCIA_TEXTS, type AccessMode } from '../components/abrangenciaTexts';
import { SearchableMultiSelect } from '../components/SearchableMultiSelect';
import { SkeletonTable } from '../components/ui/SkeletonTable';
import {
  Badge,
  Button,
  DataTable,
  DialogCancelButton,
  EmptyState,
  ErrorState,
  Field,
  Form,
  FormAlert,
  FormErrorSummary,
  FormField,
  FormRootError,
  IconButton,
  Input,
  NotFoundState,
  PageHeader,
  Pagination,
  Select,
  Spinner,
  StatusBadge,
  Tabs,
  TabsContent,
  TabsList,
  TabsTrigger,
  Textarea,
  notify,
  useZodForm,
  type DataTableColumn,
  applyApiErrors,
} from '../components/ui';
import { useUnsavedChangesGuard } from '../hooks/useUnsavedChangesGuard';
import { useDebouncedValue } from '../hooks/useDebouncedValue';
import { useDocumentTitle } from '../hooks/useDocumentTitle';
import { authTypeLabel, PERMISSION_ACTION_LABELS } from '../utils/enumLabels';
import { humanizeCode, statusOptions } from '../utils/statusRegistry';
import { formatDateTime, formatDateTimeSeconds } from '../utils/format';
import { sanitizeDisplayData } from '../utils/security';
import { cn } from '../lib/utils';
import { IntegracaoOeTab } from './SettingsIntegracaoOe';

// ─── Abas de Configurações ───────────────────────────────────────────────────

const SETTINGS_TABS = [
  { key: 'users', module: 'usuarios', label: 'Usuários' },
  { key: 'roles', module: 'papeis_permissoes', label: 'Perfis e Permissões' },
  { key: 'auth', module: 'configuracoes_ldap', label: 'Autenticação de rede (AD)' },
  { key: 'smtp', module: 'smtp', label: 'E-mail/SMTP' },
  { key: 'audit', module: 'auditoria', label: 'Auditoria' },
  { key: 'security', module: 'seguranca', label: 'Segurança/Sessão' },
] as const;

const DEPARTAMENTOS_LISTA = ['Operações', 'Comercial', 'TI', 'Backoffice', 'Financeiro', 'Compras', 'RH', 'Administração', 'Auditoria', 'Outro'];
const CARGOS_LISTA = ['Estagiário', 'Assistente', 'Analista', 'Especialista', 'Coordenador', 'Supervisor', 'Gestor', 'Gerente', 'Diretor', 'Administrador', 'Outro'];

const GENERIC_LOAD_ERROR = 'Verifique sua conexão e tente novamente.';

const apiError = (err: any, fallback: string): string =>
  err?.response?.data?.error || err?.response?.data?.message || fallback;

/** Opções de lista fixa, incluindo o valor atual quando ele não está na lista (ex.: vindo do AD). */
const listOptions = (list: string[], current?: string) =>
  [...list, ...(current && !list.includes(current) ? [current] : [])].map(v => ({ value: v, label: v }));

const isValidEmail = (value: string) => z.string().email().safeParse(value).success;

const Panel: React.FC<{ children: React.ReactNode; className?: string; labelledBy?: string }> = ({ children, className, labelledBy }) => (
  <section aria-labelledby={labelledBy} className={cn('rounded-xl border border-slate-200 bg-white p-5 sm:p-6', className)}>
    {children}
  </section>
);

const SectionTitle: React.FC<{ id?: string; children: React.ReactNode; description?: React.ReactNode }> = ({ id, children, description }) => (
  <div className="space-y-1">
    <h2 id={id} className="text-lg font-semibold text-slate-900">{children}</h2>
    {description && <p className="text-sm text-slate-600">{description}</p>}
  </div>
);

/** Caixa de seleção com rótulo e descrição, ligada ao react-hook-form. */
const FormToggle: React.FC<{ name: string; label: string; description?: string }> = ({ name, label, description }) => {
  const { register } = useFormContext();
  const id = useId().replace(/[^a-zA-Z0-9_-]/g, '');
  const inputId = `opcao-${id}`;
  const descriptionId = description ? `${inputId}-ajuda` : undefined;
  return (
    <div className="flex items-start gap-3 rounded-lg border border-slate-200 bg-slate-50 p-4">
      <input
        id={inputId}
        type="checkbox"
        {...register(name)}
        aria-describedby={descriptionId}
        className="mt-0.5 h-5 w-5 shrink-0 cursor-pointer accent-primary"
      />
      <div className="min-w-0">
        <label htmlFor={inputId} className="cursor-pointer text-sm font-medium text-slate-800">{label}</label>
        {description && <p id={descriptionId} className="mt-0.5 text-xs text-slate-600">{description}</p>}
      </div>
    </div>
  );
};

/** Resultado de uma verificação (ex.: teste de conexão), anunciado. */
const InlineResult: React.FC<{ type: 'success' | 'error'; children: React.ReactNode }> = ({ type, children }) =>
  type === 'error' ? (
    <FormAlert>{children}</FormAlert>
  ) : (
    <div role="status" className="flex items-start gap-2 rounded-lg border border-success-border bg-success-bg px-3 py-2.5 text-sm text-success-fg">
      <CircleCheck className="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
      <div className="min-w-0">{children}</div>
    </div>
  );

const LoadingBlock: React.FC<{ label: string }> = ({ label }) => (
  <div role="status" className="flex items-center justify-center gap-2 py-16 text-sm text-slate-600">
    <Spinner className="h-5 w-5" />
    {label}
  </div>
);

// ─── Aba desconhecida (UX-024) ────────────────────────────────────────────────

const UnknownTab: React.FC<{ permissions: UserPermission[] }> = ({ permissions }) => {
  useDocumentTitle('Página não encontrada');
  const firstAllowed = SETTINGS_TABS.find(t => permissions.some(p => p.module_name === t.module && p.can_read));
  return (
    <div className="rounded-xl border border-slate-200 bg-white">
      <NotFoundState
        headingLevel="h1"
        description="Esta seção de Configurações não existe ou mudou de endereço."
        action={firstAllowed ? (
          <Button asChild>
            <Link to={`/settings/${firstAllowed.key}`}>Ir para {firstAllowed.label}</Link>
          </Button>
        ) : (
          <Button asChild>
            <Link to="/">Voltar ao início</Link>
          </Button>
        )}
      />
    </div>
  );
};

// ═══════════════════════════════════════════════════════════════════════════
// USUÁRIOS
// ═══════════════════════════════════════════════════════════════════════════

const USERS_PAGE_SIZE = 10;
const PASSWORD_REGEX = /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[@$!%*?&#])[A-Za-z\d@$!%*?&#]{8,}$/;

const PASSWORD_RULES: { label: string; test: (v: string) => boolean }[] = [
  { label: 'Mínimo de 8 caracteres', test: v => v.length >= 8 },
  { label: 'Pelo menos uma letra maiúscula', test: v => /[A-Z]/.test(v) },
  { label: 'Pelo menos uma letra minúscula', test: v => /[a-z]/.test(v) },
  { label: 'Pelo menos um número', test: v => /[0-9]/.test(v) },
  { label: 'Pelo menos um caractere especial (ex.: !, @, #, $, %)', test: v => /[@$!%*?&#]/.test(v) },
];

const newUserSchema = z.object({
  login: z.string().trim().min(1, 'Login é obrigatório.'),
  name: z.string().trim().min(1, 'Nome é obrigatório.'),
  email: z.string().trim().min(1, 'E-mail é obrigatório.').email('Informe um e-mail válido.'),
  department: z.string(),
  position: z.string(),
  authType: z.enum(['local', 'ad']),
  password: z.string(),
}).superRefine((v, ctx) => {
  if (v.authType !== 'local') return;
  if (!v.password) {
    ctx.addIssue({ code: 'custom', path: ['password'], message: 'A senha é obrigatória para usuário local.' });
  } else if (!PASSWORD_REGEX.test(v.password)) {
    ctx.addIssue({ code: 'custom', path: ['password'], message: 'A senha não atende a todos os requisitos.' });
  }
});

type NewUserValues = z.input<typeof newUserSchema>;

const NEW_USER_DEFAULTS: NewUserValues = {
  login: '', name: '', email: '', department: '', position: '', authType: 'local', password: '',
};

/** Vínculo do usuário novo com uma empresa, com a abrangência (AJ-USR-02): "Todos os Projetos da empresa" ou "Projetos selecionados". */
interface NewUserBu {
  business_unit_id: number;
  role_id: number;
  business_unit_name: string;
  role_name: string;
  access_mode: AccessMode;
  project_ids: number[];
  project_labels: string[];
}

const NewUserDrawer: React.FC<{
  open: boolean;
  onClose: () => void;
  onCreated: () => void;
  businessUnits: any[];
  roles: any[];
}> = ({ open, onClose, onCreated, businessUnits, roles }) => {
  const form = useZodForm(newUserSchema, { defaultValues: NEW_USER_DEFAULTS });
  const [step, setStep] = useState<'check' | 'form'>('check');
  const [adPrefill, setAdPrefill] = useState<Partial<NewUserValues> | null>(null);
  const [adLookupFailed, setAdLookupFailed] = useState(false);
  const [checking, setChecking] = useState(false);
  const [linkedBus, setLinkedBus] = useState<NewUserBu[]>([]);
  const [buSelected, setBuSelected] = useState('');
  const [roleSelected, setRoleSelected] = useState('');
  const [buErrors, setBuErrors] = useState<{ bu?: string; role?: string; mode?: string; projects?: string }>({});
  // AJ-USR-02: a abrangência do vínculo é sempre uma escolha explícita (nada vem marcado).
  const [modeSelected, setModeSelected] = useState<AccessMode | null>(null);
  const [projectsSelected, setProjectsSelected] = useState<string[]>([]);
  const [projectOptions, setProjectOptions] = useState<{ value: string; label: string }[]>([]);
  const [loadingProjects, setLoadingProjects] = useState(false);

  useEffect(() => {
    setProjectsSelected([]);
    if (!buSelected || modeSelected !== 'PROJECT_RESTRICTED') {
      setProjectOptions([]);
      return undefined;
    }
    let active = true;
    setLoadingProjects(true);
    api.get(`/v1/admin/projects-by-bu/${buSelected}`)
      .then(res => {
        if (!active) return;
        setProjectOptions((res?.data?.data || []).map((p: any) => ({ value: String(p.id), label: `${p.codigo_projeto} - ${p.nome_projeto}` })));
      })
      .catch(() => { if (active) setProjectOptions([]); })
      .finally(() => { if (active) setLoadingProjects(false); });
    return () => { active = false; };
  }, [buSelected, modeSelected]);

  useEffect(() => {
    if (!open) return;
    form.reset(NEW_USER_DEFAULTS);
    setStep('check');
    setAdPrefill(null);
    setAdLookupFailed(false);
    setLinkedBus([]);
    setBuSelected('');
    setRoleSelected('');
    setModeSelected(null);
    setProjectsSelected([]);
    setBuErrors({});
   
  }, [open]);

  const authType = form.watch('authType');
  const password = form.watch('password') ?? '';
  const department = form.watch('department');
  const position = form.watch('position');
  const isDirty = form.formState.isDirty || linkedBus.length > 0;
  const submitting = form.formState.isSubmitting;

  const consultAd = async () => {
    const login = (form.getValues('login') || '').trim();
    if (!login) {
      form.setError('login', { message: 'Informe o login de rede para consultar.' }, { shouldFocus: true });
      return;
    }
    form.clearErrors('login');
    setChecking(true);
    setAdLookupFailed(false);
    try {
      const res = await api.post('/auth/check-ad', { login });
      if (res.data?.success && res.data.data.existsInAd) {
        const d = res.data.data || {};
        const prefill: Partial<NewUserValues> = {
          login: d.username || d.login || login,
          name: d.fullName || d.name || '',
          email: d.email || '',
          department: d.department || '',
          position: d.position || d.title || '',
        };
        form.reset({ ...NEW_USER_DEFAULTS, ...prefill, authType: 'ad' }, { keepDefaultValues: true });
        setAdPrefill(prefill);
        setStep('form');
        notify.success('Usuário localizado no Active Directory.');
      } else {
        form.setError('login', { message: 'Usuário não localizado na rede (AD). Verifique o login.' }, { shouldFocus: true });
        setAdLookupFailed(true);
      }
    } catch (err: any) {
      form.setError('login', { message: apiError(err, 'Erro ao consultar login no Active Directory.') }, { shouldFocus: true });
      setAdLookupFailed(true);
    } finally {
      setChecking(false);
    }
  };

  const startLocal = () => {
    const login = form.getValues('login') || '';
    form.reset({ ...NEW_USER_DEFAULTS, login, authType: 'local' }, { keepDefaultValues: true });
    setAdPrefill(null);
    setStep('form');
  };

  const addBu = () => {
    const errors: { bu?: string; role?: string; mode?: string; projects?: string } = {
      bu: buSelected ? undefined : 'Selecione a empresa.',
      role: roleSelected ? undefined : 'Selecione o perfil.',
      mode: modeSelected ? undefined : ABRANGENCIA_TEXTS.obrigatoria,
      projects: modeSelected === 'PROJECT_RESTRICTED' && projectsSelected.length === 0 ? ABRANGENCIA_TEXTS.semProjeto : undefined,
    };
    const buId = parseInt(buSelected, 10);
    if (!errors.bu && linkedBus.some(item => item.business_unit_id === buId)) {
      errors.bu = 'Esta empresa já está vinculada.';
    }
    setBuErrors(errors);
    if (errors.bu || errors.role || errors.mode || errors.projects || !modeSelected) return;
    const roleId = parseInt(roleSelected, 10);
    const bu = businessUnits.find(b => b.id === buId);
    const role = roles.find(r => r.id === roleId);
    if (!bu || !role) return;
    const projectIds = modeSelected === 'PROJECT_RESTRICTED' ? projectsSelected.map(v => parseInt(v, 10)) : [];
    setLinkedBus(prev => [...prev, {
      business_unit_id: buId, role_id: roleId, business_unit_name: bu.name, role_name: role.name, access_mode: modeSelected, project_ids: projectIds,
      project_labels: projectOptions.filter(o => projectsSelected.includes(o.value)).map(o => o.label),
    }]);
    setBuSelected('');
    setRoleSelected('');
    setModeSelected(null);
    setProjectsSelected([]);
  };

  const onSubmit = async (v: z.output<typeof newUserSchema>) => {
    try {
      await api.post('/users', {
        name: v.name.trim(),
        email: v.email.trim(),
        login: v.login.trim(),
        auth_type: v.authType,
        password: v.authType === 'local' ? v.password : null,
        position: v.position || null,
        department: v.department || null,
        businessUnits: linkedBus.map(bu => ({
          business_unit_id: bu.business_unit_id, role_id: bu.role_id, accessMode: bu.access_mode, projectIds: bu.project_ids,
        })),
      });
      notify.success('Usuário cadastrado com sucesso.');
      onCreated();
    } catch (err: any) {
      applyApiErrors(form, err, 'Erro ao criar usuário.');
    }
  };

  const locked = (key: keyof NewUserValues) => authType === 'ad' && !!adPrefill?.[key];

  return (
    <AppDrawer
      open={open}
      onClose={onClose}
      isDirty={isDirty}
      title="Novo usuário"
      description="O usuário é criado já ativo, sem passar pelo fluxo de aprovação."
      size="lg"
      footer={step === 'check' ? (
        <>
          <DialogCancelButton />
          <Button type="submit" form="novo-usuario-consulta" loading={checking} loadingText="Consultando...">
            Consultar na rede (AD)
          </Button>
        </>
      ) : (
        <div className="flex w-full flex-wrap items-center justify-between gap-2">
          <Button variant="ghost" onClick={() => setStep('check')} disabled={submitting}>Voltar</Button>
          <div className="flex flex-wrap items-center gap-2">
            <DialogCancelButton disabled={submitting} />
            <Button type="submit" form="novo-usuario-form" loading={submitting} loadingText="Cadastrando...">
              Cadastrar usuário
            </Button>
          </div>
        </div>
      )}
    >
      <FormProvider {...form}>
        {step === 'check' ? (
          <form
            id="novo-usuario-consulta"
            noValidate
            className="space-y-4"
            onSubmit={e => { e.preventDefault(); void consultAd(); }}
          >
            <FormField
              name="login"
              label="Login de rede"
              required
              description="A consulta usa a conta de serviço LDAP configurada no sistema."
            >
              {f => <Input {...f} autoComplete="off" placeholder="Ex.: felipe.goncalves" />}
            </FormField>

            {adLookupFailed && (
              <div className="space-y-2 rounded-lg border border-slate-200 bg-slate-50 p-4">
                <p className="text-sm text-slate-700">Não tem conta de rede (AD) ou prefere cadastrar com senha local?</p>
                <Button variant="secondary" onClick={startLocal}>Cadastrar usuário local</Button>
              </div>
            )}
          </form>
        ) : (
          <form id="novo-usuario-form" noValidate className="space-y-5" onSubmit={form.handleSubmit(onSubmit)}>
            <FormErrorSummary />
            <FormRootError />

            <dl>
              <dt className="text-sm font-medium text-slate-700">Tipo de login</dt>
              <dd className="mt-1"><Badge tone="neutral">{authTypeLabel(authType)}</Badge></dd>
            </dl>

            <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
              <FormField name="name" label="Nome completo" required>
                {f => <Input {...f} disabled={locked('name')} placeholder="Ex.: Felipe Gonçalves" />}
              </FormField>
              <FormField name="email" label="E-mail" required>
                {f => <Input {...f} type="email" disabled={locked('email')} placeholder="Ex.: felipe@tecnoset.com.br" />}
              </FormField>
              <FormField name="login" label="Login" required>
                {f => <Input {...f} disabled={locked('login')} autoComplete="off" placeholder="Ex.: felipe.goncalves" />}
              </FormField>
              <FormField name="department" label="Departamento / Setor" optional>
                {f => <Select {...f} placeholder="Selecione o departamento" options={listOptions(DEPARTAMENTOS_LISTA, department)} />}
              </FormField>
              <FormField name="position" label="Cargo / Função" optional className="md:col-span-2">
                {f => <Select {...f} placeholder="Selecione o cargo" options={listOptions(CARGOS_LISTA, position)} />}
              </FormField>
            </div>

            {authType === 'local' && (
              <FormField
                name="password"
                label="Senha de acesso"
                required
                description={
                  <span className="block">
                    <span className="mb-1.5 block">É uma senha provisória: no primeiro acesso, o usuário define a própria senha.</span>
                    <span className="mb-1 block font-medium text-slate-700">Requisitos da senha:</span>
                    <span className="grid gap-1">
                      {PASSWORD_RULES.map(rule => {
                        const ok = rule.test(password);
                        return (
                          <span key={rule.label} className={cn('flex items-center gap-1.5', ok ? 'text-success-fg' : 'text-slate-600')}>
                            {ok
                              ? <CircleCheck className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
                              : <Circle className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />}
                            <span>{rule.label}{ok ? <span className="sr-only"> (atendido)</span> : null}</span>
                          </span>
                        );
                      })}
                    </span>
                  </span>
                }
              >
                {f => <Input {...f} type="password" autoComplete="new-password" placeholder="Defina uma senha forte" />}
              </FormField>
            )}

            <section aria-labelledby="novo-usuario-bus" className="space-y-3 border-t border-slate-200 pt-4">
              <div>
                <h3 id="novo-usuario-bus" className="text-base font-semibold text-slate-900">Empresas, perfis e abrangência</h3>
                <p className="text-xs text-slate-600">Opcional. Vincule as empresas que o usuário poderá acessar e a abrangência de Projetos de cada uma.</p>
              </div>
              <div className="grid grid-cols-1 items-start gap-3 rounded-lg border border-slate-200 bg-slate-50 p-3 md:grid-cols-[1fr_1fr_auto]">
                <Field label="Empresa" error={buErrors.bu}>
                  <SearchableSelect
                    portal
                    options={businessUnits.map(b => ({ value: String(b.id), label: b.name }))}
                    value={buSelected}
                    onChange={v => { setBuSelected(v); setBuErrors(e => ({ ...e, bu: undefined })); }}
                    placeholder="Selecione a empresa"
                    clearable={false}
                    noResultsText="Nenhuma empresa encontrada"
                  />
                </Field>
                <Field label="Perfil" error={buErrors.role}>
                  <SearchableSelect
                    portal
                    options={roles.map(r => ({ value: String(r.id), label: r.name }))}
                    value={roleSelected}
                    onChange={v => { setRoleSelected(v); setBuErrors(e => ({ ...e, role: undefined })); }}
                    placeholder="Selecione o perfil"
                    clearable={false}
                    noResultsText="Nenhum perfil encontrado"
                  />
                </Field>
                <Button variant="secondary" className="md:mt-[1.6rem]" leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />} onClick={addBu}>
                  Adicionar empresa
                </Button>
                <fieldset className="md:col-span-3" aria-describedby={buErrors.mode ? 'novo-usuario-abrangencia-erro' : undefined}>
                  <legend className="text-sm font-medium text-slate-700">{ABRANGENCIA_TEXTS.legenda}</legend>
                  <div className="mt-2 flex flex-wrap gap-x-5 gap-y-2">
                    <label className="inline-flex cursor-pointer items-center gap-2 text-sm text-slate-800">
                      <input type="radio" name="novo-usuario-abrangencia" value="GLOBAL_BU" checked={modeSelected === 'GLOBAL_BU'}
                        onChange={() => { setModeSelected('GLOBAL_BU'); setBuErrors(e => ({ ...e, mode: undefined, projects: undefined })); }} className="h-4 w-4 accent-primary" />
                      {ABRANGENCIA_TEXTS.todos}
                    </label>
                    <label className="inline-flex cursor-pointer items-center gap-2 text-sm text-slate-800">
                      <input type="radio" name="novo-usuario-abrangencia" value="PROJECT_RESTRICTED" checked={modeSelected === 'PROJECT_RESTRICTED'}
                        onChange={() => { setModeSelected('PROJECT_RESTRICTED'); setBuErrors(e => ({ ...e, mode: undefined })); }} className="h-4 w-4 accent-primary" />
                      {ABRANGENCIA_TEXTS.selecionados}
                    </label>
                  </div>
                  {buErrors.mode && <p id="novo-usuario-abrangencia-erro" role="alert" className="mt-1 text-xs font-medium text-danger-fg">{buErrors.mode}</p>}
                </fieldset>
                {modeSelected === 'PROJECT_RESTRICTED' && (
                  <Field label="Projetos" error={buErrors.projects} className="md:col-span-3">
                    <SearchableMultiSelect
                      options={projectOptions}
                      values={projectsSelected}
                      onChange={v => { setProjectsSelected(v); setBuErrors(e => ({ ...e, projects: undefined })); }}
                      placeholder={buSelected ? 'Selecione os projetos' : 'Escolha a empresa primeiro'}
                      searchPlaceholder="Pesquisar por código ou nome"
                      loading={loadingProjects}
                      disabled={!buSelected}
                    />
                  </Field>
                )}
              </div>

              {linkedBus.length > 0 ? (
                <ul aria-label="Empresas vinculadas" className="space-y-2">
                  {linkedBus.map(item => (
                    <li key={item.business_unit_id} className="flex items-center justify-between gap-3 rounded-lg border border-slate-200 px-3 py-2 text-sm">
                      <span className="min-w-0">
                        <span className="block truncate font-medium text-slate-900">{item.business_unit_name}</span>
                        <span className="block truncate text-xs text-slate-600">
                          {item.access_mode === 'GLOBAL_BU' ? ABRANGENCIA_TEXTS.todos : `${ABRANGENCIA_TEXTS.selecionados}: ${item.project_labels.join(', ')}`}
                        </span>
                      </span>
                      <span className="flex items-center gap-2">
                        <Badge tone="neutral">{item.role_name}</Badge>
                        <IconButton
                          label={`Remover empresa ${item.business_unit_name}`}
                          icon={<X />}
                          size="sm"
                          onClick={() => setLinkedBus(prev => prev.filter(b => b.business_unit_id !== item.business_unit_id))}
                        />
                      </span>
                    </li>
                  ))}
                </ul>
              ) : (
                <p className="rounded-lg border border-dashed border-slate-300 py-4 text-center text-sm text-slate-600">
                  Nenhuma empresa vinculada ainda.
                </p>
              )}
            </section>
          </form>
        )}
      </FormProvider>
    </AppDrawer>
  );
};

/** Linha do relatório dos vínculos atuais sem abrangência (AJ-USR-02). */
interface VinculoSemAbrangencia {
  user_id: number;
  user_name: string;
  user_login: string;
  user_status: string;
  business_unit_id: number;
  business_unit_code: string;
  business_unit_name: string;
  role_id: number;
  role_name: string;
}

/**
 * Relatório dos vínculos atuais sem abrangência (AJ-USR-02): o vínculo sem nenhuma linha de acesso a Projeto não recebe "Todos os Projetos"
 * automaticamente e não dá acesso a nenhum Projeto — aqui o administrador vê usuário, empresa e papel e abre "Gerenciar conta" para definir.
 * Quem não é administrador global vê só a empresa ativa (CTX-02).
 */
const VinculosSemAbrangenciaModal: React.FC<{ open: boolean; onClose: () => void; onManage: (userId: number) => void }> = ({ open, onClose, onManage }) => {
  const [rows, setRows] = useState<VinculoSemAbrangencia[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await api.get('/v1/admin/relatorios/vinculos-sem-abrangencia');
      setRows(res?.data?.data || []);
    } catch (err: any) {
      setError(apiError(err, 'Não foi possível carregar o relatório dos vínculos sem abrangência.'));
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => { if (open) void load(); }, [open, load]);

  return (
    <AppModal
      open={open}
      onClose={onClose}
      title="Vínculos sem abrangência"
      description='Vínculos atuais sem "Todos os Projetos da empresa" nem Projetos selecionados: o usuário não vê nenhum Projeto da empresa até a abrangência ser definida.'
      size="xl"
    >
      {error ? (
        <ErrorState title="Não foi possível carregar o relatório." description={error} onRetry={load} retrying={loading} />
      ) : loading && rows.length === 0 ? (
        <SkeletonTable rows={4} columns={4} compact />
      ) : rows.length === 0 ? (
        <EmptyState compact title="Nenhum vínculo sem abrangência." />
      ) : (
        <ul aria-label="Vínculos sem abrangência" className="divide-y divide-slate-200 rounded-lg border border-slate-200">
          {rows.map(r => (
            <li key={`${r.user_id}-${r.business_unit_id}`} className="flex flex-wrap items-center justify-between gap-3 px-3 py-2.5 text-sm">
              <span className="min-w-0">
                <span className="block truncate font-medium text-slate-900">{r.user_name} <span className="font-normal text-slate-600">({r.user_login})</span></span>
                <span className="block truncate text-xs text-slate-600">{r.business_unit_code} - {r.business_unit_name} · Perfil: {r.role_name}</span>
              </span>
              <Button size="sm" variant="secondary" onClick={() => onManage(r.user_id)}>Gerenciar conta</Button>
            </li>
          ))}
        </ul>
      )}
    </AppModal>
  );
};

const UsersTab: React.FC<{ currentUserId: number | null; canManageGlobalAdmin: boolean }> = ({ currentUserId, canManageGlobalAdmin }) => {
  const [users, setUsers] = useState<any[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const [query, setQuery] = useState('');
  const debouncedQuery = useDebouncedValue(query);
  const [statusFilter, setStatusFilter] = useState('');
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const requestRef = useRef(0);

  const [editingUserId, setEditingUserId] = useState<number | null>(null);
  const [newUserOpen, setNewUserOpen] = useState(false);
  const [reportOpen, setReportOpen] = useState(false);
  const [buList, setBuList] = useState<any[]>([]);
  const [rolesList, setRolesList] = useState<any[]>([]);

  const loadUsers = useCallback(async () => {
    const requestId = ++requestRef.current;
    setLoading(true);
    setError(null);
    try {
      const res = await api.get('/users', {
        params: {
          status: statusFilter || undefined,
          query: debouncedQuery.trim() || undefined,
          page,
          limit: USERS_PAGE_SIZE,
        },
      });
      if (requestId !== requestRef.current) return;
      if (res.data?.success) {
        setUsers(res.data.data.data || []);
        setTotal(res.data.data.total || 0);
      }
    } catch (err: any) {
      if (requestId !== requestRef.current) return;
      setError(apiError(err, GENERIC_LOAD_ERROR));
    } finally {
      if (requestId === requestRef.current) setLoading(false);
    }
  }, [statusFilter, debouncedQuery, page]);

  useEffect(() => { loadUsers(); }, [loadUsers]);

  // Listas auxiliares do cadastro de novo usuário
  useEffect(() => {
    api.get('/business-units').then(res => setBuList(res?.data?.data || [])).catch(() => setBuList([]));
    api.get('/roles').then(res => setRolesList(res?.data?.data || [])).catch(() => setRolesList([]));
  }, []);

  const hasFilters = !!query.trim() || !!statusFilter;
  const clearFilters = () => {
    setQuery('');
    setStatusFilter('');
    setPage(1);
  };

  const columns: DataTableColumn<any>[] = [
    {
      id: 'nome',
      header: 'Nome / E-mail',
      cell: u => (
        <div className="min-w-0">
          <div className="flex flex-wrap items-center gap-1.5">
            <span className="font-medium text-slate-900">{u.name}</span>
            {currentUserId !== null && u.id === currentUserId && <Badge tone="info">Você</Badge>}
          </div>
          <div className="mt-0.5 text-xs text-slate-600">{u.email}</div>
        </div>
      ),
    },
    {
      id: 'login',
      header: 'Login / Tipo de login',
      cell: u => (
        <div>
          <div className="text-slate-800">{u.login}</div>
          <div className="mt-0.5 text-xs text-slate-600">{authTypeLabel(u.auth_type)}</div>
        </div>
      ),
    },
    { id: 'status', header: 'Status', cell: u => <StatusBadge domain="usuario" status={u.status} /> },
    {
      id: 'acoes',
      header: 'Ações',
      actions: true,
      cell: u => (
        <Button
          variant="ghost"
          size="sm"
          leftIcon={<Pencil className="h-4 w-4" aria-hidden="true" />}
          aria-label={`Gerenciar conta de ${u.name}`}
          onClick={() => setEditingUserId(u.id)}
        >
          Gerenciar
        </Button>
      ),
    },
  ];

  return (
    <div className="space-y-6">
      <PageHeader
        title="Usuários"
        description="Contas de acesso, status e perfis por empresa."
        actions={
          <>
            <Button variant="secondary" onClick={() => setReportOpen(true)}>Vínculos sem abrangência</Button>
            <Button leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />} onClick={() => setNewUserOpen(true)}>
              Novo usuário
            </Button>
          </>
        }
      />

      <Panel className="space-y-4">
        <div className="flex flex-col gap-3 sm:flex-row sm:items-end">
          <Field label="Buscar usuários" hideLabel className="flex-1 sm:max-w-md">
            <div className="relative">
              <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-500" aria-hidden="true" />
              <Input
                type="search"
                value={query}
                onChange={e => { setQuery(e.target.value); setPage(1); }}
                placeholder="Buscar por nome, login ou e-mail"
                className="pl-9"
              />
            </div>
          </Field>
          <Field label="Filtrar por status" hideLabel className="sm:w-52">
            <Select
              value={statusFilter}
              onChange={e => { setStatusFilter(e.target.value); setPage(1); }}
              placeholder="Todos os status"
              options={statusOptions('usuario', ['PENDENTE', 'ATIVO', 'BLOQUEADO', 'INATIVO'])}
            />
          </Field>
        </div>

        {error ? (
          <ErrorState title="Não foi possível carregar os usuários." description={error} onRetry={loadUsers} retrying={loading} />
        ) : (
          <DataTable
            caption="Lista de usuários"
            data={users}
            columns={columns}
            getRowId={u => String(u.id)}
            loading={loading && users.length === 0}
            busy={loading && users.length > 0}
            emptyState={
              <EmptyState
                compact
                title={hasFilters ? 'Nenhum usuário encontrado para os filtros aplicados.' : 'Nenhum usuário cadastrado.'}
                action={hasFilters && <Button variant="secondary" onClick={clearFilters}>Limpar filtros</Button>}
              />
            }
          />
        )}

        {!error && (
          <Pagination
            page={page}
            totalPages={Math.max(1, Math.ceil(total / USERS_PAGE_SIZE))}
            total={total}
            pageSize={USERS_PAGE_SIZE}
            onPageChange={setPage}
            itemLabel={{ singular: 'usuário', plural: 'usuários' }}
            aria-label="Paginação de usuários"
          />
        )}
      </Panel>

      <UserAccessDrawer
        userId={editingUserId}
        currentUserId={currentUserId}
        canManageGlobalAdmin={canManageGlobalAdmin}
        onClose={() => setEditingUserId(null)}
        onSaved={loadUsers}
      />

      <VinculosSemAbrangenciaModal
        open={reportOpen}
        onClose={() => setReportOpen(false)}
        onManage={userId => { setReportOpen(false); setEditingUserId(userId); }}
      />

      <NewUserDrawer
        open={newUserOpen}
        onClose={() => setNewUserOpen(false)}
        onCreated={() => { setNewUserOpen(false); loadUsers(); }}
        businessUnits={buList}
        roles={rolesList}
      />
    </div>
  );
};

// ═══════════════════════════════════════════════════════════════════════════
// PERFIS E PERMISSÕES
// ═══════════════════════════════════════════════════════════════════════════

type CrudAction = 'create' | 'read' | 'update' | 'delete';
type PermissionMatrix = Record<number, Record<CrudAction, boolean>>;

const CRUD_ACTIONS: CrudAction[] = ['create', 'read', 'update', 'delete'];
const CRUD_LABEL: Record<CrudAction, string> = {
  create: PERMISSION_ACTION_LABELS.can_create,
  read: PERMISSION_ACTION_LABELS.can_read,
  update: PERMISSION_ACTION_LABELS.can_update,
  delete: PERMISSION_ACTION_LABELS.can_delete,
};

const isAdminRole = (role: any) => role?.name === 'Administrador';

const roleSchema = z.object({
  name: z.string().trim().min(1, 'Nome do perfil é obrigatório.'),
  description: z.string(),
});

const NewRoleModal: React.FC<{ open: boolean; onClose: () => void; onCreated: () => void }> = ({ open, onClose, onCreated }) => {
  const form = useZodForm(roleSchema, { defaultValues: { name: '', description: '' } });

  useEffect(() => {
    if (open) form.reset({ name: '', description: '' });
   
  }, [open]);

  const onSubmit = async (v: z.output<typeof roleSchema>) => {
    try {
      await api.post('/roles', { name: v.name.trim(), description: v.description });
      notify.success('Perfil criado com sucesso.');
      onCreated();
    } catch (err: any) {
      applyApiErrors(form, err, 'Erro ao criar perfil.');
    }
  };

  return (
    <AppModal
      open={open}
      onClose={onClose}
      isDirty={form.formState.isDirty}
      title="Novo perfil"
      description="Depois de criar, defina as permissões do perfil na matriz."
      footer={
        <>
          <DialogCancelButton disabled={form.formState.isSubmitting} />
          <Button type="submit" form="novo-perfil-form" loading={form.formState.isSubmitting} loadingText="Criando...">
            Criar perfil
          </Button>
        </>
      }
    >
      <Form form={form} onSubmit={onSubmit} id="novo-perfil-form" className="space-y-4">
        <FormErrorSummary />
        <FormRootError />
        <FormField name="name" label="Nome do perfil" required>
          {f => <Input {...f} placeholder="Ex.: Supervisor geral" />}
        </FormField>
        <FormField name="description" label="Descrição" optional>
          {f => <Textarea {...f} rows={3} placeholder="Resumo das atribuições do perfil" />}
        </FormField>
      </Form>
    </AppModal>
  );
};

const RolesTab: React.FC = () => {
  const [roles, setRoles] = useState<any[]>([]);
  const [rolesLoading, setRolesLoading] = useState(true);
  const [rolesError, setRolesError] = useState<string | null>(null);
  const [activeRole, setActiveRole] = useState<any>(null);

  const [systemPerms, setSystemPerms] = useState<any[]>([]);
  const [matrix, setMatrix] = useState<PermissionMatrix>({});
  const [baseMatrix, setBaseMatrix] = useState<PermissionMatrix>({});
  const [expanded, setExpanded] = useState<Record<string, boolean>>({});
  const [matrixLoading, setMatrixLoading] = useState(false);
  const [matrixError, setMatrixError] = useState<string | null>(null);
  const [savingMatrix, setSavingMatrix] = useState(false);

  const [roleTab, setRoleTab] = useState<'permissions' | 'users'>('permissions');
  const [roleUsers, setRoleUsers] = useState<any[]>([]);
  const [roleUsersLoading, setRoleUsersLoading] = useState(false);
  const [roleUsersError, setRoleUsersError] = useState<string | null>(null);

  const [newRoleOpen, setNewRoleOpen] = useState(false);
  const [deleteOpen, setDeleteOpen] = useState(false);
  const selectRequestRef = useRef(0);

  const matrixDirty = useMemo(() => JSON.stringify(matrix) !== JSON.stringify(baseMatrix), [matrix, baseMatrix]);
  const guard = useUnsavedChangesGuard(matrixDirty);

  const selectRole = useCallback(async (role: any) => {
    const requestId = ++selectRequestRef.current;
    setActiveRole(role);
    setRoleTab('permissions');
    setRoleUsers([]);
    setMatrixLoading(true);
    setMatrixError(null);
    setRoleUsersError(null);
    setRoleUsersLoading(true);

    try {
      const pRes = await api.get('/permissions', { params: { role_id: role.id } });
      if (requestId !== selectRequestRef.current) return;
      const permissions = pRes.data.data || [];
      const initial: PermissionMatrix = {};
      const groups: Record<string, boolean> = {};
      for (const p of permissions) {
        initial[p.id] = { create: !!p.can_create, read: !!p.can_read, update: !!p.can_update, delete: !!p.can_delete };
        groups[p.parent_key || 'outros'] = false;
      }
      setSystemPerms(permissions);
      setMatrix(initial);
      setBaseMatrix(initial);
      setExpanded(groups);
    } catch (err: any) {
      if (requestId === selectRequestRef.current) setMatrixError(apiError(err, GENERIC_LOAD_ERROR));
    } finally {
      if (requestId === selectRequestRef.current) setMatrixLoading(false);
    }

    try {
      const uRes = await api.get(`/roles/${role.id}/users`);
      if (requestId === selectRequestRef.current) setRoleUsers(uRes.data.data || []);
    } catch (err: any) {
      if (requestId === selectRequestRef.current) setRoleUsersError(apiError(err, GENERIC_LOAD_ERROR));
    } finally {
      if (requestId === selectRequestRef.current) setRoleUsersLoading(false);
    }
  }, []);

  const loadRoles = useCallback(async (options: { preferId?: number | null; select?: boolean } = {}) => {
    const { preferId = null, select = true } = options;
    setRolesLoading(true);
    setRolesError(null);
    try {
      const res = await api.get('/roles');
      const list: any[] = res.data?.data || [];
      setRoles(list);
      if (select) {
        const next = (preferId !== null ? list.find(r => r.id === preferId) : null) || list[0] || null;
        if (next) selectRole(next);
        else setActiveRole(null);
      }
    } catch (err: any) {
      setRolesError(apiError(err, GENERIC_LOAD_ERROR));
    } finally {
      setRolesLoading(false);
    }
  }, [selectRole]);

  useEffect(() => { loadRoles(); }, [loadRoles]);

  const groupedPermissions = useMemo(() => systemPerms.reduce((acc: any[], permission) => {
    const key = permission.parent_key || 'outros';
    let group = acc.find(item => item.key === key);
    if (!group) {
      group = { key, label: permission.parent_label || 'Outros', children: [] };
      acc.push(group);
    }
    group.children.push(permission);
    return acc;
  }, []), [systemPerms]);

  const getGroupActionState = (children: any[], action: CrudAction): 'all' | 'partial' | 'none' => {
    const checkedCount = children.filter(child => matrix[child.id]?.[action]).length;
    if (checkedCount === 0) return 'none';
    if (checkedCount === children.length) return 'all';
    return 'partial';
  };

  const handleMatrixChange = (permId: number, action: CrudAction, checked: boolean) => {
    setMatrix(prev => ({ ...prev, [permId]: { ...prev[permId], [action]: checked } }));
  };

  const togglePermissionGroup = (children: any[], action: CrudAction, checked: boolean) => {
    setMatrix(prev => {
      const next = { ...prev };
      for (const child of children) {
        next[child.id] = {
          create: next[child.id]?.create || false,
          read: next[child.id]?.read || false,
          update: next[child.id]?.update || false,
          delete: next[child.id]?.delete || false,
          [action]: checked,
        };
      }
      return next;
    });
  };

  const saveRolePermissions = async () => {
    if (!activeRole || savingMatrix) return;
    setSavingMatrix(true);
    try {
      const payload = Object.keys(matrix).map(pId => {
        const id = parseInt(pId, 10);
        return {
          permission_id: id,
          can_create: matrix[id].create,
          can_read: matrix[id].read,
          can_update: matrix[id].update,
          can_delete: matrix[id].delete,
        };
      });
      await api.put(`/roles/${activeRole.id}/permissions`, payload);
      setBaseMatrix(matrix);
      notify.success('Permissões do perfil salvas com sucesso.');
    } catch (err: any) {
      notify.error(apiError(err, 'Erro ao salvar permissões.'));
    } finally {
      setSavingMatrix(false);
    }
  };

  const handleDeleteRole = async () => {
    if (!activeRole) return;
    try {
      await api.delete(`/roles/${activeRole.id}`);
      notify.success('Perfil excluído com sucesso.');
      setDeleteOpen(false);
      setActiveRole(null);
      setMatrix({});
      setBaseMatrix({});
      loadRoles();
    } catch (err: any) {
      setDeleteOpen(false);
      notify.error(apiError(err, 'Erro ao excluir perfil.'));
    }
  };

  const readOnlyMatrix = isAdminRole(activeRole);

  const roleUsersColumns: DataTableColumn<any>[] = [
    { id: 'nome', header: 'Nome', accessor: ru => ru.user_name, sortable: true, cell: ru => <span className="font-medium text-slate-900">{ru.user_name}</span> },
    {
      id: 'login',
      header: 'Login / E-mail',
      cell: ru => (
        <div>
          <div className="text-slate-800">{ru.user_login}</div>
          <div className="mt-0.5 text-xs text-slate-600">{ru.user_email}</div>
        </div>
      ),
    },
    {
      id: 'bu',
      header: 'Empresas',
      accessor: ru => ru.bu_name,
      sortable: true,
      cell: ru => (
        <span className="inline-flex items-center gap-2">
          <Badge tone="neutral">{ru.bu_code}</Badge>
          <span>{ru.bu_name}</span>
        </span>
      ),
    },
  ];

  return (
    <div className="space-y-6">
      <PageHeader
        title="Perfis e Permissões"
        description="Defina o que cada perfil pode criar, ler, editar e excluir em cada módulo."
        actions={
          <Button variant="secondary" leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />} onClick={() => setNewRoleOpen(true)}>
            Novo perfil
          </Button>
        }
      />

      {rolesError ? (
        <Panel>
          <ErrorState title="Não foi possível carregar os perfis." description={rolesError} onRetry={() => loadRoles({ preferId: activeRole?.id ?? null })} retrying={rolesLoading} />
        </Panel>
      ) : rolesLoading && roles.length === 0 ? (
        <Panel><SkeletonTable rows={5} columns={3} compact /></Panel>
      ) : roles.length === 0 ? (
        <Panel><EmptyState title="Nenhum perfil cadastrado." action={<Button onClick={() => setNewRoleOpen(true)}>Novo perfil</Button>} /></Panel>
      ) : (
        <div className="grid grid-cols-1 gap-6 md:grid-cols-[14rem_minmax(0,1fr)]">
          <nav aria-label="Perfis" className="self-start rounded-xl border border-slate-200 bg-white p-2">
            <ul className="space-y-1">
              {roles.map(r => {
                const active = activeRole?.id === r.id;
                return (
                  <li key={r.id}>
                    <button
                      type="button"
                      aria-current={active ? 'true' : undefined}
                      onClick={() => { if (!active) guard.confirmDiscard(() => selectRole(r)); }}
                      className={cn(
                        'w-full rounded-lg px-3 py-2 text-left text-sm transition-colors',
                        active ? 'bg-brand-50 font-semibold text-brand-700' : 'font-medium text-slate-700 hover:bg-slate-100',
                      )}
                    >
                      {r.name}
                    </button>
                  </li>
                );
              })}
            </ul>
          </nav>

          {activeRole && (
            <Panel labelledBy="perfil-ativo-titulo" className="min-w-0 space-y-5">
              <div className="flex flex-col items-start justify-between gap-3 sm:flex-row">
                <SectionTitle id="perfil-ativo-titulo" description={activeRole.description || 'Permissões por módulo deste perfil.'}>
                  {activeRole.name}
                </SectionTitle>
                {!isAdminRole(activeRole) && activeRole.id !== 1 && (
                  <Button variant="secondary" size="sm" leftIcon={<Trash2 className="h-4 w-4" aria-hidden="true" />} onClick={() => setDeleteOpen(true)}>
                    Excluir perfil
                  </Button>
                )}
              </div>

              <Tabs value={roleTab} onValueChange={v => setRoleTab(v as 'permissions' | 'users')}>
                <TabsList aria-label={`Seções do perfil ${activeRole.name}`}>
                  <TabsTrigger value="permissions">Matriz de permissões</TabsTrigger>
                  <TabsTrigger value="users" count={roleUsersLoading ? undefined : roleUsers.length}>Usuários associados</TabsTrigger>
                </TabsList>

                <TabsContent value="permissions" className="space-y-4">
                  {matrixLoading ? (
                    <SkeletonTable rows={6} columns={5} compact />
                  ) : matrixError ? (
                    <ErrorState compact title="Não foi possível carregar as permissões do perfil." description={matrixError} onRetry={() => selectRole(activeRole)} />
                  ) : (
                    <>
                      {/* Cabeçalho e corpo no mesmo rolamento (UX-029) */}
                      <div className="max-h-[70vh] overflow-auto rounded-lg border border-slate-200" data-testid="matriz-permissoes">
                        <table className="w-full min-w-[32rem] border-collapse text-sm">
                          <caption className="sr-only">Matriz de permissões do perfil {activeRole.name}</caption>
                          <thead className="sticky top-0 z-sticky bg-slate-50">
                            <tr>
                              <th scope="col" className="border-b border-slate-200 px-4 py-2.5 text-left text-xs font-semibold text-slate-700">Módulo / Função</th>
                              {CRUD_ACTIONS.map(action => (
                                <th key={action} scope="col" className="w-20 border-b border-slate-200 px-2 py-2.5 text-center text-xs font-semibold text-slate-700">
                                  {CRUD_LABEL[action]}
                                </th>
                              ))}
                            </tr>
                          </thead>
                          {groupedPermissions.map(group => {
                            const isExpanded = expanded[group.key] === true;
                            const isCustomized = CRUD_ACTIONS.some(action => getGroupActionState(group.children, action) === 'partial');
                            return (
                              <tbody key={group.key} className="border-b border-slate-200 last:border-b-0">
                                <tr className="bg-white">
                                  <th scope="row" className="px-4 py-2.5 text-left font-normal">
                                    <button
                                      type="button"
                                      aria-expanded={isExpanded}
                                      onClick={() => setExpanded(prev => ({ ...prev, [group.key]: !isExpanded }))}
                                      className="inline-flex items-center gap-2 rounded text-left font-semibold text-slate-800 hover:text-slate-900"
                                    >
                                      {isExpanded ? <ChevronDown className="h-4 w-4" aria-hidden="true" /> : <ChevronRight className="h-4 w-4" aria-hidden="true" />}
                                      <span>{group.label}</span>
                                      {isCustomized && <Badge tone="neutral">Personalizado</Badge>}
                                    </button>
                                  </th>
                                  {CRUD_ACTIONS.map(action => {
                                    const state = getGroupActionState(group.children, action);
                                    return (
                                      <td key={action} className="px-2 py-2.5 text-center">
                                        <input
                                          type="checkbox"
                                          aria-label={`${CRUD_LABEL[action]} — ${group.label} (todos)`}
                                          disabled={readOnlyMatrix}
                                          checked={state === 'all'}
                                          ref={input => { if (input) input.indeterminate = state === 'partial'; }}
                                          onChange={e => togglePermissionGroup(group.children, action, e.target.checked)}
                                          className="h-4 w-4 cursor-pointer accent-primary disabled:cursor-not-allowed"
                                        />
                                      </td>
                                    );
                                  })}
                                </tr>
                                {isExpanded && group.children.map((p: any) => {
                                  const label = p.display_name || p.module_name;
                                  return (
                                    <tr key={p.id} className="bg-white hover:bg-slate-50">
                                      <th scope="row" className="py-2 pl-11 pr-4 text-left font-normal">
                                        <div className="font-medium text-slate-800">{label}</div>
                                        <div className="mt-0.5 text-xs text-slate-600">{p.module_name}</div>
                                      </th>
                                      {CRUD_ACTIONS.map(action => (
                                        <td key={action} className="px-2 py-2 text-center">
                                          <input
                                            type="checkbox"
                                            aria-label={`${CRUD_LABEL[action]} — ${label}`}
                                            disabled={readOnlyMatrix}
                                            checked={matrix[p.id]?.[action] || false}
                                            onChange={e => handleMatrixChange(p.id, action, e.target.checked)}
                                            className="h-4 w-4 cursor-pointer accent-primary disabled:cursor-not-allowed"
                                          />
                                        </td>
                                      ))}
                                    </tr>
                                  );
                                })}
                              </tbody>
                            );
                          })}
                        </table>
                      </div>

                      {readOnlyMatrix ? (
                        <FormAlert tone="info">
                          O perfil padrão <strong>Administrador</strong> tem acesso total e suas permissões não podem ser editadas.
                        </FormAlert>
                      ) : (
                        <div className="flex flex-wrap items-center justify-end gap-2">
                          {matrixDirty && <Badge tone="warning">Alterações não salvas</Badge>}
                          <Button variant="ghost" disabled={!matrixDirty || savingMatrix} onClick={() => setMatrix(baseMatrix)}>
                            Desfazer alterações
                          </Button>
                          <Button onClick={saveRolePermissions} disabled={!matrixDirty} loading={savingMatrix} loadingText="Salvando...">
                            Salvar permissões
                          </Button>
                        </div>
                      )}
                    </>
                  )}
                </TabsContent>

                <TabsContent value="users">
                  {roleUsersError ? (
                    <ErrorState compact title="Não foi possível carregar os usuários do perfil." description={roleUsersError} onRetry={() => selectRole(activeRole)} />
                  ) : (
                    <DataTable
                      caption={`Usuários associados ao perfil ${activeRole.name}`}
                      data={roleUsers}
                      columns={roleUsersColumns}
                      getRowId={ru => `${ru.user_id}-${ru.bu_id}`}
                      loading={roleUsersLoading}
                      emptyState={<EmptyState compact title="Nenhum usuário associado a este perfil." />}
                    />
                  )}
                </TabsContent>
              </Tabs>
            </Panel>
          )}
        </div>
      )}

      <NewRoleModal
        open={newRoleOpen}
        onClose={() => setNewRoleOpen(false)}
        onCreated={() => { setNewRoleOpen(false); loadRoles({ select: false }); }}
      />

      <ConfirmDialog
        open={deleteOpen}
        variant="destructive"
        title="Excluir perfil"
        confirmLabel="Excluir perfil"
        message={`O perfil "${activeRole?.name ?? ''}" será excluído.`}
        consequence="supportOnly"
        onConfirm={handleDeleteRole}
        onCancel={() => setDeleteOpen(false)}
      />

      {guard.dialog}
    </div>
  );
};

// ═══════════════════════════════════════════════════════════════════════════
// E-MAIL / SMTP
// ═══════════════════════════════════════════════════════════════════════════

const smtpSchema = z.object({
  smtp_host: z.string().trim().min(1, 'Servidor SMTP é obrigatório.'),
  smtp_port: z.string().trim().min(1, 'Porta é obrigatória.')
    .refine(v => /^\d+$/.test(v) && Number(v) >= 1 && Number(v) <= 65535, 'Informe uma porta entre 1 e 65535.'),
  smtp_user: z.string().trim().min(1, 'Usuário SMTP é obrigatório.'),
  smtp_password: z.string(),
  smtp_from_email: z.string().trim().min(1, 'E-mail do remetente é obrigatório.').email('Informe um e-mail válido.'),
  smtp_from_name: z.string(),
});

type SmtpValues = z.input<typeof smtpSchema>;

const SMTP_DEFAULTS: SmtpValues = {
  smtp_host: '', smtp_port: '', smtp_user: '', smtp_password: '', smtp_from_email: '', smtp_from_name: '',
};

const SmtpTab: React.FC = () => {
  const form = useZodForm(smtpSchema, { defaultValues: SMTP_DEFAULTS });
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [testTarget, setTestTarget] = useState('');
  const [testError, setTestError] = useState('');
  const [testing, setTesting] = useState(false);

  const load = useCallback(async () => {
    setLoading(true);
    setLoadError(null);
    try {
      const res = await api.get('/settings/smtp');
      if (res.data?.success) {
        const d = res.data.data || {};
        form.reset({
          smtp_host: d.smtp_host || '',
          smtp_port: d.smtp_port !== undefined && d.smtp_port !== null ? String(d.smtp_port) : '',
          smtp_user: d.smtp_user || '',
          smtp_password: d.smtp_password || '',
          smtp_from_email: d.smtp_from_email || '',
          smtp_from_name: d.smtp_from_name || '',
        });
      }
    } catch (err: any) {
      setLoadError(apiError(err, GENERIC_LOAD_ERROR));
    } finally {
      setLoading(false);
    }
   
  }, []);

  useEffect(() => { load(); }, [load]);

  const onSubmit = async (v: z.output<typeof smtpSchema>) => {
    try {
      await api.put('/settings/smtp', {
        smtp_host: v.smtp_host.trim(),
        smtp_port: parseInt(v.smtp_port, 10),
        smtp_user: v.smtp_user.trim(),
        smtp_password: v.smtp_password,
        smtp_from_email: v.smtp_from_email.trim(),
        smtp_from_name: v.smtp_from_name,
      });
      form.reset(form.getValues());
      notify.success('Configurações de SMTP atualizadas com sucesso.');
    } catch (err: any) {
      notify.error(apiError(err, 'Erro ao salvar SMTP.'));
    }
  };

  const testSmtp = async () => {
    const target = testTarget.trim();
    if (!target) {
      setTestError('Informe o e-mail de destino do teste.');
      document.getElementById('smtp-teste-destino')?.focus();
      return;
    }
    if (!isValidEmail(target)) {
      setTestError('Informe um e-mail válido.');
      document.getElementById('smtp-teste-destino')?.focus();
      return;
    }
    setTestError('');
    setTesting(true);
    const v = form.getValues();
    try {
      await api.post('/settings/smtp/test', {
        smtp_host: v.smtp_host,
        smtp_port: parseInt(v.smtp_port, 10),
        smtp_user: v.smtp_user,
        smtp_password: v.smtp_password,
        smtp_from_email: v.smtp_from_email,
        target_email: target,
      });
      notify.success(`E-mail de teste enviado para ${target}.`);
    } catch (err: any) {
      notify.error(apiError(err, 'Erro ao testar envio SMTP.'));
    } finally {
      setTesting(false);
    }
  };

  const submitting = form.formState.isSubmitting;

  return (
    <div className="space-y-6">
      <PageHeader title="E-mail/SMTP" description="Servidor de e-mail usado pelo sistema para enviar notificações." />

      {loadError ? (
        <Panel><ErrorState title="Não foi possível carregar as configurações de e-mail." description={loadError} onRetry={load} retrying={loading} /></Panel>
      ) : loading ? (
        <Panel><LoadingBlock label="Carregando configurações de e-mail..." /></Panel>
      ) : (
        <>
          <Panel labelledBy="smtp-servidor">
            <Form form={form} onSubmit={onSubmit} className="space-y-5">
              <SectionTitle id="smtp-servidor">Servidor de envio</SectionTitle>
              <FormErrorSummary />
              <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
                <FormField name="smtp_host" label="Servidor SMTP" required>
                  {f => <Input {...f} placeholder="Ex.: smtp.mailtrap.io" />}
                </FormField>
                <FormField name="smtp_port" label="Porta" required>
                  {f => <Input {...f} inputMode="numeric" placeholder="Ex.: 587 ou 2525" />}
                </FormField>
                <FormField name="smtp_user" label="Usuário SMTP" required>
                  {f => <Input {...f} autoComplete="off" placeholder="Ex.: user_th123" />}
                </FormField>
                <FormField name="smtp_password" label="Senha SMTP" description="A senha salva não é exibida. Mantenha o campo como está para conservá-la.">
                  {f => <Input {...f} type="password" autoComplete="new-password" />}
                </FormField>
                <FormField name="smtp_from_email" label="E-mail do remetente" required>
                  {f => <Input {...f} type="email" placeholder="Ex.: no-reply@tecnoset.com.br" />}
                </FormField>
                <FormField name="smtp_from_name" label="Nome do remetente" optional>
                  {f => <Input {...f} placeholder="Ex.: Techub Base Instalada" />}
                </FormField>
              </div>
              <div className="flex justify-end">
                <Button type="submit" loading={submitting} loadingText="Salvando...">Salvar configurações</Button>
              </div>
            </Form>
          </Panel>

          <Panel labelledBy="smtp-teste" className="space-y-4">
            <SectionTitle id="smtp-teste" description="Confira a conexão enviando um e-mail de teste para um destinatário real. O teste usa os valores preenchidos acima.">
              Enviar e-mail de teste
            </SectionTitle>
            <div className="flex flex-col gap-3 sm:flex-row sm:items-start">
              <Field id="smtp-teste-destino" label="E-mail de destino" required error={testError} className="flex-1">
                <Input
                  type="email"
                  value={testTarget}
                  onChange={e => { setTestTarget(e.target.value); if (testError) setTestError(''); }}
                  placeholder="Ex.: felipe@tecnoset.com.br"
                />
              </Field>
              <Button
                variant="secondary"
                className="sm:mt-[1.6rem]"
                leftIcon={<MailCheck className="h-4 w-4" aria-hidden="true" />}
                onClick={testSmtp}
                loading={testing}
                loadingText="Enviando..."
              >
                Enviar e-mail de teste
              </Button>
            </div>
          </Panel>
        </>
      )}
    </div>
  );
};

// ═══════════════════════════════════════════════════════════════════════════
// AUDITORIA
// ═══════════════════════════════════════════════════════════════════════════

const AUDIT_PAGE_SIZE = 15;

const formatIp = (ip: string | null | undefined): string => {
  if (!ip) return '127.0.0.1';
  let clean = ip.trim();
  if (clean.startsWith('::ffff:')) clean = clean.substring(7);
  const lower = clean.toLowerCase();
  if (lower === '::1' || lower === '1' || lower === 'localhost' || lower === 'na' || lower === '') return '127.0.0.1';
  return clean;
};

const isAuditFailure = (result: unknown) => ['ERROR', 'FAILURE'].includes(String(result ?? '').toUpperCase());

const formatAuditValue = (v: any): React.ReactNode => {
  if (v === null || v === undefined) return <span className="italic text-slate-600">vazio</span>;
  if (typeof v === 'object') {
    return (
      <pre className="max-w-[16rem] overflow-auto whitespace-pre rounded bg-slate-50 p-1.5 font-mono text-xs text-slate-800">
        {JSON.stringify(sanitizeDisplayData(v), null, 2)}
      </pre>
    );
  }
  if (v === true) return 'Sim';
  if (v === false) return 'Não';
  return String(sanitizeDisplayData(v));
};

const AuditDetailModal: React.FC<{ log: any | null; onClose: () => void }> = ({ log, onClose }) => {
  const oldValues = log?.old_values || {};
  const newValues = log?.new_values || {};
  const keys = log
    ? Array.from(new Set([...Object.keys(oldValues), ...Object.keys(newValues)])).filter(k => k !== 'error' && k !== 'reason')
    : [];
  const hasData = Object.keys(oldValues).length > 0 || Object.keys(newValues).length > 0;

  const info: [string, React.ReactNode][] = log ? [
    ['Código da ação', <span className="font-mono text-xs">{log.action}</span>],
    ['Resultado', (
      <span className="inline-flex flex-wrap items-center gap-2">
        <StatusBadge domain="auditoria" status={log.result} />
        <span className="font-mono text-xs text-slate-600">{log.result}</span>
      </span>
    )],
    ['Tabela / Entidade', log.entity],
    ['ID do registro', log.record_id || '—'],
    ['Executante', log.actor_name || 'Sistema'],
    ['Endereço IP', formatIp(log.ip_address)],
    ['Data e hora', formatDateTimeSeconds(log.created_at)],
  ] : [];

  return (
    <AppModal
      open={!!log}
      onClose={onClose}
      size="2xl"
      title="Detalhes do registro de auditoria"
      description={log ? humanizeCode(log.action) : undefined}
      footer={<DialogCancelButton>Fechar</DialogCancelButton>}
    >
      {log && (
        <div className="space-y-6">
          <dl className="grid grid-cols-1 gap-x-6 gap-y-3 rounded-lg border border-slate-200 bg-slate-50 p-4 sm:grid-cols-2">
            {info.map(([label, value]) => (
              <div key={label} className="min-w-0">
                <dt className="text-xs font-medium text-slate-600">{label}</dt>
                <dd className="mt-0.5 break-words text-sm font-medium text-slate-900">{value}</dd>
              </div>
            ))}
            <div className="min-w-0 sm:col-span-2">
              <dt className="text-xs font-medium text-slate-600">Navegador (user agent)</dt>
              <dd className="mt-0.5 break-all text-xs text-slate-700">{log.user_agent || '—'}</dd>
            </div>
          </dl>

          {isAuditFailure(log.result) && (
            <FormAlert>
              <p className="font-semibold">Detalhes da falha</p>
              <p className="mt-0.5">
                {oldValues.error || newValues.error || oldValues.reason || newValues.reason || 'Ação interrompida ou credenciais incorretas.'}
              </p>
            </FormAlert>
          )}

          {hasData && keys.length > 0 ? (
            <section aria-labelledby="auditoria-alteracoes" className="space-y-2">
              <h3 id="auditoria-alteracoes" className="text-base font-semibold text-slate-900">Comparação dos dados</h3>
              <div className="overflow-x-auto rounded-lg border border-slate-200">
                <table className="w-full border-collapse text-sm">
                  <caption className="sr-only">Valores antes e depois da operação</caption>
                  <thead className="bg-slate-50">
                    <tr>
                      <th scope="col" className="border-b border-slate-200 px-3 py-2 text-left text-xs font-semibold text-slate-700">Campo</th>
                      <th scope="col" className="border-b border-slate-200 px-3 py-2 text-left text-xs font-semibold text-slate-700">Antes</th>
                      <th scope="col" className="border-b border-slate-200 px-3 py-2 text-left text-xs font-semibold text-slate-700">Depois</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100">
                    {keys.map(key => {
                      const changed = JSON.stringify(oldValues[key]) !== JSON.stringify(newValues[key]);
                      return (
                        <tr key={key}>
                          <th scope="row" className="px-3 py-2 text-left align-top font-medium text-slate-800">
                            <span className="block">{humanizeCode(key)}</span>
                            {changed && <Badge tone="neutral" className="mt-1">Alterado</Badge>}
                          </th>
                          <td className="max-w-[16rem] break-all px-3 py-2 align-top text-slate-700">{formatAuditValue(oldValues[key])}</td>
                          <td className={cn('max-w-[16rem] break-all px-3 py-2 align-top text-slate-900', changed && 'font-medium')}>{formatAuditValue(newValues[key])}</td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            </section>
          ) : (
            <p className="rounded-lg border border-dashed border-slate-300 py-6 text-center text-sm text-slate-600">
              Nenhum dado estruturado foi modificado nesta operação.
            </p>
          )}
        </div>
      )}
    </AppModal>
  );
};

const AuditTab: React.FC = () => {
  const [items, setItems] = useState<any[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const [query, setQuery] = useState('');
  const debouncedQuery = useDebouncedValue(query);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [selectedLog, setSelectedLog] = useState<any | null>(null);
  const requestRef = useRef(0);

  const load = useCallback(async () => {
    const requestId = ++requestRef.current;
    setLoading(true);
    setError(null);
    try {
      const res = await api.get('/audit-logs', {
        params: { action: debouncedQuery.trim() || undefined, page, limit: AUDIT_PAGE_SIZE },
      });
      if (requestId !== requestRef.current) return;
      if (res.data?.success) {
        setItems(res.data.data.data || []);
        setTotal(res.data.data.total || 0);
      }
    } catch (err: any) {
      if (requestId !== requestRef.current) return;
      setError(apiError(err, GENERIC_LOAD_ERROR));
    } finally {
      if (requestId === requestRef.current) setLoading(false);
    }
  }, [debouncedQuery, page]);

  useEffect(() => { load(); }, [load]);

  const columns: DataTableColumn<any>[] = [
    {
      id: 'acao',
      header: 'Ação / Entidade',
      cell: a => (
        <div className="min-w-0">
          <div className="font-medium text-slate-900">{humanizeCode(a.action)}</div>
          <div className="mt-0.5 text-xs text-slate-600">
            Entidade: <span className="font-medium text-slate-800">{a.entity}</span> · ID {a.record_id || '—'}
          </div>
        </div>
      ),
    },
    {
      id: 'executante',
      header: 'Executante / IP',
      cell: a => (
        <div>
          <div className="text-slate-800">{a.actor_name || 'Sistema'}</div>
          <div className="mt-0.5 text-xs text-slate-600">IP: {formatIp(a.ip_address)}</div>
        </div>
      ),
    },
    { id: 'resultado', header: 'Resultado', cell: a => <StatusBadge domain="auditoria" status={a.result} /> },
    { id: 'data', header: 'Data e hora', cell: a => <span className="tabular-nums">{formatDateTimeSeconds(a.created_at)}</span> },
    {
      id: 'detalhes',
      header: 'Detalhes',
      actions: true,
      cell: a => (
        <IconButton
          label={`Ver detalhes: ${humanizeCode(a.action)} em ${formatDateTime(a.created_at)}`}
          tooltipContent="Ver detalhes"
          icon={<Eye />}
          onClick={() => setSelectedLog(a)}
        />
      ),
    },
  ];

  return (
    <div className="space-y-6">
      <PageHeader title="Auditoria" description="Histórico das ações registradas no sistema." />

      <Panel className="space-y-4">
        <Field label="Filtrar por ação" hideLabel className="sm:max-w-md">
          <div className="relative">
            <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-500" aria-hidden="true" />
            <Input
              type="search"
              value={query}
              onChange={e => { setQuery(e.target.value); setPage(1); }}
              placeholder="Filtrar por ação (ex.: login, aprovação)"
              className="pl-9"
            />
          </div>
        </Field>

        {error ? (
          <ErrorState title="Não foi possível carregar a auditoria." description={error} onRetry={load} retrying={loading} />
        ) : (
          <DataTable
            caption="Registros de auditoria"
            data={items}
            columns={columns}
            getRowId={a => String(a.id)}
            loading={loading && items.length === 0}
            busy={loading && items.length > 0}
            emptyState={
              <EmptyState
                compact
                title={query.trim() ? 'Nenhum registro encontrado para o filtro aplicado.' : 'Nenhum evento registrado.'}
                action={query.trim() && <Button variant="secondary" onClick={() => { setQuery(''); setPage(1); }}>Limpar filtro</Button>}
              />
            }
          />
        )}

        {!error && (
          <Pagination
            page={page}
            totalPages={Math.max(1, Math.ceil(total / AUDIT_PAGE_SIZE))}
            total={total}
            pageSize={AUDIT_PAGE_SIZE}
            onPageChange={setPage}
            itemLabel={{ singular: 'registro', plural: 'registros' }}
            aria-label="Paginação da auditoria"
          />
        )}
      </Panel>

      <AuditDetailModal log={selectedLog} onClose={() => setSelectedLog(null)} />
    </div>
  );
};

// ═══════════════════════════════════════════════════════════════════════════
// SEGURANÇA / SESSÃO
// ═══════════════════════════════════════════════════════════════════════════

const positiveIntField = (requiredMessage: string) =>
  z.string().trim().min(1, requiredMessage).refine(v => /^\d+$/.test(v) && Number(v) > 0, 'Use um número inteiro maior que zero.');

const securitySchema = z.object({
  jwt_expiration_minutes: positiveIntField('Informe o tempo de expiração do token.'),
  session_inactivity_minutes: positiveIntField('Informe o tempo de inatividade da sessão.'),
  enforce_strong_password: z.boolean(),
});

const SecurityTab: React.FC = () => {
  const form = useZodForm(securitySchema, {
    defaultValues: { jwt_expiration_minutes: '15', session_inactivity_minutes: '30', enforce_strong_password: true },
  });
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setLoadError(null);
    try {
      const res = await api.get('/settings/security');
      if (res.data?.success) {
        const d = res.data.data || {};
        form.reset({
          jwt_expiration_minutes: d.jwt_expiration_minutes !== undefined && d.jwt_expiration_minutes !== null ? String(d.jwt_expiration_minutes) : '15',
          session_inactivity_minutes: d.session_inactivity_minutes !== undefined && d.session_inactivity_minutes !== null ? String(d.session_inactivity_minutes) : '30',
          enforce_strong_password: d.enforce_strong_password !== false,
        });
      }
    } catch (err: any) {
      setLoadError(apiError(err, GENERIC_LOAD_ERROR));
    } finally {
      setLoading(false);
    }
   
  }, []);

  useEffect(() => { load(); }, [load]);

  const onSubmit = async (v: z.output<typeof securitySchema>) => {
    try {
      await api.put('/settings/security', {
        jwt_expiration_minutes: parseInt(v.jwt_expiration_minutes, 10),
        session_inactivity_minutes: parseInt(v.session_inactivity_minutes, 10),
        enforce_strong_password: v.enforce_strong_password,
      });
      form.reset(form.getValues());
      notify.success('Configurações de segurança atualizadas com sucesso.');
    } catch (err: any) {
      notify.error(apiError(err, 'Erro ao salvar segurança.'));
    }
  };

  return (
    <div className="space-y-6">
      <PageHeader title="Segurança/Sessão" description="Regras de senha e de expiração da sessão dos usuários." />

      {loadError ? (
        <Panel><ErrorState title="Não foi possível carregar as configurações de segurança." description={loadError} onRetry={load} retrying={loading} /></Panel>
      ) : loading ? (
        <Panel><LoadingBlock label="Carregando configurações de segurança..." /></Panel>
      ) : (
        <Panel>
          <Form form={form} onSubmit={onSubmit} className="space-y-5">
            <FormErrorSummary />
            <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
              <FormField
                name="jwt_expiration_minutes"
                label="Expiração do token de acesso (minutos)"
                required
                description="Validade do token emitido no login. Padrão: 15 minutos."
              >
                {f => <Input {...f} inputMode="numeric" />}
              </FormField>
              <FormField
                name="session_inactivity_minutes"
                label="Inatividade da sessão (minutos)"
                required
                description="Sem interação nesse período, a sessão é encerrada. Padrão: 30 minutos."
              >
                {f => <Input {...f} inputMode="numeric" />}
              </FormField>
            </div>
            <FormToggle
              name="enforce_strong_password"
              label="Exigir senha forte"
              description="Usuários locais precisam criar senhas com pelo menos 8 caracteres, incluindo letras maiúsculas e minúsculas, números e caracteres especiais."
            />
            <div className="flex justify-end">
              <Button type="submit" loading={form.formState.isSubmitting} loadingText="Salvando...">Salvar configurações</Button>
            </div>
          </Form>
        </Panel>
      )}
    </div>
  );
};

// ═══════════════════════════════════════════════════════════════════════════
// AUTENTICAÇÃO DE REDE (AD / LDAP)
// ═══════════════════════════════════════════════════════════════════════════

const MASKED_PASSWORD = '********';

const ldapHostIsIp = (url: string) => {
  let host: string;
  try { host = new URL(url).hostname; } catch { host = ''; }
  return /^(\d{1,3}\.){3}\d{1,3}$/.test(host) || host.includes(':');
};

const ldapSchema = z.object({
  ldap_url: z.string().trim().min(1, 'URL do servidor LDAP é obrigatória.'),
  ldap_timeout_ms: z.string().trim().min(1, 'Tempo limite é obrigatório.')
    .refine(v => /^\d+$/.test(v) && Number(v) >= 1000, 'Informe um tempo limite de pelo menos 1000 ms.'),
  ldap_base_dn: z.string().trim().min(1, 'Base DN é obrigatório.'),
  ldap_bind_dn: z.string(),
  ldap_bind_password: z.string(),
  ldap_auth_username: z.string().trim().min(1, 'Usuário de autenticação LDAP é obrigatório.'),
  ldap_auth_password: z.string().min(1, 'Senha de autenticação LDAP é obrigatória.'),
  ldap_tls_reject_unauthorized: z.boolean(),
  ldap_tls_use_system_ca: z.boolean(),
  ldap_tls_ca_pem: z.string(),
  ldap_tls_server_name: z.string(),
  ldap_tls_skip_hostname_check: z.boolean(),
  ldap_enforce_precheck: z.boolean(),
  ldap_attr_display_name: z.string(),
  ldap_attr_sam_account_name: z.string(),
  ldap_attr_mail: z.string(),
  ldap_attr_enabled: z.string(),
  ldap_attr_department: z.string(),
  ldap_attr_title: z.string(),
  ldap_attr_manager: z.string(),
  ldap_attr_last_logon_date: z.string(),
}).superRefine((v, ctx) => {
  if (v.ldap_tls_ca_pem.trim() && !v.ldap_tls_ca_pem.includes('BEGIN CERTIFICATE')) {
    ctx.addIssue({ code: 'custom', path: ['ldap_tls_ca_pem'], message: 'O certificado não parece estar no formato PEM (-----BEGIN CERTIFICATE-----).' });
  }
  if (v.ldap_tls_reject_unauthorized && !v.ldap_tls_skip_hostname_check && ldapHostIsIp(v.ldap_url) && !v.ldap_tls_server_name.trim()) {
    ctx.addIssue({ code: 'custom', path: ['ldap_tls_server_name'], message: 'A URL usa IP: informe o nome DNS presente no certificado para validar o TLS.' });
  }
});

type LdapValues = z.input<typeof ldapSchema>;

const LDAP_DEFAULTS: LdapValues = {
  ldap_url: '',
  ldap_timeout_ms: '5000',
  ldap_base_dn: '',
  ldap_bind_dn: '',
  ldap_bind_password: '',
  ldap_auth_username: '',
  ldap_auth_password: '',
  ldap_tls_reject_unauthorized: true,
  ldap_tls_use_system_ca: false,
  ldap_tls_ca_pem: '',
  ldap_tls_server_name: '',
  ldap_tls_skip_hostname_check: false,
  ldap_enforce_precheck: true,
  ldap_attr_display_name: 'displayName',
  ldap_attr_sam_account_name: 'sAMAccountName',
  ldap_attr_mail: 'mail',
  ldap_attr_enabled: 'userAccountControl',
  ldap_attr_department: 'department',
  ldap_attr_title: 'title',
  ldap_attr_manager: 'manager',
  ldap_attr_last_logon_date: 'lastLogonTimestamp',
};

const LDAP_ATTRIBUTE_FIELDS: { name: keyof LdapValues; label: string; hint: string }[] = [
  { name: 'ldap_attr_display_name', label: 'Nome completo', hint: 'displayName' },
  { name: 'ldap_attr_sam_account_name', label: 'Usuário de rede', hint: 'sAMAccountName' },
  { name: 'ldap_attr_mail', label: 'E-mail corporativo', hint: 'mail' },
  { name: 'ldap_attr_enabled', label: 'Status da conta', hint: 'Enabled ou userAccountControl' },
  { name: 'ldap_attr_department', label: 'Departamento / Setor', hint: 'department' },
  { name: 'ldap_attr_title', label: 'Cargo / Função', hint: 'title' },
  { name: 'ldap_attr_manager', label: 'Gestor', hint: 'manager' },
  { name: 'ldap_attr_last_logon_date', label: 'Último login', hint: 'LastLogonDate ou lastLogonTimestamp' },
];

/** Campos que o teste usa: salvar exige um teste bem-sucedido com estes mesmos valores. */
const buildLdapTestSignature = (v: LdapValues) => JSON.stringify({
  ldapUrl: (v.ldap_url || '').trim(),
  ldapAuthUsername: (v.ldap_auth_username || '').trim(),
  ldapAuthPassword: v.ldap_auth_password,
  ldapTimeoutMs: Number(v.ldap_timeout_ms),
  ldapTlsRejectUnauthorized: v.ldap_tls_reject_unauthorized,
  ldapTlsUseSystemCa: v.ldap_tls_use_system_ca,
  ldapTlsCaPem: (v.ldap_tls_ca_pem || '').trim(),
  ldapTlsServerName: (v.ldap_tls_server_name || '').trim(),
  ldapTlsSkipHostnameCheck: v.ldap_tls_skip_hostname_check,
});

const LdapTab: React.FC = () => {
  const form = useZodForm(ldapSchema, { defaultValues: LDAP_DEFAULTS });
  const [loading, setLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [testing, setTesting] = useState(false);
  const [lastTestSignature, setLastTestSignature] = useState('');
  const [feedback, setFeedback] = useState<{ type: 'success' | 'error'; message: string } | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setLoadError(null);
    try {
      const res = await api.get('/settings/ldap');
      if (res.data?.success) {
        const d = res.data.data || {};
        form.reset({
          ldap_url: d.ldap_url || '',
          ldap_timeout_ms: String(Number(d.ldap_timeout_ms) || 5000),
          ldap_base_dn: d.ldap_base_dn || '',
          ldap_bind_dn: d.ldap_bind_dn || '',
          ldap_bind_password: d.ldap_bind_password || '',
          ldap_auth_username: d.ldap_auth_username || d.ldap_bind_dn || '',
          ldap_auth_password: d.ldap_auth_password || '',
          ldap_tls_reject_unauthorized: d.ldap_tls_reject_unauthorized !== false,
          ldap_tls_use_system_ca: d.ldap_tls_use_system_ca === true,
          ldap_tls_ca_pem: d.ldap_tls_ca_pem || '',
          ldap_tls_server_name: d.ldap_tls_server_name || '',
          ldap_tls_skip_hostname_check: d.ldap_tls_skip_hostname_check === true,
          ldap_enforce_precheck: d.ldap_enforce_precheck !== false,
          ldap_attr_display_name: d.ldap_attr_display_name || 'displayName',
          ldap_attr_sam_account_name: d.ldap_attr_sam_account_name || 'sAMAccountName',
          ldap_attr_mail: d.ldap_attr_mail || 'mail',
          ldap_attr_enabled: d.ldap_attr_enabled || 'userAccountControl',
          ldap_attr_department: d.ldap_attr_department || 'department',
          ldap_attr_title: d.ldap_attr_title || 'title',
          ldap_attr_manager: d.ldap_attr_manager || 'manager',
          ldap_attr_last_logon_date: d.ldap_attr_last_logon_date || 'lastLogonTimestamp',
        });
        setLastTestSignature('');
        setFeedback(null);
      }
    } catch (err: any) {
      setLoadError(apiError(err, GENERIC_LOAD_ERROR));
    } finally {
      setLoading(false);
    }
   
  }, []);

  useEffect(() => { load(); }, [load]);

  const values = form.watch();
  const signature = buildLdapTestSignature(values as LdapValues);
  const testIsValid = !!lastTestSignature && signature === lastTestSignature;

  const testConnection = async () => {
    const ok = await form.trigger(
      ['ldap_url', 'ldap_auth_username', 'ldap_auth_password', 'ldap_timeout_ms', 'ldap_tls_ca_pem', 'ldap_tls_server_name'],
      { shouldFocus: true },
    );
    if (!ok) {
      setFeedback({ type: 'error', message: 'Corrija os campos indicados para testar a autenticação.' });
      return;
    }
    const v = form.getValues();
    if (v.ldap_auth_password === MASKED_PASSWORD) {
      form.setError('ldap_auth_password', { message: 'Digite a senha para testar: a senha salva não é exibida.' }, { shouldFocus: true });
      setFeedback({ type: 'error', message: 'Informe URL, usuário e senha LDAP válidos para testar a autenticação.' });
      return;
    }

    setTesting(true);
    setFeedback(null);
    try {
      const res = await api.post('/settings/ldap/test', {
        ldap_url: v.ldap_url,
        ldap_auth_username: v.ldap_auth_username,
        ldap_auth_password: v.ldap_auth_password,
        ldap_timeout_ms: Number(v.ldap_timeout_ms),
        ldap_tls_reject_unauthorized: v.ldap_tls_reject_unauthorized,
        ldap_tls_use_system_ca: v.ldap_tls_use_system_ca,
        ldap_tls_ca_pem: v.ldap_tls_ca_pem,
        ldap_tls_server_name: v.ldap_tls_server_name,
        ldap_tls_skip_hostname_check: v.ldap_tls_skip_hostname_check,
      });
      setLastTestSignature(buildLdapTestSignature(v));
      setFeedback({ type: 'success', message: res.data?.message || 'Teste LDAP executado com sucesso. Agora você pode salvar a configuração.' });
    } catch (err: any) {
      setLastTestSignature('');
      setFeedback({ type: 'error', message: apiError(err, 'Falha no teste LDAP.') });
    } finally {
      setTesting(false);
    }
  };

  const onSubmit = async (v: z.output<typeof ldapSchema>) => {
    const current = buildLdapTestSignature(v);
    if (current !== lastTestSignature) {
      setFeedback({ type: 'error', message: 'Execute o teste LDAP com sucesso antes de salvar (e repita o teste após qualquer alteração).' });
      document.getElementById('ldap-testar')?.focus();
      return;
    }
    try {
      await api.put('/settings/ldap', {
        ldap_url: v.ldap_url,
        ldap_base_dn: v.ldap_base_dn,
        ldap_bind_dn: v.ldap_bind_dn,
        ldap_bind_password: v.ldap_bind_password,
        ldap_auth_username: v.ldap_auth_username,
        ldap_auth_password: v.ldap_auth_password,
        ldap_timeout_ms: Number(v.ldap_timeout_ms),
        ldap_tls_reject_unauthorized: v.ldap_tls_reject_unauthorized,
        ldap_tls_use_system_ca: v.ldap_tls_use_system_ca,
        ldap_tls_ca_pem: v.ldap_tls_ca_pem,
        ldap_tls_server_name: v.ldap_tls_server_name,
        ldap_tls_skip_hostname_check: v.ldap_tls_skip_hostname_check,
        ldap_enforce_precheck: v.ldap_enforce_precheck,
        ldap_attr_display_name: v.ldap_attr_display_name,
        ldap_attr_sam_account_name: v.ldap_attr_sam_account_name,
        ldap_attr_mail: v.ldap_attr_mail,
        ldap_attr_enabled: v.ldap_attr_enabled,
        ldap_attr_department: v.ldap_attr_department,
        ldap_attr_title: v.ldap_attr_title,
        ldap_attr_manager: v.ldap_attr_manager,
        ldap_attr_last_logon_date: v.ldap_attr_last_logon_date,
      });
      const message = 'Configurações de AD/LDAP atualizadas com sucesso.';
      form.reset(form.getValues());
      setLastTestSignature(current);
      setFeedback({ type: 'success', message });
      notify.success(message);
    } catch (err: any) {
      const message = apiError(err, 'Erro ao salvar configurações de AD/LDAP.');
      setFeedback({ type: 'error', message });
      notify.error(message);
    }
  };

  const submitting = form.formState.isSubmitting;

  return (
    <div className="space-y-6">
      <PageHeader
        title="Autenticação de rede (AD)"
        description="Conexão com o Active Directory usada no login de usuários de rede."
      />

      {loadError ? (
        <Panel><ErrorState title="Não foi possível carregar as configurações de autenticação." description={loadError} onRetry={load} retrying={loading} /></Panel>
      ) : loading ? (
        <Panel><LoadingBlock label="Carregando configurações do AD/LDAP..." /></Panel>
      ) : (
        <Form form={form} onSubmit={onSubmit} className="space-y-6">
          <FormAlert tone="warning">
            Estas configurações definem o domínio corporativo usado na autenticação de rede (AD). Confira os dados antes de salvar.
          </FormAlert>
          <FormErrorSummary />

          <Panel labelledBy="ldap-servidor" className="space-y-4">
            <SectionTitle id="ldap-servidor">Servidor</SectionTitle>
            <FormField name="ldap_url" label="URL do servidor LDAP" required description="Endereço completo do servidor, com a porta. Use ldaps:// para conexão segura.">
              {f => <Input {...f} placeholder="Ex.: ldap://ad.tecnoset.com.br:389" />}
            </FormField>
            <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
              <FormField name="ldap_timeout_ms" label="Tempo limite (ms)" required description="Tempo máximo para conectar e autenticar, em milissegundos (mínimo 1000).">
                {f => <Input {...f} inputMode="numeric" />}
              </FormField>
              <FormField name="ldap_base_dn" label="Base DN" required description="Raiz da árvore de diretórios onde os usuários são buscados.">
                {f => <Input {...f} placeholder="Ex.: DC=tecnoset,DC=com,DC=br" />}
              </FormField>
            </div>
          </Panel>

          <Panel labelledBy="ldap-credenciais" className="space-y-4">
            <SectionTitle id="ldap-credenciais" description="O teste e o salvamento validam o usuário e a senha de autenticação.">
              Credenciais
            </SectionTitle>
            <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
              <FormField name="ldap_auth_username" label="Usuário de autenticação LDAP" required>
                {f => <Input {...f} autoComplete="off" placeholder="Ex.: svc_ldap@techub.local" />}
              </FormField>
              <FormField name="ldap_auth_password" label="Senha de autenticação LDAP" required description="A senha salva não é exibida. Digite-a novamente para testar.">
                {f => <Input {...f} type="password" autoComplete="new-password" />}
              </FormField>
              <FormField name="ldap_bind_dn" label="Bind DN (legado)" optional description="Mantido por compatibilidade.">
                {f => <Input {...f} placeholder="Ex.: CN=svc_ldap,OU=Service Accounts,DC=tecnoset,DC=com,DC=br" />}
              </FormField>
              <FormField name="ldap_bind_password" label="Senha do Bind DN (legado)" optional description="Mantido por compatibilidade.">
                {f => <Input {...f} type="password" autoComplete="new-password" />}
              </FormField>
            </div>
          </Panel>

          <Panel labelledBy="ldap-tls" className="space-y-4">
            <SectionTitle id="ldap-tls">Segurança da conexão (TLS)</SectionTitle>
            <FormToggle
              name="ldap_tls_reject_unauthorized"
              label="Validar o certificado TLS do servidor"
              description="Recomendado em produção. Desativado, o sistema aceita certificado LDAPS não confiável para permitir a comunicação."
            />
            <FormToggle
              name="ldap_tls_use_system_ca"
              label="Usar os certificados raiz do sistema operacional"
              description="Ativo, o servidor tenta validar o LDAPS com os certificados raiz do sistema."
            />
            <FormField name="ldap_tls_ca_pem" label="Certificado da CA (PEM)" optional description="Pode incluir um ou mais certificados PEM da cadeia de confiança do LDAP.">
              {f => <Textarea {...f} rows={6} className="font-mono text-xs" placeholder="-----BEGIN CERTIFICATE----- ..." />}
            </FormField>
            <FormField name="ldap_tls_server_name" label="Nome do servidor TLS (SNI)" optional description="Use quando a URL estiver com IP, mas o certificado foi emitido para um nome DNS.">
              {f => <Input {...f} placeholder="Ex.: ad.techub.local" />}
            </FormField>
            <FormToggle
              name="ldap_tls_skip_hostname_check"
              label="Ignorar a validação do nome do host no certificado"
              description="Mantenha desativado em produção. Ative só em contingência, quando o nome no certificado não corresponder ao host ou IP."
            />
          </Panel>

          <Panel labelledBy="ldap-teste-titulo" className="space-y-3">
            <SectionTitle id="ldap-teste-titulo" description="O salvamento só é permitido depois de um teste bem-sucedido com o usuário e a senha de autenticação.">
              Teste de autenticação
            </SectionTitle>
            <div className="flex flex-wrap items-center gap-3">
              <Button
                id="ldap-testar"
                variant="secondary"
                leftIcon={<ShieldCheck className="h-4 w-4" aria-hidden="true" />}
                onClick={testConnection}
                loading={testing}
                loadingText="Testando..."
                disabled={submitting}
              >
                Testar autenticação LDAP
              </Button>
              <span className={cn('text-sm font-medium', testIsValid ? 'text-success-fg' : 'text-slate-600')}>
                {testIsValid ? 'Teste válido para esta configuração.' : 'É necessário testar após qualquer alteração.'}
              </span>
            </div>
            {feedback && <InlineResult type={feedback.type}>{feedback.message}</InlineResult>}
          </Panel>

          <Panel labelledBy="ldap-regras" className="space-y-4">
            <SectionTitle id="ldap-regras">Regras de acesso</SectionTitle>
            <FormToggle
              name="ldap_enforce_precheck"
              label="Exigir consulta prévia ao AD antes da liberação"
              description="Ativo, o sistema consulta o AD para confirmar que o login existe antes de seguir certos fluxos de entrada. Desativado, o fluxo segue sem essa validação."
            />
          </Panel>

          <Panel labelledBy="ldap-atributos" className="space-y-4">
            <SectionTitle id="ldap-atributos" description="Informe o atributo do Active Directory usado para preencher cada campo do cadastro.">
              Mapeamento de atributos do AD
            </SectionTitle>
            <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
              {LDAP_ATTRIBUTE_FIELDS.map(attr => (
                <FormField key={attr.name} name={attr.name} label={attr.label} description={`Atributo esperado no AD: ${attr.hint}`}>
                  {f => <Input {...f} placeholder={String(LDAP_DEFAULTS[attr.name])} />}
                </FormField>
              ))}
            </div>
          </Panel>

          <div className="flex justify-end">
            <Button type="submit" loading={submitting} loadingText="Salvando..." disabled={testing}>
              Salvar configurações
            </Button>
          </div>
        </Form>
      )}
    </div>
  );
};

// ═══════════════════════════════════════════════════════════════════════════

export const Settings: React.FC = () => {
  const { tab = 'users' } = useParams<{ tab: string }>();
  const { user, permissions, isGlobalAdmin } = useAuth();
  const currentUserId = user?.id ?? null;

  switch (tab) {
    case 'users':
      return <UsersTab currentUserId={currentUserId} canManageGlobalAdmin={!!isGlobalAdmin} />;
    case 'roles':
      return <RolesTab />;
    case 'bus':
      // Bloco B01: as BUs viraram Empresas (Administração Global › Empresas, só do administrador global).
      return <Navigate to="/admin-global/empresas" replace />;
    case 'smtp':
      return <SmtpTab />;
    case 'audit':
      return <AuditTab />;
    case 'security':
      return <SecurityTab />;
    case 'auth':
      return <LdapTab />;
    case 'integracao-oe':
      // Bloco B13 (ABI-01): só do administrador global (a tela e a rota conferem).
      return <IntegracaoOeTab />;
    default:
      return <UnknownTab permissions={permissions ?? []} />;
  }
};
