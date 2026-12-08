import React, { useCallback, useEffect, useRef, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Building2, Check, Link2, Lock, Pencil, Plus, XCircle } from 'lucide-react';
import { z } from 'zod';
import { useAuth } from '../context/AuthContext';
import { AppDrawer } from '../components/AppDrawer';
import { AppModal } from '../components/AppModal';
import { AsyncSelect } from '../components/AsyncSelect';
import { FavoritePageButton } from '../components/FavoritePageButton';
import { SearchableSelect } from '../components/SearchableSelect';
import { HistorySection } from '../components/HistoryTimeline';
import { HISTORY_FIELD_LABELS, historyFormatter } from '../components/historyLabels';
import {
  FilterBar,
  Button,
  DataTable,
  DateRangeFilter,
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
  Select,
  StatusBadge,
  Textarea,
  notify,
  useZodForm,
  applyApiErrors,
  type AppliedFilter,
  type DataTableColumn,
  type DateRange,
  type SortingRule,
} from '../components/ui';
import {
  vinculosClientesService,
  type VinculoCliente,
  type VinculoClienteDetalhe,
  type VinculoOpcaoCliente,
  type VinculoOpcaoContrato,
  type VinculoOpcaoProjeto,
} from '../services/vinculosClientesService';
import type { LookupOption } from '../services/lookupService';
import { toApiError } from '../services/apiError';
import { etiquetaCliente, lojaNome } from '../utils/vinculosClientes';
import { formatDate, formatDateTime } from '../utils/format';
import { statusLabel, statusOptions } from '../utils/statusRegistry';
import { useDebouncedValue } from '../hooks/useDebouncedValue';
import { useRestorableState } from '../hooks/useRestorableState';
import { offerReloadOnConflict } from '../hooks/useRecordVersion';

// ─── Vínculos de Clientes (bloco B07 — CLI-04, CLI-05) ────────────────────────
// A loja (Cliente) ligada a um Projeto e, opcionalmente, a um Contrato desse
// Projeto (sem Contrato = vale para qualquer Contrato do Projeto), com vigência.
// Sem exclusão: o vínculo é encerrado, com data e justificativa, e continua na
// consulta e no histórico. A tela abre filtrada pelo cliente pelo atalho do
// detalhe do Cliente (?cliente_id=), com a etiqueta removível.

function useModulePermission(moduleName: string) {
  const { permissions } = useAuth();
  const perm = (Array.isArray(permissions) ? permissions : []).find(p => p.module_name === moduleName);
  return { canRead: !!perm?.can_read, canCreate: !!perm?.can_create, canUpdate: !!perm?.can_update };
}

const PAGE_SIZE = 10;
const STATUS_OPTIONS = statusOptions('vinculoCliente', ['ATIVO', 'ENCERRADO']);
const SORT_FIELDS: Record<string, string> = {
  cliente: 'cliente', projeto: 'projeto', contrato: 'contrato', vigencia_inicial: 'vigencia_inicial', vigencia_final: 'vigencia_final', status: 'status',
};

export const JUSTIFICATIVA_OBRIGATORIA = 'Informe a justificativa.';
const obrigatorio = (campo: string) => `O campo ${campo} é obrigatório.`;
const FINAL_ANTES_DA_INICIAL = 'A Vigência Final deve ser igual ou posterior à Vigência Inicial.';

/** Fetcher do AsyncSelect: clientes da empresa (só os Ativos no novo vínculo; todos no filtro). */
const buscarClientes = (todos: boolean) => async (search: string): Promise<LookupOption[]> => {
  const res = await vinculosClientesService.opcoesClientes({ search, todos });
  return ((res.data?.data ?? []) as VinculoOpcaoCliente[]).map(c => ({ id: c.id, label: c.label, meta: c }));
};

// ─── Tela ─────────────────────────────────────────────────────────────────────

export const VinculosClientes: React.FC = () => {
  const { activeBU } = useAuth();
  const perm = useModulePermission('vinculos_clientes');
  const [searchParams, setSearchParams] = useSearchParams();
  const [reloadKey, setReloadKey] = useState(0);
  const [detalheId, setDetalheId] = useState<number | null>(null);
  const [form, setForm] = useState<{ open: boolean; vinculo: VinculoClienteDetalhe | null }>({ open: false, vinculo: null });
  const [encerrar, setEncerrar] = useState<VinculoClienteDetalhe | null>(null);
  const clienteDaUrl = Number(searchParams.get('cliente_id')) || null;
  // Atalho do detalhe do Projeto (AJ-PRJ-01, bloco B08): "Ver em Vínculos de Clientes" abre a lista filtrada pelo Projeto.
  const projetoDaUrl = Number(searchParams.get('projeto_id')) || null;
  const reload = () => setReloadKey(k => k + 1);

  // Atalho do detalhe do Cliente com "Novo vínculo" (?cliente_id=&action=new): abre o formulário já com o cliente.
  useEffect(() => {
    if (searchParams.get('action') === 'new' && perm.canCreate) setForm({ open: true, vinculo: null });
  }, []);

  const removerClienteDaUrl = () => {
    const next = new URLSearchParams(searchParams);
    next.delete('cliente_id');
    next.delete('action');
    setSearchParams(next, { replace: true });
  };

  const header = (
    <PageHeader
      title="Vínculos de Clientes"
      description="Lojas ligadas aos Projetos e Contratos, com a vigência de cada vínculo."
      meta={<FavoritePageButton moduleName="vinculos_clientes" favoriteKey="vinculos-clientes" label="Vínculos de Clientes" route="/vinculos-clientes" icon="link" />}
      actions={perm.canCreate && activeBU ? (
        <Button leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />} onClick={() => setForm({ open: true, vinculo: null })}>
          Novo vínculo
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
          description="Selecione a empresa no menu superior para acessar os vínculos de clientes."
        />
      </div>
    );
  }

  return (
    <div className="space-y-5">
      {header}
      <ListaVinculos reloadKey={reloadKey} clienteDaUrl={clienteDaUrl} projetoDaUrl={projetoDaUrl} onRemoverClienteDaUrl={removerClienteDaUrl} onOpen={setDetalheId} />

      <VinculoDetalheDrawer
        id={detalheId}
        reloadKey={reloadKey}
        onClose={() => setDetalheId(null)}
        onEdit={vinculo => setForm({ open: true, vinculo })}
        onEncerrar={setEncerrar}
      />

      <VinculoFormDrawer
        open={form.open}
        vinculo={form.vinculo}
        clienteInicial={form.vinculo ? null : clienteDaUrl}
        onClose={() => setForm({ open: false, vinculo: null })}
        onSaved={id => {
          setForm({ open: false, vinculo: null });
          reload();
          setDetalheId(id);
        }}
        onReload={async id => {
          try {
            const res = await vinculosClientesService.getById(id);
            setForm({ open: true, vinculo: res.data.data as VinculoClienteDetalhe });
          } catch (err) {
            notify.error(toApiError(err, 'Não foi possível carregar o vínculo.').message);
          }
        }}
      />

      {encerrar && (
        <EncerrarVinculoModal
          vinculo={encerrar}
          onClose={() => setEncerrar(null)}
          onDone={() => {
            setEncerrar(null);
            reload();
          }}
        />
      )}
    </div>
  );
};

// ─── Lista (CLI-04) ───────────────────────────────────────────────────────────

const ListaVinculos: React.FC<{
  reloadKey: number;
  clienteDaUrl: number | null;
  projetoDaUrl?: number | null;
  onRemoverClienteDaUrl: () => void;
  onOpen: (id: number) => void;
}> = ({ reloadKey, clienteDaUrl, projetoDaUrl = null, onRemoverClienteDaUrl, onOpen }) => {
  const [page, setPage] = useRestorableState('vinculos-clientes', 'page', 1);
  const [busca, setBusca] = useRestorableState('vinculos-clientes', 'busca', '');
  const [clienteEscolhido, setClienteEscolhido] = useRestorableState('vinculos-clientes', 'clienteId', '');
  const [projetoId, setProjetoId] = useRestorableState('vinculos-clientes', 'projetoId', '');
  const [contratoId, setContratoId] = useRestorableState('vinculos-clientes', 'contratoId', '');
  const [status, setStatus] = useRestorableState('vinculos-clientes', 'status', '');
  const [periodo, setPeriodo] = useRestorableState<DateRange>('vinculos-clientes', 'periodo', { from: '', to: '' });
  const [sorting, setSorting] = useRestorableState<SortingRule[]>('vinculos-clientes', 'sorting', [{ id: 'vigencia_inicial', desc: false }]);
  const debouncedBusca = useDebouncedValue(busca.trim());

  const [items, setItems] = useState<VinculoCliente[]>([]);
  const [total, setTotal] = useState(0);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [retry, setRetry] = useState(0);
  const [projetos, setProjetos] = useState<VinculoOpcaoProjeto[]>([]);
  const [contratos, setContratos] = useState<VinculoOpcaoContrato[]>([]);
  const [etiqueta, setEtiqueta] = useState<string>('');
  const requestRef = useRef(0);

  // O atalho do cliente (?cliente_id=) tem precedência sobre o cliente escolhido antes.
  useEffect(() => {
    if (clienteDaUrl) setClienteEscolhido(String(clienteDaUrl));
  }, [clienteDaUrl]);

  // O atalho do Projeto (?projeto_id=) troca o Projeto do filtro (e limpa o Contrato).
  useEffect(() => {
    if (projetoDaUrl) { setProjetoId(String(projetoDaUrl)); setContratoId(''); }
  }, [projetoDaUrl]);

  useEffect(() => {
    vinculosClientesService.opcoesProjetos(undefined, true)
      .then(res => setProjetos(res.data?.data ?? []))
      .catch(() => setProjetos([]));
  }, []);

  useEffect(() => {
    if (!projetoId) { setContratos([]); return; }
    vinculosClientesService.opcoesContratos(Number(projetoId), true)
      .then(res => setContratos(res.data?.data ?? []))
      .catch(() => setContratos([]));
  }, [projetoId]);

  // Etiqueta "Cliente: Razão Social (Nome Fantasia) — endereço".
  useEffect(() => {
    if (!clienteEscolhido) { setEtiqueta(''); return; }
    vinculosClientesService.opcoesClientes({ id: Number(clienteEscolhido), todos: true })
      .then(res => {
        const cliente = ((res.data?.data ?? []) as VinculoOpcaoCliente[])[0];
        setEtiqueta(cliente ? etiquetaCliente(cliente) : `#${clienteEscolhido}`);
      })
      .catch(() => setEtiqueta(`#${clienteEscolhido}`));
  }, [clienteEscolhido]);

  const sortField = sorting[0] ? SORT_FIELDS[sorting[0].id] ?? 'vigencia_inicial' : 'vigencia_inicial';
  const sortOrder: 'asc' | 'desc' = sorting[0]?.desc ? 'desc' : 'asc';
  const paramsKey = [debouncedBusca, clienteEscolhido, projetoId, contratoId, status, periodo.from, periodo.to, sortField, sortOrder].join('|');

  const lastKey = useRef(paramsKey);
  useEffect(() => {
    if (lastKey.current !== paramsKey) {
      lastKey.current = paramsKey;
      if (page !== 1) { setPage(1); return; }
    }
    const requestId = ++requestRef.current;
    setLoading(true);
    setError(null);
    vinculosClientesService.list({
      page,
      pageSize: PAGE_SIZE,
      busca: debouncedBusca || undefined,
      cliente_id: clienteEscolhido ? Number(clienteEscolhido) : undefined,
      projeto_id: projetoId ? Number(projetoId) : undefined,
      contrato_id: contratoId ? Number(contratoId) : undefined,
      status: status || undefined,
      periodo_inicio: periodo.from || undefined,
      periodo_fim: periodo.to || undefined,
      sort: sortField,
      order: sortOrder,
    })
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

  const removerCliente = () => {
    setClienteEscolhido('');
    if (clienteDaUrl) onRemoverClienteDaUrl();
  };
  // "Mais filtros": Cliente escolhido, Projeto, Contrato e o período (a busca e o Status ficam à vista).
  const moreCount = [clienteEscolhido, projetoId, contratoId, periodo.from || periodo.to].filter(Boolean).length;
  const hasFilters = !!(busca.trim() || status || moreCount > 0);
  const clearFilters = () => {
    setBusca(''); removerCliente(); setProjetoId(''); setContratoId(''); setStatus(''); setPeriodo({ from: '', to: '' });
  };
  const totalPages = Math.max(1, Math.ceil(total / PAGE_SIZE));
  const applied: AppliedFilter[] = clienteEscolhido && etiqueta
    ? [{ key: 'cliente', label: 'Cliente', value: etiqueta, onRemove: removerCliente }]
    : [];

  const columns: DataTableColumn<VinculoCliente>[] = [
    {
      id: 'cliente', header: 'Cliente', sortable: true, accessor: v => v.cliente_razao_social,
      cell: v => (
        <span className="block min-w-0 max-w-[18rem]">
          <span className="block truncate font-medium text-slate-900" title={lojaNome(v.cliente_razao_social, v.cliente_nome_fantasia)}>
            {lojaNome(v.cliente_razao_social, v.cliente_nome_fantasia)}
          </span>
          <span className="block truncate text-xs text-slate-600" title={v.cliente_endereco}>{v.cliente_endereco}</span>
        </span>
      ),
    },
    {
      id: 'projeto', header: 'Projeto', sortable: true, accessor: v => v.codigo_projeto,
      cell: v => <span className="text-slate-800"><span className="font-mono text-xs">{v.codigo_projeto}</span> {v.nome_projeto}</span>,
    },
    {
      id: 'contrato', header: 'Contrato', sortable: true, accessor: v => v.numero_contrato ?? null,
      cell: v => v.numero_contrato ?? <span className="text-slate-600">Todos os Contratos do Projeto</span>,
    },
    { id: 'vigencia_inicial', header: 'Vigência Inicial', sortable: true, accessor: v => v.vigencia_inicial, className: 'whitespace-nowrap tabular-nums', cell: v => formatDate(v.vigencia_inicial) },
    {
      id: 'vigencia_final', header: 'Vigência Final', sortable: true, accessor: v => v.vigencia_final ?? null, className: 'whitespace-nowrap tabular-nums',
      cell: v => (v.vigencia_final ? formatDate(v.vigencia_final) : <span className="text-slate-600">Indeterminada</span>),
    },
    {
      id: 'status', header: 'Status', sortable: true, accessor: v => v.status,
      cell: v => (
        <span className="flex flex-col items-start gap-0.5">
          <StatusBadge domain="vinculoCliente" status={v.status} />
          {v.encerrado_antes_do_inicio && <span className="text-xs text-slate-600">Encerrado antes do início</span>}
        </span>
      ),
    },
    {
      id: 'vigente_hoje', header: 'Vigente hoje', accessor: v => (v.vigente_hoje ? 'Sim' : 'Não'),
      cell: v => (v.vigente_hoje ? <span className="font-medium text-emerald-700">Sim</span> : <span className="text-slate-600">Não</span>),
    },
  ];

  return (
    <div className="space-y-4">
      {/* Filtros: busca única + Status; o resto em "Mais filtros" (padrão global de filtros). */}
      <FilterBar
        restoreKey="vinculos-clientes"
        search={{
          label: 'Buscar vínculos',
          value: busca,
          onChange: setBusca,
          placeholder: 'Cliente (razão social, nome fantasia, CNPJ, Código de Terceiros, endereço), Projeto ou Contrato...',
        }}
        primary={(
          <Field label="Status">
            <Select placeholder="Todos os status" options={STATUS_OPTIONS} value={status} onChange={e => setStatus(e.target.value)} />
          </Field>
        )}
        moreCount={moreCount}
        hasFilters={hasFilters}
        onClear={clearFilters}
        applied={applied}
      >
        <Field label="Escolher cliente" className="sm:col-span-2">
          <AsyncSelect
            value={clienteEscolhido}
            onChange={setClienteEscolhido}
            fetcher={buscarClientes(true)}
            initialLabel={etiqueta || undefined}
            placeholder="Todos os clientes"
          />
        </Field>
        <Field label="Projeto">
          <SearchableSelect
            options={projetos.map(p => ({ value: String(p.id), label: p.label }))}
            value={projetoId}
            onChange={v => { setProjetoId(v); setContratoId(''); }}
            placeholder="Todos os projetos"
            emptyLabel="Todos os projetos"
          />
        </Field>
        <Field label="Contrato">
          <SearchableSelect
            options={contratos.map(c => ({ value: String(c.id), label: c.label }))}
            value={contratoId}
            onChange={setContratoId}
            placeholder={projetoId ? 'Todos os contratos' : 'Escolha o Projeto'}
            emptyLabel="Todos os contratos"
            disabled={!projetoId}
          />
        </Field>
        <DateRangeFilter
          className="sm:col-span-2"
          legend="Vigência que cruza o período"
          fromLabel="De"
          toLabel="Até"
          value={periodo}
          onChange={setPeriodo}
        />
      </FilterBar>

      {error ? (
        <div className="rounded-xl border border-slate-200 bg-white">
          <ErrorState title="Não foi possível carregar os vínculos." description={error} onRetry={() => setRetry(r => r + 1)} retrying={loading} />
        </div>
      ) : (
        <DataTable
          caption="Lista de vínculos de clientes"
          tableKey="vinculos-clientes"
          data={items}
          columns={columns}
          getRowId={v => String(v.id)}
          onRowClick={v => onOpen(v.id)}
          rowLabel={v => `Abrir vínculo de ${v.cliente_razao_social} com o Projeto ${v.codigo_projeto}`}
          loading={loading && items.length === 0}
          busy={loading && items.length > 0}
          sorting={sorting}
          onSortingChange={setSorting}
          manualSorting
          emptyState={
            <EmptyState
              compact
              title={hasFilters ? 'Nenhum vínculo encontrado para os filtros aplicados.' : 'Nenhum vínculo de cliente nesta empresa.'}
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
        itemLabel={{ singular: 'vínculo', plural: 'vínculos' }}
        aria-label="Paginação de vínculos de clientes"
      />
    </div>
  );
};

// ─── Detalhe (CLI-04) ─────────────────────────────────────────────────────────

const Info: React.FC<{ label: string; children: React.ReactNode; wide?: boolean }> = ({ label, children, wide }) => (
  <div className={wide ? 'min-w-0 sm:col-span-2' : 'min-w-0'}>
    <dt className="text-xs font-medium text-slate-600">{label}</dt>
    <dd className="mt-0.5 break-words text-sm text-slate-900">{children}</dd>
  </div>
);

const VinculoDetalheDrawer: React.FC<{
  id: number | null;
  reloadKey: number;
  onClose: () => void;
  onEdit: (vinculo: VinculoClienteDetalhe) => void;
  onEncerrar: (vinculo: VinculoClienteDetalhe) => void;
}> = ({ id, reloadKey, onClose, onEdit, onEncerrar }) => {
  const perm = useModulePermission('vinculos_clientes');
  const [vinculo, setVinculo] = useState<VinculoClienteDetalhe | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    if (id === null) return;
    setError(null);
    try {
      const res = await vinculosClientesService.getById(id);
      setVinculo(res.data.data as VinculoClienteDetalhe);
    } catch (err) {
      setError(toApiError(err, 'Não foi possível carregar o vínculo.').message);
    }
  }, [id]);

  useEffect(() => {
    setVinculo(null);
    void load();
  }, [load, reloadKey]);

  const podeAlterar = !!vinculo && perm.canUpdate && !vinculo.somente_leitura;

  return (
    <AppDrawer
      open={id !== null}
      onClose={onClose}
      title={vinculo ? lojaNome(vinculo.cliente_razao_social, vinculo.cliente_nome_fantasia) : 'Vínculo de Cliente'}
      description={vinculo ? `Projeto ${vinculo.codigo_projeto}${vinculo.numero_contrato ? ` · Contrato ${vinculo.numero_contrato}` : ''}` : undefined}
      size="lg"
      footer={
        <>
          <DialogCancelButton>Fechar</DialogCancelButton>
          {vinculo && podeAlterar && (
            <>
              <Button variant="secondary" leftIcon={<XCircle className="h-4 w-4" aria-hidden="true" />} onClick={() => onEncerrar(vinculo)}>
                Encerrar
              </Button>
              <Button leftIcon={<Pencil className="h-4 w-4" aria-hidden="true" />} onClick={() => onEdit(vinculo)}>
                Editar
              </Button>
            </>
          )}
        </>
      }
    >
      {error ? (
        <ErrorState title="Não foi possível carregar o vínculo." description={error} onRetry={() => void load()} />
      ) : !vinculo ? (
        <p role="status" className="text-sm text-slate-600">Carregando...</p>
      ) : (
        <div className="space-y-6">
          {vinculo.somente_leitura && (
            <FormAlert tone="info">
              <span className="inline-flex items-center gap-1.5"><Lock className="h-4 w-4" aria-hidden="true" /> Vínculo encerrado é somente leitura.</span>
            </FormAlert>
          )}
          <dl className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <Info label="Cliente" wide>
              {lojaNome(vinculo.cliente_razao_social, vinculo.cliente_nome_fantasia)}
              {vinculo.cliente_codigo_terceiros && <span className="ml-2 font-mono text-xs text-slate-700">{vinculo.cliente_codigo_terceiros}</span>}
              <span className="block text-xs text-slate-600">{vinculo.cliente_endereco}</span>
            </Info>
            <Info label="Projeto"><span className="font-mono text-xs">{vinculo.codigo_projeto}</span> {vinculo.nome_projeto}</Info>
            <Info label="Contrato">{vinculo.numero_contrato ?? 'Todos os Contratos do Projeto'}</Info>
            <Info label="Vigência Inicial">{formatDate(vinculo.vigencia_inicial)}</Info>
            <Info label="Vigência Final">{vinculo.vigencia_final ? formatDate(vinculo.vigencia_final) : 'Indeterminada'}</Info>
            <Info label="Status">
              <span className="inline-flex flex-wrap items-center gap-2">
                <StatusBadge domain="vinculoCliente" status={vinculo.status} />
                {vinculo.encerrado_antes_do_inicio && <span className="text-xs text-slate-600">Encerrado antes do início (não conta como vigente)</span>}
              </span>
            </Info>
            <Info label="Vigente hoje">{vinculo.vigente_hoje ? 'Sim' : 'Não'}</Info>
            <Info label="Justificativa" wide>{vinculo.justificativa || '—'}</Info>
            <Info label="Data de Cadastro">{formatDateTime(vinculo.created_at)}</Info>
          </dl>

          <HistorySection
            resource="vinculos-clientes"
            recordId={vinculo.id}
            fieldLabels={HISTORY_FIELD_LABELS['vinculos-clientes']}
            formatValue={historyFormatter('vinculos-clientes')}
          />
        </div>
      )}
    </AppDrawer>
  );
};

// ─── Formulário (CLI-04) ──────────────────────────────────────────────────────

const vinculoSchema = z
  .object({
    cliente_id: z.string().min(1, obrigatorio('Cliente')),
    projeto_id: z.string().min(1, obrigatorio('Projeto')),
    contrato_id: z.string(),
    vigencia_inicial: z.string().min(1, obrigatorio('Vigência Inicial')),
    vigencia_final: z.string(),
    justificativa: z.string().trim().max(500, 'O campo Justificativa permite no máximo 500 caracteres.'),
  })
  .superRefine((v, ctx) => {
    if (v.vigencia_inicial && v.vigencia_final && v.vigencia_final < v.vigencia_inicial)
      ctx.addIssue({ code: 'custom', path: ['vigencia_final'], message: FINAL_ANTES_DA_INICIAL });
  });

type VinculoFormValues = z.input<typeof vinculoSchema>;

function toFormValues(v: VinculoClienteDetalhe | null, clienteInicial: number | null, projetoAtivo: number | null = null): VinculoFormValues {
  return {
    cliente_id: v ? String(v.cliente_id) : clienteInicial ? String(clienteInicial) : '',
    // AJ-CLI-01 (bloco B09): o vínculo novo nasce no Projeto ativo, quando houver.
    projeto_id: v ? String(v.projeto_id) : projetoAtivo ? String(projetoAtivo) : '',
    contrato_id: v?.contrato_id ? String(v.contrato_id) : '',
    vigencia_inicial: v?.vigencia_inicial ?? '',
    vigencia_final: v?.vigencia_final ?? '',
    justificativa: '',
  };
}

const VinculoFormDrawer: React.FC<{
  open: boolean;
  vinculo: VinculoClienteDetalhe | null;
  clienteInicial: number | null;
  onClose: () => void;
  onSaved: (id: number) => void;
  onReload: (id: number) => void;
}> = ({ open, vinculo, clienteInicial, onClose, onSaved, onReload }) => {
  // AJ-CLI-01: as opções de Projeto e a gravação seguem o Projeto ativo (com "Todos os Projetos", a abrangência).
  const { activeProject } = useAuth();
  const projetoAtivoId = activeProject?.id ?? null;
  const form = useZodForm(vinculoSchema, { defaultValues: toFormValues(vinculo, clienteInicial, projetoAtivoId) });
  const { isDirty, isSubmitting } = form.formState;
  const editando = vinculo !== null;
  const [projetos, setProjetos] = useState<VinculoOpcaoProjeto[]>([]);
  const [contratos, setContratos] = useState<VinculoOpcaoContrato[]>([]);
  const [clienteLabel, setClienteLabel] = useState<string | undefined>(undefined);
  const [ciclos, setCiclos] = useState<string[]>([]);
  const projetoId = form.watch('projeto_id');

  useEffect(() => {
    if (!open) return;
    form.reset(toFormValues(vinculo, clienteInicial, projetoAtivoId));
    setCiclos([]);
    setClienteLabel(undefined);
    if (!vinculo && clienteInicial) {
      vinculosClientesService.opcoesClientes({ id: clienteInicial })
        .then(res => {
          const cliente = ((res.data?.data ?? []) as VinculoOpcaoCliente[])[0];
          if (cliente) setClienteLabel(cliente.label);
          else form.setValue('cliente_id', ''); // o cliente do atalho não está Ativo: não aparece para escolha (CLI-06)
        })
        .catch(() => undefined);
    }
    if (!vinculo) {
      vinculosClientesService.opcoesProjetos()
        .then(res => setProjetos(res.data?.data ?? []))
        .catch(() => setProjetos([]));
    }
  }, [open, vinculo, clienteInicial, projetoAtivoId]);

  useEffect(() => {
    if (!open) return;
    const projeto = editando ? vinculo!.projeto_id : Number(projetoId);
    if (!projeto) { setContratos([]); return; }
    vinculosClientesService.opcoesContratos(projeto)
      .then(res => setContratos(res.data?.data ?? []))
      .catch(() => setContratos([]));
  }, [open, projetoId, editando, vinculo]);

  const onSubmit = async (values: z.output<typeof vinculoSchema>) => {
    setCiclos([]);
    try {
      if (vinculo) {
        await vinculosClientesService.update(vinculo.id, {
          contrato_id: values.contrato_id ? Number(values.contrato_id) : null,
          vigencia_inicial: values.vigencia_inicial,
          vigencia_final: values.vigencia_final || null,
          ...(vinculo.version !== undefined ? { version: vinculo.version } : {}),
        });
        notify.success('Vínculo de Cliente atualizado com sucesso.');
        onSaved(vinculo.id);
      } else {
        const res = await vinculosClientesService.create({
          cliente_id: Number(values.cliente_id),
          projeto_id: Number(values.projeto_id),
          contrato_id: values.contrato_id ? Number(values.contrato_id) : null,
          vigencia_inicial: values.vigencia_inicial,
          vigencia_final: values.vigencia_final || null,
          justificativa: values.justificativa.trim() || null,
        });
        notify.success('Vínculo de Cliente criado com sucesso.');
        onSaved(res.data?.data?.id);
      }
    } catch (err) {
      const apiError = applyApiErrors(form, err, 'Não foi possível salvar o vínculo.');
      setCiclos(ciclosDaRecusa(apiError.details));
      if (vinculo) offerReloadOnConflict(apiError, () => onReload(vinculo.id));
    }
  };

  // Contrato gravado e que deixou de estar nas opções (ex.: encerrado): continua aparecendo no vínculo editado.
  const opcoesContrato = contratos.map(c => ({ value: String(c.id), label: c.label }));
  if (editando && vinculo?.contrato_id && !opcoesContrato.some(o => o.value === String(vinculo.contrato_id)))
    opcoesContrato.unshift({ value: String(vinculo.contrato_id), label: vinculo.numero_contrato ?? `#${vinculo.contrato_id}` });

  return (
    <AppDrawer
      open={open}
      onClose={onClose}
      title={editando ? 'Editar vínculo' : 'Novo vínculo'}
      description={editando ? 'Só o Contrato e as vigências mudam; o Cliente e o Projeto não mudam depois de gravados.' : 'O vínculo nasce Ativo.'}
      size="lg"
      isDirty={isDirty}
      footer={
        <>
          <DialogCancelButton />
          <Button type="submit" form="form-vinculo-cliente" loading={isSubmitting} loadingText="Salvando..." leftIcon={<Check className="h-4 w-4" aria-hidden="true" />}>
            Salvar
          </Button>
        </>
      }
    >
      <Form form={form} onSubmit={onSubmit} id="form-vinculo-cliente" className="space-y-5">
        <FormErrorSummary />
        <FormRootError />
        <ListaCiclos ciclos={ciclos} />
        {editando ? (
          <dl className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <Info label="Cliente" wide>{lojaNome(vinculo!.cliente_razao_social, vinculo!.cliente_nome_fantasia)} — {vinculo!.cliente_endereco}</Info>
            <Info label="Projeto"><span className="font-mono text-xs">{vinculo!.codigo_projeto}</span> {vinculo!.nome_projeto}</Info>
          </dl>
        ) : (
          <>
            <FormField name="cliente_id" label="Cliente" required description="Cliente Ativo da empresa: busque pela razão social, nome fantasia, CNPJ, código de terceiros ou endereço.">
              {f => (
                <AsyncSelect ref={f.ref} value={f.value} onChange={f.onChange} onBlur={f.onBlur} fetcher={buscarClientes(false)} initialLabel={clienteLabel}
                  placeholder="Selecione o cliente" />
              )}
            </FormField>
            <FormField name="projeto_id" label="Projeto" required
              description={activeProject ? 'O Projeto ativo da sessão (para outro, use “Trocar empresa ou Projeto”).' : 'Projeto Ativo, entre os permitidos a você.'}>
              {f => (
                <SearchableSelect portal ref={f.ref} value={f.value} onChange={v => { f.onChange(v); form.setValue('contrato_id', ''); }} onBlur={f.onBlur}
                  options={projetos.map(p => ({ value: String(p.id), label: p.label }))} placeholder="Selecione o Projeto" disabled={!!activeProject} />
              )}
            </FormField>
          </>
        )}
        <FormField name="contrato_id" label="Contrato" optional description="Contrato Ativo do Projeto (os Aditivos não aparecem). Vazio = vale para qualquer Contrato do Projeto.">
          {f => (
            <SearchableSelect portal ref={f.ref} value={f.value} onChange={f.onChange} onBlur={f.onBlur} options={opcoesContrato}
              placeholder="Todos os Contratos do Projeto" emptyLabel="Todos os Contratos do Projeto" disabled={!editando && !projetoId} />
          )}
        </FormField>
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <FormField name="vigencia_inicial" label="Vigência Inicial" required>
            {f => <Input {...f} type="date" />}
          </FormField>
          <FormField name="vigencia_final" label="Vigência Final" optional description="Vazia = indeterminada.">
            {f => <Input {...f} type="date" />}
          </FormField>
        </div>
        {!editando && (
          <FormField name="justificativa" label="Justificativa" optional>
            {f => <Textarea {...f} rows={2} maxLength={500} />}
          </FormField>
        )}
      </Form>
    </AppDrawer>
  );
};

/** Códigos dos ciclos da recusa "ciclo sem vínculo" (CLI-05), dos detalhes do erro. */
function ciclosDaRecusa(details: unknown): string[] {
  if (!Array.isArray(details)) return [];
  return details.filter(d => d?.code === 'CICLO_SEM_VINCULO').map(d => String(d.ciclo_codigo));
}

const ListaCiclos: React.FC<{ ciclos: string[] }> = ({ ciclos }) =>
  ciclos.length === 0 ? null : (
    <div data-testid="vinculo-ciclos-sem-cobertura">
      <p className="text-sm font-medium text-slate-800">Ciclos que ficariam sem vínculo:</p>
      <ul className="mt-1 list-disc space-y-0.5 pl-5 text-sm text-slate-700">
        {ciclos.map(c => <li key={c} className="font-mono">{c}</li>)}
      </ul>
    </div>
  );

// ─── Encerramento (CLI-05) ────────────────────────────────────────────────────

const encerrarSchema = z.object({
  data_encerramento: z.string().min(1, 'Informe a data de encerramento.'),
  justificativa: z.string().trim().min(1, JUSTIFICATIVA_OBRIGATORIA).max(500, 'O campo Justificativa permite no máximo 500 caracteres.'),
});

export const EncerrarVinculoModal: React.FC<{
  vinculo: VinculoClienteDetalhe;
  onClose: () => void;
  onDone: () => void;
}> = ({ vinculo, onClose, onDone }) => {
  const form = useZodForm(encerrarSchema, { defaultValues: { data_encerramento: '', justificativa: '' } });
  const [ciclos, setCiclos] = useState<string[]>([]);

  const onSubmit = async (values: z.output<typeof encerrarSchema>) => {
    setCiclos([]);
    try {
      await vinculosClientesService.encerrar(vinculo.id, {
        data_encerramento: values.data_encerramento,
        justificativa: values.justificativa.trim(),
        ...(vinculo.version !== undefined ? { version: vinculo.version } : {}),
      });
      notify.success('Vínculo de Cliente encerrado com sucesso.');
      onDone();
    } catch (err) {
      const apiError = applyApiErrors(form, err, 'Não foi possível encerrar o vínculo.');
      setCiclos(ciclosDaRecusa(apiError.details));
    }
  };

  return (
    <AppModal
      open
      onClose={onClose}
      title="Encerrar vínculo"
      description={`${lojaNome(vinculo.cliente_razao_social, vinculo.cliente_nome_fantasia)} · Projeto ${vinculo.codigo_projeto}${vinculo.numero_contrato ? ` · Contrato ${vinculo.numero_contrato}` : ''}`}
      isDirty={form.formState.isDirty}
      footer={
        <>
          <DialogCancelButton />
          <Button type="submit" form="form-encerrar-vinculo" variant="danger" loading={form.formState.isSubmitting} loadingText="Encerrando..."
            leftIcon={<Link2 className="h-4 w-4" aria-hidden="true" />}>
            Encerrar vínculo
          </Button>
        </>
      }
    >
      <Form form={form} onSubmit={onSubmit} id="form-encerrar-vinculo" className="flex flex-col gap-4">
        <FormRootError />
        <ListaCiclos ciclos={ciclos} />
        <FormAlert tone="warning">
          O vínculo fica {statusLabel('vinculoCliente', 'ENCERRADO')}, com a data de encerramento como Vigência Final. Não há exclusão: ele continua na
          consulta e no histórico. A data fica entre a Vigência Inicial ({formatDate(vinculo.vigencia_inicial)})
          {vinculo.vigencia_final ? ` e a Vigência Final (${formatDate(vinculo.vigencia_final)})` : ''}.
        </FormAlert>
        <FormField name="data_encerramento" label="Data de encerramento" required>
          {f => <Input {...f} type="date" min={vinculo.vigencia_inicial} max={vinculo.vigencia_final ?? undefined} />}
        </FormField>
        <FormField name="justificativa" label="Justificativa" required>
          {f => <Textarea {...f} rows={3} maxLength={500} placeholder="Motivo do encerramento" />}
        </FormField>
      </Form>
    </AppModal>
  );
};
