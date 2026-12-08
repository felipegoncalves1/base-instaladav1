import api from './api';

// Preferências de listas guardadas na conta: exibição das tabelas e filtros salvos.

export type TableDensity = 'comfortable' | 'compact';

export interface TablePreference {
  hiddenColumns: string[];
  density: TableDensity;
}

export interface SavedFilter {
  id: number;
  screenKey: string;
  name: string;
  /** Consulta no formato do endereço da tela, sem "?" (ex.: "status=PENDENTE&cliente=7"). */
  query: string;
  isDefault: boolean;
}

export const listPreferencesService = {
  getTablePreferences: () => api.get<{ data: Record<string, TablePreference> }>('/auth/me/table-preferences'),
  saveTablePreference: (tableKey: string, pref: TablePreference) =>
    api.put(`/auth/me/table-preferences/${encodeURIComponent(tableKey)}`, pref),

  listSavedFilters: (screen: string) => api.get<{ data: SavedFilter[] }>('/auth/me/saved-filters', { params: { screen } }),
  createSavedFilter: (input: { screen: string; name: string; query: string; isDefault?: boolean }) =>
    api.post<{ data: SavedFilter }>('/auth/me/saved-filters', input),
  updateSavedFilter: (id: number, change: { name?: string; query?: string; isDefault?: boolean }) =>
    api.put<{ data: SavedFilter }>(`/auth/me/saved-filters/${id}`, change),
  deleteSavedFilter: (id: number) => api.delete(`/auth/me/saved-filters/${id}`),
};
