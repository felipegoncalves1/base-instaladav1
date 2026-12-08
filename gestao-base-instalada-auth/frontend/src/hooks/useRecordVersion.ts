import { useMemo, useRef } from 'react';
import { notify } from '../components/ui/Toast';
import type { ApiError } from '../services/apiError';

// ─── Conflito de edição (concorrência otimista) ───────────────────────────────
// Guarda a versão do registro aberto e a manda ao salvar. Se outra pessoa salvou
// antes, a API responde 409 CONCURRENCY_CONFLICT: o aviso fica até fechar e
// oferece "Recarregar" (traz a versão atual para o formulário).

export interface RecordVersion {
  /** Guarda a versão do registro carregado (sem versão → não envia). */
  remember: (record: { version?: unknown } | null | undefined) => void;
  clear: () => void;
  /** Campo extra do pedido de gravação: { version } ou {}. */
  payload: () => { version?: number };
}

export function useRecordVersion(): RecordVersion {
  const ref = useRef<number | undefined>(undefined);
  return useMemo(() => ({
    remember: record => {
      const v = record?.version;
      ref.current = typeof v === 'number' && Number.isInteger(v) ? v : undefined;
    },
    clear: () => { ref.current = undefined; },
    payload: () => (ref.current !== undefined ? { version: ref.current } : {}),
  }), []);
}

export const RELOAD_LABEL = 'Recarregar';

/** Depois de applyApiErrors: se foi conflito de edição, avisa com "Recarregar". */
export function offerReloadOnConflict(apiError: ApiError, reload: () => void): boolean {
  if (apiError.kind !== 'concurrency') return false;
  notify.error(apiError.message, { id: 'conflito-edicao', action: { label: RELOAD_LABEL, onClick: reload } });
  return true;
}
