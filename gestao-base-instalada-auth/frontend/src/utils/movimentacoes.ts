import type { Ciclo, MotivoMovimentacao } from '../services/baseInstaladaService';

// Bloco B12 (ABI-08, ABI-09, ABI-17): as movimentações do ciclo com dois ciclos numa só
// operação. As regras são as do servidor; aqui, só o que a tela oferece a partir do status
// e dos ciclos do mesmo Ativo (o destino da Troca de Endereço é do mesmo Ativo).

/** Rótulos do motivo da movimentação do ciclo novo (bloco B12). */
export const MOTIVO_MOVIMENTACAO_LABELS: Record<MotivoMovimentacao, string> = {
  TROCA_ENDERECO: 'Troca de Endereço',
  DEVOLUCAO_CICLO_NOVO: 'Devolução com ciclo novo',
  MUDANCA_CONTRATO: 'Mudança de Contrato',
  MUDANCA_PROJETO: 'Mudança de Projeto',
};

export type AcaoMovimentacao =
  | 'troca-endereco'
  | 'mudar-vinculo'
  | 'troca-tecnica'
  | 'concluir-troca'
  | 'desistir-troca'
  | 'converter-devolucao';

export const ACAO_MOVIMENTACAO_LABELS: Record<AcaoMovimentacao, string> = {
  'troca-endereco': 'Troca de Endereço',
  'mudar-vinculo': 'Mudar Contrato ou Projeto',
  'troca-tecnica': 'Troca técnica',
  'concluir-troca': 'Concluir Troca de Endereço',
  'desistir-troca': 'Desistir da Troca de Endereço',
  'converter-devolucao': 'Converter em devolução',
};

export interface PermissaoMovimentacao {
  canCreate: boolean;
  canUpdate: boolean;
}

/** O destino (não Cancelado) da Troca de Endereço que tem a origem informada. */
export function destinoDaTroca(origem: Ciclo, ciclos: Ciclo[]): Ciclo | null {
  return ciclos
    .filter(c => c.ciclo_origem_id === origem.id && c.motivo_movimentacao === 'TROCA_ENDERECO' && c.status !== 'CANCELADO')
    .sort((a, b) => b.id - a.id)[0] ?? null;
}

/**
 * O ciclo é o destino de uma Troca de Endereço ainda não efetivada (D-005, Q-021 c)? Só passa a
 * Em implantação e a Ativo — o encerramento e o cancelamento ficam para a conclusão ou a desistência.
 */
export function destinoNaoEfetivado(ciclo: Ciclo, ciclos: Ciclo[]): boolean {
  if (ciclo.motivo_movimentacao !== 'TROCA_ENDERECO' || !ciclo.ciclo_origem_id) return false;
  if (ciclo.status !== 'PENDENTE' && ciclo.status !== 'EM_IMPLANTACAO') return false;
  return ciclos.some(c => c.id === ciclo.ciclo_origem_id && c.status === 'EM_MOVIMENTACAO');
}

/** As movimentações que a tela oferece para o ciclo, com as permissões de base_instalada. */
export function acoesDeMovimentacao(ciclo: Ciclo, ciclos: Ciclo[], perm: PermissaoMovimentacao): AcaoMovimentacao[] {
  const acoes: AcaoMovimentacao[] = [];
  if (ciclo.status === 'ATIVO') {
    if (perm.canUpdate) acoes.push('troca-endereco', 'mudar-vinculo');
    // ABI-17: a troca técnica cria o ciclo novo (incluir) e passa o substituído a Em processo de devolução (alterar).
    if (perm.canCreate && perm.canUpdate) acoes.push('troca-tecnica');
    return acoes;
  }
  if (!perm.canUpdate) return acoes;
  if (ciclo.status === 'EM_MOVIMENTACAO') {
    const destino = destinoDaTroca(ciclo, ciclos);
    if (destino?.status === 'ATIVO') acoes.push('concluir-troca');
    else if (destino) acoes.push('desistir-troca');
    acoes.push('converter-devolucao');
    return acoes;
  }
  if (destinoNaoEfetivado(ciclo, ciclos)) acoes.push('desistir-troca');
  return acoes;
}

/** "Troca de Endereço: destino ativo — encerre o ciclo de origem" (a origem Em movimentação com o destino Ativo). */
export function avisoDaTroca(ciclos: Ciclo[]): { origem: Ciclo; destino: Ciclo } | null {
  for (const origem of ciclos.filter(c => c.status === 'EM_MOVIMENTACAO')) {
    const destino = destinoDaTroca(origem, ciclos);
    if (destino?.status === 'ATIVO') return { origem, destino };
  }
  return null;
}

export const AVISO_DESTINO_ATIVO = 'Troca de Endereço: destino ativo — encerre o ciclo de origem';
