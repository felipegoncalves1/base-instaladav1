import { useEffect, useRef, useState, type DependencyList, type Dispatch, type EffectCallback, type SetStateAction } from 'react';
import { useLocation, useNavigationType } from 'react-router-dom';
import { isReturnNavigation } from '../navigation/backNavigation';

// ─── Retrato da lista (filtros, busca, página) ────────────────────────────────
// Substituto do useState para o estado de listas que não fica na URL. Cada
// mudança vai para o sessionStorage; ao VOLTAR para a tela ("Voltar" do
// cabeçalho ou voltar do navegador), a lista reabre como estava. Entrando pelo
// menu ou por um link, começa limpa. O retrato é por BU.
//
//   const [page, setPage] = useRestorableState('ativos', 'page', 1);

const PREFIX = 'bi.lista.';

function storageKey(listKey: string): string {
  let bu = '';
  try { bu = localStorage.getItem('active_bu_id') ?? ''; } catch { /* sem armazenamento */ }
  return `${PREFIX}${bu}.${listKey}`;
}

function readSnapshot(listKey: string): Record<string, unknown> | null {
  try {
    const raw = sessionStorage.getItem(storageKey(listKey));
    const parsed = raw ? JSON.parse(raw) : null;
    return parsed && typeof parsed === 'object' ? parsed : null;
  } catch {
    return null;
  }
}

function writeSnapshotField(listKey: string, field: string, value: unknown): void {
  try {
    const key = storageKey(listKey);
    const current = readSnapshot(listKey) ?? {};
    current[field] = value;
    sessionStorage.setItem(key, JSON.stringify(current));
  } catch { /* sem armazenamento: só não restaura */ }
}

export function useRestorableState<T>(listKey: string, field: string, initial: T): [T, Dispatch<SetStateAction<T>>] {
  const location = useLocation();
  const navigationType = useNavigationType();
  const [value, setValue] = useState<T>(() => {
    if (!isReturnNavigation(location, navigationType)) return initial;
    const snapshot = readSnapshot(listKey);
    return snapshot && field in snapshot ? (snapshot[field] as T) : initial;
  });
  useEffect(() => { writeSnapshotField(listKey, field, value); }, [listKey, field, value]);
  return [value, setValue];
}

/** useEffect que NÃO roda na montagem — só quando as dependências mudam (ex.: voltar à página 1 ao filtrar). */
export function useUpdateEffect(effect: EffectCallback, deps: DependencyList): void {
  // Compara com as dependências anteriores (e não com "já montou"): no StrictMode
  // o efeito roda 2× na montagem com as mesmas dependências e não deve disparar.
  const previous = useRef<DependencyList | null>(null);
  useEffect(() => {
    const before = previous.current;
    previous.current = deps;
    if (before === null || (before.length === deps.length && before.every((dep, i) => Object.is(dep, deps[i])))) {
      return undefined;
    }
    return effect();
  }, deps);
}
