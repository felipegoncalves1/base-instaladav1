import React, { useState } from 'react';
import { Star } from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { FAVORITE_ERROR_MESSAGE, useFavorites } from '../hooks/useFavorites';
import { Toast, type ToastType } from './ui/Toast';
import { cn } from '../lib/utils';

// ─── Props ────────────────────────────────────────────────────────────────────

export interface FavoritePageButtonProps {
  moduleName: string;
  favoriteKey: string;
  label: string;
  route: string;
  icon?: string;
  className?: string;
}

// ─── FavoritePageButton ───────────────────────────────────────────────────────

/**
 * Favoritar a tela atual. O resultado é anunciado pelo Toaster global; se a
 * gravação falhar, mostra erro e o botão não muda de estado (UX-026).
 */
export const FavoritePageButton: React.FC<FavoritePageButtonProps> = ({
  moduleName,
  favoriteKey,
  label,
  route,
  icon,
  className = '',
}) => {
  const { permissions } = useAuth();
  const { isFavorited, toggle, toggling } = useFavorites();
  const [feedback, setFeedback] = useState<ToastType | null>(null);

  // Only render if user has read permission for this module
  const canRead = permissions.some((p: any) => p.module_name === moduleName && p.can_read);
  if (!canRead) return null;

  const favorited = isFavorited(favoriteKey);
  const isToggling = toggling === favoriteKey;

  const handleToggle = async (e: React.MouseEvent) => {
    e.preventDefault();
    e.stopPropagation();
    if (isToggling) return;

    const result = await toggle({
      type: 'MENU',
      key: favoriteKey,
      label,
      route,
      moduleName,
      icon: icon ?? null,
    });

    const id = `favorito-${favoriteKey}-${Date.now()}`;
    if (result === null || result === undefined) {
      setFeedback({ id, type: 'error', message: FAVORITE_ERROR_MESSAGE });
    } else {
      setFeedback({ id, type: 'success', message: result ? 'Adicionado aos favoritos.' : 'Removido dos favoritos.' });
    }
  };

  return (
    <div className={cn('relative inline-flex items-center', className)}>
      <button
        type="button"
        onClick={handleToggle}
        disabled={isToggling}
        title={favorited ? 'Remover dos favoritos' : 'Adicionar aos favoritos'}
        aria-label={favorited ? `Remover ${label} dos favoritos` : `Adicionar ${label} aos favoritos`}
        aria-pressed={favorited}
        className={cn(
          'flex min-h-8 items-center gap-1.5 rounded-lg border px-2 py-1 text-xs font-medium transition-colors duration-150 disabled:opacity-50',
          favorited
            ? 'border-warning-border bg-warning-bg text-warning-fg hover:bg-amber-100'
            : 'border-transparent text-slate-600 hover:border-slate-200 hover:bg-slate-50 hover:text-slate-900',
        )}
      >
        {isToggling ? (
          <div className="h-3.5 w-3.5 animate-spin rounded-full border-2 border-current border-t-transparent" />
        ) : (
          <Star
            className={cn('h-3.5 w-3.5', favorited && 'text-amber-500')}
            fill={favorited ? 'currentColor' : 'none'}
            strokeWidth={2}
            aria-hidden="true"
          />
        )}
        <span className="hidden sm:inline">{favorited ? 'Favoritado' : 'Favoritar'}</span>
      </button>

      {feedback && (
        <div className="absolute left-0 top-full z-50 mt-1">
          <Toast toast={feedback} onClose={() => setFeedback(null)} />
        </div>
      )}
    </div>
  );
};
