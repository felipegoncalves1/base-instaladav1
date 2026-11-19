import api from './api';

export interface Contrato {
  id: number;
  business_unit_id: number;
  projeto_id: number;
  numero_contrato: string;
  tipo: string;
  descricao?: string;
  data_inicio?: string;
  data_fim?: string;
  status: string;
  created_at: string;
  updated_at: string;
  projeto_codigo?: string;
  projeto_nome?: string;
}

export interface CreateContratoPayload {
  projeto_id: number;
  numero_contrato: string;
  tipo: string;
  descricao?: string;
  data_inicio?: string;
  data_fim?: string;
  status?: string;
}

export interface UpdateContratoPayload {
  projeto_id?: number;
  numero_contrato?: string;
  tipo?: string;
  descricao?: string;
  data_inicio?: string;
  data_fim?: string;
  status?: string;
}

export interface ListContratosParams {
  page?: number;
  pageSize?: number;
  search?: string;
  status?: string;
  tipo?: string;
  projeto_id?: number;
  data_inicio?: string;
  data_fim?: string;
  sort?: string;
}

function buildParams(params: ListContratosParams): Record<string, any> {
  const p: Record<string, any> = {};
  if (params.page !== undefined) p.page = params.page;
  if (params.pageSize !== undefined) p.pageSize = params.pageSize;
  if (params.search) p.search = params.search;
  if (params.status) p.status = params.status;
  if (params.tipo) p.tipo = params.tipo;
  if (params.projeto_id) p.projeto_id = params.projeto_id;
  if (params.data_inicio) p.data_inicio = params.data_inicio;
  if (params.data_fim) p.data_fim = params.data_fim;
  if (params.sort) p.sort = params.sort;
  return p;
}

export const contratosService = {
  list: (params: ListContratosParams = {}) => api.get('/v1/contratos', { params: buildParams(params) }),
  getById: (id: number) => api.get(`/v1/contratos/${id}`),
  create: (payload: CreateContratoPayload) => api.post('/v1/contratos', payload),
  update: (id: number, payload: UpdateContratoPayload) => api.put(`/v1/contratos/${id}`, payload),
  delete: (id: number) => api.delete(`/v1/contratos/${id}`),
};
