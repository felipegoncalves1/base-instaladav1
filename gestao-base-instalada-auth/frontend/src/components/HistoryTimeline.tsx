import React, { useCallback, useEffect, useState } from 'react';
import { ArrowRight, History } from 'lucide-react';
import { EmptyState, ErrorState } from './ui';
import { historyService, type HistoryEntry, type HistoryResource } from '../services/historyService';
import { apiErrorText } from '../services/apiError';
import { formatDate, formatDateTime } from '../utils/format';
import { statusLabel } from '../utils/statusRegistry';

// ─── Histórico de alterações de um registro ───────────────────────────────────
// "Quem mudou o quê, quando, de → para". As chaves estrangeiras já chegam como
// texto da API. Falha aparece só neste bloco, com "Tentar novamente".

export interface HistoryTimelineProps {
  resource: HistoryResource;
  recordId: number;
  /** Nome de cada campo para quem lê (ex.: { razao_social: 'Razão social' }). */
  fieldLabels: Record<string, string>;
  /** Formatação própria de um campo (ex.: status do ciclo); devolva undefined para o padrão. */
  formatValue?: (field: string, value: unknown) => string | undefined;
}

const TYPE_LABEL: Record<HistoryEntry['type'], string> = { create: 'Cadastro', update: 'Alteração', delete: 'Exclusão' };
const DATE_RE = /^\d{4}-\d{2}-\d{2}$/;
const DATETIME_RE = /^\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}/;

export function humanizeField(field: string): string {
  const text = field.replace(/Ids$/, 's').replace(/_id$/, '').replace(/_/g, ' ');
  return text.charAt(0).toUpperCase() + text.slice(1);
}

export function defaultFormatValue(field: string, value: unknown): string {
  if (value === null || value === undefined || value === '') return '—';
  if (typeof value === 'boolean') return value ? 'Sim' : 'Não';
  if (Array.isArray(value)) return value.length ? value.map(v => defaultFormatValue(field, v)).join(', ') : '—';
  if (typeof value === 'object') return JSON.stringify(value);
  const text = String(value);
  if (field === 'status' && /^[A-Z_]+$/.test(text)) return statusLabel('cadastro', text);
  if (text === 'SIM') return 'Sim';
  if (text === 'NAO') return 'Não';
  if (DATE_RE.test(text)) return formatDate(text);
  if (DATETIME_RE.test(text)) return /T00:00:00(\.0+)?Z?$/.test(text) ? formatDate(text) : formatDateTime(text);
  return text;
}

export const HistoryTimeline: React.FC<HistoryTimelineProps> = ({ resource, recordId, fieldLabels, formatValue }) => {
  const [entries, setEntries] = useState<HistoryEntry[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const res = await historyService.get(resource, recordId);
      setEntries(Array.isArray(res.data?.data) ? res.data.data : []);
    } catch (err) {
      setError(apiErrorText(err, 'Não foi possível carregar o histórico.'));
    } finally {
      setLoading(false);
    }
  }, [resource, recordId]);

  useEffect(() => { void load(); }, [load]);

  const label = (field: string) => fieldLabels[field] ?? humanizeField(field);
  const show = (field: string, value: unknown) => formatValue?.(field, value) ?? defaultFormatValue(field, value);

  if (loading && !entries) {
    return (
      <div className="space-y-2" aria-busy="true" data-skeleton>
        {[1, 2, 3].map(i => <div key={i} className="skeleton-wave h-12 rounded-lg" />)}
      </div>
    );
  }
  if (error) return <ErrorState compact title={error} onRetry={() => void load()} retrying={loading} />;
  if (!entries || entries.length === 0) {
    return <EmptyState compact icon={<History className="h-6 w-6" />} title="Nenhuma alteração registrada" description="As alterações deste registro aparecem aqui." />;
  }

  return (
    <ol aria-label="Histórico de alterações" className="space-y-3">
      {entries.map(entry => (
        <li key={entry.id} className="rounded-lg border border-slate-200 bg-white px-4 py-3">
          <p className="flex flex-wrap items-baseline gap-x-2 text-sm">
            <span className="font-semibold text-slate-800">{TYPE_LABEL[entry.type]}</span>
            <span className="text-slate-600">
              {formatDateTime(entry.at)} · {entry.actor?.name ?? 'Sistema ou integração'}
            </span>
          </p>
          {entry.changes.length > 0 && (
            <dl className="mt-2 space-y-1 text-sm">
              {entry.changes.map(change => (
                <div key={change.field} className="flex flex-wrap items-baseline gap-x-1.5">
                  <dt className="font-medium text-slate-700">{label(change.field)}:</dt>
                  <dd className="flex min-w-0 flex-wrap items-baseline gap-x-1.5 text-slate-800">
                    {entry.type === 'update' ? (
                      <>
                        <span className="break-words text-slate-600 line-through decoration-slate-400">{show(change.field, change.oldValue)}</span>
                        <ArrowRight className="h-3.5 w-3.5 flex-shrink-0 self-center text-slate-500" aria-label="para" />
                        <span className="break-words">{show(change.field, change.newValue)}</span>
                      </>
                    ) : (
                      <span className="break-words">{show(change.field, entry.type === 'delete' ? change.oldValue : change.newValue)}</span>
                    )}
                  </dd>
                </div>
              ))}
            </dl>
          )}
        </li>
      ))}
    </ol>
  );
};

/** Seção recolhível "Histórico de alterações" para gavetas de edição (carrega ao abrir). */
export const HistorySection: React.FC<HistoryTimelineProps> = props => {
  const [open, setOpen] = useState(false);
  return (
    <section className="border-t border-slate-200 pt-4">
      <button
        type="button"
        aria-expanded={open}
        onClick={() => setOpen(v => !v)}
        className="inline-flex items-center gap-1.5 rounded-md text-sm font-semibold text-slate-800 hover:text-slate-950"
      >
        <History className="h-4 w-4 text-slate-500" aria-hidden="true" />
        Histórico de alterações
      </button>
      {open && <div className="mt-3"><HistoryTimeline {...props} /></div>}
    </section>
  );
};
