import React, { useCallback, useMemo, useRef } from 'react';
import * as Dialog from '@radix-ui/react-dialog';
import { X } from 'lucide-react';
import { useBodyScrollLock } from '../hooks/useBodyScrollLock';
import { useUnsavedChangesGuard, type DiscardTexts } from '../hooks/useUnsavedChangesGuard';
import { AppDialogContext, focusInitialElement, isEscapeFromNestedPopup, isEventFromToaster } from './ui/DialogParts';
import { cn } from '../lib/utils';

type ModalSize = 'sm' | 'md' | 'lg' | 'xl' | '2xl';

const SIZES: Record<ModalSize, string> = {
  sm:  'max-w-sm',
  md:  'max-w-md',
  lg:  'max-w-lg',
  xl:  'max-w-xl',
  '2xl': 'max-w-2xl',
};

export interface AppModalProps {
  open: boolean;
  onClose: () => void;
  title: string;
  description?: string;
  size?: ModalSize;
  children: React.ReactNode;
  footer?: React.ReactNode;
  closeOnOverlay?: boolean;
  closeOnEsc?: boolean;
  /** Há alterações não salvas: fechar (Esc, fundo, X, DialogCancelButton) pede confirmação (UX-014). */
  isDirty?: boolean;
  /** Desliga a confirmação (false) ou personaliza os textos. Padrão: confirma quando isDirty. */
  confirmOnClose?: boolean | DiscardTexts;
  /** Elemento que recebe o foco ao abrir (padrão: primeiro campo do corpo). */
  initialFocusRef?: React.RefObject<HTMLElement | null>;
  /** Esconde o botão X (ex.: escolha obrigatória). */
  hideCloseButton?: boolean;
  bodyClassName?: string;
}

/**
 * Modal centralizado para confirmações com conteúdo e ações curtas (Radix
 * Dialog): foco preso, foco inicial, Esc, devolução do foco e proteção de
 * alterações não salvas. Para criar/editar entidades, prefira AppDrawer.
 */
export const AppModal: React.FC<AppModalProps> = ({
  open,
  onClose,
  title,
  description,
  size = 'md',
  children,
  footer,
  closeOnOverlay = true,
  closeOnEsc = true,
  isDirty = false,
  confirmOnClose = true,
  initialFocusRef,
  hideCloseButton = false,
  bodyClassName,
}) => {
  const contentRef = useRef<HTMLDivElement>(null);
  const bodyRef = useRef<HTMLDivElement>(null);
  const guard = useUnsavedChangesGuard(open && isDirty && confirmOnClose !== false, {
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
        {/* O overlay é o contêiner rolável; clicar fora do painel fecha (se permitido). */}
        <Dialog.Overlay
          className="fixed inset-0 z-[1000] overflow-y-auto bg-slate-950/30 backdrop-blur-[2px]"
          style={{ minHeight: '100dvh' }}
        >
          <div className="flex min-h-full items-center justify-center p-4 py-10">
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
                'relative flex max-h-[calc(100dvh-5rem)] w-full flex-col rounded-xl bg-white shadow-[0_24px_80px_rgba(15,23,42,0.18)] animate-modal-in focus:outline-none',
                SIZES[size],
              )}
            >
              <AppDialogContext.Provider value={ctx}>
                {/* Header */}
                <div className="flex flex-shrink-0 items-start justify-between gap-3 border-b border-slate-200 px-6 py-4">
                  <div className="min-w-0">
                    <Dialog.Title className="text-lg font-semibold leading-snug text-slate-900">{title}</Dialog.Title>
                    {description && (
                      <Dialog.Description className="mt-0.5 text-sm leading-relaxed text-slate-600">{description}</Dialog.Description>
                    )}
                  </div>
                  {!hideCloseButton && (
                    <button
                      type="button"
                      aria-label="Fechar janela"
                      onClick={requestClose}
                      className="inline-flex h-10 w-10 flex-shrink-0 items-center justify-center rounded-lg text-slate-500 transition hover:bg-slate-100 hover:text-slate-800"
                    >
                      <X className="h-5 w-5" aria-hidden="true" />
                    </button>
                  )}
                </div>

                {/* Body — rolagem interna */}
                <div ref={bodyRef} className={cn('min-h-0 flex-1 overflow-y-auto px-6 py-5', bodyClassName)}>
                  {children}
                </div>

                {/* Footer */}
                {footer && (
                  <div className="flex flex-shrink-0 flex-wrap items-center justify-end gap-2.5 rounded-b-xl border-t border-slate-200 bg-slate-50 px-6 py-4">
                    {footer}
                  </div>
                )}
              </AppDialogContext.Provider>
            </Dialog.Content>
          </div>
        </Dialog.Overlay>
      </Dialog.Portal>
      {guard.dialog}
    </Dialog.Root>
  );
};
