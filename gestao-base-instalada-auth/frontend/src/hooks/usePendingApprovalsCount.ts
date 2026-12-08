import { useCallback, useEffect, useRef, useState } from 'react';
import { approvalService } from '../services/approvalService';

// ─── Contador de aprovações pendentes do menu (D-17) ─────────────────────────
// Usa o MESMO endpoint da tela de Aprovação de Usuários
// (GET /v1/admin/approval/pending) e conta os itens. Nenhum endpoint novo.

export const APPROVALS_CHANGED_EVENT = 'approvals:changed';

/** Avise o menu depois de aprovar/rejeitar, para recontar as pendências. */
export function notifyApprovalsChanged(): void {
  if (typeof window !== 'undefined') window.dispatchEvent(new Event(APPROVALS_CHANGED_EVENT));
}

const MIN_INTERVAL_MS = 60_000;

/**
 * O interceptor do `api` não tenta renovar o token em rotas com "/approval/"
 * (encerra a sessão em caso de 401). Por isso só consultamos com um token de
 * acesso ainda válido; se estiver perto de expirar, esperamos a próxima vez.
 */
function hasFreshAccessToken(marginMs = 60_000): boolean {
  try {
    const token = localStorage.getItem('token');
    if (!token) return false;
    const payload = token.split('.')[1];
    if (!payload) return true;
    const json = JSON.parse(atob(payload.replace(/-/g, '+').replace(/_/g, '/')));
    if (typeof json.exp !== 'number') return true;
    return json.exp * 1000 - Date.now() > marginMs;
  } catch {
    return false;
  }
}

/**
 * Quantidade de usuários aguardando aprovação (ou null enquanto desconhecida).
 * @param enabled   só consulta quando a pessoa pode ler aprovacao_usuarios
 * @param refreshKey muda a cada navegação (recontagem limitada a 1 por minuto)
 */
export function usePendingApprovalsCount(enabled: boolean, refreshKey?: unknown): number | null {
  const [count, setCount] = useState<number | null>(null);
  const lastFetchRef = useRef(0);
  const inFlightRef = useRef(false);

  const load = useCallback(async (force = false) => {
    if (!enabled || inFlightRef.current) return;
    if (!force && Date.now() - lastFetchRef.current < MIN_INTERVAL_MS) return;
    if (!hasFreshAccessToken()) return;
    inFlightRef.current = true;
    try {
      const res = await approvalService.listPending();
      const list = res?.data?.data;
      if (Array.isArray(list)) setCount(list.length);
      lastFetchRef.current = Date.now();
    } catch {
      // Contador é auxiliar: falha silenciosa, o item continua no menu.
    } finally {
      inFlightRef.current = false;
    }
  }, [enabled]);

  useEffect(() => {
    if (!enabled) { setCount(null); return; }
    load();
  }, [enabled, refreshKey, load]);

  useEffect(() => {
    if (!enabled) return;
    const handler = () => { load(true); };
    window.addEventListener(APPROVALS_CHANGED_EVENT, handler);
    return () => window.removeEventListener(APPROVALS_CHANGED_EVENT, handler);
  }, [enabled, load]);

  return count;
}
