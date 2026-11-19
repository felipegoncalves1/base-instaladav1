import api from './api';

// ─── Types ────────────────────────────────────────────────────────────────────

export interface UserFavorite {
  id: number;
  type: 'MENU' | 'ACTION' | 'FILTER';
  key: string;
  label: string;
  route: string;
  icon: string | null;
  module_name: string | null;
  sort_order: number;
}

export interface FavoriteTogglePayload {
  type?: 'MENU' | 'ACTION' | 'FILTER';
  key: string;
  label: string;
  route: string;
  moduleName: string | null;
  icon?: string | null;
  sortOrder?: number;
}

export interface ToggleResult {
  added: boolean;
  favorite: UserFavorite | null;
}

// ─── Service ──────────────────────────────────────────────────────────────────

export const favoritesService = {
  async list(): Promise<UserFavorite[]> {
    const res = await api.get('/v1/favorites');
    return res.data?.data ?? [];
  },

  async toggle(payload: FavoriteTogglePayload): Promise<ToggleResult> {
    const res = await api.post('/v1/favorites/toggle', payload);
    return res.data?.data ?? { added: false, favorite: null };
  },

  async remove(id: number): Promise<void> {
    await api.delete(`/v1/favorites/${id}`);
  },
};
