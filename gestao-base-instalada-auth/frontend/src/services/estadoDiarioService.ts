import api from './api';
import { downloadFile } from './fileDownload';

// ─── Estado diário dos ciclos e carga inicial para o Novo OE (bloco B15, ABI-15) ───
// Na empresa ativa: o histórico (integracoes consultar), "Executar agora", a
// verificação dos dados antes da carga inicial (com a lista em CSV) e a carga
// inicial (integracoes alterar). A rotina diária roda no Worker.

export interface ExecucaoEstadoDiario {
  id: number;
  tipo: 'DIARIA' | 'MANUAL' | 'CARGA_INICIAL';
  tipo_rotulo: string;
  situacao: 'EM_ANDAMENTO' | 'CONCLUIDA' | 'CONCLUIDA_COM_FALHAS' | 'FALHOU';
  situacao_rotulo: string;
  iniciada_em: string;
  concluida_em: string | null;
  base_em: string | null;
  encerrados_desde: string | null;
  ciclos_enviados: number;
  total_lotes: number;
  lotes_com_falha: number;
  usuario: string | null;
  mensagem: string | null;
}

export interface HistoricoEstadoDiario {
  itens: ExecucaoEstadoDiario[];
  total: number;
  page: number;
  page_size: number;
  habilitada: boolean;
  horario_estado_diario: string;
  empresa_ativa: boolean;
}

export interface VerificacaoCargaInicial {
  encerrados_desde: string;
  ciclos_a_enviar: number;
  lotes: number;
  ciclos_com_pendencia: number;
  verificacoes: { codigo: string; verificacao: string; ciclos: number }[];
}

const ROTA = '/v1/integracoes/oe/estado-diario';

export const estadoDiarioService = {
  historico: (page = 1, pageSize = 20) =>
    api.get<{ success: boolean; data: HistoricoEstadoDiario }>(ROTA, { params: { page, pageSize } }),
  executar: () => api.post<{ success: boolean; message: string; data: ExecucaoEstadoDiario }>(`${ROTA}/executar`),
  verificacao: (encerradosDesde: string) =>
    api.get<{ success: boolean; data: VerificacaoCargaInicial }>(`${ROTA}/carga-inicial/verificacao`, { params: { encerrados_desde: encerradosDesde } }),
  /** A lista das pendências em CSV (o arquivo é baixado; devolve o nome). */
  exportarVerificacao: (encerradosDesde: string) =>
    downloadFile(`${ROTA}/carga-inicial/verificacao/export`, { encerrados_desde: encerradosDesde }, 'carga-inicial-verificacao.csv'),
  cargaInicial: (encerradosDesde: string) =>
    api.post<{ success: boolean; message: string; data: ExecucaoEstadoDiario }>(`${ROTA}/carga-inicial`, { encerrados_desde: encerradosDesde }),
};
