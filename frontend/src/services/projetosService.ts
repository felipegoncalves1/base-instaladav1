import api from './api';

export interface Projeto {
  id: number;
  business_unit_id: number;
  codigo_projeto: string;
  nome_projeto: string;
  descricao: string | null;
  segmento: string | null;
  data_inicio: string | null;
  data_fim: string | null;
  status: string;
  created_at: string;
  updated_at: string;
  clienteIds?: number[];
}

export interface ProjetoCliente {
  id: number;
  cliente_id: number;
  nome_fantasia: string | null;
  razao_social: string;
  cnpj: string;
  created_at: string;
}

export interface ListProjetosParams {
  page?: number;
  pageSize?: number;
  search?: string;
  status?: string;
  segmento?: string;
  codigo_projeto?: string;
  data_inicio?: string;
  data_fim?: string;
  sort?: string;
}

export interface CreateProjetoPayload {
  codigo_projeto: string;
  nome_projeto: string;
  descricao?: string;
  segmento?: string;
  data_inicio?: string;
  data_fim?: string;
  status?: string;
  clienteIds?: number[];
}

export type UpdateProjetoPayload = Partial<CreateProjetoPayload>;

function buildParams(params: ListProjetosParams): Record<string, any> {
  const p: Record<string, any> = {};
  if (params.page) p.page = params.page;
  if (params.pageSize) p.pageSize = params.pageSize;
  if (params.search) p.search = params.search;
  if (params.status) p.status = params.status;
  if (params.segmento) p.segmento = params.segmento;
  if (params.codigo_projeto) p.codigo_projeto = params.codigo_projeto;
  if (params.data_inicio) p.data_inicio = params.data_inicio;
  if (params.data_fim) p.data_fim = params.data_fim;
  if (params.sort) p.sort = params.sort;
  return p;
}

export const projetosService = {
  list: (params: ListProjetosParams = {}) => api.get('/v1/projetos', { params: buildParams(params) }),
  getById: (id: number) => api.get(`/v1/projetos/${id}`),
  getClientes: (id: number) => api.get(`/v1/projetos/${id}/clientes`),
  create: (payload: CreateProjetoPayload) => api.post('/v1/projetos', payload),
  update: (id: number, payload: UpdateProjetoPayload) => api.put(`/v1/projetos/${id}`, payload),
  delete: (id: number) => api.delete(`/v1/projetos/${id}`),
};
