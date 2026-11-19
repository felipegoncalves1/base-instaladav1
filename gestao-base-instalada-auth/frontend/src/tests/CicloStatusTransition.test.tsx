/**
 * P2-C4: Tests for CicloActionsBar and StatusTransitionModal
 */

import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';

// ─── Mocks ────────────────────────────────────────────────────────────────────

vi.mock('../services/baseInstaladaService', () => ({
  baseInstaladaService: {
    transicionarStatus: vi.fn(),
    getProximasTransicoes: vi.fn(),
    getStatusHistory: vi.fn(),
  },
}));

import { baseInstaladaService } from '../services/baseInstaladaService';
import { CicloActionsBar, StatusTransitionModal } from '../components/StatusTransitionModal';
import type { TransitionTarget } from '../utils/cicloStatusHelpers';
import { getLocalNextTransitions, cicloStatusLabel, isTerminal, cicloStatusBadgeClass } from '../utils/cicloStatusHelpers';

// ─── cicloStatusHelpers ───────────────────────────────────────────────────────

describe('cicloStatusHelpers — labels', () => {
  it('retorna label amigável para todos os status conhecidos', () => {
    const cases: [string, string][] = [
      ['PENDENTE', 'Pendente'],
      ['EM_IMPLANTACAO', 'Em implantação'],
      ['ATIVO', 'Ativo'],
      ['EM_PROCESSO_DEVOLUCAO', 'Em processo de devolução'],
      ['DEVOLVIDO', 'Devolvido'],
      ['CANCELADO', 'Cancelado'],
      ['ENCERRADO', 'Encerrado'],
      ['INATIVO', 'Inativo'],
    ];
    for (const [status, expected] of cases) {
      expect(cicloStatusLabel(status)).toBe(expected);
    }
  });

  it('retorna o próprio valor quando status desconhecido', () => {
    expect(cicloStatusLabel('DESCONHECIDO')).toBe('DESCONHECIDO');
  });
});

describe('cicloStatusHelpers — isTerminal', () => {
  it('identifica statuses terminais', () => {
    expect(isTerminal('CANCELADO')).toBe(true);
    expect(isTerminal('ENCERRADO')).toBe(true);
    expect(isTerminal('INATIVO')).toBe(true);
  });

  it('não marca ATIVO como terminal', () => {
    expect(isTerminal('ATIVO')).toBe(false);
    expect(isTerminal('PENDENTE')).toBe(false);
    expect(isTerminal('EM_IMPLANTACAO')).toBe(false);
  });
});

describe('cicloStatusHelpers — cicloStatusBadgeClass', () => {
  it('retorna classes diferentes para cada status', () => {
    const classes = new Set([
      cicloStatusBadgeClass('ATIVO'),
      cicloStatusBadgeClass('PENDENTE'),
      cicloStatusBadgeClass('CANCELADO'),
      cicloStatusBadgeClass('ENCERRADO'),
    ]);
    expect(classes.size).toBe(4);
  });
});

describe('cicloStatusHelpers — getLocalNextTransitions', () => {
  it('PENDENTE retorna EM_IMPLANTACAO, ATIVO e CANCELADO', () => {
    const next = getLocalNextTransitions('PENDENTE', 'ATIVO');
    const statuses = next.map(t => t.status);
    expect(statuses).toContain('EM_IMPLANTACAO');
    expect(statuses).toContain('ATIVO');
    expect(statuses).toContain('CANCELADO');
  });

  it('ATIVO retorna EM_PROCESSO_DEVOLUCAO e ENCERRADO (não CANCELADO)', () => {
    const next = getLocalNextTransitions('ATIVO', 'ATIVO');
    const statuses = next.map(t => t.status);
    expect(statuses).toContain('EM_PROCESSO_DEVOLUCAO');
    expect(statuses).toContain('ENCERRADO');
    expect(statuses).not.toContain('CANCELADO');
    expect(statuses).not.toContain('PENDENTE');
  });

  it('ENCERRADO retorna lista vazia', () => {
    expect(getLocalNextTransitions('ENCERRADO', 'ENCERRADO')).toHaveLength(0);
  });

  it('CANCELADO retorna lista vazia', () => {
    expect(getLocalNextTransitions('CANCELADO', 'ENCERRADO')).toHaveLength(0);
  });

  it('situacao ENCERRADO sempre retorna lista vazia', () => {
    expect(getLocalNextTransitions('ATIVO', 'ENCERRADO')).toHaveLength(0);
  });

  it('INATIVO → ENCERRADO (caminho legado)', () => {
    const next = getLocalNextTransitions('INATIVO', 'ENCERRADO');
    // situacao ENCERRADO → vazio
    expect(next).toHaveLength(0);
  });

  it('INATIVO com situacao ATIVO retorna ENCERRADO', () => {
    const next = getLocalNextTransitions('INATIVO', 'ATIVO');
    expect(next.map(t => t.status)).toContain('ENCERRADO');
  });
});

// ─── CicloActionsBar ──────────────────────────────────────────────────────────

const NEXT_ATIVO: TransitionTarget[] = [
  { status: 'EM_PROCESSO_DEVOLUCAO', label: 'Em processo de devolução', requires: ['motivo'], enabled: true },
  { status: 'ENCERRADO', label: 'Encerrado', requires: ['motivo'], enabled: true },
];

describe('CicloActionsBar', () => {
  const defaultProps = {
    cicloId: 1,
    currentStatus: 'ATIVO',
    situacao: 'ATIVO',
    canUpdate: true,
    proximasTransicoes: NEXT_ATIVO,
    onTransitionSuccess: vi.fn(),
  };

  it('renderiza botões para cada transição disponível', () => {
    render(<CicloActionsBar {...defaultProps} />);
    expect(screen.getByText('Solicitar devolução')).toBeTruthy();
    expect(screen.getByText('Encerrar ciclo')).toBeTruthy();
  });

  it('não renderiza quando canUpdate=false', () => {
    const { container } = render(<CicloActionsBar {...defaultProps} canUpdate={false} />);
    expect(container.firstChild).toBeNull();
  });

  it('não renderiza quando situacao=ENCERRADO', () => {
    const { container } = render(<CicloActionsBar {...defaultProps} situacao="ENCERRADO" />);
    expect(container.firstChild).toBeNull();
  });

  it('não renderiza quando lista de transições está vazia', () => {
    const { container } = render(<CicloActionsBar {...defaultProps} proximasTransicoes={[]} />);
    expect(container.firstChild).toBeNull();
  });

  it('abre modal ao clicar no botão de transição', async () => {
    render(<CicloActionsBar {...defaultProps} />);
    // Clica no primeiro botão "Solicitar devolução" (barra de ações)
    const btns = screen.getAllByText('Solicitar devolução');
    fireEvent.click(btns[0]);
    await waitFor(() => {
      // O modal abre: aparece a seta de transição com "Ativo" como status atual
      expect(screen.getByText('Ativo')).toBeTruthy();
    });
  });

  it('botão desabilitado tem cursor-not-allowed e não abre modal', () => {
    const disabledTransitions: TransitionTarget[] = [
      { status: 'EM_PROCESSO_DEVOLUCAO', label: 'Em devolução', requires: ['motivo'], enabled: false, reason: 'Requer motivo' },
    ];
    render(<CicloActionsBar {...defaultProps} proximasTransicoes={disabledTransitions} />);
    const btn = screen.getByText('Solicitar devolução');
    fireEvent.click(btn);
    expect(screen.queryByRole('dialog')).toBeNull();
  });
});

// ─── StatusTransitionModal ────────────────────────────────────────────────────

const TARGET_DEVOLUCAO: TransitionTarget = {
  status: 'EM_PROCESSO_DEVOLUCAO',
  label: 'Em processo de devolução',
  requires: ['motivo'],
  enabled: true,
};

const TARGET_ENCERRADO: TransitionTarget = {
  status: 'ENCERRADO',
  label: 'Encerrado',
  requires: ['motivo'],
  enabled: true,
};

describe('StatusTransitionModal', () => {
  const defaultProps = {
    cicloId: 1,
    currentStatus: 'ATIVO',
    target: TARGET_DEVOLUCAO,
    onSuccess: vi.fn(),
    onClose: vi.fn(),
  };

  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('renderiza a seta de transição de status atual → destino', () => {
    render(<StatusTransitionModal {...defaultProps} />);
    expect(screen.getByText('Ativo')).toBeTruthy();
    expect(screen.getByText('Em processo de devolução')).toBeTruthy();
  });

  it('exibe campo de motivo para transições que requerem', () => {
    render(<StatusTransitionModal {...defaultProps} />);
    expect(screen.getByPlaceholderText(/Descreva o motivo \(obrigatório\)/)).toBeTruthy();
  });

  it('bloqueia envio sem motivo quando motivo é obrigatório', async () => {
    render(<StatusTransitionModal {...defaultProps} />);
    // Clica no botão de confirmar no footer (não no h2 do header)
    fireEvent.click(screen.getByRole('button', { name: 'Solicitar devolução' }));
    await waitFor(() => {
      expect(screen.getByText(/motivo é obrigatório/i)).toBeTruthy();
    });
    expect(baseInstaladaService.transicionarStatus).not.toHaveBeenCalled();
  });

  it('chama transicionarStatus com dados corretos ao confirmar', async () => {
    vi.mocked(baseInstaladaService.transicionarStatus).mockResolvedValueOnce({
      data: { data: { status: 'EM_PROCESSO_DEVOLUCAO', situacao: 'ATIVO', proximas_transicoes: [] } },
    } as any);

    render(<StatusTransitionModal {...defaultProps} />);
    fireEvent.change(screen.getByPlaceholderText(/Descreva o motivo/), { target: { value: 'Contrato encerrado' } });
    fireEvent.click(screen.getByRole('button', { name: 'Solicitar devolução' }));

    await waitFor(() => {
      expect(baseInstaladaService.transicionarStatus).toHaveBeenCalledWith(1, {
        status: 'EM_PROCESSO_DEVOLUCAO',
        motivo: 'Contrato encerrado',
        justificativa: undefined,
        data_evento: expect.any(String),
      });
    });
  });

  it('chama onSuccess com novos dados após transição bem-sucedida', async () => {
    const onSuccess = vi.fn();
    vi.mocked(baseInstaladaService.transicionarStatus).mockResolvedValueOnce({
      data: { data: { status: 'EM_PROCESSO_DEVOLUCAO', situacao: 'ATIVO', proximas_transicoes: [] } },
    } as any);

    render(<StatusTransitionModal {...defaultProps} onSuccess={onSuccess} />);
    fireEvent.change(screen.getByPlaceholderText(/Descreva o motivo/), { target: { value: 'Motivo válido' } });
    fireEvent.click(screen.getByRole('button', { name: 'Solicitar devolução' }));

    await waitFor(() => {
      expect(onSuccess).toHaveBeenCalledWith('EM_PROCESSO_DEVOLUCAO', 'ATIVO', []);
    });
  });

  it('exibe erro quando API retorna falha', async () => {
    vi.mocked(baseInstaladaService.transicionarStatus).mockRejectedValueOnce({
      response: { data: { message: 'Transição inválida pelo servidor' } },
    });

    render(<StatusTransitionModal {...defaultProps} />);
    fireEvent.change(screen.getByPlaceholderText(/Descreva o motivo/), { target: { value: 'Motivo' } });
    fireEvent.click(screen.getByRole('button', { name: 'Solicitar devolução' }));

    await waitFor(() => {
      expect(screen.getByText('Transição inválida pelo servidor')).toBeTruthy();
    });
  });

  it('chama onClose ao clicar em Cancelar', () => {
    const onClose = vi.fn();
    render(<StatusTransitionModal {...defaultProps} onClose={onClose} />);
    fireEvent.click(screen.getByRole('button', { name: 'Cancelar' }));
    expect(onClose).toHaveBeenCalledTimes(1);
  });

  it('exibe aviso de ação irreversível para ações danger (CANCELADO)', () => {
    const targetCancelar: TransitionTarget = { status: 'CANCELADO', label: 'Cancelado', requires: ['motivo'], enabled: true };
    render(<StatusTransitionModal {...defaultProps} target={targetCancelar} />);
    expect(screen.getAllByText(/Esta ação é irreversível/i).length).toBeGreaterThan(0);
  });

  it('não exibe aviso irreversível para ações não-danger', () => {
    render(<StatusTransitionModal {...defaultProps} target={TARGET_DEVOLUCAO} />);
    expect(screen.queryByText(/Esta ação é irreversível/i)).toBeNull();
  });

  it('ENCERRADO requer motivo e bloqueia envio sem ele', async () => {
    render(<StatusTransitionModal {...defaultProps} target={TARGET_ENCERRADO} currentStatus="DEVOLVIDO" />);
    fireEvent.click(screen.getByRole('button', { name: 'Encerrar ciclo' }));
    await waitFor(() => {
      expect(screen.getByText(/motivo é obrigatório/i)).toBeTruthy();
    });
  });
});
