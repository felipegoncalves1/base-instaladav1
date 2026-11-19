import React, { useCallback, useEffect, useState } from 'react';
import { Search, RefreshCw, Eye, Activity } from 'lucide-react';
import { Pagination } from '../components/ui/Pagination';
import { useAuth } from '../context/AuthContext';
import { SkeletonTable } from '../components/ui/SkeletonTable';
import { AppDrawer } from '../components/AppDrawer';
import api from '../services/api';
import { formatSanitizedJson, sanitizeDisplayData } from '../utils/security';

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

function fmtDt(iso: string | null | undefined) {
  if (!iso) return '—';
  return new Date(iso).toLocaleString('pt-BR', {
    day: '2-digit',
    month: '2-digit',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
  });
}

function parseMetadata(raw: string | null | undefined) {
  if (!raw) return null;
  try {
    return sanitizeDisplayData(JSON.parse(raw)) as Record<string, any>;
  } catch {
    return null;
  }
}

export const EventosDominio: React.FC = () => {
  const { activeBU } = useAuth();
  const canRead = useCanRead('eventos_dominio');

  const [items, setItems] = useState<DomainEvent[]>([]);
  const [total, setTotal] = useState(0);
  const [page, setPage] = useState(1);
  const pageSize = 20;
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const [filterType, setFilterType] = useState('');
  const [filterAgg, setFilterAgg] = useState('');
  const [filterStatus, setFilterStatus] = useState('');

  const [detail, setDetail] = useState<DomainEventDetail | null>(null);
  const [detailOpen, setDetailOpen] = useState(false);
  const [detailLoading, setDetailLoading] = useState(false);

  const buId = activeBU?.business_unit_id;

  const load = useCallback(async () => {
    if (!buId || !canRead) return;
    setLoading(true);
    setError(null);
    try {
      const res = await api.get('/v1/domain-events', {
        params: {
          page,
          pageSize,
          eventType: filterType || undefined,
          aggregateType: filterAgg || undefined,
          status: filterStatus || undefined,
        },
      });
      setItems(res.data?.data?.data ?? []);
      setTotal(res.data?.data?.total ?? 0);
    } catch {
      setError('Erro ao carregar eventos.');
    } finally {
      setLoading(false);
    }
  }, [buId, canRead, page, filterType, filterAgg, filterStatus]);

  useEffect(() => {
    load();
  }, [load]);

  useEffect(() => {
    setPage(1);
  }, [buId, filterType, filterAgg, filterStatus]);

  const openDetail = async (id: number) => {
    setDetailOpen(true);
    setDetailLoading(true);
    setDetail(null);
    try {
      const res = await api.get(`/v1/domain-events/${id}`);
      setDetail(res.data?.data ?? null);
    } catch {
      setDetail(null);
    } finally {
      setDetailLoading(false);
    }
  };

  if (!canRead) {
    return (
      <div className="flex flex-col items-center justify-center py-20 bg-white rounded-xl border border-border">
        <Activity className="w-10 h-10 text-muted-foreground/40 mb-3" />
        <p className="text-sm font-semibold">Acesso negado</p>
        <p className="text-xs text-muted-foreground mt-1">Permissão <strong>eventos_dominio.read</strong> necessária.</p>
      </div>
    );
  }

  const totalPages = Math.max(1, Math.ceil(total / pageSize));

  const statusColor = (value: string) => {
    if (value === 'RECORDED') return 'bg-blue-100 text-blue-700';
    if (value === 'PROCESSED') return 'bg-green-100 text-green-700';
    if (value === 'ERROR') return 'bg-red-100 text-red-700';
    return 'bg-slate-100 text-slate-600';
  };

  const detailMetadata = parseMetadata(detail?.metadata_json);
  const requestId = detailMetadata?.requestId || '—';
  const correlationId = detail?.correlation_id || detailMetadata?.correlationId || '—';

  return (
    <div className="space-y-5">
      <AppDrawer
        open={detailOpen}
        onClose={() => setDetailOpen(false)}
        title="Detalhe do Evento"
        size="lg"
        footer={<button onClick={() => setDetailOpen(false)} className="px-4 py-2 text-xs font-semibold border border-border rounded-lg hover:bg-slate-50">Fechar</button>}
      >
        {detailLoading ? (
          <SkeletonTable rows={4} columns={3} compact className="border-0 shadow-none" />
        ) : !detail ? (
          <p className="text-sm text-center py-8 text-muted-foreground">Evento não encontrado.</p>
        ) : (
          <div className="space-y-4 text-sm">
            <div className="grid grid-cols-2 gap-3">
              <div className="bg-[#f8fafc] rounded-lg p-2.5 border border-slate-100">
                <p className="text-[10px] font-bold text-muted-foreground uppercase tracking-wide">Request ID</p>
                <p className="text-xs font-medium text-foreground truncate mt-0.5">{requestId}</p>
              </div>
              <div className="bg-[#f8fafc] rounded-lg p-2.5 border border-slate-100">
                <p className="text-[10px] font-bold text-muted-foreground uppercase tracking-wide">Correlation ID</p>
                <p className="text-xs font-medium text-foreground truncate mt-0.5">{correlationId}</p>
              </div>
            </div>

            <div className="grid grid-cols-2 gap-3">
              {[
                ['Tipo', detail.event_type],
                ['Entidade', `${detail.aggregate_type} #${detail.aggregate_id ?? '—'}`],
                ['Status', detail.status],
                ['Origem', detail.source],
                ['Actor', `${detail.actor_type} #${detail.actor_user_id ?? '—'}`],
                ['Ocorrido em', fmtDt(detail.occurred_at)],
                ['Registrado em', fmtDt(detail.created_at)],
                ['Event ID', detail.event_id],
              ].map(([label, value]) => (
                <div key={label} className="bg-[#f8fafc] rounded-lg p-2.5 border border-slate-100">
                  <p className="text-[10px] font-bold text-muted-foreground uppercase tracking-wide">{label}</p>
                  <p className="text-xs font-medium text-foreground truncate mt-0.5">{value}</p>
                </div>
              ))}
            </div>

            <div>
              <p className="text-[10px] font-bold text-muted-foreground uppercase tracking-wide mb-1.5">Payload</p>
              <pre className="bg-slate-900 text-green-400 text-[10px] p-3 rounded-lg overflow-auto max-h-48 font-mono">
                {formatSanitizedJson(detail.payload_json || '{}')}
              </pre>
            </div>

            {detail.metadata_json && detail.metadata_json !== '{}' && (
              <div>
                <p className="text-[10px] font-bold text-muted-foreground uppercase tracking-wide mb-1.5">Metadata</p>
                <pre className="bg-slate-900 text-blue-300 text-[10px] p-3 rounded-lg overflow-auto max-h-32 font-mono">
                  {formatSanitizedJson(detail.metadata_json)}
                </pre>
              </div>
            )}

            {detail.error_message && (
              <div className="p-3 bg-red-50 border border-red-200 rounded-lg text-xs text-danger">{detail.error_message}</div>
            )}
          </div>
        )}
      </AppDrawer>

      <div className="flex items-center justify-between">
        <div className="flex items-center gap-2.5">
          <Activity className="w-5 h-5 text-primary" />
          <div>
            <h1 className="text-xl font-bold text-slate-800">Eventos de Domínio</h1>
            <p className="text-sm text-slate-500 mt-0.5">Registro estruturado de acontecimentos do negócio</p>
          </div>
        </div>
        <button onClick={load} title="Atualizar" className="p-1.5 rounded-md text-muted-foreground hover:text-foreground hover:bg-slate-100">
          <RefreshCw className="w-4 h-4" />
        </button>
      </div>

      <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
        <div className="relative">
          <Search className="w-4 h-4 text-muted-foreground absolute left-3 top-1/2 -translate-y-1/2" />
          <input
            type="text"
            value={filterType}
            onChange={(e) => setFilterType(e.target.value)}
            placeholder="Tipo de evento (ex: ciclo.criado)"
            className="w-full pl-9 pr-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 placeholder:text-slate-400"
          />
        </div>
        <select
          value={filterAgg}
          onChange={(e) => setFilterAgg(e.target.value)}
          className="px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 text-slate-700"
        >
          <option value="">Todas as entidades</option>
          {['ciclo', 'ativo', 'contrato', 'localidade', 'usuario', 'cliente', 'projeto'].map((value) => (
            <option key={value} value={value}>{value}</option>
          ))}
        </select>
        <select
          value={filterStatus}
          onChange={(e) => setFilterStatus(e.target.value)}
          className="px-3 py-2.5 text-sm border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-2 focus:ring-primary/25 text-slate-700"
        >
          <option value="">Todos os status</option>
          {['RECORDED', 'PROCESSED', 'IGNORED', 'ERROR'].map((value) => (
            <option key={value} value={value}>{value}</option>
          ))}
        </select>
      </div>

      <div className="rounded-xl border border-border bg-white overflow-hidden shadow-sm">
        {loading ? (
          <SkeletonTable rows={8} columns={5} className="border-0 rounded-none shadow-none" />
        ) : error ? (
          <div className="p-8 text-center text-sm text-danger">{error}</div>
        ) : items.length === 0 ? (
          <div className="flex flex-col items-center justify-center py-16">
            <Activity className="w-10 h-10 text-muted-foreground/30 mb-3" />
            <p className="text-sm font-semibold text-foreground">Nenhum evento encontrado.</p>
          </div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead className="border-b border-border bg-slate-50">
                <tr>
                  <th className="px-4 py-3 text-left text-[10px] font-bold text-slate-500 uppercase tracking-wider">Tipo do Evento</th>
                  <th className="px-4 py-3 text-left text-[10px] font-bold text-slate-500 uppercase tracking-wider">Entidade</th>
                  <th className="px-4 py-3 text-left text-[10px] font-bold text-slate-500 uppercase tracking-wider">Origem</th>
                  <th className="px-4 py-3 text-left text-[10px] font-bold text-slate-500 uppercase tracking-wider">Ocorrido em</th>
                  <th className="px-4 py-3 text-left text-[10px] font-bold text-slate-500 uppercase tracking-wider">Status</th>
                  <th className="px-4 py-3 text-right text-[10px] font-bold text-slate-500 uppercase tracking-wider">Ver</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-border">
                {items.map((ev) => (
                  <tr key={ev.id} className="hover:bg-slate-50/80 transition-colors">
                    <td className="px-4 py-3">
                      <p className="font-mono text-xs font-semibold text-primary">{ev.event_type}</p>
                    </td>
                    <td className="px-4 py-3 text-xs text-slate-600">
                      <span className="font-medium">{ev.aggregate_type}</span>
                      {ev.aggregate_id && <span className="text-muted-foreground ml-1">#{ev.aggregate_id}</span>}
                    </td>
                    <td className="px-4 py-3">
                      <span className="text-[10px] font-semibold bg-slate-100 text-slate-600 px-1.5 py-0.5 rounded">{ev.source}</span>
                    </td>
                    <td className="px-4 py-3 text-xs text-slate-600 whitespace-nowrap">{fmtDt(ev.occurred_at)}</td>
                    <td className="px-4 py-3">
                      <span className={`text-[10px] font-bold px-2 py-0.5 rounded-full ${statusColor(ev.status)}`}>{ev.status}</span>
                    </td>
                    <td className="px-4 py-3 text-right">
                      <button
                        onClick={() => openDetail(ev.id)}
                        className="p-1.5 text-muted-foreground hover:text-primary hover:bg-primary/10 rounded-md transition"
                      >
                        <Eye className="w-3.5 h-3.5" />
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      <Pagination page={page} totalPages={totalPages} total={total} pageSize={pageSize} onPageChange={setPage} showGoTo className="mt-2" />
    </div>
  );
};
