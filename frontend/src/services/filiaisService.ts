import api from './api';

export interface Filial {
  id: number;
  business_unit_id: number;
  codigo: string;
  nome: string;
  codigo_terceiros: string | null;
  cnpj: string | null;
  inscricao_estadual: string | null;
  cidade: string | null;
  estado: string | null;
  status: 'ATIVO' | 'INATIVO';
  created_at: string;
}

export interface FilialPayload {
  codigo: string;
  nome: string;
  codigo_terceiros?: string | null;
  cnpj?: string | null;
  inscricao_estadual?: string | null;
  cidade?: string | null;
  estado?: string | null;
  status?: string;
}

export interface ListFiliaisParams {
  page?: number;
  pageSize?: number;
  search?: string;
  status?: string;
  cidade?: string;
  estado?: string;
  sort?: string;
}

interface PaginatedResponse<T> {
  success: boolean;
  data: { data: T[]; total: number; page: number; pageSize: number };
}

interface SingleResponse<T> { success: boolean; data: T; }

export const filiaisService = {
  list: (params: ListFiliaisParams = {}) =>
    api.get<PaginatedResponse<Filial>>('/v1/filiais', { params }),

  getById: (id: number) =>
    api.get<SingleResponse<Filial>>(`/v1/filiais/${id}`),

  create: (payload: FilialPayload) =>
    api.post<SingleResponse<Filial>>('/v1/filiais', payload),

  update: (id: number, payload: Partial<FilialPayload>) =>
    api.patch<SingleResponse<Filial>>(`/v1/filiais/${id}`, payload),

  remove: (id: number) =>
    api.delete(`/v1/filiais/${id}`),
};
