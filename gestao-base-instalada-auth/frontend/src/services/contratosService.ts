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
  /** Bloco B11 (ABI-13): o Contrato pai do Aditivo (com o número) e o aviso do Aditivo antigo sem Contrato pai. */
  contrato_pai_id?: number | null;
  numero_contrato_pai?: string | null;
  aviso?: string | null;
  /** O tipo e o Contrato pai travados (há ciclo, Vínculo de Cliente ou Aditivo ligado) — vem no detalhe. */
  tipo_bloqueado?: boolean;
  version?: number;
}

/** Opção de Contrato pai (Contratos do tipo Contrato do Projeto, não Cancelados). */
export interface ContratoPaiOpcao {
  id: number;
  numero_contrato: string;
  status: string;
  descricao: string | null;
}

export interface CreateContratoPayload {
  projeto_id: number;
  numero_contrato: string;
  tipo: string;
  contrato_pai_id?: number | null;
  descricao?: string;
  data_inicio?: string;
  data_fim?: string;
  status?: string;
}

export interface UpdateContratoPayload {
  projeto_id?: number;
  numero_contrato?: string;
  tipo?: string;
  contrato_pai_id?: number | null;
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
  /** Bloco B11 (ABI-13): só os Aditivos sem Contrato pai. */
  sem_contrato_pai?: boolean;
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
  if (params.sem_contrato_pai) p.sem_contrato_pai = 1;
  return p;
}

export const contratosService = {
  list: (params: ListContratosParams = {}) => api.get('/v1/contratos', { params: buildParams(params) }),
  getById: (id: number) => api.get(`/v1/contratos/${id}`),
  getDossie: (id: number | string) => api.get(`/v1/contratos/${id}/dossie`),
  /** Bloco B11 (ABI-13): as opções de Contrato pai do Aditivo (Contratos do tipo Contrato do Projeto, não Cancelados). */
  opcoesContratoPai: (projetoId: number, excluirId?: number) =>
    api.get<{ success: boolean; data: ContratoPaiOpcao[] }>('/v1/contratos/opcoes-contrato-pai', {
      params: { projeto_id: projetoId, ...(excluirId ? { excluir_id: excluirId } : {}) },
    }),
  create: (payload: CreateContratoPayload) => api.post('/v1/contratos', payload),
  update: (id: number, payload: UpdateContratoPayload) => api.put(`/v1/contratos/${id}`, payload),
  delete: (id: number) => api.delete(`/v1/contratos/${id}`),
};
