import React, { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { CircleCheck, TriangleAlert } from 'lucide-react';
import { SkeletonTable } from '../ui/SkeletonTable';
import { ErrorState } from '../ui';
import { baseInstaladaService } from '../../services/baseInstaladaService';
import type { ConferenciaOe, PendenciaOe } from '../../services/baseInstaladaService';
import { apiErrorMessage } from './shared';

// ─── Painel "Conferência para o OE" (bloco B11, ABI-10) ──────────────────────
// Mostra os pontos que deixariam o ciclo inconsistente no OE. É informativo (não
// bloqueia); cada ponto tem a mensagem e o link para corrigir. Segue a
// abrangência do usuário, e não o Projeto ativo.

/** Para onde ir corrigir o ponto (o cadastro de onde ele vem). */
export function linkDaPendencia(pendencia: PendenciaOe, cicloCodigo: string): { to: string; label: string } {
  const { tipo, id, projeto_id: projetoId } = pendencia.link;
  switch (tipo) {
    case 'contrato':
      return { to: `/contratos/${id}/dossie`, label: 'Abrir o Contrato' };
    case 'ativo':
      return { to: `/ativos/${id}/dossie`, label: 'Abrir o Ativo' };
    case 'cliente':
      return { to: '/clientes', label: 'Abrir Clientes' };
    case 'vinculos_clientes':
      return {
        to: `/vinculos-clientes?cliente_id=${id}${projetoId ? `&projeto_id=${projetoId}` : ''}`,
        label: 'Abrir os Vínculos de Clientes da loja',
      };
    default:
      return { to: `/base-instalada/geral?busca=${encodeURIComponent(cicloCodigo)}`, label: 'Abrir o ciclo' };
  }
}

export const ConferenciaOePanel: React.FC<{ cicloId: number; headingLevel?: 'h3' | 'h2' }> = ({ cicloId, headingLevel = 'h3' }) => {
  const [conferencia, setConferencia] = useState<ConferenciaOe | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [tentativa, setTentativa] = useState(0);

  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    setError(null);
    Promise.resolve()
      .then(() => baseInstaladaService.getConferenciaOe(cicloId))
      .then(res => { if (!cancelled) setConferencia(res?.data?.data ?? null); })
      .catch(err => { if (!cancelled) setError(apiErrorMessage(err, 'Não foi possível carregar a conferência para o OE.')); })
      .finally(() => { if (!cancelled) setLoading(false); });
    return () => { cancelled = true; };
  }, [cicloId, tentativa]);

  const Heading = headingLevel;
  return (
    <section aria-labelledby={`conferencia-oe-${cicloId}`} className="space-y-2">
      <Heading id={`conferencia-oe-${cicloId}`} className="text-sm font-semibold text-slate-800">Conferência para o OE</Heading>
      <p className="text-xs text-slate-600">
        Pontos que deixariam o ciclo inconsistente no Novo OE. O painel é informativo: corrija na origem pelo link de cada ponto.
      </p>
      {loading ? (
        <SkeletonTable rows={2} columns={1} compact className="border-0 shadow-none" />
      ) : error ? (
        <ErrorState compact title="Conferência indisponível." description={error} onRetry={() => setTentativa(t => t + 1)} />
      ) : !conferencia || conferencia.pendencias.length === 0 ? (
        <p className="flex items-center gap-2 rounded-lg border border-emerald-200 bg-emerald-50 px-3 py-2 text-sm text-emerald-800">
          <CircleCheck className="h-4 w-4" aria-hidden="true" />
          Nenhuma pendência para o OE.
        </p>
      ) : (
        <ul className="space-y-2" aria-label={`${conferencia.total} pendência(s) para o OE`}>
          {conferencia.pendencias.map(p => {
            const link = linkDaPendencia(p, conferencia.ciclo_codigo);
            return (
              <li key={p.codigo} className="flex items-start gap-2 rounded-lg border border-amber-200 bg-amber-50 px-3 py-2">
                <TriangleAlert className="mt-0.5 h-4 w-4 flex-shrink-0 text-amber-700" aria-hidden="true" />
                <div className="min-w-0 text-sm">
                  <p className="font-semibold text-slate-800">{p.verificacao}</p>
                  <p className="text-slate-700">{p.mensagem}</p>
                  <Link to={link.to} className="text-xs font-medium text-primary underline-offset-2 hover:underline">{link.label}</Link>
                </div>
              </li>
            );
          })}
        </ul>
      )}
    </section>
  );
};
