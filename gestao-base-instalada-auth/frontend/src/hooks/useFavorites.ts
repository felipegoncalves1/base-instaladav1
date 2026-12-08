import { useState, useCallback, useEffect } from 'react';
import { favoritesService, type UserFavorite, type FavoriteTogglePayload } from '../services/favoritesService';
import { useAuth } from '../context/AuthContext';

// ─── Hook ─────────────────────────────────────────────────────────────────────

export interface UseFavoritesReturn {
  favorites: UserFavorite[];
  loading: boolean;
  toggling: string | null; // key currently toggling
  isFavorited: (key: string) => boolean;
  /**
   * Alterna o favorito. Retorna true (adicionado), false (removido) ou
   * null quando a gravação falhou — nesse caso a lista não muda (UX-026).
   */
  toggle: (payload: FavoriteTogglePayload) => Promise<boolean | null>;
  /** Mensagem da última falha de gravação (ou null). */
  error: string | null;
  reload: () => void;
}

export const FAVORITE_ERROR_MESSAGE = 'Não foi possível atualizar os favoritos. Tente novamente.';

export function useFavorites(): UseFavoritesReturn {
  const { activeBU } = useAuth();
  const [favorites, setFavorites] = useState<UserFavorite[]>([]);
  const [loading, setLoading]   = useState(false);
  const [toggling, setToggling] = useState<string | null>(null);
  const [error, setError]       = useState<string | null>(null);

  const load = useCallback(async () => {
    if (!activeBU) return;
    setLoading(true);
    try {
      const list = await favoritesService.list();
      setFavorites(list);
    } catch {
      // Silently fail — favorites are non-critical
    } finally {
      setLoading(false);
    }
  }, [activeBU]);

  useEffect(() => { load(); }, [load]);

  const isFavorited = useCallback(
    (key: string) => favorites.some(f => f.key === key && f.type === 'MENU'),
    [favorites]
  );

  const toggle = useCallback(async (payload: FavoriteTogglePayload): Promise<boolean | null> => {
    setToggling(payload.key);
    setError(null);
    try {
      const result = await favoritesService.toggle(payload);
      if (result.added && result.favorite) {
        setFavorites(prev => [...prev, result.favorite!]);
      } else {
        setFavorites(prev => prev.filter(f => !(f.key === payload.key && f.type === (payload.type ?? 'MENU'))));
      }
      return result.added;
    } catch {
      setError(FAVORITE_ERROR_MESSAGE);
      return null;
    } finally {
      setToggling(null);
    }
  }, []);

  return { favorites, loading, toggling, isFavorited, toggle, error, reload: load };
}
