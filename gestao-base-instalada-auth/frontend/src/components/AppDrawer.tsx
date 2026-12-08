import React, { useCallback, useMemo, useRef } from 'react';
import * as Dialog from '@radix-ui/react-dialog';
import { X } from 'lucide-react';
import { useBodyScrollLock } from '../hooks/useBodyScrollLock';
import { useUnsavedChangesGuard, type DiscardTexts } from '../hooks/useUnsavedChangesGuard';
import { AppDialogContext, focusInitialElement, isEscapeFromNestedPopup, isEventFromToaster } from './ui/DialogParts';
import { cn } from '../lib/utils';

type DrawerSize = 'md' | 'lg' | 'xl';

const WIDTHS: Record<DrawerSize, string> = {
  md: 'w-full sm:max-w-[520px]',
  lg: 'w-full sm:max-w-[680px]',
  xl: 'w-full sm:max-w-[860px]',
};

export interface AppDrawerProps {
  open: boolean;
  onClose: () => void;
  title: string;
  description?: string;
  size?: DrawerSize;
  children: React.ReactNode;
  footer?: React.ReactNode;
  closeOnEsc?: boolean;
  /** Há alterações não salvas: fechar (Esc, fundo, X, DialogCancelButton) pede confirmação (UX-014). */
  isDirty?: boolean;
  /** Desliga a confirmação (false) ou personaliza os textos. Padrão: confirma quando isDirty. */
  confirmOnClose?: boolean | DiscardTexts;
  /** Fechar ao clicar no fundo (padrão: true; com alterações, pede confirmação). */
  closeOnOverlay?: boolean;
  /** Elemento que recebe o foco ao abrir (padrão: primeiro campo do corpo). */
  initialFocusRef?: React.RefObject<HTMLElement | null>;
  /** Ações extras no cabeçalho, à esquerda do botão Fechar. */
  headerActions?: React.ReactNode;
  bodyClassName?: string;
}

/**
 * Painel lateral para criar/editar entidades (Radix Dialog): foco preso,
 * foco inicial no primeiro campo, Esc, devolução do foco ao gatilho e
 * proteção de alterações não salvas.
 */
export const AppDrawer: React.FC<AppDrawerProps> = ({
  open,
  onClose,
  title,
  description,
  size = 'lg',
  children,
  footer,
  closeOnEsc = true,
  isDirty = false,
  confirmOnClose = true,
  closeOnOverlay = true,
  initialFocusRef,
  headerActions,
  bodyClassName,
}) => {
  const contentRef = useRef<HTMLDivElement>(null);
  const bodyRef = useRef<HTMLDivElement>(null);
  const guardEnabled = open && isDirty && confirmOnClose !== false;
  const guard = useUnsavedChangesGuard(guardEnabled, {
    texts: typeof confirmOnClose === 'object' ? confirmOnClose : undefined,
  });

  useBodyScrollLock(open);

  const { confirmDiscard } = guard;
  const requestClose = useCallback(() => {
    confirmDiscard(onClose);
  }, [confirmDiscard, onClose]);

  const ctx = useMemo(() => ({ requestClose }), [requestClose]);

  return (
    <Dialog.Root open={open} onOpenChange={(next) => { if (!next) requestClose(); }}>
      <Dialog.Portal>
        <Dialog.Overlay
          className="fixed inset-0 z-[1000] bg-slate-950/30 backdrop-blur-[2px] animate-fade-in"
          style={{ minHeight: '100dvh' }}
        />
        <Dialog.Content
          ref={contentRef}
          aria-modal="true"
          {...(description ? {} : { 'aria-describedby': undefined })}
          onOpenAutoFocus={(e) => {
            e.preventDefault();
            focusInitialElement(bodyRef.current, contentRef.current, initialFocusRef?.current);
          }}
          onEscapeKeyDown={(e) => { if (!closeOnEsc || isEscapeFromNestedPopup(e)) e.preventDefault(); }}
          onPointerDownOutside={(e) => { if (!closeOnOverlay || isEventFromToaster(e)) e.preventDefault(); }}
          onInteractOutside={(e) => { if (!closeOnOverlay || isEventFromToaster(e)) e.preventDefault(); }}
          className={cn(
            'fixed bottom-0 right-0 top-0 z-[1000] flex flex-col border-l border-slate-200 bg-white shadow-[-12px_0_48px_rgba(15,23,42,0.14)] animate-slide-in-right focus:outline-none',
            WIDTHS[size],
          )}
          style={{ height: '100dvh' }}
        >
          <AppDialogContext.Provider value={ctx}>
            {/* Header */}
            <div className="flex flex-shrink-0 items-start justify-between gap-3 border-b border-slate-200 bg-white px-6 py-4">
              <div className="min-w-0">
                <Dialog.Title className="text-lg font-semibold leading-snug text-slate-900">{title}</Dialog.Title>
                {description && (
                  <Dialog.Description className="mt-0.5 text-sm leading-relaxed text-slate-600">{description}</Dialog.Description>
                )}
              </div>
              <div className="flex flex-shrink-0 items-center gap-1">
                {headerActions}
                <button
                  type="button"
                  aria-label="Fechar painel"
                  onClick={requestClose}
                  className="inline-flex h-10 w-10 items-center justify-center rounded-lg text-slate-500 transition hover:bg-slate-100 hover:text-slate-800"
                >
                  <X className="h-5 w-5" aria-hidden="true" />
                </button>
              </div>
            </div>

            {/* Body — rolagem interna */}
            <div ref={bodyRef} className={cn('min-h-0 flex-1 overflow-y-auto px-6 py-5', bodyClassName)}>
              {children}
            </div>

            {/* Footer */}
            {footer && (
              <div className="flex flex-shrink-0 flex-wrap items-center justify-end gap-2.5 border-t border-slate-200 bg-slate-50 px-6 py-4">
                {footer}
              </div>
            )}
          </AppDialogContext.Provider>
        </Dialog.Content>
      </Dialog.Portal>
      {guard.dialog}
    </Dialog.Root>
  );
};
