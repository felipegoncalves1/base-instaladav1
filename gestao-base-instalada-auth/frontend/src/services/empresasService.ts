import api from './api';

// ─── Empresas (bloco B01 — EMP-01 a EMP-05), só do administrador global ──────

export type EmpresaStatus = 'ATIVA' | 'BLOQUEADA' | 'INATIVA' | 'ENCERRADA';
export type EmpresaAcao = 'BLOQUEAR' | 'INATIVAR' | 'REATIVAR' | 'ENCERRAR';

export interface EmpresaListItem {
  id: number;
  code: string;
  name: string;
  razao_social: string | null;
  cnpj: string | null;
  data_inicio_vigencia: string | null;
  data_fim_vigencia: string | null;
  status: EmpresaStatus;
}

export interface Empresa extends EmpresaListItem {
  descricao: string | null;
  administrador_user_id: number | null;
  administrador_nome: string | null;
  created_at: string;
  updated_at: string;
  version: number;
  /** O código pode mudar (sem registro vinculado, ou listada no relatório de código antes da conversão). */
  codigo_editavel: boolean;
  /** CNPJ ainda vazio (empresa convertida): informado uma única vez. */
  cnpj_editavel: boolean;
  /** Ações de situação possíveis na situação atual. */
  acoes_situacao: EmpresaAcao[];
}

export interface EmpresaPayload {
  code: string;
  name: string;
  razao_social: string;
  cnpj: string | null;
  descricao: string | null;
  data_inicio_vigencia: string;
  data_fim_vigencia: string | null;
  administrador_user_id: number | null;
  version?: number;
}

export interface ListEmpresasParams {
  page?: number;
  pageSize?: number;
  search?: string;
  cnpj?: string;
  /** Uma ou várias situações. */
  status?: EmpresaStatus[];
  sort?: string;
  order?: 'asc' | 'desc';
}

export interface CodigoRelatorioItem {
  id: number;
  code: string;
  name: string;
  motivos: string[];
  descricao_motivos: string[];
}

export interface CodigoRelatorio {
  conversao_executada: boolean;
  conversao_executada_em: string | null;
  itens: CodigoRelatorioItem[];
}

export interface PendenciaCadastro {
  id: number;
  code: string;
  name: string;
  status: EmpresaStatus;
  pendencias: string[];
}

interface Envelope<T> { success: boolean; message?: string; data: T }
interface Paginated<T> { data: T[]; total: number; page: number; pageSize: number }

/** Parâmetros da lista e da exportação (as situações vão separadas por vírgula: status=ATIVA,INATIVA). */
export function empresaQueryParams(params: ListEmpresasParams): Record<string, string | number | undefined> {
  return { ...params, status: params.status && params.status.length > 0 ? params.status.join(',') : undefined };
}

export const empresasService = {
  list: (params: ListEmpresasParams = {}) =>
    api.get<Envelope<Paginated<EmpresaListItem>>>('/v1/empresas', { params: empresaQueryParams(params) }),

  getById: (id: number) => api.get<Envelope<Empresa>>(`/v1/empresas/${id}`),

  create: (payload: EmpresaPayload) => api.post<Envelope<Empresa>>('/v1/empresas', payload),

  update: (id: number, payload: EmpresaPayload) => api.put<Envelope<Empresa>>(`/v1/empresas/${id}`, payload),

  alterarSituacao: (id: number, acao: EmpresaAcao, justificativa: string) =>
    api.post<Envelope<Empresa>>(`/v1/empresas/${id}/situacao`, { acao, justificativa }),

  relatorioCodigo: () => api.get<Envelope<CodigoRelatorio>>('/v1/empresas/relatorios/codigo'),

  relatorioPendencias: () => api.get<Envelope<PendenciaCadastro[]>>('/v1/empresas/relatorios/pendencias'),

  converter: () => api.post<Envelope<{ empresas_convertidas: number; executada_em: string }>>('/v1/empresas/conversao'),

  /** Usuários (para o Administrador da Empresa, só informativo): busca por nome, login ou e-mail. */
  buscarUsuarios: async (search: string) => {
    const res = await api.get('/users', { params: { query: search || undefined, page: 1, limit: 20 } });
    const rows: Array<{ id: number; name: string; login: string }> = res.data?.data?.data ?? [];
    return rows.map(u => ({ id: u.id, label: `${u.name} (${u.login})`, meta: {} }));
  },
};
