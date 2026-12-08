import React, { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { Inbox } from 'lucide-react';
import { solicitacoesOeService, type SolicitacaoOeDoCiclo } from '../../services/solicitacoesOeService';

// ─── Aviso de Solicitação do OE em análise (bloco B13, ABI-02) ────────────────
// Na tela do ciclo: "Há Solicitação do OE em análise para este ciclo: nº {Nº}
// ({tipo})", para o ciclo ou para o Ativo dele. Não bloqueia a edição. O link
// leva à análise da solicitação (bloco B14, ABI-03); sem `solicitacoes_oe`
// consultar, o aviso aparece sem o link. Falha na consulta = nenhum aviso.

/** `podeAbrirFila` = o usuário tem `solicitacoes_oe` consultar (quem monta o detalhe do ciclo informa; sem a informação, sem o link). */
export const SolicitacaoOeAviso: React.FC<{ cicloId: number; podeAbrirFila?: boolean }> = ({ cicloId, podeAbrirFila = false }) => {
  const [solicitacoes, setSolicitacoes] = useState<SolicitacaoOeDoCiclo[]>([]);

  useEffect(() => {
    let cancelled = false;
    setSolicitacoes([]);
    Promise.resolve()
      .then(() => solicitacoesOeService.doCiclo(cicloId))
      .then(res => { if (!cancelled) setSolicitacoes(Array.isArray(res?.data?.data) ? res.data.data : []); })
      .catch(() => { if (!cancelled) setSolicitacoes([]); });
    return () => { cancelled = true; };
  }, [cicloId]);

  if (solicitacoes.length === 0) return null;

  return (
    <div role="status" className="space-y-1 rounded-lg border border-sky-200 bg-sky-50 px-3 py-2 text-sm text-sky-900">
      {solicitacoes.map(s => (
        <p key={s.id} className="flex flex-wrap items-center gap-2">
          <Inbox className="h-4 w-4 flex-shrink-0" aria-hidden="true" />
          <span className="font-medium">{s.aviso}</span>
          {podeAbrirFila && (
            <Link to={`/solicitacoes-oe/${s.id}`}
              className="text-xs font-medium text-primary underline-offset-2 hover:underline">
              Ver a solicitação nº {s.numero_solicitacao}
            </Link>
          )}
        </p>
      ))}
    </div>
  );
};
