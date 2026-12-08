import React, { useCallback, useEffect, useId, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { HardDrive, Layers, Plus, RefreshCw } from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { SearchableSelect } from '../components/SearchableSelect';
import { SavedFiltersControl } from '../components/SavedFiltersControl';
import { ExportButton } from '../components/ExportButton';
import { LoteToolbar, cicloDoLote, useSelection } from '../components/baseInstalada/CicloLote';
import {
  Badge, Button, EmptyState, ErrorState, Field, FormAlert, IconButton, PageHeader, Pagination, Select, StatusBadge,
  Tooltip, FilterBar, type AppliedFilter,
} from '../components/ui';
import { AtivoDetailPanel, AtivoListItem } from '../components/baseInstalada/AtivoPanels';
import { CicloFormDrawer } from '../components/baseInstalada/CicloFormDrawer';
import {
  CancelarCicloDialog, CicloDetailDrawer, EncerrarCicloDialog, type CicloAlvo,
} from '../components/baseInstalada/CicloDialogs';
import { MovimentacaoDialogs, type MovimentacaoAlvo } from '../components/baseInstalada/MovimentacaoDialogs';
import {
  CICLO_FILTER_STATUSES, DEFAULT_DETAIL_TAB, SITUACOES, apiErrorMessage, isDetailTab, useCicloTimelines,
  useModulePermission, useUrlParams, type DetailTab, type UrlChanges,
} from '../components/baseInstalada/shared';
import { baseInstaladaService } from '../services/baseInstaladaService';
import type { AtivoComCiclos, Ciclo } from '../services/baseInstaladaService';
import { ativosService } from '../services/ativosService';
import type { Ativo } from '../services/ativosService';
import { clientesService } from '../services/clientesService';
import { lojaTexto } from '../utils/clientes';
import type { Cliente } from '../services/clientesService';
import { contratosService } from '../services/contratosService';
import type { Contrato } from '../services/contratosService';
import { statusLabel, statusOptions } from '../utils/statusRegistry';
import { formatDate } from '../utils/format';
import { useDebouncedValue } from '../hooks/useDebouncedValue';
import { cn } from '../lib/utils';
import { useRestorableState, useUpdateEffect } from '../hooks/useRestorableState';

/** A loja no filtro (AJ-BI-01): "código — Nome Fantasia". */
const lojaLabel = (c?: Cliente) => (c ? lojaTexto(c) : null);

// ─── Base Instalada por projeto ───────────────────────────────────────────────
// Endereço (UX-006): ?busca= &status= &situacao= &cliente= &ativo= &aba=

interface ProjectOverview {
  project: {
    id: number;
    codigo_projeto: string;
    nome_projeto: string;
    status: string;
    segmento: string | null;
    data_inicio: string | null;
    data_fim: string | null;
    business_unit_id: number;
  };
  summary: {
    totalAtivos: number; totalCiclos: number; ciclosAtivos: number;
    pendentes: number; emImplantacao: number; emDevolucao: number;
    devolvidos: number; semMonitoramento: number; clientes: number; contratos: number;
  };
}

const PAGE_SIZE = 15;
const ID_RE = /^\d+$/;
const FILTER_KEYS = ['busca', 'status', 'situacao', 'cliente'] as const;
/** Status das etapas que só aparecem na faixa quando têm ciclos (ou estão filtradas). */
const ETAPAS = [
  { status: 'EM_IMPLANTACAO', label: 'Em implantação', key: 'emImplantacao' },
  { status: 'EM_PROCESSO_DEVOLUCAO', label: 'Em devolução', key: 'emDevolucao' },
  { status: 'DEVOLVIDO', label: 'Devolvidos', key: 'devolvidos' },
] as const;

const plural = (n: number, singular: string, pluralForm: string) => `${n} ${n === 1 ? singular : pluralForm}`;

// ─── Indicador (UX-046: neutro; cor de atenção só quando o número pede ação) ─
// Faixa fina: número e rótulo numa linha. A definição (D-15) vai numa dica e
// na descrição acessível do botão, sem esticar todos os cartões.

const KpiCard: React.FC<{
  label: string;
  value: number;
  /** Definição curta do indicador (dica no hover/foco e descrição acessível). */
  hint?: string;
  attention?: boolean;
  pressed?: boolean;
  onClick?: () => void;
}> = ({ label, value, hint, attention = false, pressed = false, onClick }) => {
  const hintId = useId();
  const content = (
    <>
      <span className={cn('text-lg font-semibold leading-none tabular-nums', attention ? 'text-warning-fg' : 'text-slate-900')}>{value}</span>
      <span className="text-sm text-slate-700">{label}</span>
    </>
  );
  const base = cn(
    'inline-flex items-center gap-2 rounded-lg border bg-white px-3 py-2 text-left',
    attention ? 'border-warning-border' : 'border-slate-200',
  );
  if (!onClick) return <div data-kpi className={base}>{content}</div>;
  const button = (
    <button
      type="button"
      data-kpi
      aria-pressed={pressed}
      aria-describedby={hint ? hintId : undefined}
      onClick={onClick}
      className={cn(base, 'transition-colors hover:border-slate-400 hover:bg-slate-50', pressed && 'border-slate-600 ring-1 ring-slate-600')}
    >
      {content}
    </button>
  );
  if (!hint) return button;
  return (
    <>
      <Tooltip content={hint}>{button}</Tooltip>
      <span id={hintId} className="sr-only">{hint}</span>
    </>
  );
};

export const BaseInstaladaProjeto: React.FC = () => {
  const { projectId: projectIdStr } = useParams<{ projectId: string }>();
  const projectId = projectIdStr ? Number(projectIdStr) : null;
  const { activeBU, activeProject } = useAuth();
  // AJ-BI-02 (bloco B09): com Projeto ativo, a Base Instalada abre direto nele (a escolha do Projeto só existe com "Todos os Projetos").
  const comProjetoAtivo = !!activeProject;
  const voltar = comProjetoAtivo ? undefined : { to: '/base-instalada', label: 'Voltar para projetos' };
  const perm = useModulePermission('base_instalada');
  const permSolicitacoesOe = useModulePermission('solicitacoes_oe'); // bloco B13: o aviso no detalhe do ciclo leva à fila
  const buId = activeBU?.business_unit_id;
  const { get, update } = useUrlParams();

  // ── Estado do endereço ────────────────────────────────────────────────────
  const raw = {
    busca: get('busca'), status: get('status'), situacao: get('situacao'),
    cliente: get('cliente'), ativo: get('ativo'), aba: get('aba'),
  };
  const valid = {
    status: CICLO_FILTER_STATUSES.includes(raw.status),
    situacao: SITUACOES.includes(raw.situacao),
    cliente: ID_RE.test(raw.cliente),
    ativo: ID_RE.test(raw.ativo),
    aba: isDetailTab(raw.aba),
  };
  const search = raw.busca.trim();
  const filterStatus = valid.status ? raw.status : '';
  const filterSituacao = valid.situacao ? raw.situacao : '';
  const filterClienteId = valid.cliente ? raw.cliente : '';
  const selectedAtivoId = valid.ativo ? Number(raw.ativo) : null;
  const detailTab: DetailTab = valid.aba ? (raw.aba as DetailTab) : DEFAULT_DETAIL_TAB;
  const hasFilters = !!(search || filterStatus || filterSituacao || filterClienteId);
  // "Mais filtros": Situação e Cliente (loja); a busca e o Status ficam à vista (padrão global de filtros).
  const moreCount = [filterSituacao, filterClienteId].filter(Boolean).length;

  const invalidKeys = (Object.keys(valid) as (keyof typeof valid)[]).filter(k => raw[k] && !valid[k]).join(',');
  useEffect(() => {
    if (!invalidKeys) return;
    update(Object.fromEntries(invalidKeys.split(',').map(k => [k, null])), { replace: true });
  }, [invalidKeys, update]);

  // ── Visão do projeto ──────────────────────────────────────────────────────
  const [overview, setOverview] = useState<ProjectOverview | null>(null);
  const [overviewLoading, setOverviewLoading] = useState(false);
  const [overviewError, setOverviewError] = useState<string | null>(null);

  // ── Lista ─────────────────────────────────────────────────────────────────
  const [grupos, setGrupos] = useState<AtivoComCiclos[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useRestorableState(`bi-projeto-${projectIdStr ?? ""}`, 'page', 1);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [listVersion, setListVersion] = useState(0);
  const requestRef = useRef(0);

  // ── Busca com debounce (UX-031) ───────────────────────────────────────────
  const [searchInput, setSearchInput] = useState(raw.busca);
  const debouncedSearch = useDebouncedValue(searchInput);
  const typingRef = useRef(false);

  const applySearch = useCallback((value: string) => {
    typingRef.current = false;
    update({ busca: value.trim() || null }, { replace: true });
  }, [update]);

  useEffect(() => {
    if (!typingRef.current || debouncedSearch !== searchInput) return;
    if (debouncedSearch.trim() !== search) applySearch(debouncedSearch);
    else typingRef.current = false;
  }, [debouncedSearch, searchInput, search, applySearch]);

  useEffect(() => {
    if (!typingRef.current && search !== searchInput.trim()) setSearchInput(search);
   
  }, [search]);

  // ── Dados do formulário ───────────────────────────────────────────────────
  const [ativos, setAtivos] = useState<Ativo[]>([]);
  const [clientes, setClientes] = useState<Cliente[]>([]);
  const [contratos, setContratos] = useState<Contrato[]>([]);
  const [loadingClientes, setLoadingClientes] = useState(false);
  const [loadingContratos, setLoadingContratos] = useState(false);

  // ── Diálogos ──────────────────────────────────────────────────────────────
  const [formDrawer, setFormDrawer] = useState<{ open: boolean; ciclo: Ciclo | null; ativoId: number | null }>({
    open: false, ciclo: null, ativoId: null,
  });
  const [encerrarAlvo, setEncerrarAlvo] = useState<CicloAlvo | null>(null);
  const [cancelarAlvo, setCancelarAlvo] = useState<CicloAlvo | null>(null);
  // Bloco B12 (ABI-08, ABI-09, ABI-17): a movimentação aberta (Troca de Endereço, mudança de vínculo, troca técnica e as etapas).
  const [movimentacao, setMovimentacao] = useState<MovimentacaoAlvo | null>(null);
  const [detail, setDetail] = useState<{ open: boolean; loading: boolean; item: Ciclo | null }>({ open: false, loading: false, item: null });
  // Ação em lote (encerrar ciclos com resumo do impacto)
  const [selecting, setSelecting] = useState(false);
  const selection = useSelection();

  const { timelines, toggle: toggleTimeline, loadAll: loadAllTimelines, reload: reloadTimeline } = useCicloTimelines();

  // ── Carregamento ──────────────────────────────────────────────────────────

  const loadOverview = useCallback(async () => {
    if (!projectId || !buId) return;
    setOverviewLoading(true);
    setOverviewError(null);
    try {
      const res = await baseInstaladaService.projetoOverview(projectId);
      setOverview(res.data?.data ?? null);
    } catch (err: any) {
      const status = err?.response?.status;
      // AJ-BI-02: com Projeto ativo, o outro Projeto está fora do contexto (CTX-03).
      if (status === 403 && err?.response?.data?.error?.code === 'projeto-fora-do-contexto' && comProjetoAtivo) {
        setOverviewError('Este Projeto está fora do contexto da sessão: o Projeto ativo é outro. Para vê-lo, use “Trocar empresa ou Projeto”.');
      } else if (status === 403) setOverviewError('Você não possui acesso a este projeto.');
      else if (status === 404) setOverviewError('Projeto não encontrado ou não pertence à empresa ativa.');
      else setOverviewError(apiErrorMessage(err, 'Não foi possível carregar os dados do projeto.'));
    } finally {
      setOverviewLoading(false);
    }
  }, [projectId, buId, comProjetoAtivo]);

  const loadGrupos = useCallback(async () => {
    if (!buId || !projectId) return;
    const requestId = ++requestRef.current;
    setLoading(true);
    setError(null);
    try {
      const res = await baseInstaladaService.listPorAtivo({
        page,
        pageSize: PAGE_SIZE,
        search: search || undefined,
        status: filterStatus || undefined,
        situacao: filterSituacao || undefined,
        cliente_id: filterClienteId ? Number(filterClienteId) : undefined,
        projeto_id: projectId, // sempre o projeto da tela
      });
      if (requestId !== requestRef.current) return;
      const result = (res.data as any)?.data;
      setGrupos(result?.data ?? []);
      setTotal(result?.total ?? 0);
      setListVersion(v => v + 1);
    } catch {
      if (requestId === requestRef.current) setError('Verifique sua conexão e tente novamente.');
    } finally {
      if (requestId === requestRef.current) setLoading(false);
    }
  }, [buId, projectId, page, search, filterStatus, filterSituacao, filterClienteId]);

  useEffect(() => { void loadOverview(); }, [loadOverview]);
  useUpdateEffect(() => { setPage(1); }, [buId, search, filterStatus, filterSituacao, filterClienteId]);
  useEffect(() => { void loadGrupos(); }, [loadGrupos]);

  useEffect(() => {
    if (listVersion === 0 || selectedAtivoId === null) return;
    if (!grupos.some(g => g.ativo_id === selectedAtivoId)) update({ ativo: null, aba: null }, { replace: true });
   
  }, [listVersion]);

  useEffect(() => {
    if (!buId || !projectId) return;
    ativosService.list({ pageSize: 200 })
      .then(res => setAtivos((res.data as any)?.data?.data ?? []))
      .catch(() => setAtivos([]));
    setLoadingClientes(true);
    clientesService.list({ projeto_id: projectId, pageSize: 200 })
      .then(res => setClientes((res.data as any)?.data?.data ?? []))
      .catch(() => setClientes([]))
      .finally(() => setLoadingClientes(false));
    setLoadingContratos(true);
    contratosService.list({ projeto_id: projectId, pageSize: 200 })
      .then(res => setContratos((res.data as any)?.data?.data ?? []))
      .catch(() => setContratos([]))
      .finally(() => setLoadingContratos(false));
  }, [buId, projectId]);

  const selectedGrupo = grupos.find(g => g.ativo_id === selectedAtivoId) ?? null;

  useEffect(() => {
    if (detailTab === 'historico' && selectedGrupo) loadAllTimelines(selectedGrupo.ciclos);
  }, [detailTab, selectedGrupo, loadAllTimelines]);

  // ── Ações ─────────────────────────────────────────────────────────────────

  const setFilters = (changes: UrlChanges) => update(changes);

  const clearFilters = () => {
    typingRef.current = false;
    setSearchInput('');
    update(Object.fromEntries(FILTER_KEYS.map(k => [k, null])));
  };

  // Filtros salvos (mesma consulta do endereço, na ordem fixa das chaves).
  const savedQuery = new URLSearchParams(
    ([['busca', search], ['status', filterStatus], ['situacao', filterSituacao], ['cliente', filterClienteId]] as [string, string][])
      .filter(([, v]) => v),
  ).toString();
  const applySavedFilter = useCallback((query: string) => {
    const params = new URLSearchParams(query);
    typingRef.current = false;
    update({ ...Object.fromEntries(FILTER_KEYS.map(k => [k, params.get(k)])), ativo: null, aba: null });
  }, [update]);

  /** Indicador clicável: filtra pelo status (D-15: "Ciclos ativos" = status Ativo); clicar de novo limpa. */
  const filterByKpi = (status: string) =>
    setFilters({ status: filterStatus === status && !filterSituacao ? null : status, situacao: null });

  const refreshAll = () => Promise.all([loadGrupos(), loadOverview()]);

  const openCreate = (ativoId?: number) => setFormDrawer({ open: true, ciclo: null, ativoId: ativoId ?? null });
  const openEdit = (ciclo: Ciclo) => setFormDrawer({ open: true, ciclo, ativoId: null });
  const closeForm = () => setFormDrawer(f => ({ ...f, open: false }));

  const openDetail = async (id: number) => {
    setDetail({ open: true, loading: true, item: null });
    try {
      const res = await baseInstaladaService.getById(id);
      setDetail({ open: true, loading: false, item: res.data?.data ?? null });
    } catch {
      setDetail({ open: true, loading: false, item: null });
    }
  };

  // ── Guardas ───────────────────────────────────────────────────────────────

  if (!buId) {
    return (
      <div className="space-y-6">
        <PageHeader title="Base instalada do projeto" back={voltar} />
        <EmptyState
          title="Nenhuma empresa ativa"
          description="Selecione a empresa em “Trocar empresa ou Projeto” para continuar."
        />
      </div>
    );
  }

  if (overviewError) {
    return (
      <div className="space-y-6">
        <PageHeader title="Base instalada do projeto" back={voltar} />
        <div className="rounded-xl border border-slate-200 bg-white">
          <ErrorState title={overviewError} onRetry={() => void loadOverview()} retrying={overviewLoading} />
        </div>
      </div>
    );
  }

  const totalPages = Math.max(1, Math.ceil(total / PAGE_SIZE));
  const firstLoad = loading && grupos.length === 0;
  const project = overview?.project ?? null;
  const summary = overview?.summary ?? null;
  const periodo = project && (project.data_inicio || project.data_fim)
    ? ` · ${formatDate(project.data_inicio)} a ${formatDate(project.data_fim)}`
    : '';
  // Clientes e contratos são contexto do projeto, não indicadores de trabalho: vão no subtítulo.
  const vinculos = summary
    ? ` · ${plural(summary.clientes, 'cliente', 'clientes')} · ${plural(summary.contratos, 'contrato', 'contratos')}`
    : '';
  const isKpiPressed = (status: string) => filterStatus === status && !filterSituacao;
  // Etiquetas dos filtros do painel "Mais filtros" (a busca e o Status já ficam à vista).
  const appliedFilters: AppliedFilter[] = [
    ...(filterSituacao ? [{ key: 'situacao', label: 'Situação', value: statusLabel('situacao', filterSituacao), onRemove: () => setFilters({ situacao: null }) }] : []),
    ...(filterClienteId ? [{
      key: 'cliente',
      label: 'Cliente',
      value: lojaLabel(clientes.find(c => String(c.id) === filterClienteId)) ?? (loadingClientes ? 'Carregando…' : `#${filterClienteId}`),
      onRemove: () => setFilters({ cliente: null }),
    }] : []),
  ];

  return (
    <div className="space-y-5">
      {/* ── Cabeçalho do projeto ─────────────────────────────────────────── */}
      {overviewLoading && !overview ? (
        <div className="space-y-4" aria-busy="true">
          <div className="space-y-2">
            <div className="h-4 w-32 animate-pulse rounded bg-slate-200" />
            <div className="h-7 w-64 animate-pulse rounded bg-slate-200" />
          </div>
          <div className="flex flex-wrap gap-2">
            {[1, 2, 3].map(i => <div key={i} className="h-9 w-36 animate-pulse rounded-lg bg-slate-200" />)}
          </div>
        </div>
      ) : project && summary ? (
        <>
          <PageHeader
            title={project.nome_projeto}
            documentTitle={`${project.nome_projeto} · Base Instalada`}
            description={`Base instalada do projeto${periodo}${vinculos}`}
            back={voltar}
            meta={(
              <>
                <span className="font-mono text-sm text-slate-600">{project.codigo_projeto}</span>
                <StatusBadge domain="projeto" status={project.status} />
                {project.segmento && <Badge tone="neutral">{project.segmento}</Badge>}
              </>
            )}
            actions={(
              <>
                <Button asChild variant="secondary">
                  <Link to="/base-instalada/geral">
                    <Layers className="h-4 w-4" aria-hidden="true" />
                    Ver toda a base
                  </Link>
                </Button>
                <IconButton
                  label="Atualizar dados do projeto"
                  icon={<RefreshCw />}
                  variant="secondary"
                  size="lg"
                  onClick={() => void refreshAll()}
                />
                {perm.canCreate && (
                  <Button leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />} onClick={() => openCreate()}>
                    Novo ciclo
                  </Button>
                )}
              </>
            )}
          />

          <section aria-label="Indicadores do projeto" className="flex flex-wrap gap-2">
            <KpiCard label="Total de ativos" value={summary.totalAtivos} />
            <KpiCard
              label="Ciclos ativos"
              hint="Ciclos com status Ativo"
              value={summary.ciclosAtivos}
              pressed={isKpiPressed('ATIVO')}
              onClick={() => filterByKpi('ATIVO')}
            />
            <KpiCard
              label="Pendentes"
              value={summary.pendentes}
              attention={summary.pendentes > 0}
              pressed={isKpiPressed('PENDENTE')}
              onClick={() => filterByKpi('PENDENTE')}
            />
            {/* Etapas zeradas não ocupam espaço; continuam no filtro de status. */}
            {ETAPAS.filter(e => summary[e.key] > 0 || isKpiPressed(e.status)).map(e => (
              <KpiCard
                key={e.status}
                label={e.label}
                value={summary[e.key]}
                pressed={isKpiPressed(e.status)}
                onClick={() => filterByKpi(e.status)}
              />
            ))}
          </section>

          {summary.clientes === 0 && (
            <FormAlert tone="warning">
              Este projeto não tem lojas com Vínculo de Cliente Ativo. Cadastre os vínculos em Vínculos de Clientes para informar a loja nos ciclos.
            </FormAlert>
          )}
        </>
      ) : null}

      {/* ── Mestre-detalhe ───────────────────────────────────────────────── */}
      {/* Altura: tela − cabeçalho do app (--app-chrome, muda com a posição do menu) − cabeçalho e faixa desta página */}
      <div
        className="flex overflow-hidden rounded-xl border border-slate-200 bg-white"
        style={{ height: 'calc(100vh - var(--app-chrome, 4rem) - 15rem)', minHeight: '30rem' }}
      >
        <section
          aria-label="Lista de ativos do projeto"
          className={cn(
            'w-full flex-shrink-0 flex-col border-r border-slate-200 bg-white md:flex md:w-[22rem] xl:w-[26rem]',
            selectedGrupo ? 'hidden' : 'flex',
          )}
        >
          <div className="flex-shrink-0 space-y-2 border-b border-slate-200 p-3">
            <FilterBar
              stacked
              restoreKey={`bi-projeto-${projectIdStr ?? ''}`}
              search={{
                label: 'Buscar no projeto',
                value: searchInput,
                onChange: v => { typingRef.current = true; setSearchInput(v); },
                onSubmit: () => applySearch(searchInput),
                submitLabel: 'Pesquisar',
                placeholder: 'Ciclo, ativo, nº de série, patrimônio, Código de Terceiros, loja ou Contrato',
              }}
              primary={(
                <Field label="Status">
                  <Select
                    size="sm"
                    value={filterStatus}
                    onChange={e => setFilters({ status: e.target.value || null })}
                    placeholder="Todos os status"
                    options={statusOptions('ciclo', CICLO_FILTER_STATUSES)}
                  />
                </Field>
              )}
              moreCount={moreCount}
              hasFilters={hasFilters}
              onClear={clearFilters}
              applied={appliedFilters}
              actions={(
                <>
                  <SavedFiltersControl screenKey="base-instalada-projeto" currentQuery={savedQuery} onApply={applySavedFilter} />
                  <ExportButton
                    url="/v1/base-instalada/export"
                    fileName="base-instalada-projeto.xlsx"
                    params={{
                      projeto_id: projectId ?? undefined, search: search || undefined, status: filterStatus || undefined,
                      situacao: filterSituacao || undefined, cliente_id: filterClienteId || undefined,
                    }}
                  />
                </>
              )}
            >
              <Field label="Situação">
                <Select
                  size="sm"
                  value={filterSituacao}
                  onChange={e => setFilters({ situacao: e.target.value || null })}
                  placeholder="Todas as situações"
                  options={statusOptions('situacao')}
                />
              </Field>
              <Field label="Cliente (loja)">
                <SearchableSelect
                  options={clientes.map(c => ({ value: String(c.id), label: lojaLabel(c) ?? c.razao_social }))}
                  value={filterClienteId}
                  onChange={v => setFilters({ cliente: v || null })}
                  placeholder="Todas as lojas"
                  emptyLabel="Todas as lojas"
                  loading={loadingClientes}
                />
              </Field>
            </FilterBar>
          </div>

          <div className="min-h-0 flex-1 overflow-y-auto" aria-busy={loading || undefined}>
            {firstLoad ? (
              <div className="space-y-2 p-3" data-skeleton>
                {[...Array(6)].map((_, i) => <div key={i} className="skeleton-wave h-16 rounded-lg" />)}
              </div>
            ) : error ? (
              <ErrorState compact title="Não foi possível carregar a base instalada do projeto." description={error} onRetry={() => void loadGrupos()} retrying={loading} />
            ) : grupos.length === 0 ? (
              hasFilters ? (
                <EmptyState
                  compact
                  icon={<HardDrive className="h-6 w-6" />}
                  title="Nenhum equipamento encontrado para os filtros aplicados."
                  action={<Button variant="secondary" size="sm" onClick={clearFilters}>Limpar filtros</Button>}
                />
              ) : (
                <EmptyState
                  compact
                  icon={<HardDrive className="h-6 w-6" />}
                  title="Este projeto ainda não possui equipamentos alocados."
                  description="Crie o primeiro ciclo para alocar um equipamento."
                  action={perm.canCreate && (
                    <Button variant="secondary" size="sm" leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />} onClick={() => openCreate()}>
                      Novo ciclo
                    </Button>
                  )}
                />
              )
            ) : (
              <div className={cn(loading && 'opacity-60')}>
                <div className="flex flex-wrap items-center justify-between gap-2 border-b border-slate-200 bg-slate-50 px-3 py-1">
                  <p className="text-xs text-slate-600" aria-live="polite">
                    {total} ativo{total !== 1 ? 's' : ''} · página {page} de {totalPages}
                  </p>
                  {perm.canUpdate && (
                    <LoteToolbar grupos={grupos} selecting={selecting} onSelectingChange={setSelecting} selection={selection} onDone={() => void refreshAll()} />
                  )}
                </div>
                <ul aria-label="Ativos do projeto">
                  {grupos.map(grupo => {
                    const cicloId = cicloDoLote(grupo);
                    return (
                      <AtivoListItem
                        key={grupo.ativo_id}
                        grupo={grupo}
                        meta={grupo.fabricante}
                        selected={selectedAtivoId === grupo.ativo_id}
                        onSelect={() => update({ ativo: grupo.ativo_id, aba: null })}
                        selectable={selecting && cicloId !== null}
                        checked={cicloId !== null && selection.selected.has(cicloId)}
                        onCheckedChange={on => cicloId !== null && selection.toggle(cicloId, on)}
                      />
                    );
                  })}
                </ul>
              </div>
            )}
          </div>

          <div className="flex-shrink-0 border-t border-slate-200 bg-white px-2 py-2">
            <Pagination
              page={page}
              totalPages={totalPages}
              total={total}
              pageSize={PAGE_SIZE}
              onPageChange={setPage}
              itemLabel={{ singular: 'ativo', plural: 'ativos' }}
              compact
            />
          </div>
        </section>

        <section
          aria-label="Detalhe do ativo"
          className={cn('min-w-0 flex-1 flex-col overflow-hidden md:flex', selectedGrupo ? 'flex' : 'hidden')}
        >
          {selectedGrupo ? (
            <AtivoDetailPanel
              grupo={selectedGrupo}
              tab={detailTab}
              onTabChange={tab => update({ aba: tab === DEFAULT_DETAIL_TAB ? null : tab }, { replace: true })}
              perm={perm}
              timelines={timelines}
              onToggleTimeline={toggleTimeline}
              onRetryTimeline={id => void reloadTimeline(id)}
              onOpenDetail={id => void openDetail(id)}
              onCreate={id => openCreate(id)}
              onEdit={openEdit}
              onEncerrar={c => setEncerrarAlvo({ id: c.id, ciclo_codigo: c.ciclo_codigo })}
              onCancelar={c => setCancelarAlvo({ id: c.id, ciclo_codigo: c.ciclo_codigo })}
              onMovimentar={(acao, c) => setMovimentacao({ acao, ciclo: c, ciclos: selectedGrupo.ciclos })}
              onBack={() => update({ ativo: null, aba: null })}
            />
          ) : (
            <div className="flex flex-1 items-center justify-center bg-slate-50 p-8">
              <EmptyState
                icon={<HardDrive className="h-6 w-6" />}
                title={!loading && !error && grupos.length === 0 ? 'Nenhum equipamento para exibir' : 'Selecione um equipamento'}
                description={!loading && !error && grupos.length === 0
                  ? 'Quando houver equipamentos na lista, selecione um para ver detalhes, ciclos e histórico.'
                  : 'Escolha um ativo na lista para ver detalhes, ciclos e histórico.'}
              />
            </div>
          )}
        </section>
      </div>

      <CicloFormDrawer
        open={formDrawer.open}
        ciclo={formDrawer.ciclo}
        prefilledAtivoId={formDrawer.ativoId}
        ativos={ativos}
        project={project}
        projectContratos={contratos}
        loadingProjectContratos={loadingContratos}
        requireDataInicio
        canUpdate={perm.canUpdate}
        canDelete={perm.canDelete}
        onClose={closeForm}
        onSaved={() => { closeForm(); void refreshAll(); }}
        onStatusChanged={() => void refreshAll()}
      />

      <EncerrarCicloDialog
        ciclo={encerrarAlvo}
        onClose={() => setEncerrarAlvo(null)}
        onDone={() => { setEncerrarAlvo(null); void refreshAll(); }}
      />

      <CancelarCicloDialog
        ciclo={cancelarAlvo}
        onClose={() => setCancelarAlvo(null)}
        onDone={() => { setCancelarAlvo(null); void refreshAll(); }}
      />

      <MovimentacaoDialogs
        alvo={movimentacao}
        onClose={() => setMovimentacao(null)}
        onDone={() => { setMovimentacao(null); void refreshAll(); }}
      />

      <CicloDetailDrawer
        open={detail.open}
        loading={detail.loading}
        item={detail.item}
        onClose={() => setDetail({ open: false, loading: false, item: null })}
        onOpenCiclo={id => void openDetail(id)}
        podeAbrirSolicitacoesOe={permSolicitacoesOe.canRead}
      />
    </div>
  );
};
