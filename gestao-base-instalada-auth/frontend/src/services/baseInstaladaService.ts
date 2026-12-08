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
  /** Versão do ciclo (bloco B10, ABI-14): começa em 1 e soma 1 a cada alteração; vem no detalhe. */
  version?: number;
  business_unit_id: number;
  ciclo_codigo: string;
  ativo_id: number;
  cliente_id: number | null;
  projeto_id: number | null;
  contrato_id: number | null;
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
  /** Código de Terceiros da loja (detalhe do ciclo — bloco B06, CLI-01). */
  cliente_codigo_terceiros?: string | null;
  codigo_projeto?: string | null;
  projeto_nome?: string | null;
  numero_contrato?: string | null;
  tipo_contrato?: string | null;
  fabricante_nome?: string | null;
  modelo_nome?: string | null;
  /** A loja (Cliente) do ciclo no lugar da Localidade (bloco B08 — AJ-BI-01): Nome Fantasia, cidade e UF. */
  cliente_nome_fantasia?: string | null;
  cliente_cidade?: string | null;
  cliente_uf?: string | null;
  ciclo_substituido_codigo?: string | null;
  ciclo_substituido_ativo_descricao?: string | null;
  ciclo_substituido_numero_serie?: string | null;
  // NF de Envio ao Cliente
  nf_saida_serie?: string | null;
  filial_saida_id?: number | null;
  filial_saida_codigo?: string | null;
  filial_saida_nome?: string | null;
  /** Situação da filial de saída gravada (AJ-BI-03: a Inativa aparece com "(inativa)"). */
  filial_saida_status?: string | null;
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
  nf_devolucao_filial_entrada_codigo?: string | null;
  nf_devolucao_filial_entrada_nome?: string | null;
  nf_devolucao_filial_entrada_status?: string | null;
  nf_devolucao_observacao?: string | null;
  total_anexos?: number;
  historico?: HistoricoItem[];
  /** Bloco B11 (ABI-13): o Aditivo do ciclo (o Contrato é o de origem). */
  aditivo_id?: number | null;
  numero_aditivo?: string | null;
  /** Bloco B11 (ABI-10): a Data de Implantação (informada na passagem a Ativo). */
  data_ativacao?: string | null;
  /** Bloco B11 (ABI-10): quantos pontos o painel "Conferência para o OE" mostra (na consulta da Base Instalada). */
  pendencias_oe?: number;
  /** Bloco B12 (ABI-08/ABI-09): o ciclo de origem, o motivo da movimentação e a Data de Saída da Localidade de Origem. */
  ciclo_origem_id?: number | null;
  ciclo_origem_codigo?: string | null;
  motivo_movimentacao?: MotivoMovimentacao | null;
  data_saida_localidade_origem?: string | null;
  /** Bloco B12: os ciclos que nasceram deste (detalhe). */
  ciclos_derivados?: CicloDerivado[];
  /** Bloco B12 (ABI-17): "Substituído pelo ciclo {código}" (detalhe). */
  substituido_por_id?: number | null;
  substituido_por_codigo?: string | null;
  /** Bloco B12 (ABI-08): a Troca de Endereço em andamento (detalhe). */
  troca_endereco?: TrocaEnderecoAndamento | null;
}

/** Motivo da movimentação do ciclo novo (bloco B12). */
export type MotivoMovimentacao = 'TROCA_ENDERECO' | 'DEVOLUCAO_CICLO_NOVO' | 'MUDANCA_CONTRATO' | 'MUDANCA_PROJETO';

export interface CicloDerivado {
  id: number;
  ciclo_codigo: string;
  status: string;
  motivo_movimentacao: MotivoMovimentacao | null;
}

export interface TrocaEnderecoAndamento {
  papel: 'ORIGEM' | 'DESTINO';
  origem_id: number;
  origem_codigo: string;
  origem_status: string;
  destino_id: number | null;
  destino_codigo: string | null;
  destino_status: string | null;
  efetivada: boolean;
  aviso: string | null;
}

/** Resposta das movimentações (bloco B12): o ciclo da rota, o outro ciclo da operação e o evento registrado. */
export interface MovimentacaoResultado {
  operacao: string;
  ciclo: { id: number; ciclo_codigo: string; status: string };
  outro: { id: number; ciclo_codigo: string; status: string } | null;
  evento: string;
}

export interface TrocaEnderecoPayload {
  cliente_id: number;
  data_saida: string;
  status_destino?: 'PENDENTE' | 'ATIVO';
  data_ativacao?: string;
  version?: number;
}

export interface MudarVinculoPayload {
  projeto_id?: number;
  contrato_id: number;
  aditivo_id?: number;
  data_efetiva: string;
  version?: number;
}

export interface TrocaTecnicaPayload {
  ativo_id: number;
  status: 'PENDENTE' | 'EM_IMPLANTACAO' | 'ATIVO';
  data_troca: string;
  data_ativacao?: string;
  monitoramento: 'SIM' | 'NAO';
  motivo_monitoramento?: string;
  version?: number;
}

/** Um ponto do painel "Conferência para o OE" (bloco B11, ABI-10). */
export interface PendenciaOe {
  codigo: string;
  verificacao: string;
  mensagem: string;
  link: { tipo: 'ciclo' | 'contrato' | 'cliente' | 'ativo' | 'vinculos_clientes'; id: number; projeto_id: number | null };
}

/** O painel "Conferência para o OE" de um ciclo. */
export interface ConferenciaOe {
  ciclo_id: number;
  ciclo_codigo: string;
  status: string;
  projeto_id: number | null;
  projeto_codigo: string | null;
  pendencias: PendenciaOe[];
  total: number;
}

export interface CreateCicloPayload {
  ativo_id: number;
  cliente_id?: number;
  projeto_id?: number;
  contrato_id?: number;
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
  /** Bloco B11 (ABI-10): a Data de Implantação, obrigatória na inclusão em Ativo. */
  data_ativacao?: string;
  /** Bloco B11 (ABI-13): o Aditivo (opcional) do Contrato. */
  aditivo_id?: number;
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
  /** Bloco B11 (ABI-13): o Aditivo do Contrato (a troca do Contrato limpa o Aditivo não enviado). */
  aditivo_id?: number | null;
  /** Bloco B11 (ABI-10): a Data de Implantação, corrigível no ciclo de Ativo em diante. */
  data_ativacao?: string | null;
}

/** Bloco B11 (ABI-07): o encerramento é a passagem para Encerrado (o status final, se vier, só ENCERRADO). */
export interface EncerrarCicloPayload {
  statusFinal?: 'ENCERRADO';
  motivoEncerramento: string;
  observacao?: string;
  version?: number;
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
  numero_serie?: string;
  patrimonio?: string;
  ciclo_codigo?: string;
  data_inicio?: string;
  data_fim?: string;
  sort?: string;
  /** Bloco B11 (ABI-10): só os ciclos com pendência para o OE (a lista segue a abrangência, não o Projeto ativo). */
  pendencia_oe?: boolean;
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
  if (params.contrato_id) p.contrato_id = params.contrato_id;
  if (params.numero_serie) p.numero_serie = params.numero_serie;
  if (params.patrimonio) p.patrimonio = params.patrimonio;
  if (params.ciclo_codigo) p.ciclo_codigo = params.ciclo_codigo;
  if (params.data_inicio) p.data_inicio = params.data_inicio;
  if (params.data_fim) p.data_fim = params.data_fim;
  if (params.sort) p.sort = params.sort;
  if (params.pendencia_oe) p.pendencia_oe = 1;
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
    /** Versão do ciclo carregada pela tela (bloco B10, ABI-14). */
    version?: number;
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
  /** Grade de projetos com base instalada (tela inicial da Base Instalada). */
  projetosAtivos: () => api.get('/v1/base-instalada/projetos-ativos'),
  /** Cabeçalho e indicadores de um projeto. */
  projetoOverview: (projectId: number) => api.get(`/v1/base-instalada/projetos/${projectId}/overview`),
  /** Encerramento em lote: o que vai acontecer com cada ciclo (sem gravar). */
  encerrarLotePrevia: (ids: number[]) => api.post('/v1/base-instalada/encerrar-lote/previa', { ids }),
  /** Bloco B11 (ABI-07): o lote faz a passagem para Encerrado de cada ciclo. */
  encerrarLote: (payload: { ids: number[]; motivoEncerramento: string; observacao?: string }) =>
    api.post('/v1/base-instalada/encerrar-lote', payload),
  /** Bloco B11 (ABI-10): o painel "Conferência para o OE" do ciclo (segue a abrangência). */
  getConferenciaOe: (id: number) =>
    api.get<{ success: boolean; data: ConferenciaOe }>(`/v1/base-instalada/${id}/conferencia-oe`),
  create: (payload: CreateCicloPayload) =>
    api.post('/v1/base-instalada', payload),
  update: (id: number, payload: UpdateCicloPayload) =>
    api.put(`/v1/base-instalada/${id}`, payload),
  encerrar: (id: number, payload: EncerrarCicloPayload) =>
    api.post(`/v1/base-instalada/${id}/encerrar`, payload),
  /** Bloco B11 (ABI-07): o cancelamento é a passagem para Cancelado, com motivo (sem exclusão lógica). */
  cancelar: (id: number, payload: { motivo: string; version?: number }) =>
    api.delete(`/v1/base-instalada/${id}`, { data: payload }),
  getTimeline: (id: number) =>
    api.get<{ success: boolean; data: TimelinePayload }>(`/v1/base-instalada/${id}/timeline`),
  /** Bloco B12 (ABI-08): a Troca de Endereço — a origem Ativa passa a Em movimentação e nasce o destino na loja nova. */
  trocaEndereco: (id: number, payload: TrocaEnderecoPayload) =>
    api.post<{ success: boolean; data: MovimentacaoResultado }>(`/v1/base-instalada/${id}/troca-endereco`, payload),
  /** Bloco B12 (ABI-08): conclui a Troca de Endereço (encerra a origem com o destino Ativo). */
  concluirTrocaEndereco: (id: number, payload: { observacao?: string; version?: number } = {}) =>
    api.post<{ success: boolean; data: MovimentacaoResultado }>(`/v1/base-instalada/${id}/troca-endereco/concluir`, payload),
  /** Bloco B12 (ABI-08): desiste da Troca de Endereço antes da efetivação (pela origem ou pelo destino). */
  desistirTrocaEndereco: (id: number, payload: { justificativa: string; version?: number }) =>
    api.post<{ success: boolean; data: MovimentacaoResultado }>(`/v1/base-instalada/${id}/troca-endereco/desistir`, payload),
  /** Bloco B12 (ABI-08): converte a Troca de Endereço em devolução (a origem passa a Em processo de devolução). */
  converterTrocaEnderecoDevolucao: (id: number, payload: { motivo: string; data_evento?: string; version?: number }) =>
    api.post<{ success: boolean; data: MovimentacaoResultado }>(`/v1/base-instalada/${id}/troca-endereco/converter-devolucao`, payload),
  /** Bloco B12 (ABI-09): Mudar Contrato ou Projeto — encerra o ciclo Ativo e cria o ciclo Ativo no vínculo novo. */
  mudarVinculo: (id: number, payload: MudarVinculoPayload) =>
    api.post<{ success: boolean; data: MovimentacaoResultado }>(`/v1/base-instalada/${id}/mudar-vinculo`, payload),
  /** Bloco B12 (ABI-17): a troca técnica a partir do ciclo Ativo do equipamento substituído. */
  trocaTecnica: (id: number, payload: TrocaTecnicaPayload) =>
    api.post<{ success: boolean; data: { id: number; ciclo_codigo: string } }>(`/v1/base-instalada/${id}/troca-tecnica`, payload),
};
