import api from './api';

export interface Ativo {
  id: number;
  business_unit_id: number;
  codigo_terceiros: string | null;
  descricao: string;
  numero_serie: string | null;
  numero_serie_logico: string | null;
  patrimonio: string | null;
  fabricante_id: number | null;
  tecnologia_id: number | null;
  modelo_id: number | null;
  tipo_ativo_id: number | null;
  status: string;
  created_at: string;
  updated_at: string;
  fabricante_nome?: string;
  fabricante_codigo_terceiros?: string | null;
  tecnologia_nome?: string | null;
  tecnologia_codigo_terceiros?: string | null;
  modelo_nome?: string;
  modelo_part_number?: string | null;
  modelo_codigo_terceiros?: string | null;
  tipo_ativo_nome?: string;
  tipo_ativo_codigo_terceiros?: string | null;
  localidade_atual_nome?: string | null;
}

export interface ListAtivosParams {
  page?: number;
  pageSize?: number;
  search?: string;
  status?: string;
  sort?: string;
  fabricante_id?: number;
  tecnologia_id?: number;
  modelo_id?: number;
  tipo_ativo_id?: number;
  numero_serie?: string;
  patrimonio?: string;
  codigo_terceiros?: string;
}

export interface CreateAtivoPayload {
  descricao: string;
  modelo_id: number;
  codigo_terceiros?: string;
  numero_serie?: string;
  numero_serie_logico?: string;
  patrimonio?: string;
  status?: string;
}

export interface UpdateAtivoPayload {
  descricao?: string;
  modelo_id?: number;
  codigo_terceiros?: string;
  numero_serie?: string;
  numero_serie_logico?: string;
  patrimonio?: string;
  status?: string;
}

function buildParams(params: ListAtivosParams): Record<string, any> {
  const result: Record<string, any> = {};
  if (params.page !== undefined) result.page = params.page;
  if (params.pageSize !== undefined) result.pageSize = params.pageSize;
  if (params.search) result.search = params.search;
  if (params.status) result.status = params.status;
  if (params.sort) result.sort = params.sort;
  if (params.fabricante_id) result.fabricante_id = params.fabricante_id;
  if (params.tecnologia_id) result.tecnologia_id = params.tecnologia_id;
  if (params.modelo_id) result.modelo_id = params.modelo_id;
  if (params.tipo_ativo_id) result.tipo_ativo_id = params.tipo_ativo_id;
  if (params.numero_serie) result.numero_serie = params.numero_serie;
  if (params.patrimonio) result.patrimonio = params.patrimonio;
  if (params.codigo_terceiros) result.codigo_terceiros = params.codigo_terceiros;
  return result;
}

export const ativosService = {
  list: (params: ListAtivosParams = {}) =>
    api.get('/v1/ativos', { params: buildParams(params) }),
  getById: (id: number) =>
    api.get(`/v1/ativos/${id}`),
  create: (payload: CreateAtivoPayload) =>
    api.post('/v1/ativos', payload),
  update: (id: number, payload: UpdateAtivoPayload) =>
    api.put(`/v1/ativos/${id}`, payload),
  delete: (id: number) =>
    api.delete(`/v1/ativos/${id}`),
};
