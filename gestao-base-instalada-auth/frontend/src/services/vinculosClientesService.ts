import api from './api';
import { vinculoQueryParams } from '../utils/vinculosClientes';

// ─── Vínculo de Cliente (bloco B07 — CLI-04, CLI-05) ──────────────────────────
// A loja (Cliente) ligada a um Projeto e, opcionalmente, a um Contrato desse
// Projeto, com Vigência Inicial e Final ("AAAA-MM-DD"). Sem exclusão: o vínculo
// é encerrado (CLI-05).

export type VinculoStatus = 'ATIVO' | 'ENCERRADO';

export interface VinculoCliente {
  id: number;
  cliente_id: number;
  cliente_razao_social: string;
  cliente_nome_fantasia: string | null;
  cliente_codigo_terceiros: string | null;
  cliente_endereco: string;
  cliente_status: string;
  projeto_id: number;
  codigo_projeto: string;
  nome_projeto: string;
  contrato_id: number | null;
  numero_contrato: string | null;
  vigencia_inicial: string;
  vigencia_final: string | null;
  status: VinculoStatus | string;
  encerrado_antes_do_inicio: boolean;
  vigente_hoje: boolean;
}

export interface VinculoClienteDetalhe extends VinculoCliente {
  business_unit_id: number;
  projeto_status: string;
  justificativa: string | null;
  somente_leitura: boolean;
  created_at: string;
  updated_at: string;
  version?: number;
}

/** Cliente nas opções: só os Ativos no novo vínculo; todos no filtro (`todos`). */
export interface VinculoOpcaoCliente {
  id: number;
  label: string;
  razao_social: string;
  nome_fantasia: string | null;
  cnpj: string;
  codigo_terceiros: string | null;
  endereco: string;
  status: string;
}

export interface VinculoOpcaoProjeto {
  id: number;
  label: string;
  codigo_projeto: string;
  nome_projeto: string;
}

export interface VinculoOpcaoContrato {
  id: number;
  label: string;
  numero_contrato: string;
}

export interface ListVinculosParams {
  page?: number;
  pageSize?: number;
  cliente_id?: number;
  /** Busca única (palavras): campos do cliente, código/nome do Projeto e número do Contrato. */
  busca?: string;
  /** Só o texto do cliente (parâmetro antigo, o servidor ainda aceita). */
  cliente?: string;
  projeto_id?: number;
  contrato_id?: number;
  status?: string;
  periodo_inicio?: string;
  periodo_fim?: string;
  sort?: string;
  order?: 'asc' | 'desc';
}

export interface CreateVinculoPayload {
  cliente_id: number;
  projeto_id: number;
  contrato_id: number | null;
  vigencia_inicial: string;
  vigencia_final: string | null;
  justificativa?: string | null;
}

/** Edição: só o Contrato e as vigências do vínculo Ativo (CLI-04). */
export interface UpdateVinculoPayload {
  contrato_id: number | null;
  vigencia_inicial: string;
  vigencia_final: string | null;
  version?: number;
}

export interface EncerrarVinculoPayload {
  data_encerramento: string;
  justificativa: string;
  version?: number;
}

export const vinculosClientesService = {
  list: (params: ListVinculosParams = {}) => api.get('/v1/vinculos-clientes', { params: vinculoQueryParams(params) }),
  getById: (id: number) => api.get(`/v1/vinculos-clientes/${id}`),
  create: (payload: CreateVinculoPayload) => api.post('/v1/vinculos-clientes', payload),
  update: (id: number, payload: UpdateVinculoPayload) => api.put(`/v1/vinculos-clientes/${id}`, payload),
  encerrar: (id: number, payload: EncerrarVinculoPayload) => api.post(`/v1/vinculos-clientes/${id}/encerrar`, payload),
  opcoesClientes: (params: { search?: string; todos?: boolean; id?: number }) => {
    const p: Record<string, string | number> = {};
    if (params.search) p.search = params.search;
    if (params.todos) p.todos = 'true';
    if (params.id) p.id = params.id;
    return api.get('/v1/vinculos-clientes/opcoes/clientes', { params: p });
  },
  /** Projetos: Ativos entre os permitidos (novo vínculo); com `todos`, em qualquer situação (filtro da lista). */
  opcoesProjetos: (search?: string, todos?: boolean) =>
    api.get('/v1/vinculos-clientes/opcoes/projetos', { params: { ...(search ? { search } : {}), ...(todos ? { todos: 'true' } : {}) } }),
  /** Contratos do tipo Contrato do Projeto: os Ativos (novo vínculo); com `todos`, em qualquer situação (filtro da lista). */
  opcoesContratos: (projetoId: number, todos?: boolean) =>
    api.get('/v1/vinculos-clientes/opcoes/contratos', { params: { projeto_id: projetoId, ...(todos ? { todos: 'true' } : {}) } }),
};
