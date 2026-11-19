import React, { useCallback, useEffect, useRef, useState } from 'react';
import { Pagination } from '../components/ui/Pagination';
import {
  Plus, Pencil, Trash2, Search,
  X, Check, StopCircle, ChevronDown, ChevronRight as ChevronRightIcon,
  Eye, HardDrive, Clock, FolderKanban, ArrowLeft, FileText,
  Database, MapPin, Box, UserCheck, Activity, BookOpen, FileX
} from 'lucide-react';
import { useNavigate, useParams } from 'react-router-dom';
import { useAuth } from '../context/AuthContext';
import { Toast } from '../components/ui/Toast';
import type { ToastType } from '../components/ui/Toast';
import { SearchableSelect } from '../components/SearchableSelect';
import { AppModal } from '../components/AppModal';
import { AppDrawer } from '../components/AppDrawer';
import { ConfirmDialog as AppConfirmDialog } from '../components/ConfirmDialog';
import type { SearchableSelectOption } from '../components/SearchableSelect';
import api from '../services/api';
import { baseInstaladaService } from '../services/baseInstaladaService';
import type { Ciclo, AtivoComCiclos, CreateCicloPayload, UpdateCicloPayload, EncerrarCicloPayload, TimelinePayload } from '../services/baseInstaladaService';
import { ativosService } from '../services/ativosService';
import type { Ativo } from '../services/ativosService';
import { clientesService } from '../services/clientesService';
import type { Cliente } from '../services/clientesService';
import { projetosService } from '../services/projetosService';
import type { Projeto } from '../services/projetosService';
import { contratosService } from '../services/contratosService';
import type { Contrato } from '../services/contratosService';
import { maskBRL, numberToBRL, parseBRL, formatBRLDisplay } from '../utils/masks';
import { SkeletonTimelineEntry } from '../components/ui/SkeletonKpiGrid';
import { SkeletonTable } from '../components/ui/SkeletonTable';
import {
  cicloStatusLabel,
  cicloStatusBadgeClass,
  cicloStatusDotColor,
  situacaoBadgeClass as situacaoBadgeHelper,
  getLocalNextTransitions,
} from '../utils/cicloStatusHelpers';
import { CicloActionsBar } from '../components/StatusTransitionModal';
import { FavoritePageButton } from '../components/FavoritePageButton';

// ─── Permission hook ──────────────────────────────────────────────────────────

type ToastVariant = ToastType['type'];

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

// ─── Constants ────────────────────────────────────────────────────────────────

const STATUSES = ['PENDENTE', 'EM_IMPLANTACAO', 'ATIVO', 'EM_PROCESSO_DEVOLUCAO', 'DEVOLVIDO', 'INATIVO', 'CANCELADO', 'ENCERRADO'];
const STATUS_OPERACIONAL_OPTIONS = ['', 'BACKUP', 'EM_MANUTENCAO', 'ALOCADO'];
const MOTIVO_MONITORAMENTO_OPTIONS = ['UBS', 'REDE', 'NAO_COMUNICAVEL', 'OUTRO'];
const STATUS_ENCERRAMENTO = ['DEVOLVIDO', 'INATIVO', 'CANCELADO'];

// ─── Helpers (delegated to shared helpers) ────────────────────────────────────

function statusBadgeClass(status: string): string { return cicloStatusBadgeClass(status); }
function situacaoBadgeClass(situacao: string): string { return situacaoBadgeHelper(situacao); }

// ─── Form state ───────────────────────────────────────────────────────────────

interface FormState {
  ativo_id: string;
  cliente_id: string;
  projeto_id: string;
  contrato_id: string;
  localidade_id: string;
  id_pricing: string;
  numero_serial_logico: string;
  status: string;
  status_operacional: string;
  monitoramento: string;
  motivo_monitoramento: string;
  nf_saida: string;
  nf_saida_serie: string;
  filial_saida_id: string;
  data_nf_saida: string;
  chave_acesso_nf_saida: string;
  observacao_fiscal: string;
  xml_nf: string;
  nf_devolucao: string;
  // NF de Devolução/Retorno (set via ConfirmarDevolucaoModal, read-only in form)
  nf_devolucao_numero: string;
  nf_devolucao_serie: string;
  nf_devolucao_data_emissao: string;
  nf_devolucao_chave_acesso: string;
  nf_devolucao_xml: string;
  nf_devolucao_observacao: string;
  troca_tecnica: string;
  ciclo_substituto_id: string;
  observacao: string;
  localizacao: string;
  valor_amortizacao: string;
  parcela_total: string;
  parcela_atual: string;
  saldo_residual: string;
}

const emptyForm: FormState = {
  ativo_id: '',
  cliente_id: '',
  projeto_id: '',
  contrato_id: '',
  localidade_id: '',
  id_pricing: '',
  numero_serial_logico: '',
  status: 'PENDENTE',
  status_operacional: '',
  monitoramento: 'NAO',
  motivo_monitoramento: 'UBS',
  nf_saida: '',
  nf_saida_serie: '',
  filial_saida_id: '',
  data_nf_saida: '',
  chave_acesso_nf_saida: '',
  observacao_fiscal: '',
  xml_nf: '',
  nf_devolucao: '',
  nf_devolucao_numero: '',
  nf_devolucao_serie: '',
  nf_devolucao_data_emissao: '',
  nf_devolucao_chave_acesso: '',
  nf_devolucao_xml: '',
  nf_devolucao_observacao: '',
  troca_tecnica: 'NAO',
  ciclo_substituto_id: '',
  observacao: '',
  localizacao: '',
  valor_amortizacao: '',
  parcela_total: '',
  parcela_atual: '',
  saldo_residual: '',
};

interface EncerrarForm {
  statusFinal: string;
  motivoEncerramento: string;
  observacao: string;
  nf_devolucao: string;
}

const emptyEncerrarForm: EncerrarForm = {
  statusFinal: 'DEVOLVIDO',
  motivoEncerramento: '',
  observacao: '',
  nf_devolucao: '',
};

// ─── Sub-components ───────────────────────────────────────────────────────────

// ─── Timeline types ───────────────────────────────────────────────────────────

interface TimelineState { loading: boolean; data: TimelinePayload | null; error: string | null; }

// ─── Timeline components ──────────────────────────────────────────────────────

function statusDotColor(status: string): string { return cicloStatusDotColor(status); }

const TIPO_DOT: Record<string, string> = {
  CRIACAO: 'bg-blue-500',
  ALTERACAO_STATUS: 'bg-amber-500',
  ENCERRAMENTO: 'bg-slate-500',
  CANCELAMENTO: 'bg-red-500',
  ALTERACAO_STATUS_OPERACIONAL: 'bg-purple-400',
  ALTERACAO_FINANCEIRA: 'bg-green-500',
  ALTERACAO_VINCULO: 'bg-indigo-400',
  ALTERACAO_MONITORAMENTO: 'bg-cyan-500',
  TROCA_TECNICA: 'bg-orange-400',
};

const TIPO_LABEL: Record<string, string> = {
  ALTERACAO_FINANCEIRA: 'Valores financeiros atualizados',
  ALTERACAO_STATUS_OPERACIONAL: 'Status operacional alterado',
  ALTERACAO_MONITORAMENTO: 'Monitoramento alterado',
  ALTERACAO_VINCULO: 'Vínculo atualizado',
  TROCA_TECNICA: 'Troca técnica registrada',
  ALTERACAO: 'Ciclo atualizado',
};

function fmtDt(iso: string | null | undefined): string {
  if (!iso) return '';
  return new Date(iso).toLocaleString('pt-BR', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' });
}

const TimelinePanel: React.FC<{ state: TimelineState }> = ({ state }) => {
  if (state.loading) {
    return <SkeletonTimelineEntry />;
  }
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

  // Build status history: correlate each period with the event that triggered it
  const periodos = resumo?.periodos_status ?? [];
  const durPorStatus = resumo?.duracao_por_status ?? [];
  const statusChanges = timeline.filter(e => e.tipo === 'ALTERACAO_STATUS');
  const criacaoEvt = timeline.find(e => e.tipo === 'CRIACAO');
  const encerramentoEvt = timeline.find(e => e.tipo === 'ENCERRAMENTO' || e.tipo === 'CANCELAMENTO');

  const statusHistory = periodos.map((periodo, idx) => {
    const trigEvent = idx === 0 ? criacaoEvt : (statusChanges[idx - 1] ?? null);
    return { periodo, duracao: durPorStatus[idx] ?? null, usuario: trigEvent?.usuario ?? null };
  });

  // Secondary events (non-status changes)
  const secondaryEvents = timeline.filter(e =>
    e.tipo !== 'CRIACAO' && e.tipo !== 'ALTERACAO_STATUS' &&
    e.tipo !== 'ENCERRAMENTO' && e.tipo !== 'CANCELAMENTO'
  );

  return (
    <div className="p-3 pb-4 space-y-4 bg-slate-50/40">
      {/* ── Status history ─────────────────────────────────────────────── */}
      {statusHistory.length > 0 && (
        <div>
          <p className="text-[9px] font-bold text-slate-400 uppercase tracking-[0.18em] mb-2.5 px-1">
            Histórico de Status
          </p>
          <div className="relative pl-4">
            {/* Vertical connector line */}
            <div className="absolute left-[0.4375rem] top-2 bottom-2 w-px bg-slate-200" />
            <div className="space-y-2">
              {/* Encerramento/Cancelamento — mais recente, fica no topo */}
              {encerramentoEvt && (
                <div className="relative flex gap-2.5">
                  <div className="absolute -left-[0.875rem] mt-1.5 w-2.5 h-2.5 rounded-full border-2 border-white bg-slate-500 z-10" />
                  <div className="flex-1 bg-white rounded-lg border border-slate-100 px-3 py-2.5 shadow-sm">
                    <div className="flex items-center justify-between gap-2">
                      <span className="text-xs font-semibold text-slate-700">{encerramentoEvt.titulo}</span>
                      <span className="text-[10px] text-slate-400">{fmtDt(encerramentoEvt.data_hora)}</span>
                    </div>
                    {encerramentoEvt.metadados?.motivo && (
                      <p className="text-[11px] text-slate-500 mt-0.5">Motivo: {encerramentoEvt.metadados.motivo}</p>
                    )}
                    {encerramentoEvt.usuario && encerramentoEvt.usuario !== 'Sistema' && (
                      <p className="text-[10px] text-slate-400 mt-0.5">por {encerramentoEvt.usuario}</p>
                    )}
                  </div>
                </div>
              )}
              {[...statusHistory].reverse().map(({ periodo, duracao, usuario }, idx) => (
                <div key={idx} className="relative flex gap-2.5">
                  {/* Dot */}
                  <div className={`absolute -left-[0.875rem] mt-1.5 w-2.5 h-2.5 rounded-full border-2 border-white z-10 ${statusDotColor(periodo.status)}`} />
                  {/* Card */}
                  <div className={`flex-1 bg-white rounded-lg border px-3 py-2.5 shadow-sm ${periodo.vigente ? 'border-primary/30 bg-primary/5' : 'border-slate-100'}`}>
                    <div className="flex items-center justify-between gap-2 mb-1.5">
                      <span className={`inline-flex px-2 py-0.5 text-[10px] font-bold rounded-full ${statusBadgeClass(periodo.status)}`}>
                        {periodo.status}
                      </span>
                      {periodo.vigente && (
                        <span className="text-[10px] font-bold text-primary">● Vigente</span>
                      )}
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
                      {duracao && (
                        <span>⏱ {duracao.duracao.texto}{periodo.vigente ? ' em andamento' : ''}</span>
                      )}
                      {usuario && usuario !== 'Sistema' && (
                        <span>por {usuario}</span>
                      )}
                    </div>
                  </div>
                </div>
              ))}
            </div>
          </div>
        </div>
      )}

      {/* ── Secondary events (financial, monitoring, etc.) ──────────── */}
      {secondaryEvents.length > 0 && (
        <div>
          <p className="text-[9px] font-bold text-slate-400 uppercase tracking-[0.18em] mb-2 px-1">
            Outras Alterações
          </p>
          <div className="space-y-1.5">
            {secondaryEvents.map(ev => (
              <div key={ev.id} className="flex items-start gap-2 bg-white rounded-lg border border-slate-100 px-3 py-2 shadow-sm">
                <div className={`flex-shrink-0 w-2 h-2 rounded-full mt-1 ${TIPO_DOT[ev.tipo] ?? 'bg-gray-300'}`} />
                <div className="flex-1 min-w-0">
                  <div className="flex items-center justify-between gap-2">
                    <p className="text-xs font-semibold text-slate-700">
                      {TIPO_LABEL[ev.tipo] ?? ev.titulo}
                    </p>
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

// ─── Main Component ───────────────────────────────────────────────────────────

export const BaseInstalada: React.FC = () => {
  const { activeBU } = useAuth();
  const perm = useModulePermission('base_instalada');
  const { projectId } = useParams<{ projectId?: string }>();
  const navigate = useNavigate();

  // List state
  const [grupos, setGrupos] = useState<AtivoComCiclos[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const pageSize = 15;
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  // Timeline state per ciclo
  const [timelines, setTimelines] = useState<Map<number, TimelineState>>(new Map());

  // Filters — searchInput é o que o usuário digita; search é o que está aplicado na API
  const [searchInput, setSearchInput] = useState('');
  const [search, setSearch] = useState('');
  const searchInputRef = useRef<HTMLInputElement>(null);
  const [filterStatus, setFilterStatus] = useState('');
  const [filterSituacao, setFilterSituacao] = useState('');
  const [filterClienteId, setFilterClienteId] = useState('');
  const [filterProjetoId, setFilterProjetoId] = useState(() => projectId ?? '');
  const [filterContratoId, setFilterContratoId] = useState('');
  const [filterLocalidadeId, setFilterLocalidadeId] = useState('');
  const [filterAtivoId, setFilterAtivoId] = useState('');
  const [filterDataInicio, setFilterDataInicio] = useState('');
  const [filterDataFim, setFilterDataFim] = useState('');

  // Combo data — form
  const [ativos, setAtivos] = useState<Ativo[]>([]);
  const [clientes, setClientes] = useState<Cliente[]>([]);
  const [filteredProjetos, setFilteredProjetos] = useState<any[]>([]);
  const [filteredContratos, setFilteredContratos] = useState<any[]>([]);
  const [filteredLocalidades, setFilteredLocalidades] = useState<any[]>([]);
  const [filiaisLookup, setFiliaisLookup] = useState<SearchableSelectOption[]>([]);
  const [loadingFormProjetos, setLoadingFormProjetos] = useState(false);
  const [loadingFormContratos, setLoadingFormContratos] = useState(false);

  // Combo data — filter bar (separate from form)
  const [filterClientes, setFilterClientes] = useState<SearchableSelectOption[]>([]);
  const [filterProjetos, setFilterProjetos] = useState<SearchableSelectOption[]>([]);
  const [filterContratos, setFilterContratos] = useState<SearchableSelectOption[]>([]);
  const [filterLocalidades, setFilterLocalidades] = useState<SearchableSelectOption[]>([]);
  const [loadingFilterProjetos, setLoadingFilterProjetos] = useState(false);
  const [loadingFilterContratos, setLoadingFilterContratos] = useState(false);

  // Modal create/edit
  const [modalOpen, setModalOpen] = useState(false);
  const [editingId, setEditingId] = useState<number | null>(null);
  const [form, setForm] = useState<FormState>(emptyForm);
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const [loadingDanfe, setLoadingDanfe] = useState(false);
  const [parsingXml, setParsingXml] = useState(false);

  // Modal encerrar
  const [encerrarId, setEncerrarId] = useState<number | null>(null);
  const [encerrarForm, setEncerrarForm] = useState<EncerrarForm>(emptyEncerrarForm);
  const [encerrarError, setEncerrarError] = useState<string | null>(null);
  const [encerrarSaving, setEncerrarSaving] = useState(false);

  // Confirm delete
  const [confirmId, setConfirmId] = useState<number | null>(null);
  const [confirmName, setConfirmName] = useState('');

  // Detail
  const [detailId, setDetailId] = useState<number | null>(null);
  const [detailItem, setDetailItem] = useState<Ciclo | null>(null);
  const [detailLoading, setDetailLoading] = useState(false);

  // Ciclo substituído — inline async search
  const [cicloSubstSearch, setCicloSubstSearch] = useState('');
  const [cicloSubstResults, setCicloSubstResults] = useState<any[]>([]);
  const [cicloSubstLoading, setCicloSubstLoading] = useState(false);
  const [selectedCicloSubst, setSelectedCicloSubst] = useState<any>(null);
  const cicloSubstTimerRef = useRef<ReturnType<typeof setTimeout> | null>(null);

  // Master-detail layout
  const [selectedAtivoId, setSelectedAtivoId] = useState<number | null>(null);
  const [detailTab, setDetailTab] = useState<'overview' | 'ciclos' | 'historico' | 'documentos' | 'financeiro'>('overview');
  const [showAdvancedFilters, setShowAdvancedFilters] = useState(false);
  const [loadingDanfeDirect, setLoadingDanfeDirect] = useState<number | null>(null);

  // Toasts
  const [toasts, setToasts] = useState<ToastType[]>([]);
  const addToast = useCallback((type: ToastVariant, message: string) => {
    const id = `${Date.now()}-${Math.random()}`;
    setToasts(prev => [...prev, { id, type, message }]);
  }, []);
  const removeToast = useCallback((id: string) => {
    setToasts(prev => prev.filter(t => t.id !== id));
  }, []);

  const buId = activeBU?.business_unit_id;

  // ── Load combos ──────────────────────────────────────────────────────────

  const loadAtivos = useCallback(async () => {
    if (!buId) return;
    try {
      const res = await ativosService.list({ status: 'ATIVO', pageSize: 200 });
      setAtivos(res.data?.data?.data ?? []);
    } catch { setAtivos([]); }
  }, [buId]);

  const loadClientes = useCallback(async () => {
    if (!buId) return;
    try {
      const res = await clientesService.list({ status: 'ATIVO', pageSize: 200 });
      setClientes(res.data?.data?.data ?? []);
    } catch { setClientes([]); }
  }, [buId]);

  const loadProjetos = useCallback(async () => {
    if (!buId) return;
    try {
      const res = await projetosService.list({ status: 'ATIVO', pageSize: 200 });
      const all = res.data?.data?.data ?? [];
      setFilteredProjetos(all);
    } catch { setFilteredProjetos([]); }
  }, [buId]);

  // ── Load grouped list ─────────────────────────────────────────────────────

  const loadGrupos = useCallback(async () => {
    if (!buId) return;
    setLoading(true);
    setError(null);
    try {
      const res = await baseInstaladaService.listPorAtivo({
        page,
        pageSize,
        search: search || undefined,
        status: filterStatus || undefined,
        situacao: filterSituacao || undefined,
        cliente_id: filterClienteId ? Number(filterClienteId) : undefined,
        projeto_id: filterProjetoId ? Number(filterProjetoId) : undefined,
        contrato_id:   filterContratoId   ? Number(filterContratoId)   : undefined,
        localidade_id: filterLocalidadeId ? Number(filterLocalidadeId) : undefined,
        ativo_id:      filterAtivoId      ? Number(filterAtivoId)      : undefined,
        data_inicio: filterDataInicio || undefined,
        data_fim: filterDataFim || undefined,
      });
      const result = (res.data as any)?.data;
      setGrupos(result?.data ?? []);
      setTotal(result?.total ?? 0);
    } catch {
      setError('Erro ao carregar base instalada.');
    } finally {
      setLoading(false);
    }
  }, [buId, page, search, filterStatus, filterSituacao, filterClienteId, filterProjetoId, filterContratoId, filterLocalidadeId, filterAtivoId, filterDataInicio, filterDataFim]);

  useEffect(() => { setPage(1); },
    [buId, search, filterStatus, filterSituacao, filterClienteId, filterProjetoId, filterContratoId, filterLocalidadeId, filterAtivoId, filterDataInicio, filterDataFim]);

  useEffect(() => { loadGrupos(); }, [loadGrupos]);

  useEffect(() => {
    loadAtivos();
    loadClientes();
    loadProjetos();
  }, [loadAtivos, loadClientes, loadProjetos]);

  // ── Limpar filtros ao TROCAR BU (não no mount inicial) ───────────────────
  // Ao trocar BU, seleções de outra BU são inválidas e devem ser limpas.
  // Usamos useRef para não executar na montagem inicial.
  const prevBuIdRef = React.useRef<number | undefined>(undefined);
  useEffect(() => {
    if (prevBuIdRef.current === undefined) {
      // Primeiro mount — apenas registra o buId atual sem limpar nada
      prevBuIdRef.current = buId;
      return;
    }
    if (prevBuIdRef.current === buId) return; // mesma BU
    prevBuIdRef.current = buId;

    // BU realmente mudou — limpa seleções incompatíveis
    setFilterClienteId('');
    setFilterProjetoId('');
    setFilterContratoId('');
    setFilterLocalidadeId('');
    setFilterAtivoId('');
    setFilterDataInicio('');
    setFilterDataFim('');
    setSearchInput('');
    setSearch('');
    setFilterClientes([]);
    setFilterProjetos([]);
    setFilterContratos([]);
    setTimelines(new Map());
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [buId]);

  // ── Load filter combos ────────────────────────────────────────────────────

  // Load clientes for filter bar
  useEffect(() => {
    if (!buId) return;
    clientesService.list({ status: 'ATIVO', pageSize: 200 }).then(res => {
      const items = res.data?.data?.data ?? [];
      setFilterClientes(items.map((c: Cliente) => ({ value: String(c.id), label: c.razao_social })));
    }).catch(() => setFilterClientes([]));
  }, [buId]);

  // Cascade: filterClienteId → filter projetos
  useEffect(() => {
    if (!buId) {
      setFilterProjetos([]);
      return;
    }
    setLoadingFilterProjetos(true);
    const load = filterClienteId
      ? clientesService.listProjetos(Number(filterClienteId)).then(res => {
          const items = res.data?.data ?? [];
          return items.map((p: any) => ({ value: String(p.projeto_id ?? p.id), label: `${p.codigo_projeto} — ${p.nome_projeto}` }));
        })
      : projetosService.list({ status: 'ATIVO', pageSize: 200 }).then(res => {
          const items = res.data?.data?.data ?? [];
          return items.map((p: Projeto) => ({ value: String(p.id), label: `${p.codigo_projeto} — ${p.nome_projeto}` }));
        });

    load.then(opts => {
      setFilterProjetos(opts);
      // Clear selected projeto if not in new list
      if (filterProjetoId && !opts.some(o => o.value === filterProjetoId)) {
        setFilterProjetoId('');
        setFilterContratoId('');
      }
    }).catch(() => setFilterProjetos([]))
      .finally(() => setLoadingFilterProjetos(false));
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [buId, filterClienteId]);

  // Cascade: filterProjetoId → filter contratos
  useEffect(() => {
    if (!buId) {
      setFilterContratos([]);
      return;
    }
    setLoadingFilterContratos(true);
    const params: { pageSize: number; status: string; projeto_id?: number } = { pageSize: 200, status: 'ATIVO' };
    if (filterProjetoId) params.projeto_id = Number(filterProjetoId);
    contratosService.list(params).then(res => {
      const items = res.data?.data?.data ?? [];
      setFilterContratos(items.map((c: Contrato) => ({ value: String(c.id), label: c.numero_contrato })));
      if (filterContratoId && !items.some((c: Contrato) => String(c.id) === filterContratoId)) {
        setFilterContratoId('');
      }
    }).catch(() => setFilterContratos([]))
      .finally(() => setLoadingFilterContratos(false));
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [buId, filterProjetoId]);

  // Cascade: filterClienteId → filter localidades
  useEffect(() => {
    if (!buId || !filterClienteId) {
      setFilterLocalidades([]);
      setFilterLocalidadeId('');
      return;
    }
    api.get('/v1/lookups/localidades', { params: { cliente_id: Number(filterClienteId) } })
      .then(res => {
        const items = res.data?.data ?? [];
        setFilterLocalidades(items.map((l: any) => ({ value: String(l.id), label: l.label })));
        if (filterLocalidadeId && !items.some((l: any) => String(l.id) === filterLocalidadeId)) {
          setFilterLocalidadeId('');
        }
      })
      .catch(() => setFilterLocalidades([]));
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [buId, filterClienteId]);

  // ── Search handler ────────────────────────────────────────────────────────

  const handleSearch = useCallback(() => {
    setSearch(searchInput);
  }, [searchInput]);

  const toggleTimeline = useCallback(async (cicloId: number) => {
    const existing = timelines.get(cicloId);
    if (existing) {
      setTimelines(prev => { const m = new Map(prev); m.delete(cicloId); return m; });
      return;
    }
    setTimelines(prev => new Map(prev).set(cicloId, { loading: true, data: null, error: null }));
    try {
      const res = await baseInstaladaService.getTimeline(cicloId);
      const data = (res.data as any)?.data ?? res.data ?? null;
      setTimelines(prev => {
        if (!prev.has(cicloId)) return prev;
        return new Map(prev).set(cicloId, { loading: false, data, error: null });
      });
    } catch (err: any) {
      setTimelines(prev => {
        if (!prev.has(cicloId)) return prev;
        return new Map(prev).set(cicloId, { loading: false, data: null, error: err?.response?.data?.error || 'Erro ao carregar timeline.' });
      });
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
        const data = (res.data as any)?.data ?? res.data ?? null;
        setTimelines(prev => new Map(prev).set(ciclo.id, { loading: false, data, error: null }));
      } catch (err: any) {
        setTimelines(prev => new Map(prev).set(ciclo.id, { loading: false, data: null, error: err?.response?.data?.error || 'Erro ao carregar timeline.' }));
      }
    }));
  }, [timelines]);

  // ── Form helpers ──────────────────────────────────────────────────────────

  useEffect(() => {
    if (!form.cliente_id || !buId) {
      setFilteredProjetos([]);
      setFilteredContratos([]);
      setFilteredLocalidades([]);
      return;
    }
    let cancelled = false;
    setFilteredProjetos([]);
    setFilteredContratos([]);
    setFilteredLocalidades([]);
    setLoadingFormProjetos(true);
    clientesService.listProjetos(Number(form.cliente_id))
      .then(res => { if (!cancelled) setFilteredProjetos(res.data?.data ?? []); })
      .catch(() => { if (!cancelled) setFilteredProjetos([]); })
      .finally(() => { if (!cancelled) setLoadingFormProjetos(false); });
    // Load localidades for this client
    api.get('/v1/lookups/localidades', { params: { cliente_id: Number(form.cliente_id) } })
      .then(res => { if (!cancelled) setFilteredLocalidades(res.data?.data ?? []); })
      .catch(() => { if (!cancelled) setFilteredLocalidades([]); });
    return () => { cancelled = true; };
  }, [form.cliente_id, buId]);

  useEffect(() => {
    if (!form.cliente_id || !form.projeto_id || !buId) {
      setFilteredContratos([]);
      return;
    }
    let cancelled = false;
    setFilteredContratos([]);
    setLoadingFormContratos(true);
    clientesService.listContratos(Number(form.cliente_id), Number(form.projeto_id))
      .then(res => { if (!cancelled) setFilteredContratos(res.data?.data ?? []); })
      .catch(() => { if (!cancelled) setFilteredContratos([]); })
      .finally(() => { if (!cancelled) setLoadingFormContratos(false); });
    return () => { cancelled = true; };
  }, [form.cliente_id, form.projeto_id, buId]);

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

  const openCreate = (prefilledAtivoId?: number) => {
    setEditingId(null);
    setForm(prefilledAtivoId ? { ...emptyForm, ativo_id: String(prefilledAtivoId) } : emptyForm);
    setFormError(null);
    setCicloSubstSearch('');
    setCicloSubstResults([]);
    setSelectedCicloSubst(null);
    setModalOpen(true);
  };

  const openEdit = (item: Ciclo) => {
    setEditingId(item.id);
    setForm({
      ativo_id: String(item.ativo_id),
      cliente_id: item.cliente_id ? String(item.cliente_id) : '',
      projeto_id: item.projeto_id ? String(item.projeto_id) : '',
      contrato_id:   item.contrato_id   ? String(item.contrato_id)   : '',
      localidade_id: item.localidade_id ? String(item.localidade_id) : '',
      id_pricing: item.id_pricing ?? '',
      numero_serial_logico: item.numero_serial_logico ?? '',
      status: item.status,
      status_operacional: item.status_operacional ?? '',
      monitoramento: item.monitoramento,
      motivo_monitoramento: item.motivo_monitoramento ?? 'UBS',
      nf_saida: item.nf_saida ?? '',
      nf_saida_serie: item.nf_saida_serie ?? '',
      filial_saida_id: item.filial_saida_id ? String(item.filial_saida_id) : '',
      data_nf_saida: item.data_nf_saida ?? '',
      chave_acesso_nf_saida: item.chave_acesso_nf_saida ?? '',
      observacao_fiscal: item.observacao_fiscal ?? '',
      xml_nf: item.xml_nf ?? '',
      nf_devolucao: item.nf_devolucao ?? '',
      nf_devolucao_numero: item.nf_devolucao_numero ?? '',
      nf_devolucao_serie: item.nf_devolucao_serie ?? '',
      nf_devolucao_data_emissao: item.nf_devolucao_data_emissao ?? '',
      nf_devolucao_chave_acesso: item.nf_devolucao_chave_acesso ?? '',
      nf_devolucao_xml: item.nf_devolucao_xml ?? '',
      nf_devolucao_observacao: item.nf_devolucao_observacao ?? '',
      troca_tecnica: item.troca_tecnica,
      ciclo_substituto_id: item.ciclo_substituto_id ? String(item.ciclo_substituto_id) : '',
      observacao: item.observacao ?? '',
      localizacao: item.localizacao ?? '',
      valor_amortizacao: numberToBRL(item.valor_amortizacao),
      parcela_total: item.parcela_total != null ? String(item.parcela_total) : '',
      parcela_atual: item.parcela_atual != null ? String(item.parcela_atual) : '',
      saldo_residual: numberToBRL(item.saldo_residual),
    });
    // Restore ciclo substituído display from loaded data
    if (item.ciclo_substituto_id) {
      setCicloSubstSearch(`ID: ${item.ciclo_substituto_id}`);
      setSelectedCicloSubst({ id: item.ciclo_substituto_id, label: `ID: ${item.ciclo_substituto_id}`, meta: {} });
    } else {
      setCicloSubstSearch('');
      setSelectedCicloSubst(null);
    }
    setCicloSubstResults([]);
    setFormError(null);
    setModalOpen(true);
  };

  const closeModal = () => {
    setModalOpen(false);
    setEditingId(null);
    setForm(emptyForm);
    setFormError(null);
    setCicloSubstSearch('');
    setCicloSubstResults([]);
    setSelectedCicloSubst(null);
  };

  const searchCiclosSubst = useCallback(async (term: string) => {
    if (!term.trim() || term.length < 2) { setCicloSubstResults([]); return; }
    setCicloSubstLoading(true);
    try {
      const resp = await api.get('/v1/lookups/ciclos-substituiveis', { params: { search: term, pageSize: 10 } });
      setCicloSubstResults(resp.data?.data ?? []);
    } catch { setCicloSubstResults([]); }
    finally { setCicloSubstLoading(false); }
  }, []);

  const debouncedCicloSubstSearch = useCallback((term: string) => {
    if (cicloSubstTimerRef.current) clearTimeout(cicloSubstTimerRef.current);
    cicloSubstTimerRef.current = setTimeout(() => searchCiclosSubst(term), 300);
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

  const handleSave = async () => {
    if (!form.ativo_id) { setFormError('Ativo é obrigatório.'); return; }
    if (form.monitoramento === 'NAO' && !form.motivo_monitoramento) {
      setFormError('Motivo de monitoramento é obrigatório quando monitoramento = NAO.');
      return;
    }

    setSaving(true);
    setFormError(null);
    try {
      if (editingId) {
        const payload: UpdateCicloPayload = {
          status: form.status,
          status_operacional: form.status_operacional || null,
          monitoramento: form.monitoramento,
          motivo_monitoramento: form.monitoramento === 'NAO' ? form.motivo_monitoramento : null,
          nf_saida: form.nf_saida || null,
          nf_saida_serie: form.nf_saida_serie || null,
          filial_saida_id: form.filial_saida_id ? Number(form.filial_saida_id) : null,
          data_nf_saida: form.data_nf_saida || null,
          chave_acesso_nf_saida: form.chave_acesso_nf_saida || null,
          observacao_fiscal: form.observacao_fiscal || null,
          xml_nf: form.xml_nf || null,
          nf_devolucao: form.nf_devolucao || null,
          troca_tecnica: form.troca_tecnica,
          ciclo_substituto_id: form.troca_tecnica === 'SIM' && form.ciclo_substituto_id ? Number(form.ciclo_substituto_id) : null,
          observacao: form.observacao || null,
          localizacao: form.localizacao || null,
          valor_amortizacao: parseBRL(form.valor_amortizacao),
          parcela_total: form.parcela_total ? Number(form.parcela_total) : null,
          parcela_atual: form.parcela_atual ? Number(form.parcela_atual) : null,
          saldo_residual: parseBRL(form.saldo_residual),
          cliente_id:    form.cliente_id    ? Number(form.cliente_id)    : undefined,
          projeto_id:    form.projeto_id    ? Number(form.projeto_id)    : undefined,
          contrato_id:   form.contrato_id   ? Number(form.contrato_id)   : undefined,
          localidade_id: form.localidade_id ? Number(form.localidade_id) : null,
        };
        await baseInstaladaService.update(editingId, payload);
        addToast('success', 'Ciclo atualizado com sucesso.');
      } else {
        const payload: CreateCicloPayload = {
          ativo_id:      Number(form.ativo_id),
          cliente_id:    form.cliente_id    ? Number(form.cliente_id)    : undefined,
          projeto_id:    form.projeto_id    ? Number(form.projeto_id)    : undefined,
          contrato_id:   form.contrato_id   ? Number(form.contrato_id)   : undefined,
          localidade_id: form.localidade_id ? Number(form.localidade_id) : undefined,
          id_pricing: form.id_pricing || undefined,
          numero_serial_logico: form.numero_serial_logico || undefined,
          status: form.status,
          status_operacional: form.status_operacional || undefined,
          monitoramento: form.monitoramento,
          motivo_monitoramento: form.monitoramento === 'NAO' ? form.motivo_monitoramento : undefined,
          nf_saida: form.nf_saida || undefined,
          nf_saida_serie: form.nf_saida_serie || undefined,
          filial_saida_id: form.filial_saida_id ? Number(form.filial_saida_id) : undefined,
          data_nf_saida: form.data_nf_saida || undefined,
          chave_acesso_nf_saida: form.chave_acesso_nf_saida || undefined,
          observacao_fiscal: form.observacao_fiscal || undefined,
          xml_nf: form.xml_nf || undefined,
          nf_devolucao: form.nf_devolucao || undefined,
          troca_tecnica: form.troca_tecnica,
          ciclo_substituto_id: form.troca_tecnica === 'SIM' && form.ciclo_substituto_id ? Number(form.ciclo_substituto_id) : undefined,
          observacao: form.observacao || undefined,
          localizacao: form.localizacao || undefined,
          valor_amortizacao: parseBRL(form.valor_amortizacao) ?? undefined,
          parcela_total: form.parcela_total ? Number(form.parcela_total) : undefined,
          parcela_atual: form.parcela_atual ? Number(form.parcela_atual) : undefined,
          saldo_residual: parseBRL(form.saldo_residual) ?? undefined,
        };
        await baseInstaladaService.create(payload);
        addToast('success', 'Ciclo criado com sucesso.');
      }
      closeModal();
      loadGrupos();
    } catch (err: any) {
      setFormError(err?.response?.data?.error || 'Erro ao salvar ciclo.');
    } finally {
      setSaving(false);
    }
  };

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

  // ── Encerrar ──────────────────────────────────────────────────────────────

  const openEncerrar = (item: Ciclo) => {
    setEncerrarId(item.id);
    setEncerrarForm(emptyEncerrarForm);
    setEncerrarError(null);
  };

  const closeEncerrar = () => {
    setEncerrarId(null);
    setEncerrarForm(emptyEncerrarForm);
    setEncerrarError(null);
  };

  const handleEncerrar = async () => {
    if (!encerrarId) return;
    if (!encerrarForm.motivoEncerramento.trim()) {
      setEncerrarError('Motivo de encerramento é obrigatório.');
      return;
    }

    setEncerrarSaving(true);
    setEncerrarError(null);
    try {
      const payload: EncerrarCicloPayload = {
        statusFinal: encerrarForm.statusFinal,
        motivoEncerramento: encerrarForm.motivoEncerramento.trim(),
        observacao: encerrarForm.observacao || undefined,
        nf_devolucao: encerrarForm.nf_devolucao || undefined,
      };
      await baseInstaladaService.encerrar(encerrarId, payload);
      addToast('success', 'Ciclo encerrado com sucesso.');
      closeEncerrar();
      loadGrupos();
    } catch (err: any) {
      setEncerrarError(err?.response?.data?.error || 'Erro ao encerrar ciclo.');
    } finally {
      setEncerrarSaving(false);
    }
  };

  // ── Delete ────────────────────────────────────────────────────────────────

  const handleDelete = (item: Ciclo) => {
    setConfirmId(item.id);
    setConfirmName(item.ciclo_codigo);
  };

  const confirmDelete = async () => {
    if (!confirmId) return;
    try {
      await baseInstaladaService.delete(confirmId);
      addToast('success', 'Ciclo cancelado com sucesso.');
      loadGrupos();
    } catch (err: any) {
      addToast('error', err?.response?.data?.error || 'Erro ao cancelar ciclo.');
    } finally {
      setConfirmId(null);
      setConfirmName('');
    }
  };

  // ── Detail ────────────────────────────────────────────────────────────────

  const openDetail = async (id: number) => {
    setDetailId(id);
    setDetailLoading(true);
    setDetailItem(null);
    try {
      const res = await baseInstaladaService.getById(id);
      setDetailItem(res.data?.data ?? null);
    } catch {
      setDetailItem(null);
    } finally {
      setDetailLoading(false);
    }
  };

  const closeDetail = () => {
    setDetailId(null);
    setDetailItem(null);
  };

  const totalPages = Math.max(1, Math.ceil(total / pageSize));

  const selectedGrupo = grupos.find(g => g.ativo_id === selectedAtivoId) ?? null;
  const currentCiclo = selectedGrupo?.ciclos.find(c => c.situacao === 'ATIVO') ?? selectedGrupo?.ciclos[0] ?? null;

  const viewDanfeDirect = async (cicloId: number) => {
    setLoadingDanfeDirect(cicloId);
    try {
      const res = await baseInstaladaService.getDanfe(cicloId);
      const blob = new Blob([res.data], { type: 'application/pdf' });
      const url = URL.createObjectURL(blob);
      window.open(url, '_blank');
    } catch (err: any) {
      addToast('error', err?.response?.data?.message || 'Erro ao gerar DANFE.');
    } finally {
      setLoadingDanfeDirect(null);
    }
  };

  if (!buId) {
    return (
      <div className="rounded-2xl border border-dashed border-border bg-secondary/50 px-6 py-10 text-center">
        <p className="text-sm font-semibold text-foreground">Nenhuma Business Unit ativa</p>
        <p className="mt-2 text-sm text-muted-foreground">
          Selecione uma BU no menu superior para acessar o módulo de Base Instalada.
        </p>
      </div>
    );
  }

  return (
    <div className="-m-6 lg:-m-8 flex overflow-hidden" style={{ height: 'calc(100vh - 4rem)' }}>

      {/* ── Portals / Overlays ─────────────────────────────────────────────────── */}

      {/* Toasts */}
      <div className="fixed top-4 right-4 z-50 space-y-2 min-w-[300px]">
        {toasts.map(t => <Toast key={t.id} toast={t} onClose={removeToast} />)}
      </div>

      {/* Confirm cancel */}
      <AppConfirmDialog
        open={confirmId !== null}
        title="Cancelar ciclo"
        message={`Deseja cancelar o ciclo "${confirmName}"? Esta ação não pode ser desfeita.`}
        onConfirm={confirmDelete}
        onCancel={() => { setConfirmId(null); setConfirmName(''); }}
      />

      {/* ── LEFT PANEL ────────────────────────────────────────────────────────── */}
      <div className="w-80 xl:w-96 flex-shrink-0 flex flex-col border-r border-border bg-white overflow-hidden">

        {/* Panel Header */}
        <div className="px-4 pt-4 pb-3 border-b border-border flex-shrink-0">
          {projectId && (
            <button
              type="button"
              onClick={() => navigate('/base-instalada')}
              className="inline-flex items-center gap-1.5 text-xs font-semibold text-muted-foreground hover:text-foreground transition-colors mb-2"
            >
              <ArrowLeft className="w-3.5 h-3.5" />
              Voltar para Projetos
            </button>
          )}
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-1.5">
              <Database className="w-4 h-4 text-primary" />
              <h1 className="text-sm font-bold text-foreground">Base Instalada</h1>
              <FavoritePageButton
                moduleName="base_instalada"
                favoriteKey="base-instalada"
                label="Base Instalada"
                route="/base-instalada"
                icon="database"
              />
            </div>
            {perm.canCreate && (
              <button
                type="button"
                onClick={() => openCreate()}
                title="Novo Ciclo"
                className="flex items-center gap-1 px-2.5 py-1.5 text-xs font-semibold text-white bg-primary rounded-lg hover:bg-primary/90 transition"
              >
                <Plus className="w-3.5 h-3.5" />
                Novo
              </button>
            )}
          </div>

          {/* Search */}
          <div className="mt-3 flex gap-1.5">
            <div className="relative flex-1">
              <Search className="absolute left-2.5 top-1/2 -translate-y-1/2 w-3.5 h-3.5 text-slate-400" />
              <input
                ref={searchInputRef}
                type="text"
                placeholder="Buscar ciclo, ativo, serial..."
                value={searchInput}
                onChange={e => setSearchInput(e.target.value)}
                onKeyDown={e => { if (e.key === 'Enter') handleSearch(); }}
                className="w-full pl-8 pr-3 py-2 text-xs border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400"
              />
            </div>
            <button
              type="button"
              aria-label="Pesquisar"
              onClick={handleSearch}
              className="px-2.5 py-2 text-xs font-semibold text-white bg-primary rounded-lg hover:bg-primary/90 transition"
            >
              <Search className="w-3.5 h-3.5" />
            </button>
            {(search || searchInput) && (
              <button
                type="button"
                onClick={() => { setSearchInput(''); setSearch(''); }}
                className="px-2 py-2 text-slate-400 border border-slate-200 rounded-lg hover:bg-slate-50 transition"
                title="Limpar pesquisa"
              >
                <X className="w-3.5 h-3.5" />
              </button>
            )}
          </div>
        </div>

        {/* Status chips */}
        <div className="px-3 py-2 border-b border-border flex-shrink-0 flex flex-wrap gap-1">
          <button
            type="button"
            onClick={() => setFilterStatus('')}
            className={`px-2 py-0.5 rounded-full text-[10px] font-semibold transition ${
              filterStatus === '' ? 'bg-primary text-white' : 'bg-slate-100 text-slate-500 hover:bg-slate-200'
            }`}
          >
            Todos
          </button>
          {STATUSES.map(s => (
            <button
              key={s}
              type="button"
              onClick={() => setFilterStatus(filterStatus === s ? '' : s)}
              className={`px-2 py-0.5 rounded-full text-[10px] font-semibold transition ${
                filterStatus === s ? 'bg-primary text-white' : 'bg-slate-100 text-slate-500 hover:bg-slate-200'
              }`}
            >
              {cicloStatusLabel(s)}
            </button>
          ))}
        </div>

        {/* Advanced filters */}
        <div className="px-4 py-1.5 border-b border-border flex-shrink-0">
          <button
            type="button"
            onClick={() => setShowAdvancedFilters(!showAdvancedFilters)}
            className="flex items-center gap-1 text-[11px] font-medium text-primary hover:text-primary/80 transition"
          >
            <ChevronDown className={`w-3.5 h-3.5 transition-transform duration-200 ${showAdvancedFilters ? '' : '-rotate-90'}`} />
            Filtros avançados
          </button>
          {showAdvancedFilters && (
            <div className="mt-2 space-y-2 pb-1">
              <select value={filterSituacao} onChange={e => setFilterSituacao(e.target.value)}
                className="w-full px-2.5 py-1.5 text-xs border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 text-slate-700">
                <option value="">Todas as situações</option>
                <option value="ATIVO">ATIVO</option>
                <option value="ENCERRADO">ENCERRADO</option>
              </select>
              <SearchableSelect
                options={filterClientes}
                value={filterClienteId}
                onChange={setFilterClienteId}
                placeholder="Todos os clientes"
                emptyLabel="Todos os clientes"
              />
              <SearchableSelect
                options={filterProjetos}
                value={filterProjetoId}
                onChange={setFilterProjetoId}
                placeholder={filterClienteId ? 'Projetos do cliente' : 'Todos os projetos'}
                emptyLabel="Todos os projetos"
                loading={loadingFilterProjetos}
              />
              <SearchableSelect
                options={filterContratos}
                value={filterContratoId}
                onChange={setFilterContratoId}
                placeholder="Todos os contratos"
                emptyLabel="Todos os contratos"
                loading={loadingFilterContratos}
              />
              {filterClienteId && (
                <SearchableSelect
                  options={filterLocalidades}
                  value={filterLocalidadeId}
                  onChange={setFilterLocalidadeId}
                  placeholder="Todas as localidades"
                  emptyLabel={filterLocalidades.length === 0 ? 'Sem localidades' : 'Todas as localidades'}
                />
              )}
              <SearchableSelect
                options={ativos.map(a => ({ value: String(a.id), label: `${a.descricao}${a.numero_serie ? ` — ${a.numero_serie}` : ''}` }))}
                value={filterAtivoId}
                onChange={setFilterAtivoId}
                placeholder="Todos os ativos"
                emptyLabel="Todos os ativos"
              />
              <div className="flex gap-1.5">
                <input type="date" title="Data início" value={filterDataInicio}
                  onChange={e => setFilterDataInicio(e.target.value)}
                  className="w-full px-2 py-1.5 text-xs border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 text-slate-700" />
                <input type="date" title="Data fim" value={filterDataFim}
                  onChange={e => setFilterDataFim(e.target.value)}
                  className="w-full px-2 py-1.5 text-xs border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 text-slate-700" />
              </div>
            </div>
          )}
        </div>

        {/* Ativo card list */}
        <div className="flex-1 overflow-y-auto min-h-0">
          {loading ? (
            <SkeletonTable rows={8} columns={1} className="border-0 rounded-none shadow-none p-3" />
          ) : error ? (
            <p className="p-6 text-center text-xs text-red-500">{error}</p>
          ) : grupos.length === 0 ? (
            <div className="empty-state py-10">
              <div className="empty-state-icon">
                <HardDrive className="w-5 h-5 text-slate-300" />
              </div>
              <p className="text-xs font-semibold text-slate-500">Nenhum ativo encontrado</p>
              <p className="text-[10px] text-muted-foreground mt-1">Tente ajustar os filtros aplicados.</p>
            </div>
          ) : (
            <div>
              <p className="px-4 py-1.5 text-[10px] text-muted-foreground border-b border-border bg-slate-50/80">
                {total} ativo{total !== 1 ? 's' : ''} encontrado{total !== 1 ? 's' : ''}
              </p>
              {grupos.map(grupo => {
                const isSelected = selectedAtivoId === grupo.ativo_id;
                return (
                  <button
                    key={grupo.ativo_id}
                    type="button"
                    onClick={() => { setSelectedAtivoId(grupo.ativo_id); setDetailTab('overview'); }}
                    className={`w-full text-left px-4 py-3.5 border-b border-border transition-all ${
                      isSelected
                        ? 'bg-primary/5 border-l-[3px] border-l-primary pl-[13px]'
                        : 'hover:bg-slate-50/80 border-l-[3px] border-l-transparent pl-[13px]'
                    }`}
                  >
                    <div className="flex items-start gap-2.5">
                      <div className={`mt-0.5 p-1.5 rounded-lg flex-shrink-0 ${isSelected ? 'bg-primary/10' : 'bg-slate-100'}`}>
                        <HardDrive className={`w-3.5 h-3.5 ${isSelected ? 'text-primary' : 'text-slate-400'}`} />
                      </div>
                      <div className="flex-1 min-w-0">
                        <p className="text-xs font-semibold text-foreground truncate">{grupo.descricao}</p>
                        {grupo.modelo && <p className="text-[10px] text-slate-400 leading-none mt-0.5">{grupo.modelo}</p>}
                        <p className="text-[10px] text-slate-400 mt-0.5 truncate">
                          {[grupo.numero_serie && `SN: ${grupo.numero_serie}`, grupo.numero_serie_logico && `SNL: ${grupo.numero_serie_logico}`, grupo.patrimonio && `Pat: ${grupo.patrimonio}`].filter(Boolean).join(' · ')}
                        </p>
                        <div className="flex items-center justify-between mt-1.5 gap-1.5">
                          <span className="text-[10px] text-slate-400 font-mono truncate">
                            {grupo.projeto_codigo_atual ?? '—'}
                          </span>
                          <span className={`flex-shrink-0 inline-flex items-center gap-1 px-1.5 py-0.5 text-[9px] font-bold rounded-full ${statusBadgeClass(grupo.status_atual)}`}>
                            {grupo.status_atual === 'ATIVO' && <span className="w-1.5 h-1.5 rounded-full bg-green-500 status-pulse" />}
                            {cicloStatusLabel(grupo.status_atual)}
                          </span>
                        </div>
                      </div>
                      <ChevronRightIcon className={`w-3.5 h-3.5 flex-shrink-0 mt-1.5 ${isSelected ? 'text-primary' : 'text-slate-300'}`} />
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

      {/* ── RIGHT PANEL ───────────────────────────────────────────────────────── */}
      <div className="flex-1 flex flex-col overflow-hidden">
        {!selectedGrupo ? (
          <div className="flex-1 flex flex-col items-center justify-center bg-[#f8fafc] text-center p-8">
            <div className="w-20 h-20 rounded-3xl bg-white border border-slate-100 shadow-sm flex items-center justify-center mb-5">
              <HardDrive className="w-9 h-9 text-slate-200" />
            </div>
            <h3 className="text-sm font-semibold text-foreground">Selecione um ativo</h3>
            <p className="text-xs text-muted-foreground mt-2 max-w-[220px] leading-relaxed">
              Clique em um equipamento da lista à esquerda para ver detalhes, ciclos e histórico.
            </p>
            <div className="mt-5 flex items-center gap-1.5 text-[10px] text-slate-300 font-medium">
              <span className="w-5 h-px bg-slate-200" />
              <span>Base Instalada</span>
              <span className="w-5 h-px bg-slate-200" />
            </div>
          </div>
        ) : (
          <div className="flex-1 flex flex-col overflow-hidden bg-[#f8fafc]">

            {/* Detail header */}
            <div className="bg-white border-b border-border px-6 py-4 flex-shrink-0">
              <div className="flex items-start justify-between gap-4">
                <div className="flex items-center gap-3 min-w-0">
                  <div className="p-2 bg-primary/10 rounded-xl flex-shrink-0">
                    <HardDrive className="w-5 h-5 text-primary" />
                  </div>
                  <div className="min-w-0">
                    <div className="flex items-center gap-2 flex-wrap">
                      <h2 className="text-base font-bold text-foreground truncate">{selectedGrupo.descricao}</h2>
                      {currentCiclo && (
                        <span className={`flex-shrink-0 inline-flex px-2 py-0.5 text-[10px] font-bold rounded-full ${statusBadgeClass(currentCiclo.status)}`}>
                          {cicloStatusLabel(currentCiclo.status)}
                        </span>
                      )}
                    </div>
                    <p className="text-xs text-slate-500 mt-0.5">
                      {[
                        selectedGrupo.numero_serie && `SN: ${selectedGrupo.numero_serie}`,
                        selectedGrupo.numero_serie_logico && `SNL: ${selectedGrupo.numero_serie_logico}`,
                        selectedGrupo.patrimonio   && `Pat: ${selectedGrupo.patrimonio}`,
                        selectedGrupo.modelo,
                      ].filter(Boolean).join(' · ')}
                    </p>
                  </div>
                </div>
                <div className="flex items-center gap-2 flex-shrink-0">
                  {perm.canCreate && (
                    <button
                      type="button"
                      onClick={() => openCreate(selectedGrupo.ativo_id)}
                      className="flex items-center gap-1.5 px-3 py-1.5 text-xs font-semibold text-white bg-primary rounded-lg hover:bg-primary/90 transition"
                    >
                      <Plus className="w-3.5 h-3.5" />
                      Novo Ciclo
                    </button>
                  )}
                </div>
              </div>

              {currentCiclo && (
                <div className="mt-3 flex items-center gap-4 flex-wrap">
                  {currentCiclo.cliente_razao_social && (
                    <div className="flex items-center gap-1 text-xs text-slate-500">
                      <UserCheck className="w-3.5 h-3.5 text-slate-400 flex-shrink-0" />
                      <span className="truncate max-w-[180px]">{currentCiclo.cliente_razao_social}</span>
                    </div>
                  )}
                  {selectedGrupo.projeto_codigo_atual && (
                    <div className="flex items-center gap-1 text-xs text-slate-500">
                      <FolderKanban className="w-3.5 h-3.5 text-slate-400 flex-shrink-0" />
                      <span className="font-mono">{selectedGrupo.projeto_codigo_atual}</span>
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
            <div className="bg-white border-b border-border px-6 py-3 flex-shrink-0">
              <div className="flex gap-3 flex-wrap">
                <div className="bg-slate-50 rounded-xl px-3 py-2 min-w-[72px]">
                  <p className="text-[9px] font-bold text-slate-400 uppercase tracking-wide">Ciclos</p>
                  <p className="text-lg font-bold text-foreground leading-none mt-0.5">{selectedGrupo.total_ciclos}</p>
                </div>
                {currentCiclo?.parcela_total != null && (
                  <div className="bg-slate-50 rounded-xl px-3 py-2 min-w-[80px]">
                    <p className="text-[9px] font-bold text-slate-400 uppercase tracking-wide">Parcelas</p>
                    <p className="text-lg font-bold text-foreground leading-none mt-0.5">
                      {currentCiclo.parcela_atual ?? 0}
                      <span className="text-sm font-medium text-slate-400">/{currentCiclo.parcela_total}</span>
                    </p>
                  </div>
                )}
                {currentCiclo?.valor_amortizacao != null && (
                  <div className="bg-slate-50 rounded-xl px-3 py-2 min-w-[100px]">
                    <p className="text-[9px] font-bold text-slate-400 uppercase tracking-wide">Valor/Parcela</p>
                    <p className="text-sm font-bold text-foreground leading-none mt-0.5">{formatBRLDisplay(currentCiclo.valor_amortizacao)}</p>
                  </div>
                )}
                {currentCiclo?.data_inicio && (
                  <div className="bg-slate-50 rounded-xl px-3 py-2 min-w-[100px]">
                    <p className="text-[9px] font-bold text-slate-400 uppercase tracking-wide">Início do Ciclo</p>
                    <p className="text-xs font-bold text-foreground leading-none mt-0.5">{currentCiclo.data_inicio.substring(0, 10)}</p>
                  </div>
                )}
                {selectedGrupo.tipo_ativo && (
                  <div className="bg-slate-50 rounded-xl px-3 py-2">
                    <p className="text-[9px] font-bold text-slate-400 uppercase tracking-wide">Tipo</p>
                    <p className="text-xs font-bold text-foreground leading-none mt-0.5">{selectedGrupo.tipo_ativo}</p>
                  </div>
                )}
              </div>
            </div>

            {/* Tabs */}
            <div className="bg-white border-b border-border px-6 flex-shrink-0">
              <div className="flex">
                {(['overview', 'ciclos', 'historico', 'documentos', 'financeiro'] as const).map(tab => (
                  <button
                    key={tab}
                    type="button"
                    onClick={() => {
                      setDetailTab(tab);
                      if (tab === 'historico' && selectedGrupo) loadAllTimelines(selectedGrupo.ciclos);
                    }}
                    className={`px-4 py-2.5 text-xs font-medium transition-colors border-b-2 whitespace-nowrap ${
                      detailTab === tab
                        ? 'text-primary border-primary'
                        : 'text-muted-foreground border-transparent hover:text-foreground'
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
            <div className="flex-1 overflow-y-auto p-6">

              {/* ── Visão Geral ─────────────────────────────────────────────────── */}
              {detailTab === 'overview' && (
                currentCiclo ? (
                  <div className="space-y-5">
                    <div className="bg-white rounded-xl border border-border p-5">
                      <h3 className="text-[10px] font-bold text-slate-500 uppercase tracking-wider mb-4">Informações do Ativo</h3>
                      <div className="grid grid-cols-2 lg:grid-cols-3 gap-4">
                        {[
                          { label: 'Tipo de Ativo', value: selectedGrupo.tipo_ativo },
                          { label: 'Fabricante', value: selectedGrupo.fabricante },
                          { label: 'Modelo', value: selectedGrupo.modelo },
                          { label: 'Localidade', value: (currentCiclo as any).localidade_nome ?? currentCiclo.localizacao },
                          { label: 'Cliente', value: currentCiclo.cliente_razao_social },
                          { label: 'Projeto', value: selectedGrupo.projeto_codigo_atual ? `${selectedGrupo.projeto_codigo_atual}${selectedGrupo.projeto_nome_atual ? ` — ${selectedGrupo.projeto_nome_atual}` : ''}` : undefined },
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

              {/* ── Ciclos ──────────────────────────────────────────────────────── */}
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
                                <button
                                  type="button"
                                  onClick={() => openDetail(ciclo.id)}
                                  className="font-mono text-sm font-bold text-primary hover:underline"
                                >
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
                                {ciclo.codigo_projeto && <span className="font-mono">{ciclo.codigo_projeto}</span>}
                              </div>
                            </div>
                          </div>

                          <div className="flex items-center gap-1 flex-shrink-0">
                            <button
                              type="button"
                              title={timelines.has(ciclo.id) ? 'Ocultar histórico' : 'Ver histórico'}
                              onClick={() => toggleTimeline(ciclo.id)}
                              className={`p-1.5 rounded-md transition ${timelines.has(ciclo.id) ? 'text-primary bg-primary/10' : 'text-muted-foreground hover:text-primary hover:bg-primary/10'}`}
                            >
                              <Clock className="w-4 h-4" />
                            </button>
                            {perm.canUpdate && ciclo.situacao === 'ATIVO' && (
                              <button type="button" title="Editar" onClick={() => openEdit(ciclo)}
                                className="p-1.5 text-muted-foreground hover:text-primary hover:bg-primary/10 rounded-md transition">
                                <Pencil className="w-4 h-4" />
                              </button>
                            )}
                            {perm.canUpdate && ciclo.situacao === 'ATIVO' && (
                              <button type="button" title="Encerrar ciclo" onClick={() => openEncerrar(ciclo)}
                                className="p-1.5 text-muted-foreground hover:text-amber-600 hover:bg-amber-50 rounded-md transition">
                                <StopCircle className="w-4 h-4" />
                              </button>
                            )}
                            {perm.canDelete && ciclo.situacao === 'ATIVO' && (
                              <button type="button" title="Cancelar ciclo" onClick={() => handleDelete(ciclo)}
                                className="p-1.5 text-muted-foreground hover:text-red-500 hover:bg-red-50 rounded-md transition">
                                <Trash2 className="w-4 h-4" />
                              </button>
                            )}
                          </div>
                        </div>

                        {timelines.has(ciclo.id) && (
                          <div className="border-t border-border bg-blue-50/30">
                            <div className="px-4 py-1.5 bg-blue-50 border-b border-blue-100/70 flex items-center gap-2">
                              <Clock className="w-3 h-3 text-blue-400" />
                              <span className="text-[9px] font-bold text-blue-500 uppercase tracking-[0.18em]">
                                Histórico · {ciclo.ciclo_codigo}
                              </span>
                            </div>
                            <TimelinePanel state={timelines.get(ciclo.id)!} />
                          </div>
                        )}
                      </div>
                    ))
                  )}
                </div>
              )}

              {/* ── Histórico ───────────────────────────────────────────────────── */}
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
                          <button
                            type="button"
                            onClick={() => toggleTimeline(ciclo.id)}
                            title={timelines.has(ciclo.id) ? 'Ocultar histórico' : 'Ver histórico'}
                            className={`p-1.5 rounded-md transition ${timelines.has(ciclo.id) ? 'text-primary bg-primary/10' : 'text-muted-foreground hover:text-primary hover:bg-primary/10'}`}
                          >
                            <Clock className="w-3.5 h-3.5" />
                          </button>
                        </div>
                        <TimelinePanel state={timelines.get(ciclo.id) ?? { loading: false, data: null, error: null }} />
                      </div>
                    ))
                  )}
                </div>
              )}

              {/* ── Documentos ──────────────────────────────────────────────────── */}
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
                            <button
                              type="button"
                              onClick={() => viewDanfeDirect(currentCiclo.id)}
                              disabled={loadingDanfeDirect === currentCiclo.id}
                              className="flex items-center gap-1.5 px-3 py-1.5 text-xs font-medium border border-border rounded-lg hover:bg-slate-50 transition disabled:opacity-60"
                            >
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
                          {(currentCiclo.nf_devolucao_numero || currentCiclo.nf_devolucao) && (
                            <div>
                              <p className="text-[10px] font-semibold text-slate-400 uppercase">Número</p>
                              <p className="text-sm font-medium text-foreground">
                                {currentCiclo.nf_devolucao_numero || currentCiclo.nf_devolucao}
                                {currentCiclo.nf_devolucao_serie ? ` / Série ${currentCiclo.nf_devolucao_serie}` : ''}
                              </p>
                            </div>
                          )}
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
                        {currentCiclo.nf_devolucao_observacao && (
                          <div className="mt-3 pt-3 border-t border-border">
                            <p className="text-[10px] font-semibold text-slate-400 uppercase">Observação</p>
                            <p className="text-sm text-foreground mt-0.5">{currentCiclo.nf_devolucao_observacao}</p>
                          </div>
                        )}
                      </div>
                    )}

                    {!currentCiclo.nf_saida && !currentCiclo.xml_nf && !currentCiclo.nf_devolucao_numero && !currentCiclo.nf_devolucao && (
                      <div className="text-center py-8">
                        <FileText className="w-8 h-8 text-slate-200 mx-auto mb-3" />
                        <p className="text-sm font-medium text-foreground">Nenhum documento fiscal</p>
                        <p className="text-xs text-muted-foreground mt-1">Os documentos de NF de Envio e Devolução aparecem aqui quando registrados.</p>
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

              {/* ── Financeiro ──────────────────────────────────────────────────── */}
              {detailTab === 'financeiro' && (
                <div className="space-y-4">
                  {selectedGrupo.ciclos.filter(c => c.parcela_total != null || c.valor_amortizacao != null).length === 0 ? (
                    <div className="text-center py-8">
                      <p className="text-sm font-medium text-foreground">Sem informações financeiras</p>
                      <p className="text-xs text-muted-foreground mt-1">Dados financeiros não foram registrados nos ciclos deste ativo.</p>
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
                              <div
                                className="h-full bg-primary rounded-full transition-all"
                                style={{ width: `${Math.min(100, Math.round(((ciclo.parcela_atual ?? 0) / ciclo.parcela_total) * 100))}%` }}
                              />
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

      {/* ── Modal Create/Edit ─────────────────────────────────────────────────── */}
      <AppDrawer
        open={modalOpen}
        onClose={closeModal}
        title={editingId ? 'Editar Ciclo' : 'Novo Ciclo da Base Instalada'}
        description="Preencha os dados do ciclo operacional"
        size="xl"
        footer={
          <>
            <button type="button" onClick={closeModal}
              className="px-4 py-2 text-sm font-medium text-slate-600 border border-slate-200 rounded-lg hover:bg-slate-50 transition">
              Cancelar
            </button>
            <button type="button" onClick={handleSave} disabled={saving}
              className="flex items-center gap-2 px-4 py-2 text-sm font-semibold text-white bg-primary rounded-lg hover:bg-primary/90 shadow-sm transition disabled:opacity-60">
              <Check className="w-3.5 h-3.5" />
              {saving ? 'Salvando...' : 'Salvar'}
            </button>
          </>
        }
      >
        <div className="space-y-4">
              {formError && (
                <div className="rounded-lg border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-600">
                  {formError}
                </div>
              )}

              {/* Ativo */}
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Ativo *</label>
                <SearchableSelect
                  options={ativos.map(a => ({ value: String(a.id), label: `${a.descricao}${a.numero_serie ? ` — SN: ${a.numero_serie}` : ''}${a.patrimonio ? ` — Pat: ${a.patrimonio}` : ''}` }))}
                  value={form.ativo_id}
                  onChange={v => setForm(f => ({ ...f, ativo_id: v }))}
                  placeholder="Selecione um ativo"
                  emptyLabel="Nenhum ativo encontrado"
                  disabled={!!editingId}
                />
              </div>

              <div className="grid grid-cols-2 gap-4">
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Cliente</label>
                  <SearchableSelect
                    options={clientes.map(c => ({ value: String(c.id), label: c.razao_social }))}
                    value={form.cliente_id}
                    onChange={v => setForm(f => ({ ...f, cliente_id: v, projeto_id: '', contrato_id: '', localidade_id: '' }))}
                    placeholder="Selecione um cliente"
                    emptyLabel="Nenhum cliente encontrado"
                  />
                </div>

                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Projeto</label>
                  <SearchableSelect
                    options={filteredProjetos.map((p: any) => ({ value: String(p.projeto_id ?? p.id), label: `${p.codigo_projeto} — ${p.nome_projeto}` }))}
                    value={form.projeto_id}
                    onChange={v => setForm(f => ({ ...f, projeto_id: v, contrato_id: '' }))}
                    placeholder={loadingFormProjetos ? 'Carregando...' : 'Selecione'}
                    emptyLabel="Nenhum projeto encontrado"
                    loading={loadingFormProjetos}
                    disabled={!form.cliente_id}
                  />
                  {form.cliente_id && !loadingFormProjetos && filteredProjetos.length === 0 && (
                    <p className="text-xs text-amber-600 mt-1">Nenhum projeto vinculado a este cliente.</p>
                  )}
                </div>
              </div>

              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Contrato</label>
                <SearchableSelect
                  options={filteredContratos.map((c: any) => ({ value: String(c.contrato_id ?? c.id), label: `${c.numero_contrato} (${c.tipo})` }))}
                  value={form.contrato_id}
                  onChange={v => setForm(f => ({ ...f, contrato_id: v }))}
                  placeholder={loadingFormContratos ? 'Carregando...' : 'Selecione'}
                  emptyLabel="Nenhum contrato encontrado"
                  loading={loadingFormContratos}
                  disabled={!form.projeto_id}
                />
                {form.projeto_id && !loadingFormContratos && filteredContratos.length === 0 && (
                  <p className="text-xs text-amber-600 mt-1">Nenhum contrato vinculado a este cliente e projeto.</p>
                )}
              </div>

              {/* Localidade — carregada ao selecionar cliente */}
              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Localidade</label>
                <SearchableSelect
                  options={filteredLocalidades.map((l: any) => ({ value: String(l.id), label: l.label }))}
                  value={form.localidade_id}
                  onChange={v => setForm(f => ({ ...f, localidade_id: v }))}
                  placeholder={form.cliente_id ? 'Selecione uma localidade' : 'Selecione um cliente primeiro'}
                  emptyLabel={form.cliente_id && filteredLocalidades.length === 0 ? 'Sem localidades cadastradas' : 'Nenhuma localidade'}
                  disabled={!form.cliente_id}
                />
                {form.cliente_id && filteredLocalidades.length === 0 && (
                  <p className="text-xs text-amber-600 mt-1">Este cliente ainda não possui localidades cadastradas.</p>
                )}
              </div>

              <div className="space-y-3">
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Status</label>
                  {editingId ? (
                    <div className="space-y-2">
                      <div className="flex items-center gap-2 px-3 py-2.5 border border-slate-200 rounded-lg bg-slate-50">
                        <span className={`inline-flex px-2.5 py-1 text-[11px] font-semibold rounded-full ${statusBadgeClass(form.status)}`}>
                          {cicloStatusLabel(form.status)}
                        </span>
                        <span className="text-xs text-slate-400">Status alterado via ações abaixo</span>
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
                    <select value={form.status}
                      onChange={e => setForm(f => ({ ...f, status: e.target.value }))}
                      className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60">
                      {['PENDENTE', 'EM_IMPLANTACAO', 'ATIVO'].map(s => (
                        <option key={s} value={s}>{cicloStatusLabel(s)}</option>
                      ))}
                    </select>
                  )}
                </div>

                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Status Operacional</label>
                  <select value={form.status_operacional}
                    onChange={e => setForm(f => ({ ...f, status_operacional: e.target.value }))}
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400">
                    <option value="">Nenhum</option>
                    {STATUS_OPERACIONAL_OPTIONS.filter(Boolean).map(s => <option key={s} value={s}>{s}</option>)}
                  </select>
                </div>
              </div>

              <div className="grid grid-cols-2 gap-4">
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Monitoramento</label>
                  <select value={form.monitoramento}
                    onChange={e => setForm(f => ({ ...f, monitoramento: e.target.value }))}
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400">
                    <option value="SIM">SIM</option>
                    <option value="NAO">NÃO</option>
                  </select>
                </div>

                {form.monitoramento === 'NAO' && (
                  <div>
                    <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Motivo *</label>
                    <select value={form.motivo_monitoramento}
                      onChange={e => setForm(f => ({ ...f, motivo_monitoramento: e.target.value }))}
                      className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400">
                      {MOTIVO_MONITORAMENTO_OPTIONS.map(m => <option key={m} value={m}>{m}</option>)}
                    </select>
                  </div>
                )}
              </div>

              <div className="grid grid-cols-2 gap-4">
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">ID Pricing</label>
                  <input type="text" value={form.id_pricing}
                    onChange={e => setForm(f => ({ ...f, id_pricing: e.target.value }))}
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400" />
                </div>
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Serial Lógico</label>
                  <input type="text" value={form.numero_serial_logico}
                    onChange={e => setForm(f => ({ ...f, numero_serial_logico: e.target.value }))}
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400" />
                </div>
              </div>

              {/* ── NF de Envio ao Cliente ────────────────────────────────── */}
              <div className="pt-1 border-t border-slate-100">
                <p className="text-[10px] font-bold uppercase tracking-widest text-slate-400 mb-3">NF de Envio ao Cliente</p>

                <div className="grid grid-cols-2 gap-4 mb-4">
                  <div>
                    <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Número da NF</label>
                    <input type="text" value={form.nf_saida}
                      onChange={e => setForm(f => ({ ...f, nf_saida: e.target.value }))}
                      className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400" />
                  </div>
                  <div>
                    <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Série</label>
                    <input type="text" value={form.nf_saida_serie} maxLength={20}
                      onChange={e => setForm(f => ({ ...f, nf_saida_serie: e.target.value }))}
                      className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400" />
                  </div>
                </div>

                <div className="grid grid-cols-2 gap-4 mb-4">
                  <div>
                    <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Data de Emissão</label>
                    <input type="date" value={form.data_nf_saida}
                      onChange={e => setForm(f => ({ ...f, data_nf_saida: e.target.value }))}
                      className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60" />
                  </div>
                  <div>
                    <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Filial de Saída</label>
                    <SearchableSelect
                      value={form.filial_saida_id}
                      onChange={v => setForm(f => ({ ...f, filial_saida_id: v }))}
                      options={filiaisLookup}
                      placeholder="— Nenhuma —"
                      emptyLabel="Nenhuma filial cadastrada"
                    />
                  </div>
                </div>

                <div className="mb-4">
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Observação Fiscal</label>
                  <textarea value={form.observacao_fiscal} rows={2}
                    onChange={e => setForm(f => ({ ...f, observacao_fiscal: e.target.value }))}
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400 resize-none" />
                </div>

                <div>
                  <div className="flex items-center justify-between mb-1.5">
                    <label className="block text-xs font-semibold text-slate-700 tracking-wide">XML da NF de Envio</label>
                    {editingId && form.xml_nf && (
                      <button type="button" onClick={handleViewDanfe} disabled={loadingDanfe}
                        className="inline-flex items-center gap-1.5 px-3 py-1 text-xs font-medium rounded-md bg-primary text-white hover:bg-primary/90 disabled:opacity-60 transition-colors">
                        <FileText size={13} />
                        {loadingDanfe ? 'Gerando...' : 'Visualizar NF de Envio'}
                      </button>
                    )}
                  </div>
                  <textarea value={form.xml_nf} rows={5}
                    onChange={e => handleXmlChange(e.target.value)}
                    placeholder="Cole aqui o XML da NF-e de envio ao cliente. Número, série, data e chave de acesso serão preenchidos automaticamente."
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

                {editingId ? null : (
                  <div className="mt-3 rounded-lg bg-blue-50 border border-blue-200 px-3 py-2 text-xs text-blue-700">
                    Após criar o ciclo, você poderá anexar documentos fiscais (XML, PDF, cartas) na tela de edição.
                  </div>
                )}
              </div>

              {/* ── NF de Devolução/Retorno ───────────────────────────────── */}
              {editingId && form.nf_devolucao_numero && (
                <div className="pt-1 border-t border-slate-100">
                  <p className="text-[10px] font-bold uppercase tracking-widest text-slate-400 mb-3">NF de Devolução/Retorno</p>
                  <div className="rounded-lg bg-slate-50 border border-slate-200 p-3 space-y-2">
                    <div className="grid grid-cols-2 gap-3">
                      <div>
                        <span className="block text-[10px] font-semibold text-slate-500 uppercase tracking-wide mb-0.5">Número</span>
                        <span className="text-sm text-slate-800">{form.nf_devolucao_numero}</span>
                      </div>
                      {form.nf_devolucao_serie && (
                        <div>
                          <span className="block text-[10px] font-semibold text-slate-500 uppercase tracking-wide mb-0.5">Série</span>
                          <span className="text-sm text-slate-800">{form.nf_devolucao_serie}</span>
                        </div>
                      )}
                      {form.nf_devolucao_data_emissao && (
                        <div>
                          <span className="block text-[10px] font-semibold text-slate-500 uppercase tracking-wide mb-0.5">Data de emissão</span>
                          <span className="text-sm text-slate-800">{form.nf_devolucao_data_emissao.split('-').reverse().join('/')}</span>
                        </div>
                      )}
                    </div>
                    {form.nf_devolucao_chave_acesso && (
                      <div>
                        <span className="block text-[10px] font-semibold text-slate-500 uppercase tracking-wide mb-0.5">Chave de acesso</span>
                        <span className="text-xs font-mono text-slate-700 break-all">{form.nf_devolucao_chave_acesso}</span>
                      </div>
                    )}
                    {form.nf_devolucao_observacao && (
                      <div>
                        <span className="block text-[10px] font-semibold text-slate-500 uppercase tracking-wide mb-0.5">Observação</span>
                        <span className="text-sm text-slate-700">{form.nf_devolucao_observacao}</span>
                      </div>
                    )}
                    {form.nf_devolucao_xml && (
                      <div>
                        <div className="flex items-center justify-between mb-1">
                          <span className="text-[10px] font-semibold text-slate-500 uppercase tracking-wide">XML da NF de Devolução</span>
                        </div>
                        <textarea value={form.nf_devolucao_xml} rows={3} readOnly
                          className="w-full px-3 py-2 text-xs font-mono border border-slate-200 rounded-lg bg-white text-slate-600 resize-none cursor-default" />
                      </div>
                    )}
                  </div>
                </div>
              )}

              <div className="space-y-3">
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Troca Técnica?</label>
                  <select value={form.troca_tecnica}
                    onChange={e => {
                      setForm(f => ({ ...f, troca_tecnica: e.target.value }));
                      if (e.target.value === 'NAO') clearCicloSubst();
                    }}
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400">
                    <option value="NAO">Não</option>
                    <option value="SIM">Sim</option>
                  </select>
                </div>

                {form.troca_tecnica === 'SIM' && (
                  <div>
                    <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Equipamento / Ciclo Substituído *</label>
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
                          <div><span className="font-semibold text-slate-500">Projeto:</span> {selectedCicloSubst.meta.codigo_projeto ?? '—'}</div>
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
                <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Observação</label>
                <textarea value={form.observacao} rows={2}
                  onChange={e => setForm(f => ({ ...f, observacao: e.target.value }))}
                  className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400 resize-none" />
              </div>

              <div className="grid grid-cols-2 gap-4">
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Valor Amortização</label>
                  <input type="text" inputMode="numeric" value={form.valor_amortizacao}
                    onChange={e => setForm(f => ({ ...f, valor_amortizacao: maskBRL(e.target.value) }))}
                    placeholder="R$ 0,00"
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400" />
                </div>
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Saldo Residual</label>
                  <input type="text" inputMode="numeric" value={form.saldo_residual}
                    onChange={e => setForm(f => ({ ...f, saldo_residual: maskBRL(e.target.value) }))}
                    placeholder="R$ 0,00"
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400" />
                </div>
              </div>

              <div className="grid grid-cols-2 gap-4">
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Parcela Total</label>
                  <input type="number" value={form.parcela_total}
                    onChange={e => setForm(f => ({ ...f, parcela_total: e.target.value }))}
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400" />
                </div>
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Parcela Atual</label>
                  <input type="number" value={form.parcela_atual}
                    onChange={e => setForm(f => ({ ...f, parcela_atual: e.target.value }))}
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400" />
                </div>
              </div>
            </div>
      </AppDrawer>

      {/* ── Modal Encerrar ────────────────────────────────────────────────────── */}
      <AppModal
        open={encerrarId !== null}
        onClose={closeEncerrar}
        title="Encerrar Ciclo"
        description="Informe os dados do encerramento"
        size="md"
        footer={
          <>
            <button type="button" onClick={closeEncerrar}
              className="px-4 py-2 text-sm font-medium text-slate-600 border border-slate-200 rounded-lg hover:bg-slate-50 transition">
              Cancelar
            </button>
            <button type="button" onClick={handleEncerrar} disabled={encerrarSaving}
              className="flex items-center gap-2 px-4 py-2 text-sm font-semibold text-white bg-amber-600 rounded-lg hover:bg-amber-700 shadow-sm transition disabled:opacity-60">
              <StopCircle className="w-3.5 h-3.5" />
              {encerrarSaving ? 'Encerrando...' : 'Encerrar Ciclo'}
            </button>
          </>
        }
      >
        <div className="space-y-4">
              {encerrarError && (
                <div className="rounded-lg border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-600">
                  {encerrarError}
                </div>
              )}

              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Status Final *</label>
                <select value={encerrarForm.statusFinal}
                  onChange={e => setEncerrarForm(f => ({ ...f, statusFinal: e.target.value }))}
                  className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400">
                  {STATUS_ENCERRAMENTO.map(s => <option key={s} value={s}>{s}</option>)}
                </select>
              </div>

              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Motivo de Encerramento *</label>
                <textarea value={encerrarForm.motivoEncerramento} rows={2}
                  onChange={e => setEncerrarForm(f => ({ ...f, motivoEncerramento: e.target.value }))}
                  placeholder="Descreva o motivo do encerramento..."
                  className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400 resize-none" />
              </div>

              {encerrarForm.statusFinal === 'DEVOLVIDO' && (
                <div>
                  <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">NF Devolução</label>
                  <input type="text" value={encerrarForm.nf_devolucao}
                    onChange={e => setEncerrarForm(f => ({ ...f, nf_devolucao: e.target.value }))}
                    placeholder="Número da nota fiscal de devolução"
                    className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400" />
                </div>
              )}

              <div>
                <label className="block text-xs font-semibold text-slate-700 mb-1.5 tracking-wide">Observação</label>
                <textarea value={encerrarForm.observacao} rows={2}
                  onChange={e => setEncerrarForm(f => ({ ...f, observacao: e.target.value }))}
                  className="w-full px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 focus:border-primary/60 placeholder:text-slate-400 resize-none" />
              </div>
            </div>
      </AppModal>

      {/* ── Detail Modal ──────────────────────────────────────────────────────── */}
      <AppDrawer
        open={detailId !== null}
        onClose={closeDetail}
        title="Detalhe do Ciclo"
        description="Informações completas e histórico do ciclo"
        size="lg"
        footer={
          <button type="button" onClick={closeDetail}
            className="px-4 py-2 text-sm font-medium text-slate-600 border border-slate-200 rounded-lg hover:bg-slate-50 transition">
            Fechar
          </button>
        }
      >
        <div>
              {detailLoading ? (
                <SkeletonTable rows={4} columns={3} compact className="border-0 shadow-none" />
              ) : !detailItem ? (
                <p className="text-sm text-red-500 text-center py-8">Ciclo não encontrado.</p>
              ) : (
                <div className="space-y-4 text-sm">
                  <div className="grid grid-cols-2 gap-4">
                    <div>
                      <p className="text-xs text-slate-500">Código</p>
                      <p className="font-mono font-semibold text-foreground">{detailItem.ciclo_codigo}</p>
                    </div>
                    <div>
                      <p className="text-xs text-slate-500">Status / Situação</p>
                      <div className="flex gap-2 mt-1">
                        <span className={`inline-flex px-2 py-0.5 text-[11px] font-semibold rounded-full ${statusBadgeClass(detailItem.status)}`}>
                          {detailItem.status}
                        </span>
                        <span className={`inline-flex px-2 py-0.5 text-[11px] font-semibold rounded-full ${situacaoBadgeClass(detailItem.situacao)}`}>
                          {detailItem.situacao}
                        </span>
                      </div>
                    </div>
                    <div>
                      <p className="text-xs text-slate-500">Ativo</p>
                      <p className="font-medium text-foreground">{detailItem.ativo_descricao}</p>
                      {detailItem.numero_serie && <p className="text-xs text-slate-500">SN: {detailItem.numero_serie}</p>}
                      {detailItem.patrimonio && <p className="text-xs text-slate-500">Pat: {detailItem.patrimonio}</p>}
                    </div>
                    <div>
                      <p className="text-xs text-slate-500">Cliente</p>
                      <p className="font-medium text-foreground">{detailItem.cliente_razao_social ?? '—'}</p>
                    </div>
                    <div>
                      <p className="text-xs text-slate-500">Projeto</p>
                      <p className="font-medium text-foreground">
                        {detailItem.codigo_projeto ? `${detailItem.codigo_projeto} — ${detailItem.projeto_nome}` : '—'}
                      </p>
                    </div>
                    <div>
                      <p className="text-xs text-slate-500">Contrato</p>
                      <p className="font-medium text-foreground">
                        {detailItem.numero_contrato ? `${detailItem.numero_contrato} (${detailItem.tipo_contrato})` : '—'}
                      </p>
                    </div>
                    <div>
                      <p className="text-xs text-slate-500">Data Início / Fim</p>
                      <p className="font-medium text-foreground">
                        {detailItem.data_inicio?.substring(0, 10) ?? '—'} → {detailItem.data_fim?.substring(0, 10) ?? 'Em aberto'}
                      </p>
                    </div>
                    <div>
                      <p className="text-xs text-slate-500">Monitoramento</p>
                      <p className="font-medium text-foreground">
                        {detailItem.monitoramento}
                        {detailItem.monitoramento === 'NAO' && detailItem.motivo_monitoramento && (
                          <span className="ml-1 text-muted-foreground">({detailItem.motivo_monitoramento})</span>
                        )}
                      </p>
                    </div>
                    {(detailItem as any).localidade_nome && (
                      <div>
                        <p className="text-xs text-slate-500">Localidade</p>
                        <p className="font-medium text-foreground">{(detailItem as any).localidade_nome}</p>
                      </div>
                    )}
                    {detailItem.localizacao && !(detailItem as any).localidade_nome && (
                      <div>
                        <p className="text-xs text-slate-500">Localização (legado)</p>
                        <p className="font-medium text-foreground">{detailItem.localizacao}</p>
                      </div>
                    )}
                    {detailItem.troca_tecnica === 'SIM' && (
                      <div className="col-span-2">
                        <p className="text-xs text-slate-500">Troca Técnica</p>
                        <p className="font-medium text-foreground">
                          Sim{(detailItem as any).ciclo_substituido_codigo ? ` — substitui ${(detailItem as any).ciclo_substituido_codigo}${(detailItem as any).ciclo_substituido_ativo_descricao ? ` (${(detailItem as any).ciclo_substituido_ativo_descricao})` : ''}` : ''}
                        </p>
                      </div>
                    )}
                    {detailItem.observacao && (
                      <div className="col-span-2">
                        <p className="text-xs text-slate-500">Observação</p>
                        <p className="font-medium text-foreground">{detailItem.observacao}</p>
                      </div>
                    )}
                    {(detailItem.valor_amortizacao != null || detailItem.parcela_total != null) && (
                      <div className="col-span-2 grid grid-cols-3 gap-2">
                        {detailItem.valor_amortizacao != null && (
                          <div>
                            <p className="text-xs text-slate-500">Amortização</p>
                            <p className="font-medium text-foreground">{formatBRLDisplay(detailItem.valor_amortizacao)}</p>
                          </div>
                        )}
                        {detailItem.parcela_total != null && (
                          <div>
                            <p className="text-xs text-slate-500">Parcelas</p>
                            <p className="font-medium text-foreground">{detailItem.parcela_atual ?? 0}/{detailItem.parcela_total}</p>
                          </div>
                        )}
                        {detailItem.saldo_residual != null && (
                          <div>
                            <p className="text-xs text-slate-500">Saldo Residual</p>
                            <p className="font-medium text-foreground">{formatBRLDisplay(detailItem.saldo_residual)}</p>
                          </div>
                        )}
                      </div>
                    )}
                  </div>

                  {detailItem.historico && detailItem.historico.length > 0 && (
                    <div className="mt-4 pt-4 border-t border-border">
                      <p className="text-xs font-semibold text-muted-foreground uppercase tracking-wider mb-2">Histórico</p>
                      <div className="space-y-2">
                        {detailItem.historico.map((h, idx) => (
                          <div key={h.id ?? idx} className="flex items-start gap-3 text-xs">
                            <span className={`inline-flex px-1.5 py-0.5 rounded text-[10px] font-semibold flex-shrink-0 ${h.result === 'SUCCESS' ? 'bg-green-100 text-green-700' : 'bg-red-100 text-red-700'}`}>
                              {h.result}
                            </span>
                            <div className="flex-1 min-w-0">
                              <span className="font-medium text-foreground">{h.action}</span>
                              <span className="text-muted-foreground ml-2">por {h.usuario}</span>
                              <span className="text-muted-foreground ml-2">{h.data_hora ? new Date(h.data_hora).toLocaleString('pt-BR') : ''}</span>
                            </div>
                          </div>
                        ))}
                      </div>
                    </div>
                  )}
                </div>
              )}
            </div>
      </AppDrawer>
    </div>
  );
};
