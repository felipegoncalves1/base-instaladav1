import React, { useCallback, useEffect, useRef, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { Check, ExternalLink, FolderKanban, Link2, Pencil, Plus, RefreshCcw, Trash2 } from 'lucide-react';
import { z } from 'zod';
import { useAuth } from '../context/AuthContext';
import { AppDrawer } from '../components/AppDrawer';
import { AppModal } from '../components/AppModal';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { FavoritePageButton } from '../components/FavoritePageButton';
import { ExportButton } from '../components/ExportButton';
import { SearchableMultiSelect } from '../components/SearchableMultiSelect';
import { HistorySection } from '../components/HistoryTimeline';
import { HISTORY_FIELD_LABELS, historyFormatter } from '../components/historyLabels';
import {
  Button,
  DataTable,
  DateRangeFilter,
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
  type SortingRule,
  applyApiErrors,
} from '../components/ui';
import {
  ORIGEM_LABEL,
  PROJETO_SEGMENTOS,
  PROJETO_STATUS,
  projetoQueryParams,
  projetosService,
  type CreateProjetoPayload,
  type Projeto,
  type ProjetoAcao,
  type ProjetoDetalhe,
  type ProjetoPendenciaDetalhe,
  type UpdateProjetoPayload,
} from '../services/projetosService';
import { toApiError } from '../services/apiError';
import { formatDate, formatDateTime, pluralize, toDateInputValue } from '../utils/format';
import { statusLabel, statusOptions } from '../utils/statusRegistry';
import { useDebouncedValue } from '../hooks/useDebouncedValue';
import { useRestorableState } from '../hooks/useRestorableState';
import { offerReloadOnConflict } from '../hooks/useRecordVersion';

// ─── Projetos (bloco B03 — PRJ-01 a PRJ-05) ───────────────────────────────────
// Projeto no modelo do Novo OE: código (até 10, maiúsculas) e nome únicos na
// empresa, Segmento em lista, Data de Início obrigatória, origem definida pela
// aplicação. A situação muda só pelas ações de "Alterar situação", com
// justificativa; Encerrado e Cancelado são somente leitura. A exclusão é lógica e
// só sem registros vinculados. Lista e detalhe seguem a abrangência do usuário.

function useModulePermission(moduleName: string) {
  const { permissions } = useAuth();
  const perm = (Array.isArray(permissions) ? permissions : []).find(p => p.module_name === moduleName);
  return { canRead: !!perm?.can_read, canCreate: !!perm?.can_create, canUpdate: !!perm?.can_update, canDelete: !!perm?.can_delete };
}

const PAGE_SIZE = 15;
const STATUS_OPTIONS = statusOptions('projeto', PROJETO_STATUS);
const SEGMENTO_OPTIONS = PROJETO_SEGMENTOS.map(s => ({ value: s, label: s }));

const SORT_FIELDS: Record<string, string> = {
  codigo: 'codigo_projeto', nome: 'nome_projeto', segmento: 'segmento', inicio: 'data_inicio', fim: 'data_fim', status: 'status', origem: 'origem',
};

export const ACAO_LABEL: Record<ProjetoAcao, string> = {
  INATIVAR: 'Inativar',
  BLOQUEAR: 'Bloquear',
  REATIVAR: 'Reativar',
  ENCERRAR: 'Encerrar',
  CANCELAR: 'Cancelar projeto',
};

const ACAO_DESCRICAO: Record<ProjetoAcao, string> = {
  INATIVAR: 'O projeto deixa de aceitar Contrato, Vínculo de Cliente e ciclo novos. Os ciclos existentes continuam.',
  BLOQUEAR: 'Suspende o projeto: não aceita Contrato, Vínculo de Cliente nem ciclo novos. Os ciclos existentes continuam.',
  REATIVAR: 'Volta o projeto para Ativo: ele volta a aceitar inclusões.',
  ENCERRAR: 'Situação final. Exige os ciclos encerrados e nenhum Contrato Ativo; encerra os vínculos de cliente.',
  CANCELAR: 'Situação final. Exige os ciclos encerrados e nenhum Contrato Ativo; encerra os vínculos de cliente.',
};

export const CONTRATOS_FORA_DO_PROJETO_ATIVO = 'Os contratos deste projeto estão fora do Projeto ativo.';

/** Vigência: "01/06/2026 – 31/12/2026" ou "– indeterminada". */
function vigencia(inicio: string | null, fim: string | null): string {
  if (!inicio) return '—';
  return `${formatDate(inicio)} – ${fim ? formatDate(fim) : 'indeterminada'}`;
}

// ─── Tela ─────────────────────────────────────────────────────────────────────

export const Projetos: React.FC = () => {
  const { activeBU } = useAuth();
  const perm = useModulePermission('projetos');
  const [searchParams] = useSearchParams();
  const [reloadKey, setReloadKey] = useState(0);
  const [detalheId, setDetalheId] = useState<number | null>(null);
  const [formState, setFormState] = useState<{ open: boolean; projeto: ProjetoDetalhe | null }>({ open: false, projeto: null });
  // Bloco B14 (ABI-03): o link da prévia da Solicitação do OE abre o cadastro já preenchido com os dados recebidos (?action=new&codigo_projeto=...).
  const [inicial, setInicial] = useState<Partial<Record<'codigo_projeto' | 'nome_projeto' | 'data_inicio' | 'data_fim', string>> | null>(null);

  const reload = () => setReloadKey(k => k + 1);

  // Atalho das Ações Rápidas (?action=new) abre o formulário de criação.
  useEffect(() => {
    if (searchParams.get('action') === 'new' && perm.canCreate) {
      const valores = Object.fromEntries((['codigo_projeto', 'nome_projeto', 'data_inicio', 'data_fim'] as const)
        .map(c => [c, searchParams.get(c) ?? ''] as const).filter(([, v]) => v !== ''));
      if (Object.keys(valores).length > 0) setInicial(valores);
      setFormState({ open: true, projeto: null });
    }
  }, []);

  const header = (
    <PageHeader
      title="Projetos"
      description="Projetos da empresa no modelo do Novo OE: cadastro, situação, contratos e lojas."
      meta={<FavoritePageButton moduleName="projetos" favoriteKey="projetos" label="Projetos" route="/projetos" icon="folder-kanban" />}
      actions={perm.canCreate && activeBU ? (
        <Button leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />} onClick={() => setFormState({ open: true, projeto: null })}>
          Novo projeto
        </Button>
      ) : undefined}
    />
  );

  if (!activeBU) {
    return (
      <div className="space-y-5">
        {header}
        <EmptyState
          icon={<FolderKanban className="h-6 w-6" />}
          title="Nenhuma empresa ativa"
          description="Selecione a empresa no menu superior para acessar os projetos."
        />
      </div>
    );
  }

  const abrirEdicao = async (id: number) => {
    try {
      const res = await projetosService.getById(id);
      setFormState({ open: true, projeto: res.data.data as ProjetoDetalhe });
    } catch (err) {
      notify.error(toApiError(err, 'Não foi possível carregar o projeto.').message);
    }
  };

  return (
    <div className="space-y-5">
      {header}
      <ListaProjetos reloadKey={reloadKey} onOpen={setDetalheId} />

      <ProjetoDetalheDrawer
        id={detalheId}
        reloadKey={reloadKey}
        onClose={() => setDetalheId(null)}
        onEdit={projeto => setFormState({ open: true, projeto })}
        onChanged={reload}
        onDeleted={() => { setDetalheId(null); reload(); }}
      />

      <ProjetoFormDrawer
        open={formState.open}
        projeto={formState.projeto}
        inicial={formState.projeto ? undefined : inicial ?? undefined}
        onClose={() => { setFormState({ open: false, projeto: null }); setInicial(null); }}
        onSaved={id => {
          setFormState({ open: false, projeto: null });
          reload();
          setDetalheId(id);
        }}
        onReload={id => void abrirEdicao(id)}
      />
    </div>
  );
};

// ─── Lista (PRJ-05) ───────────────────────────────────────────────────────────

const ListaProjetos: React.FC<{ reloadKey: number; onOpen: (id: number) => void }> = ({ reloadKey, onOpen }) => {
  const [page, setPage] = useRestorableState('projetos', 'page', 1);
  const [search, setSearch] = useRestorableState('projetos', 'search', '');
  const [statuses, setStatuses] = useRestorableState<string[]>('projetos', 'statuses', []);
  const [segmento, setSegmento] = useRestorableState('projetos', 'segmento', '');
  const [periodo, setPeriodo] = useRestorableState<DateRange>('projetos', 'periodo', { from: '', to: '' });
  const [sorting, setSorting] = useRestorableState<SortingRule[]>('projetos', 'sorting', [{ id: 'nome', desc: false }]);
  const debouncedSearch = useDebouncedValue(search.trim());

  const [items, setItems] = useState<Projeto[]>([]);
  const [total, setTotal] = useState(0);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const requestRef = useRef(0);

  const sortField = sorting[0] ? SORT_FIELDS[sorting[0].id] ?? 'nome_projeto' : 'nome_projeto';
  const sortOrder: 'asc' | 'desc' = sorting[0]?.desc ? 'desc' : 'asc';
  const statusKey = statuses.join(',');
  const filtros = {
    search: debouncedSearch || undefined,
    status: statusKey ? statusKey.split(',') : undefined,
    segmento: segmento || undefined,
    periodo_inicio: periodo.from || undefined,
    periodo_fim: periodo.to || undefined,
    sort: sortField,
    order: sortOrder,
  };
  const paramsKey = [debouncedSearch, statusKey, segmento, periodo.from, periodo.to, sortField, sortOrder].join('|');

  const [retry, setRetry] = useState(0);
  const periodoInicio = periodo.from;
  const periodoFim = periodo.to;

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
    projetosService.list({
      page,
      pageSize: PAGE_SIZE,
      search: debouncedSearch || undefined,
      status: statusKey ? statusKey.split(',') : undefined,
      segmento: segmento || undefined,
      periodo_inicio: periodoInicio || undefined,
      periodo_fim: periodoFim || undefined,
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
  }, [paramsKey, page, reloadKey, retry, setPage, debouncedSearch, statusKey, segmento, periodoInicio, periodoFim, sortField, sortOrder]);

  // "Mais filtros": Segmento e o período de vigência (a busca e a Situação ficam à vista).
  const moreCount = [segmento, periodo.from || periodo.to].filter(Boolean).length;
  const hasFilters = !!(search.trim() || statuses.length > 0 || moreCount > 0);
  const clearFilters = () => { setSearch(''); setStatuses([]); setSegmento(''); setPeriodo({ from: '', to: '' }); };
  const totalPages = Math.max(1, Math.ceil(total / PAGE_SIZE));

  const columns: DataTableColumn<Projeto>[] = [
    {
      id: 'codigo', header: 'Código', sortable: true, accessor: p => p.codigo_projeto,
      cell: p => <span className="block max-w-[12rem] truncate font-mono text-xs font-semibold text-slate-900" title={p.codigo_projeto}>{p.codigo_projeto}</span>,
    },
    { id: 'nome', header: 'Nome', sortable: true, accessor: p => p.nome_projeto, cell: p => <span className="block max-w-[18rem] truncate text-slate-900" title={p.nome_projeto}>{p.nome_projeto}</span> },
    { id: 'segmento', header: 'Segmento', sortable: true, accessor: p => p.segmento, cell: p => <span className="text-slate-700">{p.segmento || '—'}</span> },
    { id: 'inicio', header: 'Data de Início', sortable: true, accessor: p => p.data_inicio, className: 'whitespace-nowrap tabular-nums text-slate-700', cell: p => formatDate(p.data_inicio) },
    { id: 'fim', header: 'Data de Fim', sortable: true, accessor: p => p.data_fim, className: 'whitespace-nowrap tabular-nums text-slate-700', cell: p => formatDate(p.data_fim) },
    { id: 'status', header: 'Situação', sortable: true, accessor: p => p.status, cell: p => <StatusBadge domain="projeto" status={p.status} /> },
    { id: 'origem', header: 'Origem', sortable: true, accessor: p => p.origem ?? null, cell: p => <span className="text-slate-700">{ORIGEM_LABEL[p.origem ?? ''] ?? p.origem ?? '—'}</span> },
    {
      id: 'acoes', header: 'Ações', actions: true,
      cell: p => (
        <Button variant="ghost" size="sm" aria-label={`Abrir projeto ${p.codigo_projeto}`} onClick={() => onOpen(p.id)}>
          Abrir
        </Button>
      ),
    },
  ];

  return (
    <div className="space-y-4">
      {/* Filtros: busca única + Situação; o resto em "Mais filtros" (padrão global de filtros). */}
      <FilterBar
        restoreKey="projetos"
        search={{
          label: 'Buscar projetos',
          value: search,
          onChange: setSearch,
          placeholder: 'Código, nome ou descrição do Projeto...',
        }}
        primary={(
          <Field label="Situação">
            <SearchableMultiSelect
              options={STATUS_OPTIONS}
              values={statuses}
              onChange={setStatuses}
              placeholder="Todas as situações"
              title="Filtrar por situação"
            />
          </Field>
        )}
        moreCount={moreCount}
        hasFilters={hasFilters}
        onClear={clearFilters}
      >
        <Field label="Segmento">
          <Select placeholder="Todos os segmentos" options={SEGMENTO_OPTIONS} value={segmento} onChange={e => setSegmento(e.target.value)} />
        </Field>
        <DateRangeFilter
          className="sm:col-span-2"
          legend="Período de vigência"
          fromLabel="Vigência de"
          toLabel="Vigência até"
          value={periodo}
          onChange={setPeriodo}
        />
      </FilterBar>

      {error ? (
        <div className="rounded-xl border border-slate-200 bg-white">
          <ErrorState title="Não foi possível carregar projetos." description={error} onRetry={() => setRetry(r => r + 1)} retrying={loading} />
        </div>
      ) : (
        <DataTable
          caption="Lista de projetos"
          tableKey="projetos"
          data={items}
          columns={columns}
          getRowId={p => String(p.id)}
          onRowClick={p => onOpen(p.id)}
          rowLabel={p => `Abrir projeto ${p.codigo_projeto}`}
          loading={loading && items.length === 0}
          busy={loading && items.length > 0}
          sorting={sorting}
          onSortingChange={setSorting}
          manualSorting
          toolbar={<ExportButton url="/v1/projetos/export" fileName="projetos.xlsx" params={projetoQueryParams(filtros)} />}
          emptyState={
            <EmptyState
              compact
              title={hasFilters ? 'Nenhum projeto encontrado para os filtros aplicados.' : 'Nenhum projeto cadastrado nesta empresa.'}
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
        itemLabel={{ singular: 'projeto', plural: 'projetos' }}
        aria-label="Paginação de projetos"
      />
    </div>
  );
};

// ─── Detalhe (PRJ-05), situação (PRJ-03) e exclusão (PRJ-04) ──────────────────

const Info: React.FC<{ label: string; children: React.ReactNode; wide?: boolean }> = ({ label, children, wide }) => (
  <div className={wide ? 'min-w-0 sm:col-span-2' : 'min-w-0'}>
    <dt className="text-xs font-medium text-slate-600">{label}</dt>
    <dd className="mt-0.5 break-words text-sm text-slate-900">{children}</dd>
  </div>
);

const ProjetoDetalheDrawer: React.FC<{
  id: number | null;
  reloadKey: number;
  onClose: () => void;
  onEdit: (projeto: ProjetoDetalhe) => void;
  onChanged: () => void;
  onDeleted: () => void;
}> = ({ id, reloadKey, onClose, onEdit, onChanged, onDeleted }) => {
  const { activeProjectId } = useAuth();
  const perm = useModulePermission('projetos');
  const permContratos = useModulePermission('contratos');
  const navigate = useNavigate();
  const [projeto, setProjeto] = useState<ProjetoDetalhe | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [situacaoOpen, setSituacaoOpen] = useState(false);
  const [excluirOpen, setExcluirOpen] = useState(false);
  const [historyKey, setHistoryKey] = useState(0);

  const load = useCallback(async () => {
    if (id === null) return;
    setError(null);
    try {
      const res = await projetosService.getById(id);
      setProjeto(res.data.data as ProjetoDetalhe);
    } catch (err) {
      setError(toApiError(err, 'Não foi possível carregar o projeto.').message);
    }
  }, [id]);

  useEffect(() => {
    setProjeto(null);
    void load();
  }, [load, reloadKey]);

  const acoes = (projeto?.acoes_situacao ?? []).filter(a => (a === 'REATIVAR' ? perm.canUpdate : perm.canDelete));
  // O atalho abre a tela de Contratos, que segue o Projeto ativo (AJ-CTR-02): com outro Projeto ativo, fica desabilitado.
  const contratosForaDoAtivo = projeto !== null && activeProjectId != null && activeProjectId !== projeto.id;

  const excluir = async () => {
    if (!projeto) return;
    try {
      await projetosService.delete(projeto.id);
      notify.success('Projeto excluído com sucesso.');
      setExcluirOpen(false);
      onDeleted();
    } catch (err) {
      setExcluirOpen(false);
      notify.error(toApiError(err, 'Não foi possível excluir o projeto.').message);
    }
  };

  return (
    <AppDrawer
      open={id !== null}
      onClose={onClose}
      title={projeto ? `Projeto ${projeto.codigo_projeto}` : 'Projeto'}
      description={projeto?.nome_projeto}
      size="lg"
      footer={
        <>
          <DialogCancelButton>Fechar</DialogCancelButton>
          {projeto && perm.canDelete && !projeto.somente_leitura && (
            <Button
              variant="secondary"
              leftIcon={<Trash2 className="h-4 w-4" aria-hidden="true" />}
              disabled={!projeto.pode_excluir}
              aria-describedby={!projeto.pode_excluir ? 'projeto-motivo-exclusao' : undefined}
              onClick={() => setExcluirOpen(true)}
            >
              Excluir
            </Button>
          )}
          {projeto && acoes.length > 0 && (
            <Button variant="secondary" leftIcon={<RefreshCcw className="h-4 w-4" aria-hidden="true" />} onClick={() => setSituacaoOpen(true)}>
              Alterar situação
            </Button>
          )}
          {projeto && perm.canUpdate && !projeto.somente_leitura && (
            <Button leftIcon={<Pencil className="h-4 w-4" aria-hidden="true" />} onClick={() => onEdit(projeto)}>
              Editar
            </Button>
          )}
        </>
      }
    >
      {error ? (
        <ErrorState title="Não foi possível carregar o projeto." description={error} onRetry={() => void load()} />
      ) : !projeto ? (
        <p role="status" className="text-sm text-slate-600">Carregando...</p>
      ) : (
        <div className="space-y-6">
          {projeto.somente_leitura && (
            <FormAlert tone="info">Projeto {statusLabel('projeto', projeto.status)} é somente leitura.</FormAlert>
          )}
          <dl className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <Info label="Código do Projeto"><span className="font-mono font-semibold">{projeto.codigo_projeto}</span></Info>
            <Info label="Situação"><StatusBadge domain="projeto" status={projeto.status} /></Info>
            <Info label="Nome do Projeto">{projeto.nome_projeto}</Info>
            <Info label="Origem">{ORIGEM_LABEL[projeto.origem] ?? projeto.origem}</Info>
            <Info label="Segmento">{projeto.segmento || '—'}</Info>
            <Info label="Vigência">{vigencia(projeto.data_inicio, projeto.data_fim)}</Info>
            <Info label="Cadastro">{formatDateTime(projeto.created_at)}</Info>
            <Info label="Descrição" wide>{projeto.descricao || '—'}</Info>
          </dl>

          {perm.canDelete && !projeto.somente_leitura && (
            <p id="projeto-motivo-exclusao" className="text-sm text-slate-600" data-testid="projeto-exclusao">
              {projeto.pode_excluir
                ? 'Sem registros vinculados: o projeto pode ser excluído.'
                : projeto.motivo_exclusao_bloqueada}
            </p>
          )}

          <section aria-labelledby="projeto-contratos" className="space-y-2">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h3 id="projeto-contratos" className="text-sm font-semibold text-slate-900">
                Contratos do Projeto ({projeto.contratos.length})
              </h3>
              {permContratos.canRead && (
                <Button
                  variant="ghost"
                  size="sm"
                  leftIcon={<ExternalLink className="h-4 w-4" aria-hidden="true" />}
                  disabled={contratosForaDoAtivo}
                  aria-describedby={contratosForaDoAtivo ? 'projeto-contratos-motivo' : undefined}
                  onClick={() => navigate(`/contratos?projeto_id=${projeto.id}`)}
                >
                  Ver os contratos do projeto
                </Button>
              )}
            </div>
            {contratosForaDoAtivo && permContratos.canRead && (
              <p id="projeto-contratos-motivo" className="text-xs text-slate-600">{CONTRATOS_FORA_DO_PROJETO_ATIVO}</p>
            )}
            {projeto.contratos.length === 0 ? (
              <p className="text-sm text-slate-600">Nenhum contrato neste projeto.</p>
            ) : (
              <ul className="divide-y divide-slate-100 rounded-lg border border-slate-200" aria-label="Contratos do projeto">
                {projeto.contratos.map(c => (
                  <li key={c.id} className="flex flex-wrap items-center justify-between gap-2 px-3 py-2 text-sm">
                    <span className="font-mono font-medium text-slate-900">{c.numero_contrato}</span>
                    <span className="flex items-center gap-2 text-slate-700">
                      <span className="tabular-nums">{vigencia(c.data_inicio, c.data_fim)}</span>
                      <StatusBadge domain="contrato" status={c.status} />
                    </span>
                  </li>
                ))}
              </ul>
            )}
          </section>

          {/* AJ-PRJ-01 (bloco B08): as lojas pelos Vínculos de Cliente, com o Contrato, a vigência e a situação (com vinculos_clientes consultar). */}
          {projeto.lojas_visiveis && (
          <section aria-labelledby="projeto-lojas" className="space-y-2">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h3 id="projeto-lojas" className="text-sm font-semibold text-slate-900">Lojas do Projeto ({projeto.lojas.length})</h3>
              <Button
                variant="ghost"
                size="sm"
                leftIcon={<Link2 className="h-4 w-4" aria-hidden="true" />}
                onClick={() => navigate(`/vinculos-clientes?projeto_id=${projeto.id}`)}
              >
                Ver em Vínculos de Clientes
              </Button>
            </div>
            {projeto.lojas.length === 0 ? (
              <p className="text-sm text-slate-600">Nenhuma loja com Vínculo de Cliente neste projeto.</p>
            ) : (
              <div className="overflow-x-auto rounded-lg border border-slate-200">
                <table className="w-full text-sm" aria-label="Lojas do projeto">
                  <thead className="bg-slate-50 text-left text-xs text-slate-600">
                    <tr>
                      <th scope="col" className="px-3 py-2 font-medium">Código de Terceiros</th>
                      <th scope="col" className="px-3 py-2 font-medium">Nome Fantasia</th>
                      <th scope="col" className="px-3 py-2 font-medium">Contrato</th>
                      <th scope="col" className="px-3 py-2 font-medium">Vigência</th>
                      <th scope="col" className="px-3 py-2 font-medium">Situação</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100">
                    {projeto.lojas.map(l => (
                      <tr key={l.id}>
                        <td className="px-3 py-2 font-mono text-xs text-slate-800">{l.codigo_terceiros || '—'}</td>
                        <td className="px-3 py-2 text-slate-900">{l.nome_fantasia || l.razao_social}</td>
                        <td className="px-3 py-2 text-slate-700">{l.numero_contrato || 'Sem Contrato'}</td>
                        <td className="whitespace-nowrap px-3 py-2 tabular-nums text-slate-700">
                          {formatDate(l.vigencia_inicial)} a {l.vigencia_final ? formatDate(l.vigencia_final) : 'em aberto'}
                        </td>
                        <td className="px-3 py-2">
                          <StatusBadge domain="vinculoCliente" status={l.status} />
                          {l.encerrado_antes_do_inicio && <span className="ml-1 text-xs text-slate-600">(antes do início)</span>}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </section>
          )}

          <HistorySection
            key={historyKey}
            resource="projetos"
            recordId={projeto.id}
            fieldLabels={HISTORY_FIELD_LABELS.projetos}
            formatValue={historyFormatter('projetos')}
          />
        </div>
      )}

      {projeto && situacaoOpen && (
        <ProjetoSituacaoModal
          projeto={projeto}
          acoes={acoes}
          onClose={() => setSituacaoOpen(false)}
          onChanged={next => {
            setProjeto(next);
            setSituacaoOpen(false);
            setHistoryKey(k => k + 1);
            onChanged();
          }}
        />
      )}

      <ConfirmDialog
        open={excluirOpen}
        variant="destructive"
        title="Excluir projeto"
        confirmLabel="Excluir projeto"
        message={`O projeto "${projeto?.nome_projeto ?? ''}" será excluído e deixará de aparecer nas consultas.`}
        description="O código e o nome ficam livres para outro projeto. Para um projeto já usado, use a inativação ou o encerramento."
        consequence="final"
        onConfirm={excluir}
        onCancel={() => setExcluirOpen(false)}
      />
    </AppDrawer>
  );
};

const situacaoSchema = z.object({
  acao: z.string().min(1, 'Escolha a ação.'),
  justificativa: z.string().trim().min(1, 'Informe a justificativa.').max(1000, 'O campo Justificativa permite no máximo 1000 caracteres.'),
});

const PENDENCIA_LISTA = new Set(['CICLO_NAO_ENCERRADO', 'CONTRATO_ATIVO', 'MAIS_CICLOS', 'CICLOS_NAO_ENCERRADOS', 'CONTRATOS_ATIVOS']);

export const ProjetoSituacaoModal: React.FC<{
  projeto: ProjetoDetalhe;
  acoes: ProjetoAcao[];
  onClose: () => void;
  onChanged: (projeto: ProjetoDetalhe) => void;
}> = ({ projeto, acoes, onClose, onChanged }) => {
  const form = useZodForm(situacaoSchema, { defaultValues: { acao: acoes[0] ?? '', justificativa: '' } });
  const acao = form.watch('acao') as ProjetoAcao | '';
  const [pendencias, setPendencias] = useState<ProjetoPendenciaDetalhe[]>([]);

  const onSubmit = async (values: z.output<typeof situacaoSchema>) => {
    setPendencias([]);
    try {
      const res = await projetosService.alterarSituacao(projeto.id, values.acao as ProjetoAcao, values.justificativa.trim(), projeto.version);
      notify.success('Situação do projeto alterada com sucesso.');
      onChanged(res.data.data as ProjetoDetalhe);
    } catch (err) {
      const apiError = applyApiErrors(form, err, 'Erro ao alterar a situação do projeto.');
      if (apiError.code === 'PROJETO_COM_PENDENCIAS') {
        setPendencias((apiError.details as ProjetoPendenciaDetalhe[]).filter(d => PENDENCIA_LISTA.has(d?.code)));
      }
    }
  };

  const ciclos = pendencias.filter(p => p.code === 'CICLO_NAO_ENCERRADO');
  const maisCiclos = Number(pendencias.find(p => p.code === 'MAIS_CICLOS')?.quantidade ?? 0);
  const contratos = pendencias.filter(p => p.code === 'CONTRATO_ATIVO');
  const final = acao === 'ENCERRAR' || acao === 'CANCELAR';

  return (
    <AppModal
      open
      onClose={onClose}
      title="Alterar situação"
      description={`${projeto.codigo_projeto} — ${projeto.nome_projeto}`}
      isDirty={form.formState.isDirty}
      footer={
        <>
          <DialogCancelButton>Voltar</DialogCancelButton>
          <Button
            type="submit"
            form="form-situacao-projeto"
            variant={final ? 'danger' : 'primary'}
            loading={form.formState.isSubmitting}
            loadingText="Salvando..."
          >
            {acao ? ACAO_LABEL[acao] : 'Confirmar'}
          </Button>
        </>
      }
    >
      <Form form={form} onSubmit={onSubmit} id="form-situacao-projeto" className="flex flex-col gap-4">
        <FormRootError />
        {(ciclos.length > 0 || contratos.length > 0) && (
          <div className="space-y-3" data-testid="projeto-pendencias">
            {ciclos.length > 0 && (
              <div>
                <p className="text-sm font-medium text-slate-800">Ciclos da Base Instalada não encerrados:</p>
                <ul className="mt-1 list-disc space-y-0.5 pl-5 text-sm text-slate-700">
                  {ciclos.map(c => (
                    <li key={c.ciclo_id}>
                      <span className="font-mono">{c.ciclo_codigo}</span>
                      {c.ativo ? ` — ${c.ativo}` : ''} — {statusLabel('ciclo', c.status ?? '')}
                    </li>
                  ))}
                </ul>
                {maisCiclos > 0 && <p className="mt-1 text-xs text-slate-600">e mais {pluralize(maisCiclos, 'ciclo', 'ciclos')}.</p>}
              </div>
            )}
            {contratos.length > 0 && (
              <div>
                <p className="text-sm font-medium text-slate-800">Contratos Ativos:</p>
                <ul className="mt-1 list-disc space-y-0.5 pl-5 text-sm text-slate-700">
                  {contratos.map(c => <li key={c.contrato_id} className="font-mono">{c.numero_contrato}</li>)}
                </ul>
              </div>
            )}
          </div>
        )}
        <fieldset className="space-y-2">
          <legend className="text-sm font-medium text-slate-800">Ação</legend>
          {acoes.map(option => (
            <label key={option} className="flex cursor-pointer items-start gap-3 rounded-lg border border-slate-200 p-3 hover:bg-slate-50">
              <input type="radio" value={option} {...form.register('acao')} className="mt-0.5 h-4 w-4 accent-primary" />
              <span className="min-w-0">
                <span className="block text-sm font-medium text-slate-900">{ACAO_LABEL[option]}</span>
                <span className="block text-xs text-slate-600">{ACAO_DESCRICAO[option]}</span>
              </span>
            </label>
          ))}
        </fieldset>
        {final && (
          <FormAlert tone="warning">
            {acao === 'ENCERRAR' ? 'O encerramento' : 'O cancelamento'} é irreversível: o projeto fica somente leitura.
          </FormAlert>
        )}
        <FormField name="justificativa" label="Justificativa" required>
          {f => <Textarea {...f} rows={3} maxLength={1000} placeholder="Motivo da mudança de situação" />}
        </FormField>
      </Form>
    </AppModal>
  );
};

// ─── Cadastro (PRJ-01) e edição (PRJ-02) ──────────────────────────────────────

const obrigatorio = (campo: string) => `O campo ${campo} é obrigatório.`;
const maximo = (campo: string, n: number) => `O campo ${campo} permite no máximo ${n} caracteres.`;

/**
 * O código é conferido (até 10) só quando muda: o código antigo fora da regra, listado no relatório da conversão, é aceito até ser corrigido.
 */
function projetoSchema(codigoOriginal: string | null, codigoEditavel: boolean) {
  return z.object({
    codigo_projeto: z.string().superRefine((value, ctx) => {
      if (!codigoEditavel) return;
      const codigo = value.trim().toUpperCase();
      if (!codigo) ctx.addIssue({ code: 'custom', message: obrigatorio('Código do Projeto') });
      else if (codigo !== (codigoOriginal ?? '').toUpperCase() && codigo.length > 10)
        ctx.addIssue({ code: 'custom', message: maximo('Código do Projeto', 10) });
    }),
    nome_projeto: z.string().trim().min(1, obrigatorio('Nome do Projeto')).max(255, maximo('Nome do Projeto', 255)),
    descricao: z.string().max(1000, maximo('Descrição', 1000)),
    segmento: z.string(),
    data_inicio: z.string().min(1, obrigatorio('Data de Início')),
    data_fim: z.string(),
  }).refine(v => !v.data_inicio || !v.data_fim || v.data_fim >= v.data_inicio, {
    message: 'A data de fim deve ser maior ou igual à data de início.',
    path: ['data_fim'],
    // Confere as datas mesmo com outros campos inválidos: todos os erros de uma vez (UX-015).
    when: payload => {
      const v = payload.value as { data_inicio?: unknown; data_fim?: unknown } | undefined;
      return typeof v?.data_inicio === 'string' && typeof v?.data_fim === 'string';
    },
  });
}

type ProjetoFormValues = z.input<ReturnType<typeof projetoSchema>>;

export const ProjetoFormDrawer: React.FC<{
  open: boolean;
  projeto: ProjetoDetalhe | null;
  /** Valores iniciais do Projeto novo (o link da Solicitação do OE — bloco B14). */
  inicial?: Partial<Record<'codigo_projeto' | 'nome_projeto' | 'data_inicio' | 'data_fim', string>>;
  onClose: () => void;
  onSaved: (id: number) => void;
  onReload: (id: number) => void;
}> = props => (
  // Remonta a cada projeto: o esquema depende do código original e da trava.
  <ProjetoForm key={`${props.open}-${props.projeto?.id ?? 'novo'}-${props.projeto?.version ?? 0}`} {...props} />
);

const ProjetoForm: React.FC<{
  open: boolean;
  projeto: ProjetoDetalhe | null;
  inicial?: Partial<Record<'codigo_projeto' | 'nome_projeto' | 'data_inicio' | 'data_fim', string>>;
  onClose: () => void;
  onSaved: (id: number) => void;
  onReload: (id: number) => void;
}> = ({ open, projeto, inicial, onClose, onSaved, onReload }) => {
  const editing = projeto !== null;
  const codigoEditavel = !editing || projeto.codigo_editavel;
  const segmentoAtualForaDaLista = !!projeto?.segmento && !(PROJETO_SEGMENTOS as readonly string[]).includes(projeto.segmento);
  const segmentoOptions = segmentoAtualForaDaLista
    ? [...SEGMENTO_OPTIONS, { value: projeto!.segmento!, label: `${projeto!.segmento} (fora da lista)` }]
    : SEGMENTO_OPTIONS;
  const defaults: ProjetoFormValues = {
    codigo_projeto: projeto?.codigo_projeto ?? inicial?.codigo_projeto ?? '',
    nome_projeto: projeto?.nome_projeto ?? inicial?.nome_projeto ?? '',
    descricao: projeto?.descricao ?? '',
    segmento: projeto?.segmento ?? '',
    data_inicio: toDateInputValue(projeto?.data_inicio ?? inicial?.data_inicio ?? null),
    data_fim: toDateInputValue(projeto?.data_fim ?? inicial?.data_fim ?? null),
  };
  const form = useZodForm(projetoSchema(projeto?.codigo_projeto ?? null, codigoEditavel), { defaultValues: defaults });

  const onSubmit = async (values: ProjetoFormValues) => {
    const base: CreateProjetoPayload = {
      codigo_projeto: values.codigo_projeto.trim().toUpperCase(),
      nome_projeto: values.nome_projeto.trim(),
      descricao: values.descricao.trim() || null,
      segmento: values.segmento || null,
      data_inicio: values.data_inicio,
      data_fim: values.data_fim || null,
    };
    try {
      if (editing) {
        const payload: UpdateProjetoPayload = { ...base, version: projeto.version };
        if (!codigoEditavel) delete payload.codigo_projeto;
        await projetosService.update(projeto.id, payload);
        notify.success('Projeto atualizado com sucesso.');
        onSaved(projeto.id);
      } else {
        const res = await projetosService.create(base);
        notify.success('Projeto criado com sucesso.');
        onSaved(res.data?.data?.id);
      }
    } catch (err) {
      const apiError = applyApiErrors(form, err, 'Não foi possível salvar o projeto.');
      if (editing) offerReloadOnConflict(apiError, () => onReload(projeto.id));
    }
  };

  return (
    <AppDrawer
      open={open}
      onClose={onClose}
      title={editing ? `Editar projeto ${projeto.codigo_projeto}` : 'Novo projeto'}
      description={editing ? `Situação: ${statusLabel('projeto', projeto.status)}` : 'O projeto é cadastrado como Ativo, na empresa ativa.'}
      size="lg"
      isDirty={form.formState.isDirty}
      footer={
        <>
          <DialogCancelButton />
          <Button type="submit" form="form-projeto" loading={form.formState.isSubmitting} loadingText="Salvando..."
            leftIcon={<Check className="h-4 w-4" aria-hidden="true" />}>
            {editing ? 'Salvar alterações' : 'Criar projeto'}
          </Button>
        </>
      }
    >
      <Form form={form} onSubmit={onSubmit} id="form-projeto" className="flex flex-col gap-4">
        <FormErrorSummary />
        <FormRootError />
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <FormField
            name="codigo_projeto"
            label="Código do Projeto"
            required={codigoEditavel}
            description={codigoEditavel ? 'Até 10 caracteres; gravado em maiúsculas.' : projeto?.motivo_codigo_bloqueado ?? undefined}
          >
            {f => <Input {...f} disabled={!codigoEditavel} autoCapitalize="characters" spellCheck={false} placeholder="Ex.: PRJ01" />}
          </FormField>
          <FormField name="segmento" label="Segmento">
            {f => <Select {...f} placeholder="Sem segmento" options={segmentoOptions} />}
          </FormField>
        </div>
        {segmentoAtualForaDaLista && (
          <FormAlert tone="warning">
            O Segmento atual "{projeto?.segmento}" está fora da lista. Escolha Corporativo, Governo ou deixe sem segmento.
          </FormAlert>
        )}
        <FormField name="nome_projeto" label="Nome do Projeto" required>
          {f => <Input {...f} maxLength={255} placeholder="Nome do projeto" />}
        </FormField>
        <FormField name="descricao" label="Descrição">
          {f => <Textarea {...f} rows={3} maxLength={1000} placeholder="Descrição do projeto" className="resize-none" />}
        </FormField>
        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <FormField name="data_inicio" label="Data de Início" required>
            {f => <Input {...f} type="date" />}
          </FormField>
          <FormField name="data_fim" label="Data de Fim">
            {f => <Input {...f} type="date" />}
          </FormField>
        </div>

        {/* AJ-PRJ-01 (bloco B08): a escolha de clientes saiu; a loja se liga ao Projeto pelo Vínculo de Cliente. */}
        {editing && (
          <p className="text-xs text-slate-600">A situação muda só por "Alterar situação", no detalhe do projeto.</p>
        )}
      </Form>
    </AppDrawer>
  );
};

export default Projetos;
