import { useCallback, useEffect, useRef, useState } from 'react';
import { pendenciasIntegracaoService } from '../services/pendenciasIntegracaoService';

// ─── Contador do menu "Pendências de integração" (bloco B15, ABI-16) ──────────
// O total de itens sem ciência das abas que o usuário vê, na abrangência
// (GET /v1/integracoes/pendencias/resumo). Recontagem limitada a 1 por minuto;
// a tela avisa o menu depois de registrar uma ciência ou reenviar.

export const PENDENCIAS_INTEGRACAO_CHANGED_EVENT = 'pendencias-integracao:changed';

export function notifyPendenciasIntegracaoChanged(): void {
  if (typeof window !== 'undefined') window.dispatchEvent(new Event(PENDENCIAS_INTEGRACAO_CHANGED_EVENT));
}

const MIN_INTERVAL_MS = 60_000;

/**
 * @param enabled    só consulta com alguma das permissões das abas e empresa ativa
 * @param refreshKey muda a cada navegação (recontagem limitada a 1 por minuto)
 */
export function usePendenciasIntegracaoCount(enabled: boolean, refreshKey?: unknown): number | null {
  const [count, setCount] = useState<number | null>(null);
  const lastFetchRef = useRef(0);
  const inFlightRef = useRef(false);

  const load = useCallback(async (force = false) => {
    if (!enabled || inFlightRef.current) return;
    if (!force && Date.now() - lastFetchRef.current < MIN_INTERVAL_MS) return;
    inFlightRef.current = true;
    try {
      const res = await pendenciasIntegracaoService.resumo();
      const resumo = res?.data?.data;
      if (resumo) setCount(resumo.contadores.total ?? 0);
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
    window.addEventListener(PENDENCIAS_INTEGRACAO_CHANGED_EVENT, handler);
    return () => window.removeEventListener(PENDENCIAS_INTEGRACAO_CHANGED_EVENT, handler);
  }, [enabled, load]);

  return count;
}
