import React, { useEffect, useRef, useState } from 'react';
import * as AlertDialog from '@radix-ui/react-alert-dialog';
import { Info, TriangleAlert } from 'lucide-react';
import { Button } from './ui/Button';
import { useBodyScrollLock } from '../hooks/useBodyScrollLock';
import { cn } from '../lib/utils';

// ─── Diálogo de confirmação (UX-009, UX-018, D-13) ───────────────────────────
// Radix AlertDialog: foco preso, foco inicial na saída segura, Esc cancela,
// foco devolvido ao gatilho. A API antiga continua válida.

type ConfirmVariant = 'destructive' | 'danger' | 'warning' | 'default';

/**
 * Consequência padronizada (D-13). Gera a frase final da descrição:
 * - reversible: inativar (pode ser reativado);
 * - final: encerrar/cancelar ciclo (definitivo);
 * - supportOnly: excluir (só o suporte recupera).
 */
export type ConfirmConsequence = 'reversible' | 'final' | 'supportOnly';

export const CONSEQUENCE_TEXT: Record<ConfirmConsequence, string> = {
  reversible: 'Você poderá reativar o registro depois, se precisar.',
  final: 'Esta ação é definitiva e não pode ser desfeita.',
  supportOnly: 'O registro deixará de aparecer no sistema e só o suporte conseguirá recuperá-lo.',
};

const ICONS: Record<ConfirmVariant, React.ReactNode> = {
  destructive: <TriangleAlert className="h-5 w-5 text-danger" aria-hidden="true" />,
  danger:      <TriangleAlert className="h-5 w-5 text-danger" aria-hidden="true" />,
  warning:     <TriangleAlert className="h-5 w-5 text-warning" aria-hidden="true" />,
  default:     <Info className="h-5 w-5 text-info" aria-hidden="true" />,
};

const ICON_BG: Record<ConfirmVariant, string> = {
  destructive: 'bg-danger-bg',
  danger:      'bg-danger-bg',
  warning:     'bg-warning-bg',
  default:     'bg-info-bg',
};

export interface ConfirmDialogProps {
  open: boolean;
  /** Título com verbo + objeto (ex.: "Cancelar ciclo"). */
  title?: string;
  /** Pergunta ou efeito principal (ex.: "O ciclo 123 será cancelado."). */
  message: React.ReactNode;
  /** Texto complementar sobre o efeito (opcional). */
  description?: React.ReactNode;
  /** Frase padrão de reversibilidade (D-13), adicionada ao fim da descrição. */
  consequence?: ConfirmConsequence;
  /** Rótulo da confirmação com verbo + objeto (ex.: "Cancelar ciclo"). */
  confirmLabel?: string;
  /** Rótulo da saída segura. Padrão: "Voltar" em destructive; "Cancelar" nas demais. */
  cancelLabel?: string;
  /** destructive = vermelho só aqui (D-09). danger é mantido por compatibilidade. */
  variant?: ConfirmVariant;
  /** Mostra "Aguarde..." e bloqueia a confirmação. */
  loading?: boolean;
  /** Pode devolver Promise: enquanto pendente, cliques extras são ignorados. */
  onConfirm: () => void | Promise<unknown>;
  onCancel: () => void;
  /** Conteúdo extra (ex.: campo de motivo) entre a descrição e os botões. */
  children?: React.ReactNode;
}

export const ConfirmDialog: React.FC<ConfirmDialogProps> = ({
  open,
  title,
  message,
  description,
  consequence,
  confirmLabel = 'Confirmar',
  cancelLabel,
  variant = 'danger',
  loading,
  onConfirm,
  onCancel,
  children,
}) => {
  const [pending, setPending] = useState(false);
  const pendingRef = useRef(false);
  const mountedRef = useRef(true);

  useBodyScrollLock(open);

  useEffect(() => {
    mountedRef.current = true;
    return () => { mountedRef.current = false; };
  }, []);

  useEffect(() => {
    if (!open) {
      pendingRef.current = false;
      setPending(false);
    }
  }, [open]);

  const busy = !!loading || pending;
  const isDestructive = variant === 'destructive' || variant === 'danger';
  const resolvedCancel = cancelLabel ?? (variant === 'destructive' ? 'Voltar' : 'Cancelar');

  const handleConfirm = () => {
    if (busy || pendingRef.current) return;
    const result = onConfirm();
    if (result && typeof (result as Promise<unknown>).then === 'function') {
      pendingRef.current = true;
      setPending(true);
      (result as Promise<unknown>)
        .catch(() => undefined)
        .finally(() => {
          pendingRef.current = false;
          if (mountedRef.current) setPending(false);
        });
    }
  };

  const consequenceText = consequence ? CONSEQUENCE_TEXT[consequence] : null;

  return (
    <AlertDialog.Root open={open} onOpenChange={(next) => { if (!next && !busy) onCancel(); }}>
      <AlertDialog.Portal>
        <AlertDialog.Overlay className="fixed inset-0 z-[1000] bg-slate-950/40 backdrop-blur-[2px] animate-fade-in" />
        <AlertDialog.Content
          aria-modal="true"
          onEscapeKeyDown={(e) => { if (busy) e.preventDefault(); }}
          className="fixed left-1/2 top-1/2 z-[1000] w-[calc(100vw-2rem)] max-w-md -translate-x-1/2 -translate-y-1/2 rounded-xl bg-white p-6 shadow-[0_24px_64px_rgba(15,23,42,0.18)] animate-modal-in focus:outline-none"
        >
          <div className="flex items-start gap-3">
            <div className={cn('flex h-9 w-9 shrink-0 items-center justify-center rounded-full', ICON_BG[variant])}>
              {ICONS[variant]}
            </div>
            <div className="min-w-0 flex-1">
              {title ? (
                <AlertDialog.Title className="text-base font-semibold text-slate-900">{title}</AlertDialog.Title>
              ) : (
                <AlertDialog.Title className="sr-only">Confirmação</AlertDialog.Title>
              )}
              <AlertDialog.Description asChild>
                <div className={cn('text-sm leading-relaxed text-slate-700', title && 'mt-1')}>
                  <p>{message}</p>
                  {(description || consequenceText) && (
                    <p className="mt-2 text-slate-600">
                      {description}
                      {description && consequenceText ? ' ' : null}
                      {consequenceText}
                    </p>
                  )}
                </div>
              </AlertDialog.Description>
            </div>
          </div>

          {children && <div className="mt-4">{children}</div>}

          <div className="mt-6 flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
            <AlertDialog.Cancel asChild>
              <Button variant="secondary" disabled={busy}>
                {resolvedCancel}
              </Button>
            </AlertDialog.Cancel>
            <Button
              variant={isDestructive ? 'danger' : 'primary'}
              className={variant === 'warning' ? 'bg-warning-solid hover:bg-warning-fg' : undefined}
              onClick={handleConfirm}
              disabled={busy}
              aria-busy={busy || undefined}
            >
              {busy ? 'Aguarde...' : confirmLabel}
            </Button>
          </div>
        </AlertDialog.Content>
      </AlertDialog.Portal>
    </AlertDialog.Root>
  );
};
