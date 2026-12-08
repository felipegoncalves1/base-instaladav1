import React, { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { Archive, BookOpen, Building2, Pencil, Plus, Undo2 } from 'lucide-react';
import { z } from 'zod';
import { useAuth } from '../context/AuthContext';
import { AppDrawer } from '../components/AppDrawer';
import { AppModal } from '../components/AppModal';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { FavoritePageButton } from '../components/FavoritePageButton';
import { SearchableSelect } from '../components/SearchableSelect';
import type { SearchableSelectOption } from '../components/SearchableSelect';
import {
  Button,
  DataTable,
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
  applyApiErrors,
} from '../components/ui';
import { ativosService } from '../services/ativosService';
import { ATIVO_STATUSES, NUMERO_SERIE_MAX, normalizarNumeroSerie } from '../utils/ativos';
import type { Ativo, CreateAtivoPayload, UpdateAtivoPayload } from '../services/ativosService';
import { fabricantesService, tecnologiasService, tiposAtivoService, modelosAtivoService } from '../services/cadastrosService';
import type { SimpleItem, ModeloAtivo } from '../services/cadastrosService';
import { statusOptions } from '../utils/enumLabels';
import { pluralize } from '../utils/format';
import { useDebouncedValue } from '../hooks/useDebouncedValue';
import { useRestorableState, useUpdateEffect } from '../hooks/useRestorableState';
import { ExportButton } from '../components/ExportButton';
import { ImportarAtivosButton } from '../components/ImportarAtivos';
import { offerReloadOnConflict, useRecordVersion } from '../hooks/useRecordVersion';
import { toApiError } from '../services/apiError';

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

// Bloco B10 (ABI-12): só Ativo e Baixado.
const STATUSES = [...ATIVO_STATUSES];
const STATUS_OPTIONS = statusOptions('ativo', STATUSES);
const NUMERO_SERIE_MAXIMO = `Número de série permite no máximo ${NUMERO_SERIE_MAX} caracteres.`;
const BAIXADO_SO_PELA_REVERSAO = 'O Ativo Baixado só volta a Ativo pela operação Reverter baixa.';
const FORM_ID = 'form-ativo';
const EMPTY = '—';

const ativoSchema = z.object({
  descricao: z.string().trim().min(1, 'Descrição é obrigatória.'),
  modelo_id: z.string().min(1, 'Modelo é obrigatório.'),
  codigo_terceiros: z.string(),
  // ABI-12: até 100 caracteres na forma gravada (sem espaços nas pontas, em maiúsculas e com espaços simples).
  numero_serie: z.string().refine(v => normalizarNumeroSerie(v).length <= NUMERO_SERIE_MAX, NUMERO_SERIE_MAXIMO),
  numero_serie_logico: z.string(),
  patrimonio: z.string(),
  status: z.string(),
});

type AtivoFormValues = z.input<typeof ativoSchema>;

const emptyValues: AtivoFormValues = {
  descricao: '',
  modelo_id: '',
  codigo_terceiros: '',
  numero_serie: '',
  numero_serie_logico: '',
  patrimonio: '',
  status: 'ATIVO',
};

interface DerivedModelInfo {
  fabricante_nome: string;
  fabricante_codigo_terceiros: string | null;
  tecnologia_nome: string | null;
  tecnologia_codigo_terceiros: string | null;
  tipo_ativo_nome: string;
  tipo_ativo_codigo_terceiros: string | null;
  part_number: string | null;
  codigo_produto: string | null;
}

function resolveModeloDerived(modelos: ModeloAtivo[], modeloId: string): DerivedModelInfo | null {
  if (!modeloId) return null;
  const m = modelos.find(x => String(x.id) === modeloId);
  if (!m) return null;
  return {
    fabricante_nome: m.fabricante_nome ?? '',
    fabricante_codigo_terceiros: m.fabricante_codigo_terceiros ?? null,
    tecnologia_nome: m.tecnologia_nome ?? null,
    tecnologia_codigo_terceiros: m.tecnologia_codigo_terceiros ?? null,
    tipo_ativo_nome: m.tipo_ativo_nome ?? '',
    tipo_ativo_codigo_terceiros: m.tipo_ativo_codigo_terceiros ?? null,
    part_number: m.part_number ?? null,
    codigo_produto: m.codigo_produto ?? null,
  };
}

function apiErrorMessage(err: unknown): string | undefined {
  const message = (err as { response?: { data?: { error?: unknown } } })?.response?.data?.error;
  return typeof message === 'string' && message ? message : undefined;
}

/** Selo neutro para códigos (part number, código de terceiros). */
const CodeChip: React.FC<{ children: React.ReactNode; title?: string }> = ({ children, title }) => (
  <span title={title} className="inline-block rounded bg-slate-100 px-1.5 py-0.5 font-mono text-xs text-slate-700">
    {children}
  </span>
);

// ─── tela ─────────────────────────────────────────────────────────────────────

export const Ativos: React.FC = () => {
  const { activeBU } = useAuth();
  const perm = useModulePermission('ativos');
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();

  const [items, setItems] = useState<Ativo[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useRestorableState('ativos', 'page', 1);
  const pageSize = 10;

  const [search, setSearch] = useRestorableState('ativos', 'search', '');
  const debouncedSearch = useDebouncedValue(search.trim());
  const [filterStatus, setFilterStatus] = useRestorableState('ativos', 'filterStatus', '');
  const [filterFabricante, setFilterFabricante] = useRestorableState('ativos', 'filterFabricante', '');
  const [filterTecnologia, setFilterTecnologia] = useRestorableState('ativos', 'filterTecnologia', '');
  const [filterTipo, setFilterTipo] = useRestorableState('ativos', 'filterTipo', '');
  const [filterModelo, setFilterModelo] = useRestorableState('ativos', 'filterModelo', '');

  const [fabricantes, setFabricantes] = useState<SimpleItem[]>([]);
  const [tecnologias, setTecnologias] = useState<SimpleItem[]>([]);
  const [tiposAtivo, setTiposAtivo] = useState<SimpleItem[]>([]);
  const [modelos, setModelos] = useState<ModeloAtivo[]>([]);

  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const requestRef = useRef(0);

  const [drawerOpen, setDrawerOpen] = useState(false);
  const [editingId, setEditingId] = useState<number | null>(null);
  // Modelo gravado no ativo em edição: se estiver Inativo (fora das opções), aparece com "(inativo)" (bloco B05, CAT-02).
  const [modeloGravado, setModeloGravado] = useState<{ id: number; nome: string; partNumber: string | null } | null>(null);
  const recordVersion = useRecordVersion();
  const [confirmTarget, setConfirmTarget] = useState<Ativo | null>(null);
  // Bloco B10 (ABI-12): a situação gravada do ativo em edição (Baixado = só leitura) e o ativo da reversão da baixa.
  const [statusGravado, setStatusGravado] = useState<string | null>(null);
  const [reversaoTarget, setReversaoTarget] = useState<Ativo | null>(null);
  const permReversao = useModulePermission('ativos_reversao_baixa');

  const form = useZodForm(ativoSchema, { defaultValues: emptyValues });
  const { isDirty, isSubmitting } = form.formState;

  const buId = activeBU?.business_unit_id;

  const loadCombos = useCallback(async () => {
    if (!buId) return;
    try {
      const [fabRes, tecRes, taRes, modRes] = await Promise.all([
        fabricantesService.list({ status: 'ATIVO', pageSize: 200 }),
        tecnologiasService.list({ status: 'ATIVO', pageSize: 200 }),
        tiposAtivoService.list({ status: 'ATIVO', pageSize: 200 }),
        modelosAtivoService.list({ status: 'ATIVO', pageSize: 200 })
      ]);
      setFabricantes((fabRes.data?.data?.data as SimpleItem[]) ?? []);
      setTecnologias((tecRes.data?.data?.data as SimpleItem[]) ?? []);
      setTiposAtivo((taRes.data?.data?.data as SimpleItem[]) ?? []);
      setModelos((modRes.data?.data?.data as ModeloAtivo[]) ?? []);
    } catch {
      // combos são opcionais: a lista continua funcionando sem eles
    }
  }, [buId]);

  const loadAtivos = useCallback(async () => {
    if (!buId) return;
    // Só a resposta da última consulta é exibida (UX-031).
    const requestId = ++requestRef.current;
    setLoading(true);
    setError(null);
    try {
      const res = await ativosService.list({
        page,
        pageSize,
        search: debouncedSearch || undefined,
        status: filterStatus || undefined,
        fabricante_id: filterFabricante ? Number(filterFabricante) : undefined,
        tecnologia_id: filterTecnologia ? Number(filterTecnologia) : undefined,
        tipo_ativo_id: filterTipo ? Number(filterTipo) : undefined,
        modelo_id: filterModelo ? Number(filterModelo) : undefined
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
  }, [buId, page, debouncedSearch, filterStatus, filterFabricante, filterTecnologia, filterTipo, filterModelo]);

  useEffect(() => { loadCombos(); }, [loadCombos]);
  useUpdateEffect(() => { setPage(1); }, [buId, debouncedSearch, filterStatus, filterFabricante, filterTecnologia, filterTipo, filterModelo]);
  useEffect(() => { loadAtivos(); }, [loadAtivos]);

  // "Mais filtros": Fabricante, Tecnologia, Tipo de ativo e Modelo (a busca e o Status ficam à vista).
  const moreCount = [filterFabricante, filterTecnologia, filterTipo, filterModelo].filter(Boolean).length;
  const hasFilters = !!(search.trim() || filterStatus || moreCount > 0);

  const clearFilters = () => {
    setSearch('');
    setFilterStatus('');
    setFilterFabricante('');
    setFilterTecnologia('');
    setFilterTipo('');
    setFilterModelo('');
  };

  // ─── drawer ────────────────────────────────────────────────────────────────

  const openCreate = () => {
    setEditingId(null);
    form.reset(emptyValues);
    setDrawerOpen(true);
  };

  // Atalho das Ações Rápidas (?action=new) abre o formulário de criação.
  useEffect(() => {
    if (searchParams.get('action') === 'new' && perm.canCreate) openCreate();
  }, []);  

  const openEdit = (item: Ativo) => {
    setEditingId(item.id);
    setStatusGravado(item.status);
    setModeloGravado(item.modelo_id ? { id: item.modelo_id, nome: item.modelo_nome ?? `#${item.modelo_id}`, partNumber: item.modelo_part_number ?? null } : null);
    recordVersion.clear();
    Promise.resolve().then(() => ativosService.getById(item.id)).then(res => recordVersion.remember(res?.data?.data)).catch(() => undefined);
    form.reset({
      descricao: item.descricao ?? '',
      codigo_terceiros: item.codigo_terceiros ?? '',
      numero_serie: item.numero_serie ?? '',
      numero_serie_logico: item.numero_serie_logico ?? '',
      patrimonio: item.patrimonio ?? '',
      modelo_id: item.modelo_id ? String(item.modelo_id) : '',
      status: item.status,
    });
    setDrawerOpen(true);
  };

  const closeDrawer = () => {
    setDrawerOpen(false);
    setEditingId(null);
    setStatusGravado(null);
  };

  const onSubmit = async (values: z.output<typeof ativoSchema>) => {
    const base = {
      descricao: values.descricao.trim(),
      modelo_id: Number(values.modelo_id),
      codigo_terceiros: values.codigo_terceiros.trim() || undefined,
      numero_serie: values.numero_serie.trim() || undefined,
      numero_serie_logico: values.numero_serie_logico.trim() || undefined,
      patrimonio: values.patrimonio.trim() || undefined,
    };
    try {
      if (editingId) {
        const payload: UpdateAtivoPayload = { ...base, status: values.status };
        await ativosService.update(editingId, { ...payload, ...recordVersion.payload() } as typeof payload);
        notify.success('Ativo atualizado com sucesso.');
      } else {
        const payload: CreateAtivoPayload = base;
        await ativosService.create(payload);
        notify.success('Ativo criado com sucesso.');
      }
      closeDrawer();
      loadAtivos();
    } catch (err) {
      const apiError = applyApiErrors(form, err, 'Não foi possível salvar o ativo.');
      if (editingId) {
        const id = editingId;
        offerReloadOnConflict(apiError, () => void ativosService.getById(id).then(res => openEdit(res.data?.data as Ativo)));
      }
    }
  };

  // ─── baixa (ABI-12: só a situação passa a Baixado; o ativo continua na lista) ─────

  const confirmExclusion = async () => {
    if (!confirmTarget) return;
    try {
      await ativosService.delete(confirmTarget.id);
      notify.success('Ativo baixado.');
      loadAtivos();
    } catch (err) {
      // A recusa traz os ciclos não encerrados na mensagem ("O Ativo {série} tem o ciclo {código} não encerrado.").
      notify.error(apiErrorMessage(err) ?? toApiError(err, 'Não foi possível baixar o ativo.').message);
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
        description="Selecione a empresa em “Trocar empresa ou Projeto” para acessar o módulo de Ativos."
        className="rounded-xl border border-dashed border-slate-300 bg-white"
      />
    );
  }

  const totalPages = Math.max(1, Math.ceil(total / pageSize));
  const dossiePath = (a: Ativo) => `/ativos/${a.id}/dossie`;

  // Mesma condição para o cabeçalho e as células da coluna "Ações" (UX-034).
  const showActions = perm.canRead || perm.canUpdate || perm.canDelete || permReversao.canUpdate;

  const columns: DataTableColumn<Ativo>[] = [
    {
      id: 'descricao',
      header: 'Descrição',
      cell: a => perm.canRead ? (
        <Link
          to={dossiePath(a)}
          title={a.descricao}
          onClick={e => e.stopPropagation()}
          className="block max-w-[20rem] truncate font-medium text-slate-900 underline-offset-2 hover:text-primary hover:underline"
        >
          {a.descricao}
        </Link>
      ) : (
        <span className="block max-w-[20rem] truncate font-medium text-slate-900" title={a.descricao}>{a.descricao}</span>
      ),
    },
    {
      id: 'fabricante',
      header: 'Fabricante',
      cell: a => <span className="text-slate-700">{a.fabricante_nome || EMPTY}</span>,
    },
    {
      id: 'modelo',
      header: 'Modelo',
      cell: a => (
        <div className="flex flex-wrap items-center gap-1.5 text-slate-700">
          <span>{a.modelo_nome || EMPTY}</span>
          {a.modelo_part_number && <CodeChip title="Part number">{a.modelo_part_number}</CodeChip>}
        </div>
      ),
    },
    {
      id: 'numero_serie',
      header: 'Nº de série',
      cell: a => (
        <div className="text-slate-700">
          <span className="tabular-nums">{a.numero_serie || EMPTY}</span>
          {a.numero_serie_logico && (
            <span className="mt-0.5 block text-xs text-slate-600">
              <abbr title="Número de série lógico" className="no-underline">SNL</abbr>: {a.numero_serie_logico}
            </span>
          )}
        </div>
      ),
    },
    {
      id: 'patrimonio',
      header: 'Patrimônio',
      cell: a => <span className="tabular-nums text-slate-700">{a.patrimonio || EMPTY}</span>,
    },
    {
      // AJ-BI-01 (bloco B08): a localização atual mostra a loja (Cliente) do ciclo ATIVO, no lugar da Localidade.
      id: 'loja',
      header: 'Loja atual',
      cell: a => (
        <span className="block max-w-[12rem] truncate text-slate-700" title={a.loja_atual ?? undefined}>
          {a.loja_atual || EMPTY}
        </span>
      ),
    },
    {
      id: 'status',
      header: 'Status',
      cell: a => <StatusBadge domain="ativo" status={a.status} />,
    },
  ];

  if (showActions) {
    columns.push({
      id: 'acoes',
      header: 'Ações',
      actions: true,
      cell: a => (
        <>
          {perm.canRead && (
            <IconButton
              label={`Ver dossiê do ativo ${a.descricao}`}
              icon={<BookOpen />}
              onClick={() => navigate(dossiePath(a))}
            />
          )}
          {perm.canUpdate && (
            <IconButton label={`Editar ativo ${a.descricao}`} icon={<Pencil />} onClick={() => openEdit(a)} />
          )}
          {perm.canDelete && a.status !== 'BAIXADO' && (
            <IconButton
              label={`Baixar ativo ${a.descricao}`}
              icon={<Archive />}
              onClick={() => setConfirmTarget(a)}
              className={perm.canRead || perm.canUpdate ? 'ml-2' : undefined}
            />
          )}
          {permReversao.canUpdate && a.status === 'BAIXADO' && (
            <IconButton
              label={`Reverter baixa do ativo ${a.descricao}`}
              icon={<Undo2 />}
              onClick={() => setReversaoTarget(a)}
              className={perm.canRead || perm.canUpdate ? 'ml-2' : undefined}
            />
          )}
        </>
      ),
    });
  }

  // A linha inteira abre o dossiê (UX-045): clique ou Enter. O DataTable ignora o
  // clique com seleção de texto, modificadores ou em controles da linha; o link da
  // descrição continua sendo o caminho para abrir em nova aba.
  const handleRowClick = perm.canRead ? (a: Ativo) => navigate(dossiePath(a)) : undefined;

  const emptyState = (
    <EmptyState
      compact
      title="Nenhum ativo encontrado para os filtros aplicados."
      action={hasFilters && <Button variant="secondary" onClick={clearFilters}>Limpar filtros</Button>}
    />
  );

  const modeloOptions: SearchableSelectOption[] = modelos.map(m => ({
    value: String(m.id),
    label: `${m.nome}${m.part_number ? ` [${m.part_number}]` : ''}${m.fabricante_nome ? ` (${m.fabricante_nome})` : ''}`,
  }));
  if (editingId && modeloGravado && !modeloOptions.some(o => o.value === String(modeloGravado.id)))
    modeloOptions.push({
      value: String(modeloGravado.id),
      label: `${modeloGravado.nome}${modeloGravado.partNumber ? ` [${modeloGravado.partNumber}]` : ''} (inativo)`,
    });

  const derived = resolveModeloDerived(modelos, form.watch('modelo_id'));

  return (
    <div className="space-y-6">
      <ConfirmDialog
        open={confirmTarget !== null}
        variant="destructive"
        title="Baixar ativo"
        confirmLabel="Baixar ativo"
        message={`O ativo "${confirmTarget?.descricao ?? ''}" passa ao status Baixado e continua na lista.`}
        description="A baixa é recusada se o ativo tiver ciclo não encerrado. Uma baixa indevida só é desfeita pela operação “Reverter baixa”, com justificativa."
        onConfirm={confirmExclusion}
        onCancel={() => setConfirmTarget(null)}
      />

      {reversaoTarget && (
        <ReverterBaixaModal
          ativo={reversaoTarget}
          onClose={() => setReversaoTarget(null)}
          onDone={() => {
            setReversaoTarget(null);
            loadAtivos();
          }}
        />
      )}

      <PageHeader
        title="Ativos"
        description="Equipamentos cadastrados na empresa ativa (de todos os Projetos, com ou sem Projeto ativo)."
        meta={<FavoritePageButton moduleName="ativos" favoriteKey="ativos" label="Ativos" route="/ativos" icon="hard-drive" />}
        actions={perm.canCreate && (
          <Button leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />} onClick={openCreate}>
            Novo ativo
          </Button>
        )}
      />

      {/* Filtros: busca única + Status; o resto em "Mais filtros" (padrão global de filtros). */}
      <FilterBar
        restoreKey="ativos"
        search={{
          label: 'Buscar ativos',
          value: search,
          onChange: setSearch,
          placeholder: 'Descrição, nº de série, patrimônio, part number, Código de Terceiros, modelo, fabricante...',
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
        <Field label="Fabricante">
          <SearchableSelect
            options={fabricantes.map(f => ({ value: String(f.id), label: f.nome }))}
            value={filterFabricante}
            onChange={setFilterFabricante}
            placeholder="Todos os fabricantes"
            emptyLabel="Todos os fabricantes"
          />
        </Field>

        <Field label="Tecnologia">
          <SearchableSelect
            options={tecnologias.map(t => ({ value: String(t.id), label: t.nome }))}
            value={filterTecnologia}
            onChange={setFilterTecnologia}
            placeholder="Todas as tecnologias"
            emptyLabel="Todas as tecnologias"
          />
        </Field>

        <Field label="Tipo de ativo">
          <SearchableSelect
            options={tiposAtivo.map(t => ({ value: String(t.id), label: t.nome }))}
            value={filterTipo}
            onChange={setFilterTipo}
            placeholder="Todos os tipos"
            emptyLabel="Todos os tipos"
          />
        </Field>

        <Field label="Modelo">
          <SearchableSelect
            options={modelos.map(m => ({ value: String(m.id), label: m.nome }))}
            value={filterModelo}
            onChange={setFilterModelo}
            placeholder="Todos os modelos"
            emptyLabel="Todos os modelos"
          />
        </Field>
      </FilterBar>

      <p role="status" className="sr-only">
        {loading ? 'Carregando ativos...' : error ? '' : pluralize(total, 'ativo encontrado', 'ativos encontrados')}
      </p>

      {error ? (
        <ErrorState
          title="Não foi possível carregar ativos."
          description={error}
          onRetry={loadAtivos}
          retrying={loading}
          className="rounded-xl border border-slate-200 bg-white"
        />
      ) : (
        <DataTable
          caption="Lista de ativos"
          tableKey="ativos"
          toolbar={(
            <>
              {perm.canCreate && perm.canUpdate && <ImportarAtivosButton onDone={() => void loadAtivos()} />}
              <ExportButton
                url="/v1/ativos/export"
                fileName="ativos.xlsx"
                params={{ search: debouncedSearch || undefined, status: filterStatus || undefined, fabricante_id: filterFabricante || undefined, tecnologia_id: filterTecnologia || undefined, tipo_ativo_id: filterTipo || undefined, modelo_id: filterModelo || undefined }}
              />
            </>
          )}
          data={items}
          columns={columns}
          getRowId={a => String(a.id)}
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
        itemLabel={{ singular: 'ativo', plural: 'ativos' }}
        aria-label="Paginação de ativos"
      />

      <AppDrawer
        open={drawerOpen}
        onClose={closeDrawer}
        title={editingId ? 'Editar ativo' : 'Novo ativo'}
        description="Preencha os dados do ativo."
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

          <FormField name="descricao" label="Descrição" required>
            {f => <Input {...f} placeholder="Descrição do ativo" />}
          </FormField>

          <FormField
            name="modelo_id"
            label="Modelo"
            required
            description="Fabricante, tipo e tecnologia são derivados do modelo selecionado."
          >
            {f => (
              <SearchableSelect
                portal
                ref={f.ref}
                name={f.name}
                value={f.value}
                onChange={f.onChange}
                onBlur={f.onBlur}
                options={modeloOptions}
                placeholder="Selecione o modelo"
                clearable={false}
                noResultsText="Nenhum modelo disponível"
              />
            )}
          </FormField>

          {derived && (
            <section aria-labelledby="dados-modelo-titulo" className="rounded-lg border border-slate-200 bg-slate-50 px-4 py-3">
              <h3 id="dados-modelo-titulo" className="mb-2 text-xs font-semibold text-slate-700">Dados do modelo</h3>
              <dl className="grid grid-cols-1 gap-x-4 gap-y-2 text-sm sm:grid-cols-2">
                <div>
                  <dt className="text-xs text-slate-600">Fabricante</dt>
                  <dd className="flex flex-wrap items-center gap-1.5 font-medium text-slate-800">
                    {derived.fabricante_nome || EMPTY}
                    {derived.fabricante_codigo_terceiros && <CodeChip title="Código de terceiros">{derived.fabricante_codigo_terceiros}</CodeChip>}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs text-slate-600">Tipo de ativo</dt>
                  <dd className="flex flex-wrap items-center gap-1.5 font-medium text-slate-800">
                    {derived.tipo_ativo_nome || EMPTY}
                    {derived.tipo_ativo_codigo_terceiros && <CodeChip title="Código de terceiros">{derived.tipo_ativo_codigo_terceiros}</CodeChip>}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs text-slate-600">Tecnologia</dt>
                  <dd className="flex flex-wrap items-center gap-1.5 font-medium text-slate-800">
                    {derived.tecnologia_nome || EMPTY}
                    {derived.tecnologia_codigo_terceiros && <CodeChip title="Código de terceiros">{derived.tecnologia_codigo_terceiros}</CodeChip>}
                  </dd>
                </div>
                {derived.part_number && (
                  <div>
                    <dt className="text-xs text-slate-600">Part number</dt>
                    <dd className="font-mono font-medium text-slate-800">{derived.part_number}</dd>
                  </div>
                )}
                {derived.codigo_produto && (
                  <div>
                    <dt className="text-xs text-slate-600">Código do Produto</dt>
                    <dd className="font-mono font-medium text-slate-800">{derived.codigo_produto}</dd>
                  </div>
                )}
              </dl>
            </section>
          )}

          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <FormField name="numero_serie" label="Número de série" optional description="Até 100 caracteres; gravado em maiúsculas, sem espaços extras.">
              {f => <Input {...f} />}
            </FormField>
            <FormField name="numero_serie_logico" label="Nº de série lógico" optional>
              {f => <Input {...f} />}
            </FormField>
          </div>

          <FormField name="patrimonio" label="Patrimônio" optional>
            {f => <Input {...f} />}
          </FormField>

          <FormField name="codigo_terceiros" label="Código de terceiros" optional>
            {f => <Input {...f} placeholder="Código em sistema externo" className="font-mono" />}
          </FormField>

          {editingId && (
            <FormField
              name="status"
              label="Status"
              description={statusGravado === 'BAIXADO' ? BAIXADO_SO_PELA_REVERSAO : 'A baixa é recusada se o ativo tiver ciclo não encerrado.'}
            >
              {f => (
                <Select
                  {...f}
                  options={statusGravado && !STATUSES.includes(statusGravado as typeof STATUSES[number])
                    ? [...STATUS_OPTIONS, { value: statusGravado, label: statusGravado }]
                    : STATUS_OPTIONS}
                  disabled={statusGravado === 'BAIXADO'}
                />
              )}
            </FormField>
          )}
        </Form>
      </AppDrawer>
    </div>
  );
};

// ─── Reverter baixa (ABI-12: operação administrativa, com justificativa) ─────────

const reversaoSchema = z.object({
  justificativa: z.string().trim().min(1, 'Informe a justificativa.').max(1000, 'A justificativa permite no máximo 1000 caracteres.'),
});

export const ReverterBaixaModal: React.FC<{ ativo: Ativo; onClose: () => void; onDone: () => void }> = ({ ativo, onClose, onDone }) => {
  const form = useZodForm(reversaoSchema, { defaultValues: { justificativa: '' } });

  const onSubmit = async (values: z.output<typeof reversaoSchema>) => {
    try {
      await ativosService.reverterBaixa(ativo.id, values.justificativa.trim());
      notify.success('Baixa do ativo revertida.');
      onDone();
    } catch (err) {
      applyApiErrors(form, err, 'Não foi possível reverter a baixa do ativo.');
    }
  };

  return (
    <AppModal
      open
      onClose={onClose}
      title="Reverter baixa"
      description={`${ativo.descricao}${ativo.numero_serie ? ` — SN: ${ativo.numero_serie}` : ''}`}
      isDirty={form.formState.isDirty}
      footer={
        <>
          <DialogCancelButton />
          <Button type="submit" form="form-reverter-baixa" loading={form.formState.isSubmitting} loadingText="Salvando...">
            Reverter baixa
          </Button>
        </>
      }
    >
      <Form form={form} onSubmit={onSubmit} id="form-reverter-baixa" className="flex flex-col gap-4">
        <FormRootError />
        <p className="text-sm text-slate-700">
          Use só para corrigir uma baixa indevida: o ativo volta a Ativo. É recusada se o ativo tiver ciclo não encerrado ou se o número de série
          já pertencer a outro ativo da empresa. A justificativa fica na auditoria.
        </p>
        <FormField name="justificativa" label="Justificativa" required>
          {f => <Textarea {...f} rows={3} maxLength={1000} placeholder="Por que a baixa foi indevida" />}
        </FormField>
      </Form>
    </AppModal>
  );
};
