import type { ListVinculosParams, VinculoOpcaoCliente } from '../services/vinculosClientesService';

// Vínculo de Cliente — formatos compartilhados (bloco B07 — CLI-04, CLI-05). Fora do service para as telas que dublam o service nos testes.

/** Parâmetros da lista, só os informados. */
export function vinculoQueryParams(params: ListVinculosParams): Record<string, string | number> {
  const p: Record<string, string | number> = {};
  if (params.page !== undefined) p.page = params.page;
  if (params.pageSize !== undefined) p.pageSize = params.pageSize;
  if (params.cliente_id) p.cliente_id = params.cliente_id;
  if (params.busca) p.busca = params.busca;
  if (params.cliente) p.cliente = params.cliente;
  if (params.projeto_id) p.projeto_id = params.projeto_id;
  if (params.contrato_id) p.contrato_id = params.contrato_id;
  if (params.status) p.status = params.status;
  if (params.periodo_inicio) p.periodo_inicio = params.periodo_inicio;
  if (params.periodo_fim) p.periodo_fim = params.periodo_fim;
  if (params.sort) p.sort = params.sort;
  if (params.order) p.order = params.order;
  return p;
}

/** "Razão Social (Nome Fantasia)" — o Nome Fantasia só quando houver. */
export function lojaNome(razaoSocial: string, nomeFantasia?: string | null): string {
  return nomeFantasia ? `${razaoSocial} (${nomeFantasia})` : razaoSocial;
}

/** Etiqueta do filtro pelo cliente (CLI-04): "Razão Social (Nome Fantasia) — endereço". */
export function etiquetaCliente(c: Pick<VinculoOpcaoCliente, 'razao_social' | 'nome_fantasia' | 'endereco'>): string {
  return `${lojaNome(c.razao_social, c.nome_fantasia)} — ${c.endereco}`;
}
