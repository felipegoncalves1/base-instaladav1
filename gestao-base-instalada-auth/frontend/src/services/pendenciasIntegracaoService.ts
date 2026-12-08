import api from './api';

// ─── Pendências de integração (bloco B15, ABI-16) ─────────────────────────────
// Quatro abas com as permissões que já existem: Entregas com falha
// (webhook_events), Eventos com erro (eventos_dominio), Importações com erro e
// Solicitações do OE recusadas no recebimento (integracoes). Reenviar e
// Cancelar a entrega usam as rotas dos webhooks (webhookService).

export type AbaPendencia = 'entregas' | 'eventos' | 'importacoes' | 'recebimentos';

export interface CienciaPendencia { observacao: string; usuario: string | null; em: string }

export interface EntregaPendente {
  id: number; event_id: string; event_type: string; ciclo_id: number | null; ciclo_codigo: string | null; projeto_id: number | null;
  projeto_codigo: string | null; status: string; tentativas: number; ultimo_erro: string | null; criada_em: string; atualizada_em: string;
  proxima_tentativa_em: string | null; numero_solicitacao: string | null; ciencia: CienciaPendencia | null;
}

export interface EventoPendente {
  id: number; event_id: string; event_type: string; aggregate_type: string; aggregate_id: number | null; ciclo_id: number | null;
  ciclo_codigo: string | null; projeto_id: number | null; projeto_codigo: string | null; status: string; mensagem: string | null; ocorrido_em: string;
  ciencia: CienciaPendencia | null;
}

export interface ImportacaoPendente {
  id: number; importacao_id: number; importacao_externa: string | null; item_externo: string | null; projeto_id: number | null;
  projeto_codigo: string | null; part_number: string | null; mensagem: string | null; atualizado_em: string;
}

export interface RecebimentoPendente {
  id: number; numero_solicitacao: string | null; versao: number | null; tipo_operacao: string | null; http_status: number | null;
  motivo: string | null; recebida_em: string; ciencia: CienciaPendencia | null;
}

export interface ListaPendencias<T> { itens: T[]; total: number; page: number; page_size: number }

export interface ResumoPendencias {
  contadores: { entregas: number | null; eventos: number | null; importacoes: number | null; recebimentos: number | null; total: number };
  integracao_habilitada: boolean;
  ultima_execucao_estado_diario: { tipo_rotulo: string; situacao: string; situacao_rotulo: string; iniciada_em: string } | null;
  solicitacoes_atrasadas: number | null;
  projeto_ativo_id: number | null;
  pode_agir_entregas: boolean;
  pode_ciencia_eventos: boolean;
  pode_ciencia_recebimentos: boolean;
}

export interface FiltrosPendencias {
  de?: string;
  ate?: string;
  /** Busca única (contém), em cada aba pelas colunas dela: tipo e ID do evento, Nº da solicitação, ciclo, número de série, ID externo... */
  busca?: string;
  /** Filtros antigos de texto exato (o servidor ainda aceita; a tela usa a busca única). */
  tipo_evento?: string;
  projeto_id?: number | string;
  ciclo?: string;
  ativo?: string;
  com_ciencia?: boolean;
  page?: number;
  pageSize?: number;
}

const ROTA = '/v1/integracoes/pendencias';

/** Os filtros na query (sem os vazios). */
export function paramsDasPendencias(filtros: FiltrosPendencias): Record<string, string | number> {
  const params: Record<string, string | number> = {};
  for (const [chave, valor] of Object.entries(filtros)) {
    if (valor === undefined || valor === null || valor === '' || valor === false) continue;
    params[chave] = valor === true ? 'true' : (valor as string | number);
  }
  return params;
}

export const pendenciasIntegracaoService = {
  resumo: () => api.get<{ success: boolean; data: ResumoPendencias }>(`${ROTA}/resumo`),
  entregas: (filtros: FiltrosPendencias) =>
    api.get<{ success: boolean; data: ListaPendencias<EntregaPendente> }>(`${ROTA}/entregas`, { params: paramsDasPendencias(filtros) }),
  eventos: (filtros: FiltrosPendencias) =>
    api.get<{ success: boolean; data: ListaPendencias<EventoPendente> }>(`${ROTA}/eventos`, { params: paramsDasPendencias(filtros) }),
  importacoes: (filtros: FiltrosPendencias) =>
    api.get<{ success: boolean; data: ListaPendencias<ImportacaoPendente> }>(`${ROTA}/importacoes`, { params: paramsDasPendencias(filtros) }),
  recebimentos: (filtros: FiltrosPendencias) =>
    api.get<{ success: boolean; data: ListaPendencias<RecebimentoPendente> }>(`${ROTA}/recebimentos`, { params: paramsDasPendencias(filtros) }),
  ciencia: (aba: Exclude<AbaPendencia, 'importacoes'>, id: number, observacao: string) =>
    api.post<{ success: boolean; message: string; data: CienciaPendencia }>(`${ROTA}/${aba}/${id}/ciencia`, { observacao }),
};
