import { useCallback, useEffect, useRef, useState } from 'react';
import { solicitacoesOeService } from '../services/solicitacoesOeService';

// ─── Contador do menu "Solicitações do OE" (bloco B13, ABI-02) ───────────────
// Aguardando análise + Em reanálise da empresa ativa, nos Projetos da
// abrangência do usuário (GET /v1/solicitacoes-oe/resumo). Recontagem limitada
// a 1 por minuto; a fila avisa o menu depois de mudar algo.

export const SOLICITACOES_OE_CHANGED_EVENT = 'solicitacoes-oe:changed';

export function notifySolicitacoesOeChanged(): void {
  if (typeof window !== 'undefined') window.dispatchEvent(new Event(SOLICITACOES_OE_CHANGED_EVENT));
}

const MIN_INTERVAL_MS = 60_000;

/**
 * @param enabled    só consulta com `solicitacoes_oe` consultar e empresa ativa
 * @param refreshKey muda a cada navegação (recontagem limitada a 1 por minuto)
 */
export function useSolicitacoesOeCount(enabled: boolean, refreshKey?: unknown): number | null {
  const [count, setCount] = useState<number | null>(null);
  const lastFetchRef = useRef(0);
  const inFlightRef = useRef(false);

  const load = useCallback(async (force = false) => {
    if (!enabled || inFlightRef.current) return;
    if (!force && Date.now() - lastFetchRef.current < MIN_INTERVAL_MS) return;
    inFlightRef.current = true;
    try {
      const res = await solicitacoesOeService.resumo();
      const resumo = res?.data?.data;
      if (resumo) setCount((resumo.aguardando_analise ?? 0) + (resumo.em_reanalise ?? 0));
      lastFetchRef.current = Date.now();
    } catch {
      // Contador é auxiliar: falha silenciosa, o item continua no menu.
    } finally {
      inFlightRef.current = false;
    }
  }, [enabled]);

  useEffect(() => {
    if (!enabled) { setCount(null); return; }
    void load();
  }, [enabled, refreshKey, load]);

  useEffect(() => {
    if (!enabled) return;
    const handler = () => { void load(true); };
    window.addEventListener(SOLICITACOES_OE_CHANGED_EVENT, handler);
    return () => window.removeEventListener(SOLICITACOES_OE_CHANGED_EVENT, handler);
  }, [enabled, load]);

  return count;
}
