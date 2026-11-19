import React, { useCallback, useEffect } from 'react';
import { createPortal } from 'react-dom';
import { AlertTriangle, Info } from 'lucide-react';

type ConfirmVariant = 'danger' | 'warning' | 'default';

const ICONS: Record<ConfirmVariant, React.ReactNode> = {
  danger:  <AlertTriangle className="w-5 h-5 text-red-500" />,
  warning: <AlertTriangle className="w-5 h-5 text-amber-500" />,
  default: <Info className="w-5 h-5 text-blue-500" />,
};

const CONFIRM_CLASSES: Record<ConfirmVariant, string> = {
  danger:  'bg-red-500 hover:bg-red-600 text-white',
  warning: 'bg-amber-500 hover:bg-amber-600 text-white',
  default: 'bg-primary hover:bg-primary/90 text-white',
};

export interface ConfirmDialogProps {
  open: boolean;
  title?: string;
  message: string;
  confirmLabel?: string;
  cancelLabel?: string;
  variant?: ConfirmVariant;
  loading?: boolean;
  onConfirm: () => void;
  onCancel: () => void;
}

export const ConfirmDialog: React.FC<ConfirmDialogProps> = ({
  open,
  title,
  message,
  confirmLabel = 'Confirmar',
  cancelLabel = 'Cancelar',
  variant = 'danger',
  loading,
  onConfirm,
  onCancel,
}) => {
  const handleEsc = useCallback((e: KeyboardEvent) => {
    if (e.key === 'Escape') onCancel();
  }, [onCancel]);

  useEffect(() => {
    if (!open) return;
    document.addEventListener('keydown', handleEsc);
    const prev = document.body.style.overflow;
    document.documentElement.style.overflow = 'hidden';
    document.body.style.overflow = 'hidden';
    return () => {
      document.removeEventListener('keydown', handleEsc);
      document.documentElement.style.overflow = '';
      document.body.style.overflow = prev;
    };
  }, [open, handleEsc]);

  if (!open) return null;

  const dialog = (
    <div
      className="fixed inset-0 z-[1000] flex items-center justify-center p-4"
      role="alertdialog"
      aria-modal="true"
      aria-labelledby={title ? 'confirm-title' : undefined}
      aria-describedby="confirm-message"
    >
      {/* Full-screen overlay */}
      <div
        className="absolute inset-0 bg-black/30 backdrop-blur-[2px]"
        style={{ minHeight: '100dvh' }}
        aria-hidden="true"
        onClick={onCancel}
      />

      {/* Dialog box */}
      <div
        className="relative w-full max-w-sm bg-white rounded-xl shadow-[0_24px_64px_rgba(0,0,0,0.16)] p-6 animate-modal-in"
        onClick={e => e.stopPropagation()}
      >
        <div className="flex items-start gap-3 mb-4">
          <div className="flex-shrink-0 mt-0.5">{ICONS[variant]}</div>
          <div className="min-w-0">
            {title && (
              <h3 id="confirm-title" className="text-sm font-semibold text-slate-800 mb-1">{title}</h3>
            )}
            <p id="confirm-message" className="text-sm text-slate-600 leading-relaxed">{message}</p>
          </div>
        </div>

        <div className="flex gap-2 justify-end mt-5">
          <button
            type="button"
            onClick={onCancel}
            disabled={loading}
            className="px-4 py-2 text-sm font-medium text-slate-600 border border-slate-200 rounded-lg hover:bg-slate-50 transition disabled:opacity-50"
          >
            {cancelLabel}
          </button>
          <button
            type="button"
            onClick={onConfirm}
            disabled={loading}
            className={`px-4 py-2 text-sm font-semibold rounded-lg transition disabled:opacity-50 shadow-sm ${CONFIRM_CLASSES[variant]}`}
          >
            {loading ? 'Aguarde...' : confirmLabel}
          </button>
        </div>
      </div>
    </div>
  );

  return createPortal(dialog, document.body);
};
