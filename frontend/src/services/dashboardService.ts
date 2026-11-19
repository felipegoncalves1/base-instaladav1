import api from './api';

export interface DashboardKpis {
  totalAtivos: number;
  ativosEmCicloAtivo: number;
  ativosEncerrados: number;
  projetosAtivos: number;
  contratosAtivos: number;
  clientesAtivos: number;
  ciclosAtivos: number;
  ciclosEncerrados: number;
  ciclosEmDevolucao: number;
  tempoMedioCicloDias: number;
  valorAmortizacaoTotal: number;
  saldoResidualTotal: number;
}

export interface DashboardPayload {
  kpis: DashboardKpis;
  distribuicoes: {
    ativosPorStatus: { status: string; total: number }[];
    ciclosPorStatus: { status: string; total: number }[];
    ciclosPorStatusOperacional: { status_operacional: string; total: number }[];
    ativosPorTipo: { tipo: string; total: number }[];
    ativosPorFabricante: { fabricante: string; total: number }[];
    ciclosPorProjeto: { projeto: string; total: number }[];
  };
  alertas: {
    ativosEmDevolucao: {
      id: number;
      ciclo_codigo: string;
      situacao: string;
      nf_devolucao: string | null;
      ativo_descricao: string | null;
      cliente_nome: string | null;
    }[];
    ciclosSemVinculoCompleto: {
      id: number;
      ciclo_codigo: string;
      situacao: string;
      cliente_id: number | null;
      projeto_id: number | null;
      contrato_id: number | null;
      ativo_descricao: string | null;
    }[];
    ativosComInconsistencia: {
      id: number;
      ciclo_codigo: string;
      situacao: string;
      ativo_descricao: string | null;
      ativo_status: string;
    }[];
  };
  recentes: {
    ciclosRecentes: {
      id: number;
      ciclo_codigo: string;
      situacao: string;
      status: string;
      updated_at: string;
      created_at: string;
      ativo_descricao: string | null;
    }[];
    ativosRecentes: {
      id: number;
      descricao: string;
      status: string;
      numero_serie: string | null;
      updated_at: string;
      created_at: string;
    }[];
  };
  filtrosAplicados: Record<string, any>;
}

export interface DashboardFilters {
  data_inicio?: string;
  data_fim?: string;
  cliente_id?: number;
  projeto_id?: number;
  contrato_id?: number;
  status_ciclo?: string;
  situacao?: string;
}

function buildParams(filters: DashboardFilters): Record<string, any> {
  const p: Record<string, any> = {};
  if (filters.data_inicio) p.data_inicio = filters.data_inicio;
  if (filters.data_fim) p.data_fim = filters.data_fim;
  if (filters.cliente_id) p.cliente_id = filters.cliente_id;
  if (filters.projeto_id) p.projeto_id = filters.projeto_id;
  if (filters.contrato_id) p.contrato_id = filters.contrato_id;
  if (filters.status_ciclo) p.status_ciclo = filters.status_ciclo;
  if (filters.situacao) p.situacao = filters.situacao;
  return p;
}

export const dashboardService = {
  get: (filters: DashboardFilters = {}) =>
    api.get<{ success: boolean; data: DashboardPayload }>('/v1/dashboard/base-instalada', {
      params: buildParams(filters),
    }),
};
