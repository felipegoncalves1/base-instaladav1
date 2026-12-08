import api from './api';
import { clienteQueryParams } from '../utils/clientes';

// Cliente (loja) no modelo do Novo OE (bloco B06 — CLI-01, CLI-02, CLI-03, CLI-08; bloco B07 — CLI-06, inativação e reativação; bloco B08 —
// CLI-07, conversão das Localidades). `endereco` é o Endereço (logradouro); o cliente anterior à CLI-01 tem ali o endereço numa linha só, sem número,
// bairro, cidade, UF e CEP.

export type ClienteOrigem = 'INTERNO' | 'INTEGRACAO';

export interface Cliente {
  id: number;
  business_unit_id: number;
  razao_social: string;
  nome_fantasia?: string | null;
  cnpj: string;
  endereco: string;
  numero?: string | null;
  complemento?: string | null;
  bairro?: string | null;
  cidade?: string | null;
  uf?: string | null;
  cep?: string | null;
  codigo_terceiros?: string | null;
  status: string;
  origem?: ClienteOrigem | string;
  /** Avisos do cadastro (CLI-07): "Endereço a completar" e "Código de Terceiros obrigatório". */
  avisos?: string[];
  created_at: string;
  updated_at: string;
}

/** Vínculo de Cliente no detalhe (CLI-03 com a CLI-04): vigência "AAAA-MM-DD", situação e a marca "Encerrado antes do início". */
export interface ClienteVinculo {
  id: number;
  projeto_id: number;
  codigo_projeto: string;
  nome_projeto: string;
  contrato_id: number | null;
  numero_contrato: string | null;
  vigencia_inicial: string;
  vigencia_final: string | null;
  status: string;
  encerrado_antes_do_inicio: boolean;
}

/** Ciclo da loja no detalhe (CLI-03). */
export interface ClienteCiclo {
  id: number;
  ciclo_codigo: string;
  ativo_id: number;
  numero_serie: string | null;
  ativo_descricao: string | null;
  status: string;
  projeto_id: number | null;
  codigo_projeto: string | null;
}

export interface ClienteDetalhe extends Cliente {
  tipo: string | null;
  responsavel_nome: string | null;
  responsavel_email: string | null;
  responsavel_telefone: string | null;
  codigo_terceiros_bloqueado: boolean;
  motivo_codigo_terceiros_bloqueado: string | null;
  /** O usuário consulta Vínculos de Clientes (`vinculos_clientes`): sem a ação, os vínculos não vêm. */
  vinculos_visiveis: boolean;
  vinculos: ClienteVinculo[];
  ciclos: ClienteCiclo[];
  ciclos_total: number;
  /** CLI-07: o código da loja na planilha (a loja convertida sem Código de Terceiros), a Localidade de origem e a observação da conversão. */
  codigo_loja_planilha?: string | null;
  localidade_origem_id?: number | null;
  observacao?: string | null;
  version?: number;
}

/** Campos do formulário (CLI-01): sem Empresa, Projetos, Contratos, Situação nem Origem. */
export interface ClientePayload {
  razao_social: string;
  nome_fantasia: string | null;
  cnpj: string;
  endereco: string;
  numero: string;
  complemento: string | null;
  bairro: string;
  cidade: string;
  uf: string;
  cep: string;
  codigo_terceiros: string;
  tipo: string | null;
  responsavel_nome: string | null;
  responsavel_email: string | null;
  responsavel_telefone: string | null;
}

export type CreateClientePayload = ClientePayload;

export type UpdateClientePayload = Partial<ClientePayload> & { version?: number };

export interface ListClientesParams {
  page?: number;
  pageSize?: number;
  search?: string;
  status?: string;
  cnpj?: string;
  codigo_terceiros?: string;
  projeto_id?: number;
  contrato_id?: number;
  uf?: string;
  rede?: string;
  /** CLI-07: só os clientes sem Código de Terceiros (as lojas convertidas pendentes). */
  sem_codigo_terceiros?: boolean;
  sort?: string;
  order?: 'asc' | 'desc';
}

export const clientesService = {
  list: (params: ListClientesParams = {}) => api.get('/v1/clientes', { params: clienteQueryParams(params) }),
  getById: (id: number) => api.get(`/v1/clientes/${id}`),
  create: (payload: CreateClientePayload) => api.post('/v1/clientes', payload),
  update: (id: number, payload: UpdateClientePayload) => api.put(`/v1/clientes/${id}`, payload),
  /** CLI-06: a situação muda só por estas ações, com justificativa (a antiga exclusão saiu). */
  inativar: (id: number, justificativa: string, version?: number) =>
    api.post(`/v1/clientes/${id}/inativar`, { justificativa, ...(version !== undefined ? { version } : {}) }),
  reativar: (id: number, justificativa: string, version?: number) =>
    api.post(`/v1/clientes/${id}/reativar`, { justificativa, ...(version !== undefined ? { version } : {}) }),
  // As ligações antigas com Projetos e Contratos saíram (CLI-07/AJ-BI-01): a loja se liga ao Projeto pelo Vínculo de Cliente.
};

// ─── Conversão das Localidades e dos vínculos atuais (bloco B08 — CLI-07), só do administrador global ──────────────

export interface LocalidadeConversaoItem {
  /** `localidade`, `cliente`, `cliente_projetos` ou `cliente_contratos`. */
  origem: string;
  id: number;
  business_unit_id: number;
  empresa_codigo: string | null;
  descricao: string | null;
  codigo_localidade: string | null;
  codigo_terceiros: string | null;
  loja: string | null;
  projeto: string | null;
  contrato: string | null;
  motivo: string;
  descricao_motivo: string;
}

export interface LocalidadeConversaoResumo {
  clientes_a_criar: number;
  clientes_pai_a_inativar: number;
  codigos_a_completar: number;
  ciclos_a_repontar: number;
  vinculos_a_criar: number;
  vinculos_juntados: number;
}

export interface LocalidadeConversaoRelatorio {
  conversao_executada: boolean;
  conversao_executada_em: string | null;
  resumo: LocalidadeConversaoResumo;
  impedimentos: LocalidadeConversaoItem[];
  pendencias: LocalidadeConversaoItem[];
}

export interface LocalidadeConversaoResultado {
  clientes_criados: number;
  clientes_pai_inativados: number;
  codigos_completados: number;
  ciclos_repontados: number;
  vinculos_criados: number;
  vinculos_juntados: number;
  executada_em: string;
}

interface Envelope<T> { success: boolean; data: T; message?: string }

export const localidadeConversaoService = {
  relatorio: () => api.get<Envelope<LocalidadeConversaoRelatorio>>('/v1/clientes/conversao-localidades'),
  converter: () => api.post<Envelope<LocalidadeConversaoResultado>>('/v1/clientes/conversao-localidades'),
};
