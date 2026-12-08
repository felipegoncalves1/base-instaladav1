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
  /** Loja (Cliente) do ciclo ATIVO, "código — Nome Fantasia" (bloco B08 — AJ-BI-01, no lugar da Localidade). */
  loja_atual?: string | null;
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
  version?: number;
}

/** Linha do relatório de verificação de Contratos e Ativos (ABI-12). */
export interface ConversaoAtivosItem {
  business_unit_id: number;
  empresa: string | null;
  cadastro: 'Contrato' | 'Ativo';
  id: number;
  campo: string;
  valor: string | null;
  tamanho: number;
  motivos: string[];
  descricao_motivos: string[];
}

export interface ConversaoAtivosRelatorio {
  conversao_executada: boolean;
  conversao_executada_em: string | null;
  contratos_a_normalizar: number;
  ativos_a_normalizar: number;
  ativos_a_baixar: number;
  ativos_em_manutencao_a_ativar: number;
  itens: ConversaoAtivosItem[];
}

export interface ConversaoAtivosResultado {
  contratos_normalizados: number;
  ativos_normalizados: number;
  ativos_baixados: number;
  ativos_ativados: number;
  ciclos_em_manutencao: number;
  executada_em: string;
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
  getDossie: (id: number | string) => api.get(`/v1/ativos/${id}/dossie`),
  /** Importação por planilha: prévia classificada (não grava). */
  importarPrevia: (file: File) => {
    const form = new FormData();
    form.append('file', file);
    return api.post('/v1/ativos/importar/previa', form, { timeout: 120000 });
  },
  /** Grava só as linhas válidas (novas e substituições). */
  importar: (file: File, justificativa?: string) => {
    const form = new FormData();
    form.append('file', file);
    if (justificativa) form.append('justificativa', justificativa);
    return api.post('/v1/ativos/importar', form, { timeout: 300000 });
  },
  create: (payload: CreateAtivoPayload) =>
    api.post('/v1/ativos', payload),
  update: (id: number, payload: UpdateAtivoPayload) =>
    api.put(`/v1/ativos/${id}`, payload),
  /** Baixa (ABI-12): só a situação passa a Baixado; recusada com ciclo não encerrado. */
  delete: (id: number) =>
    api.delete(`/v1/ativos/${id}`),
  /** Reverter baixa (ABI-12): o Ativo Baixado volta a Ativo, com justificativa (permissão `ativos_reversao_baixa`). */
  reverterBaixa: (id: number, justificativa: string, version?: number) =>
    api.post(`/v1/ativos/${id}/reverter-baixa`, version === undefined ? { justificativa } : { justificativa, version }),
  /** Relatório de verificação de Contratos e Ativos (ABI-12) — administrador global. */
  relatorioConversao: () =>
    api.get<{ success: boolean; data: ConversaoAtivosRelatorio }>('/v1/ativos/conversao'),
  /** Executa a conversão de Contratos e Ativos (ABI-12) — administrador global. */
  converter: () =>
    api.post<{ success: boolean; data: ConversaoAtivosResultado }>('/v1/ativos/conversao'),
};
