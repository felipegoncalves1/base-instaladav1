import api from './api';

// ─── Filiais (bloco B02 — FIL-01) ─────────────────────────────────────────────
// "codigo" = Código da Filial no ERP e "nome" = Descrição (os nomes técnicos
// continuam). A situação muda só pela inativação e pela reativação, com
// justificativa; não há exclusão.

export type FilialStatus = 'ATIVO' | 'INATIVO';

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
  status: FilialStatus;
  created_at: string;
  updated_at?: string;
  version?: number;
}

export interface FilialPayload {
  codigo: string;
  nome: string;
  codigo_terceiros?: string | null;
  cnpj?: string | null;
  inscricao_estadual?: string | null;
  cidade?: string | null;
  estado?: string | null;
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

/** Ciclo não encerrado que impede a inativação (detalhe do erro 409 FILIAL_EM_USO). */
export interface FilialUsoCiclo {
  code: 'CICLO_NAO_ENCERRADO';
  ciclo_id: number;
  ciclo_codigo: string;
  status: string;
  uso: 'NF_ENVIO' | 'NF_DEVOLUCAO' | 'NF_ENVIO_E_DEVOLUCAO';
}

export interface FilialConversaoItem {
  id: number;
  business_unit_id: number;
  empresa_codigo: string | null;
  codigo: string;
  nome: string;
  status: string;
  excluida: boolean;
  tamanho_codigo: number;
  tamanho_descricao: number;
  motivos: string[];
  descricao_motivos: string[];
}

export interface FilialConversaoRelatorio {
  conversao_executada: boolean;
  conversao_executada_em: string | null;
  a_converter: number;
  permanecem_excluidas: number;
  itens: FilialConversaoItem[];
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

  update: (id: number, payload: Partial<FilialPayload> & { version?: number }) =>
    api.patch<SingleResponse<Filial>>(`/v1/filiais/${id}`, payload),

  /** Inativação (permissão excluir): justificativa obrigatória; recusada se a filial é usada por ciclo não encerrado. */
  inativar: (id: number, justificativa: string, version?: number) =>
    api.post<SingleResponse<Filial>>(`/v1/filiais/${id}/inativar`, { justificativa, version }),

  /** Reativação (permissão alterar): justificativa obrigatória. */
  reativar: (id: number, justificativa: string, version?: number) =>
    api.post<SingleResponse<Filial>>(`/v1/filiais/${id}/reativar`, { justificativa, version }),

  /** Relatório da conversão das filiais atuais (só do administrador global). */
  relatorioConversao: () =>
    api.get<SingleResponse<FilialConversaoRelatorio>>('/v1/filiais/conversao'),

  /** Executa a conversão (só sem pendência no relatório). */
  converter: () =>
    api.post<SingleResponse<{ filiais_convertidas: number; permaneceram_excluidas: number; executada_em: string }>>('/v1/filiais/conversao'),
};

/** Rótulo da filial nas NFs do ciclo (AJ-BI-03): "Código - Descrição", com "(inativa)" quando não está Ativa. */
export function filialLabel(codigo: string | null | undefined, nome: string | null | undefined, status?: string | null): string {
  const base = nome ? `${codigo ?? ''} - ${nome}` : (codigo ?? '');
  return status && status !== 'ATIVO' ? `${base} (inativa)` : base;
}
