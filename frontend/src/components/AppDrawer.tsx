import React, { useCallback, useEffect } from 'react';
import { createPortal } from 'react-dom';
import { X } from 'lucide-react';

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
}

export const AppDrawer: React.FC<AppDrawerProps> = ({
  open,
  onClose,
  title,
  description,
  size = 'lg',
  children,
  footer,
  closeOnEsc = true,
}) => {
  const handleEsc = useCallback((e: KeyboardEvent) => {
    if (e.key === 'Escape' && closeOnEsc) onClose();
  }, [closeOnEsc, onClose]);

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

  const drawer = (
    <div
      className="fixed inset-0 z-[1000] overflow-hidden"
      role="dialog"
      aria-modal="true"
      aria-labelledby="app-drawer-title"
    >
      {/* Full-screen overlay */}
      <div
        className="absolute inset-0 bg-black/30 backdrop-blur-[2px]"
        style={{ minHeight: '100dvh' }}
        aria-hidden="true"
        onClick={onClose}
      />

      {/* Drawer panel — slides in from right, full height */}
      <div
        className={`absolute right-0 top-0 bottom-0 ${WIDTHS[size]} bg-white flex flex-col shadow-[-12px_0_48px_rgba(0,0,0,0.12)] border-l border-slate-200 animate-slide-in-right`}
        style={{ height: '100dvh' }}
        onClick={e => e.stopPropagation()}
      >
        {/* Header */}
        <div className="flex items-start justify-between px-6 py-5 border-b border-slate-100 flex-shrink-0 bg-white">
          <div className="min-w-0 mr-4">
            <h2 id="app-drawer-title" className="text-base font-semibold text-slate-800 leading-snug">{title}</h2>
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
          <div className="flex items-center justify-end gap-2.5 px-6 py-4 border-t border-slate-100 bg-slate-50/60 flex-shrink-0">
            {footer}
          </div>
        )}
      </div>
    </div>
  );

  return createPortal(drawer, document.body);
};
