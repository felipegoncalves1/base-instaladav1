import { CicloStatus, CICLO_STATUS_LABELS, TERMINAL_STATUSES } from '../types/CicloStatus';
import { nowSaoPauloDateTime, todaySaoPaulo } from '../utils/saoPauloTime';

// ─── Linear status order (for retrocession detection) ────────────────────────
// CANCELADO is a special terminal with no position in the linear chain.

export const CICLO_STATUS_ORDER: Record<string, number> = {
  [CicloStatus.PENDENTE]:              1,
  [CicloStatus.EM_IMPLANTACAO]:        2,
  [CicloStatus.ATIVO]:                 3,
  [CicloStatus.EM_PROCESSO_DEVOLUCAO]: 4,
  [CicloStatus.DEVOLVIDO]:             5,
  [CicloStatus.ENCERRADO]:             6,
};

// ─── Transition map (forward-only; retrocessions are detected by ORDER) ───────
// Any non-terminal status may jump to any later status in the chain.
// CANCELADO is reachable from any pre-terminal status as a special exit.

export const CICLO_TRANSITIONS: Record<string, string[]> = {
  [CicloStatus.PENDENTE]:               [CicloStatus.EM_IMPLANTACAO, CicloStatus.ATIVO, CicloStatus.EM_PROCESSO_DEVOLUCAO, CicloStatus.DEVOLVIDO, CicloStatus.ENCERRADO, CicloStatus.CANCELADO],
  [CicloStatus.EM_IMPLANTACAO]:         [CicloStatus.ATIVO, CicloStatus.EM_PROCESSO_DEVOLUCAO, CicloStatus.DEVOLVIDO, CicloStatus.ENCERRADO, CicloStatus.CANCELADO],
  [CicloStatus.ATIVO]:                  [CicloStatus.EM_PROCESSO_DEVOLUCAO, CicloStatus.DEVOLVIDO, CicloStatus.ENCERRADO, CicloStatus.CANCELADO],
  [CicloStatus.EM_PROCESSO_DEVOLUCAO]:  [CicloStatus.DEVOLVIDO, CicloStatus.ENCERRADO, CicloStatus.CANCELADO],
  [CicloStatus.DEVOLVIDO]:              [CicloStatus.ENCERRADO],
  [CicloStatus.CANCELADO]:              [],
  [CicloStatus.ENCERRADO]:              [],
  // Legacy: allow INATIVO → ENCERRADO for existing rows
  [CicloStatus.INATIVO]:                [CicloStatus.ENCERRADO],
};

// ─── Required fields per target status ───────────────────────────────────────

export interface TransitionRequirements {
  fields: string[];    // DB column names that must be non-null
  labels: string[];    // Human-readable names for frontend
}

export const TRANSITION_REQUIREMENTS: Record<string, TransitionRequirements> = {
  [CicloStatus.ATIVO]: {
    fields: ['ativo_id', 'cliente_id', 'projeto_id', 'localidade_id'],
    labels: ['Ativo', 'Cliente', 'Projeto', 'Localidade'],
  },
  [CicloStatus.EM_IMPLANTACAO]: {
    fields: ['ativo_id', 'cliente_id', 'projeto_id'],
    labels: ['Ativo', 'Cliente', 'Projeto'],
  },
  [CicloStatus.EM_PROCESSO_DEVOLUCAO]: {
    fields: [],
    labels: [],
  },
  [CicloStatus.DEVOLVIDO]: {
    fields: ['nf_devolucao_numero', 'nf_devolucao_xml'],
    labels: ['NF de Devolução (número)', 'XML da NF de Devolução'],
  },
  [CicloStatus.ENCERRADO]: {
    fields: [],
    labels: [],
  },
  [CicloStatus.CANCELADO]: {
    fields: [],
    labels: [],
  },
  [CicloStatus.PENDENTE]: {
    fields: ['ativo_id'],
    labels: ['Ativo'],
  },
};

// ─── ValidationResult ─────────────────────────────────────────────────────────

export interface TransitionValidationResult {
  valid: boolean;
  reason?: string;
}

// ─── CicloStateMachine ────────────────────────────────────────────────────────

export class CicloStateMachine {

  /** Returns allowed next statuses from the current one. */
  static getAllowedTransitions(currentStatus: string): string[] {
    return CICLO_TRANSITIONS[currentStatus] ?? [];
  }

  /** Returns whether the transition from → to is valid in the state map. */
  static canTransition(from: string, to: string): boolean {
    return (CICLO_TRANSITIONS[from] ?? []).includes(to);
  }

  /** Validates a requested transition. Returns { valid, reason }. */
  static validateTransition(
    from: string,
    to: string,
    cicloRow: Record<string, any>,
    extraPayload: Record<string, any> = {}
  ): TransitionValidationResult {
    // Already in target
    if (from === to) return { valid: true };

    // Terminal states cannot transition
    if (TERMINAL_STATUSES.includes(from)) {
      return { valid: false, reason: 'Este ciclo está em estado final e não pode ser alterado.' };
    }

    // Unknown current status
    if (!(from in CICLO_TRANSITIONS)) {
      return { valid: false, reason: `Status atual desconhecido: ${from}.` };
    }

    // Retrocession check based on linear order
    const orderFrom = CICLO_STATUS_ORDER[from];
    const orderTo   = CICLO_STATUS_ORDER[to];
    if (orderFrom !== undefined && orderTo !== undefined && orderFrom > orderTo) {
      return { valid: false, reason: 'Não é permitido retroceder o status do ciclo.' };
    }

    // Transition not in map
    if (!this.canTransition(from, to)) {
      const allowed = this.getAllowedTransitions(from)
        .map(s => CICLO_STATUS_LABELS[s] ?? s)
        .join(', ');
      const fromLabel = CICLO_STATUS_LABELS[from] ?? from;
      const toLabel   = CICLO_STATUS_LABELS[to]   ?? to;
      return {
        valid: false,
        reason: `Transição inválida: ${fromLabel} → ${toLabel}. Próximas ações possíveis: ${allowed || 'nenhuma'}.`,
      };
    }

    // Check required fields for the target status
    const reqs = TRANSITION_REQUIREMENTS[to];
    if (reqs) {
      const merged = { ...cicloRow, ...extraPayload };
      const missing: string[] = [];
      reqs.fields.forEach((field, i) => {
        const val = merged[field];
        if (val === null || val === undefined || val === '' || val === 0) {
          missing.push(reqs.labels[i] ?? field);
        }
      });
      if (missing.length > 0) {
        return {
          valid: false,
          reason: `Não é possível avançar para "${CICLO_STATUS_LABELS[to]}" porque os seguintes campos são obrigatórios: ${missing.join(', ')}.`,
        };
      }
    }

    // Troca Técnica validation when activating
    if (to === CicloStatus.ATIVO) {
      const troca = cicloRow.troca_tecnica === 1 || cicloRow.troca_tecnica === true || cicloRow.troca_tecnica === 'SIM';
      const substituto = cicloRow.ciclo_substituto_id ?? extraPayload.ciclo_substituto_id;
      if (troca && !substituto) {
        return { valid: false, reason: 'Ciclo de troca técnica exige o ciclo substituído preenchido antes de ativar.' };
      }
    }

    // Motivo obrigatório para CANCELADO
    if (to === CicloStatus.CANCELADO) {
      const motivo = extraPayload.motivo || extraPayload.motivo_cancelamento || cicloRow.motivo_cancelamento;
      if (!motivo || !String(motivo).trim()) {
        return { valid: false, reason: 'Informe o motivo do cancelamento.' };
      }
    }

    // Motivo obrigatório para ENCERRADO
    if (to === CicloStatus.ENCERRADO) {
      const motivo = extraPayload.motivo || extraPayload.motivo_encerramento || cicloRow.motivo_encerramento;
      if (!motivo || !String(motivo).trim()) {
        return { valid: false, reason: 'Informe o motivo do encerramento.' };
      }
    }

    // Motivo para EM_PROCESSO_DEVOLUCAO
    if (to === CicloStatus.EM_PROCESSO_DEVOLUCAO) {
      const motivo = extraPayload.motivo || extraPayload.motivo_devolucao || cicloRow.motivo_devolucao;
      if (!motivo || !String(motivo).trim()) {
        return { valid: false, reason: 'Informe o motivo da solicitação de devolução.' };
      }
    }

    // Motivo para DEVOLVIDO
    if (to === CicloStatus.DEVOLVIDO) {
      const motivo = extraPayload.motivo || extraPayload.motivo_devolucao || cicloRow.motivo_devolucao;
      if (!motivo || !String(motivo).trim()) {
        return { valid: false, reason: 'Informe o motivo da devolução.' };
      }
    }

    return { valid: true };
  }

  /**
   * Returns the list of possible next transitions with availability metadata.
   * Used by GET /proximas-transicoes endpoint.
   */
  static getNextTransitions(
    currentStatus: string,
    cicloRow: Record<string, any>
  ): Array<{
    status: string;
    label: string;
    requires: string[];
    enabled: boolean;
    reason?: string;
  }> {
    const allowed = this.getAllowedTransitions(currentStatus);
    return allowed.map(target => {
      const result = this.validateTransition(currentStatus, target, cicloRow);
      const reqs = TRANSITION_REQUIREMENTS[target];
      return {
        status:   target,
        label:    CICLO_STATUS_LABELS[target] ?? target,
        requires: reqs?.labels ?? [],
        enabled:  result.valid,
        reason:   result.valid ? undefined : result.reason,
      };
    });
  }

  /**
   * Returns the `situacao` value that should accompany a given status.
   * ENCERRADO + CANCELADO = situacao ENCERRADO; everything else = ATIVO.
   */
  static getSituacao(status: string): 'ATIVO' | 'ENCERRADO' {
    if (
      status === CicloStatus.ENCERRADO ||
      status === CicloStatus.CANCELADO ||
      status === CicloStatus.INATIVO
    ) return 'ENCERRADO';
    return 'ATIVO';
  }

  /** Returns transition-specific complementary fields to set on the ciclo row. */
  static getTransitionFieldUpdates(
    to: string,
    motivo: string | undefined,
    justificativa: string | undefined,
    dataEvento: string | undefined,
    actorId: number,
    extraFields?: Record<string, any>
  ): Record<string, any> {
    const now = dataEvento || todaySaoPaulo();
    const updates: Record<string, any> = {
      ultimo_status_em:        nowSaoPauloDateTime(),
      ultimo_status_por:       actorId,
      justificativa_transicao: justificativa || null,
    };

    switch (to) {
      case CicloStatus.ATIVO:
        updates.data_ativacao = now;
        break;
      case CicloStatus.EM_PROCESSO_DEVOLUCAO:
        updates.data_solicitacao_devolucao = now;
        if (motivo) updates.motivo_devolucao = motivo;
        break;
      case CicloStatus.DEVOLVIDO:
        updates.data_devolucao = now;
        if (motivo) updates.motivo_devolucao = motivo;
        if (extraFields) {
          const NF_FIELDS = [
            'nf_devolucao_numero', 'nf_devolucao_serie', 'nf_devolucao_data_emissao',
            'nf_devolucao_chave_acesso', 'nf_devolucao_xml',
            'nf_devolucao_filial_entrada_id', 'nf_devolucao_observacao',
          ];
          for (const f of NF_FIELDS) {
            if (extraFields[f] !== undefined) updates[f] = extraFields[f] || null;
          }
        }
        break;
      case CicloStatus.CANCELADO:
        updates.data_cancelamento = now;
        if (motivo) updates.motivo_cancelamento = motivo;
        break;
      case CicloStatus.ENCERRADO:
        updates.data_encerramento = now;
        updates.data_fim           = now;
        if (motivo) updates.motivo_encerramento = motivo;
        break;
    }

    return updates;
  }
}
