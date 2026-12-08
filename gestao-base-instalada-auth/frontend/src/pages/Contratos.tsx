import React, { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { Ban, BookOpen, Building2, Pencil, Plus } from 'lucide-react';
import { z } from 'zod';
import { useAuth } from '../context/AuthContext';
import { AppDrawer } from '../components/AppDrawer';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { FavoritePageButton } from '../components/FavoritePageButton';
import { SearchableSelect, type SearchableSelectOption } from '../components/SearchableSelect';
import {
  Badge,
  Button,
  DataTable,
  DateRangeFilter,
  DialogCancelButton,
  EmptyState,
  ErrorState,
  Field,
  FilterBar,
  Form,
  FormErrorSummary,
  FormField,
  FormRootError,
  IconButton,
  Input,
  PageHeader,
  Pagination,
  Select,
  StatusBadge,
  Textarea,
  notify,
  useZodForm,
  type DataTableColumn,
  type DateRange,
  applyApiErrors,
} from '../components/ui';
import { contratosService } from '../services/contratosService';
import type { Contrato, CreateContratoPayload, UpdateContratoPayload } from '../services/contratosService';
import { projetosService } from '../services/projetosService';
import type { Projeto } from '../services/projetosService';
import { enumLabel, enumOptions, statusOptions, TIPO_CONTRATO_LABELS } from '../utils/enumLabels';
import { formatDate, pluralize, toDateInputValue } from '../utils/format';
import { useDebouncedValue } from '../hooks/useDebouncedValue';
import { useRestorableState, useUpdateEffect } from '../hooks/useRestorableState';
import { ExportButton } from '../components/ExportButton';
import { offerReloadOnConflict, useRecordVersion } from '../hooks/useRecordVersion';

// ─── permissões ───────────────────────────────────────────────────────────────

function useModulePermission(moduleName: string) {
  const { permissions } = useAuth();
  const perm = permissions.find((p) => p.module_name === moduleName);
  return {
    canRead: perm?.can_read ?? false,
    canCreate: perm?.can_create ?? false,
    canUpdate: perm?.can_update ?? false,
    canDelete: perm?.can_delete ?? false,
  };
}

// ─── formulário ───────────────────────────────────────────────────────────────

const STATUSES = ['ATIVO', 'INATIVO', 'ENCERRADO', 'CANCELADO'];
const TIPOS = ['CONTRATO', 'ADITIVO'];
const STATUS_OPTIONS = statusOptions('contrato', STATUSES);
const TIPO_OPTIONS = enumOptions(TIPO_CONTRATO_LABELS, TIPOS);
/** Bloco B11 (ABI-13): o filtro "Aditivo sem Contrato pai" fica no próprio filtro de Tipo. */
const TIPO_SEM_PAI = 'ADITIVO_SEM_PAI';
const TIPO_FILTER_OPTIONS = [...TIPO_OPTIONS, { value: TIPO_SEM_PAI, label: 'Aditivo sem Contrato pai' }];
const filtroDoTipo = (tipo: string) => tipo === TIPO_SEM_PAI
  ? { tipo: 'ADITIVO', sem_contrato_pai: true as const }
  : { tipo: tipo || undefined };
const FORM_ID = 'form-contrato';
const EMPTY = '—';

const contratoSchema = z
  .object({
    projeto_id: z.string().min(1, 'Projeto é obrigatório.'),
    // Bloco B10 (ABI-12): até 50 caracteres, único no Projeto sem diferença entre maiúsculas e minúsculas (conferido no servidor).
    numero_contrato: z.string().trim().min(1, 'Número do contrato é obrigatório.').max(50, 'Número do Contrato permite no máximo 50 caracteres.'),
    tipo: z.string().min(1, 'Tipo é obrigatório.'),
    contrato_pai_id: z.string(),
    descricao: z.string(),
    data_inicio: z.string(),
    data_fim: z.string(),
    status: z.string(),
  })
  .refine(v => !v.data_inicio || !v.data_fim || v.data_fim >= v.data_inicio, {
    message: 'Data de fim deve ser maior ou igual à data de início.',
    path: ['data_fim'],
    // Valida as datas mesmo quando outros campos têm erro: todos os erros de uma vez (UX-015).
    when: payload => {
      const v = payload.value as { data_inicio?: unknown; data_fim?: unknown } | undefined;
      return typeof v?.data_inicio === 'string' && typeof v?.data_fim === 'string';
    },
  })
  // Bloco B11 (ABI-13): o Aditivo pertence a um Contrato pai do mesmo Projeto (conferido também no servidor).
  .refine(v => v.tipo !== 'ADITIVO' || !!v.contrato_pai_id, {
    message: 'Contrato pai é obrigatório para o Aditivo.',
    path: ['contrato_pai_id'],
    when: payload => {
      const v = payload.value as { tipo?: unknown; contrato_pai_id?: unknown } | undefined;
      return typeof v?.tipo === 'string' && typeof v?.contrato_pai_id === 'string';
    },
  });

type ContratoFormValues = z.input<typeof contratoSchema>;

const emptyValues: ContratoFormValues = {
  projeto_id: '',
  numero_contrato: '',
  tipo: 'CONTRATO',
  contrato_pai_id: '',
  descricao: '',
  data_inicio: '',
  data_fim: '',
  status: 'ATIVO',
};

function apiErrorMessage(err: unknown): string | undefined {
  const message = (err as { response?: { data?: { error?: unknown } } })?.response?.data?.error;
  return typeof message === 'string' && message ? message : undefined;
}

// ─── tela ─────────────────────────────────────────────────────────────────────

export const Contratos: React.FC = () => {
  const { activeBU, activeProject } = useAuth();
  const perm = useModulePermission('contratos');
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();

  const [items, setItems] = useState<Contrato[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useRestorableState('contratos', 'page', 1);
  const pageSize = 10;

  const [search, setSearch] = useRestorableState('contratos', 'search', '');
  const debouncedSearch = useDebouncedValue(search.trim());
  const [filterStatus, setFilterStatus] = useRestorableState('contratos', 'filterStatus', '');
  const [filterTipo, setFilterTipo] = useRestorableState('contratos', 'filterTipo', '');
  const [filterProjetoId, setFilterProjetoId] = useRestorableState('contratos', 'filterProjetoId', '');
  // Atalho "Ver os contratos do projeto" (Projetos, PRJ-05): a tela abre filtrada pelo projeto da URL.
  const projetoDaUrl = searchParams.get('projeto_id');
  useEffect(() => {
    if (projetoDaUrl && /^\d+$/.test(projetoDaUrl)) setFilterProjetoId(projetoDaUrl);
  }, [projetoDaUrl]);
  const [filterPeriodo, setFilterPeriodo] = useRestorableState<DateRange>('contratos', 'filterPeriodo', { from: '', to: '' });

  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const requestRef = useRef(0);

  const [projetos, setProjetos] = useState<Projeto[]>([]);

  const [drawerOpen, setDrawerOpen] = useState(false);
  const [editingId, setEditingId] = useState<number | null>(null);
  const recordVersion = useRecordVersion();
  const [confirmTarget, setConfirmTarget] = useState<Contrato | null>(null);
  // Bloco B11 (ABI-13): o Contrato em edição (tipo travado, Contrato pai e aviso do Aditivo antigo) e as opções de Contrato pai.
  const [editando, setEditando] = useState<Contrato | null>(null);
  const [opcoesPai, setOpcoesPai] = useState<SearchableSelectOption[]>([]);
  const [loadingOpcoesPai, setLoadingOpcoesPai] = useState(false);

  const form = useZodForm(contratoSchema, { defaultValues: emptyValues });
  const { isDirty, isSubmitting } = form.formState;

  const buId = activeBU?.business_unit_id;
  // AJ-CTR-02 (bloco B09): a tela segue o Projeto ativo — o servidor lista só os Contratos dele, o filtro "Projeto" mostra só ele (desabilitado) e o
  // cadastro o assume. Com "Todos os Projetos", os Projetos da abrangência, como antes.
  const projetoAtivoId = activeProject ? String(activeProject.id) : '';
  const projetoAtivoOptions = activeProject ? [{ value: projetoAtivoId, label: `${activeProject.codigo} — ${activeProject.nome}` }] : null;
  const filtroProjetoId = projetoAtivoId || filterProjetoId;

  const loadProjetos = useCallback(async () => {
    if (!buId) return;
    // Com Projeto ativo, a única opção é ele (sem consultar a lista de Projetos).
    if (projetoAtivoId) { setProjetos([]); return; }
    try {
      // Todas as situações (o filtro também mostra os projetos Inativos, Bloqueados, Encerrados...); o formulário oferece só os Ativos.
      const res = await projetosService.list({ pageSize: 100 });
      const result = res.data?.data;
      setProjetos(result?.data ?? []);
    } catch {
      setProjetos([]);
    }
  }, [buId, projetoAtivoId]);

  const loadContratos = useCallback(async () => {
    if (!buId) return;
    // Só a resposta da última consulta é exibida (UX-031).
    const requestId = ++requestRef.current;
    setLoading(true);
    setError(null);
    try {
      const res = await contratosService.list({
        page,
        pageSize,
        search: debouncedSearch || undefined,
        status: filterStatus || undefined,
        ...filtroDoTipo(filterTipo),
        projeto_id: filtroProjetoId ? Number(filtroProjetoId) : undefined,
        data_inicio: filterPeriodo.from || undefined,
        data_fim: filterPeriodo.to || undefined
      });
      if (requestId !== requestRef.current) return;
      const result = res.data?.data;
      setItems(result?.data ?? []);
      setTotal(result?.total ?? 0);
    } catch (err) {
      if (requestId !== requestRef.current) return;
      setError(apiErrorMessage(err) ?? 'Verifique sua conexão e tente novamente.');
    } finally {
      if (requestId === requestRef.current) setLoading(false);
    }
  }, [buId, page, debouncedSearch, filterStatus, filterTipo, filtroProjetoId, filterPeriodo.from, filterPeriodo.to]);

  useUpdateEffect(() => {
    setPage(1);
  }, [buId, debouncedSearch, filterStatus, filterTipo, filtroProjetoId, filterPeriodo.from, filterPeriodo.to]);

  useEffect(() => { loadContratos(); }, [loadContratos]);
  useEffect(() => { loadProjetos(); }, [loadProjetos]);

  // O Projeto ativo não é um filtro que se limpa: é o contexto da sessão (troca em "Trocar empresa ou Projeto").
  // "Mais filtros": Tipo, Projeto e o período (a busca e o Status ficam à vista).
  const moreCount = [filterTipo, !projetoAtivoId && filterProjetoId, filterPeriodo.from || filterPeriodo.to].filter(Boolean).length;
  const hasFilters = !!(search.trim() || filterStatus || moreCount > 0);

  const clearFilters = () => {
    setSearch('');
    setFilterStatus('');
    setFilterTipo('');
    setFilterProjetoId('');
    setFilterPeriodo({ from: '', to: '' });
  };

  // ─── drawer ────────────────────────────────────────────────────────────────

  const abrirInclusao = (inicial: Partial<ContratoFormValues> = {}) => {
    setEditingId(null);
    setEditando(null);
    // AJ-CTR-02: com Projeto ativo, o Contrato novo nasce nele (o campo fica fixo).
    form.reset({ ...emptyValues, ...inicial, projeto_id: projetoAtivoId || inicial.projeto_id || '' });
    setDrawerOpen(true);
  };
  const openCreate = () => abrirInclusao();

  // Atalho das Ações Rápidas (?action=new) abre o formulário de criação. Bloco B14 (ABI-03): o link da prévia da Solicitação do OE traz os dados
  // recebidos (?action=new&numero_contrato=...&tipo=...&projeto_id=...) e o formulário abre preenchido.
  useEffect(() => {
    if (searchParams.get('action') !== 'new' || !perm.canCreate) return;
    const inicial = Object.fromEntries((['projeto_id', 'numero_contrato', 'tipo', 'contrato_pai_id', 'descricao', 'data_inicio', 'data_fim'] as const)
      .map(c => [c, searchParams.get(c) ?? ''] as const).filter(([, v]) => v !== '')) as Partial<ContratoFormValues>;
    abrirInclusao(inicial);
  }, []);

  const openEdit = (item: Contrato) => {
    setEditingId(item.id);
    setEditando(item);
    recordVersion.clear();
    Promise.resolve().then(() => contratosService.getById(item.id)).then(res => {
      const detalhe = res?.data?.data as Contrato | undefined;
      recordVersion.remember(detalhe);
      // O detalhe diz se o tipo e o Contrato pai estão travados (há ciclo, Vínculo de Cliente ou Aditivo ligado).
      if (detalhe) setEditando(atual => (atual?.id === detalhe.id ? { ...atual, ...detalhe } : atual));
    }).catch(() => undefined);
    form.reset({
      projeto_id: String(item.projeto_id),
      numero_contrato: item.numero_contrato,
      tipo: item.tipo,
      contrato_pai_id: item.contrato_pai_id ? String(item.contrato_pai_id) : '',
      descricao: item.descricao ?? '',
      data_inicio: toDateInputValue(item.data_inicio),
      data_fim: toDateInputValue(item.data_fim),
      status: item.status
    });
    setDrawerOpen(true);
  };

  const closeDrawer = () => {
    setDrawerOpen(false);
    setEditingId(null);
    setEditando(null);
  };

  // Bloco B11 (ABI-13): as opções de Contrato pai (Contratos do tipo Contrato do Projeto, não Cancelados) quando o tipo é Aditivo.
  const tipoForm = form.watch('tipo');
  const projetoForm = form.watch('projeto_id');
  const paiAtualId = editando?.contrato_pai_id ?? null;
  const paiAtualNumero = editando?.numero_contrato_pai ?? null;
  useEffect(() => {
    if (!drawerOpen || tipoForm !== 'ADITIVO' || !projetoForm) { setOpcoesPai([]); return; }
    let cancelled = false;
    setLoadingOpcoesPai(true);
    Promise.resolve()
      .then(() => contratosService.opcoesContratoPai(Number(projetoForm), editingId ?? undefined))
      .then(res => {
        if (cancelled) return;
        const opts: SearchableSelectOption[] = (res?.data?.data ?? []).map(o => ({
          value: String(o.id),
          label: o.status === 'ATIVO' ? o.numero_contrato : `${o.numero_contrato} (${o.status.toLowerCase()})`,
        }));
        // O Contrato pai atual continua na lista para o rótulo, mesmo que não seja mais uma opção.
        if (paiAtualId && !opts.some(o => o.value === String(paiAtualId))) {
          opts.unshift({ value: String(paiAtualId), label: paiAtualNumero ?? `#${paiAtualId}` });
        }
        setOpcoesPai(opts);
      })
      .catch(() => { if (!cancelled) setOpcoesPai([]); })
      .finally(() => { if (!cancelled) setLoadingOpcoesPai(false); });
    return () => { cancelled = true; };
  }, [drawerOpen, tipoForm, projetoForm, editingId, paiAtualId, paiAtualNumero]);

  const onSubmit = async (values: z.output<typeof contratoSchema>) => {
    const payload: CreateContratoPayload & UpdateContratoPayload = {
      projeto_id: Number(values.projeto_id),
      numero_contrato: values.numero_contrato.trim(),
      tipo: values.tipo,
      contrato_pai_id: values.tipo === 'ADITIVO' && values.contrato_pai_id ? Number(values.contrato_pai_id) : null,
      descricao: values.descricao.trim() || undefined,
      data_inicio: values.data_inicio || undefined,
      data_fim: values.data_fim || undefined,
      status: values.status
    };
    try {
      if (editingId) {
        await contratosService.update(editingId, { ...payload, ...recordVersion.payload() } as typeof payload);
        notify.success('Contrato atualizado com sucesso.');
      } else {
        await contratosService.create(payload);
        notify.success('Contrato criado com sucesso.');
      }
      closeDrawer();
      loadContratos();
    } catch (err) {
      const apiError = applyApiErrors(form, err, 'Não foi possível salvar o contrato.');
      if (editingId) {
        const id = editingId;
        offerReloadOnConflict(apiError, () => void contratosService.getById(id).then(res => openEdit(res.data?.data as Contrato)));
      }
    }
  };

  // ─── cancelamento (o contrato sai da lista; não há como reativar) ────────

  const confirmCancel = async () => {
    if (!confirmTarget) return;
    try {
      await contratosService.delete(confirmTarget.id);
      notify.success('Contrato cancelado.');
      loadContratos();
    } catch (err) {
      notify.error(apiErrorMessage(err) ?? 'Não foi possível cancelar o contrato.');
    } finally {
      setConfirmTarget(null);
    }
  };

  // ─── render ────────────────────────────────────────────────────────────────

  if (!buId) {
    return (
      <EmptyState
        icon={<Building2 className="h-6 w-6" />}
        title="Nenhuma empresa ativa"
        description="Selecione a empresa em “Trocar empresa ou Projeto” para acessar o módulo de Contratos."
        className="rounded-xl border border-dashed border-slate-300 bg-white"
      />
    );
  }

  const totalPages = Math.max(1, Math.ceil(total / pageSize));
  const dossiePath = (c: Contrato) => `/contratos/${c.id}/dossie`;
  // O filtro "Projeto" mostra só os Projetos do contexto (AJ-CTR-02): o Projeto ativo ou, com "Todos os Projetos", os da abrangência.
  const projetoOptions = projetoAtivoOptions ?? projetos.map(p => ({ value: String(p.id), label: `${p.codigo_projeto} — ${p.nome_projeto}` }));
  // Contrato novo só em Projeto Ativo ("Projeto aceita inclusão", PRJ-03); na edição, o projeto atual continua na lista.
  const projetoAtualId = form.watch('projeto_id');
  const projetoOptionsFormulario = projetoAtivoOptions ?? projetos
    .filter(p => p.status === 'ATIVO' || String(p.id) === projetoAtualId)
    .map(p => ({ value: String(p.id), label: `${p.codigo_projeto} — ${p.nome_projeto}` }));

  // Mesma condição para o cabeçalho e as células da coluna "Ações" (UX-034).
  const showActions = perm.canRead || perm.canUpdate || perm.canDelete;

  const columns: DataTableColumn<Contrato>[] = [
    {
      id: 'numero',
      header: 'Número',
      cell: c => perm.canRead ? (
        <Link
          to={dossiePath(c)}
          title={c.numero_contrato}
          onClick={e => e.stopPropagation()}
          className="block max-w-[12rem] truncate font-mono text-sm font-medium text-slate-900 underline-offset-2 hover:text-primary hover:underline"
        >
          {c.numero_contrato}
        </Link>
      ) : (
        <span className="block max-w-[12rem] truncate font-mono text-sm font-medium text-slate-900" title={c.numero_contrato}>
          {c.numero_contrato}
        </span>
      ),
    },
    {
      id: 'tipo',
      header: 'Tipo',
      // Bloco B11 (ABI-13): o Aditivo mostra o Contrato pai; o Aditivo antigo sem Contrato pai, o aviso.
      cell: c => (
        <span className="text-slate-700">
          {enumLabel(TIPO_CONTRATO_LABELS, c.tipo)}
          {c.tipo === 'ADITIVO' && (c.numero_contrato_pai
            ? <span className="block text-xs text-slate-600">de {c.numero_contrato_pai}</span>
            : <span className="block" title={c.aviso ?? undefined}><Badge tone="warning">Sem Contrato pai</Badge></span>)}
        </span>
      ),
    },
    {
      id: 'projeto',
      header: 'Projeto',
      cell: c => {
        const full = [c.projeto_codigo, c.projeto_nome].filter(Boolean).join(' — ');
        return (
          <span className="block max-w-[20rem] truncate" title={full || undefined}>
            {c.projeto_codigo && <span className="font-mono text-xs text-slate-600">{c.projeto_codigo}</span>}
            {c.projeto_nome && <span className="ml-1.5 text-slate-800">{c.projeto_nome}</span>}
            {!full && EMPTY}
          </span>
        );
      },
    },
    {
      id: 'inicio',
      header: 'Início',
      cell: c => <span className="whitespace-nowrap tabular-nums text-slate-700">{formatDate(c.data_inicio)}</span>,
    },
    {
      id: 'fim',
      header: 'Fim',
      cell: c => <span className="whitespace-nowrap tabular-nums text-slate-700">{formatDate(c.data_fim)}</span>,
    },
    {
      id: 'status',
      header: 'Status',
      cell: c => <StatusBadge domain="contrato" status={c.status} />,
    },
  ];

  if (showActions) {
    columns.push({
      id: 'acoes',
      header: 'Ações',
      actions: true,
      cell: c => (
        <>
          {perm.canRead && (
            <IconButton
              label={`Ver dossiê do contrato ${c.numero_contrato}`}
              icon={<BookOpen />}
              onClick={() => navigate(dossiePath(c))}
            />
          )}
          {perm.canUpdate && (
            <IconButton label={`Editar contrato ${c.numero_contrato}`} icon={<Pencil />} onClick={() => openEdit(c)} />
          )}
          {perm.canDelete && (
            <IconButton
              label={`Cancelar contrato ${c.numero_contrato}`}
              icon={<Ban />}
              onClick={() => setConfirmTarget(c)}
              className={perm.canRead || perm.canUpdate ? 'ml-2' : undefined}
            />
          )}
        </>
      ),
    });
  }

  // A linha inteira abre o dossiê (UX-045): clique ou Enter. O DataTable ignora o
  // clique com seleção de texto, modificadores ou em controles da linha; o link do
  // número continua sendo o caminho para abrir em nova aba.
  const handleRowClick = perm.canRead ? (c: Contrato) => navigate(dossiePath(c)) : undefined;

  const emptyState = (
    <EmptyState
      compact
      title="Nenhum contrato encontrado para os filtros aplicados."
      action={hasFilters && <Button variant="secondary" onClick={clearFilters}>Limpar filtros</Button>}
    />
  );

  return (
    <div className="space-y-6">
      <ConfirmDialog
        open={confirmTarget !== null}
        variant="destructive"
        title="Cancelar contrato"
        confirmLabel="Cancelar contrato"
        message={`O contrato "${confirmTarget?.numero_contrato ?? ''}" será cancelado e deixará de aparecer na lista.`}
        description="Os Vínculos de Cliente Ativos com o contrato são encerrados na mesma operação (os vínculos da loja só com o Projeto continuam)."
        consequence="final"
        onConfirm={confirmCancel}
        onCancel={() => setConfirmTarget(null)}
      />

      <PageHeader
        title="Contratos e aditivos"
        description={activeProject
          ? `Contratos e aditivos do Projeto ativo ${activeProject.codigo} — ${activeProject.nome}.`
          : 'Contratos e aditivos dos Projetos da sua abrangência na empresa ativa.'}
        meta={<FavoritePageButton moduleName="contratos" favoriteKey="contratos" label="Contratos" route="/contratos" icon="file-text" />}
        actions={perm.canCreate && (
          <Button leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />} onClick={openCreate}>
            Novo contrato
          </Button>
        )}
      />

      {/* Filtros: busca única + Status; o resto em "Mais filtros" (padrão global de filtros). O período ocupa duas colunas e quebra de linha
          quando falta espaço (UX-022). */}
      <FilterBar
        restoreKey="contratos"
        search={{
          label: 'Buscar contratos',
          value: search,
          onChange: setSearch,
          placeholder: 'Número do contrato ou do contrato pai, descrição, código ou nome do Projeto...',
        }}
        primary={(
          <Field label="Status">
            <Select
              placeholder="Todos os status"
              options={STATUS_OPTIONS}
              value={filterStatus}
              onChange={e => setFilterStatus(e.target.value)}
            />
          </Field>
        )}
        moreCount={moreCount}
        hasFilters={hasFilters}
        onClear={clearFilters}
      >
        <Field label="Tipo">
          <Select
            placeholder="Todos os tipos"
            options={TIPO_FILTER_OPTIONS}
            value={filterTipo}
            onChange={e => setFilterTipo(e.target.value)}
          />
        </Field>

        <Field
          label="Projeto"
          description={activeProject ? 'Projeto ativo da sessão. Para ver outro, use “Trocar empresa ou Projeto”.' : undefined}
        >
          <SearchableSelect
            options={projetoOptions}
            value={filtroProjetoId}
            onChange={setFilterProjetoId}
            disabled={!!activeProject}
            placeholder="Todos os projetos"
            emptyLabel="Todos os projetos"
          />
        </Field>

        <DateRangeFilter
          legend="Período do contrato"
          hideLegend
          value={filterPeriodo}
          onChange={setFilterPeriodo}
          className="sm:col-span-2"
        />
      </FilterBar>

      <p role="status" className="sr-only">
        {loading ? 'Carregando contratos...' : error ? '' : pluralize(total, 'contrato encontrado', 'contratos encontrados')}
      </p>

      {error ? (
        <ErrorState
          title="Não foi possível carregar contratos."
          description={error}
          onRetry={loadContratos}
          retrying={loading}
          className="rounded-xl border border-slate-200 bg-white"
        />
      ) : (
        <DataTable
          caption="Lista de contratos e aditivos"
          tableKey="contratos"
          toolbar={(
            <ExportButton
              url="/v1/contratos/export"
              fileName="contratos.xlsx"
              params={{ search: debouncedSearch || undefined, status: filterStatus || undefined, ...filtroDoTipo(filterTipo), projeto_id: filtroProjetoId || undefined, data_inicio: filterPeriodo.from || undefined, data_fim: filterPeriodo.to || undefined }}
            />
          )}
          data={items}
          columns={columns}
          getRowId={c => String(c.id)}
          loading={loading && items.length === 0}
          busy={loading && items.length > 0}
          emptyState={emptyState}
          onRowClick={handleRowClick}
        />
      )}

      <Pagination
        page={page}
        totalPages={totalPages}
        total={total}
        pageSize={pageSize}
        onPageChange={setPage}
        showGoTo
        itemLabel={{ singular: 'contrato', plural: 'contratos' }}
        aria-label="Paginação de contratos"
      />

      <AppDrawer
        open={drawerOpen}
        onClose={closeDrawer}
        title={editingId ? 'Editar contrato' : 'Novo contrato ou aditivo'}
        description="Preencha os dados do contrato."
        size="lg"
        isDirty={isDirty}
        footer={
          <>
            <DialogCancelButton />
            <Button type="submit" form={FORM_ID} loading={isSubmitting} loadingText="Salvando...">
              Salvar
            </Button>
          </>
        }
      >
        <Form form={form} onSubmit={onSubmit} id={FORM_ID} className="space-y-5">
          <FormErrorSummary />
          <FormRootError />

          <FormField
            name="projeto_id"
            label="Projeto"
            required
            description={activeProject ? 'O Projeto ativo da sessão (não muda).' : undefined}
          >
            {f => (
              <SearchableSelect
                portal
                ref={f.ref}
                name={f.name}
                value={f.value}
                onChange={f.onChange}
                onBlur={f.onBlur}
                options={projetoOptionsFormulario}
                disabled={!!activeProject}
                placeholder="Selecione um projeto"
                clearable={false}
                noResultsText="Nenhum projeto encontrado"
              />
            )}
          </FormField>

          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <FormField name="numero_contrato" label="Número do contrato" required description="Até 50 caracteres; único no Projeto (maiúsculas e minúsculas contam como iguais).">
              {f => <Input {...f} placeholder="Ex.: CTR-2026-001" />}
            </FormField>

            <FormField
              name="tipo"
              label="Tipo"
              required
              disabled={!!editando?.tipo_bloqueado}
              description={editando?.tipo_bloqueado ? 'Travado: há ciclo, Vínculo de Cliente ou Aditivo ligado a este registro.' : undefined}
            >
              {f => <Select {...f} options={TIPO_OPTIONS} onChange={e => { f.onChange(e); if (e.target.value !== 'ADITIVO') form.setValue('contrato_pai_id', ''); }} />}
            </FormField>
          </div>

          {tipoForm === 'ADITIVO' && (
            <FormField
              name="contrato_pai_id"
              label="Contrato pai"
              required
              // O primeiro preenchimento do Aditivo antigo é livre; depois, travado com ligações.
              disabled={!projetoForm || (!!editando?.tipo_bloqueado && !!editando?.contrato_pai_id)}
              description={!projetoForm
                ? 'Selecione o Projeto primeiro.'
                : editando && !editando.contrato_pai_id
                  ? 'Aditivo sem Contrato pai: ao informar, os ciclos que apontam para este Aditivo passam para o Contrato pai, com o Aditivo registrado no ciclo.'
                  : editando?.tipo_bloqueado
                    ? 'Travado: há ciclo, Vínculo de Cliente ou Aditivo ligado a este registro.'
                    : 'O Contrato do mesmo Projeto a que o Aditivo pertence. Os ciclos ficam no Contrato pai; o Aditivo identifica a entrada.'}
            >
              {f => (
                <SearchableSelect
                  portal
                  ref={f.ref}
                  name={f.name}
                  value={f.value}
                  onChange={f.onChange}
                  onBlur={f.onBlur}
                  options={opcoesPai}
                  loading={loadingOpcoesPai}
                  placeholder="Selecione o Contrato pai"
                  clearable={false}
                  noResultsText="Nenhum Contrato do tipo Contrato neste Projeto."
                />
              )}
            </FormField>
          )}

          <FormField name="descricao" label="Descrição" optional>
            {f => <Textarea {...f} rows={3} className="resize-none" />}
          </FormField>

          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <FormField name="data_inicio" label="Data de início" optional>
              {f => <Input {...f} type="date" />}
            </FormField>
            <FormField name="data_fim" label="Data de fim" optional>
              {f => <Input {...f} type="date" />}
            </FormField>
          </div>

          <FormField
            name="status"
            label="Status"
            description="Ao passar a Encerrado ou Cancelado, os Vínculos de Cliente Ativos com o contrato são encerrados na mesma gravação."
          >
            {f => <Select {...f} options={STATUS_OPTIONS} />}
          </FormField>
        </Form>
      </AppDrawer>
    </div>
  );
};
