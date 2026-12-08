import React, { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { ChevronRight, Inbox } from 'lucide-react';
import { useModulePermission } from '../baseInstalada/shared';
import { solicitacoesOeService, type ResumoSolicitacoesOe } from '../../services/solicitacoesOeService';

// ─── Cartão "Solicitações do OE" da página Início (bloco B13, ABI-02) ─────────
// Aguardando análise e Atrasadas, só para quem tem `solicitacoes_oe` consultar;
// no bloco B14, também as próximas a analisar (até três, com o link para a análise).
// Consulta própria (GET /v1/solicitacoes-oe/resumo), separada dos contadores da
// página Início; falha = o cartão não aparece (é auxiliar).

export const SolicitacoesOeCard: React.FC = () => {
  const { canRead } = useModulePermission('solicitacoes_oe');
  const [resumo, setResumo] = useState<ResumoSolicitacoesOe | null>(null);

  useEffect(() => {
    if (!canRead) return;
    let cancelled = false;
    Promise.resolve()
      .then(() => solicitacoesOeService.resumo())
      .then(res => { if (!cancelled) setResumo(res?.data?.data ?? null); })
      .catch(() => { if (!cancelled) setResumo(null); });
    return () => { cancelled = true; };
  }, [canRead]);

  if (!canRead || !resumo) return null;

  const item = (label: string, valor: number, destino: string, alerta: boolean) => (
    <li>
      <Link to={destino} className="flex items-center gap-3 rounded-lg border border-slate-200 p-2.5 transition-colors hover:border-slate-400 hover:bg-slate-50">
        <span className={`min-w-[2.5rem] rounded-full px-2 py-0.5 text-center text-sm font-semibold tabular-nums ${alerta && valor > 0 ? 'bg-red-100 text-red-800' : 'bg-slate-100 text-slate-800'}`}>
          {valor}
        </span>
        <span className="min-w-0 flex-1 text-sm font-medium text-slate-900">{label}</span>
        <ChevronRight className="h-4 w-4 flex-shrink-0 text-slate-400" aria-hidden="true" />
      </Link>
    </li>
  );

  return (
    <section aria-labelledby="home-solicitacoes-oe" className="space-y-3 rounded-xl border border-slate-200 bg-white p-4 shadow-sm">
      <h2 id="home-solicitacoes-oe" className="flex items-center gap-2 text-base font-semibold text-slate-900">
        <Inbox className="h-4 w-4 text-slate-500" aria-hidden="true" /> Solicitações do OE
      </h2>
      <ul className="grid grid-cols-1 gap-2 sm:grid-cols-2">
        {item('Aguardando análise', resumo.aguardando_analise, '/solicitacoes-oe?situacao=AGUARDANDO_ANALISE', false)}
        {item('Atrasadas', resumo.atrasadas, '/solicitacoes-oe', true)}
      </ul>
      {/* Bloco B14: as próximas a analisar, na ordem da fila, levam direto à análise (ABI-03). */}
      {(resumo.proximas?.length ?? 0) > 0 && (
        <div>
          <h3 className="text-xs font-medium text-slate-600">Próximas a analisar</h3>
          <ul className="mt-1 space-y-1">
            {resumo.proximas!.map(p => (
              <li key={p.id}>
                <Link to={`/solicitacoes-oe/${p.id}`} className="flex flex-wrap items-center gap-2 text-sm text-slate-900 hover:underline">
                  <span className="font-mono text-primary">nº {p.numero_solicitacao}</span>
                  <span>{p.tipo_rotulo}</span>
                  <span className="text-slate-600">· {p.situacao_rotulo} · {p.idade_dias} {p.idade_dias === 1 ? 'dia' : 'dias'}</span>
                  {p.atrasada && <span className="rounded-full bg-red-100 px-2 py-0.5 text-xs font-medium text-red-800">Atrasada</span>}
                </Link>
              </li>
            ))}
          </ul>
        </div>
      )}
    </section>
  );
};
