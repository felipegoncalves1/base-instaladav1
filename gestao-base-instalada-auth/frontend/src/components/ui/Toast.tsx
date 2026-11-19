import React, { useEffect, useState } from 'react';
import { X, CheckCircle, AlertCircle, Info } from 'lucide-react';

export interface ToastType {
  id: string;
  type: 'success' | 'error' | 'info';
  message: string;
}

interface ToastProps {
  toast: ToastType;
  onClose: (id: string) => void;
}

const DURATION = 4000;

export const Toast: React.FC<ToastProps> = ({ toast, onClose }) => {
  const [visible, setVisible] = useState(false);

  useEffect(() => {
    const show = requestAnimationFrame(() => setVisible(true));
    const timer = setTimeout(() => {
      setVisible(false);
      setTimeout(() => onClose(toast.id), 200);
    }, DURATION);
    return () => {
      cancelAnimationFrame(show);
      clearTimeout(timer);
    };
  }, [toast, onClose]);

  const config = {
    success: {
      bar: '#168a42',
      icon: <CheckCircle className="text-success w-5 h-5 flex-shrink-0" />,
      border: 'border-l-4 border-success',
      bg: 'bg-white',
    },
    error: {
      bar: '#ef4343',
      icon: <AlertCircle className="text-danger w-5 h-5 flex-shrink-0" />,
      border: 'border-l-4 border-danger',
      bg: 'bg-white',
    },
    info: {
      bar: '#3b82f6',
      icon: <Info className="text-blue-500 w-5 h-5 flex-shrink-0" />,
      border: 'border-l-4 border-blue-500',
      bg: 'bg-white',
    },
  }[toast.type];

  return (
    <div
      className={`
        relative flex items-start justify-between px-4 pt-3.5 pb-4 mb-2 rounded-lg border border-border
        shadow-lg overflow-hidden transition-all duration-200
        ${config.bg} ${config.border}
        ${visible ? 'opacity-100 translate-y-0' : 'opacity-0 translate-y-1'}
      `}
      style={{ minWidth: 280, maxWidth: 380 }}
    >
      <div className="flex items-start gap-3 mr-3">
        <div className="mt-0.5">{config.icon}</div>
        <span className="text-sm font-medium text-foreground leading-snug">{toast.message}</span>
      </div>
      <button
        onClick={() => { setVisible(false); setTimeout(() => onClose(toast.id), 200); }}
        className="mt-0.5 flex-shrink-0 text-muted-foreground hover:text-foreground transition-colors rounded p-0.5 hover:bg-slate-100"
        aria-label="Fechar notificação"
      >
        <X className="w-3.5 h-3.5" />
      </button>

      {/* Auto-dismiss progress bar */}
      <span
        className="toast-progress"
        style={{
          background: config.bar,
          animationDuration: `${DURATION}ms`,
          opacity: 0.55,
        }}
      />
    </div>
  );
};
