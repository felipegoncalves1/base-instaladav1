import api from './api';

// ─── Catálogo de Equipamentos (bloco B05 — CAT-01 a CAT-05) ──────────────────
// Fabricante, Tecnologia de Equipamento e Tipo de Ativo (nome único pela forma
// normalizada, inativação/reativação com justificativa, sem exclusão), Modelo
// (Part Number e Código do Produto únicos), a réplica entre empresas e o
// relatório de verificação da conversão do catálogo atual.

export interface ListParams {
  page?: number;
  pageSize?: number;
  search?: string;
  status?: string;
  sort?: string;
}

export interface ListModelosParams extends ListParams {
  fabricante_id?: number;
  tecnologia_id?: number;
  tipo_ativo_id?: number;
}

export type CadastroStatus = 'ATIVO' | 'INATIVO';

export interface SimpleItem {
  id: number;
  business_unit_id: number;
  nome: string;
  codigo_terceiros?: string | null;
  status: CadastroStatus;
  created_at: string;
  updated_at: string;
}

export interface ModeloAtivo {
  id: number;
  business_unit_id: number;
  fabricante_id: number;
  fabricante_nome: string;
  fabricante_codigo_terceiros?: string | null;
  fabricante_status?: CadastroStatus | null;
  tecnologia_id?: number | null;
  tecnologia_nome?: string | null;
  tecnologia_codigo_terceiros?: string | null;
  tecnologia_status?: CadastroStatus | null;
  tipo_ativo_id: number;
  tipo_ativo_nome: string;
  tipo_ativo_codigo_terceiros?: string | null;
  tipo_ativo_status?: CadastroStatus | null;
  nome: string;
  part_number?: string | null;
  /** Código do Produto (CAT-02): o antigo Código de Terceiros do Modelo. */
  codigo_produto?: string | null;
  descricao: string | null;
  status: CadastroStatus;
  created_at: string;
  updated_at: string;
}

/** O que trava a edição do Modelo (nulo = editável), com o motivo. */
export interface ModeloTravas {
  part_number: string | null;
  codigo_produto: string | null;
  relacoes: string | null;
}

export interface ModeloAtivoDetalhe extends ModeloAtivo {
  em_uso: boolean;
  travas: ModeloTravas;
}

export interface ListResult<T> {
  data: T[];
  total: number;
  page: number;
  pageSize: number;
}

/** Empresa de destino da réplica (CAT-03): habilitada ou desabilitada com o motivo. */
export interface ReplicaDestino {
  business_unit_id: number;
  codigo: string;
  nome: string;
  habilitada: boolean;
  motivo: string | null;
}

export type ReplicaResultadoTipo = 'criado' | 'impedido' | 'nao_permitido' | 'negado' | 'falha';

/** Resultado da réplica numa empresa. */
export interface ReplicaResultado {
  business_unit_id: number;
  codigo: string | null;
  nome: string | null;
  resultado: ReplicaResultadoTipo;
  motivo: string | null;
  id: number | null;
  criados: string[];
}

/** Outra empresa com o mesmo cadastro ("Empresas com este cadastro"). */
export interface EmpresaComCadastro {
  business_unit_id: number;
  codigo: string;
  nome: string;
}

/** Prévia da réplica do Modelo numa empresa (CAT-04). */
export interface ModeloReplicaPrevia {
  business_unit_id: number;
  codigo: string;
  nome: string;
  disponivel: boolean;
  impedimentos: string[];
  cria: string[];
}

export type CatalogoCadastro = 'fabricantes' | 'tecnologias' | 'tipos_ativo' | 'modelos_ativo';

/** Item do relatório de verificação da conversão (CAT-05). */
export interface CatalogoConversaoItem {
  cadastro: CatalogoCadastro;
  id: number;
  business_unit_id: number;
  empresa_codigo: string | null;
  nome: string;
  part_number: string | null;
  codigo_produto: string | null;
  status: CadastroStatus;
  excluido: boolean;
  motivos: string[];
  descricao_motivos: string[];
}

export interface CatalogoConversaoRelatorio {
  conversao_executada: boolean;
  conversao_executada_em: string | null;
  a_converter: number;
  permanecem_excluidos: number;
  pendencias: CatalogoConversaoItem[];
  casos: CatalogoConversaoItem[];
}

export interface CatalogoConversaoResultado {
  cadastros_convertidos: number;
  permaneceram_excluidos: number;
  executada_em: string;
}

type Envelope<T> = { success: boolean; data: T };

function buildParams(params: ListParams): Record<string, string> {
  const q: Record<string, string> = {};
  if (params.page !== undefined) q.page = String(params.page);
  if (params.pageSize !== undefined) q.pageSize = String(params.pageSize);
  if (params.search) q.search = params.search;
  if (params.status) q.status = params.status;
  if (params.sort) q.sort = params.sort;
  return q;
}

export interface SimpleCreatePayload {
  nome: string;
  codigo_terceiros?: string | null;
  /** "Replicar também para" (CAT-03): as empresas de destino marcadas. */
  replicar_para?: number[];
}

/** Os três cadastros simples usam as mesmas rotas, cada um no seu caminho. */
function simpleService(path: 'fabricantes' | 'tecnologias' | 'tipos-ativo') {
  const base = `/v1/cadastros/${path}`;
  return {
    list: (params: ListParams = {}) => api.get<Envelope<ListResult<SimpleItem>>>(base, { params: buildParams(params) }),
    getById: (id: number) => api.get<Envelope<SimpleItem>>(`${base}/${id}`),
    create: (payload: SimpleCreatePayload) =>
      api.post<Envelope<{ id: number; replica?: ReplicaResultado[] }>>(base, payload),
    update: (id: number, payload: { nome?: string; codigo_terceiros?: string | null }) => api.patch<Envelope<SimpleItem>>(`${base}/${id}`, payload),
    inativar: (id: number, justificativa: string) => api.post<Envelope<SimpleItem>>(`${base}/${id}/inativar`, { justificativa }),
    reativar: (id: number, justificativa: string) => api.post<Envelope<SimpleItem>>(`${base}/${id}/reativar`, { justificativa }),
    empresas: (id: number) => api.get<Envelope<EmpresaComCadastro[]>>(`${base}/${id}/empresas`),
    destinos: (id: number) => api.get<Envelope<ReplicaDestino[]>>(`${base}/${id}/replica/destinos`),
    destinosPorNome: (nome: string) => api.get<Envelope<ReplicaDestino[]>>(`${base}/replica/destinos`, { params: { nome } }),
    replicar: (id: number, empresas: number[]) => api.post<Envelope<ReplicaResultado[]>>(`${base}/${id}/replicar`, { empresas }),
  };
}

export const fabricantesService = simpleService('fabricantes');
export const tecnologiasService = simpleService('tecnologias');
export const tiposAtivoService = simpleService('tipos-ativo');

export type SimpleCadastroService = ReturnType<typeof simpleService>;

// ─── Modelos de Ativo ─────────────────────────────────────────────────────────

export interface CreateModeloPayload {
  fabricante_id: number;
  tecnologia_id: number;
  tipo_ativo_id: number;
  nome: string;
  part_number: string;
  codigo_produto: string;
  descricao?: string | null;
}

export interface UpdateModeloPayload {
  fabricante_id?: number;
  tecnologia_id?: number | null;
  tipo_ativo_id?: number;
  nome?: string;
  part_number?: string | null;
  codigo_produto?: string | null;
  descricao?: string | null;
}

export const modelosAtivoService = {
  list: (params: ListModelosParams = {}) => {
    const q: Record<string, string> = buildParams(params);
    if (params.fabricante_id !== undefined) q.fabricante_id = String(params.fabricante_id);
    if (params.tecnologia_id !== undefined) q.tecnologia_id = String(params.tecnologia_id);
    if (params.tipo_ativo_id !== undefined) q.tipo_ativo_id = String(params.tipo_ativo_id);
    return api.get<Envelope<ListResult<ModeloAtivo>>>('/v1/cadastros/modelos-ativo', { params: q });
  },

  getById: (id: number) => api.get<Envelope<ModeloAtivoDetalhe>>(`/v1/cadastros/modelos-ativo/${id}`),

  create: (payload: CreateModeloPayload) => api.post<Envelope<{ id: number }>>('/v1/cadastros/modelos-ativo', payload),

  update: (id: number, payload: UpdateModeloPayload) => api.patch<{ success: boolean }>(`/v1/cadastros/modelos-ativo/${id}`, payload),

  inativar: (id: number, justificativa: string) => api.post<Envelope<ModeloAtivoDetalhe>>(`/v1/cadastros/modelos-ativo/${id}/inativar`, { justificativa }),

  reativar: (id: number, justificativa: string) => api.post<Envelope<ModeloAtivoDetalhe>>(`/v1/cadastros/modelos-ativo/${id}/reativar`, { justificativa }),

  previaReplica: (id: number) => api.get<Envelope<ModeloReplicaPrevia[]>>(`/v1/cadastros/modelos-ativo/${id}/replica/previa`),

  replicar: (id: number, empresas: number[], confirmarDependencias: boolean) =>
    api.post<Envelope<ReplicaResultado[]>>(`/v1/cadastros/modelos-ativo/${id}/replicar`, { empresas, confirmar_dependencias: confirmarDependencias }),

  /** Relatório de verificação do catálogo da empresa ativa (CAT-05; permissão modelos_ativo consultar). */
  relatorioConversao: () => api.get<Envelope<CatalogoConversaoRelatorio>>('/v1/cadastros/modelos-ativo/relatorio-conversao'),
};

// ─── Conversão do catálogo (CAT-05) — todas as empresas, administrador global ──

export const catalogoConversaoService = {
  relatorio: () => api.get<Envelope<CatalogoConversaoRelatorio>>('/v1/cadastros/conversao'),
  converter: () => api.post<Envelope<CatalogoConversaoResultado>>('/v1/cadastros/conversao'),
};
