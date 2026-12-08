// ─── Ciclo da Base Instalada: rótulos, cores e transições ─────────────────────
// Fonte da verdade das regras: a máquina de estados do .NET
// (backend-dotnet/src/Techub.BaseInstalada.Domain/Ciclos/CicloStateMachine.cs — bloco B11,
// ABI-07: a tabela de transições do OE). Rótulos e tons vêm do registro único de
// status (./statusRegistry) — os mesmos usados pelo <StatusBadge domain="ciclo">.

import { STATUS_REGISTRY, TONE_CLASSES, getStatus } from './statusRegistry';

// ─── Status labels ────────────────────────────────────────────────────────────

export const CICLO_STATUS_LABELS: Record<string, string> = Object.fromEntries(
  Object.entries(STATUS_REGISTRY.ciclo).map(([code, def]) => [code, def.label]),
);

export function cicloStatusLabel(status: string): string {
  return CICLO_STATUS_LABELS[status] ?? status;
}

// ─── Badge classes (Tailwind) ─────────────────────────────────────────────────
// Mesmas cores do <StatusBadge domain="ciclo" />. Prefira o componente.

export function cicloStatusBadgeClass(status: string): string {
  return TONE_CLASSES[getStatus('ciclo', status).tone].badge;
}

export function cicloStatusDotColor(status: string): string {
  return TONE_CLASSES[getStatus('ciclo', status).tone].dot;
}

// ─── Situacao badge ───────────────────────────────────────────────────────────

export function situacaoBadgeClass(situacao: string): string {
  return TONE_CLASSES[getStatus('situacao', situacao).tone].badge;
}

// ─── Action labels and intent ─────────────────────────────────────────────────

export type TransitionAction = {
  status: string;
  label: string;
  buttonLabel: string;
  variant: 'primary' | 'warning' | 'success' | 'danger' | 'neutral';
  requiresFields: string[];
  description: string;
  /**
   * Ação definitiva (D-13): na barra de ações usa botão neutro e o vermelho
   * fica só no diálogo de confirmação (D-09).
   */
  final?: boolean;
};

export const TRANSITION_ACTIONS: Record<string, TransitionAction> = {
  EM_IMPLANTACAO: {
    status: 'EM_IMPLANTACAO',
    label: 'Em implantação',
    buttonLabel: 'Iniciar implantação',
    variant: 'primary',
    requiresFields: [],
    description: 'Marcar o ciclo como em processo de implantação.',
  },
  ATIVO: {
    status: 'ATIVO',
    label: 'Ativo',
    buttonLabel: 'Ativar ciclo',
    variant: 'success',
    // Bloco B11 (ABI-10): a Data de Implantação é informada (sem assumir a de hoje); loja, Contrato e série são conferidos pelo servidor.
    requiresFields: ['data_evento'],
    description: 'Ativar o ciclo confirmando que o ativo está instalado e operacional — informe a Data de Implantação.',
  },
  EM_PROCESSO_DEVOLUCAO: {
    status: 'EM_PROCESSO_DEVOLUCAO',
    label: 'Em processo de devolução',
    buttonLabel: 'Solicitar devolução',
    variant: 'warning',
    requiresFields: ['motivo'],
    description: 'Solicitar a devolução do ativo — informe data e motivo.',
  },
  DEVOLVIDO: {
    status: 'DEVOLVIDO',
    label: 'Devolvido',
    buttonLabel: 'Confirmar devolução',
    variant: 'warning',
    requiresFields: ['motivo', 'nf_devolucao_numero', 'nf_devolucao_xml'],
    description: 'Confirmar que o ativo foi fisicamente devolvido — informe NF de Devolução e XML.',
  },
  ENCERRADO: {
    status: 'ENCERRADO',
    label: 'Encerrado',
    buttonLabel: 'Encerrar ciclo',
    variant: 'neutral',
    requiresFields: ['motivo'],
    description: 'Encerrar definitivamente o ciclo.',
    final: true,
  },
  CANCELADO: {
    status: 'CANCELADO',
    label: 'Cancelado',
    buttonLabel: 'Cancelar ciclo',
    variant: 'danger',
    requiresFields: ['motivo'],
    description: 'Cancelar o ciclo. Esta ação é irreversível.',
    final: true,
  },
};

// CANCELADO e ENCERRADO são finais (igual ao backend). O legado INATIVO saiu da
// máquina de estados (bloco B11, ABI-07): a migration o converteu em Encerrado.
export const TERMINAL_STATUSES = ['CANCELADO', 'ENCERRADO'];

export function isTerminal(status: string): boolean {
  return TERMINAL_STATUSES.includes(status);
}

/** Status de onde o encerramento é permitido (ABI-07): Pendente, Em implantação, Ativo, Em processo de devolução e Devolvido. */
export const ENCERRAVEIS = ['PENDENTE', 'EM_IMPLANTACAO', 'ATIVO', 'EM_PROCESSO_DEVOLUCAO', 'DEVOLVIDO'];

/** O ciclo pode ser encerrado (passagem para Encerrado)? Em movimentação, só pela conclusão da Troca de Endereço. */
export const podeEncerrar = (status: string) => ENCERRAVEIS.includes(status);

/** O ciclo pode ser cancelado (ABI-07: só em Pendente e Em implantação; depois de Ativo, ele é encerrado)? */
export const podeCancelar = (status: string) => status === 'PENDENTE' || status === 'EM_IMPLANTACAO';

// ─── TransitionTarget type ────────────────────────────────────────────────────

export type TransitionTarget = {
  status: string;
  label: string;
  requires: string[];
  enabled: boolean;
  reason?: string;
};

// ─── Local (frontend-side) next transitions ───────────────────────────────────
// Bloco B11 (ABI-07): a tabela do OE. As passagens de e para Em movimentação são
// só da Troca de Endereço (ABI-08) e não aparecem aqui; Em processo de devolução →
// Ativo é só do sistema (desistência da troca técnica). Ativo e Em processo de
// devolução não são mais cancelados (depois de Ativo, o ciclo é encerrado). O
// servidor confere de novo na gravação.

const FRONT_TRANSITIONS: Record<string, string[]> = {
  PENDENTE:               ['EM_IMPLANTACAO', 'ATIVO', 'EM_PROCESSO_DEVOLUCAO', 'DEVOLVIDO', 'ENCERRADO', 'CANCELADO'],
  EM_IMPLANTACAO:         ['ATIVO', 'EM_PROCESSO_DEVOLUCAO', 'DEVOLVIDO', 'ENCERRADO', 'CANCELADO'],
  ATIVO:                  ['EM_PROCESSO_DEVOLUCAO', 'DEVOLVIDO', 'ENCERRADO'],
  EM_MOVIMENTACAO:        [],
  EM_PROCESSO_DEVOLUCAO:  ['DEVOLVIDO', 'ENCERRADO'],
  DEVOLVIDO:              ['ENCERRADO'],
  CANCELADO:              [],
  ENCERRADO:              [],
};

/**
 * Próximas passagens a partir do status. O cancelamento exige `base_instalada` excluir (ABI-07): sem a permissão
 * (`canDelete` falso), ele não é oferecido.
 */
export function getLocalNextTransitions(status: string, situacao: string, canDelete = true): TransitionTarget[] {
  if (situacao === 'ENCERRADO') return [];
  const targets = (FRONT_TRANSITIONS[status] ?? []).filter(t => canDelete || t !== 'CANCELADO');
  return targets.map(t => ({
    status: t,
    label:    CICLO_STATUS_LABELS[t] ?? t,
    requires: TRANSITION_ACTIONS[t]?.requiresFields ?? [],
    enabled:  true,
  }));
}
