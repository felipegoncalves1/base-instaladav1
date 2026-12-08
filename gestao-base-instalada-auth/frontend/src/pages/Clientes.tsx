import React, { useCallback, useEffect, useRef, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { AlertTriangle, Building2, Check, CircleOff, ExternalLink, Link2, Lock, Pencil, Plus, RotateCcw } from 'lucide-react';
import { z } from 'zod';
import { useAuth } from '../context/AuthContext';
import { AppDrawer } from '../components/AppDrawer';
import { AppModal } from '../components/AppModal';
import { ExportButton } from '../components/ExportButton';
import { FavoritePageButton } from '../components/FavoritePageButton';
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
  FormAlert,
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
  type SortingRule,
  applyApiErrors,
} from '../components/ui';
import {
  clientesService,
  type Cliente,
  type ClienteDetalhe,
  type ClientePayload,
  type ListClientesParams,
} from '../services/clientesService';
import { CLIENTE_ORIGEM_LABEL, CLIENTE_TIPOS, CLIENTE_TIPO_LABEL, clienteLogradouro, clienteQueryParams } from '../utils/clientes';
import { projetosService, type Projeto } from '../services/projetosService';
import { contratosService, type Contrato } from '../services/contratosService';
import { toApiError } from '../services/apiError';
import { isCNPJFormat, maskCEP, maskCNPJ, normalizeCNPJ } from '../utils/masks';
import { formatCNPJ, formatDate, formatDateTime, pluralize } from '../utils/format';
import { statusOptions } from '../utils/statusRegistry';
import { useDebouncedValue } from '../hooks/useDebouncedValue';
import { useRestorableState } from '../hooks/useRestorableState';
import { offerReloadOnConflict } from '../hooks/useRecordVersion';

// ─── Clientes (bloco B06 — CLI-01, CLI-02, CLI-03, CLI-08; bloco B07 — CLI-06) ─
// Cada loja é um Cliente, identificada pelo Código de Terceiros do Protheus
// (CCCCCC/LL), com o endereço em campos. Projetos e Contratos não ficam no
// cadastro (vínculos: tela "Vínculos de Clientes", CLI-04). O código não muda com
// vínculo ou ciclo, nem na origem Integração. A lista vale para toda a empresa; o
// detalhe mostra os Vínculos de Cliente (com a permissão `vinculos_clientes`) e os
// ciclos dos Projetos permitidos ao usuário. A situação muda só por "Inativar"
// (permissão excluir) e "Reativar" (permissão alterar), com justificativa: a
// inativação não exclui e encerra os Vínculos de Cliente Ativos (CLI-06).

function useModulePermission(moduleName: string) {
  const { permissions } = useAuth();
  const perm = (Array.isArray(permissions) ? permissions : []).find(p => p.module_name === moduleName);
  return { canRead: !!perm?.can_read, canCreate: !!perm?.can_create, canUpdate: !!perm?.can_update, canDelete: !!perm?.can_delete };
}

const PAGE_SIZE = 10;
const UFS = ['AC', 'AL', 'AP', 'AM', 'BA', 'CE', 'DF', 'ES', 'GO', 'MA', 'MT', 'MS', 'MG', 'PA', 'PB', 'PR', 'PE', 'PI', 'RJ', 'RN', 'RS', 'RO', 'RR', 'SC', 'SP', 'SE', 'TO'];
const UF_OPTIONS = UFS.map(uf => ({ value: uf, label: uf }));
const STATUS_OPTIONS = statusOptions('cadastro', ['ATIVO', 'INATIVO']);
const TIPO_OPTIONS = CLIENTE_TIPOS.map(t => ({ value: t, label: CLIENTE_TIPO_LABEL[t] }));
/** CLI-07: o filtro das lojas sem Código de Terceiros (as convertidas pendentes). */
const CODIGO_OPTIONS = [{ value: 'SEM', label: 'Sem Código de Terceiros' }];

/** Avisos do cadastro (CLI-07): "Endereço a completar" e "Código de Terceiros obrigatório". */
const Avisos: React.FC<{ avisos?: string[] }> = ({ avisos }) => (avisos && avisos.length > 0 ? (
  <span className="mt-0.5 flex flex-wrap gap-1">
    {avisos.map(a => (
      <span key={a} className="inline-flex items-center gap-1 rounded bg-warning-bg px-1.5 py-0.5 text-xs font-medium text-warning-fg">
        <AlertTriangle className="h-3 w-3" aria-hidden="true" />{a}
      </span>
    ))}
  </span>
) : null);
const FORM_ID = 'form-cliente';

const SORT_FIELDS: Record<string, string> = {
  razao_social: 'razao_social', nome_fantasia: 'nome_fantasia', cnpj: 'cnpj', codigo_terceiros: 'codigo_terceiros', cidade: 'cidade', uf: 'uf',
  status: 'status',
};

export const CODIGO_FORMATO_MESSAGE = 'Informe o Código de Terceiros no formato 000000/00 (cliente/loja).';
export const CNPJ_INVALIDO_MESSAGE = 'O CNPJ informado é inválido.';
const obrigatorio = (campo: string) => `O campo ${campo} é obrigatório.`;
const maximo = (campo: string, n: number) => `O campo ${campo} permite no máximo ${n} caracteres.`;

// ─── Tela ─────────────────────────────────────────────────────────────────────

export const Clientes: React.FC = () => {
  const { activeBU } = useAuth();
  const perm = useModulePermission('clientes');
  const [searchParams] = useSearchParams();
  const [reloadKey, setReloadKey] = useState(0);
  const [detalheId, setDetalheId] = useState<number | null>(null);
  const [formState, setFormState] = useState<{ open: boolean; cliente: ClienteDetalhe | null }>({ open: false, cliente: null });
  // Bloco B14 (ABI-03): o link da prévia da Solicitação do OE abre o cadastro já preenchido com os dados recebidos (?action=new&codigo_terceiros=...).
  const [inicial, setInicial] = useState<Partial<ClienteFormValues> | null>(null);
  const [situacao, setSituacao] = useState<{ cliente: Cliente; acao: SituacaoAcao } | null>(null);

  const reload = () => setReloadKey(k => k + 1);

  // Atalho das Ações Rápidas (?action=new) abre o formulário de criação.
  useEffect(() => {
    if (searchParams.get('action') === 'new' && perm.canCreate) {
      const valores = Object.fromEntries((['razao_social', 'nome_fantasia', 'cnpj', 'endereco', 'numero', 'complemento', 'bairro', 'cidade', 'uf', 'cep', 'codigo_terceiros'] as const)
        .map(c => [c, searchParams.get(c) ?? ''] as const).filter(([, v]) => v !== '')) as Partial<ClienteFormValues>;
      if (valores.cnpj) valores.cnpj = maskCNPJ(valores.cnpj);
      if (Object.keys(valores).length > 0) setInicial(valores);
      setFormState({ open: true, cliente: null });
    }
  }, []);

  const abrirEdicao = async (id: number) => {
    try {
      const res = await clientesService.getById(id);
      setFormState({ open: true, cliente: res.data.data as ClienteDetalhe });
    } catch (err) {
      notify.error(toApiError(err, 'Não foi possível carregar os dados do cliente.').message);
    }
  };


  const header = (
    <PageHeader
      title="Clientes"
      description="Lojas da empresa, identificadas pelo Código de Terceiros do Protheus, com o endereço completo."
      meta={<FavoritePageButton moduleName="clientes" favoriteKey="clientes" label="Clientes" route="/clientes" icon="user-check" />}
      actions={perm.canCreate && activeBU ? (
        <Button leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />} onClick={() => setFormState({ open: true, cliente: null })}>
          Novo cliente
        </Button>
      ) : undefined}
    />
  );

  if (!activeBU) {
    return (
      <div className="space-y-5">
        {header}
        <EmptyState
          icon={<Building2 className="h-6 w-6" />}
          title="Nenhuma empresa ativa"
          description="Selecione a empresa no menu superior para acessar os clientes."
        />
      </div>
    );
  }

  return (
    <div className="space-y-5">
      {header}
      <ListaClientes
        reloadKey={reloadKey}
        onOpen={setDetalheId}
        onEdit={id => void abrirEdicao(id)}
        onSituacao={(cliente, acao) => setSituacao({ cliente, acao })}
      />

      <ClienteDetalheDrawer
        id={detalheId}
        reloadKey={reloadKey}
        onClose={() => setDetalheId(null)}
        onEdit={cliente => setFormState({ open: true, cliente })}
        onSituacao={(cliente, acao) => setSituacao({ cliente, acao })}
      />

      <ClienteFormDrawer
        open={formState.open}
        cliente={formState.cliente}
        inicial={formState.cliente ? undefined : inicial ?? undefined}
        onClose={() => { setFormState({ open: false, cliente: null }); setInicial(null); }}
        onSaved={id => {
          setFormState({ open: false, cliente: null });
          reload();
          setDetalheId(id);
        }}
        onReload={id => void abrirEdicao(id)}
      />

      {situacao && (
        <ClienteSituacaoModal
          cliente={situacao.cliente}
          acao={situacao.acao}
          onClose={() => setSituacao(null)}
          onChanged={() => {
            setSituacao(null);
            reload();
          }}
        />
      )}
    </div>
  );
};

// ─── Lista (CLI-03) ───────────────────────────────────────────────────────────

const ListaClientes: React.FC<{
  reloadKey: number;
  onOpen: (id: number) => void;
  onEdit: (id: number) => void;
  onSituacao: (cliente: Cliente, acao: SituacaoAcao) => void;
}> = ({ reloadKey, onOpen, onEdit, onSituacao }) => {
  const perm = useModulePermission('clientes');
  // AJ-CLI-01 (bloco B09): a lista vale para a empresa toda; os filtros "Projeto" e "Contrato" oferecem só os do contexto (com Projeto ativo, só
  // ele; com "Todos os Projetos", os da abrangência) — o servidor devolve vazio para um Projeto fora do contexto.
  const { activeProject } = useAuth();
  const projetoAtivoId = activeProject?.id ?? null;
  const [page, setPage] = useRestorableState('clientes', 'page', 1);
  const [search, setSearch] = useRestorableState('clientes', 'search', '');
  const [rede, setRede] = useRestorableState('clientes', 'rede', '');
  const [uf, setUf] = useRestorableState('clientes', 'uf', '');
  const [status, setStatus] = useRestorableState('clientes', 'filterStatus', '');
  const [projetoId, setProjetoId] = useRestorableState('clientes', 'filterProjetoId', '');
  const [contratoId, setContratoId] = useRestorableState('clientes', 'filterContratoId', '');
  const [codigo, setCodigo] = useRestorableState('clientes', 'filterCodigo', '');
  const [sorting, setSorting] = useRestorableState<SortingRule[]>('clientes', 'sorting', [{ id: 'razao_social', desc: false }]);
  const debouncedSearch = useDebouncedValue(search.trim());
  const debouncedRede = useDebouncedValue(rede.trim());

  const [items, setItems] = useState<Cliente[]>([]);
  const [total, setTotal] = useState(0);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [retry, setRetry] = useState(0);
  const [projetos, setProjetos] = useState<Projeto[]>([]);
  const [contratos, setContratos] = useState<Contrato[]>([]);
  const requestRef = useRef(0);

  useEffect(() => {
    if (projetoAtivoId) { setProjetos([]); return; } // a única opção é o Projeto ativo
    projetosService.list({ pageSize: 200 })
      .then(res => setProjetos(res.data?.data?.data ?? []))
      .catch(() => setProjetos([]));
  }, [projetoAtivoId]);

  useEffect(() => {
    contratosService.list({ pageSize: 200, projeto_id: projetoId ? Number(projetoId) : undefined })
      .then(res => setContratos(res.data?.data?.data ?? []))
      .catch(() => setContratos([]));
  }, [projetoId]);

  const sortField = sorting[0] ? SORT_FIELDS[sorting[0].id] ?? 'razao_social' : 'razao_social';
  const sortOrder: 'asc' | 'desc' = sorting[0]?.desc ? 'desc' : 'asc';
  const filtros: ListClientesParams = {
    search: debouncedSearch || undefined,
    rede: debouncedRede || undefined,
    uf: uf || undefined,
    status: status || undefined,
    projeto_id: projetoId ? Number(projetoId) : undefined,
    contrato_id: contratoId ? Number(contratoId) : undefined,
    sem_codigo_terceiros: codigo === 'SEM' || undefined,
    sort: sortField,
    order: sortOrder,
  };
  const paramsKey = [debouncedSearch, debouncedRede, uf, status, projetoId, contratoId, codigo, sortField, sortOrder].join('|');

  // Filtro alterado → volta à página 1 antes de consultar. Só a resposta da última consulta é exibida (UX-031).
  const lastKey = useRef(paramsKey);
  useEffect(() => {
    if (lastKey.current !== paramsKey) {
      lastKey.current = paramsKey;
      if (page !== 1) { setPage(1); return; }
    }
    const requestId = ++requestRef.current;
    setLoading(true);
    setError(null);
    clientesService.list({ ...filtros, page, pageSize: PAGE_SIZE })
      .then(res => {
        if (requestId !== requestRef.current) return;
        setItems(res.data?.data?.data ?? []);
        setTotal(res.data?.data?.total ?? 0);
      })
      .catch(err => {
        if (requestId !== requestRef.current) return;
        setError(toApiError(err, 'Verifique sua conexão e tente novamente.').message);
      })
      .finally(() => {
        if (requestId === requestRef.current) setLoading(false);
      });
  }, [paramsKey, page, reloadKey, retry]);

  // "Mais filtros": Rede, UF, Projeto, Contrato e Código de Terceiros (a busca e o Status ficam à vista).
  const moreCount = [rede.trim(), uf, projetoId, contratoId, codigo].filter(Boolean).length;
  const hasFilters = !!(search.trim() || status || moreCount > 0);
  const clearFilters = () => { setSearch(''); setRede(''); setUf(''); setStatus(''); setProjetoId(''); setContratoId(''); setCodigo(''); };
  const totalPages = Math.max(1, Math.ceil(total / PAGE_SIZE));
  const showActions = perm.canUpdate || perm.canDelete;

  const columns: DataTableColumn<Cliente>[] = [
    {
      id: 'razao_social', header: 'Razão Social', sortable: true, accessor: c => c.razao_social,
      cell: c => (
        <>
          <span className="block max-w-[16rem] truncate font-medium text-slate-900" title={c.razao_social}>{c.razao_social}</span>
          <Avisos avisos={c.avisos} />
        </>
      ),
    },
    {
      id: 'nome_fantasia', header: 'Nome Fantasia', sortable: true, accessor: c => c.nome_fantasia ?? null,
      cell: c => <span className="block max-w-[12rem] truncate text-slate-700" title={c.nome_fantasia ?? undefined}>{c.nome_fantasia || '—'}</span>,
    },
    { id: 'cnpj', header: 'CNPJ', sortable: true, accessor: c => c.cnpj, className: 'whitespace-nowrap tabular-nums text-slate-700', cell: c => formatCNPJ(c.cnpj) },
    {
      id: 'codigo_terceiros', header: 'Código de Terceiros', sortable: true, accessor: c => c.codigo_terceiros ?? null,
      cell: c => c.codigo_terceiros
        ? <span className="whitespace-nowrap font-mono text-xs text-slate-800">{c.codigo_terceiros}</span>
        : <span className="text-slate-600">—</span>,
    },
    { id: 'cidade', header: 'Cidade', sortable: true, accessor: c => c.cidade ?? null, cell: c => <span className="text-slate-700">{c.cidade || '—'}</span> },
    { id: 'uf', header: 'UF', sortable: true, accessor: c => c.uf ?? null, cell: c => <span className="text-slate-700">{c.uf || '—'}</span> },
    { id: 'status', header: 'Status', sortable: true, accessor: c => c.status, cell: c => <StatusBadge domain="cadastro" status={c.status} /> },
  ];
  if (showActions) {
    columns.push({
      id: 'acoes',
      header: 'Ações',
      actions: true,
      cell: c => (
        <>
          {perm.canUpdate && (
            <IconButton label={`Editar cliente ${c.razao_social}`} icon={<Pencil />} onClick={() => onEdit(c.id)} />
          )}
          {perm.canDelete && c.status === 'ATIVO' && (
            <IconButton
              label={`Inativar cliente ${c.razao_social}`}
              icon={<CircleOff />}
              onClick={() => onSituacao(c, 'inativar')}
              className={perm.canUpdate ? 'ml-2' : undefined}
            />
          )}
          {perm.canUpdate && c.status === 'INATIVO' && (
            <IconButton
              label={`Reativar cliente ${c.razao_social}`}
              icon={<RotateCcw />}
              onClick={() => onSituacao(c, 'reativar')}
              className="ml-2"
            />
          )}
        </>
      ),
    });
  }

  return (
    <div className="space-y-4">
      {/* Filtros: busca única + Status; o resto em "Mais filtros" (padrão global de filtros). */}
      <FilterBar
        restoreKey="clientes"
        search={{
          label: 'Buscar clientes',
          value: search,
          onChange: setSearch,
          placeholder: 'Razão social, nome fantasia, CNPJ, Código de Terceiros ou cidade...',
        }}
        primary={(
          <Field label="Status">
            <Select placeholder="Todos os status" options={STATUS_OPTIONS} value={status} onChange={e => setStatus(e.target.value)} />
          </Field>
        )}
        moreCount={moreCount}
        hasFilters={hasFilters}
        onClear={clearFilters}
      >
        <Field label="Rede" description="Código do cliente (ex.: 244) ou raiz do CNPJ (ex.: 12.345.678).">
          <Input value={rede} onChange={e => setRede(e.target.value)} placeholder="Todas as lojas" />
        </Field>
        <Field label="UF">
          <SearchableSelect options={UF_OPTIONS} value={uf} onChange={setUf} placeholder="Todas as UFs" emptyLabel="Todas as UFs" />
        </Field>
        <Field label="Projeto" description={activeProject ? 'Lojas com Vínculo de Cliente Ativo no Projeto ativo.' : undefined}>
          <SearchableSelect
            options={activeProject
              ? [{ value: String(activeProject.id), label: `${activeProject.codigo} — ${activeProject.nome}` }]
              : projetos.map(p => ({ value: String(p.id), label: `${p.codigo_projeto} — ${p.nome_projeto}` }))}
            value={projetoId}
            onChange={v => { setProjetoId(v); setContratoId(''); }}
            placeholder="Todos os projetos"
            emptyLabel="Todos os projetos"
          />
        </Field>
        <Field label="Contrato">
          <SearchableSelect
            options={contratos.map(c => ({ value: String(c.id), label: c.numero_contrato }))}
            value={contratoId}
            onChange={setContratoId}
            placeholder="Todos os contratos"
            emptyLabel="Todos os contratos"
          />
        </Field>
        <Field label="Código de Terceiros">
          <Select placeholder="Com e sem código" options={CODIGO_OPTIONS} value={codigo} onChange={e => setCodigo(e.target.value)} />
        </Field>
      </FilterBar>

      {error ? (
        <div className="rounded-xl border border-slate-200 bg-white">
          <ErrorState title="Não foi possível carregar clientes." description={error} onRetry={() => setRetry(r => r + 1)} retrying={loading} />
        </div>
      ) : (
        <DataTable
          caption="Lista de clientes"
          tableKey="clientes"
          data={items}
          columns={columns}
          getRowId={c => String(c.id)}
          onRowClick={c => onOpen(c.id)}
          rowLabel={c => `Abrir cliente ${c.razao_social}`}
          loading={loading && items.length === 0}
          busy={loading && items.length > 0}
          sorting={sorting}
          onSortingChange={setSorting}
          manualSorting
          toolbar={<ExportButton url="/v1/clientes/export" fileName="clientes.xlsx" params={clienteQueryParams(filtros)} />}
          emptyState={
            <EmptyState
              compact
              title={hasFilters ? 'Nenhum cliente encontrado para os filtros aplicados.' : 'Nenhum cliente cadastrado nesta empresa.'}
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
        showGoTo
        itemLabel={{ singular: 'cliente', plural: 'clientes' }}
        aria-label="Paginação de clientes"
      />
    </div>
  );
};

// ─── Detalhe (CLI-03, CLI-08) ─────────────────────────────────────────────────

const Info: React.FC<{ label: string; children: React.ReactNode; wide?: boolean }> = ({ label, children, wide }) => (
  <div className={wide ? 'min-w-0 sm:col-span-2' : 'min-w-0'}>
    <dt className="text-xs font-medium text-slate-600">{label}</dt>
    <dd className="mt-0.5 break-words text-sm text-slate-900">{children}</dd>
  </div>
);

function enderecoCompleto(c: ClienteDetalhe): string {
  const cidade = [c.cidade, c.uf].filter(Boolean).join('/');
  return [clienteLogradouro(c), c.bairro, cidade, c.cep].filter(Boolean).join(' — ');
}

const ClienteDetalheDrawer: React.FC<{
  id: number | null;
  reloadKey: number;
  onClose: () => void;
  onEdit: (cliente: ClienteDetalhe) => void;
  onSituacao: (cliente: ClienteDetalhe, acao: SituacaoAcao) => void;
}> = ({ id, reloadKey, onClose, onEdit, onSituacao }) => {
  const perm = useModulePermission('clientes');
  const permCiclos = useModulePermission('base_instalada');
  const permVinculos = useModulePermission('vinculos_clientes');
  // AJ-CLI-01: os vínculos e os ciclos do detalhe são só os do contexto (o servidor filtra); com Projeto ativo, a tela diz qual.
  const { activeProject } = useAuth();
  const doContexto = activeProject ? ` do Projeto ativo ${activeProject.codigo}` : '';
  const navigate = useNavigate();
  const [cliente, setCliente] = useState<ClienteDetalhe | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    if (id === null) return;
    setError(null);
    try {
      const res = await clientesService.getById(id);
      setCliente(res.data.data as ClienteDetalhe);
    } catch (err) {
      setError(toApiError(err, 'Não foi possível carregar o cliente.').message);
    }
  }, [id]);

  useEffect(() => {
    setCliente(null);
    void load();
  }, [load, reloadKey]);

  return (
    <AppDrawer
      open={id !== null}
      onClose={onClose}
      title={cliente ? cliente.razao_social : 'Cliente'}
      description={cliente ? [cliente.nome_fantasia, cliente.codigo_terceiros].filter(Boolean).join(' · ') || undefined : undefined}
      size="lg"
      footer={
        <>
          <DialogCancelButton>Fechar</DialogCancelButton>
          {cliente && perm.canDelete && cliente.status === 'ATIVO' && (
            <Button variant="secondary" leftIcon={<CircleOff className="h-4 w-4" aria-hidden="true" />} onClick={() => onSituacao(cliente, 'inativar')}>
              Inativar
            </Button>
          )}
          {cliente && perm.canUpdate && cliente.status === 'INATIVO' && (
            <Button variant="secondary" leftIcon={<RotateCcw className="h-4 w-4" aria-hidden="true" />} onClick={() => onSituacao(cliente, 'reativar')}>
              Reativar
            </Button>
          )}
          {cliente && perm.canUpdate && (
            <Button leftIcon={<Pencil className="h-4 w-4" aria-hidden="true" />} onClick={() => onEdit(cliente)}>
              Editar
            </Button>
          )}
        </>
      }
    >
      {error ? (
        <ErrorState title="Não foi possível carregar o cliente." description={error} onRetry={() => void load()} />
      ) : !cliente ? (
        <p role="status" className="text-sm text-slate-600">Carregando...</p>
      ) : (
        <div className="space-y-6">
          {cliente.avisos && cliente.avisos.length > 0 && (
            <FormAlert tone="warning">
              {cliente.avisos.join(' · ')}.
              {cliente.codigo_loja_planilha && !cliente.codigo_terceiros && ` Código da loja na planilha: ${cliente.codigo_loja_planilha}.`}
            </FormAlert>
          )}
          <dl className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <Info label="Razão Social">{cliente.razao_social}</Info>
            <Info label="Nome Fantasia">{cliente.nome_fantasia || '—'}</Info>
            <Info label="CNPJ"><span className="tabular-nums">{formatCNPJ(cliente.cnpj)}</span></Info>
            <Info label="Código de Terceiros">
              {cliente.codigo_terceiros ? <span className="font-mono">{cliente.codigo_terceiros}</span> : 'Não informado'}
            </Info>
            <Info label="Status"><StatusBadge domain="cadastro" status={cliente.status} /></Info>
            <Info label="Origem">{CLIENTE_ORIGEM_LABEL[cliente.origem ?? ''] ?? cliente.origem}</Info>
            <Info label="Tipo">{cliente.tipo ? CLIENTE_TIPO_LABEL[cliente.tipo] ?? cliente.tipo : '—'}</Info>
            <Info label="Data de Cadastro">{formatDateTime(cliente.created_at)}</Info>
            <Info label="Endereço" wide>{enderecoCompleto(cliente)}</Info>
            <Info label="Responsável" wide>
              {[cliente.responsavel_nome, cliente.responsavel_email, cliente.responsavel_telefone].filter(Boolean).join(' · ') || '—'}
            </Info>
            {cliente.codigo_loja_planilha && <Info label="Código da loja na planilha"><span className="font-mono">{cliente.codigo_loja_planilha}</span></Info>}
            {cliente.localidade_origem_id && <Info label="Localidade de origem">Convertido da Localidade #{cliente.localidade_origem_id}</Info>}
            {cliente.observacao && <Info label="Observação" wide>{cliente.observacao}</Info>}
          </dl>

          {cliente.vinculos_visiveis && (
          <section aria-labelledby="cliente-vinculos" className="space-y-2">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h3 id="cliente-vinculos" className="text-sm font-semibold text-slate-900">Vínculos{doContexto} ({cliente.vinculos.length})</h3>
              <span className="flex flex-wrap gap-2">
                {permVinculos.canCreate && cliente.status === 'ATIVO' && (
                  <Button
                    variant="ghost"
                    size="sm"
                    leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />}
                    onClick={() => navigate(`/vinculos-clientes?cliente_id=${cliente.id}&action=new`)}
                  >
                    Novo vínculo
                  </Button>
                )}
                <Button
                  variant="ghost"
                  size="sm"
                  leftIcon={<Link2 className="h-4 w-4" aria-hidden="true" />}
                  onClick={() => navigate(`/vinculos-clientes?cliente_id=${cliente.id}`)}
                >
                  Ver em Vínculos de Clientes
                </Button>
              </span>
            </div>
            {cliente.vinculos.length === 0 ? (
              <p className="text-sm text-slate-600">Nenhum vínculo com Projeto ou Contrato.</p>
            ) : (
              <div className="overflow-x-auto rounded-lg border border-slate-200">
                <table className="w-full text-sm" aria-label="Vínculos do cliente">
                  <thead className="bg-slate-50 text-left text-xs text-slate-600">
                    <tr>
                      <th scope="col" className="px-3 py-2 font-medium">Projeto</th>
                      <th scope="col" className="px-3 py-2 font-medium">Contrato</th>
                      <th scope="col" className="px-3 py-2 font-medium">Vigência Inicial</th>
                      <th scope="col" className="px-3 py-2 font-medium">Vigência Final</th>
                      <th scope="col" className="px-3 py-2 font-medium">Status</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100">
                    {cliente.vinculos.map(v => (
                      <tr key={v.id}>
                        <td className="px-3 py-2"><span className="font-mono text-xs">{v.codigo_projeto}</span> {v.nome_projeto}</td>
                        <td className="px-3 py-2">{v.numero_contrato ?? 'Todos'}</td>
                        <td className="px-3 py-2 tabular-nums">{formatDate(v.vigencia_inicial)}</td>
                        <td className="px-3 py-2 tabular-nums">{v.vigencia_final ? formatDate(v.vigencia_final) : 'Indeterminada'}</td>
                        <td className="px-3 py-2">
                          <StatusBadge domain="vinculoCliente" status={v.status} />
                          {v.encerrado_antes_do_inicio && <span className="block text-xs text-slate-600">Encerrado antes do início</span>}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </section>
          )}

          <section aria-labelledby="cliente-ciclos" className="space-y-2">
            <h3 id="cliente-ciclos" className="text-sm font-semibold text-slate-900">Ciclos da loja{doContexto} ({cliente.ciclos_total})</h3>
            {cliente.ciclos.length === 0 ? (
              <p className="text-sm text-slate-600">Nenhum ciclo desta loja.</p>
            ) : (
              <ul className="divide-y divide-slate-100 rounded-lg border border-slate-200" aria-label="Ciclos da loja">
                {cliente.ciclos.map(c => (
                  <li key={c.id} className="flex flex-wrap items-center justify-between gap-2 px-3 py-2 text-sm">
                    <span className="min-w-0 text-slate-900">
                      <span className="mr-2 font-mono text-xs font-semibold">{c.ciclo_codigo}</span>
                      {c.numero_serie ? `Série ${c.numero_serie}` : c.ativo_descricao}
                    </span>
                    <span className="flex items-center gap-2">
                      <StatusBadge domain="ciclo" status={c.status} />
                      {permCiclos.canRead && (
                        <Button
                          variant="ghost"
                          size="sm"
                          leftIcon={<ExternalLink className="h-4 w-4" aria-hidden="true" />}
                          aria-label={`Abrir ciclo ${c.ciclo_codigo}`}
                          onClick={() => navigate(`/base-instalada?busca=${encodeURIComponent(c.ciclo_codigo)}&ativo=${c.ativo_id}`)}
                        >
                          Abrir
                        </Button>
                      )}
                    </span>
                  </li>
                ))}
              </ul>
            )}
            {cliente.ciclos_total > cliente.ciclos.length && (
              <p className="text-xs text-slate-600">Mostrando os {pluralize(cliente.ciclos.length, 'ciclo', 'ciclos')} mais recentes.</p>
            )}
          </section>

          <HistorySection
            resource="clientes"
            recordId={cliente.id}
            fieldLabels={HISTORY_FIELD_LABELS.clientes}
            formatValue={historyFormatter('clientes')}
          />
        </div>
      )}
    </AppDrawer>
  );
};

// ─── Formulário (CLI-01, CLI-02, CLI-08) ──────────────────────────────────────

const CODIGO_RE = /^\d{1,6}\/\d{1,2}$/;
const CEP_RE = /^\d{5}-\d{3}$/;
const EMAIL_RE = /^[^@\s]+@[^@\s.]+(\.[^@\s.]+)+$/;

const clienteSchema = z
  .object({
    razao_social: z.string().trim().min(1, obrigatorio('Razão Social')).max(255, maximo('Razão Social', 255)),
    nome_fantasia: z.string().trim().max(255, maximo('Nome Fantasia', 255)),
    cnpj: z.string().trim().min(1, obrigatorio('CNPJ')).refine(v => !v || isCNPJFormat(v), CNPJ_INVALIDO_MESSAGE),
    endereco: z.string().trim().min(1, obrigatorio('Endereço')).max(255, maximo('Endereço', 255)),
    numero: z.string().trim().min(1, obrigatorio('Número')).max(10, maximo('Número', 10)),
    complemento: z.string().trim().max(100, maximo('Complemento', 100)),
    bairro: z.string().trim().min(1, obrigatorio('Bairro')).max(100, maximo('Bairro', 100)),
    cidade: z.string().trim().min(1, obrigatorio('Cidade')).max(100, maximo('Cidade', 100)),
    uf: z.string().min(1, obrigatorio('UF')).refine(v => !v || UFS.includes(v), 'O campo UF deve ser uma unidade federativa válida.'),
    cep: z.string().trim().min(1, obrigatorio('CEP')).refine(v => !v || CEP_RE.test(v), 'Informe o CEP no formato 00000-000.'),
    codigo_terceiros: z.string().trim().min(1, obrigatorio('Código de Terceiros')),
    /** O código gravado (edição): devolvido igual, é aceito mesmo fora do formato (cliente anterior à CLI-01). */
    codigo_original: z.string(),
    tipo: z.string(),
    responsavel_nome: z.string().trim().max(150, maximo('Responsável – Nome', 150)),
    responsavel_email: z.string().trim().max(150, maximo('Responsável – E-mail', 150))
      .refine(v => !v || EMAIL_RE.test(v), 'Informe um e-mail válido no campo Responsável – E-mail.'),
    responsavel_telefone: z.string().trim().max(20, maximo('Responsável – Telefone', 20)),
  })
  .superRefine((v, ctx) => {
    const codigo = v.codigo_terceiros.trim();
    if (codigo && codigo !== v.codigo_original && !CODIGO_RE.test(codigo))
      ctx.addIssue({ code: 'custom', path: ['codigo_terceiros'], message: CODIGO_FORMATO_MESSAGE });
  });

type ClienteFormValues = z.input<typeof clienteSchema>;

const emptyValues: ClienteFormValues = {
  razao_social: '', nome_fantasia: '', cnpj: '', endereco: '', numero: '', complemento: '', bairro: '', cidade: '', uf: '', cep: '',
  codigo_terceiros: '', codigo_original: '', tipo: '', responsavel_nome: '', responsavel_email: '', responsavel_telefone: '',
};

function toFormValues(c: ClienteDetalhe | null): ClienteFormValues {
  if (!c) return emptyValues;
  return {
    razao_social: c.razao_social ?? '',
    nome_fantasia: c.nome_fantasia ?? '',
    cnpj: maskCNPJ(c.cnpj ?? ''),
    endereco: c.endereco ?? '',
    numero: c.numero ?? '',
    complemento: c.complemento ?? '',
    bairro: c.bairro ?? '',
    cidade: c.cidade ?? '',
    uf: c.uf ?? '',
    cep: c.cep ?? '',
    codigo_terceiros: c.codigo_terceiros ?? '',
    codigo_original: c.codigo_terceiros ?? '',
    tipo: c.tipo ?? '',
    responsavel_nome: c.responsavel_nome ?? '',
    responsavel_email: c.responsavel_email ?? '',
    responsavel_telefone: c.responsavel_telefone ?? '',
  };
}

const ClienteFormDrawer: React.FC<{
  open: boolean;
  cliente: ClienteDetalhe | null;
  /** Valores iniciais do Cliente novo (o link da Solicitação do OE — bloco B14). */
  inicial?: Partial<ClienteFormValues>;
  onClose: () => void;
  onSaved: (id: number) => void;
  onReload: (id: number) => void;
}> = ({ open, cliente, inicial, onClose, onSaved, onReload }) => {
  const form = useZodForm(clienteSchema, { defaultValues: cliente ? toFormValues(cliente) : { ...emptyValues, ...inicial } });
  const { isDirty, isSubmitting } = form.formState;
  const editando = cliente !== null;
  const codigoBloqueado = !!cliente?.codigo_terceiros_bloqueado;
  const enderecoNumaLinha = editando && !cliente?.numero;

  useEffect(() => {
    if (open) form.reset(cliente ? toFormValues(cliente) : { ...emptyValues, ...inicial });
  }, [open, cliente, inicial]);

  const onSubmit = async (values: z.output<typeof clienteSchema>) => {
    const payload: ClientePayload = {
      razao_social: values.razao_social.trim(),
      nome_fantasia: values.nome_fantasia.trim() || null,
      cnpj: normalizeCNPJ(values.cnpj),
      endereco: values.endereco.trim(),
      numero: values.numero.trim(),
      complemento: values.complemento.trim() || null,
      bairro: values.bairro.trim(),
      cidade: values.cidade.trim(),
      uf: values.uf,
      cep: values.cep.trim(),
      codigo_terceiros: values.codigo_terceiros.trim(),
      tipo: values.tipo || null,
      responsavel_nome: values.responsavel_nome.trim() || null,
      responsavel_email: values.responsavel_email.trim() || null,
      responsavel_telefone: values.responsavel_telefone.trim() || null,
    };
    try {
      if (cliente) {
        await clientesService.update(cliente.id, { ...payload, ...(cliente.version !== undefined ? { version: cliente.version } : {}) });
        notify.success('Cliente atualizado com sucesso.');
        onSaved(cliente.id);
      } else {
        const res = await clientesService.create(payload);
        notify.success('Cliente criado com sucesso.');
        onSaved(res.data?.data?.id);
      }
    } catch (err) {
      const apiError = applyApiErrors(form, err, 'Não foi possível salvar o cliente.');
      // Conflito de edição: "Recarregar" traz a versão atual para o formulário.
      if (cliente) offerReloadOnConflict(apiError, () => onReload(cliente.id));
    }
  };

  return (
    <AppDrawer
      open={open}
      onClose={onClose}
      title={editando ? 'Editar cliente' : 'Novo cliente'}
      description={editando ? 'A situação muda só pelas ações próprias; a origem não muda.' : 'O cliente é cadastrado como Ativo na empresa ativa.'}
      size="xl"
      isDirty={isDirty}
      footer={
        <>
          <DialogCancelButton />
          <Button
            type="submit"
            form={FORM_ID}
            loading={isSubmitting}
            loadingText="Salvando..."
            leftIcon={<Check className="h-4 w-4" aria-hidden="true" />}
          >
            Salvar
          </Button>
        </>
      }
    >
      <Form form={form} onSubmit={onSubmit} id={FORM_ID} className="space-y-5">
        <FormErrorSummary />
        <FormRootError />
        {enderecoNumaLinha && (
          <FormAlert tone="warning">
            Este cliente tem o endereço numa linha só. Complete o endereço em campos (Número, Bairro, Cidade, UF e CEP) para gravar.
          </FormAlert>
        )}

        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <FormField name="razao_social" label="Razão Social" required className="sm:col-span-2">
            {field => <Input {...field} maxLength={255} placeholder="Ex: Empresa Exemplo SA" autoComplete="organization" />}
          </FormField>
          <FormField name="nome_fantasia" label="Nome Fantasia" optional description="Identifica a loja (ex.: Filial Centro).">
            {field => <Input {...field} maxLength={255} placeholder="Ex: Filial Centro" />}
          </FormField>
          <FormField name="cnpj" label="CNPJ" required description="Aceita o formato alfanumérico (letras nas 12 primeiras posições).">
            {field => (
              <Input
                {...field}
                onChange={e => field.onChange(maskCNPJ(e.target.value))}
                placeholder="00.000.000/0000-00"
                maxLength={18}
                autoCapitalize="characters"
                spellCheck={false}
              />
            )}
          </FormField>
          <FormField
            name="codigo_terceiros"
            label="Código de Terceiros"
            required
            description={codigoBloqueado ? cliente?.motivo_codigo_terceiros_bloqueado ?? undefined : 'Código da loja no Protheus: cliente/loja (ex.: 244/4 vira 000244/04).'}
          >
            {field => (
              <div className="relative">
                <Input {...field} disabled={codigoBloqueado} maxLength={codigoBloqueado ? undefined : 9} placeholder="000000/00" spellCheck={false} />
                {codigoBloqueado && (
                  <Lock className="pointer-events-none absolute right-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-500" aria-hidden="true" />
                )}
              </div>
            )}
          </FormField>
          <FormField name="tipo" label="Tipo" optional>
            {field => <Select {...field} placeholder="Não informado" options={TIPO_OPTIONS} />}
          </FormField>
        </div>

        <fieldset className="space-y-3">
          <legend className="text-sm font-semibold text-slate-900">Endereço</legend>
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-6">
            <FormField name="endereco" label="Endereço" required className="sm:col-span-4">
              {field => <Input {...field} maxLength={255} placeholder="Ex: Rua das Flores" autoComplete="address-line1" />}
            </FormField>
            <FormField name="numero" label="Número" required className="sm:col-span-2">
              {field => <Input {...field} maxLength={10} placeholder="Ex: 100" />}
            </FormField>
            <FormField name="complemento" label="Complemento" optional className="sm:col-span-3">
              {field => <Input {...field} maxLength={100} placeholder="Ex: Sala 2" autoComplete="address-line2" />}
            </FormField>
            <FormField name="bairro" label="Bairro" required className="sm:col-span-3">
              {field => <Input {...field} maxLength={100} />}
            </FormField>
            <FormField name="cidade" label="Cidade" required className="sm:col-span-3">
              {field => <Input {...field} maxLength={100} autoComplete="address-level2" />}
            </FormField>
            <FormField name="uf" label="UF" required className="sm:col-span-1">
              {field => (
                <SearchableSelect portal ref={field.ref} value={field.value} onChange={field.onChange} onBlur={field.onBlur} options={UF_OPTIONS} placeholder="UF" />
              )}
            </FormField>
            <FormField name="cep" label="CEP" required className="sm:col-span-2">
              {field => <Input {...field} onChange={e => field.onChange(maskCEP(e.target.value))} maxLength={9} placeholder="00000-000" autoComplete="postal-code" />}
            </FormField>
          </div>
        </fieldset>

        <fieldset className="space-y-3">
          <legend className="text-sm font-semibold text-slate-900">Responsável</legend>
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
            <FormField name="responsavel_nome" label="Responsável – Nome" optional>
              {field => <Input {...field} maxLength={150} />}
            </FormField>
            <FormField name="responsavel_email" label="Responsável – E-mail" optional>
              {field => <Input {...field} type="email" maxLength={150} autoComplete="email" />}
            </FormField>
            <FormField name="responsavel_telefone" label="Responsável – Telefone" optional>
              {field => <Input {...field} maxLength={20} autoComplete="tel" />}
            </FormField>
          </div>
        </fieldset>
      </Form>
    </AppDrawer>
  );
};

// ─── Inativar / Reativar (CLI-06) ─────────────────────────────────────────────

type SituacaoAcao = 'inativar' | 'reativar';

const situacaoSchema = z.object({
  justificativa: z.string().trim().min(1, 'Informe a justificativa.').max(1000, maximo('Justificativa', 1000)),
});

export const ClienteSituacaoModal: React.FC<{
  cliente: Pick<Cliente, 'id' | 'razao_social' | 'nome_fantasia'> & { version?: number };
  acao: SituacaoAcao;
  onClose: () => void;
  onChanged: () => void;
}> = ({ cliente, acao, onClose, onChanged }) => {
  const form = useZodForm(situacaoSchema, { defaultValues: { justificativa: '' } });
  const [ciclos, setCiclos] = useState<string[]>([]);
  const titulo = acao === 'inativar' ? 'Inativar cliente' : 'Reativar cliente';

  const onSubmit = async (values: z.output<typeof situacaoSchema>) => {
    setCiclos([]);
    try {
      const call = acao === 'inativar' ? clientesService.inativar : clientesService.reativar;
      await call(cliente.id, values.justificativa.trim(), cliente.version);
      notify.success(acao === 'inativar' ? 'Cliente inativado com sucesso.' : 'Cliente reativado com sucesso.');
      onChanged();
    } catch (err) {
      const apiError = applyApiErrors(form, err, acao === 'inativar' ? 'Erro ao inativar o cliente.' : 'Erro ao reativar o cliente.');
      if (apiError.code === 'CLIENTE_COM_CICLOS_NAO_ENCERRADOS' && Array.isArray(apiError.details))
        setCiclos((apiError.details as Array<Record<string, unknown>>).filter(d => d?.code === 'CICLO_NAO_ENCERRADO').map(d => String(d.ciclo_codigo)));
    }
  };

  return (
    <AppModal
      open
      onClose={onClose}
      title={titulo}
      description={cliente.nome_fantasia ? `${cliente.razao_social} (${cliente.nome_fantasia})` : cliente.razao_social}
      isDirty={form.formState.isDirty}
      footer={
        <>
          <DialogCancelButton />
          <Button
            type="submit"
            form="form-situacao-cliente"
            variant={acao === 'inativar' ? 'danger' : 'primary'}
            loading={form.formState.isSubmitting}
            loadingText="Salvando..."
          >
            {titulo}
          </Button>
        </>
      }
    >
      <Form form={form} onSubmit={onSubmit} id="form-situacao-cliente" className="flex flex-col gap-4">
        <FormRootError />
        {ciclos.length > 0 && (
          <div data-testid="cliente-ciclos-nao-encerrados">
            <p className="text-sm font-medium text-slate-800">Ciclos não encerrados do cliente:</p>
            <ul className="mt-1 list-disc space-y-0.5 pl-5 text-sm text-slate-700">
              {ciclos.map(c => <li key={c} className="font-mono">{c}</li>)}
            </ul>
          </div>
        )}
        {acao === 'inativar' ? (
          <FormAlert tone="warning">
            O cliente fica Inativo e continua na lista e no histórico. Todos os Vínculos de Cliente Ativos são encerrados: o vigente com a Vigência Final
            de hoje; o que ainda não começou, como "Encerrado antes do início". O cliente com ciclo não encerrado não pode ser inativado.
          </FormAlert>
        ) : (
          <p className="text-sm text-slate-700">
            O cliente volta a Ativo. Os vínculos encerrados na inativação continuam encerrados: crie os vínculos novos em "Vínculos de Clientes".
          </p>
        )}
        <FormField name="justificativa" label="Justificativa" required>
          {f => <Textarea {...f} rows={3} maxLength={1000} placeholder="Motivo da mudança de situação" />}
        </FormField>
      </Form>
    </AppModal>
  );
};
