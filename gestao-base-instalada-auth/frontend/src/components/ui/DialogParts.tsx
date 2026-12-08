import React, { createContext, useContext } from 'react';
import { Button, type ButtonProps } from './Button';

// ─── Peças compartilhadas por AppDrawer e AppModal ───────────────────────────

interface AppDialogContextValue {
  /** Fecha respeitando a proteção de alterações não salvas (isDirty). */
  requestClose: () => void;
}

export const AppDialogContext = createContext<AppDialogContextValue | null>(null);

/** Dentro de um AppDrawer/AppModal: `const { requestClose } = useAppDialog()`. */
export function useAppDialog(): AppDialogContextValue {
  const ctx = useContext(AppDialogContext);
  return ctx ?? { requestClose: () => {} };
}

/**
 * Botão "Cancelar" do rodapé: fecha o drawer/modal passando pela confirmação
 * "Descartar alterações?" quando houver alterações (prop `isDirty`).
 */
export const DialogCancelButton: React.FC<Omit<ButtonProps, 'onClick'> & { onClick?: () => void }> = ({
  children = 'Cancelar',
  variant = 'secondary',
  onClick,
  ...props
}) => {
  const { requestClose } = useAppDialog();
  return (
    <Button variant={variant} onClick={onClick ?? requestClose} {...props}>
      {children}
    </Button>
  );
};

const FIELD_SELECTOR = [
  'input:not([type="hidden"]):not([disabled]):not([readonly])',
  'select:not([disabled])',
  'textarea:not([disabled]):not([readonly])',
  '[data-field-control]:not([disabled])',
].join(',');

const FOCUSABLE_SELECTOR = [
  'button:not([disabled])',
  'a[href]',
  'input:not([type="hidden"]):not([disabled])',
  'select:not([disabled])',
  'textarea:not([disabled])',
  '[tabindex]:not([tabindex="-1"])',
].join(',');

/**
 * Foco inicial dos diálogos (UX-009): primeiro campo do corpo; sem campo, o
 * próprio diálogo (o leitor de tela anuncia o título).
 */
export function focusInitialElement(
  body: HTMLElement | null,
  fallback: HTMLElement | null,
  preferred?: HTMLElement | null,
): void {
  const target =
    preferred ??
    body?.querySelector<HTMLElement>(FIELD_SELECTOR) ??
    fallback;
  target?.focus({ preventScroll: false });
}

/**
 * Cliques nas notificações (Toaster fica fora do diálogo) não devem fechar o
 * drawer/modal aberto.
 */
export function isEventFromToaster(event: Event): boolean {
  const target = event.target as Element | null;
  return !!target?.closest?.('[data-sonner-toaster]');
}

/**
 * Esc dentro de um painel aberto (ex.: busca do SearchableSelect) fecha só o
 * painel, não o drawer/modal. Painéis aninhados marcam-se com `data-nested-popup`.
 */
export function isEscapeFromNestedPopup(event: KeyboardEvent): boolean {
  const target = event.target as Element | null;
  return !!target?.closest?.('[data-nested-popup]');
}

export { FOCUSABLE_SELECTOR };
