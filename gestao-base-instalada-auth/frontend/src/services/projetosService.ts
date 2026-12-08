import api from './api';

// ─── Projetos (bloco B03 — PRJ-01 a PRJ-05) ───────────────────────────────────

export type ProjetoStatus = 'ATIVO' | 'INATIVO' | 'BLOQUEADO' | 'ENCERRADO' | 'CANCELADO';
export type ProjetoOrigem = 'INTERNO' | 'INTEGRACAO';
export type ProjetoAcao = 'INATIVAR' | 'BLOQUEAR' | 'REATIVAR' | 'ENCERRAR' | 'CANCELAR';

export const PROJETO_STATUS: ProjetoStatus[] = ['ATIVO', 'INATIVO', 'BLOQUEADO', 'ENCERRADO', 'CANCELADO'];
export const PROJETO_SEGMENTOS = ['Corporativo', 'Governo'] as const;
export const ORIGEM_LABEL: Record<string, string> = { INTERNO: 'Interno', INTEGRACAO: 'Integração' };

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
  origem?: string;
  created_at: string;
  updated_at: string;
}

export interface ProjetoContrato {
  id: number;
  numero_contrato: string;
  tipo: string;
  status: string;
  data_inicio: string | null;
  data_fim: string | null;
}

/** Loja do Projeto pelo Vínculo de Cliente (bloco B08 — AJ-PRJ-01): o vínculo (id), a loja, o Contrato, a vigência e a situação. */
export interface ProjetoLoja {
  id: number;
  cliente_id: number;
  codigo_terceiros: string | null;
  nome_fantasia: string | null;
  razao_social: string;
  cnpj: string;
  contrato_id: number | null;
  numero_contrato: string | null;
  vigencia_inicial: string;
  vigencia_final: string | null;
  status: string;
  encerrado_antes_do_inicio: boolean;
  created_at: string;
}

export interface ProjetoRelacionamentos {
  contratos: number;
  vinculos_clientes: number;
  ciclos: number;
  itens_importacao: number;
}

/** Detalhe (PRJ-05): dados, ações de situação possíveis, travas do código e da exclusão, Contratos e lojas. */
export interface ProjetoDetalhe extends Projeto {
  origem: string;
  version: number;
  acoes_situacao: ProjetoAcao[];
  somente_leitura: boolean;
  codigo_editavel: boolean;
  motivo_codigo_bloqueado: string | null;
  pode_excluir: boolean;
  motivo_exclusao_bloqueada: string | null;
  relacionamentos: ProjetoRelacionamentos;
  contratos: ProjetoContrato[];
  /** AJ-PRJ-01: as lojas vêm só com `vinculos_clientes` consultar (`lojas_visiveis`). */
  lojas: ProjetoLoja[];
  lojas_visiveis?: boolean;
}

export interface ListProjetosParams {
  page?: number;
  pageSize?: number;
  search?: string;
  /** Uma ou várias situações. */
  status?: string | string[];
  segmento?: string;
  codigo_projeto?: string;
  /** Período de vigência: traz os projetos cuja vigência cruza o período. */
  periodo_inicio?: string;
  periodo_fim?: string;
  sort?: string;
  order?: 'asc' | 'desc';
}

export interface CreateProjetoPayload {
  codigo_projeto: string;
  nome_projeto: string;
  descricao?: string | null;
  segmento?: string | null;
  data_inicio?: string;
  data_fim?: string | null;
}

export type UpdateProjetoPayload = Partial<CreateProjetoPayload> & { version?: number };

/** Ciclo não encerrado / Contrato Ativo da recusa do encerramento e do cancelamento. */
export interface ProjetoPendenciaDetalhe {
  code: string;
  message?: string;
  quantidade?: number;
  ciclo_id?: number;
  ciclo_codigo?: string;
  ativo?: string | null;
  status?: string;
  contrato_id?: number;
  numero_contrato?: string;
}

export interface ProjetoConversaoItem {
  id: number;
  business_unit_id: number;
  empresa_codigo: string | null;
  codigo_projeto: string;
  nome_projeto: string;
  segmento: string | null;
  status: string;
  excluido: boolean;
  motivos: string[];
  descricao_motivos: string[];
}

export interface ProjetoSegmentoRelatorio {
  conversao_executada: boolean;
  conversao_executada_em: string | null;
  a_converter: number;
  pendencias: ProjetoConversaoItem[];
}

export interface ProjetoSituacoesRelatorio {
  conversao_executada: boolean;
  conversao_executada_em: string | null;
  casos: ProjetoConversaoItem[];
  pendencias: ProjetoConversaoItem[];
}

export interface ProjetoConversaoResultado {
  projetos_convertidos: number;
  permaneceram_excluidos: number;
  executada_em: string;
}

/** Parâmetros da lista e da exportação (situações separadas por vírgula). */
export function projetoQueryParams(params: ListProjetosParams): Record<string, string | number> {
  const p: Record<string, string | number> = {};
  if (params.page) p.page = params.page;
  if (params.pageSize) p.pageSize = params.pageSize;
  if (params.search) p.search = params.search;
  const status = Array.isArray(params.status) ? params.status.join(',') : params.status;
  if (status) p.status = status;
  if (params.segmento) p.segmento = params.segmento;
  if (params.codigo_projeto) p.codigo_projeto = params.codigo_projeto;
  if (params.periodo_inicio) p.periodo_inicio = params.periodo_inicio;
  if (params.periodo_fim) p.periodo_fim = params.periodo_fim;
  if (params.sort) p.sort = params.sort;
  if (params.order) p.order = params.order;
  return p;
}

const ACAO_ROTA: Record<ProjetoAcao, string> = {
  INATIVAR: 'inativar',
  BLOQUEAR: 'bloquear',
  REATIVAR: 'reativar',
  ENCERRAR: 'encerrar',
  CANCELAR: 'cancelar',
};

export const projetosService = {
  list: (params: ListProjetosParams = {}) => api.get('/v1/projetos', { params: projetoQueryParams(params) }),
  getById: (id: number) => api.get(`/v1/projetos/${id}`),
  /** Lojas do Projeto pelos Vínculos de Cliente (AJ-PRJ-01), com `vinculos_clientes` consultar. */
  getClientes: (id: number) => api.get(`/v1/projetos/${id}/clientes`),
  create: (payload: CreateProjetoPayload) => api.post('/v1/projetos', payload),
  update: (id: number, payload: UpdateProjetoPayload) => api.put(`/v1/projetos/${id}`, payload),
  /** Exclusão lógica (PRJ-04): só sem relacionamento. */
  delete: (id: number) => api.delete(`/v1/projetos/${id}`),
  /** Ações de situação (PRJ-03), com justificativa. */
  alterarSituacao: (id: number, acao: ProjetoAcao, justificativa: string, version?: number) =>
    api.post(`/v1/projetos/${id}/${ACAO_ROTA[acao]}`, { justificativa, version }),
  relatorioSegmento: () => api.get('/v1/projetos/conversao/segmento'),
  converterSegmento: () => api.post('/v1/projetos/conversao/segmento'),
  relatorioSituacoes: () => api.get('/v1/projetos/conversao/situacoes'),
  converterSituacoes: () => api.post('/v1/projetos/conversao/situacoes'),
};
