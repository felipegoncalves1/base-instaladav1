import React, { useEffect, useState } from 'react';
import * as AlertDialog from '@radix-ui/react-alert-dialog';
import { Clock } from 'lucide-react';
import { Button } from '../components/ui/Button';

interface SessionTimeoutDialogProps {
  open: boolean;
  /** Momento previsto do encerramento (ms). */
  expiresAt: number | null;
  onContinue: () => void;
  onLogout: () => void;
}

const formatRemaining = (ms: number) => {
  const total = Math.max(0, Math.ceil(ms / 1000));
  const min = Math.floor(total / 60);
  const sec = total % 60;
  return `${min}:${String(sec).padStart(2, '0')}`;
};

/**
 * Aviso antes da expiração por inatividade (UX-017, WCAG 2.2.1).
 * O título e a descrição são anunciados ao abrir; a contagem não é anunciada
 * a cada segundo. Foco inicial em "Continuar conectado".
 */
export const SessionTimeoutDialog: React.FC<SessionTimeoutDialogProps> = ({ open, expiresAt, onContinue, onLogout }) => {
  const [now, setNow] = useState(() => Date.now());

  useEffect(() => {
    if (!open) return;
    setNow(Date.now());
    const id = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(id);
  }, [open]);

  const remaining = expiresAt ? formatRemaining(expiresAt - now) : '';

  return (
    <AlertDialog.Root open={open} onOpenChange={(next) => { if (!next) onContinue(); }}>
      <AlertDialog.Portal>
        <AlertDialog.Overlay className="fixed inset-0 z-[1000] bg-slate-950/40 backdrop-blur-[2px]" />
        <AlertDialog.Content
          data-session-warning=""
          className="fixed left-1/2 top-1/2 z-[1000] w-[calc(100vw-2rem)] max-w-md -translate-x-1/2 -translate-y-1/2 rounded-xl bg-white p-6 shadow-2xl focus:outline-none"
        >
          <div className="flex items-start gap-3">
            <div className="flex h-9 w-9 shrink-0 items-center justify-center rounded-full bg-warning-bg" aria-hidden="true">
              <Clock className="h-5 w-5 text-warning" />
            </div>
            <div className="min-w-0">
              <AlertDialog.Title className="text-base font-semibold text-slate-900">Sua sessão vai expirar</AlertDialog.Title>
              <AlertDialog.Description className="mt-1 text-sm text-slate-700">
                Por inatividade, a sessão será encerrada em breve. Para continuar trabalhando, escolha "Continuar conectado".
              </AlertDialog.Description>
              <p className="mt-3 text-sm text-slate-700" aria-hidden="true">
                Encerramento em <span className="font-semibold tabular-nums text-slate-900">{remaining}</span>
              </p>
            </div>
          </div>
          <div className="mt-6 flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
            <Button variant="secondary" onClick={onLogout}>Sair</Button>
            <AlertDialog.Cancel asChild>
              <Button>Continuar conectado</Button>
            </AlertDialog.Cancel>
          </div>
        </AlertDialog.Content>
      </AlertDialog.Portal>
    </AlertDialog.Root>
  );
};
