// ─── "Voltar" que devolve a tela de origem como estava ────────────────────────
// Pilha curta das telas visitadas nesta aba (sessionStorage). O "Voltar" do
// cabeçalho leva à tela de origem com o endereço completo (filtros na URL) e
// marca a navegação como retorno, para as listas restaurarem o retrato delas
// (useRestorableState). O voltar do navegador (POP) também conta como retorno.

import type { Location, NavigationType } from 'react-router-dom';

const STACK_KEY = 'bi.navegacao';
const MAX_ENTRIES = 12;

export interface Visit {
  /** pathname (identifica a tela). */
  path: string;
  /** pathname + search (o estado da tela no endereço). */
  url: string;
}

/** Estado de navegação que marca um retorno ("Voltar"). */
export const RETURN_STATE = { voltar: true } as const;

function readStack(): Visit[] {
  try {
    const raw = sessionStorage.getItem(STACK_KEY);
    const parsed = raw ? JSON.parse(raw) : [];
    return Array.isArray(parsed) ? parsed.filter(v => typeof v?.path === 'string' && typeof v?.url === 'string') : [];
  } catch {
    return [];
  }
}

function writeStack(stack: Visit[]): void {
  try {
    sessionStorage.setItem(STACK_KEY, JSON.stringify(stack.slice(-MAX_ENTRIES)));
  } catch { /* armazenamento indisponível: o "Voltar" usa a rota-mãe */ }
}

/**
 * Registra a tela atual. Mesma tela (só filtros mudaram) atualiza a entrada;
 * num retorno, volta a pilha até a tela de destino (sem criar ciclo A→B→A→B).
 */
export function recordVisit(path: string, url: string, isReturn: boolean): void {
  const stack = readStack();
  const top = stack[stack.length - 1];
  if (top?.path === path) {
    top.url = url;
    writeStack(stack);
    return;
  }
  if (isReturn) {
    for (let i = stack.length - 2; i >= 0; i--) {
      if (stack[i].path === path) {
        stack.length = i + 1;
        stack[i].url = url;
        writeStack(stack);
        return;
      }
    }
  }
  stack.push({ path, url });
  writeStack(stack);
}

/** Tela anterior à atual (a origem), se houver. */
export function previousVisit(currentPath: string): Visit | null {
  const stack = readStack();
  const top = stack[stack.length - 1];
  if (!top) return null;
  // Durante o 1º render da tela nova, o topo ainda é a tela de onde se veio.
  if (top.path !== currentPath) return top;
  return stack[stack.length - 2] ?? null;
}

/**
 * Retorno = "Voltar" do cabeçalho (state.voltar) ou voltar/avançar do navegador.
 * A 1ª tela aberta (aba nova, link colado) também chega como POP, mas com a
 * chave "default" do roteador: essa não é retorno — começa limpa.
 */
export function isReturnNavigation(location: Pick<Location, 'state' | 'key'>, navigationType: NavigationType): boolean {
  const state = location.state as { voltar?: unknown } | null;
  if (state?.voltar === true) return true;
  return navigationType === 'POP' && location.key !== 'default';
}

/** Só para testes. */
export function clearNavigationHistory(): void {
  try { sessionStorage.removeItem(STACK_KEY); } catch { /* ignore */ }
}
