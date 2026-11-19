import api from './api';

export interface Cliente {
  id: number;
  business_unit_id: number;
  razao_social: string;
  nome_fantasia?: string;
  cnpj: string;
  endereco: string;
  codigo_terceiros?: string;
  status: string;
  created_at: string;
  updated_at: string;
  projetoIds?: number[];
  contratoIds?: number[];
}

export interface CreateClientePayload {
  razao_social: string;
  nome_fantasia?: string;
  cnpj: string;
  endereco: string;
  codigo_terceiros?: string;
  status?: string;
  projetoIds?: number[];
  contratoIds?: number[];
}

export interface UpdateClientePayload {
  razao_social?: string;
  nome_fantasia?: string;
  cnpj?: string;
  endereco?: string;
  codigo_terceiros?: string;
  status?: string;
  projetoIds?: number[];
  contratoIds?: number[];
}

export interface ListClientesParams {
  page?: number;
  pageSize?: number;
  search?: string;
  status?: string;
  cnpj?: string;
  codigo_terceiros?: string;
  projeto_id?: number;
  contrato_id?: number;
  sort?: string;
}

function buildParams(params: ListClientesParams): Record<string, any> {
  const p: Record<string, any> = {};
  if (params.page !== undefined) p.page = params.page;
  if (params.pageSize !== undefined) p.pageSize = params.pageSize;
  if (params.search) p.search = params.search;
  if (params.status) p.status = params.status;
  if (params.cnpj) p.cnpj = params.cnpj;
  if (params.codigo_terceiros) p.codigo_terceiros = params.codigo_terceiros;
  if (params.projeto_id) p.projeto_id = params.projeto_id;
  if (params.contrato_id) p.contrato_id = params.contrato_id;
  if (params.sort) p.sort = params.sort;
  return p;
}

export const clientesService = {
  list: (params: ListClientesParams = {}) => api.get('/v1/clientes', { params: buildParams(params) }),
  getById: (id: number) => api.get(`/v1/clientes/${id}`),
  create: (payload: CreateClientePayload) => api.post('/v1/clientes', payload),
  update: (id: number, payload: UpdateClientePayload) => api.put(`/v1/clientes/${id}`, payload),
  delete: (id: number) => api.delete(`/v1/clientes/${id}`),

  listProjetos: (clienteId: number) => api.get(`/v1/clientes/${clienteId}/projetos`),
  addProjeto: (clienteId: number, projetoId: number) => api.post(`/v1/clientes/${clienteId}/projetos/${projetoId}`),
  removeProjeto: (clienteId: number, projetoId: number) => api.delete(`/v1/clientes/${clienteId}/projetos/${projetoId}`),

  listContratos: (clienteId: number, projetoId?: number) => {
    const params: Record<string, any> = {};
    if (projetoId) params.projeto_id = projetoId;
    return api.get(`/v1/clientes/${clienteId}/contratos`, { params });
  },
  addContrato: (clienteId: number, contratoId: number) => api.post(`/v1/clientes/${clienteId}/contratos/${contratoId}`),
  removeContrato: (clienteId: number, contratoId: number) => api.delete(`/v1/clientes/${clienteId}/contratos/${contratoId}`),
};
