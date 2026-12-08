import React, { useCallback, useEffect, useRef, useState } from 'react';
import { Building2, Pencil, Plus, RefreshCcw, Search, ShieldCheck } from 'lucide-react';
import { z } from 'zod';
import { useAuth } from '../context/AuthContext';
import { AppDrawer } from '../components/AppDrawer';
import { AppModal } from '../components/AppModal';
import { AsyncSelect } from '../components/AsyncSelect';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { ExportButton } from '../components/ExportButton';
import { SearchableMultiSelect } from '../components/SearchableMultiSelect';
import { HistorySection } from '../components/HistoryTimeline';
import { HISTORY_FIELD_LABELS, historyFormatter } from '../components/historyLabels';
import {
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
  Input,
  PageHeader,
  Pagination,
  StatusBadge,
  Tabs,
  TabsContent,
  TabsList,
  TabsTrigger,
  Textarea,
  notify,
  useZodForm,
  type DataTableColumn,
  type SortingRule,
  applyApiErrors,
} from '../components/ui';
import {
  empresaQueryParams,
  empresasService,
  type CodigoRelatorio,
  type Empresa,
  type EmpresaAcao,
  type EmpresaListItem,
  type EmpresaPayload,
  type EmpresaStatus,
  type PendenciaCadastro,
} from '../services/empresasService';
import { toApiError } from '../services/apiError';
import { useRestorableState } from '../hooks/useRestorableState';
import { useDebouncedValue } from '../hooks/useDebouncedValue';
import { offerReloadOnConflict } from '../hooks/useRecordVersion';
import { formatCNPJ, formatDate, formatDateTime, toDateInputValue } from '../utils/format';
import { maskCNPJ, normalizeCNPJ } from '../utils/masks';
import { statusOptions } from '../utils/statusRegistry';

// ─── Empresas (bloco B01 — EMP-01 a EMP-05) ───────────────────────────────────
// Só do administrador global: lista com filtros, detalhe com histórico, cadastro,
// edição (código travado com registros vinculados; CNPJ fixo depois de gravado),
// situação com justificativa e a conversão das Business Units.

const PAGE_SIZE = 15;
const STATUS_CODES: EmpresaStatus[] = ['ATIVA', 'BLOQUEADA', 'INATIVA', 'ENCERRADA'];
const STATUS_OPTIONS = statusOptions('empresa', STATUS_CODES);

export const ACAO_LABEL: Record<EmpresaAcao, string> = {
  BLOQUEAR: 'Bloquear',
  INATIVAR: 'Inativar',
  REATIVAR: 'Reativar',
  ENCERRAR: 'Encerrar',
};

const ACAO_DESCRICAO: Record<EmpresaAcao, string> = {
  BLOQUEAR: 'Suspende o uso da empresa. Dados e vínculos ficam preservados.',
  INATIVAR: 'Encerra a operação, com os dados preservados. Só o administrador global consulta.',
  REATIVAR: 'Volta a empresa para Ativa, disponível para quem tem vínculo vigente.',
  ENCERRAR: 'Situação final: a empresa fica somente leitura. Não há volta.',
};

/** Vigência: "01/06/2026 – indeterminada". */
export function vigenciaTexto(inicio: string | null, fim: string | null): string {
  if (!inicio) return '—';
  return `${formatDate(inicio)} – ${fim ? formatDate(fim) : 'indeterminada'}`;
}

/** Guarda das telas da Administração Global: quem não é administrador global vê o aviso (a API também nega). */
export const GlobalAdminOnly: React.FC<{ title: string; children: React.ReactNode }> = ({ title, children }) => {
  const { isGlobalAdmin } = useAuth();
  if (isGlobalAdmin) return <>{children}</>;
  return (
    <div className="space-y-5">
      <PageHeader title={title} />
      <EmptyState
        icon={<ShieldCheck className="h-6 w-6" />}
        title="Acesso restrito ao administrador global."
        description="Esta tela é só de quem tem o privilégio de administrador global."
      />
    </div>
  );
};

export const Empresas: React.FC = () => (
  <GlobalAdminOnly title="Empresas">
    <EmpresasConteudo />
  </GlobalAdminOnly>
);

const EmpresasConteudo: React.FC = () => {
  const { refreshProfile } = useAuth();
  const [tab, setTab] = useRestorableState('empresas', 'tab', 'lista');
  const [reloadKey, setReloadKey] = useState(0);
  const [formState, setFormState] = useState<{ open: boolean; empresa: Empresa | null }>({ open: false, empresa: null });
  const [detalheId, setDetalheId] = useState<number | null>(null);

  const reloadAll = () => setReloadKey(k => k + 1);

  const abrirEdicao = async (id: number) => {
    try {
      const res = await empresasService.getById(id);
      setFormState({ open: true, empresa: res.data.data });
    } catch (err) {
      notify.error(toApiError(err, 'Não foi possível carregar a empresa.').message);
    }
  };

  return (
    <div className="space-y-5">
      <PageHeader
        title="Empresas"
        description="Empresas (Tenant do Novo OE): cadastro, situação e a conversão das Business Units."
        actions={
          <Button leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />} onClick={() => setFormState({ open: true, empresa: null })}>
            Nova empresa
          </Button>
        }
      />

      <Tabs value={tab} onValueChange={setTab}>
        <TabsList aria-label="Seções de empresas">
          <TabsTrigger value="lista">Empresas</TabsTrigger>
          <TabsTrigger value="conversao">Conversão das Business Units</TabsTrigger>
        </TabsList>
        <TabsContent value="lista">
          <ListaEmpresas reloadKey={reloadKey} onOpen={setDetalheId} />
        </TabsContent>
        <TabsContent value="conversao">
          <ConversaoBusinessUnits reloadKey={reloadKey} onCorrigir={id => void abrirEdicao(id)} onConverted={reloadAll} />
        </TabsContent>
      </Tabs>

      <EmpresaDetalheDrawer
        id={detalheId}
        reloadKey={reloadKey}
        onClose={() => setDetalheId(null)}
        onEdit={empresa => setFormState({ open: true, empresa })}
        onChanged={reloadAll}
      />

      <EmpresaFormDrawer
        open={formState.open}
        empresa={formState.empresa}
        onClose={() => setFormState({ open: false, empresa: null })}
        onSaved={async (empresa, created) => {
          setFormState({ open: false, empresa: null });
          reloadAll();
          // Depois do cadastro, a lista de empresas da escolha do contexto é recarregada (EMP-01).
          if (created) await refreshProfile();
          setDetalheId(empresa.id);
        }}
        onReload={id => void abrirEdicao(id)}
      />
    </div>
  );
};

// ─── Lista (EMP-04) ────────────────────────────────────────────────────────────

const SORT_FIELDS: Record<string, string> = {
  code: 'code', name: 'name', razao_social: 'razao_social', cnpj: 'cnpj', vigencia: 'data_inicio_vigencia', status: 'status',
};

const ListaEmpresas: React.FC<{ reloadKey: number; onOpen: (id: number) => void }> = ({ reloadKey, onOpen }) => {
  const [page, setPage] = useRestorableState('empresas', 'page', 1);
  const [search, setSearch] = useRestorableState('empresas', 'search', '');
  const [cnpj, setCnpj] = useRestorableState('empresas', 'cnpj', '');
  const [statuses, setStatuses] = useRestorableState<string[]>('empresas', 'statuses', []);
  const [sorting, setSorting] = useRestorableState<SortingRule[]>('empresas', 'sorting', [{ id: 'name', desc: false }]);
  const debouncedSearch = useDebouncedValue(search.trim());
  const debouncedCnpj = useDebouncedValue(normalizeCNPJ(cnpj));

  const [items, setItems] = useState<EmpresaListItem[]>([]);
  const [total, setTotal] = useState(0);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const requestRef = useRef(0);

  const sortField = sorting[0] ? SORT_FIELDS[sorting[0].id] ?? 'name' : 'name';
  const sortOrder: 'asc' | 'desc' = sorting[0]?.desc ? 'desc' : 'asc';
  const statusKey = statuses.join(',');
  const params = {
    search: debouncedSearch || undefined,
    cnpj: debouncedCnpj || undefined,
    status: statuses as EmpresaStatus[],
    sort: sortField,
    order: sortOrder,
  };
  const paramsKey = [debouncedSearch, debouncedCnpj, statusKey, sortField, sortOrder].join('|');

  const load = useCallback(async () => {
    const requestId = ++requestRef.current;
    setLoading(true);
    setError(null);
    try {
      const res = await empresasService.list({
        search: debouncedSearch || undefined,
        cnpj: debouncedCnpj || undefined,
        status: (statusKey ? statusKey.split(',') : []) as EmpresaStatus[],
        sort: sortField,
        order: sortOrder,
        page,
        pageSize: PAGE_SIZE,
      });
      if (requestId !== requestRef.current) return;
      setItems(res.data.data.data);
      setTotal(res.data.data.total);
    } catch (err) {
      if (requestId !== requestRef.current) return;
      setError(toApiError(err, 'Verifique sua conexão e tente novamente.').message);
    } finally {
      if (requestId === requestRef.current) setLoading(false);
    }
  }, [debouncedSearch, debouncedCnpj, statusKey, sortField, sortOrder, page]);

  // Filtro alterado → volta à página 1 antes de consultar.
  const lastKey = useRef(paramsKey);
  useEffect(() => {
    if (lastKey.current !== paramsKey) {
      lastKey.current = paramsKey;
      if (page !== 1) { setPage(1); return; }
    }
    void load();
  }, [paramsKey, page, load, reloadKey, setPage]);

  const hasFilters = !!(search || cnpj || statuses.length > 0);
  const clearFilters = () => { setSearch(''); setCnpj(''); setStatuses([]); };
  const totalPages = Math.max(1, Math.ceil(total / PAGE_SIZE));

  const columns: DataTableColumn<EmpresaListItem>[] = [
    // O DataTable só habilita a ordenação com `accessor` (a ordenação em si é no servidor: manualSorting).
    { id: 'code', header: 'Código', sortable: true, accessor: e => e.code, cell: e => <span className="font-mono font-semibold text-slate-900">{e.code}</span> },
    { id: 'name', header: 'Nome', sortable: true, accessor: e => e.name, cell: e => <span className="font-medium text-slate-900">{e.name}</span> },
    { id: 'razao_social', header: 'Razão Social', sortable: true, accessor: e => e.razao_social, cell: e => <span className="text-slate-700">{e.razao_social ?? '—'}</span> },
    { id: 'cnpj', header: 'CNPJ', sortable: true, numeric: true, accessor: e => e.cnpj, cell: e => <span className="whitespace-nowrap text-slate-700">{formatCNPJ(e.cnpj)}</span> },
    { id: 'vigencia', header: 'Vigência', sortable: true, accessor: e => e.data_inicio_vigencia, cell: e => <span className="whitespace-nowrap text-slate-700">{vigenciaTexto(e.data_inicio_vigencia, e.data_fim_vigencia)}</span> },
    { id: 'status', header: 'Situação', sortable: true, accessor: e => e.status, cell: e => <StatusBadge domain="empresa" status={e.status} /> },
    {
      id: 'acoes',
      header: 'Ações',
      actions: true,
      cell: e => (
        <Button variant="ghost" size="sm" aria-label={`Abrir empresa ${e.name}`} onClick={() => onOpen(e.id)}>
          Abrir
        </Button>
      ),
    },
  ];

  return (
    <div className="space-y-4">
      <div className="grid grid-cols-1 items-end gap-3 sm:grid-cols-2 lg:grid-cols-4">
        <Field label="Buscar por código ou nome" hideLabel className="sm:col-span-2">
          {p => (
            <div className="relative">
              <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-500" aria-hidden="true" />
              <Input {...p} type="search" value={search} onChange={e => setSearch(e.target.value)} placeholder="Código ou nome" className="pl-9" />
            </div>
          )}
        </Field>
        <Field label="CNPJ">
          <Input
            value={cnpj}
            onChange={e => setCnpj(maskCNPJ(e.target.value))}
            placeholder="00.000.000/0000-00"
            autoCapitalize="characters"
            spellCheck={false}
            maxLength={18}
          />
        </Field>
        <Field label="Situação">
          <SearchableMultiSelect
            options={STATUS_OPTIONS}
            values={statuses}
            onChange={setStatuses}
            placeholder="Todas as situações"
            title="Filtrar por situação"
          />
        </Field>
      </div>

      {error ? (
        <div className="rounded-xl border border-slate-200 bg-white">
          <ErrorState title="Não foi possível carregar as empresas." description={error} onRetry={() => void load()} retrying={loading} />
        </div>
      ) : (
        <DataTable
          caption="Lista de empresas"
          tableKey="empresas"
          data={items}
          columns={columns}
          getRowId={e => String(e.id)}
          onRowClick={e => onOpen(e.id)}
          rowLabel={e => `Abrir empresa ${e.name}`}
          loading={loading && items.length === 0}
          busy={loading && items.length > 0}
          sorting={sorting}
          onSortingChange={setSorting}
          manualSorting
          toolbar={<ExportButton url="/v1/empresas/export" params={empresaQueryParams(params)} fileName="empresas.xlsx" />}
          emptyState={
            <EmptyState
              icon={<Building2 className="h-6 w-6" />}
              title="Nenhuma empresa encontrada."
              description={hasFilters ? 'Tente ajustar ou limpar os filtros.' : undefined}
              action={hasFilters ? <Button variant="secondary" onClick={clearFilters}>Limpar filtros</Button> : undefined}
            />
          }
        />
      )}
      <Pagination
        page={page}
        totalPages={totalPages}
        total={total}
        pageSize={PAGE_SIZE}
        onPageChange={setPage}
        itemLabel={{ singular: 'empresa', plural: 'empresas' }}
        aria-label="Paginação de empresas"
      />
    </div>
  );
};

// ─── Detalhe com histórico (EMP-04) e situação (EMP-03) ────────────────────────

const Info: React.FC<{ label: string; children: React.ReactNode }> = ({ label, children }) => (
  <div className="min-w-0">
    <dt className="text-xs font-medium text-slate-600">{label}</dt>
    <dd className="mt-0.5 break-words text-sm text-slate-900">{children}</dd>
  </div>
);

const EmpresaDetalheDrawer: React.FC<{
  id: number | null;
  reloadKey: number;
  onClose: () => void;
  onEdit: (empresa: Empresa) => void;
  onChanged: () => void;
}> = ({ id, reloadKey, onClose, onEdit, onChanged }) => {
  const [empresa, setEmpresa] = useState<Empresa | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [situacaoOpen, setSituacaoOpen] = useState(false);
  const [historyKey, setHistoryKey] = useState(0);

  const load = useCallback(async () => {
    if (id === null) return;
    setError(null);
    try {
      const res = await empresasService.getById(id);
      setEmpresa(res.data.data);
    } catch (err) {
      setError(toApiError(err, 'Não foi possível carregar a empresa.').message);
    }
  }, [id]);

  useEffect(() => {
    setEmpresa(null);
    void load();
  }, [load, reloadKey]);

  const encerrada = empresa?.status === 'ENCERRADA';

  return (
    <AppDrawer
      open={id !== null}
      onClose={onClose}
      title={empresa ? `Empresa ${empresa.code}` : 'Empresa'}
      description={empresa?.name}
      size="lg"
      footer={
        <>
          <DialogCancelButton>Fechar</DialogCancelButton>
          {empresa && empresa.acoes_situacao.length > 0 && (
            <Button variant="secondary" leftIcon={<RefreshCcw className="h-4 w-4" aria-hidden="true" />} onClick={() => setSituacaoOpen(true)}>
              Alterar situação
            </Button>
          )}
          {empresa && !encerrada && (
            <Button leftIcon={<Pencil className="h-4 w-4" aria-hidden="true" />} onClick={() => onEdit(empresa)}>
              Editar
            </Button>
          )}
        </>
      }
    >
      {error ? (
        <ErrorState title="Não foi possível carregar a empresa." description={error} onRetry={() => void load()} />
      ) : !empresa ? (
        <p role="status" className="text-sm text-slate-600">Carregando...</p>
      ) : (
        <div className="space-y-5">
          {encerrada && <FormAlert tone="info">Empresa encerrada é somente leitura.</FormAlert>}
          <dl className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <Info label="Código da Empresa"><span className="font-mono font-semibold">{empresa.code}</span></Info>
            <Info label="Situação"><StatusBadge domain="empresa" status={empresa.status} /></Info>
            <Info label="Nome da Empresa">{empresa.name}</Info>
            <Info label="Razão Social">{empresa.razao_social ?? 'Não informada'}</Info>
            <Info label="CNPJ">{empresa.cnpj ? formatCNPJ(empresa.cnpj) : 'Não informado'}</Info>
            <Info label="Vigência">{vigenciaTexto(empresa.data_inicio_vigencia, empresa.data_fim_vigencia)}</Info>
            <Info label="Administrador da Empresa">{empresa.administrador_nome ?? '—'}</Info>
            <Info label="Cadastro">{formatDateTime(empresa.created_at)}</Info>
            <div className="sm:col-span-2"><Info label="Descrição">{empresa.descricao ?? '—'}</Info></div>
          </dl>
          <HistorySection
            key={historyKey}
            resource="empresas"
            recordId={empresa.id}
            fieldLabels={HISTORY_FIELD_LABELS.empresas}
            formatValue={historyFormatter('empresas')}
          />
        </div>
      )}

      {empresa && (
        <EmpresaSituacaoModal
          open={situacaoOpen}
          empresa={empresa}
          onClose={() => setSituacaoOpen(false)}
          onChanged={next => {
            setEmpresa(next);
            setSituacaoOpen(false);
            setHistoryKey(k => k + 1);
            onChanged();
          }}
        />
      )}
    </AppDrawer>
  );
};

const situacaoSchema = z.object({
  acao: z.string().min(1, 'Escolha a ação.'),
  justificativa: z.string().trim().min(1, 'Informe a justificativa.').max(1000, 'O campo Justificativa permite no máximo 1000 caracteres.'),
});

export const EmpresaSituacaoModal: React.FC<{
  open: boolean;
  empresa: Empresa;
  onClose: () => void;
  onChanged: (empresa: Empresa) => void;
}> = ({ open, empresa, onClose, onChanged }) => {
  const form = useZodForm(situacaoSchema, { defaultValues: { acao: empresa.acoes_situacao[0] ?? '', justificativa: '' } });
  const acao = form.watch('acao') as EmpresaAcao | '';

  useEffect(() => {
    if (open) form.reset({ acao: empresa.acoes_situacao[0] ?? '', justificativa: '' });
  }, [open, empresa, form]);

  const onSubmit = async (values: z.output<typeof situacaoSchema>) => {
    try {
      const res = await empresasService.alterarSituacao(empresa.id, values.acao as EmpresaAcao, values.justificativa.trim());
      notify.success('Situação da empresa alterada com sucesso.');
      onChanged(res.data.data);
    } catch (err) {
      applyApiErrors(form, err, 'Erro ao alterar a situação da empresa.');
    }
  };

  return (
    <AppModal
      open={open}
      onClose={onClose}
      title="Alterar situação"
      description={`${empresa.code} — ${empresa.name}`}
      isDirty={form.formState.isDirty}
      footer={
        <>
          <DialogCancelButton />
          <Button
            type="submit"
            form="form-situacao-empresa"
            variant={acao === 'ENCERRAR' ? 'danger' : 'primary'}
            loading={form.formState.isSubmitting}
            loadingText="Salvando..."
          >
            {acao ? ACAO_LABEL[acao] : 'Confirmar'}
          </Button>
        </>
      }
    >
      <Form form={form} onSubmit={onSubmit} id="form-situacao-empresa" className="flex flex-col gap-4">
        <FormRootError />
        <fieldset className="space-y-2">
          <legend className="text-sm font-medium text-slate-800">Ação</legend>
          {empresa.acoes_situacao.map(option => (
            <label key={option} className="flex cursor-pointer items-start gap-3 rounded-lg border border-slate-200 p-3 hover:bg-slate-50">
              <input type="radio" value={option} {...form.register('acao')} className="mt-0.5 h-4 w-4 accent-primary" />
              <span className="min-w-0">
                <span className="block text-sm font-medium text-slate-900">{ACAO_LABEL[option]}</span>
                <span className="block text-xs text-slate-600">{ACAO_DESCRICAO[option]}</span>
              </span>
            </label>
          ))}
        </fieldset>
        {acao === 'ENCERRAR' && (
          <FormAlert tone="warning">O encerramento é irreversível: a empresa fica somente leitura.</FormAlert>
        )}
        <FormField name="justificativa" label="Justificativa" required>
          {f => <Textarea {...f} rows={3} maxLength={1000} placeholder="Motivo da mudança de situação" />}
        </FormField>
      </Form>
    </AppModal>
  );
};

// ─── Cadastro (EMP-01) e edição (EMP-02) ───────────────────────────────────────

const obrigatorio = (campo: string) => `O campo ${campo} é obrigatório.`;
const maximo = (campo: string, n: number) => `O campo ${campo} permite no máximo ${n} caracteres.`;

function empresaSchema(cnpjEditavel: boolean) {
  return z.object({
    code: z.string().trim().min(1, obrigatorio('Código da Empresa')).max(10, maximo('Código da Empresa', 10))
      .regex(/^[A-Za-z0-9]*$/, 'O campo Código da Empresa aceita apenas letras e números.'),
    name: z.string().trim().min(1, obrigatorio('Nome da Empresa')).max(255, maximo('Nome da Empresa', 255)),
    razao_social: z.string().trim().min(1, obrigatorio('Razão Social')).max(255, maximo('Razão Social', 255)),
    cnpj: cnpjEditavel
      ? z.string().refine(v => normalizeCNPJ(v).length > 0, obrigatorio('CNPJ'))
        .refine(v => /^[A-Z0-9]{12}\d{2}$/.test(normalizeCNPJ(v)), 'O CNPJ informado é inválido.')
      : z.string(),
    descricao: z.string().max(1000, maximo('Descrição', 1000)),
    data_inicio_vigencia: z.string().min(1, obrigatorio('Data de Início de Vigência')),
    data_fim_vigencia: z.string(),
    administrador_user_id: z.string(),
  }).refine(v => !v.data_fim_vigencia || !v.data_inicio_vigencia || v.data_fim_vigencia >= v.data_inicio_vigencia, {
    path: ['data_fim_vigencia'],
    message: 'A data de fim de vigência deve ser maior ou igual à data de início.',
  });
}

type EmpresaFormValues = z.input<ReturnType<typeof empresaSchema>>;

export const EmpresaFormDrawer: React.FC<{
  open: boolean;
  empresa: Empresa | null;
  onClose: () => void;
  onSaved: (empresa: Empresa, created: boolean) => void | Promise<void>;
  onReload: (id: number) => void;
}> = ({ open, empresa, onClose, onSaved, onReload }) => (
  // Remonta a cada empresa: o esquema depende do CNPJ editável.
  <EmpresaForm key={`${open}-${empresa?.id ?? 'nova'}-${empresa?.version ?? 0}`} open={open} empresa={empresa} onClose={onClose} onSaved={onSaved}
    onReload={onReload} />
);

const EmpresaForm: React.FC<{
  open: boolean;
  empresa: Empresa | null;
  onClose: () => void;
  onSaved: (empresa: Empresa, created: boolean) => void | Promise<void>;
  onReload: (id: number) => void;
}> = ({ open, empresa, onClose, onSaved, onReload }) => {
  const editing = empresa !== null;
  const cnpjEditavel = !editing || empresa.cnpj_editavel;
  const codigoEditavel = !editing || empresa.codigo_editavel;
  const defaults: EmpresaFormValues = {
    code: empresa?.code ?? '',
    name: empresa?.name ?? '',
    razao_social: empresa?.razao_social ?? '',
    cnpj: empresa?.cnpj ? maskCNPJ(empresa.cnpj) : '',
    descricao: empresa?.descricao ?? '',
    // Empresa convertida ainda sem início de vigência: a data de cadastro da BU (a mesma regra da conversão).
    data_inicio_vigencia: toDateInputValue(empresa?.data_inicio_vigencia ?? empresa?.created_at ?? null),
    data_fim_vigencia: toDateInputValue(empresa?.data_fim_vigencia ?? null),
    administrador_user_id: empresa?.administrador_user_id ? String(empresa.administrador_user_id) : '',
  };
  const form = useZodForm(empresaSchema(cnpjEditavel), { defaultValues: defaults });

  const onSubmit = async (values: EmpresaFormValues) => {
    const payload: EmpresaPayload = {
      code: values.code.trim().toUpperCase(),
      name: values.name.trim(),
      razao_social: values.razao_social.trim(),
      cnpj: cnpjEditavel ? normalizeCNPJ(values.cnpj) : empresa?.cnpj ?? null,
      descricao: values.descricao.trim() || null,
      data_inicio_vigencia: values.data_inicio_vigencia,
      data_fim_vigencia: values.data_fim_vigencia || null,
      administrador_user_id: values.administrador_user_id ? Number(values.administrador_user_id) : null,
      ...(editing ? { version: empresa.version } : {}),
    };
    try {
      const res = editing ? await empresasService.update(empresa.id, payload) : await empresasService.create(payload);
      notify.success(editing ? 'Empresa atualizada com sucesso.' : 'Empresa cadastrada com sucesso.');
      await onSaved(res.data.data, !editing);
    } catch (err) {
      const apiError = applyApiErrors(form, err, 'Erro ao salvar a empresa.');
      if (editing) offerReloadOnConflict(apiError, () => onReload(empresa.id));
    }
  };

  return (
    <AppDrawer
      open={open}
      onClose={onClose}
      title={editing ? `Editar empresa ${empresa.code}` : 'Nova empresa'}
      size="md"
      isDirty={form.formState.isDirty}
      footer={
        <>
          <DialogCancelButton />
          <Button type="submit" form="form-empresa" loading={form.formState.isSubmitting} loadingText="Salvando...">
            {editing ? 'Salvar alterações' : 'Cadastrar empresa'}
          </Button>
        </>
      }
    >
      <Form form={form} onSubmit={onSubmit} id="form-empresa" className="flex flex-col gap-4">
        <FormErrorSummary />
        <FormRootError />
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <FormField
            name="code"
            label="Código da Empresa"
            required
            description={codigoEditavel ? 'Até 10 letras ou números; gravado em maiúsculas.' : 'O código não pode ser alterado: já existem registros vinculados.'}
          >
            {f => <Input {...f} maxLength={20} disabled={!codigoEditavel} autoCapitalize="characters" spellCheck={false} />}
          </FormField>
          <FormField name="name" label="Nome da Empresa" required>
            {f => <Input {...f} maxLength={255} />}
          </FormField>
        </div>
        <FormField name="razao_social" label="Razão Social" required>
          {f => <Input {...f} maxLength={255} />}
        </FormField>
        <FormField
          name="cnpj"
          label="CNPJ"
          required={cnpjEditavel}
          description={cnpjEditavel ? 'Numérico ou alfanumérico. Depois de gravado, o CNPJ não muda.' : 'Depois de gravado, o CNPJ não muda.'}
        >
          {f => (
            <Input
              {...f}
              onChange={e => f.onChange(maskCNPJ(e.target.value))}
              disabled={!cnpjEditavel}
              maxLength={18}
              autoCapitalize="characters"
              spellCheck={false}
              placeholder="00.000.000/0000-00"
            />
          )}
        </FormField>
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <FormField name="data_inicio_vigencia" label="Data de Início de Vigência" required>
            {f => <Input {...f} type="date" />}
          </FormField>
          <FormField name="data_fim_vigencia" label="Data de Fim de Vigência" description="Vazia = indeterminada. Só informativa.">
            {f => <Input {...f} type="date" />}
          </FormField>
        </div>
        <FormField name="administrador_user_id" label="Administrador da Empresa" description="Só informativo: não concede permissão.">
          {f => (
            <AsyncSelect
              ref={f.ref}
              value={f.value}
              onChange={f.onChange}
              onBlur={f.onBlur}
              fetcher={empresasService.buscarUsuarios}
              initialLabel={empresa?.administrador_nome ?? undefined}
              placeholder="Selecione o usuário"
            />
          )}
        </FormField>
        <FormField name="descricao" label="Descrição">
          {f => <Textarea {...f} rows={3} maxLength={1000} />}
        </FormField>
        {editing && (
          <p className="text-xs text-slate-600">A situação muda só por "Alterar situação", no detalhe da empresa.</p>
        )}
      </Form>
    </AppDrawer>
  );
};

// ─── Conversão das Business Units (EMP-05) ─────────────────────────────────────

const ConversaoBusinessUnits: React.FC<{ reloadKey: number; onCorrigir: (id: number) => void; onConverted: () => void }> = ({
  reloadKey, onCorrigir, onConverted,
}) => {
  const [codigo, setCodigo] = useState<CodigoRelatorio | null>(null);
  const [pendencias, setPendencias] = useState<PendenciaCadastro[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [confirmOpen, setConfirmOpen] = useState(false);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const [c, p] = await Promise.all([empresasService.relatorioCodigo(), empresasService.relatorioPendencias()]);
      setCodigo(c.data.data);
      setPendencias(p.data.data);
    } catch (err) {
      setError(toApiError(err, 'Não foi possível carregar os relatórios.').message);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => { void load(); }, [load, reloadKey]);

  const converter = async () => {
    try {
      const res = await empresasService.converter();
      notify.success(`Conversão das Business Units executada: ${res.data.data.empresas_convertidas} empresa(s) convertida(s).`);
      setConfirmOpen(false);
      onConverted();
      await load();
    } catch (err) {
      setConfirmOpen(false);
      notify.error(toApiError(err, 'Erro ao executar a conversão das Business Units.').message);
      await load();
    }
  };

  if (error) return <ErrorState title="Não foi possível carregar os relatórios." description={error} onRetry={() => void load()} retrying={loading} />;
  if (!codigo) return <p role="status" className="text-sm text-slate-600">Carregando...</p>;

  const bloqueada = codigo.itens.length > 0;
  const codigoColumns: DataTableColumn<CodigoRelatorio['itens'][number]>[] = [
    { id: 'code', header: 'Código', cell: i => <span className="font-mono font-semibold">{i.code}</span> },
    { id: 'name', header: 'Nome', cell: i => i.name },
    { id: 'motivos', header: 'Motivo', cell: i => i.descricao_motivos.join('; ') },
    {
      id: 'acoes', header: 'Ações', actions: true,
      cell: i => <Button variant="ghost" size="sm" aria-label={`Corrigir o código da empresa ${i.name}`} onClick={() => onCorrigir(i.id)}>Corrigir</Button>,
    },
  ];
  const pendenciaColumns: DataTableColumn<PendenciaCadastro>[] = [
    { id: 'code', header: 'Código', cell: p => <span className="font-mono font-semibold">{p.code}</span> },
    { id: 'name', header: 'Nome', cell: p => p.name },
    { id: 'status', header: 'Situação', cell: p => <StatusBadge domain="empresa" status={p.status} /> },
    { id: 'pendencias', header: 'Pendências', cell: p => p.pendencias.join('; ') },
    {
      id: 'acoes', header: 'Ações', actions: true,
      cell: p => <Button variant="ghost" size="sm" aria-label={`Completar o cadastro da empresa ${p.name}`} onClick={() => onCorrigir(p.id)}>Completar</Button>,
    },
  ];

  return (
    <div className="space-y-6">
      <section aria-labelledby="conversao-situacao" className="space-y-3 rounded-xl border border-slate-200 bg-white p-5">
        <h2 id="conversao-situacao" className="text-lg font-semibold text-slate-900">Situação da conversão</h2>
        {codigo.conversao_executada ? (
          <p className="text-sm text-slate-700">Conversão executada em {codigo.conversao_executada_em ? formatDateTime(codigo.conversao_executada_em) : '—'}.</p>
        ) : bloqueada ? (
          <FormAlert>
            A conversão não roda enquanto houver códigos no relatório de tamanhos e formatos. Corrija cada código na edição da empresa e execute a conversão.
          </FormAlert>
        ) : (
          <div className="flex flex-wrap items-center gap-3">
            <p className="text-sm text-slate-700">O relatório de tamanhos e formatos do código está vazio: a conversão pode ser executada.</p>
            <Button onClick={() => setConfirmOpen(true)}>Executar conversão</Button>
          </div>
        )}
      </section>

      {!codigo.conversao_executada && (
        <section aria-labelledby="conversao-codigos" className="space-y-3">
          <h2 id="conversao-codigos" className="text-lg font-semibold text-slate-900">Relatório de tamanhos e formatos do código</h2>
          <DataTable
            caption="Códigos fora do padrão"
            data={codigo.itens}
            columns={codigoColumns}
            getRowId={i => String(i.id)}
            emptyState={<EmptyState compact title="Nenhum código fora do padrão." />}
          />
        </section>
      )}

      <section aria-labelledby="conversao-pendencias" className="space-y-3">
        <h2 id="conversao-pendencias" className="text-lg font-semibold text-slate-900">Relatório de pendências do cadastro</h2>
        <p className="text-sm text-slate-600">Empresas sem Razão Social ou sem CNPJ. Continuam Ativas; completar na edição.</p>
        <DataTable
          caption="Pendências do cadastro"
          data={pendencias}
          columns={pendenciaColumns}
          getRowId={p => String(p.id)}
          emptyState={<EmptyState compact title="Nenhuma pendência no cadastro." />}
        />
      </section>

      <ConfirmDialog
        open={confirmOpen}
        title="Executar conversão"
        confirmLabel="Executar conversão"
        message="As Business Units serão convertidas em empresas."
        description="Código em maiúsculas e início da vigência pela data de cadastro da BU. Razão Social e CNPJ continuam vazios até o cadastro ser completado."
        onConfirm={converter}
        onCancel={() => setConfirmOpen(false)}
      />
    </div>
  );
};
