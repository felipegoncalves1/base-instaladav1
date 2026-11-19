import api from './api';

export interface ListParams {
  page?: number;
  pageSize?: number;
  search?: string;
  status?: string;
  sort?: string;
}

export interface ListModelosParams extends ListParams {
  fabricante_id?: number;
  tecnologia_id?: number;
  tipo_ativo_id?: number;
}

export interface SimpleItem {
  id: number;
  business_unit_id: number;
  nome: string;
  codigo_terceiros?: string | null;
  status: 'ATIVO' | 'INATIVO';
  created_at: string;
  updated_at: string;
}

export interface ModeloAtivo {
  id: number;
  business_unit_id: number;
  fabricante_id: number;
  fabricante_nome: string;
  fabricante_codigo_terceiros?: string | null;
  tecnologia_id?: number | null;
  tecnologia_nome?: string | null;
  tecnologia_codigo_terceiros?: string | null;
  tipo_ativo_id: number;
  tipo_ativo_nome: string;
  tipo_ativo_codigo_terceiros?: string | null;
  nome: string;
  part_number?: string | null;
  codigo_terceiros?: string | null;
  descricao: string | null;
  status: 'ATIVO' | 'INATIVO';
  created_at: string;
  updated_at: string;
}

export interface ListResult<T> {
  data: T[];
  total: number;
  page: number;
  pageSize: number;
}

function buildParams(params: ListParams): Record<string, string> {
  const q: Record<string, string> = {};
  if (params.page !== undefined) q.page = String(params.page);
  if (params.pageSize !== undefined) q.pageSize = String(params.pageSize);
  if (params.search) q.search = params.search;
  if (params.status) q.status = params.status;
  if (params.sort) q.sort = params.sort;
  return q;
}

// ─── Fabricantes ─────────────────────────────────────────────────────────────

export const fabricantesService = {
  list: (params: ListParams = {}) =>
    api.get<{ success: boolean; data: ListResult<SimpleItem> }>('/v1/cadastros/fabricantes', { params: buildParams(params) }),

  getById: (id: number) =>
    api.get<{ success: boolean; data: SimpleItem }>(`/v1/cadastros/fabricantes/${id}`),

  create: (payload: { nome: string; codigo_terceiros?: string }) =>
    api.post<{ success: boolean; data: { id: number } }>('/v1/cadastros/fabricantes', payload),

  update: (id: number, payload: { nome?: string; status?: string; codigo_terceiros?: string | null }) =>
    api.patch<{ success: boolean }>(`/v1/cadastros/fabricantes/${id}`, payload),

  delete: (id: number) =>
    api.delete<{ success: boolean }>(`/v1/cadastros/fabricantes/${id}`)
};

// ─── Tecnologias ─────────────────────────────────────────────────────────────

export const tecnologiasService = {
  list: (params: ListParams = {}) =>
    api.get<{ success: boolean; data: ListResult<SimpleItem> }>('/v1/cadastros/tecnologias', { params: buildParams(params) }),

  getById: (id: number) =>
    api.get<{ success: boolean; data: SimpleItem }>(`/v1/cadastros/tecnologias/${id}`),

  create: (payload: { nome: string; codigo_terceiros?: string }) =>
    api.post<{ success: boolean; data: { id: number } }>('/v1/cadastros/tecnologias', payload),

  update: (id: number, payload: { nome?: string; status?: string; codigo_terceiros?: string | null }) =>
    api.patch<{ success: boolean }>(`/v1/cadastros/tecnologias/${id}`, payload),

  delete: (id: number) =>
    api.delete<{ success: boolean }>(`/v1/cadastros/tecnologias/${id}`)
};

// ─── Tipos de Ativo ──────────────────────────────────────────────────────────

export const tiposAtivoService = {
  list: (params: ListParams = {}) =>
    api.get<{ success: boolean; data: ListResult<SimpleItem> }>('/v1/cadastros/tipos-ativo', { params: buildParams(params) }),

  getById: (id: number) =>
    api.get<{ success: boolean; data: SimpleItem }>(`/v1/cadastros/tipos-ativo/${id}`),

  create: (payload: { nome: string; codigo_terceiros?: string }) =>
    api.post<{ success: boolean; data: { id: number } }>('/v1/cadastros/tipos-ativo', payload),

  update: (id: number, payload: { nome?: string; status?: string; codigo_terceiros?: string | null }) =>
    api.patch<{ success: boolean }>(`/v1/cadastros/tipos-ativo/${id}`, payload),

  delete: (id: number) =>
    api.delete<{ success: boolean }>(`/v1/cadastros/tipos-ativo/${id}`)
};

// ─── Modelos de Ativo ─────────────────────────────────────────────────────────

export interface CreateModeloPayload {
  fabricante_id: number;
  tecnologia_id?: number | null;
  tipo_ativo_id: number;
  nome: string;
  part_number?: string;
  codigo_terceiros?: string;
  descricao?: string;
}

export interface UpdateModeloPayload {
  fabricante_id?: number;
  tecnologia_id?: number | null;
  tipo_ativo_id?: number;
  nome?: string;
  part_number?: string | null;
  codigo_terceiros?: string | null;
  descricao?: string;
  status?: string;
}

export const modelosAtivoService = {
  list: (params: ListModelosParams = {}) => {
    const q: Record<string, string> = buildParams(params);
    if (params.fabricante_id !== undefined) q.fabricante_id = String(params.fabricante_id);
    if (params.tecnologia_id !== undefined) q.tecnologia_id = String(params.tecnologia_id);
    if (params.tipo_ativo_id !== undefined) q.tipo_ativo_id = String(params.tipo_ativo_id);
    return api.get<{ success: boolean; data: ListResult<ModeloAtivo> }>('/v1/cadastros/modelos-ativo', { params: q });
  },

  getById: (id: number) =>
    api.get<{ success: boolean; data: ModeloAtivo }>(`/v1/cadastros/modelos-ativo/${id}`),

  create: (payload: CreateModeloPayload) =>
    api.post<{ success: boolean; data: { id: number } }>('/v1/cadastros/modelos-ativo', payload),

  update: (id: number, payload: UpdateModeloPayload) =>
    api.patch<{ success: boolean }>(`/v1/cadastros/modelos-ativo/${id}`, payload),

  delete: (id: number) =>
    api.delete<{ success: boolean }>(`/v1/cadastros/modelos-ativo/${id}`)
};
