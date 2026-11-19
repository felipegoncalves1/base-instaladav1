// ─── CicloStatus enum ─────────────────────────────────────────────────────────

export enum CicloStatus {
  PENDENTE               = 'PENDENTE',
  EM_IMPLANTACAO         = 'EM_IMPLANTACAO',
  ATIVO                  = 'ATIVO',
  EM_PROCESSO_DEVOLUCAO  = 'EM_PROCESSO_DEVOLUCAO',
  DEVOLVIDO              = 'DEVOLVIDO',
  CANCELADO              = 'CANCELADO',
  ENCERRADO              = 'ENCERRADO',
  // Legacy — kept for backward compat with existing rows
  INATIVO                = 'INATIVO',
}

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

export const TERMINAL_STATUSES: string[] = [
  CicloStatus.CANCELADO,
  CicloStatus.ENCERRADO,
  // INATIVO is NOT terminal — legacy rows can transition to ENCERRADO
];

export const VALID_CICLO_STATUSES: string[] = Object.values(CicloStatus);
