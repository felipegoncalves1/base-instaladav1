import { useEffect, useId } from 'react';

export const APP_NAME = 'Gestão Base Instalada';

/** "Ativos" → "Ativos · Gestão Base Instalada" (UX-003). */
export function buildDocumentTitle(title?: string | null): string {
  const clean = (title ?? '').trim();
  return clean ? `${clean} · ${APP_NAME}` : APP_NAME;
}

// Pilha de títulos registrados: vence a maior prioridade e, no empate, o mais
// recente. Assim o PageHeader (prioridade 1) prevalece sobre o título padrão da
// rota definido pelo layout (prioridade 0), independentemente da ordem dos efeitos.
type Entry = { id: string; title: string; priority: number; order: number };
const entries = new Map<string, Entry>();
let counter = 0;

function apply() {
  if (typeof document === 'undefined') return;
  let best: Entry | null = null;
  for (const e of entries.values()) {
    if (!best || e.priority > best.priority || (e.priority === best.priority && e.order > best.order)) best = e;
  }
  document.title = buildDocumentTitle(best?.title);
}

/**
 * Define o título da aba do navegador enquanto o componente estiver montado.
 * @param priority 0 = padrão da rota (layout); 1 = título da página (PageHeader).
 */
export function useDocumentTitle(title: string | null | undefined, priority = 1): void {
  const id = useId();

  useEffect(() => {
    if (!title) {
      entries.delete(id);
      apply();
      return;
    }
    const existing = entries.get(id);
    entries.set(id, { id, title, priority, order: existing?.order ?? ++counter });
    apply();
  }, [id, title, priority]);

  useEffect(() => () => {
    entries.delete(id);
    apply();
  }, [id]);
}
