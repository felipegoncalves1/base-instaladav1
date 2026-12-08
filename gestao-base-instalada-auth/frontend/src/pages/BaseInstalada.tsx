import React, { useCallback, useEffect, useRef, useState } from 'react';
import { HardDrive, Plus, TriangleAlert } from 'lucide-react';
import { useNavigate } from 'react-router-dom';
import { useAuth } from '../context/AuthContext';
import { SearchableSelect } from '../components/SearchableSelect';
import { AsyncSelect } from '../components/AsyncSelect';
import type { SearchableSelectOption } from '../components/SearchableSelect';
import { FavoritePageButton } from '../components/FavoritePageButton';
import { SavedFiltersControl } from '../components/SavedFiltersControl';
import { ExportButton } from '../components/ExportButton';
import { LoteToolbar, cicloDoLote, useSelection } from '../components/baseInstalada/CicloLote';
import { SkeletonTable } from '../components/ui/SkeletonTable';
import {
  Button, DateRangeFilter, EmptyState, ErrorState, Field, FilterBar, PageHeader, Pagination, Select,
  periodLabel, type AppliedFilter,
} from '../components/ui';
import { formatDate } from '../utils/format';
import { AtivoDetailPanel, AtivoListItem } from '../components/baseInstalada/AtivoPanels';
import { CicloFormDrawer } from '../components/baseInstalada/CicloFormDrawer';
import {
  CancelarCicloDialog, CicloDetailDrawer, EncerrarCicloDialog, type CicloAlvo,
} from '../components/baseInstalada/CicloDialogs';
import { MovimentacaoDialogs, type MovimentacaoAlvo } from '../components/baseInstalada/MovimentacaoDialogs';
import {
  CICLO_FILTER_STATUSES, DEFAULT_DETAIL_TAB, SITUACOES, isDetailTab, useCicloTimelines, useModulePermission,
  useUrlParams, type DetailTab, type UrlChanges,
} from '../components/baseInstalada/shared';
import { lookupService, type LookupOption } from '../services/lookupService';
import { baseInstaladaService } from '../services/baseInstaladaService';
import type { AtivoComCiclos, Ciclo } from '../services/baseInstaladaService';
import { ativosService } from '../services/ativosService';
import type { Ativo } from '../services/ativosService';
import { clientesService } from '../services/clientesService';
import { lojaTexto } from '../utils/clientes';
import { projetosService } from '../services/projetosService';
import type { Projeto } from '../services/projetosService';
import { contratosService } from '../services/contratosService';
import type { Contrato } from '../services/contratosService';
import { statusLabel, statusOptions } from '../utils/statusRegistry';
import { useDebouncedValue } from '../hooks/useDebouncedValue';
import { cn } from '../lib/utils';
import { useRestorableState, useUpdateEffect } from '../hooks/useRestorableState';

// ─── Base Instalada — visão geral (todos os projetos da BU) ──────────────────
// Filtros, ativo selecionado e aba ficam no endereço (UX-006):
// ?busca= &status= &situacao= &cliente= &projeto= &contrato=
// &equipamento= &inicio= &fim= &ativo= &aba=
// Bloco B08 (AJ-BI-01): o filtro "Localidade" saiu e o "Cliente" busca a loja.

const PAGE_SIZE = 15;
const ID_RE = /^\d+$/;
const DATE_RE = /^\d{4}-\d{2}-\d{2}$/;

const ADVANCED_KEYS = ['situacao', 'cliente', 'projeto', 'contrato', 'equipamento', 'inicio', 'fim'] as const;

/** Busca da loja no filtro (AJ-BI-01): as lojas Ativas pelo Código de Terceiros, Nome Fantasia, Razão Social ou CNPJ. */
async function buscarLojasDoFiltro(search: string): Promise<LookupOption[]> {
  const res = await lookupService.clientes({ search, pageSize: 20 });
  return (res.data?.data ?? []).map(o => ({
    ...o,
    label: lojaTexto({ codigo_terceiros: o.meta?.codigo_terceiros, nome_fantasia: o.meta?.nome_fantasia, razao_social: o.label }) ?? o.label,
  }));
}
const ALL_FILTER_KEYS = ['busca', 'status', ...ADVANCED_KEYS] as const;

const StatusChip: React.FC<{ pressed: boolean; onClick: () => void; children: React.ReactNode }> = ({ pressed, onClick, children }) => (
  <button
    type="button"
    aria-pressed={pressed}
    onClick={onClick}
    className={cn(
      'inline-flex h-8 items-center rounded-full border px-3 text-xs font-medium transition-colors',
      pressed ? 'border-primary bg-primary text-white' : 'border-slate-300 bg-white text-slate-700 hover:bg-slate-50',
    )}
  >
    {children}
  </button>
);

export const BaseInstalada: React.FC = () => {
  const { activeBU, activeProject } = useAuth();
  const perm = useModulePermission('base_instalada');
  const permSolicitacoesOe = useModulePermission('solicitacoes_oe'); // bloco B13: o aviso no detalhe do ciclo leva à fila
  const navigate = useNavigate();
  const buId = activeBU?.business_unit_id;
  const { get, update } = useUrlParams();
  // AJ-BI-02 (bloco B09): com Projeto ativo, a visão geral fica nele — o servidor lista só os ciclos dele, o filtro "Projeto" mostra só ele
  // (desabilitado) e o Novo ciclo nasce nele. Com "Todos os Projetos", os Projetos da abrangência, como antes.
  const projetoAtivoId = activeProject ? String(activeProject.id) : '';
  const projetoAtivoLabel = activeProject ? `${activeProject.codigo} — ${activeProject.nome}` : '';
  const projetoFixo = activeProject ? { id: activeProject.id, codigo_projeto: activeProject.codigo, nome_projeto: activeProject.nome } : null;

  // ── Estado do endereço ────────────────────────────────────────────────────
  const raw = {
    busca: get('busca'),
    status: get('status'),
    situacao: get('situacao'),
    cliente: get('cliente'),
    projeto: get('projeto'),
    contrato: get('contrato'),
    equipamento: get('equipamento'),
    inicio: get('inicio'),
    fim: get('fim'),
    ativo: get('ativo'),
    aba: get('aba'),
  };
  const valid = {
    status: CICLO_FILTER_STATUSES.includes(raw.status),
    situacao: SITUACOES.includes(raw.situacao),
    cliente: ID_RE.test(raw.cliente),
    projeto: ID_RE.test(raw.projeto),
    contrato: ID_RE.test(raw.contrato),
    equipamento: ID_RE.test(raw.equipamento),
    inicio: DATE_RE.test(raw.inicio),
    fim: DATE_RE.test(raw.fim),
    ativo: ID_RE.test(raw.ativo),
    aba: isDetailTab(raw.aba),
  };
  const search = raw.busca.trim();
  const filterStatus = valid.status ? raw.status : '';
  const filterSituacao = valid.situacao ? raw.situacao : '';
  const filterClienteId = valid.cliente ? raw.cliente : '';
  // O Projeto do filtro é o Projeto ativo, quando houver (o do endereço só vale com "Todos os Projetos").
  const filterProjetoUrl = valid.projeto ? raw.projeto : '';
  const filterProjetoId = projetoAtivoId || filterProjetoUrl;
  const filterContratoId = valid.contrato ? raw.contrato : '';
  const filterAtivoId = valid.equipamento ? raw.equipamento : '';
  const filterDataInicio = valid.inicio ? raw.inicio : '';
  const filterDataFim = valid.fim ? raw.fim : '';
  const selectedAtivoId = valid.ativo ? Number(raw.ativo) : null;
  const detailTab: DetailTab = valid.aba ? (raw.aba as DetailTab) : DEFAULT_DETAIL_TAB;

  // Parâmetros inválidos são ignorados e removidos do endereço.
  const invalidKeys = (Object.keys(valid) as (keyof typeof valid)[]).filter(k => raw[k] && !valid[k]).join(',');
  useEffect(() => {
    if (!invalidKeys) return;
    update(Object.fromEntries(invalidKeys.split(',').map(k => [k, null])), { replace: true });
  }, [invalidKeys, update]);

  // ── Lista ─────────────────────────────────────────────────────────────────
  const [grupos, setGrupos] = useState<AtivoComCiclos[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useRestorableState('bi-geral', 'page', 1);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [listVersion, setListVersion] = useState(0);
  const requestRef = useRef(0);

  // ── Busca: digitação com debounce; Enter e lupa aplicam na hora (UX-031) ──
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

  // Endereço mudou por fora (voltar do navegador): o campo acompanha.
  useEffect(() => {
    if (!typingRef.current && search !== searchInput.trim()) setSearchInput(search);
   
  }, [search]);

  // ── Combos ────────────────────────────────────────────────────────────────
  const [ativos, setAtivos] = useState<Ativo[]>([]);
  /** Rótulo da loja do filtro (a do endereço é lida pelo id). */
  const [filterClienteLabel, setFilterClienteLabel] = useState('');
  const [filterProjetos, setFilterProjetos] = useState<SearchableSelectOption[]>([]);
  const [filterContratos, setFilterContratos] = useState<SearchableSelectOption[]>([]);
  /** Os Contratos Ativos do filtro (com Projeto ativo, os dele: o formulário do ciclo os usa com o Projeto fixo). */
  const [contratosDoFiltro, setContratosDoFiltro] = useState<Contrato[]>([]);
  const [loadingFilterProjetos, setLoadingFilterProjetos] = useState(false);
  const [loadingFilterContratos, setLoadingFilterContratos] = useState(false);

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

  // "Mais filtros": Situação, Cliente (loja), Projeto, Contrato, Equipamento e o período (conta como 1); a busca e o Status ficam à vista.
  // O Projeto ativo é o contexto da sessão, não um filtro aplicado.
  const advancedCount = [
    filterSituacao, filterClienteId, !projetoAtivoId && filterProjetoUrl, filterContratoId, filterAtivoId, filterDataInicio || filterDataFim,
  ].filter(Boolean).length;
  const hasFilters = !!(search || filterStatus || advancedCount > 0);

  const { timelines, toggle: toggleTimeline, loadAll: loadAllTimelines, reload: reloadTimeline, reset: resetTimelines } = useCicloTimelines();

  // ── Carregamento ──────────────────────────────────────────────────────────

  const loadGrupos = useCallback(async () => {
    if (!buId) return;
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
        projeto_id: filterProjetoId ? Number(filterProjetoId) : undefined,
        contrato_id: filterContratoId ? Number(filterContratoId) : undefined,
        ativo_id: filterAtivoId ? Number(filterAtivoId) : undefined,
        data_inicio: filterDataInicio || undefined,
        data_fim: filterDataFim || undefined,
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
  }, [buId, page, search, filterStatus, filterSituacao, filterClienteId, filterProjetoId, filterContratoId, filterAtivoId, filterDataInicio, filterDataFim]);

  useUpdateEffect(() => { setPage(1); },
    [buId, search, filterStatus, filterSituacao, filterClienteId, filterProjetoId, filterContratoId, filterAtivoId, filterDataInicio, filterDataFim]);

  useEffect(() => { void loadGrupos(); }, [loadGrupos]);

  // Ativo do endereço que não está na lista carregada: volta para "Selecione um ativo".
  useEffect(() => {
    if (listVersion === 0 || selectedAtivoId === null) return;
    if (!grupos.some(g => g.ativo_id === selectedAtivoId)) update({ ativo: null, aba: null }, { replace: true });
   
  }, [listVersion]);

  useEffect(() => {
    if (!buId) return;
    ativosService.list({ status: 'ATIVO', pageSize: 200 })
      .then(res => setAtivos(res.data?.data?.data ?? []))
      .catch(() => setAtivos([]));
  }, [buId]);

  // A loja do filtro vinda do endereço (ou de um filtro salvo): o rótulo vem do cadastro dela.
  useEffect(() => {
    if (!filterClienteId) { setFilterClienteLabel(''); return; }
    let cancelled = false;
    Promise.resolve()
      .then(() => clientesService.getById(Number(filterClienteId)))
      .then(res => {
        const c = res?.data?.data;
        if (!cancelled && c) setFilterClienteLabel(lojaTexto(c) ?? c.razao_social);
      })
      .catch(() => undefined);
    return () => { cancelled = true; };
  }, [filterClienteId]);

  // Ao TROCAR de BU (não na montagem), as seleções da BU anterior deixam de valer.
  const prevBuIdRef = useRef<number | undefined>(undefined);
  useEffect(() => {
    if (prevBuIdRef.current === undefined) { prevBuIdRef.current = buId; return; }
    if (prevBuIdRef.current === buId) return;
    prevBuIdRef.current = buId;
    typingRef.current = false;
    setSearchInput('');
    update(Object.fromEntries([...ALL_FILTER_KEYS, 'ativo', 'aba'].map(k => [k, null])), { replace: true });
    setFilterProjetos([]);
    setFilterContratos([]);
    resetTimelines();
   
  }, [buId]);

  useEffect(() => {
    if (!buId) { setFilterProjetos([]); return; }
    // Com Projeto ativo, a única opção é ele (sem consultar a lista de Projetos).
    if (projetoAtivoId) {
      setFilterProjetos([{ value: projetoAtivoId, label: projetoAtivoLabel }]);
      return;
    }
    let cancelled = false;
    setLoadingFilterProjetos(true);
    projetosService.list({ status: 'ATIVO', pageSize: 200 })
      .then(res => (res.data?.data?.data ?? []).map((p: Projeto) => ({ value: String(p.id), label: `${p.codigo_projeto} — ${p.nome_projeto}` })))
      .then(opts => { if (!cancelled) setFilterProjetos(opts); })
      .catch(() => { if (!cancelled) setFilterProjetos([]); })
      .finally(() => { if (!cancelled) setLoadingFilterProjetos(false); });
    return () => { cancelled = true; };
  }, [buId, projetoAtivoId, projetoAtivoLabel]);

  useEffect(() => {
    if (!buId) { setFilterContratos([]); return; }
    let cancelled = false;
    setLoadingFilterContratos(true);
    const params: { pageSize: number; status: string; projeto_id?: number } = { pageSize: 200, status: 'ATIVO' };
    if (filterProjetoId) params.projeto_id = Number(filterProjetoId);
    contratosService.list(params)
      .then(res => {
        if (cancelled) return;
        const lista: Contrato[] = res.data?.data?.data ?? [];
        setContratosDoFiltro(lista);
        setFilterContratos(lista.map(c => ({ value: String(c.id), label: c.numero_contrato })));
      })
      .catch(() => { if (!cancelled) { setContratosDoFiltro([]); setFilterContratos([]); } })
      .finally(() => { if (!cancelled) setLoadingFilterContratos(false); });
    return () => { cancelled = true; };
  }, [buId, filterProjetoId]);

  const selectedGrupo = grupos.find(g => g.ativo_id === selectedAtivoId) ?? null;

  useEffect(() => {
    if (detailTab === 'historico' && selectedGrupo) loadAllTimelines(selectedGrupo.ciclos);
  }, [detailTab, selectedGrupo, loadAllTimelines]);

  // ── Ações ─────────────────────────────────────────────────────────────────

  const setFilters = (changes: UrlChanges) => update(changes);

  const clearFilters = () => {
    typingRef.current = false;
    setSearchInput('');
    update(Object.fromEntries(ALL_FILTER_KEYS.map(k => [k, null])));
  };

  // Filtros salvos: a consulta é a dos filtros aplicados, na ordem fixa das chaves.
  const savedQuery = new URLSearchParams(
    ([
      ['busca', search], ['status', filterStatus], ['situacao', filterSituacao], ['cliente', filterClienteId],
      ['projeto', filterProjetoUrl], ['contrato', filterContratoId],
      ['equipamento', filterAtivoId], ['inicio', filterDataInicio], ['fim', filterDataFim],
    ] as [string, string][]).filter(([, v]) => v),
  ).toString();
  const applySavedFilter = useCallback((query: string) => {
    const params = new URLSearchParams(query);
    typingRef.current = false;
    update({ ...Object.fromEntries(ALL_FILTER_KEYS.map(k => [k, params.get(k)])), ativo: null, aba: null });
  }, [update]);

  const openCreate = (ativoId?: number) => setFormDrawer({ open: true, ciclo: null, ativoId: ativoId ?? null });
  const openEdit = (ciclo: Ciclo) => setFormDrawer({ open: true, ciclo, ativoId: null });
  const closeForm = () => setFormDrawer(f => ({ ...f, open: false }));

  // Atalho das Ações Rápidas (?action=new) abre o formulário de Novo Ciclo uma
  // vez e sai do endereço, para que recarregar a página não o reabra.
  const createActionHandled = useRef(false);
  useEffect(() => {
    if (createActionHandled.current || get('action') !== 'new' || !buId) return;
    createActionHandled.current = true;
    if (perm.canCreate) openCreate();
    update({ action: null }, { replace: true });
  }, [get, buId, perm.canCreate, update]);  

  const openDetail = async (id: number) => {
    setDetail({ open: true, loading: true, item: null });
    try {
      const res = await baseInstaladaService.getById(id);
      setDetail({ open: true, loading: false, item: res.data?.data ?? null });
    } catch {
      setDetail({ open: true, loading: false, item: null });
    }
  };

  const totalPages = Math.max(1, Math.ceil(total / PAGE_SIZE));
  const firstLoad = loading && grupos.length === 0;

  // Etiquetas dos filtros avançados (ficam à vista mesmo com o painel recolhido).
  const optionLabel = (options: { value: string; label: string }[], id: string) =>
    options.find(o => o.value === id)?.label ?? `#${id}`;
  const appliedFilters: AppliedFilter[] = [
    ...(filterSituacao ? [{ key: 'situacao', label: 'Situação', value: statusLabel('situacao', filterSituacao), onRemove: () => setFilters({ situacao: null }) }] : []),
    ...(filterClienteId ? [{
      key: 'cliente', label: 'Cliente (loja)',
      value: filterClienteLabel || `#${filterClienteId}`,
      onRemove: () => setFilters({ cliente: null }),
    }] : []),
    // O Projeto ativo é o contexto da sessão, não um filtro que se remove.
    ...(filterProjetoId && !projetoAtivoId ? [{ key: 'projeto', label: 'Projeto', value: optionLabel(filterProjetos, filterProjetoId), onRemove: () => setFilters({ projeto: null, contrato: null }) }] : []),
    ...(filterContratoId ? [{ key: 'contrato', label: 'Contrato', value: optionLabel(filterContratos, filterContratoId), onRemove: () => setFilters({ contrato: null }) }] : []),
    ...(filterAtivoId ? [{
      key: 'equipamento', label: 'Equipamento',
      value: ativos.find(a => String(a.id) === filterAtivoId)?.descricao ?? `#${filterAtivoId}`,
      onRemove: () => setFilters({ equipamento: null }),
    }] : []),
    ...(filterDataInicio || filterDataFim ? [{
      key: 'periodo', label: 'Período do ciclo',
      value: periodLabel(filterDataInicio, filterDataFim, iso => formatDate(iso)),
      onRemove: () => setFilters({ inicio: null, fim: null }),
    }] : []),
  ];

  const header = (
    <PageHeader
      title="Visão geral da Base Instalada"
      description={activeProject
        ? `Equipamentos e ciclos do Projeto ativo ${activeProject.codigo} — ${activeProject.nome}.`
        : 'Equipamentos e ciclos dos Projetos da sua abrangência na empresa ativa.'}
      back={{ to: '/base-instalada', label: 'Voltar para projetos' }}
      meta={(
        <FavoritePageButton
          moduleName="base_instalada"
          favoriteKey="base-instalada-geral"
          label="Base Instalada — visão geral"
          route="/base-instalada/geral"
          icon="database"
        />
      )}
      actions={buId && (
        <>
          {/* Bloco B11 (ABI-10): os ciclos com pendência para o OE (segue a abrangência). */}
          <Button variant="secondary" leftIcon={<TriangleAlert className="h-4 w-4" aria-hidden="true" />}
            onClick={() => navigate('/base-instalada/pendencias-oe')}>
            Pendências para o OE
          </Button>
          {perm.canCreate && (
            <Button leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />} onClick={() => openCreate()}>
              Novo ciclo
            </Button>
          )}
        </>
      )}
    />
  );

  if (!buId) {
    return (
      <div className="space-y-6">
        {header}
        <EmptyState
          title="Nenhuma empresa ativa"
          description="Selecione a empresa em “Trocar empresa ou Projeto” para acessar a Base Instalada."
        />
      </div>
    );
  }

  return (
    <div className="-m-6 flex flex-col overflow-hidden lg:-m-8" style={{ height: 'calc(100vh - var(--app-chrome, 4rem))' }}>
      <div className="flex-shrink-0 border-b border-slate-200 bg-white px-6 py-4">{header}</div>

      <div className="flex min-h-0 flex-1 overflow-hidden">
        {/* ── Lista de ativos ─────────────────────────────────────────────── */}
        <section
          aria-label="Lista de ativos"
          className={cn(
            'w-full flex-shrink-0 flex-col overflow-hidden border-r border-slate-200 bg-white md:flex md:w-[22rem] xl:w-[26rem]',
            selectedGrupo ? 'hidden' : 'flex',
          )}
        >
          <div className="flex-shrink-0 space-y-3 border-b border-slate-200 p-4">
            <FilterBar
              stacked
              restoreKey="bi-geral"
              search={{
                label: 'Buscar na base instalada',
                value: searchInput,
                onChange: v => { typingRef.current = true; setSearchInput(v); },
                onSubmit: () => applySearch(searchInput),
                submitLabel: 'Pesquisar',
                placeholder: 'Ciclo, ativo, nº de série, patrimônio, Código de Terceiros, loja, Projeto ou Contrato',
              }}
              primary={(
                <div role="group" aria-label="Filtrar por status" className="flex flex-wrap gap-1.5">
                  <StatusChip pressed={!filterStatus} onClick={() => setFilters({ status: null })}>Todos</StatusChip>
                  {CICLO_FILTER_STATUSES.map(s => (
                    <StatusChip
                      key={s}
                      pressed={filterStatus === s}
                      onClick={() => setFilters({ status: filterStatus === s ? null : s })}
                    >
                      {statusLabel('ciclo', s)}
                    </StatusChip>
                  ))}
                </div>
              )}
              moreCount={advancedCount}
              hasFilters={hasFilters}
              onClear={clearFilters}
              applied={appliedFilters}
              actions={(
                <>
                  <SavedFiltersControl screenKey="base-instalada-geral" currentQuery={savedQuery} onApply={applySavedFilter} />
                  <ExportButton
                    url="/v1/base-instalada/export"
                    fileName="base-instalada.xlsx"
                    params={{
                      search: search || undefined, status: filterStatus || undefined, situacao: filterSituacao || undefined,
                      cliente_id: filterClienteId || undefined, projeto_id: filterProjetoId || undefined,
                      contrato_id: filterContratoId || undefined,
                      ativo_id: filterAtivoId || undefined, data_inicio: filterDataInicio || undefined, data_fim: filterDataFim || undefined,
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
                <AsyncSelect
                  value={filterClienteId}
                  onChange={v => setFilters({ cliente: v || null })}
                  fetcher={buscarLojasDoFiltro}
                  initialLabel={filterClienteLabel || undefined}
                  placeholder="Todas as lojas"
                />
              </Field>
              <Field
                label="Projeto"
                description={activeProject ? 'Projeto ativo da sessão. Para ver outro, use “Trocar empresa ou Projeto”.' : undefined}
              >
                <SearchableSelect
                  options={filterProjetos}
                  value={filterProjetoId}
                  onChange={v => setFilters({ projeto: v || null, contrato: null })}
                  disabled={!!activeProject}
                  placeholder="Todos os projetos"
                  emptyLabel="Todos os projetos"
                  loading={loadingFilterProjetos}
                />
              </Field>
              <Field label="Contrato">
                <SearchableSelect
                  options={filterContratos}
                  value={filterContratoId}
                  onChange={v => setFilters({ contrato: v || null })}
                  placeholder="Todos os contratos"
                  emptyLabel="Todos os contratos"
                  loading={loadingFilterContratos}
                />
              </Field>
              <Field label="Equipamento">
                <SearchableSelect
                  options={ativos.map(a => ({ value: String(a.id), label: `${a.descricao}${a.numero_serie ? ` — ${a.numero_serie}` : ''}` }))}
                  value={filterAtivoId}
                  onChange={v => setFilters({ equipamento: v || null })}
                  placeholder="Todos os ativos"
                  emptyLabel="Todos os ativos"
                />
              </Field>
              <DateRangeFilter
                legend="Período do ciclo"
                fromLabel="Início a partir de"
                toLabel="Fim até"
                value={{ from: filterDataInicio, to: filterDataFim }}
                onChange={next => setFilters({ inicio: next.from || null, fim: next.to || null })}
              />
            </FilterBar>
          </div>

          <div className="min-h-0 flex-1 overflow-y-auto" aria-busy={loading || undefined}>
            {firstLoad ? (
              <SkeletonTable rows={8} columns={1} className="rounded-none border-0 p-3 shadow-none" />
            ) : error ? (
              <ErrorState compact title="Não foi possível carregar a base instalada." description={error} onRetry={() => void loadGrupos()} retrying={loading} />
            ) : grupos.length === 0 ? (
              <EmptyState
                compact
                icon={<HardDrive className="h-6 w-6" />}
                title={hasFilters ? 'Nenhum ativo encontrado para os filtros aplicados.' : 'Nenhum ativo na base instalada.'}
                description={hasFilters ? 'Ajuste ou limpe os filtros para ver outros equipamentos.' : 'Os equipamentos aparecem aqui quando recebem um ciclo.'}
                action={hasFilters && <Button variant="secondary" size="sm" onClick={clearFilters}>Limpar filtros</Button>}
              />
            ) : (
              <div className={cn(loading && 'opacity-60')}>
                <div className="flex flex-wrap items-center justify-between gap-2 border-b border-slate-200 bg-slate-50 px-4 py-1">
                  <p className="text-xs text-slate-600" aria-live="polite">
                    {total} ativo{total !== 1 ? 's' : ''} encontrado{total !== 1 ? 's' : ''}
                  </p>
                  {perm.canUpdate && (
                    <LoteToolbar grupos={grupos} selecting={selecting} onSelectingChange={setSelecting} selection={selection} onDone={() => void loadGrupos()} />
                  )}
                </div>
                <ul aria-label="Ativos">
                  {grupos.map(grupo => {
                    const cicloId = cicloDoLote(grupo);
                    return (
                      <AtivoListItem
                        key={grupo.ativo_id}
                        grupo={grupo}
                        meta={grupo.projeto_codigo_atual}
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

        {/* ── Detalhe do ativo ────────────────────────────────────────────── */}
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
              showProjeto
            />
          ) : (
            <div className="flex flex-1 items-center justify-center bg-slate-50 p-8">
              {!loading && !error && grupos.length === 0 ? (
                <EmptyState
                  icon={<HardDrive className="h-6 w-6" />}
                  title="Nenhum ativo para exibir"
                  description="Quando houver equipamentos na lista, selecione um para ver detalhes, ciclos e histórico."
                />
              ) : (
                <EmptyState
                  icon={<HardDrive className="h-6 w-6" />}
                  title="Selecione um ativo"
                  description="Escolha um equipamento na lista para ver detalhes, ciclos e histórico."
                />
              )}
            </div>
          )}
        </section>
      </div>

      <CicloFormDrawer
        open={formDrawer.open}
        ciclo={formDrawer.ciclo}
        prefilledAtivoId={formDrawer.ativoId}
        project={projetoFixo}
        projectContratos={projetoFixo ? contratosDoFiltro : undefined}
        loadingProjectContratos={projetoFixo ? loadingFilterContratos : undefined}
        ativos={ativos}
        canUpdate={perm.canUpdate}
        canDelete={perm.canDelete}
        onClose={closeForm}
        onSaved={() => { closeForm(); void loadGrupos(); }}
        onStatusChanged={() => void loadGrupos()}
      />

      <EncerrarCicloDialog
        ciclo={encerrarAlvo}
        onClose={() => setEncerrarAlvo(null)}
        onDone={() => { setEncerrarAlvo(null); void loadGrupos(); }}
      />

      <CancelarCicloDialog
        ciclo={cancelarAlvo}
        onClose={() => setCancelarAlvo(null)}
        onDone={() => { setCancelarAlvo(null); void loadGrupos(); }}
      />

      <MovimentacaoDialogs
        alvo={movimentacao}
        onClose={() => setMovimentacao(null)}
        onDone={() => { setMovimentacao(null); void loadGrupos(); }}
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
