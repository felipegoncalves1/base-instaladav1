import type { Cliente, ListClientesParams } from '../services/clientesService';

// Cliente (loja) — rótulos e formatos compartilhados (bloco B06 — CLI-01, CLI-03, CLI-08). Fora do service para as telas que dublam o service nos testes.

export const CLIENTE_ORIGEM_LABEL: Record<string, string> = { INTERNO: 'Interno', INTEGRACAO: 'Integração' };

export const CLIENTE_TIPOS = ['MATRIZ', 'FILIAL', 'CD', 'LOJA', 'ESCRITORIO', 'UNIDADE', 'OUTRO'] as const;

export const CLIENTE_TIPO_LABEL: Record<string, string> = {
  MATRIZ: 'Matriz', FILIAL: 'Filial', CD: 'CD', LOJA: 'Loja', ESCRITORIO: 'Escritório', UNIDADE: 'Unidade', OUTRO: 'Outro',
};

/** Parâmetros da lista (e da exportação), só os informados. */
export function clienteQueryParams(params: ListClientesParams): Record<string, string | number> {
  const p: Record<string, string | number> = {};
  if (params.page !== undefined) p.page = params.page;
  if (params.pageSize !== undefined) p.pageSize = params.pageSize;
  if (params.search) p.search = params.search;
  if (params.status) p.status = params.status;
  if (params.cnpj) p.cnpj = params.cnpj;
  if (params.codigo_terceiros) p.codigo_terceiros = params.codigo_terceiros;
  if (params.projeto_id) p.projeto_id = params.projeto_id;
  if (params.contrato_id) p.contrato_id = params.contrato_id;
  if (params.uf) p.uf = params.uf;
  if (params.rede) p.rede = params.rede;
  if (params.sem_codigo_terceiros) p.sem_codigo_terceiros = 'true';
  if (params.sort) p.sort = params.sort;
  if (params.order) p.order = params.order;
  return p;
}

/** A loja (Cliente) do ciclo (AJ-BI-01): "código — Nome Fantasia (ou Razão Social)", com a cidade/UF quando pedida. */
export function lojaTexto(
  l: { codigo_terceiros?: string | null; nome_fantasia?: string | null; razao_social?: string | null; cidade?: string | null; uf?: string | null },
  comCidade = false,
): string | null {
  const nome = l.nome_fantasia || l.razao_social || null;
  const cidade = comCidade ? [l.cidade, l.uf].filter(Boolean).join('/') : '';
  const partes = [l.codigo_terceiros, nome, cidade].filter(Boolean);
  return partes.length > 0 ? partes.join(' — ') : null;
}

/** Rótulo do cliente nos seletores (CLI-01: o Código de Terceiros aparece nos seletores de cliente). */
export function clienteLabel(c: { razao_social: string; codigo_terceiros?: string | null }): string {
  return c.codigo_terceiros ? `${c.razao_social} (${c.codigo_terceiros})` : c.razao_social;
}

/** "Rua das Flores, 100 - Sala 2"; o cliente anterior à CLI-01, só o endereço numa linha só. */
export function clienteLogradouro(c: Pick<Cliente, 'endereco' | 'numero' | 'complemento'>): string {
  if (!c.numero) return c.endereco;
  return `${c.endereco}, ${c.numero}${c.complemento ? ` - ${c.complemento}` : ''}`;
}

