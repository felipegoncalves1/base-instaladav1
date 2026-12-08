import React, { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { Ban, ClipboardCheck, Copy, Pencil, Plus, RotateCcw, Search } from 'lucide-react';
import { z } from 'zod';
import { useAuth } from '../context/AuthContext';
import { FavoritePageButton } from '../components/FavoritePageButton';
import { AppDrawer } from '../components/AppDrawer';
import { AppModal } from '../components/AppModal';
import { SearchableSelect } from '../components/SearchableSelect';
import { HistorySection } from '../components/HistoryTimeline';
import { HISTORY_FIELD_LABELS, historyFormatter } from '../components/historyLabels';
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
  NotFoundState,
  PageHeader,
  Pagination,
  Select,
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
import {
  DestinosSelecao,
  EmpresasComCadastroSecao,
  ModeloReplicaModal,
  ReplicaModal,
  ReplicaResultadoLista,
  SituacaoModal,
  capitalize,
  genero,
  type EntityText,
  type SituacaoAcao,
} from '../components/catalogo/CatalogoDialogs';
import {
  fabricantesService,
  tecnologiasService,
  tiposAtivoService,
  modelosAtivoService,
} from '../services/cadastrosService';
import type {
  CatalogoConversaoItem,
  CatalogoConversaoRelatorio,
  ListModelosParams,
  ModeloAtivo,
  ModeloAtivoDetalhe,
  ReplicaDestino,
  ReplicaResultado,
  SimpleCadastroService,
  SimpleItem,
} from '../services/cadastrosService';
import type { HistoryResource } from '../services/historyService';
import { toApiError } from '../services/apiError';
import { formatDate, pluralize } from '../utils/format';
import { statusLabel, statusOptions } from '../utils/statusRegistry';
import { useDebouncedValue } from '../hooks/useDebouncedValue';

// ─── Catálogo de Equipamentos (bloco B05 — CAT-01 a CAT-05) ───────────────────
// Fabricantes, Tecnologias de Equipamento e Tipos de Ativo: nome único na empresa
// pela forma normalizada (inclusive entre inativos), situação só por "Inativar"
// (permissão excluir) e "Reativar" (permissão alterar), com justificativa; sem
// exclusão; "Replicar" e "Replicar também para"; "Empresas com este cadastro".
// Modelos: Part Number e Código do Produto únicos, Part Number imutável, trava
// do Modelo em uso, réplica com prévia e o relatório de verificação da CAT-05.

type TabKey = 'fabricantes' | 'tecnologias' | 'tipos-ativo' | 'modelos-ativo';

const TAB_KEYS: TabKey[] = ['fabricantes', 'tecnologias', 'tipos-ativo', 'modelos-ativo'];

const TAB_INFO: Record<TabKey, { title: string; subtitle: string; moduleName: string; route: string; icon: string; entity: EntityText }> = {
  'fabricantes':   { title: 'Fabricantes', subtitle: 'Fabricantes de equipamentos da empresa, com a réplica para outras empresas.', moduleName: 'fabricantes', route: '/cadastros/fabricantes', icon: 'box', entity: { singular: 'fabricante', plural: 'fabricantes', feminine: false } },
  'tecnologias':   { title: 'Tecnologias de Equipamento', subtitle: 'Tecnologias associadas aos equipamentos, com a réplica para outras empresas.', moduleName: 'tecnologias', route: '/cadastros/tecnologias', icon: 'cpu', entity: { singular: 'tecnologia', plural: 'tecnologias', feminine: true } },
  'tipos-ativo':   { title: 'Tipos de Ativo', subtitle: 'Tipos de ativo disponíveis para os modelos, com a réplica para outras empresas.', moduleName: 'tipos_ativo', route: '/cadastros/tipos-ativo', icon: 'layers', entity: { singular: 'tipo de ativo', plural: 'tipos de ativo', feminine: false } },
  'modelos-ativo': { title: 'Modelos', subtitle: 'Modelos de equipamento com Part Number e Código do Produto únicos na empresa.', moduleName: 'modelos_ativo', route: '/cadastros/modelos-ativo', icon: 'server', entity: { singular: 'modelo', plural: 'modelos', feminine: false } },
};

const SIMPLE_HISTORY: Record<Exclude<TabKey, 'modelos-ativo'>, HistoryResource> = {
  'fabricantes': 'cadastros/fabricantes',
  'tecnologias': 'cadastros/tecnologias',
  'tipos-ativo': 'cadastros/tipos-ativo',
};

const isTabKey = (value: string | undefined): value is TabKey => !!value && (TAB_KEYS as string[]).includes(value);

const novoLabel = (e: EntityText) => `${e.feminine ? 'Nova' : 'Novo'} ${e.singular}`;
const maximo = (campo: string, n: number) => `O campo ${campo} permite no máximo ${n} caracteres.`;
const obrigatorio = (campo: string) => `O campo ${campo} é obrigatório.`;

const STATUS_OPTIONS = statusOptions('cadastro', ['ATIVO', 'INATIVO']);
const PAGE_SIZE = 10;

// ─── permission hook ──────────────────────────────────────────────────────────

function useModulePermission(moduleName: string) {
  const { permissions } = useAuth();
  const perm = (Array.isArray(permissions) ? permissions : []).find((p) => p.module_name === moduleName);
  return {
    canRead: perm?.can_read ?? false,
    canCreate: perm?.can_create ?? false,
    canUpdate: perm?.can_update ?? false,
    canDelete: perm?.can_delete ?? false,
  };
}

// ─── shared hooks/pieces ─────────────────────────────────────────────────────

/** Abre o formulário de criação quando o botão primário do cabeçalho é acionado. */
function useCreateRequest(createRequest: number, openCreate: () => void) {
  const handled = useRef(createRequest);
  useEffect(() => {
    if (createRequest !== handled.current) {
      handled.current = createRequest;
      openCreate();
    }
  });
}

/** Volta à página 1 quando um filtro muda, antes de consultar (evita consulta dupla). */
function useFilteredLoad(filterKey: string, page: number, setPage: (p: number) => void, load: () => void) {
  const lastFilterKey = useRef(filterKey);
  useEffect(() => {
    if (lastFilterKey.current !== filterKey) {
      lastFilterKey.current = filterKey;
      if (page !== 1) { setPage(1); return; }
    }
    load();
  }, [filterKey, page, load, setPage]);
}

const NoPermission: React.FC = () => (
  <EmptyState title="Você não possui permissão para visualizar este cadastro." />
);

const CodeChip: React.FC<{ value?: string | null }> = ({ value }) =>
  value
    ? <code className="rounded bg-slate-100 px-1.5 py-0.5 font-mono text-xs text-slate-700">{value}</code>
    : <span className="text-slate-600">—</span>;

/** Nome com "(inativo)" quando o cadastro gravado está Inativo (CAT-01). */
const comSituacao = (nome: string | null | undefined, status: string | null | undefined) =>
  nome ? `${nome}${status === 'INATIVO' ? ' (inativo)' : ''}` : '—';

const SearchField: React.FC<{ label: string; value: string; onChange: (v: string) => void; placeholder: string; className?: string }> = ({
  label, value, onChange, placeholder, className,
}) => (
  <Field label={label} hideLabel className={className}>
    {p => (
      <div className="relative">
        <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-500" aria-hidden="true" />
        <Input {...p} type="search" value={value} onChange={e => onChange(e.target.value)} placeholder={placeholder} className="pl-9" />
      </div>
    )}
  </Field>
);

/** Contagem quando há uma página só (o Pagination não aparece nesse caso). */
const SinglePageCount: React.FC<{ total: number; pageSize: number; entity: EntityText }> = ({ total, pageSize, entity }) =>
  total > 0 && total <= pageSize
    ? <p data-testid="pagination-info" role="status" className="text-xs text-slate-600">{pluralize(total, entity.singular, entity.plural)}</p>
    : null;

/** Resultado da réplica depois do cadastro com "Replicar também para". */
const ResultadoReplicaModal: React.FC<{ resultados: ReplicaResultado[]; desmarcadas: ReplicaDestino[]; onClose: () => void }> = ({
  resultados, desmarcadas, onClose,
}) => (
  <AppModal open onClose={onClose} title="Resultado da réplica" size="lg" footer={<Button onClick={onClose}>Fechar</Button>}>
    <ReplicaResultadoLista resultados={resultados} desmarcadas={desmarcadas} />
  </AppModal>
);

// ─── SimpleTab (Fabricantes / Tecnologias de Equipamento / Tipos de Ativo) ────

const simpleSchema = z.object({
  nome: z.string().trim().min(1, obrigatorio('Nome')).max(120, maximo('Nome', 120)),
  codigo_terceiros: z.string().trim().max(120, maximo('Código de Terceiros', 120)),
});
type SimpleFormValues = z.input<typeof simpleSchema>;
const emptySimpleForm: SimpleFormValues = { nome: '', codigo_terceiros: '' };

interface SimpleTabProps {
  tab: Exclude<TabKey, 'modelos-ativo'>;
  service: SimpleCadastroService;
  activeBUId: number | null;
  createRequest: number;
}

const SimpleTab: React.FC<SimpleTabProps> = ({ tab, service, activeBUId, createRequest }) => {
  const { moduleName, entity } = TAB_INFO[tab];
  const perm = useModulePermission(moduleName);
  const Entity = capitalize(entity.singular);
  const o = genero(entity);
  const [searchParams, setSearchParams] = useSearchParams();

  const [items, setItems] = useState<SimpleItem[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const debouncedSearch = useDebouncedValue(search.trim());
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const [formOpen, setFormOpen] = useState(false);
  const [editing, setEditing] = useState<SimpleItem | null>(null);
  const [historyKey, setHistoryKey] = useState(0);
  const form = useZodForm(simpleSchema, { defaultValues: emptySimpleForm });

  // "Replicar também para" (só na inclusão): destinos pelo nome digitado.
  const nomeDigitado = useDebouncedValue((form.watch('nome') ?? '').trim());
  const [destinosNovo, setDestinosNovo] = useState<ReplicaDestino[]>([]);
  const [replicarPara, setReplicarPara] = useState<number[]>([]);
  const [resultadoNovo, setResultadoNovo] = useState<{ resultados: ReplicaResultado[]; desmarcadas: ReplicaDestino[] } | null>(null);

  const [situacao, setSituacao] = useState<{ item: SimpleItem; acao: SituacaoAcao } | null>(null);
  const [replicando, setReplicando] = useState<SimpleItem | null>(null);
  const requestRef = useRef(0);

  const load = useCallback(async () => {
    if (!activeBUId || !perm.canRead) return;
    const requestId = ++requestRef.current;
    setLoading(true);
    setError(null);
    try {
      const res = await service.list({ page, pageSize: PAGE_SIZE, search: debouncedSearch || undefined, status: statusFilter || undefined });
      if (requestId !== requestRef.current) return;
      if (res.data?.success) {
        setItems(res.data.data.data);
        setTotal(res.data.data.total);
      }
    } catch (err: any) {
      if (requestId !== requestRef.current) return;
      setError(err?.response?.data?.error || 'Verifique sua conexão e tente novamente.');
    } finally {
      if (requestId === requestRef.current) setLoading(false);
    }
  }, [activeBUId, perm.canRead, page, debouncedSearch, statusFilter, service]);

  useFilteredLoad(JSON.stringify([activeBUId, debouncedSearch, statusFilter]), page, setPage, load);

  useEffect(() => {
    if (!formOpen || editing || !perm.canCreate || !nomeDigitado) {
      setDestinosNovo([]);
      return;
    }
    let ativo = true;
    Promise.resolve(service.destinosPorNome(nomeDigitado))
      .then(res => { if (ativo) setDestinosNovo(res?.data?.data ?? []); })
      .catch(() => { if (ativo) setDestinosNovo([]); });
    return () => { ativo = false; };
  }, [formOpen, editing, perm.canCreate, nomeDigitado, service]);

  useEffect(() => {
    setReplicarPara(sel => sel.filter(id => destinosNovo.some(d => d.business_unit_id === id && d.habilitada)));
  }, [destinosNovo]);

  const hasFilters = !!(search || statusFilter);
  const clearFilters = () => { setSearch(''); setStatusFilter(''); };

  function openCreate() {
    setEditing(null);
    setReplicarPara([]);
    form.reset(emptySimpleForm);
    setFormOpen(true);
  }
  useCreateRequest(createRequest, openCreate);

  const openEdit = useCallback((item: SimpleItem) => {
    setEditing(item);
    form.reset({ nome: item.nome, codigo_terceiros: item.codigo_terceiros ?? '' });
    setFormOpen(true);
  }, [form]);

  // "Corrigir" do relatório de verificação: ?editar=<id> abre a edição do registro.
  const editarParam = searchParams.get('editar');
  useEffect(() => {
    if (!editarParam || !perm.canRead) return;
    const id = Number(editarParam);
    setSearchParams(prev => { const next = new URLSearchParams(prev); next.delete('editar'); return next; }, { replace: true });
    if (!Number.isFinite(id) || id <= 0) return;
    Promise.resolve(service.getById(id)).then(res => { if (res?.data?.data) openEdit(res.data.data); }).catch(() => undefined);
  }, [editarParam, perm.canRead, service, openEdit, setSearchParams]);

  async function handleSubmit(values: SimpleFormValues) {
    const nome = values.nome.trim();
    const codigo = values.codigo_terceiros.trim();
    try {
      if (editing) {
        const res = await service.update(editing.id, { nome, codigo_terceiros: codigo || null });
        notify.success(`${Entity} atualizad${o} com sucesso.`);
        setFormOpen(false);
        if (res?.data?.data) setEditing(res.data.data);
      } else {
        const res = await service.create({
          nome,
          codigo_terceiros: codigo || undefined,
          ...(replicarPara.length > 0 ? { replicar_para: replicarPara } : {}),
        });
        notify.success(`${Entity} criad${o} com sucesso.`);
        setFormOpen(false);
        const replica = res?.data?.data?.replica;
        if (replica && replica.length > 0)
          setResultadoNovo({ resultados: replica, desmarcadas: destinosNovo.filter(d => d.habilitada && !replicarPara.includes(d.business_unit_id)) });
      }
      load();
    } catch (err: any) {
      applyApiErrors(form, err, `Erro ao salvar ${entity.singular}.`);
    }
  }

  const afterSituacao = (atualizado: SimpleItem) => {
    setSituacao(null);
    if (editing && editing.id === atualizado.id) {
      setEditing(atualizado);
      setHistoryKey(k => k + 1);
    }
    load();
  };

  if (!perm.canRead) return <NoPermission />;

  const totalPages = Math.max(1, Math.ceil(total / PAGE_SIZE));
  const canInativar = (item: SimpleItem) => perm.canDelete && item.status === 'ATIVO';
  const canReativar = (item: SimpleItem) => perm.canUpdate && item.status === 'INATIVO';
  const canReplicar = (item: SimpleItem) => item.status === 'ATIVO';

  const columns: DataTableColumn<SimpleItem>[] = [
    { id: 'nome', header: 'Nome', cell: item => <span className="font-medium text-slate-900">{item.nome}</span> },
    { id: 'codigo_terceiros', header: 'Código de terceiros', cell: item => <CodeChip value={item.codigo_terceiros} /> },
    { id: 'status', header: 'Situação', cell: item => <StatusBadge domain="cadastro" status={item.status} /> },
    { id: 'criado_em', header: 'Criado em', cell: item => <span className="tabular-nums text-slate-700">{formatDate(item.created_at)}</span> },
    {
      id: 'acoes',
      header: 'Ações',
      actions: true,
      cell: item => (
        <>
          {perm.canUpdate && <IconButton label={`Editar ${entity.singular} ${item.nome}`} icon={<Pencil />} onClick={() => openEdit(item)} />}
          {canInativar(item) && (
            <IconButton label={`Inativar ${entity.singular} ${item.nome}`} icon={<Ban />} className="ml-2" onClick={() => setSituacao({ item, acao: 'inativar' })} />
          )}
          {canReativar(item) && (
            <IconButton label={`Reativar ${entity.singular} ${item.nome}`} icon={<RotateCcw />} className="ml-2" onClick={() => setSituacao({ item, acao: 'reativar' })} />
          )}
          {canReplicar(item) && (
            <IconButton label={`Replicar ${entity.singular} ${item.nome}`} icon={<Copy />} className="ml-2" onClick={() => setReplicando(item)} />
          )}
        </>
      ),
    },
  ];

  return (
    <div className="space-y-4">
      {/* filtros */}
      <div className="grid grid-cols-1 items-end gap-3 sm:grid-cols-3">
        <SearchField label={`Buscar ${entity.plural}`} value={search} onChange={setSearch} placeholder="Buscar por nome ou código..." className="sm:col-span-2" />
        <Field label="Situação">
          <Select value={statusFilter} onChange={(e) => setStatusFilter(e.target.value)} placeholder="Todas as situações" options={STATUS_OPTIONS} />
        </Field>
      </div>

      {/* lista */}
      {error ? (
        <div className="rounded-xl border border-slate-200 bg-white">
          <ErrorState title={`Não foi possível carregar ${entity.plural}.`} description={error} onRetry={load} retrying={loading} />
        </div>
      ) : (
        <DataTable
          caption={`Lista de ${entity.plural}`}
          data={items}
          columns={columns}
          getRowId={item => String(item.id)}
          loading={loading && items.length === 0}
          busy={loading && items.length > 0}
          emptyState={
            <EmptyState
              title="Nenhum registro encontrado."
              description={hasFilters ? 'Tente ajustar ou limpar os filtros.' : undefined}
              action={hasFilters ? <Button variant="secondary" onClick={clearFilters}>Limpar filtros</Button> : undefined}
            />
          }
        />
      )}

      {!error && totalPages <= 1 && <SinglePageCount total={total} pageSize={PAGE_SIZE} entity={entity} />}
      <Pagination page={page} totalPages={totalPages} total={total} pageSize={PAGE_SIZE} onPageChange={setPage} showGoTo
        itemLabel={{ singular: entity.singular, plural: entity.plural }} />

      {/* formulário (sem o campo Situação: muda só por Inativar/Reativar) */}
      <AppDrawer
        open={formOpen}
        onClose={() => setFormOpen(false)}
        title={editing ? `Editar ${entity.singular}` : novoLabel(entity)}
        description={editing ? `Situação: ${statusLabel('cadastro', editing.status)}` : `${capitalize(o)} ${entity.singular} é cadastrad${o} como Ativ${o} na empresa ativa.`}
        size="md"
        isDirty={form.formState.isDirty}
        footer={
          <>
            <DialogCancelButton />
            <Button type="submit" form="cadastro-aux-form" loading={form.formState.isSubmitting} loadingText="Salvando...">
              Salvar
            </Button>
          </>
        }
      >
        <Form form={form} onSubmit={handleSubmit} id="cadastro-aux-form" className="space-y-4">
          <FormErrorSummary />
          <FormRootError />
          <FormField name="nome" label="Nome" required>
            {f => <Input {...f} maxLength={120} placeholder={`Nome d${o} ${entity.singular}`} />}
          </FormField>
          <FormField name="codigo_terceiros" label="Código de terceiros">
            {f => <Input {...f} maxLength={120} placeholder="Código em sistema externo (opcional)" className="font-mono" />}
          </FormField>
          {!editing && (
            <DestinosSelecao destinos={destinosNovo} selecionadas={replicarPara} onChange={setReplicarPara} idPrefix={`replicar-novo-${tab}`} />
          )}
        </Form>
        {editing && (
          <div className="mt-4 flex flex-wrap gap-2 border-t border-slate-200 pt-4">
            {canInativar(editing) && (
              <Button variant="secondary" leftIcon={<Ban className="h-4 w-4" aria-hidden="true" />} onClick={() => setSituacao({ item: editing, acao: 'inativar' })}>
                Inativar {entity.singular}
              </Button>
            )}
            {canReativar(editing) && (
              <Button variant="secondary" leftIcon={<RotateCcw className="h-4 w-4" aria-hidden="true" />} onClick={() => setSituacao({ item: editing, acao: 'reativar' })}>
                Reativar {entity.singular}
              </Button>
            )}
            {canReplicar(editing) && (
              <Button variant="secondary" leftIcon={<Copy className="h-4 w-4" aria-hidden="true" />} onClick={() => setReplicando(editing)}>
                Replicar {entity.singular}
              </Button>
            )}
          </div>
        )}
        {editing && <div className="mt-4"><EmpresasComCadastroSecao key={editing.id} carregar={() => service.empresas(editing.id).then(r => r.data.data)} /></div>}
        {editing && (
          <div className="mt-4">
            <HistorySection key={historyKey} resource={SIMPLE_HISTORY[tab]} recordId={editing.id} fieldLabels={HISTORY_FIELD_LABELS[SIMPLE_HISTORY[tab]]}
              formatValue={historyFormatter(SIMPLE_HISTORY[tab])} />
          </div>
        )}
      </AppDrawer>

      {situacao && (
        <SituacaoModal
          entity={entity}
          nome={situacao.item.nome}
          acao={situacao.acao}
          efeito={situacao.acao === 'inativar'
            ? `${capitalize(o)} ${entity.singular} inativ${o} sai das opções do Modelo e do Ativo, mas continua nos registros em que já está gravad${o}, com "(inativo)".`
            : `${capitalize(o)} ${entity.singular} volta às opções do Modelo e do Ativo.`}
          onClose={() => setSituacao(null)}
          onConfirm={async justificativa => {
            const call = situacao.acao === 'inativar' ? service.inativar : service.reativar;
            const res = await call(situacao.item.id, justificativa);
            notify.success(`${Entity} ${situacao.acao === 'inativar' ? 'inativad' : 'reativad'}${o} com sucesso.`);
            afterSituacao(res.data.data);
          }}
        />
      )}

      {replicando && (
        <ReplicaModal
          entity={entity}
          nome={replicando.nome}
          carregarDestinos={() => service.destinos(replicando.id).then(r => r.data.data)}
          replicar={empresas => service.replicar(replicando.id, empresas).then(r => r.data.data)}
          onClose={() => setReplicando(null)}
        />
      )}

      {resultadoNovo && (
        <ResultadoReplicaModal resultados={resultadoNovo.resultados} desmarcadas={resultadoNovo.desmarcadas} onClose={() => setResultadoNovo(null)} />
      )}
    </div>
  );
};

// ─── ModelosAtivoTab ──────────────────────────────────────────────────────────

const modeloSchema = z.object({
  nome: z.string().trim().min(1, obrigatorio('Nome')).max(120, maximo('Nome', 120)),
  fabricante_id: z.string().min(1, obrigatorio('Fabricante')),
  tecnologia_id: z.string().min(1, obrigatorio('Tecnologia de Equipamento')),
  tipo_ativo_id: z.string().min(1, obrigatorio('Tipo de Ativo')),
  part_number: z.string().trim().min(1, 'O campo Part Number é obrigatório.').max(60, maximo('Part Number', 60)),
  codigo_produto: z.string().trim().min(1, 'O campo Código do Produto é obrigatório.').max(40, maximo('Código do Produto', 40)),
  descricao: z.string().trim().max(500, maximo('Descrição', 500)),
});
type ModeloFormValues = z.input<typeof modeloSchema>;
const emptyModeloForm: ModeloFormValues = {
  nome: '', fabricante_id: '', tecnologia_id: '', tipo_ativo_id: '', part_number: '', codigo_produto: '', descricao: '',
};

interface ModelosTabProps {
  activeBUId: number | null;
  createRequest: number;
}

type Opcao = { value: string; label: string };

/** Opções só com os Ativos; o valor gravado e Inativo entra com "(inativo)" (CAT-01). */
function opcoesCom(ativos: SimpleItem[], atual?: { id?: number | null; nome?: string | null; status?: string | null }): Opcao[] {
  const opcoes = ativos.filter(a => a.status !== 'INATIVO').map(a => ({ value: String(a.id), label: a.nome }));
  if (atual?.id && !opcoes.some(op => op.value === String(atual.id)))
    opcoes.push({ value: String(atual.id), label: comSituacao(atual.nome ?? `#${atual.id}`, atual.status ?? 'INATIVO') });
  return opcoes;
}

const ModelosAtivoTab: React.FC<ModelosTabProps> = ({ activeBUId, createRequest }) => {
  const perm = useModulePermission('modelos_ativo');
  const entity = TAB_INFO['modelos-ativo'].entity;

  const [items, setItems] = useState<ModeloAtivo[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [filterFab, setFilterFab] = useState('');
  const [filterTec, setFilterTec] = useState('');
  const [filterTipo, setFilterTipo] = useState('');
  const debouncedSearch = useDebouncedValue(search.trim());
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const [fabricantes, setFabricantes] = useState<SimpleItem[]>([]);
  const [tecnologias, setTecnologias] = useState<SimpleItem[]>([]);
  const [tiposAtivo, setTiposAtivo] = useState<SimpleItem[]>([]);

  const [formOpen, setFormOpen] = useState(false);
  const [editing, setEditing] = useState<ModeloAtivoDetalhe | null>(null);
  const [historyKey, setHistoryKey] = useState(0);
  const form = useZodForm(modeloSchema, { defaultValues: emptyModeloForm });
  const [situacao, setSituacao] = useState<{ item: ModeloAtivo; acao: SituacaoAcao } | null>(null);
  const [replicando, setReplicando] = useState<ModeloAtivo | null>(null);
  const [relatorioOpen, setRelatorioOpen] = useState(false);
  const requestRef = useRef(0);

  const loadOptions = useCallback(async () => {
    if (!activeBUId) return;
    try {
      const [fabRes, tecRes, tipoRes] = await Promise.all([
        fabricantesService.list({ status: 'ATIVO', pageSize: 200 }),
        tecnologiasService.list({ status: 'ATIVO', pageSize: 200 }),
        tiposAtivoService.list({ status: 'ATIVO', pageSize: 200 }),
      ]);
      if (fabRes.data?.success) setFabricantes(fabRes.data.data.data);
      if (tecRes.data?.success) setTecnologias(tecRes.data.data.data);
      if (tipoRes.data?.success) setTiposAtivo(tipoRes.data.data.data);
    } catch {
      // combos opcionais
    }
  }, [activeBUId]);

  const load = useCallback(async () => {
    if (!activeBUId || !perm.canRead) return;
    const requestId = ++requestRef.current;
    setLoading(true);
    setError(null);
    try {
      const params: ListModelosParams = {
        page,
        pageSize: PAGE_SIZE,
        search: debouncedSearch || undefined,
        status: statusFilter || undefined,
        fabricante_id: filterFab ? Number(filterFab) : undefined,
        tecnologia_id: filterTec ? Number(filterTec) : undefined,
        tipo_ativo_id: filterTipo ? Number(filterTipo) : undefined,
      };
      const res = await modelosAtivoService.list(params);
      if (requestId !== requestRef.current) return;
      if (res.data?.success) {
        setItems(res.data.data.data);
        setTotal(res.data.data.total);
      }
    } catch (err: any) {
      if (requestId !== requestRef.current) return;
      setError(err?.response?.data?.error || 'Verifique sua conexão e tente novamente.');
    } finally {
      if (requestId === requestRef.current) setLoading(false);
    }
  }, [activeBUId, perm.canRead, page, debouncedSearch, statusFilter, filterFab, filterTec, filterTipo]);

  useEffect(() => { loadOptions(); }, [loadOptions]);
  useFilteredLoad(JSON.stringify([activeBUId, debouncedSearch, statusFilter, filterFab, filterTec, filterTipo]), page, setPage, load);

  // "Mais filtros": Fabricante, Tecnologia e Tipo de ativo (a busca e a Situação ficam à vista).
  const moreCount = [filterFab, filterTec, filterTipo].filter(Boolean).length;
  const hasFilters = !!(search || statusFilter || moreCount > 0);
  const clearFilters = () => {
    setSearch(''); setStatusFilter(''); setFilterFab(''); setFilterTec(''); setFilterTipo('');
  };

  function openCreate() {
    setEditing(null);
    form.reset(emptyModeloForm);
    setFormOpen(true);
  }
  useCreateRequest(createRequest, openCreate);

  const fillForm = (m: ModeloAtivo) => form.reset({
    fabricante_id: String(m.fabricante_id),
    tecnologia_id: m.tecnologia_id ? String(m.tecnologia_id) : '',
    tipo_ativo_id: String(m.tipo_ativo_id),
    nome: m.nome,
    part_number: m.part_number ?? '',
    codigo_produto: m.codigo_produto ?? '',
    descricao: m.descricao ?? '',
  });

  async function openEdit(item: ModeloAtivo) {
    try {
      const res = await modelosAtivoService.getById(item.id);
      const detalhe = res.data.data;
      setEditing(detalhe);
      fillForm(detalhe);
      setFormOpen(true);
    } catch (err) {
      notify.error(toApiError(err, 'Não foi possível carregar o modelo.').message);
    }
  }

  async function handleSubmit(values: ModeloFormValues) {
    const payload = {
      fabricante_id: Number(values.fabricante_id),
      tecnologia_id: Number(values.tecnologia_id),
      tipo_ativo_id: Number(values.tipo_ativo_id),
      nome: values.nome.trim(),
      part_number: values.part_number.trim(),
      codigo_produto: values.codigo_produto.trim(),
      descricao: values.descricao.trim() || null,
    };
    try {
      if (editing) {
        await modelosAtivoService.update(editing.id, payload);
        notify.success('Modelo de ativo atualizado com sucesso.');
      } else {
        await modelosAtivoService.create(payload);
        notify.success('Modelo de ativo criado com sucesso.');
      }
      setFormOpen(false);
      load();
    } catch (err: any) {
      applyApiErrors(form, err, 'Erro ao salvar modelo de ativo.');
    }
  }

  const afterSituacao = (detalhe: ModeloAtivoDetalhe) => {
    setSituacao(null);
    if (editing && editing.id === detalhe.id) {
      setEditing(detalhe);
      setHistoryKey(k => k + 1);
    }
    load();
  };

  if (!perm.canRead) return <NoPermission />;

  const totalPages = Math.max(1, Math.ceil(total / PAGE_SIZE));
  const fabricanteOptions = opcoesCom(fabricantes, editing ? { id: editing.fabricante_id, nome: editing.fabricante_nome, status: editing.fabricante_status } : undefined);
  const tecnologiaOptions = opcoesCom(tecnologias, editing ? { id: editing.tecnologia_id, nome: editing.tecnologia_nome, status: editing.tecnologia_status } : undefined);
  const tipoOptions = opcoesCom(tiposAtivo, editing ? { id: editing.tipo_ativo_id, nome: editing.tipo_ativo_nome, status: editing.tipo_ativo_status } : undefined);
  const travas = editing?.travas;
  const canInativar = (item: ModeloAtivo) => perm.canDelete && item.status === 'ATIVO';
  const canReativar = (item: ModeloAtivo) => perm.canUpdate && item.status === 'INATIVO';
  const canReplicar = (item: ModeloAtivo) => item.status === 'ATIVO';

  const columns: DataTableColumn<ModeloAtivo>[] = [
    { id: 'nome', header: 'Nome', cell: item => <span className="font-medium text-slate-900">{item.nome}</span> },
    { id: 'part_number', header: 'Part Number', cell: item => <CodeChip value={item.part_number} /> },
    { id: 'codigo_produto', header: 'Código do Produto', cell: item => <CodeChip value={item.codigo_produto} /> },
    { id: 'fabricante', header: 'Fabricante', cell: item => <span className="text-slate-700">{comSituacao(item.fabricante_nome, item.fabricante_status)}</span> },
    { id: 'tecnologia', header: 'Tecnologia', cell: item => <span className="text-slate-700">{comSituacao(item.tecnologia_nome, item.tecnologia_status)}</span> },
    { id: 'tipo', header: 'Tipo de Ativo', cell: item => <span className="text-slate-700">{comSituacao(item.tipo_ativo_nome, item.tipo_ativo_status)}</span> },
    { id: 'status', header: 'Situação', cell: item => <StatusBadge domain="cadastro" status={item.status} /> },
    {
      id: 'acoes',
      header: 'Ações',
      actions: true,
      cell: item => (
        <>
          {perm.canUpdate && <IconButton label={`Editar modelo de ativo ${item.nome}`} icon={<Pencil />} onClick={() => void openEdit(item)} />}
          {canInativar(item) && (
            <IconButton label={`Inativar modelo de ativo ${item.nome}`} icon={<Ban />} className="ml-2" onClick={() => setSituacao({ item, acao: 'inativar' })} />
          )}
          {canReativar(item) && (
            <IconButton label={`Reativar modelo de ativo ${item.nome}`} icon={<RotateCcw />} className="ml-2" onClick={() => setSituacao({ item, acao: 'reativar' })} />
          )}
          {canReplicar(item) && (
            <IconButton label={`Replicar modelo de ativo ${item.nome}`} icon={<Copy />} className="ml-2" onClick={() => setReplicando(item)} />
          )}
        </>
      ),
    },
  ];

  return (
    <div className="space-y-4">
      <div className="flex justify-end">
        <Button variant="secondary" leftIcon={<ClipboardCheck className="h-4 w-4" aria-hidden="true" />} onClick={() => setRelatorioOpen(true)}>
          Relatório de verificação
        </Button>
      </div>

      {/* filtros: busca única + Situação; o resto em "Mais filtros" (padrão global de filtros) */}
      <FilterBar
        search={{
          label: 'Buscar modelos de ativo',
          value: search,
          onChange: setSearch,
          placeholder: 'Nome, descrição, Part Number, Código do Produto, fabricante, tecnologia ou tipo...',
        }}
        primary={(
          <Field label="Situação">
            <Select value={statusFilter} onChange={(e) => setStatusFilter(e.target.value)} placeholder="Todas as situações" options={STATUS_OPTIONS} />
          </Field>
        )}
        moreCount={moreCount}
        hasFilters={hasFilters}
        onClear={clearFilters}
      >
        <Field label="Fabricante">
          <SearchableSelect options={fabricanteOptions} value={filterFab} onChange={setFilterFab} placeholder="Todos os fabricantes" emptyLabel="Todos os fabricantes" />
        </Field>
        <Field label="Tecnologia">
          <SearchableSelect options={tecnologiaOptions} value={filterTec} onChange={setFilterTec} placeholder="Todas as tecnologias" emptyLabel="Todas as tecnologias" />
        </Field>
        <Field label="Tipo de ativo">
          <SearchableSelect options={tipoOptions} value={filterTipo} onChange={setFilterTipo} placeholder="Todos os tipos" emptyLabel="Todos os tipos" />
        </Field>
      </FilterBar>

      {/* lista */}
      {error ? (
        <div className="rounded-xl border border-slate-200 bg-white">
          <ErrorState title="Não foi possível carregar modelos de ativo." description={error} onRetry={load} retrying={loading} />
        </div>
      ) : (
        <DataTable
          caption="Lista de modelos de ativo"
          data={items}
          columns={columns}
          getRowId={item => String(item.id)}
          loading={loading && items.length === 0}
          busy={loading && items.length > 0}
          emptyState={
            <EmptyState
              title="Nenhum registro encontrado."
              description={hasFilters ? 'Tente ajustar ou limpar os filtros.' : undefined}
              action={hasFilters ? <Button variant="secondary" onClick={clearFilters}>Limpar filtros</Button> : undefined}
            />
          }
        />
      )}

      {!error && totalPages <= 1 && <SinglePageCount total={total} pageSize={PAGE_SIZE} entity={entity} />}
      <Pagination page={page} totalPages={totalPages} total={total} pageSize={PAGE_SIZE} onPageChange={setPage} showGoTo
        itemLabel={{ singular: 'modelo de ativo', plural: 'modelos de ativo' }} />

      {/* formulário */}
      <AppDrawer
        open={formOpen}
        onClose={() => setFormOpen(false)}
        title={editing ? 'Editar modelo de ativo' : 'Novo modelo de ativo'}
        description={editing
          ? `Situação: ${statusLabel('cadastro', editing.status)}${editing.em_uso ? ' · em uso (tem Ativo)' : ''}`
          : 'O modelo é cadastrado como Ativo na empresa ativa.'}
        size="lg"
        isDirty={form.formState.isDirty}
        footer={
          <>
            <DialogCancelButton />
            <Button type="submit" form="modelo-ativo-form" loading={form.formState.isSubmitting} loadingText="Salvando...">
              Salvar
            </Button>
          </>
        }
      >
        <Form form={form} onSubmit={handleSubmit} id="modelo-ativo-form" className="space-y-4">
          <FormErrorSummary />
          <FormRootError />

          <FormField name="nome" label="Nome" required>
            {f => <Input {...f} maxLength={120} placeholder="Nome do modelo" />}
          </FormField>

          <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
            <FormField name="fabricante_id" label="Fabricante" required description={travas?.relacoes ?? undefined}>
              {f => (
                <SearchableSelect portal ref={f.ref} value={f.value} onChange={f.onChange} onBlur={f.onBlur} options={fabricanteOptions}
                  placeholder="Selecione o fabricante" disabled={!!travas?.relacoes} />
              )}
            </FormField>
            <FormField name="tecnologia_id" label="Tecnologia de Equipamento" required>
              {f => (
                <SearchableSelect portal ref={f.ref} value={f.value} onChange={f.onChange} onBlur={f.onBlur} options={tecnologiaOptions}
                  placeholder="Selecione a tecnologia" disabled={!!travas?.relacoes} />
              )}
            </FormField>
            <FormField name="tipo_ativo_id" label="Tipo de Ativo" required>
              {f => (
                <SearchableSelect portal ref={f.ref} value={f.value} onChange={f.onChange} onBlur={f.onBlur} options={tipoOptions}
                  placeholder="Selecione o tipo" disabled={!!travas?.relacoes} />
              )}
            </FormField>
          </div>

          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <FormField name="part_number" label="Part Number" required description={travas?.part_number ?? undefined}>
              {f => <Input {...f} maxLength={60} placeholder="Ex.: ABC-1234" className="font-mono" disabled={!!travas?.part_number} />}
            </FormField>
            <FormField name="codigo_produto" label="Código do Produto" required description={travas?.codigo_produto ?? undefined}>
              {f => <Input {...f} maxLength={40} placeholder="Código do produto no ERP" className="font-mono" disabled={!!travas?.codigo_produto} />}
            </FormField>
          </div>

          <FormField name="descricao" label="Descrição">
            {f => <Textarea {...f} maxLength={500} placeholder="Descrição opcional" rows={2} className="resize-none" />}
          </FormField>
        </Form>
        {editing && (canInativar(editing) || canReativar(editing) || canReplicar(editing)) && (
          <div className="mt-4 flex flex-wrap gap-2 border-t border-slate-200 pt-4">
            {canInativar(editing) && (
              <Button variant="secondary" leftIcon={<Ban className="h-4 w-4" aria-hidden="true" />} onClick={() => setSituacao({ item: editing, acao: 'inativar' })}>
                Inativar modelo
              </Button>
            )}
            {canReativar(editing) && (
              <Button variant="secondary" leftIcon={<RotateCcw className="h-4 w-4" aria-hidden="true" />} onClick={() => setSituacao({ item: editing, acao: 'reativar' })}>
                Reativar modelo
              </Button>
            )}
            {canReplicar(editing) && (
              <Button variant="secondary" leftIcon={<Copy className="h-4 w-4" aria-hidden="true" />} onClick={() => setReplicando(editing)}>
                Replicar modelo
              </Button>
            )}
          </div>
        )}
        {editing && (
          <div className="mt-4">
            <HistorySection key={historyKey} resource="cadastros/modelos-ativo" recordId={editing.id}
              fieldLabels={HISTORY_FIELD_LABELS['cadastros/modelos-ativo']} formatValue={historyFormatter('cadastros/modelos-ativo')} />
          </div>
        )}
      </AppDrawer>

      {situacao && (
        <SituacaoModal
          entity={{ singular: 'modelo', plural: 'modelos', feminine: false }}
          nome={situacao.item.nome}
          acao={situacao.acao}
          efeito={situacao.acao === 'inativar'
            ? 'O modelo inativo sai das opções do Ativo, mas continua nos ativos em que já está gravado, com "(inativo)".'
            : 'O modelo volta às opções do Ativo.'}
          onClose={() => setSituacao(null)}
          onConfirm={async justificativa => {
            const call = situacao.acao === 'inativar' ? modelosAtivoService.inativar : modelosAtivoService.reativar;
            const res = await call(situacao.item.id, justificativa);
            notify.success(situacao.acao === 'inativar' ? 'Modelo de ativo inativado com sucesso.' : 'Modelo de ativo reativado com sucesso.');
            afterSituacao(res.data.data);
          }}
        />
      )}

      {replicando && (
        <ModeloReplicaModal
          nome={`${replicando.nome}${replicando.part_number ? ` [${replicando.part_number}]` : ''}`}
          carregarPrevia={() => modelosAtivoService.previaReplica(replicando.id).then(r => r.data.data)}
          replicar={(empresas, confirmar) => modelosAtivoService.replicar(replicando.id, empresas, confirmar).then(r => r.data.data)}
          onClose={() => setReplicando(null)}
        />
      )}

      {relatorioOpen && (
        <RelatorioVerificacao
          onClose={() => setRelatorioOpen(false)}
          onCorrigirModelo={id => { setRelatorioOpen(false); void openEdit({ id } as ModeloAtivo); }}
        />
      )}
    </div>
  );
};

// ─── Relatório de verificação da conversão (CAT-05), da empresa ativa ─────────

const CADASTRO_LABEL: Record<CatalogoConversaoItem['cadastro'], string> = {
  fabricantes: 'Fabricante',
  tecnologias: 'Tecnologia de Equipamento',
  tipos_ativo: 'Tipo de Ativo',
  modelos_ativo: 'Modelo',
};
const CADASTRO_TAB: Record<Exclude<CatalogoConversaoItem['cadastro'], 'modelos_ativo'>, TabKey> = {
  fabricantes: 'fabricantes',
  tecnologias: 'tecnologias',
  tipos_ativo: 'tipos-ativo',
};

const RelatorioVerificacao: React.FC<{ onClose: () => void; onCorrigirModelo: (id: number) => void }> = ({ onClose, onCorrigirModelo }) => {
  const navigate = useNavigate();
  const [relatorio, setRelatorio] = useState<CatalogoConversaoRelatorio | null>(null);
  const [erro, setErro] = useState<string | null>(null);

  useEffect(() => {
    let ativo = true;
    Promise.resolve(modelosAtivoService.relatorioConversao())
      .then(res => { if (ativo) setRelatorio(res.data.data); })
      .catch(err => { if (ativo) setErro(toApiError(err, 'Não foi possível carregar o relatório de verificação.').message); });
    return () => { ativo = false; };
  }, []);

  const corrigir = (item: CatalogoConversaoItem) => {
    if (item.cadastro === 'modelos_ativo') onCorrigirModelo(item.id);
    else navigate(`/cadastros/${CADASTRO_TAB[item.cadastro]}?editar=${item.id}`);
  };

  return (
    <AppDrawer open onClose={onClose} title="Relatório de verificação do catálogo" description="Pendências da empresa ativa para a conversão do catálogo atual." size="lg">
      {erro ? (
        <ErrorState title="Não foi possível carregar o relatório de verificação." description={erro} />
      ) : !relatorio ? (
        <p role="status" className="text-sm text-slate-600">Carregando...</p>
      ) : (
        <div className="space-y-4">
          <p className="text-sm text-slate-700">
            {relatorio.conversao_executada
              ? 'A conversão do catálogo já foi executada.'
              : 'Antes da conversão, o Part Number e o Código do Produto listados aqui podem ser corrigidos na edição do modelo, mesmo em uso.'}
          </p>
          {relatorio.pendencias.length === 0 ? (
            <EmptyState compact title="Nenhuma pendência." />
          ) : (
            <ul className="divide-y divide-slate-200 rounded-lg border border-slate-200" aria-label="Pendências do relatório de verificação">
              {relatorio.pendencias.map(item => (
                <li key={`${item.cadastro}-${item.id}`} className="flex flex-wrap items-start justify-between gap-2 px-3 py-2 text-sm">
                  <div className="min-w-0">
                    <p className="font-medium text-slate-900">
                      {CADASTRO_LABEL[item.cadastro]}: <span className="break-words">{item.nome}</span>
                      {item.part_number ? <span className="ml-1 font-mono text-xs text-slate-600">[{item.part_number}]</span> : null}
                      {item.excluido ? <span className="ml-1 text-xs text-slate-600">(excluído, com uso)</span> : null}
                    </p>
                    <p className="text-slate-700">{item.descricao_motivos.join('; ')}</p>
                  </div>
                  {!item.excluido && <Button size="sm" variant="secondary" onClick={() => corrigir(item)}>Corrigir</Button>}
                </li>
              ))}
            </ul>
          )}
        </div>
      )}
    </AppDrawer>
  );
};

// ─── Main Page ────────────────────────────────────────────────────────────────

export const CadastrosAuxiliares: React.FC = () => {
  const { tab } = useParams<{ tab: string }>();
  const navigate = useNavigate();
  const { activeBU, permissions } = useAuth();
  const [createRequest, setCreateRequest] = useState(0);

  const activeTab: TabKey | null = !tab ? 'fabricantes' : isTabKey(tab) ? tab : null;
  const info = activeTab ? TAB_INFO[activeTab] : null;
  const activePerm = useModulePermission(info?.moduleName ?? '');

  if (!activeTab || !info) {
    return (
      <NotFoundState
        headingLevel="h1"
        description="Este cadastro do catálogo não existe ou mudou de endereço."
        action={<Button asChild variant="secondary"><Link to="/cadastros/fabricantes">Ir para Fabricantes</Link></Button>}
      />
    );
  }

  if (!activeBU) {
    return (
      <div className="space-y-5">
        <PageHeader title="Catálogo de Equipamentos" documentTitle={info.title} />
        <EmptyState title="Nenhuma empresa ativa" description="Selecione a empresa no menu superior para acessar o catálogo de equipamentos." />
      </div>
    );
  }

  const permList = Array.isArray(permissions) ? permissions : [];
  const canReadTab = (key: TabKey) => permList.some(p => p.module_name === TAB_INFO[key].moduleName && p.can_read);
  const visibleTabs = TAB_KEYS.filter(key => key === activeTab || canReadTab(key));
  const buId = activeBU.business_unit_id;

  const renderTab = (key: TabKey) => {
    switch (key) {
      case 'fabricantes':
        return <SimpleTab tab="fabricantes" service={fabricantesService} activeBUId={buId} createRequest={createRequest} />;
      case 'tecnologias':
        return <SimpleTab tab="tecnologias" service={tecnologiasService} activeBUId={buId} createRequest={createRequest} />;
      case 'tipos-ativo':
        return <SimpleTab tab="tipos-ativo" service={tiposAtivoService} activeBUId={buId} createRequest={createRequest} />;
      case 'modelos-ativo':
        return <ModelosAtivoTab activeBUId={buId} createRequest={createRequest} />;
    }
  };

  return (
    <div className="space-y-5">
      <PageHeader
        title="Catálogo de Equipamentos"
        documentTitle={info.title}
        description={info.subtitle}
        meta={
          <FavoritePageButton
            moduleName={info.moduleName}
            favoriteKey={info.route.replace('/cadastros/', 'cadastros-')}
            label={info.title}
            route={info.route}
            icon={info.icon}
          />
        }
        actions={activePerm.canRead && activePerm.canCreate ? (
          <Button leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />} onClick={() => setCreateRequest(n => n + 1)}>
            {activeTab === 'modelos-ativo' ? 'Novo modelo de ativo' : novoLabel(info.entity)}
          </Button>
        ) : undefined}
      />

      <Tabs value={activeTab} onValueChange={(value) => navigate(`/cadastros/${value}`)} activationMode="manual">
        <TabsList aria-label="Cadastros do catálogo de equipamentos">
          {visibleTabs.map(key => (
            <TabsTrigger key={key} value={key}>{TAB_INFO[key].title}</TabsTrigger>
          ))}
        </TabsList>
        {visibleTabs.map(key => (
          <TabsContent key={key} value={key}>
            {key === activeTab && renderTab(key)}
          </TabsContent>
        ))}
      </Tabs>
    </div>
  );
};
