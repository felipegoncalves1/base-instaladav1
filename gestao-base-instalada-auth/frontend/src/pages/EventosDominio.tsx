import React, { useCallback, useEffect, useRef, useState } from 'react';
import { Activity, Eye, RefreshCw, Search, ShieldOff } from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { SkeletonTable } from '../components/ui/SkeletonTable';
import { AppDrawer } from '../components/AppDrawer';
import {
  Badge, Button, DataTable, EmptyState, ErrorState, Field, IconButton, Input, PageHeader, Pagination, Select, StatusBadge,
} from '../components/ui';
import type { DataTableColumn } from '../components/ui';
import { domainEventsService } from '../services/domainEventsService';
import { formatSanitizedJson, sanitizeDisplayData } from '../utils/security';
import { formatDateTimeSeconds } from '../utils/format';
import { ORIGEM_LABELS, enumLabel, enumOptions } from '../utils/enumLabels';
import { statusOptions } from '../utils/statusRegistry';
import { useDebouncedValue } from '../hooks/useDebouncedValue';

function useCanRead(mod: string) {
  const { permissions } = useAuth();
  return (Array.isArray(permissions) ? permissions : []).some((p) => p.module_name === mod && p.can_read);
}

interface DomainEvent {
  id: number;
  event_id: string;
  event_type: string;
  aggregate_type: string;
  aggregate_id: number | null;
  business_unit_id: number | null;
  cliente_id: number | null;
  projeto_id: number | null;
  contrato_id: number | null;
  ativo_id: number | null;
  ciclo_id: number | null;
  localidade_id: number | null;
  actor_user_id: number | null;
  actor_type: string;
  source: string;
  occurred_at: string;
  status: string;
}

interface DomainEventDetail extends DomainEvent {
  correlation_id?: string | null;
  payload_json: string;
  metadata_json: string;
  created_at: string;
  processed_at: string | null;
  error_message: string | null;
}

// ─── Rótulos (D-16 / UX-037: interface em pt-BR; o código fica no detalhe) ───

const ENTIDADE_LABELS: Record<string, string> = {
  ciclo: 'Ciclo',
  ativo: 'Ativo',
  contrato: 'Contrato',
  localidade: 'Localidade',
  usuario: 'Usuário',
  cliente: 'Cliente',
  projeto: 'Projeto',
};

const AUTOR_LABELS: Record<string, string> = {
  USER: 'Usuário',
  INTEGRATION: 'Integração',
  SYSTEM: 'Sistema',
};

// IGNORED ainda não está no registro de status: rótulo local até ser incluído.
const EVENT_STATUS_OPTIONS = [
  ...statusOptions('eventoDominio', ['RECORDED', 'PROCESSED']),
  { value: 'IGNORED', label: 'Ignorado' },
  ...statusOptions('eventoDominio', ['ERROR']),
];

const ENTIDADE_OPTIONS = enumOptions(ENTIDADE_LABELS);

const EventStatusBadge: React.FC<{ status: string }> = ({ status }) =>
  status === 'IGNORED' ? <Badge tone="neutral">Ignorado</Badge> : <StatusBadge domain="eventoDominio" status={status} />;

function parseMetadata(raw: string | null | undefined) {
  if (!raw) return null;
  try {
    return sanitizeDisplayData(JSON.parse(raw)) as Record<string, any>;
  } catch {
    return null;
  }
}

const DetailItem: React.FC<{ label: string; children: React.ReactNode; mono?: boolean }> = ({ label, children, mono }) => (
  <div className="min-w-0 rounded-lg border border-slate-200 bg-slate-50 p-2.5">
    <dt className="text-xs font-medium text-slate-600">{label}</dt>
    <dd className={`mt-0.5 break-words text-sm font-medium text-slate-900 ${mono ? 'font-mono' : ''}`}>{children}</dd>
  </div>
);

const PAGE_SIZE = 20;

export const EventosDominio: React.FC = () => {
  const { activeBU } = useAuth();
  const canRead = useCanRead('eventos_dominio');

  const [items, setItems] = useState<DomainEvent[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const [filterType, setFilterType] = useState('');
  const [filterAgg, setFilterAgg] = useState('');
  const [filterStatus, setFilterStatus] = useState('');
  const debouncedType = useDebouncedValue(filterType);

  const [detail, setDetail] = useState<DomainEventDetail | null>(null);
  const [detailOpen, setDetailOpen] = useState(false);
  const [detailLoading, setDetailLoading] = useState(false);
  const [detailError, setDetailError] = useState(false);
  const [detailId, setDetailId] = useState<number | null>(null);

  const buId = activeBU?.business_unit_id;
  const requestSeq = useRef(0);

  const load = useCallback(async () => {
    if (!buId || !canRead) return;
    const seq = ++requestSeq.current;
    setLoading(true);
    setError(null);
    try {
      const res = await domainEventsService.list({
          page,
          pageSize: PAGE_SIZE,
          eventType: debouncedType || undefined,
          aggregateType: filterAgg || undefined,
          status: filterStatus || undefined,
      });
      if (seq !== requestSeq.current) return; // resposta antiga
      setItems(res.data?.data?.data ?? []);
      setTotal(res.data?.data?.total ?? 0);
    } catch {
      if (seq !== requestSeq.current) return;
      setError('Verifique sua conexão e tente novamente.');
    } finally {
      if (seq === requestSeq.current) setLoading(false);
    }
  }, [buId, canRead, page, debouncedType, filterAgg, filterStatus]);

  useEffect(() => {
    load();
  }, [load]);

  useEffect(() => {
    setPage(1);
  }, [buId, debouncedType, filterAgg, filterStatus]);

  const openDetail = async (id: number) => {
    setDetailId(id);
    setDetailOpen(true);
    setDetailLoading(true);
    setDetailError(false);
    setDetail(null);
    try {
      const res = await domainEventsService.getById(id);
      setDetail(res.data?.data ?? null);
    } catch {
      setDetail(null);
      setDetailError(true);
    } finally {
      setDetailLoading(false);
    }
  };

  const hasFilters = !!(filterType || filterAgg || filterStatus);
  const clearFilters = () => {
    setFilterType('');
    setFilterAgg('');
    setFilterStatus('');
  };

  if (!canRead) {
    return (
      <div className="space-y-5">
        <PageHeader title="Eventos de Domínio" />
        <div className="rounded-xl border border-slate-200 bg-white">
          <EmptyState
            icon={<ShieldOff className="h-6 w-6" />}
            title="Acesso negado"
            description="Seu perfil não tem permissão para ver os eventos de domínio. Solicite ao administrador."
          />
        </div>
      </div>
    );
  }

  const totalPages = Math.max(1, Math.ceil(total / PAGE_SIZE));

  const detailMetadata = parseMetadata(detail?.metadata_json);
  const requestId = detailMetadata?.requestId || '—';
  const correlationId = detail?.correlation_id || detailMetadata?.correlationId || '—';

  const columns: DataTableColumn<DomainEvent>[] = [
    {
      id: 'tipo',
      header: 'Tipo do evento',
      cell: ev => <span className="font-mono text-sm font-medium text-slate-900">{ev.event_type}</span>,
    },
    {
      id: 'entidade',
      header: 'Entidade',
      cell: ev => (
        <span className="text-sm text-slate-700">
          <span className="font-medium">{enumLabel(ENTIDADE_LABELS, ev.aggregate_type)}</span>
          {ev.aggregate_id && <span className="ml-1 text-slate-600">#{ev.aggregate_id}</span>}
        </span>
      ),
    },
    { id: 'origem', header: 'Origem', cell: ev => <span className="text-sm text-slate-700">{enumLabel(ORIGEM_LABELS, ev.source)}</span> },
    { id: 'ocorrido', header: 'Ocorrido em', numeric: true, align: 'left', cell: ev => <span className="whitespace-nowrap text-sm text-slate-700">{formatDateTimeSeconds(ev.occurred_at)}</span> },
    { id: 'status', header: 'Status', cell: ev => <EventStatusBadge status={ev.status} /> },
    {
      id: 'acoes',
      header: 'Ações',
      actions: true,
      cell: ev => (
        <IconButton
          label={`Ver evento ${ev.event_type} (#${ev.id})`}
          icon={<Eye />}
          onClick={() => openDetail(ev.id)}
        />
      ),
    },
  ];

  return (
    <div className="space-y-5">
      <AppDrawer
        open={detailOpen}
        onClose={() => setDetailOpen(false)}
        title="Detalhe do evento"
        size="lg"
        footer={<Button variant="secondary" onClick={() => setDetailOpen(false)}>Fechar</Button>}
      >
        {detailLoading ? (
          <SkeletonTable rows={4} columns={3} compact className="border-0 shadow-none" />
        ) : detailError ? (
          <ErrorState compact title="Não foi possível carregar o evento." onRetry={detailId !== null ? () => openDetail(detailId) : undefined} />
        ) : !detail ? (
          <p className="py-8 text-center text-sm text-slate-600">Evento não encontrado.</p>
        ) : (
          <div className="space-y-4 text-sm">
            <dl className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <DetailItem label="ID da requisição" mono>{requestId}</DetailItem>
              <DetailItem label="ID de correlação" mono>{correlationId}</DetailItem>
            </dl>

            <dl className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <DetailItem label="Tipo do evento" mono>{detail.event_type}</DetailItem>
              <DetailItem label="Entidade">
                {enumLabel(ENTIDADE_LABELS, detail.aggregate_type)} #{detail.aggregate_id ?? '—'}
                <span className="ml-1 font-mono text-xs text-slate-600">({detail.aggregate_type})</span>
              </DetailItem>
              <DetailItem label="Status">
                <EventStatusBadge status={detail.status} />
                <span className="ml-2 font-mono text-xs text-slate-600">{detail.status}</span>
              </DetailItem>
              <DetailItem label="Origem">
                {enumLabel(ORIGEM_LABELS, detail.source)}
                <span className="ml-1 font-mono text-xs text-slate-600">({detail.source})</span>
              </DetailItem>
              <DetailItem label="Autor">{enumLabel(AUTOR_LABELS, detail.actor_type)} #{detail.actor_user_id ?? '—'}</DetailItem>
              <DetailItem label="Ocorrido em">{formatDateTimeSeconds(detail.occurred_at)}</DetailItem>
              <DetailItem label="Registrado em">{formatDateTimeSeconds(detail.created_at)}</DetailItem>
              <DetailItem label="ID do evento" mono>{detail.event_id}</DetailItem>
            </dl>

            <div>
              <p className="mb-1.5 text-xs font-medium text-slate-600">Conteúdo do evento (payload)</p>
              <pre className="max-h-48 overflow-auto rounded-lg bg-ink p-3 font-mono text-xs text-ink-foreground">
                {formatSanitizedJson(detail.payload_json || '{}')}
              </pre>
            </div>

            {detail.metadata_json && detail.metadata_json !== '{}' && (
              <div>
                <p className="mb-1.5 text-xs font-medium text-slate-600">Metadados</p>
                <pre className="max-h-32 overflow-auto rounded-lg bg-ink p-3 font-mono text-xs text-ink-foreground">
                  {formatSanitizedJson(detail.metadata_json)}
                </pre>
              </div>
            )}

            {detail.error_message && (
              <div className="rounded-lg border border-danger-border bg-danger-bg p-3 text-sm text-danger-fg">
                <p className="mb-0.5 text-xs font-semibold">Erro no processamento</p>
                {detail.error_message}
              </div>
            )}
          </div>
        )}
      </AppDrawer>

      <PageHeader
        title="Eventos de Domínio"
        description="Registro estruturado dos acontecimentos do negócio (criações, alterações e mudanças de status)."
        actions={
          <Button variant="secondary" onClick={load} loading={loading && items.length > 0} leftIcon={<RefreshCw className="h-4 w-4" aria-hidden="true" />}>
            Atualizar
          </Button>
        }
      />

      <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4">
        <Field label="Tipo de evento">
          {(p) => (
            <div className="relative">
              <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-500" aria-hidden="true" />
              <Input
                {...p}
                type="search"
                value={filterType}
                onChange={(e) => setFilterType(e.target.value)}
                placeholder="ex.: ciclo.criado"
                className="pl-9"
              />
            </div>
          )}
        </Field>
        <Field label="Entidade">
          <Select placeholder="Todas as entidades" options={ENTIDADE_OPTIONS} value={filterAgg} onChange={(e) => setFilterAgg(e.target.value)} />
        </Field>
        <Field label="Status">
          <Select placeholder="Todos os status" options={EVENT_STATUS_OPTIONS} value={filterStatus} onChange={(e) => setFilterStatus(e.target.value)} />
        </Field>
        {hasFilters && (
          <div className="flex items-end">
            <Button variant="secondary" onClick={clearFilters}>Limpar filtros</Button>
          </div>
        )}
      </div>

      {error ? (
        <div className="rounded-xl border border-slate-200 bg-white">
          <ErrorState title="Não foi possível carregar os eventos." description={error} onRetry={load} retrying={loading} />
        </div>
      ) : (
        <DataTable
          caption="Lista de eventos de domínio"
          data={items}
          columns={columns}
          getRowId={ev => String(ev.id)}
          loading={loading && items.length === 0}
          busy={loading && items.length > 0}
          emptyState={
            <EmptyState
              icon={<Activity className="h-6 w-6" />}
              title={hasFilters ? 'Nenhum evento encontrado para os filtros aplicados.' : 'Nenhum evento encontrado.'}
              action={hasFilters && <Button variant="secondary" onClick={clearFilters}>Limpar filtros</Button>}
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
        itemLabel={{ singular: 'evento', plural: 'eventos' }}
        className="mt-2"
      />
    </div>
  );
};
