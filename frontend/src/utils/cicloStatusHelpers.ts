// ─── Status labels ────────────────────────────────────────────────────────────

export const CICLO_STATUS_LABELS: Record<string, string> = {
  PENDENTE:               'Pendente',
  EM_IMPLANTACAO:         'Em implantação',
  ATIVO:                  'Ativo',
  EM_PROCESSO_DEVOLUCAO:  'Em processo de devolução',
  DEVOLVIDO:              'Devolvido',
  CANCELADO:              'Cancelado',
  ENCERRADO:              'Encerrado',
  INATIVO:                'Inativo',
};

export function cicloStatusLabel(status: string): string {
  return CICLO_STATUS_LABELS[status] ?? status;
}

// ─── Badge classes (Tailwind) ─────────────────────────────────────────────────

export function cicloStatusBadgeClass(status: string): string {
  switch (status) {
    case 'ATIVO':                 return 'bg-green-100 text-green-700 border border-green-200';
    case 'PENDENTE':              return 'bg-amber-100 text-amber-700 border border-amber-200';
    case 'EM_IMPLANTACAO':        return 'bg-blue-100 text-blue-700 border border-blue-200';
    case 'EM_PROCESSO_DEVOLUCAO': return 'bg-orange-100 text-orange-700 border border-orange-200';
    case 'DEVOLVIDO':             return 'bg-slate-100 text-slate-600 border border-slate-200';
    case 'CANCELADO':             return 'bg-red-100 text-red-700 border border-red-200';
    case 'ENCERRADO':             return 'bg-slate-200 text-slate-700 border border-slate-300';
    case 'INATIVO':               return 'bg-slate-100 text-slate-500 border border-slate-200';
    default:                      return 'bg-slate-100 text-slate-500 border border-slate-200';
  }
}

export function cicloStatusDotColor(status: string): string {
  switch (status) {
    case 'ATIVO':                 return 'bg-green-500';
    case 'PENDENTE':              return 'bg-amber-400';
    case 'EM_IMPLANTACAO':        return 'bg-blue-500';
    case 'EM_PROCESSO_DEVOLUCAO': return 'bg-orange-400';
    case 'DEVOLVIDO':             return 'bg-slate-400';
    case 'CANCELADO':             return 'bg-red-400';
    case 'ENCERRADO':             return 'bg-slate-500';
    case 'INATIVO':               return 'bg-slate-300';
    default:                      return 'bg-slate-300';
  }
}

// ─── Situacao badge ───────────────────────────────────────────────────────────

export function situacaoBadgeClass(situacao: string): string {
  return situacao === 'ATIVO'
    ? 'bg-green-100 text-green-700 border border-green-200'
    : 'bg-slate-100 text-slate-600 border border-slate-200';
}

// ─── Action labels and intent ─────────────────────────────────────────────────

export type TransitionAction = {
  status: string;
  label: string;
  buttonLabel: string;
  variant: 'primary' | 'warning' | 'success' | 'danger' | 'neutral';
  requiresFields: string[];
  description: string;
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
    requiresFields: ['localidade_id'],
    description: 'Ativar o ciclo confirmando que o ativo está instalado e operacional.',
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
  },
  CANCELADO: {
    status: 'CANCELADO',
    label: 'Cancelado',
    buttonLabel: 'Cancelar ciclo',
    variant: 'danger',
    requiresFields: ['motivo'],
    description: 'Cancelar o ciclo. Esta ação é irreversível.',
  },
};

// CANCELADO and ENCERRADO are terminal — INATIVO is legacy (allows ENCERRADO)
export const TERMINAL_STATUSES = ['CANCELADO', 'ENCERRADO'];

export function isTerminal(status: string): boolean {
  return TERMINAL_STATUSES.includes(status);
}

// ─── TransitionTarget type ────────────────────────────────────────────────────

export type TransitionTarget = {
  status: string;
  label: string;
  requires: string[];
  enabled: boolean;
  reason?: string;
};

// ─── Local (frontend-side) next transitions ───────────────────────────────────
// Forward-only: any status can advance to any later status in the linear chain.
// Mirrors the backend CicloStateMachine — backend always re-validates on submit.

const FRONT_TRANSITIONS: Record<string, string[]> = {
  PENDENTE:               ['EM_IMPLANTACAO', 'ATIVO', 'EM_PROCESSO_DEVOLUCAO', 'DEVOLVIDO', 'ENCERRADO', 'CANCELADO'],
  EM_IMPLANTACAO:         ['ATIVO', 'EM_PROCESSO_DEVOLUCAO', 'DEVOLVIDO', 'ENCERRADO', 'CANCELADO'],
  ATIVO:                  ['EM_PROCESSO_DEVOLUCAO', 'DEVOLVIDO', 'ENCERRADO', 'CANCELADO'],
  EM_PROCESSO_DEVOLUCAO:  ['DEVOLVIDO', 'ENCERRADO', 'CANCELADO'],
  DEVOLVIDO:              ['ENCERRADO'],
  CANCELADO:              [],
  ENCERRADO:              [],
  INATIVO:                ['ENCERRADO'],
};

export function getLocalNextTransitions(status: string, situacao: string): TransitionTarget[] {
  if (situacao === 'ENCERRADO') return [];
  const targets = FRONT_TRANSITIONS[status] ?? [];
  return targets.map(t => ({
    status: t,
    label:    CICLO_STATUS_LABELS[t] ?? t,
    requires: TRANSITION_ACTIONS[t]?.requiresFields ?? [],
    enabled:  true,
  }));
}



