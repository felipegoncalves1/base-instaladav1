import React, { useCallback, useEffect, useId, useState } from 'react';
import {
  Webhook, RefreshCw, Plus, Pencil, Trash2, CircleOff, Power,
  Eye, RotateCcw, Ban, CheckCircle, AlertTriangle, Activity,
  ChevronDown, ChevronRight, Clock, Search, Send, ShieldOff,
} from 'lucide-react';
import { z } from 'zod';
import { useAuth } from '../context/AuthContext';
import { SkeletonTable } from '../components/ui/SkeletonTable';
import { AppDrawer } from '../components/AppDrawer';
import { ConfirmDialog } from '../components/ConfirmDialog';
import { KeyValueEditor } from '../components/ui/KeyValueEditor';
import { SearchableSelect } from '../components/SearchableSelect';
import { SearchableMultiSelect } from '../components/SearchableMultiSelect';
import {
  Badge, Button, DataTable, DateRangeFilter, DialogCancelButton, EmptyState, Field, FilterBar, Form, FormErrorSummary, FormField,
  IconButton, Input, PageHeader, Pagination, Select, StatusBadge, Tabs, TabsContent, TabsList, TabsTrigger, notify, useZodForm,
} from '../components/ui';
import type { DataTableColumn } from '../components/ui';
import { formatSanitizedJson } from '../utils/security';
import { formatDateTimeSeconds, formatNumber, pluralize } from '../utils/format';
import { statusLabel, statusOptions } from '../utils/statusRegistry';
import { matchesSearch } from '../utils/search';
import { useDebouncedValue } from '../hooks/useDebouncedValue';
import { cn } from '../lib/utils';
import {
  webhookService,
  type WebhookSubscription,
  type WebhookDelivery,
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

const DELIVERY_STATUSES = ['PENDING', 'IN_FLIGHT', 'DELIVERED', 'FAILED', 'RETRY_SCHEDULED', 'DEAD_LETTER', 'CANCELED'];
const DELIVERY_STATUS_OPTIONS = statusOptions('entregaWebhook', DELIVERY_STATUSES);

// Os status do ciclo da máquina de estados do .NET (backend-dotnet/src/Techub.BaseInstalada.Domain/Ciclos/CicloStateMachine.cs) — status_filter
// only ever compares against ciclo status values, so this is the closed set.
const CICLO_STATUS_OPTIONS = statusOptions('ciclo', [
  'PENDENTE', 'EM_IMPLANTACAO', 'ATIVO', 'EM_PROCESSO_DEVOLUCAO', 'DEVOLVIDO', 'CANCELADO', 'ENCERRADO',
]);

const ACTIVE_OPTIONS = [
  { value: 'true', label: 'Ativo' },
  { value: 'false', label: 'Inativo' },
];

const cardClass = 'rounded-xl border border-slate-200 bg-white shadow-sm';
const codeBlockClass = 'overflow-auto rounded-lg bg-ink p-3 font-mono text-xs leading-relaxed text-ink-foreground';

type TabKey = 'subscriptions' | 'deliveries' | 'health';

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
  const uid = useId().replace(/[^a-zA-Z0-9_-]/g, '');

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
          <p className="text-xs text-slate-600">
            Padrão do sistema: imediato, 1 min, 5 min, 15 min e 1 h, sem variação aleatória.
          </p>
        )}
        {state.delaysSec.map((seconds, i) => {
          const inputId = `tentativa-${uid}-${i}`;
          return (
            <div key={i} className="flex flex-wrap items-center gap-2">
              <label htmlFor={inputId} className="w-24 flex-shrink-0 text-sm font-medium text-slate-700">Tentativa {i + 1}</label>
              <Input
                id={inputId}
                type="number" min={0} max={86400} value={seconds}
                onChange={(e) => updateAttempt(i, parseInt(e.target.value, 10) || 0)}
                aria-describedby={`${inputId}-unidade`}
                size="sm"
                className="w-28"
              />
              <span id={`${inputId}-unidade`} className="text-sm text-slate-600">segundos de espera</span>
              <IconButton
                label={`Remover tentativa ${i + 1}`}
                icon={<Trash2 />}
                size="md"
                className="ml-auto"
                onClick={() => removeAttempt(i)}
              />
            </div>
          );
        })}
        <Button variant="link" size="sm" leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />} onClick={addAttempt}>
          Adicionar tentativa
        </Button>
      </div>
      <div className="flex flex-wrap items-center gap-2 border-t border-slate-200 pt-3">
        <label htmlFor={`jitter-${uid}`} className="w-24 flex-shrink-0 text-sm font-medium text-slate-700">Variação (%)</label>
        <Input
          id={`jitter-${uid}`}
          type="number" min={0} max={100} value={state.jitterPercent}
          onChange={(e) => emit({ ...state, jitterPercent: e.target.value === '' ? '' : parseInt(e.target.value, 10) || 0 })}
          placeholder="0"
          aria-describedby={`jitter-${uid}-ajuda`}
          size="sm"
          className="w-28"
        />
        <span id={`jitter-${uid}-ajuda`} className="min-w-0 flex-1 text-xs text-slate-600">
          Variação aleatória (jitter) que evita várias entregas tentarem no mesmo instante. Recomendado: 20.
        </span>
      </div>
    </div>
  );
};

// ─── Formulário do webhook (react-hook-form + zod, UX-015) ─────────────────────

const isValidJson = (v: string) => {
  if (!v || !v.trim()) return true;
  try { JSON.parse(v); return true; } catch { return false; }
};

const webhookSchema = z.object({
  mode: z.enum(['create', 'edit']),
  name: z.string().refine(v => v.trim().length > 0, 'Nome é obrigatório.'),
  description: z.string(),
  eventTypes: z.array(z.string()),
  eventType: z.string(),
  httpMethod: z.string(),
  targetUrl: z.string(),
  secret: z.string(),
  timeoutMs: z.number(),
  maxRetries: z.number(),
  headersJson: z.string().refine(isValidJson, 'Cabeçalhos em formato JSON inválido.'),
  retryStrategyJson: z.string().refine(isValidJson, 'Estratégia de tentativas em formato JSON inválido.'),
  statusFilter: z.string(),
  filterJson: z.string().refine(isValidJson, 'Filtro avançado (JSON) inválido.'),
  isActive: z.boolean(),
}).superRefine((v, ctx) => {
  if (v.mode === 'create' && v.eventTypes.length === 0) {
    ctx.addIssue({ code: 'custom', path: ['eventTypes'], message: 'Selecione ao menos um tipo de evento.' });
  }
  if (v.mode === 'edit' && !v.eventType.trim()) {
    ctx.addIssue({ code: 'custom', path: ['eventType'], message: 'Tipo de evento é obrigatório.' });
  }
  if (!v.targetUrl.trim()) {
    ctx.addIssue({ code: 'custom', path: ['targetUrl'], message: 'URL de destino é obrigatória.' });
  } else if (!/^https?:\/\//i.test(v.targetUrl)) {
    ctx.addIssue({ code: 'custom', path: ['targetUrl'], message: 'A URL deve começar com http:// ou https://.' });
  }
  if (v.mode === 'create' && !v.secret.trim()) {
    ctx.addIssue({ code: 'custom', path: ['secret'], message: 'O segredo é obrigatório na criação.' });
  }
});

type WebhookFormValues = z.input<typeof webhookSchema>;

const emptyFormValues = (): WebhookFormValues => ({
  mode: 'create',
  name: '', description: '', eventTypes: [], eventType: '', targetUrl: '',
  httpMethod: 'POST', headersJson: '', secret: '',
  isActive: true, timeoutMs: 10000, maxRetries: 3, retryStrategyJson: '',
  statusFilter: '', filterJson: '',
});

/** Grupo de campos compostos (legenda + ajuda + erro), para editores com vários controles. */
const FieldGroup: React.FC<{ legend: string; optional?: boolean; description?: React.ReactNode; error?: string; children: React.ReactNode }> = ({
  legend, optional, description, error, children,
}) => {
  const uid = useId().replace(/[^a-zA-Z0-9_-]/g, '');
  return (
    <fieldset className="min-w-0 space-y-1.5" aria-describedby={[description ? `${uid}-ajuda` : '', error ? `${uid}-erro` : ''].filter(Boolean).join(' ') || undefined}>
      <legend className="mb-1.5 text-sm font-medium text-slate-700">
        {legend} {optional && <span className="text-xs font-normal text-slate-600">(opcional)</span>}
      </legend>
      {children}
      {description && <p id={`${uid}-ajuda`} className="text-xs text-slate-600">{description}</p>}
      {error && <p id={`${uid}-erro`} className="text-xs font-medium text-danger-fg">{error}</p>}
    </fieldset>
  );
};

const DetailItem: React.FC<{ label: string; children: React.ReactNode; mono?: boolean }> = ({ label, children, mono }) => (
  <div className="min-w-0 rounded-lg border border-slate-200 bg-slate-50 p-2.5">
    <dt className="text-xs font-medium text-slate-600">{label}</dt>
    <dd className={cn('mt-0.5 break-words text-sm font-medium text-slate-900', mono && 'font-mono')}>{children}</dd>
  </div>
);

// ─── Component ────────────────────────────────────────────────────────────────
export const WebhooksEventos: React.FC = () => {
  const { activeBU } = useAuth();
  const { canRead, canCreate, canUpdate, canDelete } = useWebhookPermissions();

  const [activeTab, setActiveTab] = useState<TabKey>('subscriptions');
  const buId = activeBU?.business_unit_id;

  // ── Subscriptions state ──────────────────────────────────────────────────────
  const [subs, setSubs]           = useState<WebhookSubscription[]>([]);
  const [subsTotal, setSubsTotal] = useState(0);
  const [subsPage, setSubsPage]   = useState(1);
  const [subsLoading, setSubsLoading] = useState(false);
  const [subFilterName, setSubFilterName] = useState('');
  const [subFilterType, setSubFilterType] = useState('');
  const [subFilterActive, setSubFilterActive] = useState('');
  const debouncedSubName = useDebouncedValue(subFilterName);

  // Subscription form
  const [formOpen, setFormOpen]       = useState(false);
  const [formMode, setFormMode]       = useState<'create' | 'edit'>('create');
  const [editingId, setEditingId]     = useState<number | null>(null);
  const [formSession, setFormSession] = useState(0);
  const form = useZodForm(webhookSchema, { defaultValues: emptyFormValues() });
  // On create, several event types can share the exact same subscription config
  // (target, secret, filters...) — one row gets created per selected type.
  // Editing is always a single existing event_type (immutable after creation).
  const createEventTypes = form.watch('eventTypes') ?? [];
  const editEventType = form.watch('eventType') ?? '';
  const statusFilter = form.watch('statusFilter') ?? '';
  const [formSaving, setFormSaving]   = useState(false);
  const [confirmDelete, setConfirmDelete] = useState<{ id: number; name: string } | null>(null);

  // ── Deliveries state ─────────────────────────────────────────────────────────
  const [delivs, setDelivs]               = useState<WebhookDelivery[]>([]);
  const [delivsTotal, setDelivsTotal]     = useState(0);
  const [delivsPage, setDelivsPage]       = useState(1);
  const [delivsLoading, setDelivsLoading] = useState(false);
  const [dFilterStatus, setDFilterStatus] = useState('');
  // Busca única das entregas (no servidor): tipo do evento, ID do evento e nome do webhook.
  const [dSearch, setDSearch]             = useState('');
  const [dFilterSubId, setDFilterSubId]   = useState('');
  const [dFilterFrom, setDFilterFrom]     = useState('');
  const [dFilterTo, setDFilterTo]         = useState('');
  const debouncedDSearch = useDebouncedValue(dSearch.trim());
  const debouncedDSubId = useDebouncedValue(dFilterSubId);

  // Delivery detail drawer
  const [delivDetail, setDelivDetail]       = useState<WebhookDeliveryDetail | null>(null);
  const [delivDetailOpen, setDelivDetailOpen] = useState(false);
  const [delivDetailLoading, setDelivDetailLoading] = useState(false);
  const [expandedAttempts, setExpandedAttempts] = useState<Set<number>>(new Set());
  const [confirmRetryId, setConfirmRetryId] = useState<number | null>(null);
  const [confirmCancelId, setConfirmCancelId] = useState<number | null>(null);

  // ── Health state ─────────────────────────────────────────────────────────────
  const [health, setHealth]           = useState<WebhookHealth | null>(null);
  const [healthLoading, setHealthLoading] = useState(false);

  // ── Event catalog (drives the "Tipo de evento" pickers) ─────────────────────
  const [eventCatalog, setEventCatalog] = useState<EventCatalogEntry[]>([]);

  useEffect(() => {
    if (!canRead) return;
    webhookService.getEventCatalog()
      .then(res => setEventCatalog(res.data?.data ?? []))
      .catch(() => notify.error('Não foi possível carregar o catálogo de tipos de evento.'));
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
      const filtered = debouncedSubName
        ? all.filter(s => matchesSearch(s.name, debouncedSubName))
        : all;
      setSubs(filtered);
      setSubsTotal(debouncedSubName ? filtered.length : (d?.total ?? 0));
    } catch { notify.error('Erro ao carregar webhooks.'); }
    finally { setSubsLoading(false); }
  }, [buId, canRead, subsPage, subFilterType, subFilterActive, debouncedSubName]);

  useEffect(() => { if (activeTab === 'subscriptions') loadSubs(); }, [loadSubs, activeTab]);
  useEffect(() => { setSubsPage(1); }, [debouncedSubName, subFilterType, subFilterActive, buId]);

  // ── Load deliveries ──────────────────────────────────────────────────────────
  const loadDelivs = useCallback(async () => {
    if (!buId || !canRead) return;
    setDelivsLoading(true);
    try {
      const res = await webhookService.listDeliveries({
        page: delivsPage, pageSize: PAGE_SIZE,
        status:         dFilterStatus    || undefined,
        search:         debouncedDSearch || undefined,
        subscriptionId: debouncedDSubId ? parseInt(debouncedDSubId, 10) : undefined,
        createdAtFrom:  dFilterFrom      || undefined,
        createdAtTo:    dFilterTo        || undefined,
      });
      const d = res.data?.data;
      setDelivs((d?.data ?? []) as WebhookDelivery[]);
      setDelivsTotal(d?.total ?? 0);
    } catch { notify.error('Erro ao carregar entregas.'); }
    finally { setDelivsLoading(false); }
  }, [buId, canRead, delivsPage, dFilterStatus, debouncedDSearch, debouncedDSubId, dFilterFrom, dFilterTo]);

  useEffect(() => { if (activeTab === 'deliveries') loadDelivs(); }, [loadDelivs, activeTab]);
  useEffect(() => { setDelivsPage(1); }, [dFilterStatus, debouncedDSearch, debouncedDSubId, dFilterFrom, dFilterTo, buId]);

  // ── Load health ──────────────────────────────────────────────────────────────
  const loadHealth = useCallback(async () => {
    if (!buId || !canRead) return;
    setHealthLoading(true);
    try {
      const res = await webhookService.getHealth();
      setHealth(res.data?.data ?? null);
    } catch { notify.error('Erro ao carregar a saúde do envio.'); }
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
    } catch { notify.error('Erro ao carregar o detalhe da entrega.'); }
    finally { setDelivDetailLoading(false); }
  };

  const toggleAttempt = (id: number) => {
    setExpandedAttempts(prev => {
      const s = new Set(prev);
      if (s.has(id)) s.delete(id); else s.add(id);
      return s;
    });
  };

  // ── Retry / Cancel delivery (confirmados pelo ConfirmDialog, UX-018) ─────────
  const handleRetry = async (id: number) => {
    try {
      await webhookService.retryDelivery(id);
      notify.success('Entrega reprocessada. O envio ocorrerá em instantes.');
      loadDelivs();
      if (delivDetail?.id === id) openDelivDetail(id);
    } catch (err: any) {
      notify.error(err.response?.data?.error ?? 'Erro ao reprocessar a entrega.');
    } finally {
      setConfirmRetryId(null);
    }
  };

  const handleCancel = async (id: number) => {
    try {
      await webhookService.cancelDelivery(id);
      notify.success('Entrega cancelada.');
      loadDelivs();
      if (delivDetail?.id === id) openDelivDetail(id);
    } catch (err: any) {
      notify.error(err.response?.data?.error ?? 'Erro ao cancelar a entrega.');
    } finally {
      setConfirmCancelId(null);
    }
  };

  // ── Subscription CRUD ────────────────────────────────────────────────────────
  const openCreate = () => {
    form.reset(emptyFormValues());
    setFormMode('create'); setEditingId(null); setFormSession(s => s + 1); setFormOpen(true);
  };

  const openEdit = (sub: WebhookSubscription) => {
    form.reset({
      mode: 'edit',
      name: sub.name, description: sub.description ?? '',
      eventTypes: [], eventType: sub.event_type, targetUrl: sub.target_url,
      httpMethod: sub.http_method, headersJson: sub.headers_json ?? '',
      secret: '',
      isActive: sub.is_active, timeoutMs: sub.timeout_ms,
      maxRetries: sub.max_retries, retryStrategyJson: sub.retry_strategy_json ?? '',
      statusFilter: sub.status_filter ?? '', filterJson: sub.filter_json ?? '',
    });
    setFormMode('edit'); setEditingId(sub.id); setFormSession(s => s + 1); setFormOpen(true);
  };

  // The event type(s) currently relevant to the open form — used to decide
  // whether the ciclo status-filter section applies (create can target several).
  const activeFormEventTypes = formMode === 'create' ? createEventTypes : (editEventType ? [editEventType] : []);
  const showStatusFilter = activeFormEventTypes.some(t => t.startsWith('ciclo.'));

  useEffect(() => {
    if (formMode === 'create' && statusFilter && !createEventTypes.some(t => t.startsWith('ciclo.'))) {
      form.setValue('statusFilter', '', { shouldDirty: true });
    }
     
  }, [createEventTypes, formMode]);

  const handleSaveSub = async (values: WebhookFormValues) => {
    setFormSaving(true);
    try {
      if (formMode === 'create') {
        const base: Omit<CreateSubscriptionPayload, 'eventType'> = {
          name: values.name, description: values.description, targetUrl: values.targetUrl,
          httpMethod: values.httpMethod, headersJson: values.headersJson, secret: values.secret,
          signatureAlgorithm: 'hmac-sha256', isActive: values.isActive, timeoutMs: values.timeoutMs,
          maxRetries: values.maxRetries, retryStrategyJson: values.retryStrategyJson,
          statusFilter: values.statusFilter, filterJson: values.filterJson,
        };
        const results = await Promise.allSettled(
          values.eventTypes.map(eventType => webhookService.createSubscription({ ...base, eventType })),
        );
        const okCount = results.filter(r => r.status === 'fulfilled').length;
        const failed = values.eventTypes.filter((_, i) => results[i].status === 'rejected');
        if (failed.length === 0) {
          notify.success(`${pluralize(okCount, 'webhook criado', 'webhooks criados')} com sucesso.`);
        } else if (okCount === 0) {
          notify.error(`Falha ao criar todos os webhooks (${failed.join(', ')}).`);
        } else {
          notify.error(`${okCount} criado(s), mas falhou para: ${failed.join(', ')}.`);
        }
      } else if (editingId !== null) {
        const payload: UpdateSubscriptionPayload = {
          name: values.name, description: values.description,
          targetUrl: values.targetUrl, httpMethod: values.httpMethod,
          headersJson: values.headersJson || null,
          isActive: values.isActive, timeoutMs: values.timeoutMs, maxRetries: values.maxRetries,
          retryStrategyJson: values.retryStrategyJson || null,
          statusFilter: values.statusFilter || null, filterJson: values.filterJson || null,
        };
        if (values.secret?.trim()) payload.secret = values.secret;
        await webhookService.updateSubscription(editingId, payload);
        notify.success('Webhook atualizado.');
      }
      setFormOpen(false);
      loadSubs();
    } catch (err: any) {
      notify.error(err.response?.data?.error ?? 'Erro ao salvar webhook.');
    } finally { setFormSaving(false); }
  };

  const handleToggle = async (sub: WebhookSubscription) => {
    if (!canUpdate) return;
    try {
      await webhookService.toggleSubscription(sub.id);
      notify.success(sub.is_active ? 'Webhook inativado.' : 'Webhook ativado.');
      loadSubs();
    } catch { notify.error('Erro ao alterar a situação do webhook.'); }
  };

  const handleDelete = async () => {
    if (!confirmDelete) return;
    try {
      await webhookService.deleteSubscription(confirmDelete.id);
      notify.success('Webhook excluído.');
      setConfirmDelete(null);
      loadSubs();
    } catch { notify.error('Erro ao excluir webhook.'); }
  };

  const refreshActiveTab = () => {
    if (activeTab === 'subscriptions') loadSubs();
    else if (activeTab === 'deliveries') loadDelivs();
    else loadHealth();
  };

  // ── Access guard ─────────────────────────────────────────────────────────────
  if (!canRead) {
    return (
      <div className="space-y-5">
        <PageHeader title="Webhooks de Eventos" />
        <div className={cardClass}>
          <EmptyState
            icon={<ShieldOff className="h-6 w-6" />}
            title="Acesso negado"
            description="Seu perfil não tem permissão para ver os webhooks de eventos. Solicite ao administrador."
          />
        </div>
      </div>
    );
  }

  const subsTotalPages = Math.max(1, Math.ceil(subsTotal / PAGE_SIZE));
  const delivsTotalPages = Math.max(1, Math.ceil(delivsTotal / PAGE_SIZE));
  const hasSubFilters = !!(subFilterName || subFilterType || subFilterActive);
  // Entregas — "Mais filtros": Webhook (ID) e o período (a busca e o Status ficam à vista).
  const delivMoreCount = [dFilterSubId, dFilterFrom || dFilterTo].filter(Boolean).length;
  const hasDelivFilters = !!(dSearch.trim() || dFilterStatus || delivMoreCount > 0);
  const clearSubFilters = () => { setSubFilterName(''); setSubFilterType(''); setSubFilterActive(''); };
  const clearDelivFilters = () => {
    setDFilterStatus(''); setDSearch(''); setDFilterSubId(''); setDFilterFrom(''); setDFilterTo('');
  };
  const isRefreshing = subsLoading || delivsLoading || healthLoading;

  const subColumns: DataTableColumn<WebhookSubscription>[] = [
    { id: 'id', header: 'ID', cell: sub => <span className="tabular-nums text-slate-600">{sub.id}</span> },
    {
      id: 'nome',
      header: 'Nome',
      cell: sub => (
        <div className="min-w-0">
          <p className="font-semibold text-slate-900">{sub.name}</p>
          {sub.description && <p className="max-w-[16rem] truncate text-xs text-slate-600" title={sub.description}>{sub.description}</p>}
        </div>
      ),
    },
    {
      id: 'tipo',
      header: 'Tipo de evento',
      cell: sub => (
        <div className="min-w-0">
          <span className="rounded bg-slate-100 px-1.5 py-0.5 font-mono text-xs text-slate-800">{sub.event_type}</span>
          {/* AJ-PRJ-01/CLI-07 (bloco B08): o tipo que saiu do catálogo continua na assinatura, com o aviso (não é mais emitido). */}
          {eventCatalog.length > 0 && !eventCatalog.some(e => e.eventType === sub.event_type) && (
            <p className="mt-1 text-xs font-medium text-warning-fg">Tipo de evento retirado do catálogo</p>
          )}
        </div>
      ),
    },
    {
      id: 'url',
      header: 'URL de destino',
      cell: sub => <span className="block max-w-[14rem] truncate text-slate-700" title={sub.target_url}>{sub.target_url}</span>,
    },
    { id: 'metodo', header: 'Método', cell: sub => <Badge>{sub.http_method}</Badge> },
    { id: 'tentativas', header: 'Máx. tentativas', numeric: true, cell: sub => formatNumber(sub.max_retries) },
    { id: 'status', header: 'Situação', cell: sub => <StatusBadge domain="cadastro" status={sub.is_active ? 'ATIVO' : 'INATIVO'} /> },
    {
      id: 'acoes',
      header: 'Ações',
      actions: true,
      cell: sub => (
        <>
          {canUpdate && (
            <>
              <IconButton label={`Editar webhook ${sub.name}`} icon={<Pencil />} onClick={() => openEdit(sub)} />
              <IconButton
                label={sub.is_active ? `Inativar webhook ${sub.name}` : `Ativar webhook ${sub.name}`}
                icon={sub.is_active ? <CircleOff /> : <Power />}
                onClick={() => handleToggle(sub)}
              />
            </>
          )}
          <IconButton
            label={`Ver entregas do webhook ${sub.name}`}
            icon={<Send />}
            onClick={() => { setActiveTab('deliveries'); setDFilterSubId(String(sub.id)); }}
          />
          {canDelete && (
            <IconButton
              label={`Excluir webhook ${sub.name}`}
              icon={<Trash2 />}
              className="ml-2"
              onClick={() => setConfirmDelete({ id: sub.id, name: sub.name })}
            />
          )}
        </>
      ),
    },
  ];

  const delivColumns: DataTableColumn<WebhookDelivery>[] = [
    { id: 'id', header: 'ID', cell: d => <span className="tabular-nums text-slate-600">{d.id}</span> },
    { id: 'evento', header: 'ID do evento', cell: d => <span className="block max-w-[9rem] truncate font-mono text-xs text-slate-700" title={d.event_id}>{d.event_id}</span> },
    { id: 'tipo', header: 'Tipo', cell: d => <span className="rounded bg-slate-100 px-1.5 py-0.5 font-mono text-xs text-slate-800">{d.event_type}</span> },
    { id: 'webhook', header: 'Webhook (ID)', numeric: true, cell: d => d.subscription_id },
    { id: 'status', header: 'Status', cell: d => <StatusBadge domain="entregaWebhook" status={d.status} /> },
    { id: 'tentativas', header: 'Tentativas', numeric: true, cell: d => formatNumber(d.attempts_count) },
    { id: 'proxima', header: 'Próxima tentativa', cell: d => <span className="whitespace-nowrap text-slate-700">{formatDateTimeSeconds(d.next_retry_at)}</span> },
    { id: 'criada', header: 'Criada em', cell: d => <span className="whitespace-nowrap text-slate-700">{formatDateTimeSeconds(d.created_at)}</span> },
    {
      id: 'acoes',
      header: 'Ações',
      actions: true,
      cell: d => (
        <>
          <IconButton label={`Ver detalhe da entrega ${d.id}`} icon={<Eye />} onClick={() => openDelivDetail(d.id)} />
          {canUpdate && ['FAILED', 'DEAD_LETTER'].includes(d.status) && (
            <IconButton label={`Reprocessar entrega ${d.id}`} icon={<RotateCcw />} onClick={() => setConfirmRetryId(d.id)} />
          )}
          {canUpdate && ['PENDING', 'RETRY_SCHEDULED'].includes(d.status) && (
            <IconButton label={`Cancelar entrega ${d.id}`} icon={<Ban />} className="ml-2" onClick={() => setConfirmCancelId(d.id)} />
          )}
        </>
      ),
    },
  ];

  const formErrors = form.formState.errors;

  // ── Render ────────────────────────────────────────────────────────────────────
  return (
    <div className="space-y-5">
      <PageHeader
        title="Webhooks de Eventos"
        description="Envio de eventos do sistema para outros sistemas: webhooks cadastrados, entregas e saúde do envio."
        actions={
          <>
            <Button variant="secondary" onClick={refreshActiveTab} loading={isRefreshing} leftIcon={<RefreshCw className="h-4 w-4" aria-hidden="true" />}>
              Atualizar
            </Button>
            {canCreate && (
              <Button leftIcon={<Plus className="h-4 w-4" aria-hidden="true" />} onClick={openCreate}>
                Novo webhook
              </Button>
            )}
          </>
        }
      />

      <Tabs value={activeTab} onValueChange={(v) => setActiveTab(v as TabKey)}>
        <TabsList aria-label="Seções de webhooks">
          <TabsTrigger value="subscriptions" icon={<Webhook aria-hidden="true" />}>Webhooks</TabsTrigger>
          <TabsTrigger value="deliveries" icon={<Send aria-hidden="true" />}>Entregas</TabsTrigger>
          <TabsTrigger value="health" icon={<Activity aria-hidden="true" />}>Saúde do envio</TabsTrigger>
        </TabsList>

        {/* ===================================================================== */}
        {/* ABA: WEBHOOKS                                                          */}
        {/* ===================================================================== */}
        <TabsContent value="subscriptions" className="space-y-4">
          <div className="grid grid-cols-1 items-end gap-3 sm:grid-cols-2 lg:grid-cols-4">
            <Field label="Nome">
              {(p) => (
                <div className="relative">
                  <Search className="pointer-events-none absolute left-2.5 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-500" aria-hidden="true" />
                  <Input {...p} type="search" value={subFilterName} onChange={e => setSubFilterName(e.target.value)} placeholder="Buscar por nome..." className="pl-8" />
                </div>
              )}
            </Field>
            <Field label="Tipo de evento">
              <SearchableSelect
                value={subFilterType} onChange={setSubFilterType}
                placeholder="Todos os tipos" emptyLabel="Todos os tipos"
                options={eventCatalog.map(t => ({ value: t.eventType, label: t.eventType, description: t.description }))}
              />
            </Field>
            <Field label="Situação">
              <Select placeholder="Todas" options={ACTIVE_OPTIONS} value={subFilterActive} onChange={e => setSubFilterActive(e.target.value)} />
            </Field>
            {hasSubFilters && (
              <div>
                <Button variant="secondary" onClick={clearSubFilters}>Limpar filtros</Button>
              </div>
            )}
          </div>

          <DataTable
            caption="Webhooks cadastrados"
            data={subs}
            columns={subColumns}
            getRowId={sub => String(sub.id)}
            loading={subsLoading && subs.length === 0}
            busy={subsLoading && subs.length > 0}
            emptyState={
              <EmptyState
                icon={<Webhook className="h-6 w-6" />}
                title={hasSubFilters ? 'Nenhum webhook encontrado para os filtros aplicados.' : 'Nenhum webhook encontrado.'}
                description={!hasSubFilters && canCreate ? 'Use "Novo webhook" para cadastrar o primeiro.' : undefined}
                action={hasSubFilters && <Button variant="secondary" onClick={clearSubFilters}>Limpar filtros</Button>}
              />
            }
          />
          <Pagination
            page={subsPage} totalPages={subsTotalPages} total={subsTotal} pageSize={PAGE_SIZE}
            onPageChange={setSubsPage} showGoTo className="mt-2"
            itemLabel={{ singular: 'webhook', plural: 'webhooks' }}
          />
        </TabsContent>

        {/* ===================================================================== */}
        {/* ABA: ENTREGAS                                                          */}
        {/* ===================================================================== */}
        <TabsContent value="deliveries" className="space-y-4">
          {/* Filtros: busca única + Status; o resto em "Mais filtros" (padrão global de filtros). */}
          <FilterBar
            search={{
              label: 'Buscar entregas',
              value: dSearch,
              onChange: setDSearch,
              placeholder: 'Tipo do evento (ex.: ciclo.criado), ID do evento ou nome do webhook...',
            }}
            primary={(
              <Field label="Status">
                <Select placeholder="Todos os status" options={DELIVERY_STATUS_OPTIONS} value={dFilterStatus} onChange={e => setDFilterStatus(e.target.value)} />
              </Field>
            )}
            moreCount={delivMoreCount}
            hasFilters={hasDelivFilters}
            onClear={clearDelivFilters}
          >
            <Field label="Webhook (ID)">
              <Input type="text" inputMode="numeric" value={dFilterSubId} onChange={e => setDFilterSubId(e.target.value)} />
            </Field>
            <DateRangeFilter
              className="sm:col-span-2"
              legend="Período de criação"
              hideLegend
              fromLabel="Criada em (de)"
              toLabel="Criada em (até)"
              value={{ from: dFilterFrom, to: dFilterTo }}
              onChange={(range) => { setDFilterFrom(range.from); setDFilterTo(range.to); }}
            />
          </FilterBar>

          <DataTable
            caption="Entregas de webhooks"
            data={delivs}
            columns={delivColumns}
            getRowId={d => String(d.id)}
            loading={delivsLoading && delivs.length === 0}
            busy={delivsLoading && delivs.length > 0}
            emptyState={
              <EmptyState
                icon={<Activity className="h-6 w-6" />}
                title={hasDelivFilters ? 'Nenhuma entrega encontrada para os filtros aplicados.' : 'Nenhuma entrega encontrada.'}
                action={hasDelivFilters && <Button variant="secondary" onClick={clearDelivFilters}>Limpar filtros</Button>}
              />
            }
          />
          <Pagination
            page={delivsPage} totalPages={delivsTotalPages} total={delivsTotal} pageSize={PAGE_SIZE}
            onPageChange={setDelivsPage} showGoTo className="mt-2"
            itemLabel={{ singular: 'entrega', plural: 'entregas' }}
          />
        </TabsContent>

        {/* ===================================================================== */}
        {/* ABA: SAÚDE DO ENVIO                                                    */}
        {/* ===================================================================== */}
        <TabsContent value="health" className="space-y-5">
          {healthLoading ? (
            <SkeletonTable rows={3} columns={4} className="border-0 shadow-none" />
          ) : !health ? (
            <div className={cardClass}>
              <EmptyState
                icon={<AlertTriangle className="h-6 w-6" />}
                title="Dados de saúde do envio indisponíveis."
                action={<Button variant="secondary" onClick={loadHealth}>Tentar novamente</Button>}
              />
            </div>
          ) : (
            <>
              <dl className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                {[
                  { label: 'Envio automático habilitado', ok: health.worker_enabled },
                  { label: 'Envio automático em execução', ok: health.worker_running },
                ].map(({ label, ok }) => (
                  <div key={label} className={cn(cardClass, 'p-4')}>
                    <dt className="flex items-center gap-2 text-sm text-slate-700">
                      {ok
                        ? <CheckCircle className="h-5 w-5 flex-shrink-0 text-success" aria-hidden="true" />
                        : <Clock className="h-5 w-5 flex-shrink-0 text-slate-500" aria-hidden="true" />}
                      {label}
                    </dt>
                    <dd className="mt-1.5 pl-7"><Badge tone={ok ? 'success' : 'neutral'}>{ok ? 'Sim' : 'Não'}</Badge></dd>
                  </div>
                ))}
              </dl>

              <section aria-labelledby="saude-entregas">
                <h2 id="saude-entregas" className="mb-3 text-base font-semibold text-slate-900">Entregas por status</h2>
                <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4">
                  {DELIVERY_STATUSES.map(status => (
                    <div key={status} className={cn(cardClass, 'flex flex-col-reverse gap-2 p-4')}>
                      <dt><StatusBadge domain="entregaWebhook" status={status} /></dt>
                      <dd className="text-2xl font-semibold tabular-nums text-slate-900">{formatNumber(health.deliveries[status] ?? 0)}</dd>
                    </div>
                  ))}
                </dl>
              </section>
            </>
          )}
        </TabsContent>
      </Tabs>

      {/* ===================================================================== */}
      {/* DRAWER: formulário do webhook                                          */}
      {/* ===================================================================== */}
      <AppDrawer
        open={formOpen}
        onClose={() => setFormOpen(false)}
        title={formMode === 'create' ? 'Novo webhook' : 'Editar webhook'}
        size="lg"
        isDirty={form.formState.isDirty}
        footer={
          <div className="flex justify-end gap-2">
            <DialogCancelButton />
            <Button type="submit" form="form-webhook" loading={formSaving} loadingText="Salvando...">
              {formMode === 'create' ? 'Criar webhook' : 'Salvar alterações'}
            </Button>
          </div>
        }
      >
        <Form form={form} onSubmit={handleSaveSub} id="form-webhook" className="space-y-4" key={`form-webhook-${formSession}`}>
          <FormErrorSummary />
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <FormField name="name" label="Nome" required className="sm:col-span-2">
              {f => <Input {...f} type="text" placeholder="ex.: Middleware BI — ciclo.criado" />}
            </FormField>

            <FormField name="description" label="Descrição" optional className="sm:col-span-2">
              {f => <Input {...f} type="text" placeholder="Finalidade deste webhook..." />}
            </FormField>

            {formMode === 'create' ? (
              <FormField
                name="eventTypes"
                label="Tipos de evento"
                required
                className="sm:col-span-2"
                description="Selecionar mais de um tipo cria um webhook para cada um, todos com a mesma URL, segredo e configuração abaixo — útil quando vários eventos vão para o mesmo destino."
              >
                {f => (
                  <SearchableMultiSelect
                    title="Selecionar tipos de evento"
                    searchPlaceholder="Pesquisar tipo de evento..."
                    placeholder={eventCatalog.length === 0 ? 'Carregando tipos de evento...' : 'Selecione um ou mais tipos...'}
                    loading={eventCatalog.length === 0}
                    values={f.value}
                    onChange={f.onChange}
                    options={eventCatalog.map(t => ({ value: t.eventType, label: t.eventType, description: t.description }))}
                  />
                )}
              </FormField>
            ) : (
              <FormField
                name="eventType"
                label="Tipo de evento"
                required
                className="sm:col-span-2"
                description={eventCatalog.find(t => t.eventType === editEventType)?.description
                  ? `${eventCatalog.find(t => t.eventType === editEventType)?.description} — o tipo de evento não pode ser alterado depois de criado.`
                  : 'O tipo de evento não pode ser alterado depois de criado.'}
              >
                {f => (
                  <SearchableSelect
                    portal
                    disabled
                    value={f.value} onChange={() => {}}
                    options={[{ value: f.value, label: f.value }]}
                  />
                )}
              </FormField>
            )}

            <FormField name="httpMethod" label="Método HTTP">
              {f => <Select {...f} options={['POST', 'PUT', 'PATCH'].map(m => ({ value: m, label: m }))} />}
            </FormField>

            <FormField name="targetUrl" label="URL de destino" required className="sm:col-span-2">
              {f => <Input {...f} type="url" placeholder="https://middleware.example.com/webhooks/handler" />}
            </FormField>

            <FormField
              name="secret"
              label="Segredo de assinatura"
              required={formMode === 'create'}
              optional={formMode === 'edit'}
              className="sm:col-span-2"
              description={formMode === 'create'
                ? 'Usado na assinatura HMAC-SHA256. Criptografado com AES-256-GCM e nunca exposto pela API.'
                : 'Deixe em branco para manter o segredo atual. Criptografado com AES-256-GCM e nunca exposto pela API.'}
            >
              {f => <Input {...f} type="password" autoComplete="new-password" placeholder={formMode === 'create' ? 'Segredo para assinatura HMAC-SHA256' : '••••••••'} />}
            </FormField>

            <FormField name="timeoutMs" label="Tempo limite (ms)">
              {f => (
                <Input
                  ref={f.ref} name={f.name} onBlur={f.onBlur}
                  type="number" min={1000} max={60000} value={f.value}
                  onChange={e => f.onChange(parseInt(e.target.value, 10) || 10000)}
                />
              )}
            </FormField>

            <FormField name="maxRetries" label="Máx. tentativas">
              {f => (
                <Input
                  ref={f.ref} name={f.name} onBlur={f.onBlur}
                  type="number" min={0} max={10} value={f.value}
                  onChange={e => f.onChange(parseInt(e.target.value, 10) || 0)}
                />
              )}
            </FormField>

            <div className="sm:col-span-2">
              <FieldGroup legend="Cabeçalhos HTTP adicionais" optional error={formErrors.headersJson?.message}>
                <KeyValueEditor
                  value={form.watch('headersJson') ?? ''}
                  onChange={headersJson => form.setValue('headersJson', headersJson, { shouldDirty: true })}
                  keyPlaceholder="ex.: X-Custom-Header" valuePlaceholder="ex.: valor"
                  addLabel="Adicionar cabeçalho"
                  emptyHint="Nenhum cabeçalho adicional configurado."
                />
              </FieldGroup>
            </div>

            {/* Filtro de status — só faz sentido para eventos ciclo.* */}
            {showStatusFilter && (
              <div className="sm:col-span-2">
                <FieldGroup
                  legend="Filtro de status do ciclo"
                  optional
                  description="Só dispara quando o status do ciclo estiver marcado. Deixe tudo desmarcado para não filtrar."
                >
                  <div className="flex flex-wrap gap-x-4 gap-y-2 rounded-lg border border-slate-200 bg-slate-50 p-3">
                    {CICLO_STATUS_OPTIONS.map(opt => {
                      const selected = statusFilter.split(',').map(s => s.trim()).filter(Boolean);
                      const checked = selected.includes(opt.value);
                      return (
                        <label key={opt.value} className="flex cursor-pointer items-center gap-2 text-sm text-slate-800">
                          <input
                            type="checkbox" checked={checked} className="h-4 w-4 accent-primary"
                            onChange={e => {
                              const next = e.target.checked
                                ? [...selected, opt.value]
                                : selected.filter(v => v !== opt.value);
                              form.setValue('statusFilter', next.join(','), { shouldDirty: true });
                            }}
                          />
                          {opt.label}
                        </label>
                      );
                    })}
                  </div>
                </FieldGroup>
              </div>
            )}

            <div className="sm:col-span-2">
              <FieldGroup
                legend="Filtro avançado"
                optional
                error={formErrors.filterJson?.message}
                description="Só dispara quando todos os campos informados baterem com os dados do evento. Para aceitar mais de um valor, separe por vírgula no campo Valor."
              >
                <KeyValueEditor
                  value={form.watch('filterJson') ?? ''}
                  onChange={filterJson => form.setValue('filterJson', filterJson, { shouldDirty: true })}
                  keyPlaceholder="ex.: projetoId" valuePlaceholder="ex.: 123"
                  addLabel="Adicionar condição" arrayValues
                  emptyHint="Nenhuma condição configurada — dispara para qualquer evento do tipo escolhido."
                />
              </FieldGroup>
            </div>

            <div className="sm:col-span-2">
              <FieldGroup legend="Estratégia de tentativas" optional error={formErrors.retryStrategyJson?.message}>
                <RetryStrategyEditor
                  key={`retry-${formSession}`}
                  value={form.getValues('retryStrategyJson') ?? ''}
                  onChange={retryStrategyJson => form.setValue('retryStrategyJson', retryStrategyJson, { shouldDirty: true })}
                />
              </FieldGroup>
            </div>

            <div className="flex items-start gap-3 rounded-lg border border-slate-200 bg-slate-50 p-3 sm:col-span-2">
              <input
                id={`webhook-ativo-${formSession}`}
                type="checkbox"
                className="mt-0.5 h-4 w-4 cursor-pointer accent-primary"
                aria-describedby={`webhook-ativo-${formSession}-ajuda`}
                {...form.register('isActive')}
              />
              <div>
                <label htmlFor={`webhook-ativo-${formSession}`} className="cursor-pointer text-sm font-medium text-slate-800">Webhook ativo</label>
                <p id={`webhook-ativo-${formSession}-ajuda`} className="text-xs text-slate-600">Se desativado, o envio automático ignora este webhook.</p>
              </div>
            </div>
          </div>
        </Form>
      </AppDrawer>

      {/* ===================================================================== */}
      {/* DRAWER: detalhe da entrega                                             */}
      {/* ===================================================================== */}
      <AppDrawer
        open={delivDetailOpen}
        onClose={() => setDelivDetailOpen(false)}
        title="Detalhe da entrega"
        size="xl"
        footer={
          <div className="flex w-full flex-wrap items-center justify-between gap-2">
            <div className="flex flex-wrap gap-2">
              {canUpdate && delivDetail && ['FAILED', 'DEAD_LETTER'].includes(delivDetail.status) && (
                <Button variant="secondary" leftIcon={<RotateCcw className="h-4 w-4" aria-hidden="true" />} onClick={() => setConfirmRetryId(delivDetail.id)}>
                  Reprocessar entrega
                </Button>
              )}
              {canUpdate && delivDetail && ['PENDING', 'RETRY_SCHEDULED'].includes(delivDetail.status) && (
                <Button variant="secondary" leftIcon={<Ban className="h-4 w-4" aria-hidden="true" />} onClick={() => setConfirmCancelId(delivDetail.id)}>
                  Cancelar entrega
                </Button>
              )}
            </div>
            <Button variant="secondary" onClick={() => setDelivDetailOpen(false)}>Fechar</Button>
          </div>
        }
      >
        {delivDetailLoading ? (
          <SkeletonTable rows={5} columns={3} compact className="border-0 shadow-none" />
        ) : !delivDetail ? (
          <p className="py-8 text-center text-sm text-slate-600">Entrega não encontrada.</p>
        ) : (
          <div className="space-y-5 text-sm">
            <dl className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <DetailItem label="ID">{delivDetail.id}</DetailItem>
              <DetailItem label="Status">
                <StatusBadge domain="entregaWebhook" status={delivDetail.status} />
                <span className="ml-2 font-mono text-xs text-slate-600">{delivDetail.status}</span>
              </DetailItem>
              <DetailItem label="Tipo do evento" mono>{delivDetail.event_type}</DetailItem>
              <DetailItem label="Webhook (ID)">{delivDetail.subscription_id}</DetailItem>
              <DetailItem label="Tentativas">{formatNumber(delivDetail.attempts_count)}</DetailItem>
              <DetailItem label="Enviada em">{formatDateTimeSeconds(delivDetail.dispatched_at)}</DetailItem>
              <DetailItem label="Criada em">{formatDateTimeSeconds(delivDetail.created_at)}</DetailItem>
              <DetailItem label="ID de correlação" mono>{delivDetail.correlation_id ?? '—'}</DetailItem>
              <DetailItem label="Chave de idempotência" mono>{delivDetail.idempotency_key}</DetailItem>
              <DetailItem label="ID do evento" mono>{delivDetail.event_id}</DetailItem>
            </dl>

            {delivDetail.last_error && (
              <div className="rounded-lg border border-danger-border bg-danger-bg p-3 text-danger-fg">
                <p className="mb-1 text-xs font-semibold">Último erro</p>
                <p className="text-sm">{delivDetail.last_error}</p>
              </div>
            )}

            {delivDetail.next_retry_at && (
              <div className="flex items-center gap-2 rounded-lg border border-warning-border bg-warning-bg p-3 text-warning-fg">
                <Clock className="h-4 w-4 flex-shrink-0" aria-hidden="true" />
                <p className="text-sm">Próxima tentativa: <strong>{formatDateTimeSeconds(delivDetail.next_retry_at)}</strong></p>
              </div>
            )}

            <div>
              <p className="mb-1.5 text-xs font-medium text-slate-600">Conteúdo enviado (JSON)</p>
              <pre className={cn(codeBlockClass, 'max-h-52')}>
                {formatSanitizedJson(delivDetail.payload_json ?? '{}')}
              </pre>
            </div>

            {delivDetail.attempts && delivDetail.attempts.length > 0 && (
              <section aria-labelledby="entrega-tentativas">
                <h3 id="entrega-tentativas" className="mb-2 text-sm font-semibold text-slate-900">
                  Tentativas ({delivDetail.attempts.length})
                </h3>
                <ul className="space-y-2">
                  {delivDetail.attempts.map(att => {
                    const expanded = expandedAttempts.has(att.id);
                    const panelId = `tentativa-${att.id}-detalhe`;
                    const ok = !!att.response_status && att.response_status >= 200 && att.response_status < 300;
                    return (
                      <li key={att.id} className="overflow-hidden rounded-lg border border-slate-200">
                        <button
                          type="button"
                          className="flex w-full items-center justify-between gap-2 bg-slate-50 px-3 py-2.5 text-left transition hover:bg-slate-100"
                          onClick={() => toggleAttempt(att.id)}
                          aria-expanded={expanded}
                          aria-controls={panelId}
                        >
                          <span className="flex flex-wrap items-center gap-2 text-xs">
                            <span className="rounded bg-slate-200 px-1.5 py-0.5 font-semibold text-slate-700">Tentativa {att.attempt_number}</span>
                            {att.response_status
                              ? <Badge tone={ok ? 'success' : 'danger'}>HTTP {att.response_status}</Badge>
                              : <Badge tone="warning">sem resposta</Badge>}
                            <span className="text-slate-600">{formatNumber(att.duration_ms)} ms</span>
                            <span className="text-slate-600">{formatDateTimeSeconds(att.created_at)}</span>
                          </span>
                          {expanded
                            ? <ChevronDown className="h-4 w-4 flex-shrink-0 text-slate-500" aria-hidden="true" />
                            : <ChevronRight className="h-4 w-4 flex-shrink-0 text-slate-500" aria-hidden="true" />}
                        </button>
                        {expanded && (
                          <div id={panelId} className="space-y-2 bg-white p-3 text-sm">
                            <p className="break-all text-xs text-slate-700"><strong>URL:</strong> {att.request_url}</p>
                            {att.error_message && <p className="text-danger-fg"><strong>Erro:</strong> {att.error_message}</p>}
                            {att.retry_after_ms && <p className="text-slate-700"><strong>Retry-After:</strong> {formatNumber(att.retry_after_ms)} ms</p>}
                            {att.request_headers_masked && (
                              <div>
                                <p className="mb-1 text-xs font-medium text-slate-600">Cabeçalhos da requisição (mascarados)</p>
                                <pre className={cn(codeBlockClass, 'max-h-24 p-2')}>
                                  {(() => { try { return JSON.stringify(JSON.parse(att.request_headers_masked), null, 2); } catch { return att.request_headers_masked; } })()}
                                </pre>
                              </div>
                            )}
                            {att.response_body_truncated && (
                              <div>
                                <p className="mb-1 text-xs font-medium text-slate-600">Corpo da resposta (truncado)</p>
                                <pre className={cn(codeBlockClass, 'max-h-24 p-2')}>
                                  {att.response_body_truncated}
                                </pre>
                              </div>
                            )}
                          </div>
                        )}
                      </li>
                    );
                  })}
                </ul>
              </section>
            )}
          </div>
        )}
      </AppDrawer>

      {/* ===================================================================== */}
      {/* Confirmações (UX-009 / UX-018): diálogos comuns no lugar do overlay próprio e da confirmação do navegador */}
      {/* ===================================================================== */}
      <ConfirmDialog
        open={confirmDelete !== null}
        variant="destructive"
        title="Excluir webhook"
        confirmLabel="Excluir webhook"
        message={<>O webhook <strong>{confirmDelete?.name}</strong> será excluído e deixará de receber eventos.</>}
        consequence="supportOnly"
        onConfirm={handleDelete}
        onCancel={() => setConfirmDelete(null)}
      />

      <ConfirmDialog
        open={confirmRetryId !== null}
        variant="default"
        title="Reprocessar entrega"
        confirmLabel="Reprocessar entrega"
        cancelLabel="Voltar"
        message={`A entrega ${confirmRetryId ?? ''} voltará para a fila e será enviada novamente em instantes.`}
        onConfirm={() => (confirmRetryId !== null ? handleRetry(confirmRetryId) : undefined)}
        onCancel={() => setConfirmRetryId(null)}
      />

      <ConfirmDialog
        open={confirmCancelId !== null}
        variant="destructive"
        title="Cancelar entrega"
        confirmLabel="Cancelar entrega"
        message={`A entrega ${confirmCancelId ?? ''} não será mais enviada (status ${statusLabel('entregaWebhook', 'CANCELED')}).`}
        consequence="final"
        onConfirm={() => (confirmCancelId !== null ? handleCancel(confirmCancelId) : undefined)}
        onCancel={() => setConfirmCancelId(null)}
      />
    </div>
  );
};
