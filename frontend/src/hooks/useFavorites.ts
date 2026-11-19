import { useState, useCallback, useEffect } from 'react';
import { favoritesService, type UserFavorite, type FavoriteTogglePayload } from '../services/favoritesService';
import { useAuth } from '../context/AuthContext';

// ─── Hook ─────────────────────────────────────────────────────────────────────

export interface UseFavoritesReturn {
  favorites: UserFavorite[];
  loading: boolean;
  toggling: string | null; // key currently toggling
  isFavorited: (key: string) => boolean;
  toggle: (payload: FavoriteTogglePayload) => Promise<boolean>; // returns true if added
  reload: () => void;
}

export function useFavorites(): UseFavoritesReturn {
  const { activeBU } = useAuth();
  const [favorites, setFavorites] = useState<UserFavorite[]>([]);
  const [loading, setLoading]   = useState(false);
  const [toggling, setToggling] = useState<string | null>(null);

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

  const toggle = useCallback(async (payload: FavoriteTogglePayload): Promise<boolean> => {
    setToggling(payload.key);
    try {
      const result = await favoritesService.toggle(payload);
      if (result.added && result.favorite) {
        setFavorites(prev => [...prev, result.favorite!]);
      } else {
        setFavorites(prev => prev.filter(f => !(f.key === payload.key && f.type === (payload.type ?? 'MENU'))));
      }
      return result.added;
    } catch {
      return false;
    } finally {
      setToggling(null);
    }
  }, []);

  return { favorites, loading, toggling, isFavorited, toggle, reload: load };
}
