import React, { useCallback, useEffect, useId, useRef, useState } from 'react';
import { ConfirmDialog } from '../components/ConfirmDialog';

// ─── Proteção de alterações não salvas (UX-014, UX-016) ──────────────────────

export interface DiscardTexts {
  title?: string;
  message?: string;
  confirmLabel?: string;
  cancelLabel?: string;
}

/** Textos padrão do diálogo de descarte (UX-014). */
export const DISCARD_TEXTS: Required<DiscardTexts> = {
  title: 'Descartar alterações?',
  message: 'As alterações feitas neste formulário serão perdidas.',
  confirmLabel: 'Descartar',
  cancelLabel: 'Continuar editando',
};

// Registro global de formulários com alterações pendentes — consultado, por
// exemplo, antes de trocar de BU no cabeçalho.
const dirtyOwners = new Set<string>();

/** True quando algum formulário montado declarou alterações não salvas. */
export function hasUnsavedChanges(): boolean {
  return dirtyOwners.size > 0;
}

export interface UnsavedChangesGuard {
  /** Executa `action` direto se não há alterações; senão pede confirmação antes. */
  confirmDiscard: (action: () => void) => void;
  /** Diálogo "Descartar alterações?" — renderize-o uma vez no componente. */
  dialog: React.ReactNode;
  /** Diálogo de descarte aberto. */
  isConfirming: boolean;
}

/**
 * Protege um formulário com alterações não salvas:
 * - avisa o navegador ao recarregar/fechar a aba (beforeunload);
 * - `confirmDiscard(fn)` pergunta "Descartar alterações?" antes de executar `fn`;
 * - registra o formulário como "sujo" para o shell (ex.: troca de BU).
 *
 * Ex.: const guard = useUnsavedChangesGuard(isDirty);
 *      <button onClick={() => guard.confirmDiscard(() => selectRole(id))}>…</button>
 *      {guard.dialog}
 */
export function useUnsavedChangesGuard(
  isDirty: boolean,
  options: { texts?: DiscardTexts; beforeUnload?: boolean } = {},
): UnsavedChangesGuard {
  const { texts, beforeUnload = true } = options;
  const ownerId = useId();
  const dirtyRef = useRef(isDirty);
  useEffect(() => { dirtyRef.current = isDirty; }, [isDirty]);
  const [pendingAction, setPendingAction] = useState<(() => void) | null>(null);

  useEffect(() => {
    if (isDirty) dirtyOwners.add(ownerId);
    else dirtyOwners.delete(ownerId);
    return () => { dirtyOwners.delete(ownerId); };
  }, [isDirty, ownerId]);

  useEffect(() => {
    if (!isDirty || !beforeUnload) return;
    const handler = (event: BeforeUnloadEvent) => {
      event.preventDefault();
      // Necessário para alguns navegadores exibirem o aviso nativo.
      event.returnValue = '';
    };
    window.addEventListener('beforeunload', handler);
    return () => window.removeEventListener('beforeunload', handler);
  }, [isDirty, beforeUnload]);

  const confirmDiscard = useCallback((action: () => void) => {
    if (!dirtyRef.current) {
      action();
      return;
    }
    setPendingAction(() => action);
  }, []);

  const t = { ...DISCARD_TEXTS, ...texts };

  const dialog = (
    <ConfirmDialog
      open={pendingAction !== null}
      variant="destructive"
      title={t.title}
      message={t.message}
      confirmLabel={t.confirmLabel}
      cancelLabel={t.cancelLabel}
      onCancel={() => setPendingAction(null)}
      onConfirm={() => {
        const action = pendingAction;
        setPendingAction(null);
        action?.();
      }}
    />
  );

  return { confirmDiscard, dialog, isConfirming: pendingAction !== null };
}
