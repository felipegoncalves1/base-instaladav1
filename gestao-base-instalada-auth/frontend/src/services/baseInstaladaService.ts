import api from './api';

export interface HistoricoItem {
  id: number;
  action: string;
  result: string;
  data_hora: string;
  usuario: string;
  old_values: any | null;
  new_values: any | null;
}

export interface Ciclo {
  id: number;
  business_unit_id: number;
  ciclo_codigo: string;
  ativo_id: number;
  cliente_id: number | null;
  projeto_id: number | null;
  contrato_id: number | null;
  localidade_id: number | null;
  id_pricing: string | null;
  numero_serial_logico: string | null;
  status: string;
  status_operacional: string | null;
  situacao: string;
  monitoramento: 'SIM' | 'NAO';
  motivo_monitoramento: string | null;
  nf_saida: string | null;
  xml_nf: string | null;
  nf_devolucao: string | null;
  troca_tecnica: 'SIM' | 'NAO';
  ciclo_substituto_id: number | null;
  observacao: string | null;
  localizacao: string | null;
  valor_amortizacao: number | null;
  parcela_total: number | null;
  parcela_atual: number | null;
  saldo_residual: number | null;
  data_inicio: string;
  data_fim: string | null;
  created_at: string;
  updated_at: string;
  ativo_descricao?: string;
  numero_serie?: string | null;
  patrimonio?: string | null;
  cliente_razao_social?: string | null;
  codigo_projeto?: string | null;
  projeto_nome?: string | null;
  numero_contrato?: string | null;
  tipo_contrato?: string | null;
  fabricante_nome?: string | null;
  modelo_nome?: string | null;
  localidade_nome?: string | null;
  codigo_localidade?: string | null;
  localidade_cidade?: string | null;
  localidade_estado?: string | null;
  ciclo_substituido_codigo?: string | null;
  ciclo_substituido_ativo_descricao?: string | null;
  ciclo_substituido_numero_serie?: string | null;
  // NF de Envio ao Cliente
  nf_saida_serie?: string | null;
  filial_saida_id?: number | null;
  filial_saida_codigo?: string | null;
  filial_saida_nome?: string | null;
  data_nf_saida?: string | null;
  chave_acesso_nf_saida?: string | null;
  observacao_fiscal?: string | null;
  // NF de Devolução/Retorno
  nf_devolucao_numero?: string | null;
  nf_devolucao_serie?: string | null;
  nf_devolucao_data_emissao?: string | null;
  nf_devolucao_chave_acesso?: string | null;
  nf_devolucao_xml?: string | null;
  nf_devolucao_filial_entrada_id?: number | null;
  nf_devolucao_observacao?: string | null;
  total_anexos?: number;
  historico?: HistoricoItem[];
}

export interface CreateCicloPayload {
  ativo_id: number;
  cliente_id?: number;
  projeto_id?: number;
  contrato_id?: number;
  localidade_id?: number;
  id_pricing?: string;
  numero_serial_logico?: string;
  status?: string;
  status_operacional?: string;
  monitoramento?: string;
  motivo_monitoramento?: string;
  nf_saida?: string;
  nf_saida_serie?: string | null;
  filial_saida_id?: number | null;
  data_nf_saida?: string | null;
  chave_acesso_nf_saida?: string | null;
  observacao_fiscal?: string | null;
  xml_nf?: string;
  nf_devolucao?: string;
  troca_tecnica?: string;
  ciclo_substituto_id?: number;
  observacao?: string;
  localizacao?: string;
  valor_amortizacao?: number;
  parcela_total?: number;
  parcela_atual?: number;
  saldo_residual?: number;
  data_inicio?: string;
}

export interface UpdateCicloPayload {
  status?: string;
  status_operacional?: string | null;
  monitoramento?: string;
  motivo_monitoramento?: string | null;
  nf_saida?: string | null;
  nf_saida_serie?: string | null;
  filial_saida_id?: number | null;
  data_nf_saida?: string | null;
  chave_acesso_nf_saida?: string | null;
  observacao_fiscal?: string | null;
  xml_nf?: string | null;
  nf_devolucao?: string | null;
  troca_tecnica?: string;
  ciclo_substituto_id?: number | null;
  observacao?: string | null;
  localizacao?: string | null;
  valor_amortizacao?: number | null;
  parcela_total?: number | null;
  parcela_atual?: number | null;
  saldo_residual?: number | null;
  cliente_id?: number;
  projeto_id?: number;
  contrato_id?: number;
  localidade_id?: number | null;
}

export interface EncerrarCicloPayload {
  statusFinal: string;
  motivoEncerramento: string;
  observacao?: string;
  nf_devolucao?: string;
}

export interface ListCiclosParams {
  page?: number;
  pageSize?: number;
  search?: string;
  status?: string;
  situacao?: string;
  status_operacional?: string;
  ativo_id?: number;
  cliente_id?: number;
  projeto_id?: number;
  contrato_id?: number;
  localidade_id?: number;
  numero_serie?: string;
  patrimonio?: string;
  ciclo_codigo?: string;
  data_inicio?: string;
  data_fim?: string;
  sort?: string;
}

function buildParams(params: ListCiclosParams): Record<string, any> {
  const p: Record<string, any> = {};
  if (params.page !== undefined) p.page = params.page;
  if (params.pageSize !== undefined) p.pageSize = params.pageSize;
  if (params.search) p.search = params.search;
  if (params.status) p.status = params.status;
  if (params.situacao) p.situacao = params.situacao;
  if (params.status_operacional) p.status_operacional = params.status_operacional;
  if (params.ativo_id) p.ativo_id = params.ativo_id;
  if (params.cliente_id) p.cliente_id = params.cliente_id;
  if (params.projeto_id) p.projeto_id = params.projeto_id;
  if (params.contrato_id)   p.contrato_id   = params.contrato_id;
  if (params.localidade_id) p.localidade_id = params.localidade_id;
  if (params.numero_serie) p.numero_serie = params.numero_serie;
  if (params.patrimonio) p.patrimonio = params.patrimonio;
  if (params.ciclo_codigo) p.ciclo_codigo = params.ciclo_codigo;
  if (params.data_inicio) p.data_inicio = params.data_inicio;
  if (params.data_fim) p.data_fim = params.data_fim;
  if (params.sort) p.sort = params.sort;
  return p;
}

export interface AtivoComCiclos {
  ativo_id: number;
  descricao: string;
  numero_serie: string | null;
  numero_serie_logico: string | null;
  patrimonio: string | null;
  status_ativo: string;
  tipo_ativo: string | null;
  fabricante: string | null;
  modelo: string | null;
  total_ciclos: number;
  status_atual: string;
  projeto_id_atual: number | null;
  projeto_codigo_atual: string | null;
  projeto_nome_atual: string | null;
  ciclos: Ciclo[];
}

export interface DurationObj {
  dias: number;
  horas: number;
  minutos: number;
  texto: string;
}

export interface TimelineEvent {
  id: string;
  tipo: string;
  titulo: string;
  descricao: string;
  data_hora: string;
  usuario: string;
  status_anterior: string | null;
  status_novo: string | null;
  duracao_status_anterior: DurationObj | null;
  metadados: Record<string, any>;
}

export interface PeriodoStatus {
  status: string;
  inicio: string;
  fim: string | null;
  vigente: boolean;
  inicio_formatado: string;
  fim_formatado: string;
}

export interface TimelinePayload {
  ciclo: {
    id: number;
    ciclo_codigo: string;
    status_atual: string;
    situacao: string;
    data_inicio: string | null;
    data_fim: string | null;
  };
  timeline: TimelineEvent[];
  resumo: {
    duracao_total: DurationObj | null;
    situacao: string;
    duracao_por_status: { status: string; duracao: DurationObj; em_aberto: boolean }[];
    periodos_status?: PeriodoStatus[];
  };
  limitacao?: string;
}

export const baseInstaladaService = {
  list: (params: ListCiclosParams = {}) =>
    api.get('/v1/base-instalada', { params: buildParams(params) }),
  getDanfe: (id: number) =>
    api.get(`/v1/base-instalada/${id}/danfe`, { responseType: 'blob' }),
  parseNfe: (xml: string) =>
    api.post<{ success: boolean; data: any }>('/v1/danfe/parse', { xml }),
  transicionarStatus: (id: number, payload: {
    status: string;
    motivo?: string;
    justificativa?: string;
    data_evento?: string;
    nf_devolucao_numero?: string;
    nf_devolucao_serie?: string;
    nf_devolucao_data_emissao?: string;
    nf_devolucao_chave_acesso?: string;
    nf_devolucao_xml?: string;
    nf_devolucao_filial_entrada_id?: number;
    nf_devolucao_observacao?: string;
  }) =>
    api.post<{ success: boolean; data: { id: number; status: string; status_label: string; situacao: string; proximas_transicoes: any[] } }>(`/v1/base-instalada/${id}/transicionar-status`, payload),
  getProximasTransicoes: (id: number) =>
    api.get<{ success: boolean; data: { id: number; status: string; status_label: string; proximas_transicoes: any[] } }>(`/v1/base-instalada/${id}/proximas-transicoes`),
  getStatusHistory: (id: number) =>
    api.get<{ success: boolean; data: any[] }>(`/v1/base-instalada/${id}/status-history`),
  listPorAtivo: (params: ListCiclosParams = {}) =>
    api.get<{ success: boolean; data: { data: AtivoComCiclos[]; total: number; page: number; pageSize: number } }>(
      '/v1/base-instalada/ciclos-por-ativo', { params: buildParams(params) }
    ),
  getById: (id: number) =>
    api.get(`/v1/base-instalada/${id}`),
  create: (payload: CreateCicloPayload) =>
    api.post('/v1/base-instalada', payload),
  update: (id: number, payload: UpdateCicloPayload) =>
    api.put(`/v1/base-instalada/${id}`, payload),
  encerrar: (id: number, payload: EncerrarCicloPayload) =>
    api.post(`/v1/base-instalada/${id}/encerrar`, payload),
  delete: (id: number) =>
    api.delete(`/v1/base-instalada/${id}`),
  getTimeline: (id: number) =>
    api.get<{ success: boolean; data: TimelinePayload }>(`/v1/base-instalada/${id}/timeline`),
};
