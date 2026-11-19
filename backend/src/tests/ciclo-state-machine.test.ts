/**
 * P2-C4: CicloStateMachine — unit tests
 * Tests the state machine without any DB calls.
 *
 * Key behavioral changes vs original C4:
 * - Forward-only: any status can jump to any LATER status
 * - Retrocession is explicitly blocked with a specific message
 * - CANCELADO reachable from any non-terminal status
 * - DEVOLVIDO requires nf_devolucao_numero + nf_devolucao_xml
 */

import { CicloStateMachine } from '../services/CicloStateMachine';
import { CicloStatus, CICLO_STATUS_LABELS } from '../types/CicloStatus';

// ─── Valid transitions ────────────────────────────────────────────────────────

describe('CicloStateMachine — transições permitidas', () => {

  it('PENDENTE → EM_IMPLANTACAO é permitido com ativo/cliente/projeto', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.PENDENTE, CicloStatus.EM_IMPLANTACAO,
      { ativo_id: 1, cliente_id: 2, projeto_id: 3 }, {}
    );
    expect(result.valid).toBe(true);
  });

  it('PENDENTE → EM_IMPLANTACAO falha sem cliente_id', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.PENDENTE, CicloStatus.EM_IMPLANTACAO,
      { ativo_id: 1, cliente_id: null, projeto_id: 3 }, {}
    );
    expect(result.valid).toBe(false);
    expect(result.reason).toMatch(/Cliente/);
  });

  it('PENDENTE → ATIVO é permitido com campos obrigatórios', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.PENDENTE, CicloStatus.ATIVO,
      { ativo_id: 1, cliente_id: 2, projeto_id: 3, localidade_id: 4 }, {}
    );
    expect(result.valid).toBe(true);
  });

  it('PENDENTE → ATIVO falha sem localidade_id', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.PENDENTE, CicloStatus.ATIVO,
      { ativo_id: 1, cliente_id: 2, projeto_id: 3, localidade_id: null }, {}
    );
    expect(result.valid).toBe(false);
    expect(result.reason).toMatch(/Localidade/);
  });

  it('ATIVO → EM_PROCESSO_DEVOLUCAO requer motivo', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.ATIVO, CicloStatus.EM_PROCESSO_DEVOLUCAO,
      {}, {}
    );
    expect(result.valid).toBe(false);
    expect(result.reason).toMatch(/motivo/i);
  });

  it('ATIVO → EM_PROCESSO_DEVOLUCAO é permitido com motivo', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.ATIVO, CicloStatus.EM_PROCESSO_DEVOLUCAO,
      {}, { motivo: 'Contrato encerrado' }
    );
    expect(result.valid).toBe(true);
  });

  it('ATIVO → CANCELADO é permitido com motivo (CANCELADO é saída especial)', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.ATIVO, CicloStatus.CANCELADO,
      {}, { motivo: 'Cancelamento pelo cliente' }
    );
    expect(result.valid).toBe(true);
  });

  it('ATIVO → CANCELADO falha sem motivo', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.ATIVO, CicloStatus.CANCELADO,
      {}, {}
    );
    expect(result.valid).toBe(false);
    expect(result.reason).toMatch(/motivo/i);
  });

  it('ATIVO → ENCERRADO é permitido com motivo (salto forward)', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.ATIVO, CicloStatus.ENCERRADO,
      {}, { motivo: 'Contrato encerrado antecipadamente' }
    );
    expect(result.valid).toBe(true);
  });

  it('ATIVO → ENCERRADO requer motivo', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.ATIVO, CicloStatus.ENCERRADO,
      {}, {}
    );
    expect(result.valid).toBe(false);
    expect(result.reason).toMatch(/motivo/i);
  });

  it('EM_PROCESSO_DEVOLUCAO → DEVOLVIDO requer motivo + nf_devolucao_numero + nf_devolucao_xml', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.EM_PROCESSO_DEVOLUCAO, CicloStatus.DEVOLVIDO,
      {}, { motivo: 'Equipamento devolvido' }
    );
    expect(result.valid).toBe(false);
    expect(result.reason).toMatch(/NF de Devolução/i);
  });

  it('EM_PROCESSO_DEVOLUCAO → DEVOLVIDO é permitido com motivo + nf fields', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.EM_PROCESSO_DEVOLUCAO, CicloStatus.DEVOLVIDO,
      {},
      {
        motivo: 'Equipamento devolvido',
        nf_devolucao_numero: '123456',
        nf_devolucao_xml: '<nfeProc>...</nfeProc>',
      }
    );
    expect(result.valid).toBe(true);
  });

  it('DEVOLVIDO → ENCERRADO é permitido com motivo', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.DEVOLVIDO, CicloStatus.ENCERRADO,
      {}, { motivo: 'Ciclo encerrado definitivamente' }
    );
    expect(result.valid).toBe(true);
  });

  it('PENDENTE → ENCERRADO é permitido (salto forward) com motivo', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.PENDENTE, CicloStatus.ENCERRADO,
      {}, { motivo: 'Cancelamento antes da ativação' }
    );
    expect(result.valid).toBe(true);
  });

  it('ENCERRADO não permite transição', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.ENCERRADO, CicloStatus.ATIVO, {}, {}
    );
    expect(result.valid).toBe(false);
    expect(result.reason).toBe('Este ciclo está em estado final e não pode ser alterado.');
  });

  it('CANCELADO não permite transição', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.CANCELADO, CicloStatus.PENDENTE, {}, {}
    );
    expect(result.valid).toBe(false);
    expect(result.reason).toBe('Este ciclo está em estado final e não pode ser alterado.');
  });

  it('PENDENTE → CANCELADO requer motivo', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.PENDENTE, CicloStatus.CANCELADO,
      {}, {}
    );
    expect(result.valid).toBe(false);
    expect(result.reason).toMatch(/motivo/i);
  });
});

// ─── Retrocession detection ───────────────────────────────────────────────────

describe('CicloStateMachine — retrocesso bloqueado', () => {

  it('EM_IMPLANTACAO → PENDENTE é bloqueado como retrocesso', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.EM_IMPLANTACAO, CicloStatus.PENDENTE,
      { ativo_id: 1 }, {}
    );
    expect(result.valid).toBe(false);
    expect(result.reason).toBe('Não é permitido retroceder o status do ciclo.');
  });

  it('ATIVO → EM_IMPLANTACAO é bloqueado como retrocesso', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.ATIVO, CicloStatus.EM_IMPLANTACAO,
      {}, {}
    );
    expect(result.valid).toBe(false);
    expect(result.reason).toBe('Não é permitido retroceder o status do ciclo.');
  });

  it('EM_PROCESSO_DEVOLUCAO → ATIVO é bloqueado como retrocesso', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.EM_PROCESSO_DEVOLUCAO, CicloStatus.ATIVO,
      { ativo_id: 1, cliente_id: 2, projeto_id: 3, localidade_id: 4 }, {}
    );
    expect(result.valid).toBe(false);
    expect(result.reason).toBe('Não é permitido retroceder o status do ciclo.');
  });

  it('DEVOLVIDO → ATIVO é bloqueado como retrocesso', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.DEVOLVIDO, CicloStatus.ATIVO, {}, {}
    );
    expect(result.valid).toBe(false);
    expect(result.reason).toBe('Não é permitido retroceder o status do ciclo.');
  });

  it('ENCERRADO → qualquer status é bloqueado como estado final', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.ENCERRADO, CicloStatus.PENDENTE, {}, {}
    );
    expect(result.valid).toBe(false);
    expect(result.reason).toBe('Este ciclo está em estado final e não pode ser alterado.');
  });
});

// ─── Troca técnica ────────────────────────────────────────────────────────────

describe('CicloStateMachine — troca técnica', () => {

  it('ATIVO sem ciclo_substituido_id falha quando troca_tecnica = true', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.PENDENTE, CicloStatus.ATIVO,
      {
        ativo_id: 1, cliente_id: 2, projeto_id: 3, localidade_id: 4,
        troca_tecnica: true, ciclo_substituto_id: null,
      },
      {}
    );
    expect(result.valid).toBe(false);
    expect(result.reason).toMatch(/ciclo substituído/i);
  });

  it('ATIVO com ciclo_substituido_id preenchido é permitido em troca técnica', () => {
    const result = CicloStateMachine.validateTransition(
      CicloStatus.PENDENTE, CicloStatus.ATIVO,
      {
        ativo_id: 1, cliente_id: 2, projeto_id: 3, localidade_id: 4,
        troca_tecnica: true, ciclo_substituto_id: 99,
      },
      {}
    );
    expect(result.valid).toBe(true);
  });
});

// ─── getAllowedTransitions ────────────────────────────────────────────────────

describe('CicloStateMachine — getAllowedTransitions', () => {
  it('PENDENTE inclui todos os status futuros e CANCELADO', () => {
    const allowed = CicloStateMachine.getAllowedTransitions(CicloStatus.PENDENTE);
    expect(allowed).toEqual(expect.arrayContaining([
      CicloStatus.EM_IMPLANTACAO, CicloStatus.ATIVO, CicloStatus.EM_PROCESSO_DEVOLUCAO,
      CicloStatus.DEVOLVIDO, CicloStatus.ENCERRADO, CicloStatus.CANCELADO,
    ]));
  });

  it('ATIVO inclui todos os status futuros e CANCELADO', () => {
    const allowed = CicloStateMachine.getAllowedTransitions(CicloStatus.ATIVO);
    expect(allowed).toEqual(expect.arrayContaining([
      CicloStatus.EM_PROCESSO_DEVOLUCAO, CicloStatus.DEVOLVIDO,
      CicloStatus.ENCERRADO, CicloStatus.CANCELADO,
    ]));
    expect(allowed).not.toContain(CicloStatus.PENDENTE);
    expect(allowed).not.toContain(CicloStatus.EM_IMPLANTACAO);
  });

  it('ENCERRADO retorna array vazio', () => {
    expect(CicloStateMachine.getAllowedTransitions(CicloStatus.ENCERRADO)).toEqual([]);
  });

  it('CANCELADO retorna array vazio', () => {
    expect(CicloStateMachine.getAllowedTransitions(CicloStatus.CANCELADO)).toEqual([]);
  });

  it('INATIVO permite apenas ENCERRADO', () => {
    expect(CicloStateMachine.getAllowedTransitions(CicloStatus.INATIVO))
      .toEqual([CicloStatus.ENCERRADO]);
  });
});

// ─── canTransition ────────────────────────────────────────────────────────────

describe('CicloStateMachine — canTransition', () => {
  it.each([
    // Forward transitions — allowed
    [CicloStatus.PENDENTE,              CicloStatus.EM_IMPLANTACAO,         true],
    [CicloStatus.PENDENTE,              CicloStatus.ATIVO,                  true],
    [CicloStatus.PENDENTE,              CicloStatus.EM_PROCESSO_DEVOLUCAO,  true],
    [CicloStatus.PENDENTE,              CicloStatus.DEVOLVIDO,              true],
    [CicloStatus.PENDENTE,              CicloStatus.ENCERRADO,              true],
    [CicloStatus.PENDENTE,              CicloStatus.CANCELADO,              true],
    [CicloStatus.EM_IMPLANTACAO,        CicloStatus.ATIVO,                  true],
    [CicloStatus.EM_IMPLANTACAO,        CicloStatus.CANCELADO,              true],
    [CicloStatus.ATIVO,                 CicloStatus.EM_PROCESSO_DEVOLUCAO,  true],
    [CicloStatus.ATIVO,                 CicloStatus.DEVOLVIDO,              true],
    [CicloStatus.ATIVO,                 CicloStatus.ENCERRADO,              true],
    [CicloStatus.ATIVO,                 CicloStatus.CANCELADO,              true],
    [CicloStatus.EM_PROCESSO_DEVOLUCAO, CicloStatus.DEVOLVIDO,              true],
    [CicloStatus.EM_PROCESSO_DEVOLUCAO, CicloStatus.ENCERRADO,              true],
    [CicloStatus.EM_PROCESSO_DEVOLUCAO, CicloStatus.CANCELADO,              true],
    [CicloStatus.DEVOLVIDO,             CicloStatus.ENCERRADO,              true],
    [CicloStatus.INATIVO,               CicloStatus.ENCERRADO,              true],
    // Retrocessions — not in map
    [CicloStatus.EM_IMPLANTACAO,        CicloStatus.PENDENTE,               false],
    [CicloStatus.ATIVO,                 CicloStatus.PENDENTE,               false],
    [CicloStatus.ATIVO,                 CicloStatus.EM_IMPLANTACAO,         false],
    [CicloStatus.EM_PROCESSO_DEVOLUCAO, CicloStatus.ATIVO,                  false],
    [CicloStatus.DEVOLVIDO,             CicloStatus.ATIVO,                  false],
    // Terminal cannot leave
    [CicloStatus.ENCERRADO,             CicloStatus.ATIVO,                  false],
    [CicloStatus.CANCELADO,             CicloStatus.PENDENTE,               false],
  ])('%s → %s deve retornar %s', (from, to, expected) => {
    expect(CicloStateMachine.canTransition(from, to)).toBe(expected);
  });
});

// ─── getSituacao ──────────────────────────────────────────────────────────────

describe('CicloStateMachine — getSituacao', () => {
  it('ATIVO retorna situacao ATIVO', () => {
    expect(CicloStateMachine.getSituacao(CicloStatus.ATIVO)).toBe('ATIVO');
  });
  it('PENDENTE retorna situacao ATIVO', () => {
    expect(CicloStateMachine.getSituacao(CicloStatus.PENDENTE)).toBe('ATIVO');
  });
  it('CANCELADO retorna situacao ENCERRADO', () => {
    expect(CicloStateMachine.getSituacao(CicloStatus.CANCELADO)).toBe('ENCERRADO');
  });
  it('ENCERRADO retorna situacao ENCERRADO', () => {
    expect(CicloStateMachine.getSituacao(CicloStatus.ENCERRADO)).toBe('ENCERRADO');
  });
  it('INATIVO retorna situacao ENCERRADO', () => {
    expect(CicloStateMachine.getSituacao(CicloStatus.INATIVO)).toBe('ENCERRADO');
  });
});

// ─── getTransitionFieldUpdates ────────────────────────────────────────────────

describe('CicloStateMachine — getTransitionFieldUpdates', () => {
  const ACTOR = 42;

  it('ATIVO define data_ativacao', () => {
    const fields = CicloStateMachine.getTransitionFieldUpdates(
      CicloStatus.ATIVO, 'motivo', undefined, '2026-06-09', ACTOR
    );
    expect(fields.data_ativacao).toBe('2026-06-09');
    expect(fields.ultimo_status_por).toBe(ACTOR);
  });

  it('DEVOLVIDO define data_devolucao e motivo_devolucao', () => {
    const fields = CicloStateMachine.getTransitionFieldUpdates(
      CicloStatus.DEVOLVIDO, 'devolvido pelo cliente', undefined, '2026-06-09', ACTOR
    );
    expect(fields.data_devolucao).toBe('2026-06-09');
    expect(fields.motivo_devolucao).toBe('devolvido pelo cliente');
  });

  it('DEVOLVIDO com extraFields persiste campos nf_devolucao_*', () => {
    const nfFields = { nf_devolucao_numero: '123456', nf_devolucao_xml: '<nfeProc/>', nf_devolucao_serie: '001' };
    const fields = CicloStateMachine.getTransitionFieldUpdates(
      CicloStatus.DEVOLVIDO, 'devolvido', undefined, '2026-06-09', ACTOR, nfFields
    );
    expect(fields.nf_devolucao_numero).toBe('123456');
    expect(fields.nf_devolucao_xml).toBe('<nfeProc/>');
    expect(fields.nf_devolucao_serie).toBe('001');
  });

  it('ENCERRADO define data_encerramento e data_fim', () => {
    const fields = CicloStateMachine.getTransitionFieldUpdates(
      CicloStatus.ENCERRADO, 'encerrado', undefined, '2026-06-09', ACTOR
    );
    expect(fields.data_encerramento).toBe('2026-06-09');
    expect(fields.data_fim).toBe('2026-06-09');
  });

  it('CANCELADO define data_cancelamento e motivo_cancelamento', () => {
    const fields = CicloStateMachine.getTransitionFieldUpdates(
      CicloStatus.CANCELADO, 'cancelado por cliente', undefined, '2026-06-09', ACTOR
    );
    expect(fields.data_cancelamento).toBe('2026-06-09');
    expect(fields.motivo_cancelamento).toBe('cancelado por cliente');
  });
});

// ─── getNextTransitions ───────────────────────────────────────────────────────

describe('CicloStateMachine — getNextTransitions', () => {
  it('ATIVO retorna EM_PROCESSO_DEVOLUCAO, DEVOLVIDO, ENCERRADO e CANCELADO', () => {
    const next = CicloStateMachine.getNextTransitions(CicloStatus.ATIVO, {});
    const statuses = next.map(t => t.status);
    expect(statuses).toContain(CicloStatus.EM_PROCESSO_DEVOLUCAO);
    expect(statuses).toContain(CicloStatus.DEVOLVIDO);
    expect(statuses).toContain(CicloStatus.ENCERRADO);
    expect(statuses).toContain(CicloStatus.CANCELADO);
    expect(statuses).not.toContain(CicloStatus.PENDENTE);
    expect(statuses).not.toContain(CicloStatus.EM_IMPLANTACAO);
  });

  it('EM_PROCESSO_DEVOLUCAO sem motivo tem EM_PROCESSO_DEVOLUCAO desabilitado no caller (sem campo no row)', () => {
    const next = CicloStateMachine.getNextTransitions(CicloStatus.ATIVO, {});
    const emDevolucao = next.find(t => t.status === CicloStatus.EM_PROCESSO_DEVOLUCAO);
    expect(emDevolucao).toBeDefined();
    expect(emDevolucao!.enabled).toBe(false);
    expect(emDevolucao!.reason).toMatch(/motivo/i);
  });

  it('ENCERRADO retorna lista vazia de próximas transições', () => {
    const next = CicloStateMachine.getNextTransitions(CicloStatus.ENCERRADO, {});
    expect(next).toHaveLength(0);
  });

  it('INATIVO retorna apenas ENCERRADO', () => {
    const next = CicloStateMachine.getNextTransitions(CicloStatus.INATIVO, {});
    expect(next).toHaveLength(1);
    expect(next[0].status).toBe(CicloStatus.ENCERRADO);
  });
});

// ─── Labels ───────────────────────────────────────────────────────────────────

describe('CICLO_STATUS_LABELS', () => {
  it('todos os status do enum têm label definido', () => {
    Object.values(CicloStatus).forEach(s => {
      expect(CICLO_STATUS_LABELS[s]).toBeDefined();
      expect(CICLO_STATUS_LABELS[s].length).toBeGreaterThan(0);
    });
  });
});
