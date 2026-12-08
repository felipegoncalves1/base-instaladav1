import api from './api';

// ─── Types ─────────────────────────────────────────────────────────────────────

export interface IntegrationImport {
  id: number;
  flow_type: string;
  source_system: string;
  external_id: string | null;
  correlation_id: string | null;
  status: string;
  description: string | null;
  total_items: number;
  processed_items: number;
  failed_items: number;
  requested_by: number | null;
  received_at: string | null;
  processed_at: string | null;
  created_at: string;
  total_ativos_criados?: number;
  total_ciclos_criados?: number;
}

export interface EscopoItem {
  id: number;
  integration_import_id: number;
  external_item_id: string | null;
  cliente_id: number | null;
  projeto_id: number | null;
  contrato_id: number | null;
  modelo_ativo_id: number | null;
  fabricante_id: number | null;
  tipo_ativo_id: number | null;
  tecnologia_id: number | null;
  part_number: string | null;
  codigo_terceiros_modelo: string | null;
  quantidade_contratada: number;
  quantidade_implantada: number;
  quantidade_pendente: number;
  status: string;
  observacao: string | null;
  error_message: string | null;
  created_at: string;
  // joins
  cliente_nome?: string;
  nome_projeto?: string;
  codigo_projeto?: string;
  numero_contrato?: string;
  /** A loja (Cliente) do item (bloco B08 — AJ-API-01, no lugar da Localidade): Código de Terceiros, Nome Fantasia, cidade e UF. */
  loja_codigo_terceiros?: string | null;
  loja_nome_fantasia?: string | null;
  cidade?: string | null;
  uf?: string | null;
  modelo_nome?: string;
  modelo_part_number?: string;
  fabricante_nome?: string;
  tipo_ativo_nome?: string;
  tecnologia_nome?: string;
  ativos_count?: number;
  ciclos_count?: number;
}

export interface ListImportsParams {
  page?: number;
  pageSize?: number;
  flow_type?: string;
  /** Busca única (contém): ID externo, sistema de origem, ID de correlação e descrição. */
  search?: string;
  /** Filtros antigos de texto (o servidor ainda aceita; a tela usa a busca única). */
  source_system?: string;
  external_id?: string;
  status?: string;
  data_inicio?: string;
  data_fim?: string;
}

export interface ListEscopoItensParams {
  page?: number;
  pageSize?: number;
  import_id?: number;
  cliente_id?: number;
  projeto_id?: number;
  contrato_id?: number;
  modelo_ativo_id?: number;
  status?: string;
  search?: string;
}

function buildParams(params: Record<string, any>): Record<string, any> {
  return Object.fromEntries(Object.entries(params).filter(([, v]) => v !== undefined && v !== null && v !== ''));
}

// ─── Service ───────────────────────────────────────────────────────────────────

export const integracoesService = {
  listImports: (params: ListImportsParams = {}) =>
    api.get('/v1/integracoes/importacoes', { params: buildParams(params as any) }),

  getImport: (id: number) =>
    api.get(`/v1/integracoes/importacoes/${id}`),

  listEscopoItens: (params: ListEscopoItensParams = {}) =>
    api.get('/v1/integracoes/escopo-contratado/itens', { params: buildParams(params as any) }),

  /** Bloco B15 (ABI-16): reparar a importação (os itens com erro) — `integracoes` incluir. */
  reparar: (id: number) =>
    api.post(`/v1/integracoes/importacoes/${id}/reparar`),
};
