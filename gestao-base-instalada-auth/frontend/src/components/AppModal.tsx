import React, { useCallback, useEffect } from 'react';
import { createPortal } from 'react-dom';
import { X } from 'lucide-react';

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
}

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
}) => {
  const handleEsc = useCallback((e: KeyboardEvent) => {
    if (e.key === 'Escape' && closeOnEsc) onClose();
  }, [closeOnEsc, onClose]);

  useEffect(() => {
    if (!open) return;
    document.addEventListener('keydown', handleEsc);
    // Lock scroll on both html and body for reliable cross-browser scroll prevention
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

  const modal = (
    <div
      className="fixed inset-0 z-[1000] overflow-y-auto"
      role="dialog"
      aria-modal="true"
      aria-labelledby="app-modal-title"
    >
      {/* Full-screen overlay */}
      <div
        className="fixed inset-0 bg-black/30 backdrop-blur-[2px]"
        style={{ minHeight: '100dvh' }}
        aria-hidden="true"
        onClick={closeOnOverlay ? onClose : undefined}
      />

      {/* Centering wrapper — keeps modal from touching the top */}
      <div className="flex min-h-full items-center justify-center p-4 py-10">
        <div
          className={`relative w-full ${SIZES[size]} bg-white rounded-xl shadow-[0_24px_80px_rgba(0,0,0,0.18)] flex flex-col max-h-[calc(100dvh-5rem)] animate-modal-in`}
          onClick={e => e.stopPropagation()}
        >
          {/* Header */}
          <div className="flex items-start justify-between px-6 py-4 border-b border-slate-100 flex-shrink-0">
            <div className="min-w-0 mr-4">
              <h2 id="app-modal-title" className="text-base font-semibold text-slate-800 leading-snug">{title}</h2>
              {description && <p className="text-xs text-slate-500 mt-0.5 leading-relaxed">{description}</p>}
            </div>
            <button
              type="button"
              aria-label="Fechar"
              onClick={onClose}
              className="p-1.5 text-slate-400 hover:text-slate-600 hover:bg-slate-100 rounded-lg transition flex-shrink-0"
            >
              <X className="w-4 h-4" />
            </button>
          </div>

          {/* Body — internal scroll */}
          <div className="flex-1 overflow-y-auto px-6 py-5 min-h-0">
            {children}
          </div>

          {/* Footer */}
          {footer && (
            <div className="flex items-center justify-end gap-2.5 px-6 py-4 border-t border-slate-100 bg-slate-50/60 rounded-b-xl flex-shrink-0">
              {footer}
            </div>
          )}
        </div>
      </div>
    </div>
  );

  return createPortal(modal, document.body);
};
