import React from 'react';
import { SkeletonTimelineEntry } from '../ui/SkeletonKpiGrid';
import { ErrorState, StatusBadge } from '../ui';
import { cicloStatusDotColor } from '../../utils/cicloStatusHelpers';
import { formatDateTime } from '../../utils/format';
import { cn } from '../../lib/utils';
import { humanizeCodes, type TimelineState } from './shared';

// ─── Histórico do ciclo (UX-046: marcador neutro e tipo do evento no rótulo) ─

/** Tipo do evento por extenso (a cor deixou de identificar o tipo). */
const TIPO_NOME: Record<string, string> = {
  CRIACAO: 'Criação',
  ALTERACAO_STATUS: 'Mudança de status',
  ENCERRAMENTO: 'Encerramento',
  CANCELAMENTO: 'Cancelamento',
  ALTERACAO_STATUS_OPERACIONAL: 'Status operacional',
  ALTERACAO_FINANCEIRA: 'Financeiro',
  ALTERACAO_VINCULO: 'Vínculo',
  ALTERACAO_MONITORAMENTO: 'Monitoramento',
  TROCA_TECNICA: 'Troca técnica',
  ALTERACAO: 'Alteração',
};

const TIPO_TITULO: Record<string, string> = {
  ALTERACAO_FINANCEIRA: 'Valores financeiros atualizados',
  ALTERACAO_STATUS_OPERACIONAL: 'Status operacional alterado',
  ALTERACAO_MONITORAMENTO: 'Monitoramento alterado',
  ALTERACAO_VINCULO: 'Vínculo atualizado',
  TROCA_TECNICA: 'Troca técnica registrada',
  ALTERACAO: 'Ciclo atualizado',
};

const NEUTRAL_DOT = 'bg-slate-400';

const Autor: React.FC<{ usuario?: string | null }> = ({ usuario }) =>
  usuario && usuario !== 'Sistema' ? <span>por {usuario}</span> : null;

export interface TimelinePanelProps {
  state: TimelineState;
  cicloCode: string;
  onRetry?: () => void;
}

export const TimelinePanel: React.FC<TimelinePanelProps> = ({ state, cicloCode, onRetry }) => {
  const label = `Histórico do ciclo ${cicloCode}`;

  if (state.loading) {
    return (
      <div role="status" aria-label={`Carregando ${label.toLowerCase()}`}>
        <SkeletonTimelineEntry />
      </div>
    );
  }
  if (state.error) {
    return <ErrorState compact title="Não foi possível carregar o histórico." description={state.error} onRetry={onRetry} />;
  }
  if (!state.data) return null;

  const { timeline, resumo, limitacao } = state.data;

  if (limitacao || !timeline || timeline.length === 0) {
    return (
      <p className="p-4 text-sm text-slate-600">
        {limitacao ?? 'Histórico detalhado ainda não disponível para este ciclo.'}
      </p>
    );
  }

  // Cada período de status é ligado ao evento que o iniciou (criação ou mudança de status).
  const periodos = resumo?.periodos_status ?? [];
  const durPorStatus = resumo?.duracao_por_status ?? [];
  const statusChanges = timeline.filter(e => e.tipo === 'ALTERACAO_STATUS');
  const criacaoEvt = timeline.find(e => e.tipo === 'CRIACAO');
  const encerramentoEvt = timeline.find(e => e.tipo === 'ENCERRAMENTO' || e.tipo === 'CANCELAMENTO');

  const statusHistory = periodos.map((periodo, idx) => {
    const trigEvent = idx === 0 ? criacaoEvt : (statusChanges[idx - 1] ?? null);
    return { periodo, duracao: durPorStatus[idx] ?? null, usuario: trigEvent?.usuario ?? null };
  });

  const secondaryEvents = timeline.filter(e =>
    e.tipo !== 'CRIACAO' && e.tipo !== 'ALTERACAO_STATUS' &&
    e.tipo !== 'ENCERRAMENTO' && e.tipo !== 'CANCELAMENTO',
  );

  return (
    <section aria-label={label} className="space-y-4 bg-slate-50 p-4">
      {statusHistory.length > 0 && (
        <div>
          <h4 className="mb-2.5 text-sm font-semibold text-slate-700">Histórico de status</h4>
          <div className="relative pl-4">
            <span aria-hidden="true" className="absolute bottom-2 left-[0.4375rem] top-2 w-px bg-slate-200" />
            <ol className="space-y-2">
              {encerramentoEvt && (
                <li className="relative">
                  <span aria-hidden="true" className={cn('absolute -left-[0.875rem] top-3 h-2.5 w-2.5 rounded-full border-2 border-white', NEUTRAL_DOT)} />
                  <div className="rounded-lg border border-slate-200 bg-white px-3 py-2.5">
                    <div className="flex flex-wrap items-center justify-between gap-x-2 gap-y-1">
                      <p className="text-sm font-semibold text-slate-800">
                        <span className="mr-1.5 text-xs font-medium text-slate-600">{TIPO_NOME[encerramentoEvt.tipo]}:</span>
                        {encerramentoEvt.titulo}
                      </p>
                      <span className="text-xs text-slate-600">{formatDateTime(encerramentoEvt.data_hora, '')}</span>
                    </div>
                    {encerramentoEvt.metadados?.motivo && (
                      <p className="mt-0.5 text-sm text-slate-700">Motivo: {encerramentoEvt.metadados.motivo}</p>
                    )}
                    <p className="mt-0.5 text-xs text-slate-600"><Autor usuario={encerramentoEvt.usuario} /></p>
                  </div>
                </li>
              )}
              {[...statusHistory].reverse().map(({ periodo, duracao, usuario }, idx) => (
                <li key={`${periodo.status}-${periodo.inicio}-${idx}`} className="relative">
                  {/* Só o período vigente leva a cor do status; os demais ficam neutros. */}
                  <span
                    aria-hidden="true"
                    className={cn(
                      'absolute -left-[0.875rem] top-3 h-2.5 w-2.5 rounded-full border-2 border-white',
                      periodo.vigente ? cicloStatusDotColor(periodo.status) : NEUTRAL_DOT,
                    )}
                  />
                  <div className={cn('rounded-lg border bg-white px-3 py-2.5', periodo.vigente ? 'border-slate-400' : 'border-slate-200')}>
                    <div className="mb-1.5 flex items-center justify-between gap-2">
                      <StatusBadge domain="ciclo" status={periodo.status} plain />
                      {periodo.vigente && <span className="text-xs font-semibold text-slate-700">Vigente</span>}
                    </div>
                    <dl className="grid grid-cols-2 gap-x-3 text-sm">
                      <div>
                        <dt className="text-xs font-medium text-slate-600">Início</dt>
                        <dd className="font-medium text-slate-800">{periodo.inicio_formatado}</dd>
                      </div>
                      <div>
                        <dt className="text-xs font-medium text-slate-600">Fim</dt>
                        <dd className={cn('text-slate-800', periodo.vigente ? 'font-semibold' : 'font-medium')}>{periodo.fim_formatado}</dd>
                      </div>
                    </dl>
                    {(duracao || (usuario && usuario !== 'Sistema')) && (
                      <p className="mt-1.5 flex flex-wrap gap-x-3 text-xs text-slate-600">
                        {duracao && <span>Duração: {duracao.duracao.texto}{periodo.vigente ? ' (em andamento)' : ''}</span>}
                        <Autor usuario={usuario} />
                      </p>
                    )}
                  </div>
                </li>
              ))}
            </ol>
          </div>
        </div>
      )}

      {secondaryEvents.length > 0 && (
        <div>
          <h4 className="mb-2 text-sm font-semibold text-slate-700">Outras alterações</h4>
          <ul className="space-y-1.5">
            {secondaryEvents.map(ev => (
              <li key={ev.id} className="flex items-start gap-2 rounded-lg border border-slate-200 bg-white px-3 py-2">
                <span aria-hidden="true" className={cn('mt-1.5 h-2 w-2 flex-shrink-0 rounded-full', NEUTRAL_DOT)} />
                <div className="min-w-0 flex-1">
                  <div className="flex flex-wrap items-center justify-between gap-x-2 gap-y-0.5">
                    <p className="text-sm font-semibold text-slate-800">
                      <span className="mr-1.5 text-xs font-medium text-slate-600">{TIPO_NOME[ev.tipo] ?? 'Alteração'}:</span>
                      {TIPO_TITULO[ev.tipo] ?? ev.titulo}
                    </p>
                    <span className="whitespace-nowrap text-xs text-slate-600">{formatDateTime(ev.data_hora, '')}</span>
                  </div>
                  {ev.descricao && <p className="mt-0.5 text-sm text-slate-700">{humanizeCodes(ev.descricao)}</p>}
                  {ev.usuario && ev.usuario !== 'Sistema' && (
                    <p className="mt-0.5 text-xs text-slate-600">por {ev.usuario}</p>
                  )}
                </div>
              </li>
            ))}
          </ul>
        </div>
      )}
    </section>
  );
};
