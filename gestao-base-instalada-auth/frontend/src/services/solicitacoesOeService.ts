import api from './api';

// ─── Solicitações de Conciliação do Novo OE (bloco B13) ───────────────────────
// ABI-02: a fila (GET /v1/solicitacoes-oe), o resumo do menu e do cartão da
// página Início e o aviso no ciclo. ABI-01: a configuração da integração
// (só do administrador global).

export type ModoFila = 'projeto' | 'ciclo' | 'todas';

export type SituacaoSolicitacaoOe =
  | 'AGUARDANDO_ANALISE'
  | 'EM_REANALISE'
  | 'AGUARDANDO_CORRECAO_OE'
  | 'CONFIRMADA'
  | 'RECUSADA'
  | 'CONFLITO_VERSAO';

export interface IndicadorSolicitacaoOe {
  codigo: string;
  rotulo: string;
}

export interface SolicitacaoOe {
  id: number;
  numero_solicitacao: string;
  versao: number;
  versao_decidida: number | null;
  tipo_operacao: string;
  tipo_rotulo: string;
  situacao: SituacaoSolicitacaoOe;
  situacao_rotulo: string;
  ativo_id: number | null;
  numero_serie: string | null;
  ciclo_id: number | null;
  ciclo_codigo: string | null;
  id_ciclo_oe: string | null;
  projeto_id: number | null;
  projeto_codigo: string | null;
  projeto_nome: string | null;
  numero_contrato: string | null;
  loja_codigo_terceiros: string | null;
  loja_nome: string | null;
  aberta_em: string;
  idade_dias: number;
  atrasada: boolean;
  responsavel_oe_nome: string;
  indicadores: IndicadorSolicitacaoOe[];
  resposta_situacao: string | null;
  conflito_situacao: string | null;
  decidida_por_nome: string | null;
  decidida_em: string | null;
  motivo_reanalise: string | null;
  solicitacao_relacionada: string | null;
}

export interface ContadoresFila {
  aguardando_analise: number;
  em_reanalise: number;
  aguardando_correcao_oe: number;
  conflito_versao: number;
  atrasadas: number;
  falha_entrega: number;
}

export interface GrupoFila {
  chave: string;
  titulo: string;
  subtitulo: string | null;
  nao_cadastrado: boolean;
  total: number;
  contadores: { aguardando_analise: number; em_reanalise: number; atrasadas: number };
  itens: SolicitacaoOe[];
}

export interface FilaSolicitacoesOe {
  modo: ModoFila;
  contadores: ContadoresFila;
  total: number;
  page: number;
  page_size: number;
  limite_atingido: boolean;
  grupos: GrupoFila[];
  itens: SolicitacaoOe[];
}

export interface ProximaSolicitacaoOe {
  id: number;
  numero_solicitacao: string;
  tipo_rotulo: string;
  situacao_rotulo: string;
  idade_dias: number;
  atrasada: boolean;
}

export interface ResumoSolicitacoesOe {
  aguardando_analise: number;
  em_reanalise: number;
  atrasadas: number;
  /** Bloco B14: as próximas a analisar (o cartão da página Início leva à análise). */
  proximas?: ProximaSolicitacaoOe[];
}

// ─── Análise (ABI-03) e decisão (ABI-04) — bloco B14 ──────────────────────────

export interface VerificacaoOe { codigo: string; resultado: 'IMPEDE' | 'ALERTA'; mensagem: string; link: string | null }
export interface LinhaComparacaoOe {
  campo: string; rotulo: string; antes_oe: string | null; atual: string | null; proposto: string | null;
  situacao: 'MUDA' | 'IGUAL' | 'DIVERGENTE'; situacao_rotulo: string;
}
export interface BlocoComparacaoOe { chave: string; titulo: string; ciclo_id: number | null; ciclo_codigo: string | null; linhas: LinhaComparacaoOe[] }
export interface CadastroPreviaOe {
  cadastro: string; rotulo: string; valor: string; situacao: 'EXISTE' | 'CRIAR' | 'INSUFICIENTE'; id: number | null;
  dados: { rotulo: string; valor: string | null }[]; motivos: string[];
  diferencas: { rotulo: string; na_base_instalada: string | null; recebido: string | null }[]; link: string | null;
}
export interface CicloEnvolvidoOe {
  papel: string; papel_rotulo: string; id: number | null; ciclo_codigo: string | null; status: string | null; status_rotulo: string | null;
  id_ciclo_oe: string | null; existe: boolean;
}
export interface RefOe { id: number | null; codigo: string | null; nome: string | null }
export interface RespostaOe { situacao: string; rotulo: string; evento_id: string | null; entregue_em: string | null; tentativas: number; ultima_falha: string | null }
export interface DependenciaOe {
  id: number | null; numero_solicitacao: string; tipo_operacao: string | null; tipo_rotulo: string | null; situacao: string | null;
  situacao_rotulo: string | null; decidida_em: string | null; recebida: boolean;
}
export interface AnaliseSolicitacaoOe {
  id: number;
  numero_solicitacao: string;
  versao: number;
  versao_vigente: number;
  versao_decidida: number | null;
  somente_leitura: boolean;
  tipo_operacao: string;
  tipo_rotulo: string;
  situacao: SituacaoSolicitacaoOe;
  situacao_rotulo: string;
  indicadores: IndicadorSolicitacaoOe[];
  aberta_em: string;
  idade_dias: number;
  atrasada: boolean;
  responsavel_oe_nome: string;
  responsavel_oe_login: string;
  justificativa: string | null;
  solicitacao_relacionada: string | null;
  motivo_reanalise: string | null;
  solicitacao_recusada_id: number | null;
  projeto: RefOe | null;
  contrato: RefOe | null;
  loja: RefOe | null;
  ativo: RefOe | null;
  ciclos: CicloEnvolvidoOe[];
  resposta: RespostaOe | null;
  decisao: { decisao: string; rotulo: string; versao: number | null; decidida_por_nome: string | null; decidida_por_login: string | null; decidida_em: string | null; motivo: string | null } | null;
  conflito: {
    situacao: string; rotulo: string; versao_oe: number | null; divergencias: { campo: string; na_base_instalada: string | null; proposto: string | null }[];
    atualizado_em: string | null; regularizada_por_nome: string | null; regularizada_em: string | null; justificativa: string | null;
  } | null;
  comparacao: BlocoComparacaoOe[];
  verificacoes: VerificacaoOe[];
  pode_confirmar: boolean;
  motivos_que_impedem: string[];
  cadastros: CadastroPreviaOe[];
  tipos_ativo: { id: number; nome: string }[];
  tipo_ativo_id: number | null;
  dependencias: { depende_de: DependenciaOe[]; dependentes: DependenciaOe[]; ordem: string | null };
  alteracoes: { em: string; evento: string; usuario: string | null; registro: string | null; campos: { campo: string; anterior: string | null; novo: string | null }[] }[];
  documentos: { indice: number; tipo: string; rotulo: string; nome_arquivo: string | null }[];
  ciclo_documento_atual_id: number | null;
  versoes: { versao: number; situacao: string; situacao_rotulo: string; registrada_em: string; recebida_em: string; responsavel_nome: string; campos_alterados: string[]; aberta: boolean }[];
  historico: { em: string; tipo: string; descricao: string; usuario: string | null; entrega: RespostaOe | null }[];
  estado_que_deve_prevalecer: { sem_ciclo: boolean; mensagem: string | null; ciclos: CicloEnvolvidoOe[] };
  acoes: {
    pode_decidir: boolean; pode_regularizar: boolean; pode_pedir_correcao: boolean; exige_ciencia_alertas: boolean; exige_regularizacao_fiscal: boolean;
    ciclo_para_iniciar_devolucao: number | null;
    /** Bloco B15 (ABI-06): o efeito da confirmação quando depende do caso (desistência, saída de Em movimentação, mudança de vínculo a partir de Ativo). */
    efeito_confirmacao: string | null;
  };
  /** Bloco B15 (ABI-05): o último pedido de correção ao OE. */
  pedido_correcao: PedidoCorrecaoOe | null;
  /** Bloco B15 (ABI-05): os campos dos dados propostos (a seleção dos campos afetados). */
  campos_da_solicitacao: CampoSolicitacaoOe[];
}

export interface CampoSolicitacaoOe { campo: string; rotulo: string }

export interface PedidoCorrecaoOe {
  inconsistencia: string | null;
  o_que_corrigir: string | null;
  campos_afetados: CampoSolicitacaoOe[];
  solicitada_por_nome: string | null;
  solicitada_em: string | null;
}

export interface PedirCorrecaoOePayload {
  versao: number;
  inconsistencia: string;
  o_que_corrigir: string;
  campos_afetados: string[];
}

export interface SolicitacaoOeDecidida {
  id: number;
  numero_solicitacao: string;
  situacao: SituacaoSolicitacaoOe;
  situacao_rotulo: string;
  decisao: string | null;
  resposta_situacao: string | null;
  resposta_evento_id: string | null;
  ciclos: CicloEnvolvidoOe[];
  ciclo_para_iniciar_devolucao: number | null;
  reanalise: string[];
}

export interface ConfirmarSolicitacaoOePayload {
  versao: number;
  ciente_alertas?: boolean;
  regularizacao_fiscal?: boolean;
  observacao?: string;
  tipo_ativo_id?: number;
}

export interface SolicitacaoOeDoCiclo {
  id: number;
  numero_solicitacao: string;
  versao: number;
  tipo_operacao: string;
  tipo_rotulo: string;
  situacao: string;
  situacao_rotulo: string;
  aviso: string;
}

export interface FiltrosFila {
  modo?: ModoFila;
  situacao?: string;
  tipo?: string;
  indicador?: string;
  projeto_id?: number | string;
  /** Busca única (contém): Nº, Contrato, loja, ciclo (código ou ID no OE), número de série e Projeto. */
  busca?: string;
  /** Filtros antigos de texto (o servidor ainda aceita; a tela usa a busca única). */
  contrato?: string;
  loja?: string;
  ciclo?: string;
  numero_serie?: string;
  numero?: string;
  aberta_de?: string;
  aberta_ate?: string;
  somente_atrasadas?: boolean;
  page?: number;
  pageSize?: number;
}

export interface ConfiguracaoIntegracaoOe {
  habilitada: boolean;
  credenciais_geradas: boolean;
  credenciais_geradas_em: string | null;
  horario_estado_diario: string;
}

export interface CredenciaisIntegracaoOe {
  chave_acesso: string;
  segredo_assinatura: string;
}

export interface GravacaoIntegracaoOe {
  configuracao: ConfiguracaoIntegracaoOe;
  credenciais: CredenciaisIntegracaoOe | null;
}

/** Os filtros na query (sem os vazios; "somente atrasadas" como 1). */
export function paramsDaFila(filtros: FiltrosFila): Record<string, string | number> {
  const params: Record<string, string | number> = {};
  for (const [chave, valor] of Object.entries(filtros)) {
    if (valor === undefined || valor === null || valor === '' || valor === false) continue;
    params[chave] = valor === true ? 1 : (valor as string | number);
  }
  return params;
}

export const solicitacoesOeService = {
  list: (filtros: FiltrosFila) =>
    api.get<{ success: boolean; data: FilaSolicitacoesOe }>('/v1/solicitacoes-oe', { params: paramsDaFila(filtros) }),
  resumo: () => api.get<{ success: boolean; data: ResumoSolicitacoesOe }>('/v1/solicitacoes-oe/resumo'),
  doCiclo: (cicloId: number) =>
    api.get<{ success: boolean; data: SolicitacaoOeDoCiclo[] }>(`/v1/base-instalada/${cicloId}/solicitacoes-oe`),
  // Bloco B14: a análise (ABI-03), a decisão (ABI-04) e os documentos recebidos.
  analise: (id: number, params: { versao?: number; tipo_ativo_id?: number } = {}) =>
    api.get<{ success: boolean; data: AnaliseSolicitacaoOe }>(`/v1/solicitacoes-oe/${id}`, {
      params: Object.fromEntries(Object.entries(params).filter(([, v]) => v !== undefined && v !== null)),
    }),
  confirmar: (id: number, body: ConfirmarSolicitacaoOePayload) =>
    api.post<{ success: boolean; message: string; data: SolicitacaoOeDecidida }>(`/v1/solicitacoes-oe/${id}/confirmar`, body),
  recusar: (id: number, body: { versao: number; motivo: string }) =>
    api.post<{ success: boolean; message: string; data: SolicitacaoOeDecidida }>(`/v1/solicitacoes-oe/${id}/recusar`, body),
  regularizar: (id: number, body: { justificativa: string }) =>
    api.post<{ success: boolean; message: string; data: SolicitacaoOeDecidida }>(`/v1/solicitacoes-oe/${id}/regularizar`, body),
  // Bloco B15 (ABI-05): o pedido de correção ao OE (só Em reanálise).
  pedirCorrecao: (id: number, body: PedirCorrecaoOePayload) =>
    api.post<{ success: boolean; message: string; data: SolicitacaoOeDecidida }>(`/v1/solicitacoes-oe/${id}/pedir-correcao`, body),
  documento: (id: number, indice: number, formato: 'xml' | 'danfe', versao?: number) =>
    api.get<Blob>(`/v1/solicitacoes-oe/${id}/documentos/${indice}`, { params: { formato, ...(versao ? { versao } : {}) }, responseType: 'blob' }),
};

export const integracaoOeService = {
  getConfiguracao: () => api.get<{ success: boolean; data: ConfiguracaoIntegracaoOe }>('/v1/integracoes/oe/configuracao'),
  gravarConfiguracao: (body: { habilitada: boolean; horario_estado_diario: string }) =>
    api.put<{ success: boolean; message: string; data: GravacaoIntegracaoOe }>('/v1/integracoes/oe/configuracao', body),
  gerarCredenciais: () =>
    api.post<{ success: boolean; message: string; data: GravacaoIntegracaoOe }>('/v1/integracoes/oe/configuracao/credenciais'),
};
