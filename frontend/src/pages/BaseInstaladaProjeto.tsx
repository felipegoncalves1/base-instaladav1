import React, { useCallback, useEffect, useRef, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { Pagination } from '../components/ui/Pagination';
import {
  ArrowLeft, Plus, Search,
  X, Check, StopCircle, ChevronRight as ChevronRightIcon,
  Eye, HardDrive, Clock, Loader2, Pencil, Trash2,
  AlertCircle, FolderKanban, Building2, FileText, Users, RefreshCw, Database, BookOpen,
  Activity, FileX, Box, MapPin, UserCheck
} from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { Toast } from '../components/ui/Toast';
import type { ToastType } from '../components/ui/Toast';
import { AppModal } from '../components/AppModal';
import { AppDrawer } from '../components/AppDrawer';
import { ConfirmDialog as AppConfirmDialog } from '../components/ConfirmDialog';
import { SkeletonTable } from '../components/ui/SkeletonTable';
import { SkeletonKpiCard } from '../components/ui/SkeletonCard';
import { SkeletonTimelineEntry } from '../components/ui/SkeletonKpiGrid';
import { SearchableSelect } from '../components/SearchableSelect';
import { baseInstaladaService } from '../services/baseInstaladaService';
import type { Ciclo, AtivoComCiclos, CreateCicloPayload, UpdateCicloPayload, EncerrarCicloPayload, TimelinePayload } from '../services/baseInstaladaService';
import { ativosService } from '../services/ativosService';
import type { Ativo } from '../services/ativosService';
import { clientesService } from '../services/clientesService';
import type { Cliente } from '../services/clientesService';
import { contratosService } from '../services/contratosService';
import type { Contrato } from '../services/contratosService';
import api from '../services/api';
import { maskBRL, numberToBRL, parseBRL, formatBRLDisplay } from '../utils/masks';
import {
  cicloStatusLabel,
  cicloStatusBadgeClass,
  cicloStatusDotColor,
  situacaoBadgeClass as situacaoBadgeHelper,
  getLocalNextTransitions,
} from '../utils/cicloStatusHelpers';
import { CicloActionsBar } from '../components/StatusTransitionModal';

// ─── Permission hook ──────────────────────────────────────────────────────────

type ToastVariant = ToastType['type'];

function useModulePermission(moduleName: string) {
  const { permissions } = useAuth();
  const perm = (Array.isArray(permissions) ? permissions : []).find(p => p.module_name === moduleName);
  return {
    canRead:   perm?.can_read   ?? false,
    canCreate: perm?.can_create ?? false,
    canUpdate: perm?.can_update ?? false,
    canDelete: perm?.can_delete ?? false,
  };
}

// ─── Types ────────────────────────────────────────────────────────────────────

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

interface FormState {
  ativo_id: string; cliente_id: string; contrato_id: string;
  id_pricing: string; numero_serial_logico: string;
  status: string; monitoramento: string; motivo_monitoramento: string;
  nf_saida: string; nf_saida_serie: string; filial_saida_id: string;
  data_nf_saida: string; chave_acesso_nf_saida: string; observacao_fiscal: string;
  observacao: string; localizacao: string; localidade_id: string;
  valor_amortizacao: string; saldo_residual: string;
  parcela_total: string; parcela_atual: string;
  data_inicio: string; troca_tecnica: string; xml_nf: string; nf_devolucao: string;
  ciclo_substituto_id: string; status_operacional: string;
}

const emptyForm: FormState = {
  ativo_id: '', cliente_id: '', contrato_id: '', id_pricing: '',
  numero_serial_logico: '', status: 'PENDENTE', monitoramento: 'NAO',
  motivo_monitoramento: '', nf_saida: '', nf_saida_serie: '', filial_saida_id: '',
  data_nf_saida: '', chave_acesso_nf_saida: '', observacao_fiscal: '',
  observacao: '', localizacao: '', localidade_id: '',
  valor_amortizacao: '', saldo_residual: '', parcela_total: '', parcela_atual: '',
  data_inicio: '', troca_tecnica: 'NAO', xml_nf: '', nf_devolucao: '',
  ciclo_substituto_id: '', status_operacional: '',
};

interface EncerrarForm {
  statusFinal: string; motivoEncerramento: string; nf_devolucao: string; observacao: string;
}

const STATUSES = ['PENDENTE', 'EM_IMPLANTACAO', 'ATIVO', 'EM_PROCESSO_DEVOLUCAO', 'DEVOLVIDO', 'INATIVO', 'CANCELADO', 'ENCERRADO'];
const STATUS_ENCERRAMENTO = ['DEVOLVIDO', 'INATIVO', 'CANCELADO'];
const MOTIVOS_MON = ['UBS', 'REDE', 'NAO_COMUNICAVEL', 'OUTRO'];

interface TimelineState { loading: boolean; data: TimelinePayload | null; error: string | null; }

// ─── Helpers ──────────────────────────────────────────────────────────────────

function statusBadgeClass(s: string): string { return cicloStatusBadgeClass(s); }
function situacaoBadgeClass(s: string): string { return situacaoBadgeHelper(s); }

function fmtDate(iso: string | null | undefined) {
  if (!iso) return '—';
  return new Date(iso).toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit', year: 'numeric' });
}

function fmtDt(iso: string | null | undefined): string {
  if (!iso) return '';
  return new Date(iso).toLocaleString('pt-BR', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' });
}

function statusDotColor(status: string): string { return cicloStatusDotColor(status); }

const TIPO_DOT: Record<string, string> = {
  CRIACAO: 'bg-blue-500', ALTERACAO_STATUS: 'bg-amber-500', ENCERRAMENTO: 'bg-slate-500',
  CANCELAMENTO: 'bg-red-500', ALTERACAO_STATUS_OPERACIONAL: 'bg-purple-400',
  ALTERACAO_FINANCEIRA: 'bg-green-500', ALTERACAO_VINCULO: 'bg-indigo-400',
  ALTERACAO_MONITORAMENTO: 'bg-cyan-500', TROCA_TECNICA: 'bg-orange-400',
};

const TIPO_LABEL: Record<string, string> = {
  ALTERACAO_FINANCEIRA: 'Valores financeiros atualizados', ALTERACAO_STATUS_OPERACIONAL: 'Status operacional alterado',
  ALTERACAO_MONITORAMENTO: 'Monitoramento alterado', ALTERACAO_VINCULO: 'Vínculo atualizado',
  TROCA_TECNICA: 'Troca técnica registrada', ALTERACAO: 'Ciclo atualizado',
};

const TimelinePanel: React.FC<{ state: TimelineState; cicloCode: string }> = ({ state, cicloCode }) => {
  if (state.loading) return <SkeletonTimelineEntry />;
  if (state.error) return <p className="p-4 text-xs text-red-500">{state.error}</p>;
  if (!state.data) return null;

  const { timeline, resumo, limitacao } = state.data;

  if (limitacao || !timeline || timeline.length === 0) {
    return (
      <p className="p-4 text-xs text-slate-500 italic">
        {limitacao ?? 'Histórico detalhado ainda não disponível para este ciclo.'}
      </p>
    );
  }

  const periodos = resumo?.periodos_status ?? [];
  const durPorStatus = resumo?.duracao_por_status ?? [];
  const statusChanges = timeline.filter((e: any) => e.tipo === 'ALTERACAO_STATUS');
  const criacaoEvt = timeline.find((e: any) => e.tipo === 'CRIACAO');
  const encerramentoEvt = timeline.find((e: any) => e.tipo === 'ENCERRAMENTO' || e.tipo === 'CANCELAMENTO');

  const statusHistory = periodos.map((periodo: any, idx: number) => {
    const trigEvent = idx === 0 ? criacaoEvt : (statusChanges[idx - 1] ?? null);
    return { periodo, duracao: durPorStatus[idx] ?? null, usuario: (trigEvent as any)?.usuario ?? null };
  });

  const secondaryEvents = timeline.filter((e: any) =>
    e.tipo !== 'CRIACAO' && e.tipo !== 'ALTERACAO_STATUS' &&
    e.tipo !== 'ENCERRAMENTO' && e.tipo !== 'CANCELAMENTO'
  );

  return (
    <div className="px-4 py-3 space-y-4 bg-slate-50/40">
      <p className="text-[9px] font-bold text-slate-400 uppercase tracking-[0.18em]">
        Histórico · {cicloCode}
      </p>

      {statusHistory.length > 0 && (
        <div>
          <p className="text-[9px] font-bold text-slate-400 uppercase tracking-[0.18em] mb-2.5 px-1">
            Histórico de Status
          </p>
          <div className="relative pl-4">
            <div className="absolute left-[0.4375rem] top-2 bottom-2 w-px bg-slate-200" />
            <div className="space-y-2">
              {encerramentoEvt && (
                <div className="relative flex gap-2.5">
                  <div className="absolute -left-[0.875rem] mt-1.5 w-2.5 h-2.5 rounded-full border-2 border-white bg-slate-500 z-10" />
                  <div className="flex-1 bg-white rounded-lg border border-slate-100 px-3 py-2.5 shadow-sm">
                    <div className="flex items-center justify-between gap-2">
                      <span className="text-xs font-semibold text-slate-700">{(encerramentoEvt as any).titulo}</span>
                      <span className="text-[10px] text-slate-400">{fmtDt((encerramentoEvt as any).data_hora)}</span>
                    </div>
                    {(encerramentoEvt as any).metadados?.motivo && (
                      <p className="text-[11px] text-slate-500 mt-0.5">Motivo: {(encerramentoEvt as any).metadados.motivo}</p>
                    )}
                    {(encerramentoEvt as any).usuario && (encerramentoEvt as any).usuario !== 'Sistema' && (
                      <p className="text-[10px] text-slate-400 mt-0.5">por {(encerramentoEvt as any).usuario}</p>
                    )}
                  </div>
                </div>
              )}
              {[...statusHistory].reverse().map(({ periodo, duracao, usuario }: any, idx: number) => (
                <div key={idx} className="relative flex gap-2.5">
                  <div className={`absolute -left-[0.875rem] mt-1.5 w-2.5 h-2.5 rounded-full border-2 border-white z-10 ${statusDotColor(periodo.status)}`} />
                  <div className={`flex-1 bg-white rounded-lg border px-3 py-2.5 shadow-sm ${periodo.vigente ? 'border-primary/30 bg-primary/5' : 'border-slate-100'}`}>
                    <div className="flex items-center justify-between gap-2 mb-1.5">
                      <span className={`inline-flex px-2 py-0.5 text-[10px] font-bold rounded-full ${statusBadgeClass(periodo.status)}`}>
                        {periodo.status}
                      </span>
                      {periodo.vigente && <span className="text-[10px] font-bold text-primary">● Vigente</span>}
                    </div>
                    <div className="grid grid-cols-2 gap-x-3 text-[11px] text-slate-600">
                      <div>
                        <span className="text-[10px] font-semibold text-slate-400 uppercase tracking-wide">Início</span>
                        <p className="text-slate-700 font-medium">{periodo.inicio_formatado}</p>
                      </div>
                      <div>
                        <span className="text-[10px] font-semibold text-slate-400 uppercase tracking-wide">Fim</span>
                        <p className={periodo.vigente ? 'font-semibold text-primary' : 'text-slate-700 font-medium'}>
                          {periodo.fim_formatado}
                        </p>
                      </div>
                    </div>
                    <div className="flex items-center gap-3 mt-1.5 text-[10px] text-slate-400">
                      {duracao && <span>⏱ {duracao.duracao.texto}{periodo.vigente ? ' em andamento' : ''}</span>}
                      {usuario && usuario !== 'Sistema' && <span>por {usuario}</span>}
                    </div>
                  </div>
                </div>
              ))}
            </div>
          </div>
        </div>
      )}

      {secondaryEvents.length > 0 && (
        <div>
          <p className="text-[9px] font-bold text-slate-400 uppercase tracking-[0.18em] mb-2 px-1">
            Outras Alterações
          </p>
          <div className="space-y-1.5">
            {secondaryEvents.map((ev: any) => (
              <div key={ev.id} className="flex items-start gap-2 bg-white rounded-lg border border-slate-100 px-3 py-2 shadow-sm">
                <div className={`flex-shrink-0 w-2 h-2 rounded-full mt-1 ${TIPO_DOT[ev.tipo] ?? 'bg-gray-300'}`} />
                <div className="flex-1 min-w-0">
                  <div className="flex items-center justify-between gap-2">
                    <p className="text-xs font-semibold text-slate-700">{TIPO_LABEL[ev.tipo] ?? ev.titulo}</p>
                    <span className="text-[10px] text-slate-400 whitespace-nowrap flex-shrink-0">{fmtDt(ev.data_hora)}</span>
                  </div>
                  {ev.descricao && <p className="text-[11px] text-slate-500 mt-0.5">{ev.descricao}</p>}
                  {ev.usuario && ev.usuario !== 'Sistema' && (
                    <p className="text-[10px] text-slate-400 mt-0.5">por {ev.usuario}</p>
                  )}
                </div>
              </div>
            ))}
          </div>
        </div>
      )}
    </div>
  );
};

// ─── KPI Card ─────────────────────────────────────────────────────────────────

const KpiCard: React.FC<{ label: string; value: number | string; icon: React.ReactNode; colorCls?: string; onClick?: () => void }> = ({
  label, value, icon, colorCls = 'bg-primary/10 text-primary', onClick,
}) => (
  <div
    className={`bg-white rounded-xl border border-border p-3.5 flex items-start gap-3 ${onClick ? 'cursor-pointer hover:bg-slate-50 hover:border-primary/30 transition' : ''}`}
    onClick={onClick}
    role={onClick ? 'button' : undefined}
    tabIndex={onClick ? 0 : undefined}
    onKeyDown={onClick ? (e) => { if (e.key === 'Enter' || e.key === ' ') onClick(); } : undefined}
  >
    <div className={`w-8 h-8 rounded-lg flex items-center justify-center flex-shrink-0 ${colorCls}`}>{icon}</div>
    <div className="min-w-0">
      <p className="text-lg font-bold text-foreground leading-tight">{value}</p>
      <p className="text-[10px] text-muted-foreground font-medium mt-0.5 leading-snug">{label}</p>
    </div>
  </div>
);

// ─── Main Component ───────────────────────────────────────────────────────────

export const BaseInstaladaProjeto: React.FC = () => {
  const { projectId: projectIdStr } = useParams<{ projectId: string }>();
  const projectId = projectIdStr ? Number(projectIdStr) : null;
  const { activeBU } = useAuth();
  const perm = useModulePermission('base_instalada');
  const navigate = useNavigate();

  const buId = activeBU?.business_unit_id;

  // ── Overview ──────────────────────────────────────────────────────────────
  const [overview, setOverview] = useState<ProjectOverview | null>(null);
  const [overviewLoading, setOverviewLoading] = useState(false);
  const [overviewError, setOverviewError] = useState<string | null>(null);

  // ── List ──────────────────────────────────────────────────────────────────
  const [grupos, setGrupos] = useState<AtivoComCiclos[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const pageSize = 15;
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  // Master-detail state
  const [selectedAtivoId, setSelectedAtivoId] = useState<number | null>(null);
  const [detailTab, setDetailTab] = useState<'overview' | 'ciclos' | 'historico' | 'documentos' | 'financeiro'>('overview');
  const [timelines, setTimelines] = useState<Map<number, TimelineState>>(new Map());
  const [loadingDanfeDirect, setLoadingDanfeDirect] = useState<number | null>(null);

  // ── Filters ───────────────────────────────────────────────────────────────
  const [searchInput, setSearchInput] = useState('');
  const [search, setSearch] = useState('');
  const searchInputRef = useRef<HTMLInputElement>(null);
  const [filterStatus, setFilterStatus] = useState('');
  const [filterSituacao, setFilterSituacao] = useState('');
  const [filterClienteId, setFilterClienteId] = useState('');
  const [filterContratoId, setFilterContratoId] = useState('');
  const [filterLocalidadeId] = useState('');
  const [filterAtivoId] = useState('');
  const [filterDataInicio] = useState('');
  const [filterDataFim] = useState('');

  // ── Form data ─────────────────────────────────────────────────────────────
  const [ativos, setAtivos] = useState<Ativo[]>([]);
  const [clientes, setClientes] = useState<Cliente[]>([]);
  const [contratos, setContratos] = useState<Contrato[]>([]);
  const [loadingClientes, setLoadingClientes] = useState(false);
  const [loadingContratos, setLoadingContratos] = useState(false);

  // ── Modals ────────────────────────────────────────────────────────────────
  const [modalOpen, setModalOpen] = useState(false);
  const [editingId, setEditingId] = useState<number | null>(null);
  const [form, setForm] = useState<FormState>(emptyForm);
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const [loadingDanfe, setLoadingDanfe] = useState(false);
  const [parsingXml, setParsingXml] = useState(false);

  const [encerrarId, setEncerrarId] = useState<number | null>(null);
  const [encerrarForm, setEncerrarForm] = useState<EncerrarForm>({ statusFinal: 'DEVOLVIDO', motivoEncerramento: '', nf_devolucao: '', observacao: '' });
  const [encerrarError, setEncerrarError] = useState<string | null>(null);
  const [encerrarSaving, setEncerrarSaving] = useState(false);

  const [confirmId, setConfirmId] = useState<number | null>(null);
  const [confirmName, setConfirmName] = useState('');

  const [detailId, setDetailId] = useState<number | null>(null);
  const [detailItem, setDetailItem] = useState<Ciclo | null>(null);
  const [detailLoading, setDetailLoading] = useState(false);

  // ── Localidades do form ───────────────────────────────────────────────────
  const [formLocalidades, setFormLocalidades] = useState<any[]>([]);
  const [filiaisLookup, setFiliaisLookup] = useState<any[]>([]);

  // ── Ciclo substituído — inline async search ───────────────────────────────
  const [cicloSubstSearch, setCicloSubstSearch] = useState('');
  const [cicloSubstResults, setCicloSubstResults] = useState<any[]>([]);
  const [cicloSubstLoading, setCicloSubstLoading] = useState(false);
  const [selectedCicloSubst, setSelectedCicloSubst] = useState<any>(null);
  const cicloSubstTimerRef = useRef<ReturnType<typeof setTimeout> | null>(null);

  // ── Toasts ────────────────────────────────────────────────────────────────
  const [toasts, setToasts] = useState<ToastType[]>([]);
  const addToast = useCallback((type: ToastVariant, message: string) => {
    const id = `${Date.now()}-${Math.random()}`;
    setToasts(prev => [...prev, { id, type, message }]);
  }, []);
  const removeToast = useCallback((id: string) => setToasts(prev => prev.filter(t => t.id !== id)), []);

  // ── Load overview ─────────────────────────────────────────────────────────

  const loadOverview = useCallback(async () => {
    if (!projectId || !buId) return;
    setOverviewLoading(true);
    setOverviewError(null);
    try {
      const res = await api.get(`/v1/base-instalada/projetos/${projectId}/overview`);
      setOverview(res.data?.data ?? null);
    } catch (err: any) {
      const status = err.response?.status;
      if (status === 403) setOverviewError('Você não possui acesso a este projeto.');
      else if (status === 404) setOverviewError('Projeto não encontrado ou não pertence à BU ativa.');
      else setOverviewError(err.response?.data?.error || 'Erro ao carregar dados do projeto.');
    } finally {
      setOverviewLoading(false);
    }
  }, [projectId, buId]);

  // ── Load list ─────────────────────────────────────────────────────────────

  const loadGrupos = useCallback(async () => {
    if (!buId || !projectId) return;
    setLoading(true);
    setError(null);
    try {
      const res = await baseInstaladaService.listPorAtivo({
        page, pageSize, search: search || undefined,
        status: filterStatus || undefined,
        situacao: filterSituacao || undefined,
        cliente_id: filterClienteId ? Number(filterClienteId) : undefined,
        projeto_id: projectId,  // always locked to this project
        contrato_id:   filterContratoId   ? Number(filterContratoId)   : undefined,
        localidade_id: filterLocalidadeId ? Number(filterLocalidadeId) : undefined,
        ativo_id: filterAtivoId ? Number(filterAtivoId) : undefined,
        data_inicio: filterDataInicio || undefined,
        data_fim: filterDataFim || undefined,
      });
      const result = (res.data as any)?.data;
      setGrupos(result?.data ?? []);
      setTotal(result?.total ?? 0);
    } catch {
      setError('Erro ao carregar base instalada do projeto.');
    } finally {
      setLoading(false);
    }
  }, [buId, projectId, page, search, filterStatus, filterSituacao, filterClienteId, filterContratoId, filterLocalidadeId, filterAtivoId, filterDataInicio, filterDataFim]);

  // ── Load form data (ativos, clientes filtrados ao projeto, contratos) ──────

  const loadAtivos = useCallback(async () => {
    if (!buId) return;
    try {
      const res = await ativosService.list({ pageSize: 200 });
      setAtivos((res.data as any)?.data?.data ?? []);
    } catch {}
  }, [buId]);

  const loadClientes = useCallback(async () => {
    if (!buId || !projectId) return;
    setLoadingClientes(true);
    try {
      // Filter clients by project using existing ClientesService param
      const res = await clientesService.list({ projeto_id: projectId, pageSize: 200 });
      setClientes((res.data as any)?.data?.data ?? []);
    } catch {} finally { setLoadingClientes(false); }
  }, [buId, projectId]);

  const loadContratos = useCallback(async () => {
    if (!buId || !projectId) return;
    setLoadingContratos(true);
    try {
      const res = await contratosService.list({ projeto_id: projectId, pageSize: 200 });
      setContratos((res.data as any)?.data?.data ?? []);
    } catch {} finally { setLoadingContratos(false); }
  }, [buId, projectId]);

  // ── Effects ───────────────────────────────────────────────────────────────

  useEffect(() => { loadOverview(); }, [loadOverview]);
  useEffect(() => { loadGrupos(); }, [loadGrupos]);
  useEffect(() => { loadAtivos(); loadClientes(); loadContratos(); }, [loadAtivos, loadClientes, loadContratos]);
  useEffect(() => { setPage(1); }, [buId, search, filterStatus, filterSituacao, filterClienteId, filterContratoId, filterLocalidadeId, filterAtivoId, filterDataInicio, filterDataFim]);

// ── Timeline toggle ───────────────────────────────────────────────────────

  const toggleTimeline = useCallback(async (cicloId: number) => {
    const current = timelines.get(cicloId);
    if (current && !current.loading) {
      setTimelines(prev => { const m = new Map(prev); m.delete(cicloId); return m; });
      return;
    }
    setTimelines(prev => new Map(prev).set(cicloId, { loading: true, data: null, error: null }));
    try {
      const res = await baseInstaladaService.getTimeline(cicloId);
      const data = res.data?.data ?? null;
      setTimelines(prev => new Map(prev).set(cicloId, { loading: false, data, error: null }));
    } catch {
      setTimelines(prev => new Map(prev).set(cicloId, { loading: false, data: null, error: 'Erro ao carregar timeline.' }));
    }
  }, [timelines]);

  const loadAllTimelines = useCallback(async (ciclos: Ciclo[]) => {
    const toLoad = ciclos.filter(c => !timelines.has(c.id));
    if (toLoad.length === 0) return;
    setTimelines(prev => {
      const m = new Map(prev);
      toLoad.forEach(c => m.set(c.id, { loading: true, data: null, error: null }));
      return m;
    });
    await Promise.all(toLoad.map(async (ciclo) => {
      try {
        const res = await baseInstaladaService.getTimeline(ciclo.id);
        const data = res.data?.data ?? null;
        setTimelines(prev => new Map(prev).set(ciclo.id, { loading: false, data, error: null }));
      } catch {
        setTimelines(prev => new Map(prev).set(ciclo.id, { loading: false, data: null, error: 'Erro ao carregar timeline.' }));
      }
    }));
  }, [timelines]);

  const viewDanfeDirect = async (cicloId: number) => {
    setLoadingDanfeDirect(cicloId);
    try {
      const res = await baseInstaladaService.getDanfe(cicloId);
      const blob = new Blob([res.data], { type: 'application/pdf' });
      window.open(URL.createObjectURL(blob), '_blank');
    } catch (err: any) {
      addToast('error', err?.response?.data?.message || 'Erro ao gerar DANFE.');
    } finally {
      setLoadingDanfeDirect(null);
    }
  };

  useEffect(() => {
    if (!modalOpen || !buId) return;
    let cancelled = false;
    api.get('/v1/lookups/filiais', { params: { pageSize: 200 } })
      .then(res => {
        if (!cancelled) {
          const opts = (res.data?.data ?? []).map((f: any) => ({ value: String(f.id), label: f.label }));
          setFiliaisLookup(opts);
        }
      })
      .catch(() => { if (!cancelled) setFiliaisLookup([]); });
    return () => { cancelled = true; };
  }, [modalOpen, buId]);

  // ── CRUD handlers ─────────────────────────────────────────────────────────

  const openCreate = useCallback(() => {
    setEditingId(null);
    setForm({ ...emptyForm });
    setFormError(null);
    setCicloSubstSearch('');
    setCicloSubstResults([]);
    setSelectedCicloSubst(null);
    setModalOpen(true);
  }, []);

  const openEdit = useCallback((item: Ciclo) => {
    setEditingId(item.id);
    setFormError(null);
    setForm({
      ativo_id: String(item.ativo_id ?? ''),
      cliente_id: String(item.cliente_id ?? ''),
      contrato_id: String(item.contrato_id ?? ''),
      id_pricing: item.id_pricing ?? '',
      numero_serial_logico: item.numero_serial_logico ?? '',
      status: item.status ?? 'PENDENTE',
      monitoramento: item.monitoramento ?? 'NAO',
      motivo_monitoramento: item.motivo_monitoramento ?? '',
      nf_saida: item.nf_saida ?? '',
      nf_saida_serie: item.nf_saida_serie ?? '',
      filial_saida_id: item.filial_saida_id ? String(item.filial_saida_id) : '',
      data_nf_saida: item.data_nf_saida ?? '',
      chave_acesso_nf_saida: item.chave_acesso_nf_saida ?? '',
      observacao_fiscal: item.observacao_fiscal ?? '',
      observacao: item.observacao ?? '',
      localizacao: item.localizacao ?? '',
      localidade_id: item.localidade_id ? String(item.localidade_id) : '',
      valor_amortizacao: numberToBRL(item.valor_amortizacao),
      saldo_residual: numberToBRL(item.saldo_residual),
      parcela_total: item.parcela_total != null ? String(item.parcela_total) : '',
      parcela_atual: item.parcela_atual != null ? String(item.parcela_atual) : '',
      data_inicio: item.data_inicio ?? '',
      troca_tecnica: item.troca_tecnica ?? 'NAO',
      xml_nf: item.xml_nf ?? '',
      nf_devolucao: item.nf_devolucao ?? '',
      ciclo_substituto_id: item.ciclo_substituto_id ? String(item.ciclo_substituto_id) : '',
      status_operacional: item.status_operacional ?? '',
    });
    // Init ciclo subst search display
    setCicloSubstResults([]);
    setSelectedCicloSubst(null);
    if (item.ciclo_substituto_id) {
      setCicloSubstSearch(`ID: ${item.ciclo_substituto_id}`);
    } else {
      setCicloSubstSearch('');
    }
    setModalOpen(true);
  }, []);

  const handleSave = useCallback(async () => {
    if (!form.ativo_id) { setFormError('Ativo é obrigatório.'); return; }
    if (!form.data_inicio) { setFormError('Data de início é obrigatória.'); return; }
    setSaving(true);
    setFormError(null);
    try {
      if (editingId) {
        const payload: UpdateCicloPayload = {
          cliente_id: form.cliente_id ? Number(form.cliente_id) : undefined,
          projeto_id: projectId ?? undefined,
          contrato_id: form.contrato_id ? Number(form.contrato_id) : undefined,
          status: form.status || undefined,
          status_operacional: form.status_operacional || undefined,
          monitoramento: form.monitoramento || undefined,
          motivo_monitoramento: form.motivo_monitoramento || undefined,
          nf_saida: form.nf_saida || undefined,
          nf_saida_serie: form.nf_saida_serie || null,
          filial_saida_id: form.filial_saida_id ? Number(form.filial_saida_id) : null,
          data_nf_saida: form.data_nf_saida || null,
          chave_acesso_nf_saida: form.chave_acesso_nf_saida || null,
          observacao_fiscal: form.observacao_fiscal || null,
          xml_nf: form.xml_nf || undefined,
          observacao: form.observacao || undefined,
          localizacao: form.localizacao || undefined,
          localidade_id: form.localidade_id ? Number(form.localidade_id) : null,
          valor_amortizacao: parseBRL(form.valor_amortizacao) ?? undefined,
          parcela_total: form.parcela_total ? Number(form.parcela_total) : undefined,
          parcela_atual: form.parcela_atual ? Number(form.parcela_atual) : undefined,
          saldo_residual: parseBRL(form.saldo_residual) ?? undefined,
          troca_tecnica: form.troca_tecnica || undefined,
          nf_devolucao: form.nf_devolucao || undefined,
          ciclo_substituto_id: form.troca_tecnica === 'SIM' && form.ciclo_substituto_id ? Number(form.ciclo_substituto_id) : undefined,
        };
        await baseInstaladaService.update(editingId, payload);
        addToast('success', 'Ciclo atualizado com sucesso.');
      } else {
        const payload: CreateCicloPayload = {
          ativo_id: Number(form.ativo_id),
          cliente_id: form.cliente_id ? Number(form.cliente_id) : undefined,
          projeto_id: projectId ?? undefined,  // locked to this project
          contrato_id: form.contrato_id ? Number(form.contrato_id) : undefined,
          id_pricing: form.id_pricing || undefined,
          numero_serial_logico: form.numero_serial_logico || undefined,
          status: form.status || undefined,
          monitoramento: form.monitoramento || undefined,
          motivo_monitoramento: form.motivo_monitoramento || undefined,
          nf_saida: form.nf_saida || undefined,
          nf_saida_serie: form.nf_saida_serie || undefined,
          filial_saida_id: form.filial_saida_id ? Number(form.filial_saida_id) : undefined,
          data_nf_saida: form.data_nf_saida || undefined,
          chave_acesso_nf_saida: form.chave_acesso_nf_saida || undefined,
          observacao_fiscal: form.observacao_fiscal || undefined,
          xml_nf: form.xml_nf || undefined,
          observacao: form.observacao || undefined,
          localizacao: form.localizacao || undefined,
          localidade_id: form.localidade_id ? Number(form.localidade_id) : undefined,
          valor_amortizacao: parseBRL(form.valor_amortizacao) ?? undefined,
          parcela_total: form.parcela_total ? Number(form.parcela_total) : undefined,
          parcela_atual: form.parcela_atual ? Number(form.parcela_atual) : undefined,
          saldo_residual: parseBRL(form.saldo_residual) ?? undefined,
          data_inicio: form.data_inicio,
          troca_tecnica: form.troca_tecnica,
          nf_devolucao: form.nf_devolucao || undefined,
          ciclo_substituto_id: form.troca_tecnica === 'SIM' && form.ciclo_substituto_id ? Number(form.ciclo_substituto_id) : undefined,
        };
        await baseInstaladaService.create(payload);
        addToast('success', 'Ciclo criado com sucesso.');
      }
      setModalOpen(false);
      await Promise.all([loadGrupos(), loadOverview()]);
    } catch (err: any) {
      setFormError(err.response?.data?.error || 'Erro ao salvar ciclo.');
    } finally { setSaving(false); }
  }, [form, editingId, projectId, loadGrupos, loadOverview, addToast]);

  // ── DANFE / XML NF-e ─────────────────────────────────────────────────────

  const handleXmlChange = async (xml: string) => {
    setForm(f => ({ ...f, xml_nf: xml }));
    if (!xml.trim()) return;
    setParsingXml(true);
    try {
      const res = await baseInstaladaService.parseNfe(xml);
      const d = res.data?.data;
      if (d) {
        setForm(f => ({
          ...f,
          nf_saida: f.nf_saida || d.numero || f.nf_saida,
          nf_saida_serie: f.nf_saida_serie || d.serie || f.nf_saida_serie,
          data_nf_saida: f.data_nf_saida || d.data_emissao || f.data_nf_saida,
          chave_acesso_nf_saida: f.chave_acesso_nf_saida || d.chave_acesso || f.chave_acesso_nf_saida,
        }));
      }
    } catch {
      // parse failure is non-fatal
    } finally {
      setParsingXml(false);
    }
  };

  const handleViewDanfe = async () => {
    if (!editingId) return;
    setLoadingDanfe(true);
    try {
      const res = await baseInstaladaService.getDanfe(editingId);
      const blob = new Blob([res.data], { type: 'application/pdf' });
      const url = URL.createObjectURL(blob);
      window.open(url, '_blank');
    } catch (err: any) {
      addToast('error', err?.response?.data?.message || 'Erro ao gerar DANFE.');
    } finally {
      setLoadingDanfe(false);
    }
  };

  const handleEncerrar = useCallback(async () => {
    if (!encerrarId) return;
    if (!encerrarForm.motivoEncerramento.trim()) { setEncerrarError('Motivo é obrigatório.'); return; }
    setEncerrarSaving(true); setEncerrarError(null);
    try {
      const payload: EncerrarCicloPayload = {
        statusFinal: encerrarForm.statusFinal,
        motivoEncerramento: encerrarForm.motivoEncerramento,
        nf_devolucao: encerrarForm.nf_devolucao || undefined,
        observacao: encerrarForm.observacao || undefined,
      };
      await baseInstaladaService.encerrar(encerrarId, payload);
      addToast('success', 'Ciclo encerrado com sucesso.');
      setEncerrarId(null);
      await Promise.all([loadGrupos(), loadOverview()]);
    } catch (err: any) {
      setEncerrarError(err.response?.data?.error || 'Erro ao encerrar ciclo.');
    } finally { setEncerrarSaving(false); }
  }, [encerrarId, encerrarForm, loadGrupos, loadOverview, addToast]);

  const confirmDelete = useCallback(async () => {
    if (!confirmId) return;
    try {
      await baseInstaladaService.delete(confirmId);
      addToast('success', 'Ciclo cancelado com sucesso.');
      setConfirmId(null); setConfirmName('');
      await Promise.all([loadGrupos(), loadOverview()]);
    } catch (err: any) {
      addToast('error', err.response?.data?.error || 'Erro ao cancelar ciclo.');
    }
  }, [confirmId, loadGrupos, loadOverview, addToast]);

  const openDetail = useCallback(async (id: number) => {
    setDetailId(id); setDetailLoading(true); setDetailItem(null);
    try {
      const res = await baseInstaladaService.getById(id);
      setDetailItem(res.data?.data ?? null);
    } catch { setDetailItem(null); } finally { setDetailLoading(false); }
  }, []);

  // ── Load form localidades when cliente changes ─────────────────────────────
  useEffect(() => {
    if (!buId || !form.cliente_id) { setFormLocalidades([]); return; }
    api.get('/v1/lookups/localidades', { params: { cliente_id: Number(form.cliente_id) } })
      .then(res => setFormLocalidades(res.data?.data ?? []))
      .catch(() => setFormLocalidades([]));
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [buId, form.cliente_id]);

  // ── Ciclo substituído search ───────────────────────────────────────────────
  const searchCiclosSubst = useCallback(async (q: string) => {
    if (!buId || q.length < 2) { setCicloSubstResults([]); return; }
    setCicloSubstLoading(true);
    try {
      const res = await api.get('/v1/lookups/ciclos-substituiveis', {
        params: { search: q, projeto_id: projectId ?? undefined, pageSize: 15 },
      });
      setCicloSubstResults(res.data?.data ?? []);
    } catch { setCicloSubstResults([]); }
    finally { setCicloSubstLoading(false); }
  }, [buId, projectId]);

  const debouncedCicloSubstSearch = useCallback((q: string) => {
    if (cicloSubstTimerRef.current) clearTimeout(cicloSubstTimerRef.current);
    cicloSubstTimerRef.current = setTimeout(() => searchCiclosSubst(q), 300);
  }, [searchCiclosSubst]);

  const selectCicloSubst = useCallback((item: any) => {
    setSelectedCicloSubst(item);
    setForm(f => ({ ...f, ciclo_substituto_id: String(item.id) }));
    setCicloSubstSearch(item.label);
    setCicloSubstResults([]);
  }, []);

  const clearCicloSubst = useCallback(() => {
    setSelectedCicloSubst(null);
    setForm(f => ({ ...f, ciclo_substituto_id: '' }));
    setCicloSubstSearch('');
    setCicloSubstResults([]);
  }, []);

  // ── Render guards ─────────────────────────────────────────────────────────

  if (!buId) {
    return (
      <div className="flex flex-col items-center justify-center py-24 bg-white rounded-xl border border-border">
        <div className="w-14 h-14 rounded-2xl bg-slate-50 border border-slate-100 flex items-center justify-center mb-4">
          <Building2 className="w-6 h-6 text-slate-300" />
        </div>
        <p className="text-sm font-semibold text-foreground">Nenhuma Business Unit ativa</p>
        <p className="text-xs text-muted-foreground mt-1.5">Selecione uma BU no cabeçalho para continuar.</p>
      </div>
    );
  }

  if (overviewError) {
    return (
      <div className="space-y-4">
        <button onClick={() => navigate('/projetos')} className="inline-flex items-center gap-1.5 text-xs font-semibold text-muted-foreground hover:text-foreground transition-colors">
          <ArrowLeft className="w-3.5 h-3.5" /> Voltar para Projetos
        </button>
        <div className="flex flex-col items-center justify-center py-20 bg-white rounded-xl border border-border">
          <AlertCircle className="w-10 h-10 text-danger mb-3" />
          <p className="text-sm font-semibold text-foreground">{overviewError}</p>
          <button onClick={loadOverview} className="text-xs font-bold text-primary hover:underline mt-3 flex items-center gap-1">
            <RefreshCw className="w-3.5 h-3.5" /> Tentar novamente
          </button>
        </div>
      </div>
    );
  }

  const totalPages = Math.max(1, Math.ceil(total / pageSize));
  const selectedGrupo = grupos.find(g => g.ativo_id === selectedAtivoId) ?? null;
  const currentCiclo = selectedGrupo?.ciclos.find(c => c.situacao === 'ATIVO') ?? selectedGrupo?.ciclos[0] ?? null;

  // ── RENDER ────────────────────────────────────────────────────────────────

  return (
    <div className="space-y-5">
      {/* Toasts */}
      <div className="fixed top-4 right-4 z-50 space-y-2 min-w-[300px]">
        {toasts.map(t => <Toast key={t.id} toast={t} onClose={removeToast} />)}
      </div>

      {/* Confirm delete */}
      <AppConfirmDialog
        open={confirmId !== null}
        title="Cancelar ciclo"
        message={`Deseja cancelar o ciclo "${confirmName}"? Esta ação não pode ser desfeita.`}
        onConfirm={confirmDelete}
        onCancel={() => { setConfirmId(null); setConfirmName(''); }}
      />

      {/* ── Navigation ──────────────────────────────────────────────────── */}
      <div className="flex items-center gap-3">
        <button onClick={() => navigate('/base-instalada')} className="inline-flex items-center gap-1.5 text-xs font-semibold text-muted-foreground hover:text-foreground transition-colors">
          <ArrowLeft className="w-3.5 h-3.5" /> Voltar para Projetos
        </button>
        <span className="text-muted-foreground/40 text-xs">·</span>
        <button onClick={() => navigate('/base-instalada/geral')} className="text-xs font-semibold text-muted-foreground hover:text-foreground transition-colors">
          Base Instalada Geral
        </button>
      </div>

      {/* ── Project header ───────────────────────────────────────────────── */}
      {overviewLoading ? (
        <div className="bg-white rounded-xl border border-border p-5 space-y-4">
          <div className="flex items-start justify-between">
            <div className="space-y-2 flex-1">
              <div className="h-4 w-32 bg-slate-200 animate-pulse rounded" />
              <div className="h-6 w-64 bg-slate-200 animate-pulse rounded" />
              <div className="h-3 w-48 bg-slate-200 animate-pulse rounded" />
            </div>
          </div>
          <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-5 gap-3">
            {[1,2,3,4,5].map(i => <SkeletonKpiCard key={i} />)}
          </div>
        </div>
      ) : overview ? (
        <div className="bg-white rounded-xl border border-border overflow-hidden shadow-sm">
          {/* Project title bar */}
          <div className="bg-gradient-to-r from-primary/5 to-emerald-50 px-6 py-4 border-b border-border">
            <div className="flex items-start justify-between gap-4">
              <div>
                <div className="flex items-center gap-2 mb-1">
                  <FolderKanban className="w-4 h-4 text-primary flex-shrink-0" />
                  <span className="text-[10px] font-bold text-muted-foreground uppercase tracking-wider">{overview.project.codigo_projeto}</span>
                  <span className={`text-[10px] font-bold px-1.5 py-0.5 rounded border ${statusBadgeClass(overview.project.status)}`}>
                    {overview.project.status}
                  </span>
                  {overview.project.segmento && (
                    <span className="text-[10px] font-semibold text-slate-500 bg-slate-100 px-1.5 py-0.5 rounded">
                      {overview.project.segmento}
                    </span>
                  )}
                </div>
                <h1 className="text-xl font-bold text-foreground">{overview.project.nome_projeto}</h1>
                <p className="text-xs text-muted-foreground mt-0.5">Base instalada do projeto</p>
                {(overview.project.data_inicio || overview.project.data_fim) && (
                  <p className="text-xs text-muted-foreground mt-1">
                    {fmtDate(overview.project.data_inicio)} → {fmtDate(overview.project.data_fim)}
                  </p>
                )}
              </div>
              <div className="flex items-center gap-2 flex-shrink-0">
                <button onClick={() => { loadGrupos(); loadOverview(); }} title="Atualizar"
                  className="p-1.5 rounded-md text-muted-foreground hover:text-foreground hover:bg-white/60 transition-colors">
                  <RefreshCw className="w-4 h-4" />
                </button>
                {perm.canCreate && (
                  <button type="button" onClick={openCreate}
                    className="flex items-center gap-2 px-3 py-2 text-sm font-semibold text-white bg-primary rounded-lg hover:bg-primary/90 shadow-sm transition">
                    <Plus className="w-4 h-4" /> Novo Ciclo
                  </button>
                )}
              </div>
            </div>
          </div>

          {/* KPI cards */}
          <div className="p-4">
            <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-4 xl:grid-cols-8 gap-3">
              <KpiCard label="Total de Ativos" value={overview.summary.totalAtivos} icon={<HardDrive className="w-4 h-4" />} />
              <KpiCard label="Ciclos Ativos" value={overview.summary.ciclosAtivos} icon={<Database className="w-4 h-4" />} colorCls="bg-green-100 text-green-700"
                onClick={() => { setFilterSituacao('ATIVO'); setFilterStatus(''); setPage(1); }} />
              <KpiCard label="Pendentes" value={overview.summary.pendentes} icon={<Clock className="w-4 h-4" />} colorCls="bg-yellow-100 text-yellow-700"
                onClick={() => { setFilterStatus('PENDENTE'); setFilterSituacao(''); setPage(1); }} />
              <KpiCard label="Em Implantação" value={overview.summary.emImplantacao} icon={<Loader2 className="w-4 h-4" />} colorCls="bg-blue-100 text-blue-700"
                onClick={() => { setFilterStatus('EM_IMPLANTACAO'); setFilterSituacao(''); setPage(1); }} />
              <KpiCard label="Em Devolução" value={overview.summary.emDevolucao} icon={<ArrowLeft className="w-4 h-4" />} colorCls="bg-orange-100 text-orange-700"
                onClick={() => { setFilterStatus('EM_PROCESSO_DEVOLUCAO'); setFilterSituacao(''); setPage(1); }} />
              <KpiCard label="Devolvidos" value={overview.summary.devolvidos} icon={<Check className="w-4 h-4" />} colorCls="bg-slate-100 text-slate-600"
                onClick={() => { setFilterStatus('DEVOLVIDO'); setFilterSituacao(''); setPage(1); }} />
              <KpiCard label="Clientes" value={overview.summary.clientes} icon={<Users className="w-4 h-4" />} colorCls="bg-purple-100 text-purple-700" />
              <KpiCard label="Contratos" value={overview.summary.contratos} icon={<FileText className="w-4 h-4" />} colorCls="bg-teal-100 text-teal-700" />
            </div>
          </div>
        </div>
      ) : null}

      {/* ── Master-detail layout ─────────────────────────────────────────── */}
      <div className="rounded-xl border border-border bg-white overflow-hidden shadow-sm flex" style={{ height: 'calc(100vh - 17.5rem)', minHeight: '30rem' }}>

        {/* LEFT PANEL — ativo list */}
        <div className="w-64 flex-shrink-0 border-r border-border flex flex-col bg-white">

          {/* Search + filters */}
          <div className="px-3 py-2.5 border-b border-border space-y-2 flex-shrink-0">
            <div className="relative">
              <Search className="absolute left-2.5 top-1/2 -translate-y-1/2 w-3.5 h-3.5 text-slate-400" />
              <input
                ref={searchInputRef}
                type="text"
                placeholder="Buscar ativo, serial, cliente..."
                value={searchInput}
                onChange={e => setSearchInput(e.target.value)}
                onKeyDown={e => { if (e.key === 'Enter') { setSearch(searchInput); setPage(1); } }}
                className="w-full pl-8 pr-3 py-1.5 text-xs border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-1 focus:ring-primary/30 focus:border-primary/60 placeholder:text-slate-400"
              />
            </div>
            <div className="flex gap-1.5">
              <select value={filterStatus} onChange={e => { setFilterStatus(e.target.value); setPage(1); }}
                className="flex-1 px-2 py-1.5 text-xs border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-1 focus:ring-primary/30 text-slate-700 min-w-0">
                <option value="">Todos status</option>
                {STATUSES.map(s => <option key={s} value={s}>{cicloStatusLabel(s)}</option>)}
              </select>
              <select value={filterSituacao} onChange={e => { setFilterSituacao(e.target.value); setPage(1); }}
                className="flex-1 px-2 py-1.5 text-xs border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-1 focus:ring-primary/30 text-slate-700 min-w-0">
                <option value="">Situação</option>
                <option value="ATIVO">Ativo</option>
                <option value="ENCERRADO">Encerrado</option>
              </select>
            </div>
            {(search || filterStatus || filterSituacao || filterClienteId || filterContratoId) && (
              <button type="button" onClick={() => {
                setSearchInput(''); setSearch(''); setFilterStatus(''); setFilterSituacao('');
                setFilterClienteId(''); setFilterContratoId(''); setPage(1);
              }} className="w-full flex items-center justify-center gap-1 px-2 py-1 text-[10px] font-semibold text-slate-500 border border-slate-200 rounded-lg hover:bg-slate-50 transition">
                <X className="w-3 h-3" /> Limpar filtros
              </button>
            )}
          </div>

          {/* Ativo list */}
          <div className="flex-1 overflow-y-auto min-h-0">
            {loading ? (
              <div className="p-3 space-y-2">
                {[...Array(6)].map((_, i) => (
                  <div key={i} className="h-16 rounded-lg skeleton-wave" />
                ))}
              </div>
            ) : error ? (
              <p className="p-4 text-center text-xs text-red-500">{error}</p>
            ) : grupos.length === 0 ? (
              <div className="empty-state py-10">
                <div className="empty-state-icon">
                  <HardDrive className="w-5 h-5 text-slate-300" />
                </div>
                <p className="text-xs font-semibold text-slate-500">
                  {search || filterStatus || filterClienteId ? 'Nenhum resultado' : 'Sem equipamentos'}
                </p>
                <p className="text-[10px] text-muted-foreground mt-1">
                  {search || filterStatus || filterClienteId ? 'Ajuste os filtros.' : 'Crie o primeiro ciclo.'}
                </p>
                {!search && !filterStatus && perm.canCreate && (
                  <button type="button" onClick={openCreate}
                    className="mt-3 flex items-center gap-1 px-3 py-1.5 text-xs font-semibold text-white bg-primary rounded-lg hover:bg-primary/90 transition">
                    <Plus className="w-3.5 h-3.5" /> Novo Ciclo
                  </button>
                )}
              </div>
            ) : (
              <div>
                <p className="px-3 py-1.5 text-[10px] text-muted-foreground border-b border-border bg-slate-50/80">
                  {total} ativo{total !== 1 ? 's' : ''} · p. {page}/{totalPages}
                </p>
                {grupos.map(grupo => {
                  const isSelected = selectedAtivoId === grupo.ativo_id;
                  return (
                    <button
                      key={grupo.ativo_id}
                      type="button"
                      onClick={() => { setSelectedAtivoId(grupo.ativo_id); setDetailTab('overview'); }}
                      className={`w-full text-left px-3 py-3 border-b border-border transition-all ${
                        isSelected
                          ? 'bg-primary/5 border-l-[3px] border-l-primary pl-[9px]'
                          : 'hover:bg-slate-50/80 border-l-[3px] border-l-transparent pl-[9px]'
                      }`}
                    >
                      <div className="flex items-start gap-2">
                        <div className={`mt-0.5 p-1.5 rounded-lg flex-shrink-0 ${isSelected ? 'bg-primary/10' : 'bg-slate-100'}`}>
                          <HardDrive className={`w-3.5 h-3.5 ${isSelected ? 'text-primary' : 'text-slate-400'}`} />
                        </div>
                        <div className="flex-1 min-w-0">
                          <p className="text-xs font-semibold text-foreground truncate">{grupo.descricao}</p>
                          {grupo.modelo && <p className="text-[10px] text-slate-400 leading-none mt-0.5 truncate">{grupo.modelo}</p>}
                          <p className="text-[10px] text-slate-400 mt-0.5 truncate">
                            {[grupo.numero_serie && `SN: ${grupo.numero_serie}`, grupo.numero_serie_logico && `SNL: ${grupo.numero_serie_logico}`, grupo.patrimonio && `Pat: ${grupo.patrimonio}`].filter(Boolean).join(' · ') || '—'}
                          </p>
                          <div className="flex items-center justify-between mt-1.5 gap-1">
                            <span className="text-[10px] text-slate-400 truncate">{grupo.fabricante ?? ''}</span>
                            <span className={`flex-shrink-0 inline-flex items-center gap-1 px-1.5 py-0.5 text-[9px] font-bold rounded-full ${statusBadgeClass(grupo.status_atual)}`}>
                              {grupo.status_atual === 'ATIVO' && <span className="w-1.5 h-1.5 rounded-full bg-green-500 status-pulse" />}
                              {cicloStatusLabel(grupo.status_atual)}
                            </span>
                          </div>
                        </div>
                        <ChevronRightIcon className={`w-3.5 h-3.5 flex-shrink-0 mt-1 ${isSelected ? 'text-primary' : 'text-slate-300'}`} />
                      </div>
                    </button>
                  );
                })}
              </div>
            )}
          </div>

          {/* Pagination */}
          <div className="px-2 py-2 border-t border-border flex-shrink-0 bg-white">
            <Pagination page={page} totalPages={totalPages} total={total} onPageChange={setPage} compact />
          </div>
        </div>

        {/* RIGHT PANEL — detail */}
        <div className="flex-1 flex flex-col overflow-hidden">
          {!selectedGrupo ? (
            <div className="flex-1 flex flex-col items-center justify-center bg-[#f8fafc] text-center p-8">
              <div className="w-20 h-20 rounded-3xl bg-white border border-slate-100 shadow-sm flex items-center justify-center mb-5">
                <HardDrive className="w-9 h-9 text-slate-200" />
              </div>
              <h3 className="text-sm font-semibold text-foreground">Selecione um equipamento</h3>
              <p className="text-xs text-muted-foreground mt-2 max-w-[220px] leading-relaxed">
                Clique em um ativo da lista à esquerda para ver todos os detalhes, ciclos e histórico.
              </p>
              <div className="mt-5 flex items-center gap-1.5 text-[10px] text-slate-300 font-medium">
                <span className="w-5 h-px bg-slate-200" />
                <span>{overview?.project.nome_projeto ?? 'Base Instalada'}</span>
                <span className="w-5 h-px bg-slate-200" />
              </div>
            </div>
          ) : (
            <div className="flex-1 flex flex-col overflow-hidden bg-[#f8fafc]">

              {/* Detail header */}
              <div className="bg-white border-b border-border px-5 py-3.5 flex-shrink-0">
                <div className="flex items-start justify-between gap-4">
                  <div className="flex items-center gap-3 min-w-0">
                    <div className="p-2 bg-primary/10 rounded-xl flex-shrink-0">
                      <HardDrive className="w-4 h-4 text-primary" />
                    </div>
                    <div className="min-w-0">
                      <div className="flex items-center gap-2 flex-wrap">
                        <h2 className="text-sm font-bold text-foreground truncate">{selectedGrupo.descricao}</h2>
                        {currentCiclo && (
                          <span className={`flex-shrink-0 inline-flex items-center gap-1 px-2 py-0.5 text-[10px] font-bold rounded-full ${statusBadgeClass(currentCiclo.status)}`}>
                            {currentCiclo.status === 'ATIVO' && <span className="w-1.5 h-1.5 rounded-full bg-green-500 status-pulse" />}
                            {cicloStatusLabel(currentCiclo.status)}
                          </span>
                        )}
                      </div>
                      <p className="text-[11px] text-slate-500 mt-0.5">
                        {[
                          selectedGrupo.numero_serie && `SN: ${selectedGrupo.numero_serie}`,
                          selectedGrupo.numero_serie_logico && `SNL: ${selectedGrupo.numero_serie_logico}`,
                          selectedGrupo.patrimonio && `Pat: ${selectedGrupo.patrimonio}`,
                          selectedGrupo.modelo,
                        ].filter(Boolean).join(' · ')}
                      </p>
                    </div>
                  </div>
                  <div className="flex items-center gap-2 flex-shrink-0">
                    {perm.canCreate && (
                      <button type="button" onClick={openCreate}
                        className="flex items-center gap-1.5 px-3 py-1.5 text-xs font-semibold text-white bg-primary rounded-lg hover:bg-primary/90 transition shadow-sm">
                        <Plus className="w-3.5 h-3.5" /> Novo Ciclo
                      </button>
                    )}
                    <button type="button" title="Ver dossiê"
                      onClick={() => navigate(`/ativos/${selectedGrupo.ativo_id}/dossie`)}
                      className="p-1.5 text-muted-foreground hover:text-green-700 hover:bg-green-50 rounded-lg transition">
                      <BookOpen className="w-4 h-4" />
                    </button>
                  </div>
                </div>
                {currentCiclo && (
                  <div className="mt-2 flex items-center gap-3 flex-wrap">
                    {currentCiclo.cliente_razao_social && (
                      <div className="flex items-center gap-1 text-xs text-slate-500">
                        <UserCheck className="w-3.5 h-3.5 text-slate-400 flex-shrink-0" />
                        <span className="truncate max-w-[160px]">{currentCiclo.cliente_razao_social}</span>
                      </div>
                    )}
                    {currentCiclo.numero_contrato && (
                      <div className="flex items-center gap-1 text-xs text-slate-500">
                        <FileText className="w-3.5 h-3.5 text-slate-400 flex-shrink-0" />
                        <span>{currentCiclo.numero_contrato}</span>
                      </div>
                    )}
                    {selectedGrupo.fabricante && (
                      <div className="flex items-center gap-1 text-xs text-slate-500">
                        <Box className="w-3.5 h-3.5 text-slate-400 flex-shrink-0" />
                        <span>{selectedGrupo.fabricante}</span>
                      </div>
                    )}
                    {(currentCiclo as any).localidade_nome && (
                      <div className="flex items-center gap-1 text-xs text-slate-500">
                        <MapPin className="w-3.5 h-3.5 text-slate-400 flex-shrink-0" />
                        <span>{(currentCiclo as any).localidade_nome}</span>
                      </div>
                    )}
                  </div>
                )}
              </div>

              {/* KPI row */}
              <div className="bg-white border-b border-border px-5 py-2.5 flex-shrink-0">
                <div className="flex gap-2.5 flex-wrap">
                  <div className="bg-slate-50 rounded-xl px-3 py-1.5 min-w-[60px]">
                    <p className="text-[9px] font-bold text-slate-400 uppercase tracking-wide">Ciclos</p>
                    <p className="text-base font-bold text-foreground leading-none mt-0.5">{selectedGrupo.total_ciclos}</p>
                  </div>
                  {currentCiclo?.parcela_total != null && (
                    <div className="bg-slate-50 rounded-xl px-3 py-1.5 min-w-[72px]">
                      <p className="text-[9px] font-bold text-slate-400 uppercase tracking-wide">Parcelas</p>
                      <p className="text-base font-bold text-foreground leading-none mt-0.5">
                        {currentCiclo.parcela_atual ?? 0}
                        <span className="text-xs font-medium text-slate-400">/{currentCiclo.parcela_total}</span>
                      </p>
                    </div>
                  )}
                  {currentCiclo?.valor_amortizacao != null && (
                    <div className="bg-slate-50 rounded-xl px-3 py-1.5 min-w-[90px]">
                      <p className="text-[9px] font-bold text-slate-400 uppercase tracking-wide">Valor/Parcela</p>
                      <p className="text-xs font-bold text-foreground leading-none mt-0.5">{formatBRLDisplay(currentCiclo.valor_amortizacao)}</p>
                    </div>
                  )}
                  {currentCiclo?.data_inicio && (
                    <div className="bg-slate-50 rounded-xl px-3 py-1.5 min-w-[90px]">
                      <p className="text-[9px] font-bold text-slate-400 uppercase tracking-wide">Início</p>
                      <p className="text-xs font-bold text-foreground leading-none mt-0.5">{currentCiclo.data_inicio.substring(0, 10)}</p>
                    </div>
                  )}
                  {selectedGrupo.tipo_ativo && (
                    <div className="bg-slate-50 rounded-xl px-3 py-1.5">
                      <p className="text-[9px] font-bold text-slate-400 uppercase tracking-wide">Tipo</p>
                      <p className="text-xs font-bold text-foreground leading-none mt-0.5">{selectedGrupo.tipo_ativo}</p>
                    </div>
                  )}
                </div>
              </div>

              {/* Tabs */}
              <div className="bg-white border-b border-border px-5 flex-shrink-0">
                <div className="flex">
                  {(['overview', 'ciclos', 'historico', 'documentos', 'financeiro'] as const).map(tab => (
                    <button key={tab} type="button"
                      onClick={() => {
                        setDetailTab(tab);
                        if (tab === 'historico' && selectedGrupo) loadAllTimelines(selectedGrupo.ciclos);
                      }}
                      className={`px-3 py-2.5 text-xs font-medium transition-colors border-b-2 whitespace-nowrap ${
                        detailTab === tab ? 'text-primary border-primary' : 'text-muted-foreground border-transparent hover:text-foreground'
                      }`}
                    >
                      {tab === 'overview'   && 'Visão Geral'}
                      {tab === 'ciclos'     && `Ciclos (${selectedGrupo.total_ciclos})`}
                      {tab === 'historico'  && 'Histórico'}
                      {tab === 'documentos' && 'Documentos'}
                      {tab === 'financeiro' && 'Financeiro'}
                    </button>
                  ))}
                </div>
              </div>

              {/* Tab content */}
              <div className="flex-1 overflow-y-auto p-5">

                {/* ── Visão Geral ── */}
                {detailTab === 'overview' && (
                  currentCiclo ? (
                    <div className="space-y-4">
                      {/* Action bar — Editar / Encerrar ciclo atual */}
                      {(perm.canUpdate || perm.canDelete) && currentCiclo.situacao === 'ATIVO' && (
                        <div className="flex items-center gap-2 flex-wrap">
                          {perm.canUpdate && (
                            <button type="button" onClick={() => openEdit(currentCiclo)}
                              className="flex items-center gap-1.5 px-3 py-2 text-xs font-semibold text-slate-700 border border-slate-200 rounded-lg hover:border-primary/40 hover:text-primary hover:bg-primary/5 transition shadow-sm">
                              <Pencil className="w-3.5 h-3.5" />
                              Editar Ciclo
                            </button>
                          )}
                          {perm.canUpdate && (
                            <button type="button"
                              onClick={() => { setEncerrarId(currentCiclo.id); setEncerrarForm({ statusFinal: 'DEVOLVIDO', motivoEncerramento: '', nf_devolucao: '', observacao: '' }); setEncerrarError(null); }}
                              className="flex items-center gap-1.5 px-3 py-2 text-xs font-semibold text-amber-700 border border-amber-200 rounded-lg hover:bg-amber-50 transition shadow-sm">
                              <StopCircle className="w-3.5 h-3.5" />
                              Encerrar Ciclo
                            </button>
                          )}
                          {perm.canDelete && (
                            <button type="button"
                              onClick={() => { setConfirmId(currentCiclo.id); setConfirmName(currentCiclo.ciclo_codigo); }}
                              className="flex items-center gap-1.5 px-3 py-2 text-xs font-semibold text-red-600 border border-red-200 rounded-lg hover:bg-red-50 transition shadow-sm">
                              <Trash2 className="w-3.5 h-3.5" />
                              Cancelar Ciclo
                            </button>
                          )}
                        </div>
                      )}
                      <div className="bg-white rounded-xl border border-border p-5">
                        <h3 className="text-[10px] font-bold text-slate-500 uppercase tracking-wider mb-4">Informações do Ativo</h3>
                        <div className="grid grid-cols-2 lg:grid-cols-3 gap-4">
                          {[
                            { label: 'Tipo de Ativo', value: selectedGrupo.tipo_ativo },
                            { label: 'Fabricante', value: selectedGrupo.fabricante },
                            { label: 'Modelo', value: selectedGrupo.modelo },
                            { label: 'Localidade', value: (currentCiclo as any).localidade_nome ?? currentCiclo.localizacao },
                            { label: 'Cliente', value: currentCiclo.cliente_razao_social },
                            { label: 'Contrato', value: currentCiclo.numero_contrato },
                            { label: 'Status Operacional', value: currentCiclo.status_operacional || undefined },
                            { label: 'Monitoramento', value: currentCiclo.monitoramento },
                            { label: 'ID Pricing', value: (currentCiclo as any).id_pricing || undefined },
                          ].filter(item => item.value).map(({ label, value }) => (
                            <div key={label}>
                              <p className="text-[10px] font-semibold text-slate-400 uppercase tracking-wide">{label}</p>
                              <p className="text-sm font-medium text-foreground mt-0.5">{value}</p>
                            </div>
                          ))}
                        </div>
                        {currentCiclo.observacao && (
                          <div className="mt-4 pt-4 border-t border-border">
                            <p className="text-[10px] font-semibold text-slate-400 uppercase tracking-wide mb-1">Observação</p>
                            <p className="text-sm text-foreground">{currentCiclo.observacao}</p>
                          </div>
                        )}
                      </div>
                      {currentCiclo.troca_tecnica === 'SIM' && (
                        <div className="bg-orange-50 rounded-xl border border-orange-200 p-4">
                          <p className="text-xs font-bold text-orange-700">Troca Técnica Registrada</p>
                          {currentCiclo.ciclo_substituto_id && (
                            <p className="text-xs text-orange-600 mt-0.5">Ciclo substituto: #{currentCiclo.ciclo_substituto_id}</p>
                          )}
                        </div>
                      )}
                    </div>
                  ) : (
                    <div className="empty-state py-10">
                      <div className="empty-state-icon"><Activity className="w-5 h-5 text-slate-300" /></div>
                      <p className="text-xs font-semibold text-slate-500">Nenhum ciclo ativo</p>
                      <p className="text-[10px] text-muted-foreground mt-1">Este ativo não possui ciclo em andamento.</p>
                    </div>
                  )
                )}

                {/* ── Ciclos ── */}
                {detailTab === 'ciclos' && (
                  <div className="space-y-3">
                    {selectedGrupo.ciclos.length === 0 ? (
                      <div className="empty-state py-10">
                        <div className="empty-state-icon"><BookOpen className="w-5 h-5 text-slate-300" /></div>
                        <p className="text-xs font-semibold text-slate-500">Nenhum ciclo registrado</p>
                        <p className="text-[10px] text-muted-foreground mt-1">Crie o primeiro ciclo para este ativo.</p>
                      </div>
                    ) : (
                      selectedGrupo.ciclos.map(ciclo => (
                        <div key={ciclo.id} className="bg-white rounded-xl border border-border overflow-hidden">
                          <div className="px-5 py-4 flex items-start justify-between gap-4">
                            <div className="flex items-start gap-3 min-w-0">
                              <div className={`mt-1 w-2.5 h-2.5 rounded-full flex-shrink-0 ${cicloStatusDotColor(ciclo.status)}${ciclo.status === 'ATIVO' ? ' status-pulse' : ''}`} />
                              <div className="min-w-0">
                                <div className="flex items-center gap-2 flex-wrap">
                                  <button type="button" onClick={() => openDetail(ciclo.id)}
                                    className="font-mono text-sm font-bold text-primary hover:underline">
                                    {ciclo.ciclo_codigo}
                                  </button>
                                  <span className={`inline-flex px-2 py-0.5 text-[10px] font-bold rounded-full ${statusBadgeClass(ciclo.status)}`}>
                                    {cicloStatusLabel(ciclo.status)}
                                  </span>
                                  <span className={`inline-flex px-2 py-0.5 text-[10px] font-semibold rounded-full ${situacaoBadgeClass(ciclo.situacao)}`}>
                                    {ciclo.situacao === 'ATIVO' ? 'Ativo' : 'Encerrado'}
                                  </span>
                                </div>
                                <div className="flex flex-wrap gap-x-4 gap-y-0.5 mt-1 text-[11px] text-slate-500">
                                  <span>Início: {ciclo.data_inicio?.substring(0, 10) ?? '—'}</span>
                                  {ciclo.data_fim && <span>Fim: {ciclo.data_fim.substring(0, 10)}</span>}
                                  {ciclo.parcela_total != null && <span>Parcelas: {ciclo.parcela_atual ?? 0}/{ciclo.parcela_total}</span>}
                                </div>
                                <div className="flex flex-wrap gap-x-3 mt-0.5 text-[11px] text-slate-400">
                                  {ciclo.cliente_razao_social && <span className="truncate max-w-[200px]">{ciclo.cliente_razao_social}</span>}
                                  {ciclo.numero_contrato && <span>{ciclo.numero_contrato}</span>}
                                </div>
                              </div>
                            </div>
                            <div className="flex items-center gap-2 flex-shrink-0 flex-wrap justify-end">
                              <button type="button"
                                onClick={() => toggleTimeline(ciclo.id)}
                                className={`flex items-center gap-1 px-2.5 py-1.5 text-xs font-medium rounded-lg border transition ${timelines.has(ciclo.id) ? 'text-primary border-primary/30 bg-primary/5' : 'text-slate-600 border-slate-200 hover:border-primary/30 hover:text-primary hover:bg-primary/5'}`}>
                                <Clock className="w-3.5 h-3.5" />
                                Histórico
                              </button>
                              {perm.canUpdate && ciclo.situacao === 'ATIVO' && (
                                <button type="button" onClick={() => openEdit(ciclo)}
                                  className="flex items-center gap-1 px-2.5 py-1.5 text-xs font-medium text-slate-600 border border-slate-200 rounded-lg hover:border-primary/30 hover:text-primary hover:bg-primary/5 transition">
                                  <Pencil className="w-3.5 h-3.5" />
                                  Editar Ciclo
                                </button>
                              )}
                              {perm.canUpdate && ciclo.situacao === 'ATIVO' && (
                                <button type="button"
                                  onClick={() => { setEncerrarId(ciclo.id); setEncerrarForm({ statusFinal: 'DEVOLVIDO', motivoEncerramento: '', nf_devolucao: '', observacao: '' }); setEncerrarError(null); }}
                                  className="flex items-center gap-1 px-2.5 py-1.5 text-xs font-medium text-amber-700 border border-amber-200 rounded-lg hover:bg-amber-50 transition">
                                  <StopCircle className="w-3.5 h-3.5" />
                                  Encerrar Ciclo
                                </button>
                              )}
                              {perm.canDelete && ciclo.situacao === 'ATIVO' && (
                                <button type="button"
                                  onClick={() => { setConfirmId(ciclo.id); setConfirmName(ciclo.ciclo_codigo); }}
                                  className="flex items-center gap-1 px-2.5 py-1.5 text-xs font-medium text-red-600 border border-red-200 rounded-lg hover:bg-red-50 transition">
                                  <Trash2 className="w-3.5 h-3.5" />
                                  Cancelar
                                </button>
                              )}
                            </div>
                          </div>
                          {timelines.has(ciclo.id) && (
                            <div className="border-t border-border bg-blue-50/30">
                              <div className="px-4 py-1.5 bg-blue-50 border-b border-blue-100/70 flex items-center gap-2">
                                <Clock className="w-3 h-3 text-blue-400" />
                                <span className="text-[9px] font-bold text-blue-500 uppercase tracking-[0.18em]">Histórico · {ciclo.ciclo_codigo}</span>
                              </div>
                              <TimelinePanel state={timelines.get(ciclo.id)!} cicloCode={ciclo.ciclo_codigo} />
                            </div>
                          )}
                        </div>
                      ))
                    )}
                  </div>
                )}

                {/* ── Histórico ── */}
                {detailTab === 'historico' && (
                  <div className="space-y-4">
                    {selectedGrupo.ciclos.length === 0 ? (
                      <div className="empty-state py-10">
                        <div className="empty-state-icon"><Activity className="w-5 h-5 text-slate-300" /></div>
                        <p className="text-xs font-semibold text-slate-500">Sem histórico disponível</p>
                        <p className="text-[10px] text-muted-foreground mt-1">Nenhum ciclo registrado para este ativo.</p>
                      </div>
                    ) : (
                      selectedGrupo.ciclos.map(ciclo => (
                        <div key={ciclo.id} className="bg-white rounded-xl border border-border overflow-hidden">
                          <div className="px-5 py-3 bg-slate-50 border-b border-border flex items-center justify-between">
                            <div className="flex items-center gap-2">
                              <span className="font-mono text-xs font-bold text-foreground">{ciclo.ciclo_codigo}</span>
                              <span className={`inline-flex px-2 py-0.5 text-[10px] font-bold rounded-full ${statusBadgeClass(ciclo.status)}`}>
                                {cicloStatusLabel(ciclo.status)}
                              </span>
                            </div>
                            <button type="button" onClick={() => toggleTimeline(ciclo.id)}
                              title={timelines.has(ciclo.id) ? 'Ocultar' : 'Ver histórico'}
                              className={`p-1.5 rounded-md transition ${timelines.has(ciclo.id) ? 'text-primary bg-primary/10' : 'text-muted-foreground hover:text-primary hover:bg-primary/10'}`}>
                              <Clock className="w-3.5 h-3.5" />
                            </button>
                          </div>
                          <TimelinePanel state={timelines.get(ciclo.id) ?? { loading: false, data: null, error: null }} cicloCode={ciclo.ciclo_codigo} />
                        </div>
                      ))
                    )}
                  </div>
                )}

                {/* ── Documentos ── */}
                {detailTab === 'documentos' && (
                  currentCiclo ? (
                    <div className="space-y-4">
                      {(currentCiclo.nf_saida || currentCiclo.xml_nf) && (
                        <div className="bg-white rounded-xl border border-border p-5">
                          <h3 className="text-[10px] font-bold text-slate-500 uppercase tracking-wider mb-4">NF de Envio ao Cliente</h3>
                          <div className="grid grid-cols-2 gap-4">
                            {currentCiclo.nf_saida && (
                              <div>
                                <p className="text-[10px] font-semibold text-slate-400 uppercase">Número</p>
                                <p className="text-sm font-medium text-foreground">
                                  {currentCiclo.nf_saida}{currentCiclo.nf_saida_serie ? ` / Série ${currentCiclo.nf_saida_serie}` : ''}
                                </p>
                              </div>
                            )}
                            {currentCiclo.data_nf_saida && (
                              <div>
                                <p className="text-[10px] font-semibold text-slate-400 uppercase">Data de Emissão</p>
                                <p className="text-sm font-medium text-foreground">{currentCiclo.data_nf_saida.substring(0, 10)}</p>
                              </div>
                            )}
                            {currentCiclo.chave_acesso_nf_saida && (
                              <div className="col-span-2">
                                <p className="text-[10px] font-semibold text-slate-400 uppercase">Chave de Acesso</p>
                                <p className="text-xs font-mono text-foreground break-all">{currentCiclo.chave_acesso_nf_saida}</p>
                              </div>
                            )}
                          </div>
                          {currentCiclo.xml_nf && (
                            <div className="mt-4">
                              <button type="button" onClick={() => viewDanfeDirect(currentCiclo.id)}
                                disabled={loadingDanfeDirect === currentCiclo.id}
                                className="flex items-center gap-1.5 px-3 py-1.5 text-xs font-medium border border-border rounded-lg hover:bg-slate-50 transition disabled:opacity-60">
                                <Eye className="w-3.5 h-3.5" />
                                {loadingDanfeDirect === currentCiclo.id ? 'Carregando...' : 'Visualizar DANFE'}
                              </button>
                            </div>
                          )}
                          {(currentCiclo as any).observacao_fiscal && (
                            <div className="mt-3 pt-3 border-t border-border">
                              <p className="text-[10px] font-semibold text-slate-400 uppercase">Observação Fiscal</p>
                              <p className="text-sm text-foreground mt-0.5">{(currentCiclo as any).observacao_fiscal}</p>
                            </div>
                          )}
                        </div>
                      )}
                      {(currentCiclo.nf_devolucao_numero || currentCiclo.nf_devolucao) && (
                        <div className="bg-white rounded-xl border border-border p-5">
                          <h3 className="text-[10px] font-bold text-slate-500 uppercase tracking-wider mb-4">NF de Devolução/Retorno</h3>
                          <div className="grid grid-cols-2 gap-4">
                            <div>
                              <p className="text-[10px] font-semibold text-slate-400 uppercase">Número</p>
                              <p className="text-sm font-medium text-foreground">
                                {currentCiclo.nf_devolucao_numero || currentCiclo.nf_devolucao}
                                {currentCiclo.nf_devolucao_serie ? ` / Série ${currentCiclo.nf_devolucao_serie}` : ''}
                              </p>
                            </div>
                            {currentCiclo.nf_devolucao_data_emissao && (
                              <div>
                                <p className="text-[10px] font-semibold text-slate-400 uppercase">Data de Emissão</p>
                                <p className="text-sm font-medium text-foreground">{currentCiclo.nf_devolucao_data_emissao.substring(0, 10)}</p>
                              </div>
                            )}
                            {currentCiclo.nf_devolucao_chave_acesso && (
                              <div className="col-span-2">
                                <p className="text-[10px] font-semibold text-slate-400 uppercase">Chave de Acesso</p>
                                <p className="text-xs font-mono text-foreground break-all">{currentCiclo.nf_devolucao_chave_acesso}</p>
                              </div>
                            )}
                          </div>
                        </div>
                      )}
                      {!currentCiclo.nf_saida && !currentCiclo.xml_nf && !currentCiclo.nf_devolucao_numero && !currentCiclo.nf_devolucao && (
                        <div className="empty-state py-10">
                          <div className="empty-state-icon"><FileX className="w-5 h-5 text-slate-300" /></div>
                          <p className="text-xs font-semibold text-slate-500">Nenhum documento fiscal</p>
                          <p className="text-[10px] text-muted-foreground mt-1">NF de Envio e Devolução aparecem aqui quando registradas.</p>
                        </div>
                      )}
                    </div>
                  ) : (
                    <div className="empty-state py-10">
                      <div className="empty-state-icon"><FileX className="w-5 h-5 text-slate-300" /></div>
                      <p className="text-xs font-semibold text-slate-500">Sem documentos</p>
                      <p className="text-[10px] text-muted-foreground mt-1">Nenhum ciclo ativo para exibir documentos.</p>
                    </div>
                  )
                )}

                {/* ── Financeiro ── */}
                {detailTab === 'financeiro' && (
                  <div className="space-y-4">
                    {selectedGrupo.ciclos.filter(c => c.parcela_total != null || c.valor_amortizacao != null).length === 0 ? (
                      <div className="empty-state py-10">
                        <div className="empty-state-icon"><Database className="w-5 h-5 text-slate-300" /></div>
                        <p className="text-xs font-semibold text-slate-500">Sem informações financeiras</p>
                        <p className="text-[10px] text-muted-foreground mt-1">Dados financeiros não registrados neste ativo.</p>
                      </div>
                    ) : (
                      selectedGrupo.ciclos.filter(c => c.parcela_total != null || c.valor_amortizacao != null).map(ciclo => (
                        <div key={ciclo.id} className="bg-white rounded-xl border border-border p-5">
                          <div className="flex items-center gap-2 mb-4">
                            <span className="font-mono text-sm font-bold text-foreground">{ciclo.ciclo_codigo}</span>
                            <span className={`inline-flex px-2 py-0.5 text-[10px] font-bold rounded-full ${statusBadgeClass(ciclo.status)}`}>
                              {cicloStatusLabel(ciclo.status)}
                            </span>
                          </div>
                          <div className="grid grid-cols-2 lg:grid-cols-3 gap-4">
                            {ciclo.valor_amortizacao != null && (
                              <div>
                                <p className="text-[10px] font-semibold text-slate-400 uppercase">Valor da Parcela</p>
                                <p className="text-base font-bold text-foreground mt-0.5">{formatBRLDisplay(ciclo.valor_amortizacao)}</p>
                              </div>
                            )}
                            {ciclo.parcela_total != null && (
                              <div>
                                <p className="text-[10px] font-semibold text-slate-400 uppercase">Parcelas</p>
                                <p className="text-base font-bold text-foreground mt-0.5">
                                  {ciclo.parcela_atual ?? 0}<span className="text-sm text-slate-400">/{ciclo.parcela_total}</span>
                                </p>
                              </div>
                            )}
                            {ciclo.saldo_residual != null && (
                              <div>
                                <p className="text-[10px] font-semibold text-slate-400 uppercase">Saldo Residual</p>
                                <p className="text-base font-bold text-foreground mt-0.5">{formatBRLDisplay(ciclo.saldo_residual)}</p>
                              </div>
                            )}
                          </div>
                          {ciclo.parcela_total != null && ciclo.parcela_total > 0 && (
                            <div className="mt-4 pt-4 border-t border-border">
                              <div className="flex items-center justify-between mb-1.5">
                                <p className="text-[10px] font-semibold text-slate-400 uppercase">Progresso</p>
                                <p className="text-[11px] font-semibold text-foreground">
                                  {Math.round(((ciclo.parcela_atual ?? 0) / ciclo.parcela_total) * 100)}%
                                </p>
                              </div>
                              <div className="h-1.5 bg-slate-100 rounded-full overflow-hidden">
                                <div className="h-full bg-primary rounded-full transition-all"
                                  style={{ width: `${Math.min(100, Math.round(((ciclo.parcela_atual ?? 0) / ciclo.parcela_total) * 100))}%` }} />
                              </div>
                            </div>
                          )}
                        </div>
                      ))
                    )}
                  </div>
                )}

              </div>
            </div>
          )}
        </div>
      </div>


      {/* ── New/Edit Ciclo Modal ──────────────────────────────────────────── */}
      <AppModal
        open={modalOpen}
        onClose={() => setModalOpen(false)}
        title={editingId ? 'Editar Ciclo' : 'Novo Ciclo'}
        description={overview ? `Projeto: ${overview.project.codigo_projeto} — ${overview.project.nome_projeto}` : undefined}
        size="xl"
        footer={
          <div className="flex justify-end gap-2">
            <button type="button" onClick={() => setModalOpen(false)}
              className="px-4 py-2 text-sm font-medium text-slate-600 border border-slate-200 rounded-lg hover:bg-slate-50 transition">
              Cancelar
            </button>
            <button type="button" onClick={handleSave} disabled={saving}
              className="flex items-center gap-2 px-4 py-2 text-sm font-semibold text-white bg-primary rounded-lg hover:bg-primary/90 shadow-sm transition disabled:opacity-50">
              {saving && <div className="w-4 h-4 border-2 border-white border-t-transparent rounded-full animate-spin" />}
              {saving ? 'Salvando...' : editingId ? 'Salvar Alterações' : 'Criar Ciclo'}
            </button>
          </div>
        }
      >
        <div className="space-y-4">
          {formError && (
            <div className="rounded-lg border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-600">{formError}</div>
          )}

          {/* Projeto bloqueado — exibido como informação, não como select editável */}
          {overview && (
            <div className="rounded-lg bg-primary/5 border border-primary/20 px-4 py-3">
              <p className="text-[10px] font-bold text-primary uppercase tracking-wide mb-0.5">Projeto (fixo)</p>
              <p className="text-sm font-semibold text-foreground">{overview.project.codigo_projeto} — {overview.project.nome_projeto}</p>
            </div>
          )}

          <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
            <div>
              <label className="block text-xs font-semibold text-slate-700 mb-1.5">Ativo *</label>
              <SearchableSelect
                options={ativos.map(a => ({ value: String(a.id), label: `${a.descricao}${a.numero_serie ? ` — SN: ${a.numero_serie}` : ''}` }))}
                value={form.ativo_id}
                onChange={v => setForm(f => ({ ...f, ativo_id: v }))}
                placeholder="Selecione o ativo"
                emptyLabel="Nenhum ativo encontrado"
              />
            </div>

            {/* Números de série do ativo selecionado — apenas informação */}
            {(() => {
              const ativoSel = ativos.find(a => String(a.id) === form.ativo_id);
              if (!ativoSel) return null;
              return (
                <div className="md:col-span-2 grid grid-cols-2 gap-3">
                  <div>
                    <label className="block text-xs font-semibold text-slate-500 mb-1">Número de Série (físico)</label>
                    <div className="flex items-center gap-2 px-3 py-2.5 bg-slate-50 border border-slate-200 rounded-lg">
                      <span className="text-sm font-mono text-foreground select-all">
                        {ativoSel.numero_serie || <span className="text-slate-400 italic">Não informado</span>}
                      </span>
                    </div>
                  </div>
                  <div>
                    <label className="block text-xs font-semibold text-slate-500 mb-1">Número de Série Lógico</label>
                    <div className="flex items-center gap-2 px-3 py-2.5 bg-slate-50 border border-slate-200 rounded-lg">
                      <span className="text-sm font-mono text-foreground select-all">
                        {ativoSel.numero_serie_logico || <span className="text-slate-400 italic">Não configurado</span>}
                      </span>
                    </div>
                  </div>
                </div>
              );
            })()}

            <div>
              <label className="block text-xs font-semibold text-slate-700 mb-1.5">Cliente (do projeto)</label>
              <SearchableSelect
                options={clientes.map(c => ({ value: String(c.id), label: c.razao_social }))}
                value={form.cliente_id}
                onChange={v => setForm(f => ({ ...f, cliente_id: v, contrato_id: '', localidade_id: '' }))}
                placeholder={loadingClientes ? 'Carregando...' : 'Selecione o cliente'}
                emptyLabel="Nenhum cliente encontrado"
                loading={loadingClientes}
              />
            </div>

            <div>
              <label className="block text-xs font-semibold text-slate-700 mb-1.5">Contrato (do projeto)</label>
              <SearchableSelect
                options={contratos.map(c => ({ value: String(c.id), label: c.numero_contrato }))}
                value={form.contrato_id}
                onChange={v => setForm(f => ({ ...f, contrato_id: v }))}
                placeholder={loadingContratos ? 'Carregando...' : 'Selecione o contrato'}
                emptyLabel="Nenhum contrato encontrado"
                loading={loadingContratos}
              />
            </div>

            <div>
              <label className="block text-xs font-semibold text-slate-700 mb-1.5">Status</label>
              {editingId ? (
                <div className="space-y-2">
                  <div className="flex items-center gap-2 px-3 py-2.5 border border-slate-200 rounded-lg bg-slate-50">
                    <span className={`inline-flex px-2.5 py-1 text-[11px] font-semibold rounded-full ${statusBadgeClass(form.status)}`}>
                      {cicloStatusLabel(form.status)}
                    </span>
                    <span className="text-xs text-slate-400">Altere via ações abaixo</span>
                  </div>
                  <CicloActionsBar
                    cicloId={editingId}
                    currentStatus={form.status}
                    situacao="ATIVO"
                    canUpdate={perm.canUpdate}
                    proximasTransicoes={getLocalNextTransitions(form.status, 'ATIVO')}
                    onTransitionSuccess={(newStatus, _newSituacao, _next) => {
                      setForm(f => ({ ...f, status: newStatus }));
                      addToast('success', `Status atualizado para "${cicloStatusLabel(newStatus)}".`);
                      loadGrupos();
                    }}
                  />
                </div>
              ) : (
                <select value={form.status} onChange={e => setForm(f => ({ ...f, status: e.target.value }))}
                  className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60">
                  {['PENDENTE', 'EM_IMPLANTACAO', 'ATIVO'].map(s => (
                    <option key={s} value={s}>{cicloStatusLabel(s)}</option>
                  ))}
                </select>
              )}
            </div>

            <div>
              <label className="block text-xs font-semibold text-slate-700 mb-1.5">Data de Início *</label>
              <input type="date" value={form.data_inicio} onChange={e => setForm(f => ({ ...f, data_inicio: e.target.value }))}
                className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60" />
            </div>

            <div>
              <label className="block text-xs font-semibold text-slate-700 mb-1.5">Monitoramento</label>
              <select value={form.monitoramento} onChange={e => setForm(f => ({ ...f, monitoramento: e.target.value }))}
                className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60">
                <option value="NAO">NÃO</option>
                <option value="SIM">SIM</option>
              </select>
            </div>

            {form.monitoramento === 'NAO' && (
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1.5">Motivo Sem Monitoramento</label>
                <select value={form.motivo_monitoramento} onChange={e => setForm(f => ({ ...f, motivo_monitoramento: e.target.value }))}
                  className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60">
                  <option value="">Selecione</option>
                  {MOTIVOS_MON.map(m => <option key={m} value={m}>{m}</option>)}
                </select>
              </div>
            )}

            <div>
              <label className="block text-xs font-semibold text-slate-700 mb-1.5">ID Pricing</label>
              <input type="text" value={form.id_pricing} onChange={e => setForm(f => ({ ...f, id_pricing: e.target.value }))}
                className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60" />
            </div>

            {/* ── Dados Fiscais ───────────────────────────────────────────── */}
            <div className="md:col-span-2 border-t border-slate-100 pt-3">
              <p className="text-[10px] font-bold uppercase tracking-widest text-slate-400 mb-3">Dados Fiscais</p>
              <div className="grid grid-cols-2 gap-4 mb-3">
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5">NF Saída</label>
                  <input type="text" value={form.nf_saida} onChange={e => setForm(f => ({ ...f, nf_saida: e.target.value }))}
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60" />
                </div>
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5">Série NF</label>
                  <input type="text" value={form.nf_saida_serie} maxLength={20}
                    onChange={e => setForm(f => ({ ...f, nf_saida_serie: e.target.value }))}
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60" />
                </div>
              </div>
              <div className="grid grid-cols-2 gap-4 mb-3">
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5">Data NF</label>
                  <input type="date" value={form.data_nf_saida} onChange={e => setForm(f => ({ ...f, data_nf_saida: e.target.value }))}
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60" />
                </div>
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5">Filial de Saída</label>
                  <SearchableSelect
                    value={form.filial_saida_id}
                    onChange={v => setForm(f => ({ ...f, filial_saida_id: v }))}
                    options={filiaisLookup}
                    placeholder="— Nenhuma —"
                    emptyLabel="Nenhuma filial cadastrada"
                  />
                </div>
              </div>
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1.5">Observação Fiscal</label>
                <textarea value={form.observacao_fiscal} rows={2}
                  onChange={e => setForm(f => ({ ...f, observacao_fiscal: e.target.value }))}
                  className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 resize-none" />
              </div>
              {!editingId && (
                <div className="mt-2 rounded-lg bg-blue-50 border border-blue-200 px-3 py-2 text-xs text-blue-700">
                  Após criar o ciclo, você poderá anexar documentos fiscais na tela de edição.
                </div>
              )}
              <div>
                <div className="flex items-center justify-between mb-1.5">
                  <label className="block text-xs font-semibold text-slate-700 tracking-wide">XML da NF-e</label>
                  {editingId && form.xml_nf && (
                    <button type="button" onClick={handleViewDanfe} disabled={loadingDanfe}
                      className="inline-flex items-center gap-1.5 px-3 py-1 text-xs font-medium rounded-md bg-primary text-white hover:bg-primary/90 disabled:opacity-60 transition-colors">
                      <FileText size={13} />
                      {loadingDanfe ? 'Gerando...' : 'Visualizar DANFE'}
                    </button>
                  )}
                </div>
                <textarea value={form.xml_nf} rows={5}
                  onChange={e => handleXmlChange(e.target.value)}
                  placeholder="Cole aqui o XML da NF-e. Número, série, data e chave de acesso serão preenchidos automaticamente."
                  className="w-full px-3 py-2.5 text-xs font-mono border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400 resize-y" />
                {parsingXml && (
                  <p className="mt-1 text-xs text-blue-600">Lendo XML e preenchendo campos fiscais...</p>
                )}
                {!parsingXml && form.xml_nf && form.nf_saida && (
                  <p className="mt-1 text-xs text-green-700">
                    NF-e {form.nf_saida}{form.nf_saida_serie ? `-${form.nf_saida_serie}` : ''} reconhecida{form.data_nf_saida ? ` · emitida em ${form.data_nf_saida.split('-').reverse().join('/')}` : ''}.
                  </p>
                )}
              </div>
            </div>

            {/* Localidade — carregada ao selecionar cliente */}
            <div className="md:col-span-2">
              <label className="block text-xs font-semibold text-slate-700 mb-1.5">Localidade</label>
              <SearchableSelect
                options={formLocalidades.map((l: any) => ({ value: String(l.id), label: l.label }))}
                value={form.localidade_id}
                onChange={v => setForm(f => ({ ...f, localidade_id: v }))}
                placeholder={form.cliente_id ? 'Selecione uma localidade' : 'Selecione um cliente primeiro'}
                emptyLabel={form.cliente_id && formLocalidades.length === 0 ? 'Sem localidades cadastradas' : 'Nenhuma localidade'}
                disabled={!form.cliente_id}
              />
              {form.cliente_id && formLocalidades.length === 0 && (
                <p className="text-xs text-amber-600 mt-1">Este cliente ainda não possui localidades cadastradas.</p>
              )}
            </div>

            {/* Troca Técnica */}
            <div className="md:col-span-2 space-y-3">
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1.5">Troca Técnica?</label>
                <select value={form.troca_tecnica}
                  onChange={e => {
                    setForm(f => ({ ...f, troca_tecnica: e.target.value }));
                    if (e.target.value === 'NAO') clearCicloSubst();
                  }}
                  className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60">
                  <option value="NAO">Não</option>
                  <option value="SIM">Sim</option>
                </select>
              </div>

              {form.troca_tecnica === 'SIM' && (
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5">Equipamento / Ciclo Substituído *</label>
                  <div className="relative">
                    <input
                      type="text"
                      value={cicloSubstSearch}
                      onChange={e => {
                        setCicloSubstSearch(e.target.value);
                        if (!e.target.value) clearCicloSubst();
                        else debouncedCicloSubstSearch(e.target.value);
                      }}
                      placeholder="Buscar por série, patrimônio, código do ciclo ou ativo..."
                      className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
                    />
                    {cicloSubstLoading && (
                      <div className="absolute right-3 top-1/2 -translate-y-1/2 w-4 h-4 border-2 border-primary border-t-transparent rounded-full animate-spin" />
                    )}
                    {!cicloSubstLoading && cicloSubstResults.length > 0 && (
                      <div className="absolute z-50 w-full mt-1 bg-white border border-slate-200 rounded-lg shadow-lg max-h-56 overflow-y-auto">
                        {cicloSubstResults.map((r: any) => (
                          <button key={r.id} type="button"
                            onClick={() => selectCicloSubst(r)}
                            className="w-full text-left px-3 py-2.5 hover:bg-primary/5 text-sm border-b border-slate-100 last:border-0 transition">
                            <div className="font-medium text-slate-700">{r.label}</div>
                            <div className="text-[11px] text-slate-400 mt-0.5">
                              {r.meta.status}{r.meta.localidade_nome ? ` · ${r.meta.localidade_nome}` : ''}
                            </div>
                          </button>
                        ))}
                      </div>
                    )}
                  </div>
                  {selectedCicloSubst?.meta?.ciclo_codigo && (
                    <div className="mt-2 p-3 rounded-lg bg-amber-50 border border-amber-200">
                      <div className="flex items-center justify-between mb-1.5">
                        <span className="text-[10px] font-bold text-amber-800 uppercase tracking-wider">Ciclo substituído</span>
                        <button type="button" onClick={clearCicloSubst} className="text-slate-400 hover:text-slate-600 p-0.5 rounded">
                          <X className="w-3.5 h-3.5" />
                        </button>
                      </div>
                      <div className="grid grid-cols-2 gap-x-4 gap-y-1 text-xs text-slate-600">
                        <div><span className="font-semibold text-slate-500">Código:</span> {selectedCicloSubst.meta.ciclo_codigo}</div>
                        <div><span className="font-semibold text-slate-500">Ativo:</span> {selectedCicloSubst.meta.ativo_descricao ?? '—'}</div>
                        <div><span className="font-semibold text-slate-500">Série:</span> {selectedCicloSubst.meta.numero_serie ?? '—'}</div>
                        <div><span className="font-semibold text-slate-500">Patrimônio:</span> {selectedCicloSubst.meta.patrimonio ?? '—'}</div>
                        <div><span className="font-semibold text-slate-500">Cliente:</span> {selectedCicloSubst.meta.cliente_nome ?? '—'}</div>
                        <div><span className="font-semibold text-slate-500">Contrato:</span> {selectedCicloSubst.meta.numero_contrato ?? '—'}</div>
                        <div><span className="font-semibold text-slate-500">Localidade:</span> {selectedCicloSubst.meta.localidade_nome ?? '—'}</div>
                        <div><span className="font-semibold text-slate-500">Status:</span> {selectedCicloSubst.meta.status ?? '—'}</div>
                      </div>
                    </div>
                  )}
                  {form.ciclo_substituto_id && !selectedCicloSubst?.meta?.ciclo_codigo && (
                    <p className="text-xs text-slate-500 mt-1">
                      ID atual: {form.ciclo_substituto_id} —{' '}
                      <button type="button" onClick={clearCicloSubst} className="text-red-500 hover:underline">remover</button>
                    </p>
                  )}
                </div>
              )}
            </div>

            <div>
              <label className="block text-xs font-semibold text-slate-700 mb-1.5">Valor Amortização</label>
              <input type="text" inputMode="numeric" value={form.valor_amortizacao}
                onChange={e => setForm(f => ({ ...f, valor_amortizacao: maskBRL(e.target.value) }))}
                placeholder="R$ 0,00"
                className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60" />
            </div>

            <div>
              <label className="block text-xs font-semibold text-slate-700 mb-1.5">Saldo Residual</label>
              <input type="text" inputMode="numeric" value={form.saldo_residual}
                onChange={e => setForm(f => ({ ...f, saldo_residual: maskBRL(e.target.value) }))}
                placeholder="R$ 0,00"
                className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60" />
            </div>

            <div className="md:col-span-2">
              <label className="block text-xs font-semibold text-slate-700 mb-1.5">Observação</label>
              <textarea value={form.observacao} rows={2}
                onChange={e => setForm(f => ({ ...f, observacao: e.target.value }))}
                className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 resize-none" />
            </div>
          </div>
        </div>
      </AppModal>

      {/* ── Encerrar Modal ────────────────────────────────────────────────── */}
      <AppModal
        open={encerrarId !== null}
        onClose={() => setEncerrarId(null)}
        title="Encerrar Ciclo"
        size="md"
        footer={
          <div className="flex justify-end gap-2">
            <button type="button" onClick={() => setEncerrarId(null)}
              className="px-4 py-2 text-sm font-medium text-slate-600 border border-slate-200 rounded-lg hover:bg-slate-50 transition">
              Cancelar
            </button>
            <button type="button" onClick={handleEncerrar} disabled={encerrarSaving}
              className="flex items-center gap-2 px-4 py-2 text-sm font-semibold text-white bg-amber-600 rounded-lg hover:bg-amber-700 shadow-sm transition disabled:opacity-50">
              {encerrarSaving && <div className="w-4 h-4 border-2 border-white border-t-transparent rounded-full animate-spin" />}
              Confirmar Encerramento
            </button>
          </div>
        }
      >
        <div className="space-y-4">
          {encerrarError && <div className="rounded-lg border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-600">{encerrarError}</div>}
          <div>
            <label className="block text-xs font-semibold text-slate-700 mb-1.5">Status Final *</label>
            <select value={encerrarForm.statusFinal} onChange={e => setEncerrarForm(f => ({ ...f, statusFinal: e.target.value }))}
              className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25">
              {STATUS_ENCERRAMENTO.map(s => <option key={s} value={s}>{s}</option>)}
            </select>
          </div>
          <div>
            <label className="block text-xs font-semibold text-slate-700 mb-1.5">Motivo *</label>
            <textarea value={encerrarForm.motivoEncerramento} rows={2}
              onChange={e => setEncerrarForm(f => ({ ...f, motivoEncerramento: e.target.value }))}
              placeholder="Descreva o motivo do encerramento..."
              className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 resize-none" />
          </div>
          {encerrarForm.statusFinal === 'DEVOLVIDO' && (
            <div>
              <label className="block text-xs font-semibold text-slate-700 mb-1.5">NF Devolução</label>
              <input type="text" value={encerrarForm.nf_devolucao} onChange={e => setEncerrarForm(f => ({ ...f, nf_devolucao: e.target.value }))}
                className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25" />
            </div>
          )}
        </div>
      </AppModal>

      {/* ── Detail Drawer ─────────────────────────────────────────────────── */}
      <AppDrawer open={detailId !== null} onClose={() => { setDetailId(null); setDetailItem(null); }}
        title="Detalhe do Ciclo" size="lg"
        footer={<button type="button" onClick={() => { setDetailId(null); setDetailItem(null); }}
          className="px-4 py-2 text-sm font-medium text-slate-600 border border-slate-200 rounded-lg hover:bg-slate-50 transition">Fechar</button>}>
        <div>
          {detailLoading ? (
            <SkeletonTable rows={4} columns={3} compact className="border-0 shadow-none" />
          ) : !detailItem ? (
            <p className="text-sm text-red-500 text-center py-8">Ciclo não encontrado.</p>
          ) : (
            <div className="space-y-4 text-sm">
              <div className="grid grid-cols-2 gap-4">
                <div><p className="text-xs text-slate-500">Código</p><p className="font-mono font-semibold">{detailItem.ciclo_codigo}</p></div>
                <div>
                  <p className="text-xs text-slate-500">Status / Situação</p>
                  <div className="flex gap-2 mt-1">
                    <span className={`inline-flex px-2 py-0.5 text-[11px] font-semibold rounded-full ${statusBadgeClass(detailItem.status)}`}>{detailItem.status}</span>
                    <span className={`inline-flex px-2 py-0.5 text-[11px] font-semibold rounded-full ${situacaoBadgeClass(detailItem.situacao)}`}>{detailItem.situacao}</span>
                  </div>
                </div>
                <div><p className="text-xs text-slate-500">Ativo</p><p className="font-medium">{detailItem.ativo_descricao}</p></div>
                <div><p className="text-xs text-slate-500">Cliente</p><p className="font-medium">{detailItem.cliente_razao_social ?? '—'}</p></div>
                <div><p className="text-xs text-slate-500">Contrato</p><p className="font-medium">{detailItem.numero_contrato ?? '—'}</p></div>
                <div><p className="text-xs text-slate-500">Monitoramento</p><p className="font-medium">{detailItem.monitoramento ?? '—'}</p></div>
                {(detailItem as any).localidade_nome && <div><p className="text-xs text-slate-500">Localidade</p><p className="font-medium">{(detailItem as any).localidade_nome}</p></div>}
                {detailItem.localizacao && !(detailItem as any).localidade_nome && <div className="col-span-2"><p className="text-xs text-slate-500">Localização (legado)</p><p className="font-medium">{detailItem.localizacao}</p></div>}
                {detailItem.troca_tecnica === 'SIM' && (
                  <div className="col-span-2">
                    <p className="text-xs text-slate-500">Troca Técnica</p>
                    <p className="font-medium">
                      Sim{(detailItem as any).ciclo_substituido_codigo ? ` — substitui ${(detailItem as any).ciclo_substituido_codigo}${(detailItem as any).ciclo_substituido_ativo_descricao ? ` (${(detailItem as any).ciclo_substituido_ativo_descricao})` : ''}` : ''}
                    </p>
                  </div>
                )}
                {detailItem.observacao && <div className="col-span-2"><p className="text-xs text-slate-500">Observação</p><p className="font-medium">{detailItem.observacao}</p></div>}
                {detailItem.valor_amortizacao != null && (
                  <div><p className="text-xs text-slate-500">Amortização</p><p className="font-medium">{formatBRLDisplay(detailItem.valor_amortizacao)}</p></div>
                )}
                {detailItem.saldo_residual != null && (
                  <div><p className="text-xs text-slate-500">Saldo Residual</p><p className="font-medium">{formatBRLDisplay(detailItem.saldo_residual)}</p></div>
                )}
              </div>
            </div>
          )}
        </div>
      </AppDrawer>
    </div>
  );
};
