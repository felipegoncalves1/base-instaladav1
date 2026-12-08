import api from './api';

/** Recursos com histórico: mesma rota da API (/v1/<recurso>/:id/alteracoes). */
export type HistoryResource =
  | 'ativos' | 'clientes' | 'contratos' | 'projetos' | 'localidades' | 'filiais' | 'base-instalada' | 'cadastros/modelos-ativo'
  | 'empresas'
  // Catálogo de equipamentos (bloco B05 — CAT-01)
  | 'cadastros/fabricantes' | 'cadastros/tecnologias' | 'cadastros/tipos-ativo'
  // Vínculo de Cliente (bloco B07 — CLI-04/CLI-05)
  | 'vinculos-clientes';

export interface HistoryChange {
  field: string;
  oldValue: unknown;
  newValue: unknown;
}

export interface HistoryEntry {
  id: number;
  at: string;
  actor: { id: number; name: string } | null;
  action: string;
  type: 'create' | 'update' | 'delete';
  changes: HistoryChange[];
}

export const historyService = {
  get: (resource: HistoryResource, id: number) => api.get<{ data: HistoryEntry[] }>(`/v1/${resource}/${id}/alteracoes`),
};
