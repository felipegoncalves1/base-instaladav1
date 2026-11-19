import React, { useCallback, useEffect, useState } from 'react';
import {
  Webhook, RefreshCw, Plus, Edit2, Trash2, ToggleLeft, ToggleRight,
  Eye, RotateCcw, XCircle, CheckCircle, AlertTriangle, Activity,
  ChevronDown, ChevronRight, Clock, Search,
} from 'lucide-react';
import { Pagination } from '../components/ui/Pagination';
import { useAuth } from '../context/AuthContext';
import { SkeletonTable } from '../components/ui/SkeletonTable';
import { AppDrawer } from '../components/AppDrawer';
import { Toast } from '../components/ui/Toast';
import type { ToastType } from '../components/ui/Toast';
import { KeyValueEditor } from '../components/ui/KeyValueEditor';
import { SearchableSelect } from '../components/SearchableSelect';
import { SearchableMultiSelect } from '../components/SearchableMultiSelect';
import { formatSanitizedJson } from '../utils/security';
import {
  webhookService,
  type WebhookSubscription,
  type WebhookDeliveryDetail,
  type WebhookHealth,
  type CreateSubscriptionPayload,
  type UpdateSubscriptionPayload,
  type EventCatalogEntry,
} from '../services/webhookService';

// ─── Permission hook ───────────────────────────────────────────────────────────
function useWebhookPermissions() {
  const { permissions } = useAuth();
  const perms = Array.isArray(permissions) ? permissions : [];
  const p = perms.find(x => x.module_name === 'webhook_events');
  return {
    canRead:   !!p?.can_read,
    canCreate: !!p?.can_create,
    canUpdate: !!p?.can_update,
    canDelete: !!p?.can_delete,
  };
}

// ─── Helpers ───────────────────────────────────────────────────────────────────
function fmtDt(iso: string | null | undefined) {
  if (!iso) return '—';
  return new Date(iso).toLocaleString('pt-BR', {
    day: '2-digit', month: '2-digit', year: 'numeric',
    hour: '2-digit', minute: '2-digit', second: '2-digit',
  });
}

function deliveryStatusColor(s: string) {
  if (s === 'DELIVERED')       return 'bg-green-100 text-green-700';
  if (s === 'PENDING')         return 'bg-blue-100 text-blue-700';
  if (s === 'IN_FLIGHT')       return 'bg-indigo-100 text-indigo-700';
  if (s === 'RETRY_SCHEDULED') return 'bg-yellow-100 text-yellow-700';
  if (s === 'FAILED')          return 'bg-red-100 text-red-700';
  if (s === 'DEAD_LETTER')     return 'bg-orange-100 text-orange-700';
  if (s === 'CANCELED')        return 'bg-slate-100 text-slate-500';
  return 'bg-slate-100 text-slate-600';
}

const DELIVERY_STATUSES = ['PENDING', 'IN_FLIGHT', 'DELIVERED', 'FAILED', 'RETRY_SCHEDULED', 'DEAD_LETTER', 'CANCELED'];

// Mirrors backend/src/types/CicloStatus.ts (CICLO_STATUS_LABELS) — status_filter
// only ever compares against ciclo status values, so this is the closed set.
const CICLO_STATUS_OPTIONS = [
  { value: 'PENDENTE',              label: 'Pendente' },
  { value: 'EM_IMPLANTACAO',        label: 'Em implantação' },
  { value: 'ATIVO',                 label: 'Ativo' },
  { value: 'EM_PROCESSO_DEVOLUCAO', label: 'Em processo de devolução' },
  { value: 'DEVOLVIDO',             label: 'Devolvido' },
  { value: 'CANCELADO',             label: 'Cancelado' },
  { value: 'ENCERRADO',             label: 'Encerrado' },
];

// ─── Retry Strategy editor (delays in seconds + jitter %, instead of raw JSON) ──

function parseRetryStrategy(json: string): { delaysSec: number[]; jitterPercent: number | '' } {
  if (!json || !json.trim()) return { delaysSec: [], jitterPercent: '' };
  try {
    const parsed = JSON.parse(json) as { delays?: number[]; jitterPercent?: number };
    return {
      delaysSec: Array.isArray(parsed.delays) ? parsed.delays.map((ms) => Math.round(ms / 1000)) : [],
      jitterPercent: typeof parsed.jitterPercent === 'number' ? parsed.jitterPercent : '',
    };
  } catch {
    return { delaysSec: [], jitterPercent: '' };
  }
}

function buildRetryStrategyJson(delaysSec: number[], jitterPercent: number | ''): string {
  const obj: { delays?: number[]; jitterPercent?: number } = {};
  if (delaysSec.length > 0) obj.delays = delaysSec.map((s) => Math.round(s * 1000));
  if (typeof jitterPercent === 'number' && jitterPercent > 0) obj.jitterPercent = jitterPercent;
  return Object.keys(obj).length > 0 ? JSON.stringify(obj) : '';
}

interface RetryStrategyEditorProps {
  value: string;
  onChange: (json: string) => void;
}

const RetryStrategyEditor: React.FC<RetryStrategyEditorProps> = ({ value, onChange }) => {
  const [state, setState] = useState(() => parseRetryStrategy(value));

  const emit = (next: { delaysSec: number[]; jitterPercent: number | '' }) => {
    setState(next);
    onChange(buildRetryStrategyJson(next.delaysSec, next.jitterPercent));
  };

  const addAttempt = () => {
    const last = state.delaysSec[state.delaysSec.length - 1];
    const next = last ? Math.min(last * 2, 3600) : 60;
    emit({ ...state, delaysSec: [...state.delaysSec, next] });
  };

  const updateAttempt = (index: number, seconds: number) => {
    const delaysSec = state.delaysSec.map((s, i) => (i === index ? seconds : s));
    emit({ ...state, delaysSec });
  };

  const removeAttempt = (index: number) => {
    emit({ ...state, delaysSec: state.delaysSec.filter((_, i) => i !== index) });
  };

  return (
    <div className="space-y-3">
      <div className="space-y-2">
        {state.delaysSec.length === 0 && (
          <p className="text-[10px] text-muted-foreground italic">
            Padrão do sistema: imediato, 1min, 5min, 15min, 1h — sem variação aleatória.
          </p>
        )}
        {state.delaysSec.map((seconds, i) => (
          <div key={i} className="flex items-center gap-2">
            <span className="text-[11px] font-semibold text-muted-foreground w-20 flex-shrink-0">Tentativa {i + 1}</span>
            <input
              type="number" min={0} max={86400} value={seconds}
              onChange={(e) => updateAttempt(i, parseInt(e.target.value, 10) || 0)}
              className="w-28 text-xs border border-border rounded-lg px-3 py-2 focus:ring-1 focus:ring-primary focus:border-primary"
            />
            <span className="text-[11px] text-muted-foreground">segundos de espera</span>
            <button type="button" onClick={() => removeAttempt(i)} title="Remover tentativa"
              className="p-2 text-muted-foreground hover:text-danger hover:bg-red-50 rounded-lg transition ml-auto flex-shrink-0">
              <Trash2 className="w-3.5 h-3.5" />
            </button>
          </div>
        ))}
        <button type="button" onClick={addAttempt}
          className="flex items-center gap-1.5 text-[11px] font-semibold text-primary hover:text-primary/80">
          <Plus className="w-3.5 h-3.5" /> Adicionar tentativa
        </button>
      </div>
      <div className="flex items-center gap-2 pt-1 border-t border-border/60">
        <label className="text-[11px] font-semibold text-foreground w-20 flex-shrink-0">Jitter</label>
        <input
          type="number" min={0} max={100} value={state.jitterPercent}
          onChange={(e) => emit({ ...state, jitterPercent: e.target.value === '' ? '' : parseInt(e.target.value, 10) || 0 })}
          placeholder="0"
          className="w-28 text-xs border border-border rounded-lg px-3 py-2 focus:ring-1 focus:ring-primary focus:border-primary"
        />
        <span className="text-[11px] text-muted-foreground">% de variação aleatória (evita que várias entregas tentem no mesmo instante — recomendado: 20)</span>
      </div>
    </div>
  );
};

// ─── Empty form state ──────────────────────────────────────────────────────────
const emptyForm = (): CreateSubscriptionPayload => ({
  name: '', description: '', eventType: '', targetUrl: '',
  httpMethod: 'POST', headersJson: '', secret: '', signatureAlgorithm: 'hmac-sha256',
  isActive: true, timeoutMs: 10000, maxRetries: 3, retryStrategyJson: '',
  statusFilter: '', filterJson: '',
});

// ─── Component ────────────────────────────────────────────────────────────────
export const WebhooksEventos: React.FC = () => {
  const { activeBU } = useAuth();
  const { canRead, canCreate, canUpdate, canDelete } = useWebhookPermissions();

  const [toasts, setToasts] = useState<ToastType[]>([]);
  const showToast = (type: 'success' | 'error' | 'info', message: string) => {
    const id = Date.now().toString();
    setToasts(prev => [...prev, { id, type, message }]);
  };
  const removeToast = (id: string) => setToasts(prev => prev.filter(t => t.id !== id));

  const [activeTab, setActiveTab] = useState<'subscriptions' | 'deliveries' | 'health'>('subscriptions');
  const buId = activeBU?.business_unit_id;

  // ── Subscriptions state ──────────────────────────────────────────────────────
  const [subs, setSubs]           = useState<WebhookSubscription[]>([]);
  const [subsTotal, setSubsTotal] = useState(0);
  const [subsPage, setSubsPage]   = useState(1);
  const [subsLoading, setSubsLoading] = useState(false);
  const [subFilterName, setSubFilterName] = useState('');
  const [subFilterType, setSubFilterType] = useState('');
  const [subFilterActive, setSubFilterActive] = useState('');

  // Subscription form
  const [formOpen, setFormOpen]       = useState(false);
  const [formMode, setFormMode]       = useState<'create' | 'edit'>('create');
  const [editingId, setEditingId]     = useState<number | null>(null);
  const [form, setForm]               = useState<CreateSubscriptionPayload>(emptyForm());
  // On create, several event types can share the exact same subscription config
  // (target, secret, filters...) — one row gets created per selected type.
  // Editing is always a single existing event_type (immutable after creation).
  const [createEventTypes, setCreateEventTypes] = useState<string[]>([]);
  const [formSaving, setFormSaving]   = useState(false);
  const [confirmDeleteId, setConfirmDeleteId] = useState<number | null>(null);
  const [confirmDelName, setConfirmDelName]   = useState('');

  // ── Deliveries state ─────────────────────────────────────────────────────────
  const [delivs, setDelivs]               = useState<any[]>([]);
  const [delivsTotal, setDelivsTotal]     = useState(0);
  const [delivsPage, setDelivsPage]       = useState(1);
  const [delivsLoading, setDelivsLoading] = useState(false);
  const [dFilterStatus, setDFilterStatus] = useState('');
  const [dFilterType, setDFilterType]     = useState('');
  const [dFilterSubId, setDFilterSubId]   = useState('');
  const [dFilterFrom, setDFilterFrom]     = useState('');
  const [dFilterTo, setDFilterTo]         = useState('');
  const [dFilterEventId, setDFilterEventId] = useState('');

  // Delivery detail drawer
  const [delivDetail, setDelivDetail]       = useState<WebhookDeliveryDetail | null>(null);
  const [delivDetailOpen, setDelivDetailOpen] = useState(false);
  const [delivDetailLoading, setDelivDetailLoading] = useState(false);
  const [expandedAttempts, setExpandedAttempts] = useState<Set<number>>(new Set());

  // ── Health state ─────────────────────────────────────────────────────────────
  const [health, setHealth]           = useState<WebhookHealth | null>(null);
  const [healthLoading, setHealthLoading] = useState(false);

  // ── Event catalog (drives the "Tipo de Evento" pickers) ─────────────────────
  const [eventCatalog, setEventCatalog] = useState<EventCatalogEntry[]>([]);

  useEffect(() => {
    if (!canRead) return;
    webhookService.getEventCatalog()
      .then(res => setEventCatalog(res.data?.data ?? []))
      .catch(() => showToast('error', 'Não foi possível carregar o catálogo de tipos de evento.'));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [canRead]);

  const PAGE_SIZE = 20;

  // ── Load subscriptions ───────────────────────────────────────────────────────
  const loadSubs = useCallback(async () => {
    if (!buId || !canRead) return;
    setSubsLoading(true);
    try {
      const res = await webhookService.listSubscriptions({
        page: subsPage, pageSize: PAGE_SIZE,
        eventType:  subFilterType  || undefined,
        isActive:   subFilterActive === '' ? undefined : subFilterActive === 'true',
      });
      const d = res.data?.data;
      const all: WebhookSubscription[] = d?.data ?? [];
      const filtered = subFilterName
        ? all.filter(s => s.name.toLowerCase().includes(subFilterName.toLowerCase()))
        : all;
      setSubs(filtered);
      setSubsTotal(subFilterName ? filtered.length : (d?.total ?? 0));
    } catch { showToast('error', 'Erro ao carregar webhooks.'); }
    finally { setSubsLoading(false); }
  }, [buId, canRead, subsPage, subFilterType, subFilterActive, subFilterName]);

  useEffect(() => { if (activeTab === 'subscriptions') loadSubs(); }, [loadSubs, activeTab]);
  useEffect(() => { setSubsPage(1); }, [subFilterName, subFilterType, subFilterActive, buId]);

  // ── Load deliveries ──────────────────────────────────────────────────────────
  const loadDelivs = useCallback(async () => {
    if (!buId || !canRead) return;
    setDelivsLoading(true);
    try {
      const res = await webhookService.listDeliveries({
        page: delivsPage, pageSize: PAGE_SIZE,
        status:         dFilterStatus  || undefined,
        eventType:      dFilterType    || undefined,
        subscriptionId: dFilterSubId   ? parseInt(dFilterSubId, 10) : undefined,
        createdAtFrom:  dFilterFrom    || undefined,
        createdAtTo:    dFilterTo      || undefined,
      });
      const d = res.data?.data;
      const all = d?.data ?? [];
      const filtered = dFilterEventId
        ? all.filter((x: any) => x.event_id?.includes(dFilterEventId))
        : all;
      setDelivs(filtered);
      setDelivsTotal(dFilterEventId ? filtered.length : (d?.total ?? 0));
    } catch { showToast('error', 'Erro ao carregar entregas.'); }
    finally { setDelivsLoading(false); }
  }, [buId, canRead, delivsPage, dFilterStatus, dFilterType, dFilterSubId, dFilterFrom, dFilterTo, dFilterEventId]);

  useEffect(() => { if (activeTab === 'deliveries') loadDelivs(); }, [loadDelivs, activeTab]);
  useEffect(() => { setDelivsPage(1); }, [dFilterStatus, dFilterType, dFilterSubId, dFilterFrom, dFilterTo, dFilterEventId, buId]);

  // ── Load health ──────────────────────────────────────────────────────────────
  const loadHealth = useCallback(async () => {
    if (!buId || !canRead) return;
    setHealthLoading(true);
    try {
      const res = await webhookService.getHealth();
      setHealth(res.data?.data ?? null);
    } catch { showToast('error', 'Erro ao carregar health.'); }
    finally { setHealthLoading(false); }
  }, [buId, canRead]);

  useEffect(() => { if (activeTab === 'health') loadHealth(); }, [loadHealth, activeTab]);

  // ── Open delivery detail ─────────────────────────────────────────────────────
  const openDelivDetail = async (id: number) => {
    setDelivDetailOpen(true); setDelivDetailLoading(true); setDelivDetail(null);
    setExpandedAttempts(new Set());
    try {
      const res = await webhookService.getDelivery(id);
      setDelivDetail(res.data?.data ?? null);
    } catch { showToast('error', 'Erro ao carregar detalhe.'); }
    finally { setDelivDetailLoading(false); }
  };

  const toggleAttempt = (id: number) => {
    setExpandedAttempts(prev => {
      const s = new Set(prev);
      s.has(id) ? s.delete(id) : s.add(id);
      return s;
    });
  };

  // ── Retry / Cancel delivery ──────────────────────────────────────────────────
  const handleRetry = async (id: number) => {
    if (!window.confirm('Reprocessar esta entrega (mover para PENDING)?')) return;
    try {
      await webhookService.retryDelivery(id);
      showToast('success', 'Entrega reprocessada. O worker enviará em breve.');
      loadDelivs();
      if (delivDetail?.id === id) openDelivDetail(id);
    } catch (err: any) {
      showToast('error', err.response?.data?.error ?? 'Erro ao reprocessar.');
    }
  };

  const handleCancel = async (id: number) => {
    if (!window.confirm('Cancelar esta entrega?')) return;
    try {
      await webhookService.cancelDelivery(id);
      showToast('success', 'Entrega cancelada.');
      loadDelivs();
      if (delivDetail?.id === id) openDelivDetail(id);
    } catch (err: any) {
      showToast('error', err.response?.data?.error ?? 'Erro ao cancelar.');
    }
  };

  // ── Subscription CRUD ────────────────────────────────────────────────────────
  const openCreate = () => {
    setForm(emptyForm()); setCreateEventTypes([]); setFormMode('create'); setEditingId(null); setFormOpen(true);
  };

  const openEdit = (sub: WebhookSubscription) => {
    setForm({
      name: sub.name, description: sub.description ?? '',
      eventType: sub.event_type, targetUrl: sub.target_url,
      httpMethod: sub.http_method, headersJson: sub.headers_json ?? '',
      secret: '', signatureAlgorithm: sub.signature_algorithm,
      isActive: sub.is_active, timeoutMs: sub.timeout_ms,
      maxRetries: sub.max_retries, retryStrategyJson: sub.retry_strategy_json ?? '',
      statusFilter: sub.status_filter ?? '', filterJson: sub.filter_json ?? '',
    });
    setFormMode('edit'); setEditingId(sub.id); setFormOpen(true);
  };

  // The event type(s) currently relevant to the open form — used to decide
  // whether the ciclo status-filter section applies (create can target several).
  const activeFormEventTypes = formMode === 'create' ? createEventTypes : (form.eventType ? [form.eventType] : []);

  useEffect(() => {
    if (formMode === 'create' && form.statusFilter && !createEventTypes.some(t => t.startsWith('ciclo.'))) {
      setForm(f => ({ ...f, statusFilter: '' }));
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [createEventTypes, formMode]);

  const validateForm = (): string | null => {
    if (!form.name.trim())      return 'Nome é obrigatório.';
    if (formMode === 'create' && createEventTypes.length === 0) return 'Selecione ao menos um tipo de evento.';
    if (formMode === 'edit' && !form.eventType.trim()) return 'Tipo de evento é obrigatório.';
    if (!form.targetUrl.trim()) return 'URL de destino é obrigatória.';
    if (!/^https?:\/\//i.test(form.targetUrl)) return 'URL deve começar com http:// ou https://';
    if (formMode === 'create' && !form.secret.trim()) return 'Secret é obrigatório na criação.';
    if (form.headersJson && form.headersJson.trim()) {
      try { JSON.parse(form.headersJson); } catch { return 'Headers JSON inválido.'; }
    }
    if (form.retryStrategyJson && form.retryStrategyJson.trim()) {
      try { JSON.parse(form.retryStrategyJson); } catch { return 'Retry Strategy JSON inválido.'; }
    }
    if (form.filterJson && form.filterJson.trim()) {
      try { JSON.parse(form.filterJson); } catch { return 'Filtro Avançado (JSON) inválido.'; }
    }
    return null;
  };

  const handleSaveSub = async () => {
    const err = validateForm();
    if (err) { showToast('error', err); return; }
    setFormSaving(true);
    try {
      if (formMode === 'create') {
        const results = await Promise.allSettled(
          createEventTypes.map(eventType => webhookService.createSubscription({ ...form, eventType })),
        );
        const okCount = results.filter(r => r.status === 'fulfilled').length;
        const failed = createEventTypes.filter((_, i) => results[i].status === 'rejected');
        if (failed.length === 0) {
          showToast('success', `${okCount} webhook${okCount !== 1 ? 's' : ''} criado${okCount !== 1 ? 's' : ''} com sucesso.`);
        } else if (okCount === 0) {
          showToast('error', `Falha ao criar todos os webhooks (${failed.join(', ')}).`);
        } else {
          showToast('error', `${okCount} criado(s), mas falhou para: ${failed.join(', ')}.`);
        }
      } else if (editingId !== null) {
        const payload: UpdateSubscriptionPayload = {
          name: form.name, description: form.description,
          targetUrl: form.targetUrl, httpMethod: form.httpMethod,
          headersJson: form.headersJson || null,
          isActive: form.isActive, timeoutMs: form.timeoutMs, maxRetries: form.maxRetries,
          retryStrategyJson: form.retryStrategyJson || null,
          statusFilter: form.statusFilter || null, filterJson: form.filterJson || null,
        };
        if (form.secret?.trim()) payload.secret = form.secret;
        await webhookService.updateSubscription(editingId, payload);
        showToast('success', 'Webhook atualizado.');
      }
      setFormOpen(false);
      loadSubs();
    } catch (err: any) {
      showToast('error', err.response?.data?.error ?? 'Erro ao salvar webhook.');
    } finally { setFormSaving(false); }
  };

  const handleToggle = async (sub: WebhookSubscription) => {
    if (!canUpdate) return;
    try {
      await webhookService.toggleSubscription(sub.id);
      showToast('success', sub.is_active ? 'Webhook inativado.' : 'Webhook ativado.');
      loadSubs();
    } catch { showToast('error', 'Erro ao alterar status.'); }
  };

  const askDelete = (sub: WebhookSubscription) => {
    setConfirmDeleteId(sub.id); setConfirmDelName(sub.name);
  };

  const handleDelete = async () => {
    if (!confirmDeleteId) return;
    try {
      await webhookService.deleteSubscription(confirmDeleteId);
      showToast('success', 'Webhook excluído.');
      setConfirmDeleteId(null);
      loadSubs();
    } catch { showToast('error', 'Erro ao excluir webhook.'); }
  };

  // ── Access guard ─────────────────────────────────────────────────────────────
  if (!canRead) {
    return (
      <div className="flex flex-col items-center justify-center py-20 bg-white rounded-xl border border-border">
        <Webhook className="w-10 h-10 text-muted-foreground/40 mb-3" />
        <p className="text-sm font-semibold">Acesso negado</p>
        <p className="text-xs text-muted-foreground mt-1">
          Permissão <strong>webhook_events.read</strong> necessária.
        </p>
      </div>
    );
  }

  const subsTotalPages = Math.max(1, Math.ceil(subsTotal / PAGE_SIZE));
  const delivsTotalPages = Math.max(1, Math.ceil(delivsTotal / PAGE_SIZE));

  // ── Render ────────────────────────────────────────────────────────────────────
  return (
    <div className="space-y-5">
      {/* Toasts */}
      <div className="fixed top-4 right-4 z-50 w-80">
        {toasts.map(t => <Toast key={t.id} toast={t} onClose={removeToast} />)}
      </div>

      {/* Header */}
      <div className="flex items-center justify-between">
        <div className="flex items-center gap-2.5">
          <Webhook className="w-5 h-5 text-primary" />
          <div>
            <h1 className="text-xl font-bold text-slate-800">Webhooks de Eventos</h1>
            <p className="text-sm text-slate-500 mt-0.5">Subscriptions, entregas e monitoramento do dispatcher</p>
          </div>
        </div>
        <button
          onClick={() => activeTab === 'subscriptions' ? loadSubs() : activeTab === 'deliveries' ? loadDelivs() : loadHealth()}
          title="Atualizar"
          className="p-1.5 rounded-md text-muted-foreground hover:text-foreground hover:bg-slate-100"
        >
          <RefreshCw className="w-4 h-4" />
        </button>
      </div>

      {/* Tabs */}
      <div className="flex items-center gap-1 border-b border-border">
        {(['subscriptions', 'deliveries', 'health'] as const).map(tab => (
          <button
            key={tab}
            onClick={() => setActiveTab(tab)}
            className={`px-4 py-2.5 text-xs font-semibold border-b-2 transition-colors ${
              activeTab === tab
                ? 'border-primary text-primary'
                : 'border-transparent text-muted-foreground hover:text-foreground'
            }`}
          >
            {tab === 'subscriptions' ? 'Webhooks' : tab === 'deliveries' ? 'Entregas' : 'Health'}
          </button>
        ))}
      </div>

      {/* ===================================================================== */}
      {/* TAB: SUBSCRIPTIONS */}
      {/* ===================================================================== */}
      {activeTab === 'subscriptions' && (
        <div className="space-y-4">
          {/* Filters + Create */}
          <div className="flex flex-col sm:flex-row gap-3 items-start sm:items-center justify-between">
            <div className="flex flex-wrap gap-2 flex-1">
              <div className="relative min-w-[180px]">
                <Search className="w-3.5 h-3.5 text-muted-foreground absolute left-2.5 top-1/2 -translate-y-1/2" />
                <input
                  type="text" value={subFilterName} onChange={e => setSubFilterName(e.target.value)}
                  placeholder="Buscar por nome..."
                  className="pl-8 pr-3 py-2 text-xs border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 w-full"
                />
              </div>
              <SearchableSelect
                className="min-w-[200px]"
                value={subFilterType} onChange={setSubFilterType}
                placeholder="Todos os tipos" emptyLabel="Todos os tipos"
                options={eventCatalog.map(t => ({ value: t.eventType, label: t.eventType }))}
              />
              <select value={subFilterActive} onChange={e => setSubFilterActive(e.target.value)}
                className="px-3 py-2 text-xs border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 text-slate-700">
                <option value="">Todos os status</option>
                <option value="true">Ativo</option>
                <option value="false">Inativo</option>
              </select>
            </div>
            {canCreate && (
              <button onClick={openCreate}
                className="flex items-center gap-1.5 bg-primary hover:bg-primary/90 text-white text-xs font-bold px-4 py-2 rounded-lg shadow-sm whitespace-nowrap">
                <Plus className="w-3.5 h-3.5" /> Novo Webhook
              </button>
            )}
          </div>

          {/* Table */}
          <div className="rounded-xl border border-border bg-white overflow-hidden shadow-sm">
            {subsLoading ? (
              <SkeletonTable rows={6} columns={7} className="border-0 rounded-none shadow-none" />
            ) : subs.length === 0 ? (
              <div className="flex flex-col items-center justify-center py-16">
                <Webhook className="w-10 h-10 text-muted-foreground/30 mb-3" />
                <p className="text-sm font-semibold">Nenhum webhook encontrado.</p>
                {canCreate && <p className="text-xs text-muted-foreground mt-1">Clique em "Novo Webhook" para criar o primeiro.</p>}
              </div>
            ) : (
              <div className="overflow-x-auto">
                <table className="w-full text-sm">
                  <thead className="border-b border-border bg-slate-50">
                    <tr>
                      {['ID', 'Nome', 'Tipo de Evento', 'URL Destino', 'Método', 'Retries', 'Status', 'Ações'].map(h => (
                        <th key={h} className="px-4 py-3 text-left text-[10px] font-bold text-slate-500 uppercase tracking-wider whitespace-nowrap">{h}</th>
                      ))}
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-border">
                    {subs.map(sub => (
                      <tr key={sub.id} className="hover:bg-slate-50/80 transition-colors">
                        <td className="px-4 py-3 text-xs text-muted-foreground">{sub.id}</td>
                        <td className="px-4 py-3">
                          <p className="text-xs font-semibold text-foreground">{sub.name}</p>
                          {sub.description && <p className="text-[10px] text-muted-foreground truncate max-w-[160px]">{sub.description}</p>}
                        </td>
                        <td className="px-4 py-3">
                          <span className="font-mono text-[11px] bg-slate-100 text-slate-700 px-1.5 py-0.5 rounded">{sub.event_type}</span>
                        </td>
                        <td className="px-4 py-3 text-xs text-slate-600 max-w-[200px]">
                          <span className="truncate block" title={sub.target_url}>{sub.target_url}</span>
                        </td>
                        <td className="px-4 py-3">
                          <span className="text-[10px] font-semibold bg-indigo-50 text-indigo-600 px-1.5 py-0.5 rounded">{sub.http_method}</span>
                        </td>
                        <td className="px-4 py-3 text-xs text-center text-slate-600">{sub.max_retries}</td>
                        <td className="px-4 py-3">
                          <span className={`text-[10px] font-bold px-2 py-0.5 rounded-full ${sub.is_active ? 'bg-green-100 text-green-700' : 'bg-slate-100 text-slate-500'}`}>
                            {sub.is_active ? 'Ativo' : 'Inativo'}
                          </span>
                        </td>
                        <td className="px-4 py-3">
                          <div className="flex items-center gap-1">
                            {canUpdate && (
                              <>
                                <button onClick={() => openEdit(sub)} title="Editar"
                                  className="p-1.5 text-muted-foreground hover:text-primary hover:bg-primary/10 rounded-md transition">
                                  <Edit2 className="w-3.5 h-3.5" />
                                </button>
                                <button onClick={() => handleToggle(sub)} title={sub.is_active ? 'Inativar' : 'Ativar'}
                                  className="p-1.5 text-muted-foreground hover:text-amber-500 hover:bg-amber-50 rounded-md transition">
                                  {sub.is_active ? <ToggleRight className="w-3.5 h-3.5" /> : <ToggleLeft className="w-3.5 h-3.5" />}
                                </button>
                              </>
                            )}
                            <button onClick={() => { setActiveTab('deliveries'); setDFilterSubId(String(sub.id)); }}
                              title="Ver entregas"
                              className="p-1.5 text-muted-foreground hover:text-blue-500 hover:bg-blue-50 rounded-md transition">
                              <Eye className="w-3.5 h-3.5" />
                            </button>
                            {canDelete && (
                              <button onClick={() => askDelete(sub)} title="Excluir"
                                className="p-1.5 text-muted-foreground hover:text-danger hover:bg-red-50 rounded-md transition">
                                <Trash2 className="w-3.5 h-3.5" />
                              </button>
                            )}
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </div>
          <Pagination page={subsPage} totalPages={subsTotalPages} total={subsTotal} pageSize={PAGE_SIZE} onPageChange={setSubsPage} showGoTo className="mt-2" />
        </div>
      )}

      {/* ===================================================================== */}
      {/* TAB: DELIVERIES */}
      {/* ===================================================================== */}
      {activeTab === 'deliveries' && (
        <div className="space-y-4">
          {/* Filters */}
          <div className="flex flex-wrap gap-2">
            <select value={dFilterStatus} onChange={e => setDFilterStatus(e.target.value)}
              className="px-3 py-2 text-xs border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 text-slate-700">
              <option value="">Todos os status</option>
              {DELIVERY_STATUSES.map(s => <option key={s} value={s}>{s}</option>)}
            </select>
            <div className="relative">
              <Search className="w-3.5 h-3.5 text-muted-foreground absolute left-2.5 top-1/2 -translate-y-1/2" />
              <input type="text" value={dFilterType} onChange={e => setDFilterType(e.target.value)}
                placeholder="Tipo de evento..."
                className="pl-8 pr-3 py-2 text-xs border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 w-[180px]" />
            </div>
            <input type="text" value={dFilterSubId} onChange={e => setDFilterSubId(e.target.value)}
              placeholder="ID da subscription..."
              className="px-3 py-2 text-xs border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 w-[160px]" />
            <input type="text" value={dFilterEventId} onChange={e => setDFilterEventId(e.target.value)}
              placeholder="Event ID (parcial)..."
              className="px-3 py-2 text-xs border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 w-[200px]" />
            <input type="date" value={dFilterFrom} onChange={e => setDFilterFrom(e.target.value)}
              className="px-3 py-2 text-xs border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25" />
            <input type="date" value={dFilterTo} onChange={e => setDFilterTo(e.target.value)}
              className="px-3 py-2 text-xs border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25" />
            {(dFilterStatus || dFilterType || dFilterSubId || dFilterEventId || dFilterFrom || dFilterTo) && (
              <button onClick={() => { setDFilterStatus(''); setDFilterType(''); setDFilterSubId(''); setDFilterEventId(''); setDFilterFrom(''); setDFilterTo(''); }}
                className="px-3 py-2 text-xs text-muted-foreground hover:text-danger border border-slate-200 rounded-lg hover:border-red-200 transition">
                Limpar filtros
              </button>
            )}
          </div>

          {/* Table */}
          <div className="rounded-xl border border-border bg-white overflow-hidden shadow-sm">
            {delivsLoading ? (
              <SkeletonTable rows={8} columns={7} className="border-0 rounded-none shadow-none" />
            ) : delivs.length === 0 ? (
              <div className="flex flex-col items-center justify-center py-16">
                <Activity className="w-10 h-10 text-muted-foreground/30 mb-3" />
                <p className="text-sm font-semibold">Nenhuma entrega encontrada.</p>
              </div>
            ) : (
              <div className="overflow-x-auto">
                <table className="w-full text-sm">
                  <thead className="border-b border-border bg-slate-50">
                    <tr>
                      {['ID', 'Event ID', 'Tipo', 'Sub ID', 'Status', 'Tentativas', 'Próximo Retry', 'Criado em', 'Ações'].map(h => (
                        <th key={h} className="px-4 py-3 text-left text-[10px] font-bold text-slate-500 uppercase tracking-wider whitespace-nowrap">{h}</th>
                      ))}
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-border">
                    {delivs.map((d: any) => (
                      <tr key={d.id} className="hover:bg-slate-50/80 transition-colors">
                        <td className="px-4 py-3 text-xs text-muted-foreground">{d.id}</td>
                        <td className="px-4 py-3 text-[10px] font-mono text-slate-600 max-w-[140px]">
                          <span className="truncate block" title={d.event_id}>{d.event_id}</span>
                        </td>
                        <td className="px-4 py-3">
                          <span className="font-mono text-[11px] bg-slate-100 text-slate-700 px-1.5 py-0.5 rounded">{d.event_type}</span>
                        </td>
                        <td className="px-4 py-3 text-xs text-muted-foreground">{d.subscription_id}</td>
                        <td className="px-4 py-3">
                          <span className={`text-[10px] font-bold px-2 py-0.5 rounded-full ${deliveryStatusColor(d.status)}`}>{d.status}</span>
                        </td>
                        <td className="px-4 py-3 text-xs text-center">{d.attempts_count}</td>
                        <td className="px-4 py-3 text-xs text-slate-600 whitespace-nowrap">
                          {d.next_retry_at ? fmtDt(d.next_retry_at) : '—'}
                        </td>
                        <td className="px-4 py-3 text-xs text-slate-600 whitespace-nowrap">{fmtDt(d.created_at)}</td>
                        <td className="px-4 py-3">
                          <div className="flex items-center gap-1">
                            <button onClick={() => openDelivDetail(d.id)} title="Ver detalhe"
                              className="p-1.5 text-muted-foreground hover:text-primary hover:bg-primary/10 rounded-md transition">
                              <Eye className="w-3.5 h-3.5" />
                            </button>
                            {canUpdate && ['FAILED', 'DEAD_LETTER'].includes(d.status) && (
                              <button onClick={() => handleRetry(d.id)} title="Reprocessar"
                                className="p-1.5 text-muted-foreground hover:text-green-600 hover:bg-green-50 rounded-md transition">
                                <RotateCcw className="w-3.5 h-3.5" />
                              </button>
                            )}
                            {canUpdate && ['PENDING', 'RETRY_SCHEDULED'].includes(d.status) && (
                              <button onClick={() => handleCancel(d.id)} title="Cancelar"
                                className="p-1.5 text-muted-foreground hover:text-danger hover:bg-red-50 rounded-md transition">
                                <XCircle className="w-3.5 h-3.5" />
                              </button>
                            )}
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </div>
          <Pagination page={delivsPage} totalPages={delivsTotalPages} total={delivsTotal} pageSize={PAGE_SIZE} onPageChange={setDelivsPage} showGoTo className="mt-2" />
        </div>
      )}

      {/* ===================================================================== */}
      {/* TAB: HEALTH */}
      {/* ===================================================================== */}
      {activeTab === 'health' && (
        <div className="space-y-5">
          {healthLoading ? (
            <SkeletonTable rows={3} columns={4} className="border-0 shadow-none" />
          ) : !health ? (
            <div className="flex flex-col items-center justify-center py-16">
              <AlertTriangle className="w-10 h-10 text-muted-foreground/30 mb-3" />
              <p className="text-sm font-semibold">Dados de health indisponíveis.</p>
            </div>
          ) : (
            <>
              {/* Worker status */}
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
                {[
                  { label: 'Worker habilitado', value: health.worker_enabled ? 'SIM' : 'NÃO', ok: health.worker_enabled },
                  { label: 'Worker em execução', value: health.worker_running  ? 'SIM' : 'NÃO', ok: health.worker_running  },
                ].map(({ label, value, ok }) => (
                  <div key={label} className="flex items-center gap-3 bg-white rounded-xl border border-border p-4 shadow-sm">
                    {ok ? <CheckCircle className="w-5 h-5 text-green-500 flex-shrink-0" /> : <Clock className="w-5 h-5 text-slate-400 flex-shrink-0" />}
                    <div>
                      <p className="text-[10px] font-bold text-muted-foreground uppercase tracking-wide">{label}</p>
                      <p className={`text-sm font-bold mt-0.5 ${ok ? 'text-green-600' : 'text-slate-500'}`}>{value}</p>
                    </div>
                  </div>
                ))}
              </div>

              {/* Delivery counts */}
              <div>
                <p className="text-xs font-bold text-muted-foreground uppercase tracking-wide mb-3">Entregas por Status</p>
                <div className="grid grid-cols-2 sm:grid-cols-4 gap-3">
                  {DELIVERY_STATUSES.map(status => (
                    <div key={status} className="bg-white rounded-xl border border-border p-4 shadow-sm">
                      <p className="text-[10px] font-bold text-muted-foreground uppercase tracking-wide">{status}</p>
                      <p className="text-2xl font-bold text-foreground mt-1">{health.deliveries[status] ?? 0}</p>
                      <span className={`mt-2 inline-block text-[10px] font-bold px-1.5 py-0.5 rounded-full ${deliveryStatusColor(status)}`}>{status}</span>
                    </div>
                  ))}
                </div>
              </div>
            </>
          )}
        </div>
      )}

      {/* ===================================================================== */}
      {/* DRAWER: Subscription Form */}
      {/* ===================================================================== */}
      <AppDrawer
        open={formOpen}
        onClose={() => setFormOpen(false)}
        title={formMode === 'create' ? 'Novo Webhook' : 'Editar Webhook'}
        size="lg"
        footer={
          <div className="flex gap-2 justify-end">
            <button onClick={() => setFormOpen(false)}
              className="px-4 py-2 text-xs font-semibold border border-border rounded-lg hover:bg-slate-50">
              Cancelar
            </button>
            <button onClick={handleSaveSub} disabled={formSaving}
              className="px-5 py-2 text-xs font-bold bg-primary hover:bg-primary/90 text-white rounded-lg disabled:opacity-60">
              {formSaving ? 'Salvando...' : formMode === 'create' ? 'Criar Webhook' : 'Salvar Alterações'}
            </button>
          </div>
        }
      >
        <div className="space-y-4 text-sm" key={`sub-form-${formMode}-${editingId ?? 'new'}`}>
          <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
            {/* Name */}
            <div className="sm:col-span-2 space-y-1">
              <label className="text-xs font-bold text-foreground block">Nome <span className="text-danger">*</span></label>
              <input type="text" value={form.name} onChange={e => setForm(f => ({ ...f, name: e.target.value }))}
                placeholder="ex: Middleware BI — ciclo.criado"
                className="w-full text-xs border border-border rounded-lg px-3 py-2 focus:ring-1 focus:ring-primary focus:border-primary" />
            </div>
            {/* Description */}
            <div className="sm:col-span-2 space-y-1">
              <label className="text-xs font-bold text-foreground block">Descrição</label>
              <input type="text" value={form.description ?? ''} onChange={e => setForm(f => ({ ...f, description: e.target.value }))}
                placeholder="Finalidade desta subscription..."
                className="w-full text-xs border border-border rounded-lg px-3 py-2 focus:ring-1 focus:ring-primary focus:border-primary" />
            </div>
            {/* Event Type */}
            <div className="sm:col-span-2 space-y-1">
              <label className="text-xs font-bold text-foreground block">
                Tipo(s) de Evento <span className="text-danger">*</span>
              </label>
              {formMode === 'create' ? (
                <>
                  <SearchableMultiSelect
                    title="Selecionar tipos de evento"
                    searchPlaceholder="Pesquisar tipo de evento..."
                    placeholder={eventCatalog.length === 0 ? 'Carregando tipos de evento...' : 'Selecione um ou mais tipos...'}
                    loading={eventCatalog.length === 0}
                    values={createEventTypes}
                    onChange={setCreateEventTypes}
                    options={eventCatalog.map(t => ({ value: t.eventType, label: t.eventType, description: t.description }))}
                  />
                  <p className="text-[10px] text-muted-foreground">
                    Selecionar mais de um tipo cria uma subscription para cada um, todas com a mesma URL/secret/config abaixo — útil quando vários eventos vão para o mesmo destino.
                  </p>
                </>
              ) : (
                <>
                  <SearchableSelect
                    disabled
                    value={form.eventType} onChange={() => {}}
                    options={[{ value: form.eventType, label: form.eventType }]}
                  />
                  <p className="text-[10px] text-muted-foreground">
                    {eventCatalog.find(t => t.eventType === form.eventType)?.description
                      ? `${eventCatalog.find(t => t.eventType === form.eventType)?.description} — o tipo de evento não pode ser alterado depois de criado.`
                      : 'O tipo de evento não pode ser alterado depois de criado.'}
                  </p>
                </>
              )}
            </div>
            {/* HTTP Method */}
            <div className="space-y-1">
              <label className="text-xs font-bold text-foreground block">Método HTTP</label>
              <select value={form.httpMethod} onChange={e => setForm(f => ({ ...f, httpMethod: e.target.value }))}
                className="w-full text-xs border border-border rounded-lg px-3 py-2 focus:ring-1 focus:ring-primary focus:border-primary bg-white">
                {['POST', 'PUT', 'PATCH'].map(m => <option key={m} value={m}>{m}</option>)}
              </select>
            </div>
            {/* Target URL */}
            <div className="sm:col-span-2 space-y-1">
              <label className="text-xs font-bold text-foreground block">URL de Destino <span className="text-danger">*</span></label>
              <input type="url" value={form.targetUrl} onChange={e => setForm(f => ({ ...f, targetUrl: e.target.value }))}
                placeholder="https://middleware.example.com/webhooks/handler"
                className="w-full text-xs border border-border rounded-lg px-3 py-2 focus:ring-1 focus:ring-primary focus:border-primary" />
            </div>
            {/* Secret */}
            <div className="sm:col-span-2 space-y-1">
              <label className="text-xs font-bold text-foreground block">
                Secret {formMode === 'create' ? <span className="text-danger">*</span> : <span className="text-muted-foreground font-normal">(deixar em branco para manter o atual)</span>}
              </label>
              <input type="password" value={form.secret} onChange={e => setForm(f => ({ ...f, secret: e.target.value }))}
                placeholder={formMode === 'create' ? 'Segredo para assinatura HMAC-SHA256' : '••••••••'}
                className="w-full text-xs border border-border rounded-lg px-3 py-2 focus:ring-1 focus:ring-primary focus:border-primary" />
              <p className="text-[10px] text-muted-foreground">Criptografado com AES-256-GCM. Nunca exposto pela API.</p>
            </div>
            {/* Timeout */}
            <div className="space-y-1">
              <label className="text-xs font-bold text-foreground block">Timeout (ms)</label>
              <input type="number" value={form.timeoutMs} min={1000} max={60000}
                onChange={e => setForm(f => ({ ...f, timeoutMs: parseInt(e.target.value, 10) || 10000 }))}
                className="w-full text-xs border border-border rounded-lg px-3 py-2 focus:ring-1 focus:ring-primary focus:border-primary" />
            </div>
            {/* Max Retries */}
            <div className="space-y-1">
              <label className="text-xs font-bold text-foreground block">Máx. Retentativas</label>
              <input type="number" value={form.maxRetries} min={0} max={10}
                onChange={e => setForm(f => ({ ...f, maxRetries: parseInt(e.target.value, 10) || 0 }))}
                className="w-full text-xs border border-border rounded-lg px-3 py-2 focus:ring-1 focus:ring-primary focus:border-primary" />
            </div>
            {/* Headers Adicionais */}
            <div className="sm:col-span-2 space-y-1">
              <label className="text-xs font-bold text-foreground block">Headers Adicionais</label>
              <KeyValueEditor
                value={form.headersJson ?? ''}
                onChange={headersJson => setForm(f => ({ ...f, headersJson }))}
                keyPlaceholder="ex: X-Custom-Header" valuePlaceholder="ex: valor"
                addLabel="Adicionar header"
                emptyHint="Nenhum header adicional configurado."
              />
            </div>
            {/* Status Filter — only meaningful for ciclo.* events */}
            {activeFormEventTypes.some(t => t.startsWith('ciclo.')) && (
              <div className="sm:col-span-2 space-y-1">
                <label className="text-xs font-bold text-foreground block">Filtro de Status (opcional)</label>
                <div className="flex flex-wrap gap-x-4 gap-y-1.5 p-3 bg-slate-50 rounded-lg border border-border">
                  {CICLO_STATUS_OPTIONS.map(opt => {
                    const selected = (form.statusFilter ?? '').split(',').map(s => s.trim()).filter(Boolean);
                    const checked = selected.includes(opt.value);
                    return (
                      <label key={opt.value} className="flex items-center gap-1.5 text-xs text-foreground cursor-pointer">
                        <input
                          type="checkbox" checked={checked} className="accent-primary w-3.5 h-3.5"
                          onChange={e => {
                            const next = e.target.checked
                              ? [...selected, opt.value]
                              : selected.filter(v => v !== opt.value);
                            setForm(f => ({ ...f, statusFilter: next.join(',') }));
                          }}
                        />
                        {opt.label}
                      </label>
                    );
                  })}
                </div>
                <p className="text-[10px] text-muted-foreground">Só dispara quando o status do ciclo estiver marcado. Deixe tudo desmarcado para não filtrar.</p>
              </div>
            )}
            {/* Filtro Avançado */}
            <div className="sm:col-span-2 space-y-1">
              <label className="text-xs font-bold text-foreground block">Filtro Avançado (opcional)</label>
              <KeyValueEditor
                value={form.filterJson ?? ''}
                onChange={filterJson => setForm(f => ({ ...f, filterJson }))}
                keyPlaceholder="ex: projetoId" valuePlaceholder="ex: 123"
                addLabel="Adicionar condição" arrayValues
                emptyHint="Nenhuma condição configurada — dispara para qualquer evento do tipo escolhido."
              />
              <p className="text-[10px] text-muted-foreground">Só dispara quando todos os campos informados baterem com os dados do evento. Para aceitar mais de um valor, separe por vírgula no campo Valor.</p>
            </div>
            {/* Retry Strategy */}
            <div className="sm:col-span-2 space-y-1">
              <label className="text-xs font-bold text-foreground block">Estratégia de Retentativa (opcional)</label>
              <RetryStrategyEditor
                value={form.retryStrategyJson ?? ''}
                onChange={retryStrategyJson => setForm(f => ({ ...f, retryStrategyJson }))}
              />
            </div>
            {/* Is Active */}
            <div className="sm:col-span-2 flex items-center justify-between p-3 bg-slate-50 rounded-lg border border-border">
              <div>
                <p className="text-xs font-bold text-foreground">Ativo</p>
                <p className="text-[10px] text-muted-foreground">Se desativado, o dispatcher ignorará esta subscription.</p>
              </div>
              <input type="checkbox" checked={form.isActive} onChange={e => setForm(f => ({ ...f, isActive: e.target.checked }))}
                className="accent-primary w-4 h-4 cursor-pointer" />
            </div>
          </div>
        </div>
      </AppDrawer>

      {/* ===================================================================== */}
      {/* DRAWER: Delivery Detail */}
      {/* ===================================================================== */}
      <AppDrawer
        open={delivDetailOpen}
        onClose={() => setDelivDetailOpen(false)}
        title="Detalhe da Entrega"
        size="xl"
        footer={
          <div className="flex items-center gap-2 justify-between w-full">
            <div className="flex gap-2">
              {canUpdate && delivDetail && ['FAILED', 'DEAD_LETTER'].includes(delivDetail.status) && (
                <button onClick={() => handleRetry(delivDetail.id)}
                  className="flex items-center gap-1.5 px-3 py-2 text-xs font-semibold bg-green-50 hover:bg-green-100 text-green-700 border border-green-200 rounded-lg">
                  <RotateCcw className="w-3.5 h-3.5" /> Reprocessar
                </button>
              )}
              {canUpdate && delivDetail && ['PENDING', 'RETRY_SCHEDULED'].includes(delivDetail.status) && (
                <button onClick={() => handleCancel(delivDetail.id)}
                  className="flex items-center gap-1.5 px-3 py-2 text-xs font-semibold bg-red-50 hover:bg-red-100 text-danger border border-red-200 rounded-lg">
                  <XCircle className="w-3.5 h-3.5" /> Cancelar
                </button>
              )}
            </div>
            <button onClick={() => setDelivDetailOpen(false)}
              className="px-4 py-2 text-xs font-semibold border border-border rounded-lg hover:bg-slate-50">
              Fechar
            </button>
          </div>
        }
      >
        {delivDetailLoading ? (
          <SkeletonTable rows={5} columns={3} compact className="border-0 shadow-none" />
        ) : !delivDetail ? (
          <p className="text-sm text-center py-8 text-muted-foreground">Entrega não encontrada.</p>
        ) : (
          <div className="space-y-5 text-sm">
            {/* Header info */}
            <div className="grid grid-cols-2 gap-3">
              {[
                ['ID', delivDetail.id],
                ['Status', delivDetail.status],
                ['Tipo', delivDetail.event_type],
                ['Subscription', delivDetail.subscription_id],
                ['Tentativas', delivDetail.attempts_count],
                ['Enviado em', fmtDt(delivDetail.dispatched_at)],
                ['Criado em', fmtDt(delivDetail.created_at)],
                ['Correlation ID', delivDetail.correlation_id ?? '—'],
                ['Idempotency Key', delivDetail.idempotency_key],
                ['Event ID', delivDetail.event_id],
              ].map(([label, val]) => (
                <div key={label} className="bg-[#f8fafc] rounded-lg p-2.5 border border-slate-100">
                  <p className="text-[10px] font-bold text-muted-foreground uppercase tracking-wide">{label}</p>
                  <p className="text-xs font-medium text-foreground truncate mt-0.5">{String(val)}</p>
                </div>
              ))}
            </div>

            {/* Status badge */}
            <span className={`inline-block text-[11px] font-bold px-3 py-1 rounded-full ${deliveryStatusColor(delivDetail.status)}`}>
              {delivDetail.status}
            </span>

            {/* Last error */}
            {delivDetail.last_error && (
              <div className="p-3 bg-red-50 border border-red-200 rounded-lg">
                <p className="text-[10px] font-bold text-red-600 uppercase mb-1">Último Erro</p>
                <p className="text-xs text-red-700">{delivDetail.last_error}</p>
              </div>
            )}

            {/* Next retry */}
            {delivDetail.next_retry_at && (
              <div className="p-3 bg-yellow-50 border border-yellow-200 rounded-lg flex items-center gap-2">
                <Clock className="w-4 h-4 text-yellow-600" />
                <p className="text-xs text-yellow-700">Próximo retry: <strong>{fmtDt(delivDetail.next_retry_at)}</strong></p>
              </div>
            )}

            {/* Payload */}
            <div>
              <p className="text-[10px] font-bold text-muted-foreground uppercase tracking-wide mb-1.5">Payload JSON</p>
              <pre className="bg-slate-900 text-green-400 text-[10px] p-3 rounded-lg overflow-auto max-h-52 font-mono leading-relaxed">
                {formatSanitizedJson(delivDetail.payload_json ?? '{}')}
              </pre>
            </div>

            {/* Attempts */}
            {delivDetail.attempts && delivDetail.attempts.length > 0 && (
              <div>
                <p className="text-[10px] font-bold text-muted-foreground uppercase tracking-wide mb-2">
                  Tentativas ({delivDetail.attempts.length})
                </p>
                <div className="space-y-2">
                  {delivDetail.attempts.map(att => (
                    <div key={att.id} className="border border-border rounded-lg overflow-hidden">
                      <button
                        className="w-full flex items-center justify-between px-3 py-2.5 bg-slate-50 hover:bg-slate-100 transition"
                        onClick={() => toggleAttempt(att.id)}
                      >
                        <div className="flex items-center gap-2">
                          <span className="text-[10px] font-bold bg-slate-200 text-slate-600 px-1.5 py-0.5 rounded">#{att.attempt_number}</span>
                          {att.response_status
                            ? <span className={`text-[10px] font-bold px-2 py-0.5 rounded ${att.response_status >= 200 && att.response_status < 300 ? 'bg-green-100 text-green-700' : 'bg-red-100 text-red-700'}`}>HTTP {att.response_status}</span>
                            : <span className="text-[10px] font-bold bg-orange-100 text-orange-600 px-2 py-0.5 rounded">sem resposta</span>
                          }
                          <span className="text-[10px] text-muted-foreground">{att.duration_ms}ms</span>
                          <span className="text-[10px] text-muted-foreground">{fmtDt(att.created_at)}</span>
                        </div>
                        {expandedAttempts.has(att.id) ? <ChevronDown className="w-3.5 h-3.5 text-muted-foreground" /> : <ChevronRight className="w-3.5 h-3.5 text-muted-foreground" />}
                      </button>
                      {expandedAttempts.has(att.id) && (
                        <div className="p-3 space-y-2 bg-white text-xs">
                          <p className="text-[10px] text-muted-foreground"><strong>URL:</strong> {att.request_url}</p>
                          {att.error_message && <p className="text-danger"><strong>Erro:</strong> {att.error_message}</p>}
                          {att.retry_after_ms && <p className="text-muted-foreground"><strong>Retry-After:</strong> {att.retry_after_ms}ms</p>}
                          {att.request_headers_masked && (
                            <div>
                              <p className="text-[10px] font-bold text-muted-foreground uppercase mb-1">Request Headers (mascarados)</p>
                              <pre className="bg-slate-900 text-blue-300 text-[10px] p-2 rounded font-mono overflow-auto max-h-24">
                                {(() => { try { return JSON.stringify(JSON.parse(att.request_headers_masked), null, 2); } catch { return att.request_headers_masked; } })()}
                              </pre>
                            </div>
                          )}
                          {att.response_body_truncated && (
                            <div>
                              <p className="text-[10px] font-bold text-muted-foreground uppercase mb-1">Response Body (truncado)</p>
                              <pre className="bg-slate-900 text-yellow-300 text-[10px] p-2 rounded font-mono overflow-auto max-h-24">
                                {att.response_body_truncated}
                              </pre>
                            </div>
                          )}
                        </div>
                      )}
                    </div>
                  ))}
                </div>
              </div>
            )}
          </div>
        )}
      </AppDrawer>

      {/* ===================================================================== */}
      {/* Confirm Delete Modal */}
      {/* ===================================================================== */}
      {confirmDeleteId !== null && (
        <div className="fixed inset-0 bg-slate-950/40 flex items-center justify-center z-50 p-4">
          <div className="bg-white rounded-2xl shadow-2xl border border-border w-full max-w-md p-6">
            <div className="flex items-center gap-3 mb-4">
              <AlertTriangle className="w-6 h-6 text-amber-500" />
              <h2 className="text-base font-bold text-foreground">Confirmar Exclusão</h2>
            </div>
            <p className="text-sm text-muted-foreground mb-6">
              Excluir o webhook <strong className="text-foreground">{confirmDelName}</strong>? Esta ação não pode ser desfeita.
            </p>
            <div className="flex justify-end gap-3">
              <button onClick={() => setConfirmDeleteId(null)}
                className="px-4 py-2 text-xs font-semibold border border-border rounded-lg hover:bg-slate-50">
                Cancelar
              </button>
              <button onClick={handleDelete}
                className="px-4 py-2 text-xs font-bold bg-danger hover:bg-danger/90 text-white rounded-lg">
                Excluir
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
};
