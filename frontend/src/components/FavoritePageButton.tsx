import React, { useState } from 'react';
import { Star } from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { useFavorites } from '../hooks/useFavorites';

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
  const [showToast, setShowToast] = useState<{ msg: string; ok: boolean } | null>(null);

  // Only render if user has read permission for this module
  const canRead = permissions.some((p: any) => p.module_name === moduleName && p.can_read);
  if (!canRead) return null;

  const favorited = isFavorited(favoriteKey);
  const isToggling = toggling === favoriteKey;

  const handleToggle = async (e: React.MouseEvent) => {
    e.preventDefault();
    e.stopPropagation();
    if (isToggling) return;

    const added = await toggle({
      type: 'MENU',
      key: favoriteKey,
      label,
      route,
      moduleName,
      icon: icon ?? null,
    });

    setShowToast({ msg: added ? 'Adicionado aos favoritos.' : 'Removido dos favoritos.', ok: true });
    setTimeout(() => setShowToast(null), 2000);
  };

  return (
    <div className={`relative inline-flex items-center ${className}`}>
      <button
        type="button"
        onClick={handleToggle}
        disabled={isToggling}
        title={favorited ? 'Remover dos favoritos' : 'Adicionar aos favoritos'}
        aria-label={favorited ? `Remover ${label} dos favoritos` : `Adicionar ${label} aos favoritos`}
        className={`flex items-center gap-1.5 text-xs font-medium px-2 py-1 rounded-lg transition-all duration-150 disabled:opacity-50 ${
          favorited
            ? 'text-amber-500 bg-amber-50 hover:bg-amber-100 border border-amber-200'
            : 'text-slate-400 hover:text-amber-500 hover:bg-amber-50 border border-transparent hover:border-amber-200'
        }`}
      >
        {isToggling ? (
          <div className="w-3.5 h-3.5 border-2 border-current border-t-transparent rounded-full animate-spin" />
        ) : (
          <Star
            className="w-3.5 h-3.5"
            fill={favorited ? 'currentColor' : 'none'}
            strokeWidth={2}
          />
        )}
        <span className="hidden sm:inline">{favorited ? 'Favoritado' : 'Favoritar'}</span>
      </button>

      {/* Mini toast */}
      {showToast && (
        <div
          className={`absolute top-full left-0 mt-1 px-2.5 py-1 text-[10px] font-semibold rounded shadow-md whitespace-nowrap z-50 ${
            showToast.ok ? 'bg-green-600 text-white' : 'bg-red-600 text-white'
          }`}
        >
          {showToast.msg}
        </div>
      )}
    </div>
  );
};
