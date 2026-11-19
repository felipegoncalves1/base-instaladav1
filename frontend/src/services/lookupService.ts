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
  return out;
}

export const lookupService = {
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
