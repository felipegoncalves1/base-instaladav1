import React, { useCallback, useEffect, useState } from 'react';
import { RefreshCw } from 'lucide-react';
import { Button } from '../components/ui/Button';

// ─── Aviso de nova versão ─────────────────────────────────────────────────────
// Confere /version.json (sem cache) a cada 5 min, ao voltar para a janela/aba e
// quando o navegador não consegue carregar um pedaço novo do código depois de um
// deploy (vite:preloadError). Se o build publicado for outro, mostra o aviso com
// "Atualizar" e "Depois" (adia 30 min). "Atualizar" recarrega a página; se houver
// alterações não salvas, o próprio navegador pergunta antes (beforeunload).

declare const __APP_BUILD__: string;
declare const __APP_VERSION__: string;

export const CHECK_INTERVAL_MS = 5 * 60 * 1000;
export const SNOOZE_MS = 30 * 60 * 1000;
const SNOOZE_KEY = 'bi.versao.adiada';

export function currentBuild(): string {
  return typeof __APP_BUILD__ === 'string' ? __APP_BUILD__ : 'dev';
}

export function currentVersion(): string {
  return typeof __APP_VERSION__ === 'string' ? __APP_VERSION__ : '0.0.0';
}

/** Build publicado no servidor, ou null se não der para saber (offline, dev, arquivo ausente). */
export async function fetchPublishedBuild(fetcher: typeof fetch = fetch): Promise<string | null> {
  try {
    const res = await fetcher(`/version.json?t=${Date.now()}`, { cache: 'no-store' });
    if (!res.ok) return null;
    const data = (await res.json()) as { build?: unknown };
    return typeof data.build === 'string' && data.build ? data.build : null;
  } catch {
    return null;
  }
}

function snoozedFor(build: string): boolean {
  try {
    const raw = sessionStorage.getItem(SNOOZE_KEY);
    if (!raw) return false;
    const { build: snoozedBuild, until } = JSON.parse(raw) as { build?: string; until?: number };
    return snoozedBuild === build && typeof until === 'number' && until > Date.now();
  } catch {
    return false;
  }
}

function snooze(build: string): void {
  try { sessionStorage.setItem(SNOOZE_KEY, JSON.stringify({ build, until: Date.now() + SNOOZE_MS })); } catch { /* ignore */ }
}

export interface NewVersionNoticeProps {
  /** Desligado em desenvolvimento (o build muda a cada salvamento). */
  enabled?: boolean;
  fetcher?: typeof fetch;
  onReload?: () => void;
}

export const NewVersionNotice: React.FC<NewVersionNoticeProps> = ({
  enabled = !import.meta.env.DEV,
  fetcher,
  onReload = () => window.location.reload(),
}) => {
  const [publishedBuild, setPublishedBuild] = useState<string | null>(null);
  const [visible, setVisible] = useState(false);

  const check = useCallback(async (forceShow = false) => {
    const build = await fetchPublishedBuild(fetcher);
    if (build && build !== currentBuild()) {
      setPublishedBuild(build);
      if (forceShow || !snoozedFor(build)) setVisible(true);
    } else if (forceShow) {
      // Falha ao carregar código novo sem conseguir ler a versão: avisa mesmo assim.
      setPublishedBuild('desconhecido');
      setVisible(true);
    }
  }, [fetcher]);

  useEffect(() => {
    if (!enabled) return undefined;
    void check();
    const timer = window.setInterval(() => { void check(); }, CHECK_INTERVAL_MS);
    const onFocus = () => { void check(); };
    const onVisibility = () => { if (document.visibilityState === 'visible') void check(); };
    const onPreloadError = () => { void check(true); };
    window.addEventListener('focus', onFocus);
    document.addEventListener('visibilitychange', onVisibility);
    window.addEventListener('vite:preloadError', onPreloadError);
    return () => {
      window.clearInterval(timer);
      window.removeEventListener('focus', onFocus);
      document.removeEventListener('visibilitychange', onVisibility);
      window.removeEventListener('vite:preloadError', onPreloadError);
    };
  }, [enabled, check]);

  if (!visible) return null;
  return (
    <div
      role="status"
      aria-live="polite"
      className="fixed bottom-4 left-4 z-toast flex w-[min(26rem,calc(100vw-2rem))] items-start gap-3 rounded-lg border border-slate-200 border-l-4 border-l-info bg-white px-4 py-3 shadow-lg"
    >
      <RefreshCw className="mt-0.5 h-5 w-5 flex-shrink-0 text-info" aria-hidden="true" />
      <div className="min-w-0 flex-1">
        <p className="text-sm font-semibold text-slate-800">Nova versão disponível</p>
        <p className="mt-0.5 text-sm text-slate-600">Atualize a página para usar a versão mais recente do sistema.</p>
        <div className="mt-2 flex flex-wrap gap-2">
          <Button size="sm" onClick={onReload}>Atualizar</Button>
          <Button
            size="sm"
            variant="ghost"
            onClick={() => { if (publishedBuild) snooze(publishedBuild); setVisible(false); }}
          >
            Depois
          </Button>
        </div>
      </div>
    </div>
  );
};
