import api from './api';

export interface LookupOption {
  id: number;
  label: string;
  meta: Record<string, any>;
}

export interface LookupParams {
  search?: string;
  pageSize?: number;
  cliente_id?: number;
  projeto_id?: number;
  ativo_id?: number;
  fabricante_id?: number;
  tecnologia_id?: number;
  tipo_ativo_id?: number;
  status?: string;
  /** Bloco B11 (ABI-13): Contratos de um tipo (CONTRATO no Contrato do ciclo; ADITIVO no campo Aditivo). */
  tipo?: string;
  /** Bloco B11 (ABI-13): os Aditivos do Contrato escolhido. */
  contrato_pai_id?: number;
}

function buildParams(p: LookupParams): Record<string, any> {
  const out: Record<string, any> = {};
  if (p.search)        out.search        = p.search;
  if (p.pageSize)      out.pageSize      = p.pageSize;
  if (p.cliente_id)    out.cliente_id    = p.cliente_id;
  if (p.projeto_id)    out.projeto_id    = p.projeto_id;
  if (p.ativo_id)      out.ativo_id      = p.ativo_id;
  if (p.fabricante_id) out.fabricante_id = p.fabricante_id;
  if (p.tecnologia_id) out.tecnologia_id = p.tecnologia_id;
  if (p.tipo_ativo_id) out.tipo_ativo_id = p.tipo_ativo_id;
  if (p.status)        out.status        = p.status;
  if (p.tipo)          out.tipo          = p.tipo;
  if (p.contrato_pai_id) out.contrato_pai_id = p.contrato_pai_id;
  return out;
}

/** Loja (Cliente) do ciclo (bloco B08 — AJ-BI-01): Código de Terceiros, Nome Fantasia, Razão Social, cidade, UF e situação. */
export interface LojaCicloMeta {
  codigo_terceiros: string | null;
  nome_fantasia: string | null;
  razao_social: string;
  cidade: string | null;
  uf: string | null;
  status: string;
}

export interface LojasCicloParams {
  projeto_id?: number;
  contrato_id?: number;
  /** Data efetiva da operação (AAAA-MM-DD); sem ela, a do dia. */
  data?: string;
  search?: string;
  pageSize?: number;
  /** Só a loja já gravada no ciclo (para o rótulo). */
  id?: number;
}

export const lookupService = {
  /**
   * Lojas do formulário do ciclo (AJ-BI-01): os Clientes Ativos com Vínculo de Cliente vigente na data, no Projeto, sem Contrato ou com o Contrato;
   * busca pelo Código de Terceiros, Nome Fantasia ou cidade. Rótulo "código — Nome Fantasia — cidade".
   */
  lojasCiclo: (p: LojasCicloParams) => {
    const params: Record<string, string | number> = {};
    if (p.projeto_id) params.projeto_id = p.projeto_id;
    if (p.contrato_id) params.contrato_id = p.contrato_id;
    if (p.data) params.data = p.data;
    if (p.search) params.search = p.search;
    if (p.pageSize) params.pageSize = p.pageSize;
    if (p.id) params.id = p.id;
    return api.get<{ success: boolean; data: (LookupOption & { meta: LojaCicloMeta })[] }>('/v1/lookups/lojas-ciclo', { params });
  },
  ativos:              (p: LookupParams = {}) => api.get<{ success: boolean; data: LookupOption[] }>('/v1/lookups/ativos',               { params: buildParams(p) }),
  clientes:            (p: LookupParams = {}) => api.get<{ success: boolean; data: LookupOption[] }>('/v1/lookups/clientes',             { params: buildParams(p) }),
  projetos:            (p: LookupParams = {}) => api.get<{ success: boolean; data: LookupOption[] }>('/v1/lookups/projetos',             { params: buildParams(p) }),
  contratos:           (p: LookupParams = {}) => api.get<{ success: boolean; data: LookupOption[] }>('/v1/lookups/contratos',            { params: buildParams(p) }),
  modelosAtivo:        (p: LookupParams = {}) => api.get<{ success: boolean; data: LookupOption[] }>('/v1/lookups/modelos-ativo',        { params: buildParams(p) }),
  fabricantes:         (p: LookupParams = {}) => api.get<{ success: boolean; data: LookupOption[] }>('/v1/lookups/fabricantes',          { params: buildParams(p) }),
  tecnologias:         (p: LookupParams = {}) => api.get<{ success: boolean; data: LookupOption[] }>('/v1/lookups/tecnologias',          { params: buildParams(p) }),
  tiposAtivo:          (p: LookupParams = {}) => api.get<{ success: boolean; data: LookupOption[] }>('/v1/lookups/tipos-ativo',          { params: buildParams(p) }),
  areas:               (p: LookupParams = {}) => api.get<{ success: boolean; data: LookupOption[] }>('/v1/lookups/areas',                { params: buildParams(p) }),
  cargos:              (p: LookupParams = {}) => api.get<{ success: boolean; data: LookupOption[] }>('/v1/lookups/cargos',               { params: buildParams(p) }),
  departamentos:       (p: LookupParams = {}) => api.get<{ success: boolean; data: LookupOption[] }>('/v1/lookups/departamentos',        { params: buildParams(p) }),
  ciclosSubstituiveis: (p: LookupParams = {}) => api.get<{ success: boolean; data: LookupOption[] }>('/v1/lookups/ciclos-substituiveis', { params: buildParams(p) }),
  filiais:             (p: LookupParams = {}) => api.get<{ success: boolean; data: LookupOption[] }>('/v1/lookups/filiais',             { params: buildParams(p) }),
};
