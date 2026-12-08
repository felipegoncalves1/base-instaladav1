import React, { useEffect, useRef, useState, useSyncExternalStore } from 'react';
import { Toaster as SonnerToaster, toast as sonnerToast } from 'sonner';
import { CircleAlert, CircleCheck, Info, TriangleAlert, X } from 'lucide-react';
import { cn } from '../../lib/utils';

// ─── Notificações (UX-023) ───────────────────────────────────────────────────
// Um único <AppToaster /> fica na raiz da aplicação (App.tsx), acima de drawers
// e modais. Use `notify.success(...)` / `notify.error(...)` em código novo.
// O componente <Toast toast onClose /> continua funcionando (API antiga): com o
// Toaster montado, ele só encaminha a mensagem para o Toaster global; sem o
// Toaster (testes isolados), renderiza a mensagem no próprio lugar.

export type ToastVariant = 'success' | 'error' | 'info' | 'warning';

export interface ToastType {
  id: string;
  type: ToastVariant;
  message: string;
}

export interface NotifyOptions {
  /** Id estável: reenviar com o mesmo id atualiza a notificação em vez de duplicar. */
  id?: string | number;
  /** Texto complementar abaixo da mensagem. */
  description?: React.ReactNode;
  /** Duração em ms. Padrão: sucesso/info 5 s, aviso 8 s, erro até fechar. */
  duration?: number;
  /** Ação opcional (ex.: "Desfazer", "Ver detalhes"). */
  action?: { label: string; onClick: () => void };
  /** Chamado quando a notificação some (fechada ou por tempo). */
  onDismiss?: () => void;
}

const DEFAULT_DURATION: Record<ToastVariant, number> = {
  success: 5000,
  info: 5000,
  warning: 8000,
  error: Infinity,
};

const TONE: Record<ToastVariant, { icon: React.ReactNode; accent: string }> = {
  success: { icon: <CircleCheck className="h-5 w-5 text-success" aria-hidden="true" />, accent: 'border-l-success' },
  error:   { icon: <CircleAlert className="h-5 w-5 text-danger" aria-hidden="true" />, accent: 'border-l-danger' },
  warning: { icon: <TriangleAlert className="h-5 w-5 text-warning" aria-hidden="true" />, accent: 'border-l-warning' },
  info:    { icon: <Info className="h-5 w-5 text-info" aria-hidden="true" />, accent: 'border-l-info' },
};

// ─── Registro do Toaster global ───────────────────────────────────────────────

let mountedToasters = 0;
const listeners = new Set<() => void>();
const emit = () => listeners.forEach(l => l());

function subscribeToaster(listener: () => void) {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

/** True quando há um <AppToaster /> montado. */
export function useToasterMounted(): boolean {
  return useSyncExternalStore(subscribeToaster, () => mountedToasters > 0, () => false);
}

// ─── Cartão de notificação ────────────────────────────────────────────────────

interface ToastCardProps {
  type: ToastVariant;
  message: React.ReactNode;
  description?: React.ReactNode;
  action?: NotifyOptions['action'];
  onClose: () => void;
  className?: string;
}

const ToastCard: React.FC<ToastCardProps> = ({ type, message, description, action, onClose, className }) => (
  <div
    role={type === 'error' ? 'alert' : 'status'}
    aria-live={type === 'error' ? 'assertive' : 'polite'}
    aria-atomic="true"
    className={cn(
      'pointer-events-auto flex w-full items-start gap-3 rounded-lg border border-slate-200 border-l-4 bg-white px-4 py-3 shadow-lg',
      TONE[type].accent,
      className,
    )}
  >
    <span className="mt-0.5 shrink-0">{TONE[type].icon}</span>
    <div className="min-w-0 flex-1">
      <p className="text-sm font-medium leading-snug text-slate-800">{message}</p>
      {description && <p className="mt-0.5 text-xs leading-snug text-slate-600">{description}</p>}
      {action && (
        <button
          type="button"
          onClick={() => { action.onClick(); onClose(); }}
          className="mt-1.5 text-sm font-semibold text-primary hover:underline"
        >
          {action.label}
        </button>
      )}
    </div>
    <button
      type="button"
      onClick={onClose}
      aria-label="Fechar notificação"
      className="-mr-1 -mt-0.5 inline-flex h-8 w-8 shrink-0 items-center justify-center rounded-md text-slate-500 transition-colors hover:bg-slate-100 hover:text-slate-800"
    >
      <X className="h-4 w-4" aria-hidden="true" />
    </button>
  </div>
);

// ─── API imperativa ───────────────────────────────────────────────────────────

/** Mesma mensagem repetida substitui a anterior em vez de empilhar (ex.: vários cliques que falham). */
function dedupeId(type: ToastVariant, message: React.ReactNode): string | undefined {
  return typeof message === 'string' ? `${type}:${message}` : undefined;
}

function show(type: ToastVariant, message: React.ReactNode, options: NotifyOptions = {}) {
  const { description, duration, action, onDismiss } = options;
  const id = options.id ?? dedupeId(type, message);
  return sonnerToast.custom(
    (toastId) => (
      <ToastCard
        type={type}
        message={message}
        description={description}
        action={action}
        onClose={() => sonnerToast.dismiss(toastId)}
      />
    ),
    {
      id,
      duration: duration ?? DEFAULT_DURATION[type],
      onDismiss: onDismiss ? () => onDismiss() : undefined,
      onAutoClose: onDismiss ? () => onDismiss() : undefined,
    },
  );
}

/**
 * Notificações globais. Ex.:
 *   notify.success('Ativo criado com sucesso.');
 *   notify.error(err?.response?.data?.error || 'Não foi possível salvar o ativo.');
 * Erros ficam até a pessoa fechar; sucesso some em 5 s.
 * Erros de validação de formulário NÃO vão para notificação: ficam junto ao campo.
 */
export const notify = {
  success: (message: React.ReactNode, options?: NotifyOptions) => show('success', message, options),
  error: (message: React.ReactNode, options?: NotifyOptions) => show('error', message, options),
  info: (message: React.ReactNode, options?: NotifyOptions) => show('info', message, options),
  warning: (message: React.ReactNode, options?: NotifyOptions) => show('warning', message, options),
  dismiss: (id?: string | number) => sonnerToast.dismiss(id),
};

// ─── Toaster global ───────────────────────────────────────────────────────────

/** Contêiner único de notificações. Montado uma vez em App.tsx. */
export const AppToaster: React.FC = () => {
  useEffect(() => {
    mountedToasters += 1;
    emit();
    return () => {
      mountedToasters = Math.max(0, mountedToasters - 1);
      emit();
    };
  }, []);

  return (
    <SonnerToaster
      position="top-right"
      visibleToasts={3}
      gap={8}
      offset={16}
      containerAriaLabel="Notificações"
      toastOptions={{ unstyled: true, className: 'w-full' }}
    />
  );
};

// ─── Compatibilidade: <Toast toast onClose /> ────────────────────────────────

interface ToastProps {
  toast: ToastType;
  onClose: (id: string) => void;
}

/** Fallback local (sem Toaster montado): mesmas regras de tempo e acessibilidade. */
const InlineToast: React.FC<ToastProps> = ({ toast, onClose }) => {
  const [visible, setVisible] = useState(true);
  const onCloseRef = useRef(onClose);
  useEffect(() => { onCloseRef.current = onClose; });

  useEffect(() => {
    const duration = DEFAULT_DURATION[toast.type];
    if (!Number.isFinite(duration)) return;
    const timer = setTimeout(() => {
      setVisible(false);
      onCloseRef.current(toast.id);
    }, duration);
    return () => clearTimeout(timer);
  }, [toast.id, toast.type]);

  if (!visible) return null;
  return (
    <div className="mb-2 w-[min(380px,calc(100vw-2rem))]">
      <ToastCard
        type={toast.type}
        message={toast.message}
        onClose={() => { setVisible(false); onClose(toast.id); }}
      />
    </div>
  );
};

/**
 * API antiga, mantida para as telas existentes. Prefira `notify` em código novo.
 * Com o <AppToaster /> montado, a mensagem aparece no contêiner global (acima
 * dos drawers) e `onClose` é chamado quando ela some.
 */
export const Toast: React.FC<ToastProps> = ({ toast, onClose }) => {
  const hasToaster = useToasterMounted();
  const onCloseRef = useRef(onClose);
  useEffect(() => { onCloseRef.current = onClose; });

  useEffect(() => {
    if (!hasToaster) return;
    show(toast.type, toast.message, { id: toast.id, onDismiss: () => onCloseRef.current(toast.id) });
  }, [hasToaster, toast.id, toast.type, toast.message]);

  if (hasToaster) return null;
  return <InlineToast toast={toast} onClose={onClose} />;
};
