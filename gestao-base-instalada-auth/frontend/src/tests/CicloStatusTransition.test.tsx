/**
 * P2-C4: Tests for CicloActionsBar and StatusTransitionModal
 */

import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';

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
import { getLocalNextTransitions, cicloStatusLabel, isTerminal, cicloStatusBadgeClass, podeCancelar, podeEncerrar } from '../utils/cicloStatusHelpers';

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
  });

  it('INATIVO (legado) não está na lista de finais — saiu da máquina de estados (bloco B11, ABI-07: convertido em Encerrado)', () => {
    expect(isTerminal('INATIVO')).toBe(false);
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

  it('ATIVO retorna as transições do backend (devolução e encerramento), sem retroceder nem cancelar', () => {
    // Fonte da verdade (bloco B11, ABI-07): a tabela do CicloStateMachine do .NET (RN-BI-04 do OE) — Ativo → Em processo de devolução,
    // Devolvido e Encerrado; Ativo → Cancelado deixou de existir; Ativo → Em movimentação é só da Troca de Endereço.
    const next = getLocalNextTransitions('ATIVO', 'ATIVO');
    const statuses = next.map(t => t.status);
    expect(statuses).toEqual(['EM_PROCESSO_DEVOLUCAO', 'DEVOLVIDO', 'ENCERRADO']);
    expect(statuses).not.toContain('PENDENTE');
    expect(statuses).not.toContain('EM_IMPLANTACAO');
    expect(statuses).not.toContain('CANCELADO');
    expect(statuses).not.toContain('EM_MOVIMENTACAO');
  });

  it('EM_PROCESSO_DEVOLUCAO não volta a Ativo nem cancela pela tela', () => {
    expect(getLocalNextTransitions('EM_PROCESSO_DEVOLUCAO', 'ATIVO').map(t => t.status)).toEqual(['DEVOLVIDO', 'ENCERRADO']);
  });

  it('EM_MOVIMENTACAO não tem passagens pela tela (só pela Troca de Endereço)', () => {
    expect(getLocalNextTransitions('EM_MOVIMENTACAO', 'ATIVO')).toHaveLength(0);
  });

  it('sem base_instalada excluir, o Cancelado não é oferecido', () => {
    expect(getLocalNextTransitions('PENDENTE', 'ATIVO', false).map(t => t.status)).not.toContain('CANCELADO');
    expect(getLocalNextTransitions('PENDENTE', 'ATIVO', true).map(t => t.status)).toContain('CANCELADO');
  });

  it('podeEncerrar e podeCancelar seguem a tabela (ABI-07)', () => {
    for (const s of ['PENDENTE', 'EM_IMPLANTACAO', 'ATIVO', 'EM_PROCESSO_DEVOLUCAO', 'DEVOLVIDO']) expect(podeEncerrar(s)).toBe(true);
    for (const s of ['EM_MOVIMENTACAO', 'ENCERRADO', 'CANCELADO']) expect(podeEncerrar(s)).toBe(false);
    expect(podeCancelar('PENDENTE')).toBe(true);
    expect(podeCancelar('EM_IMPLANTACAO')).toBe(true);
    for (const s of ['ATIVO', 'EM_PROCESSO_DEVOLUCAO', 'DEVOLVIDO', 'EM_MOVIMENTACAO']) expect(podeCancelar(s)).toBe(false);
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

  it('INATIVO (legado) com situacao ATIVO não tem passagens (saiu da máquina de estados, bloco B11)', () => {
    expect(getLocalNextTransitions('INATIVO', 'ATIVO')).toHaveLength(0);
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

  it('botões de transição são neutros, inclusive Encerrar e Cancelar (D-09)', () => {
    const comCancelar: TransitionTarget[] = [
      ...NEXT_ATIVO,
      { status: 'CANCELADO', label: 'Cancelado', requires: ['motivo'], enabled: true },
    ];
    render(<CicloActionsBar {...defaultProps} proximasTransicoes={comCancelar} />);
    const grupo = screen.getByRole('group', { name: 'Mudar status do ciclo' });
    for (const btn of within(grupo).getAllByRole('button')) {
      expect(btn.className).toContain('bg-white');
      expect(btn.className).not.toMatch(/bg-(red|orange|green|blue|danger|primary)/);
    }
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

  it('abre em diálogo acessível (AppModal) com título', () => {
    render(<StatusTransitionModal {...defaultProps} />);
    const dialog = screen.getByRole('dialog', { name: 'Solicitar devolução' });
    expect(dialog).toHaveAttribute('aria-modal', 'true');
  });

  // Bloco B11 (ABI-10): na passagem a Ativo, a Data de Implantação é obrigatória e não assume a data de hoje.
  it('passagem a Ativo pede a Data de Implantação, sem valor padrão', async () => {
    render(<StatusTransitionModal {...defaultProps} currentStatus="EM_IMPLANTACAO"
      target={{ status: 'ATIVO', label: 'Ativo', requires: ['data_evento'], enabled: true }} />);
    const data = screen.getByLabelText(/Data de Implantação/) as HTMLInputElement;
    expect(data.value).toBe('');
    fireEvent.click(within(screen.getByRole('dialog')).getAllByRole('button').at(-1)!);
    expect((await screen.findAllByText('Informe a Data de Implantação.')).length).toBeGreaterThan(0);
    expect(screen.getByLabelText(/Data de Implantação/)).toHaveAttribute('aria-invalid', 'true');
    expect(baseInstaladaService.transicionarStatus).not.toHaveBeenCalled();
  });

  it('passagem a Ativo envia a Data de Implantação informada', async () => {
    vi.mocked(baseInstaladaService.transicionarStatus).mockResolvedValueOnce({
      data: { data: { status: 'ATIVO', situacao: 'ATIVO', proximas_transicoes: [] } },
    } as any);
    render(<StatusTransitionModal {...defaultProps} currentStatus="EM_IMPLANTACAO"
      target={{ status: 'ATIVO', label: 'Ativo', requires: ['data_evento'], enabled: true }} />);
    fireEvent.change(screen.getByLabelText(/Data de Implantação/), { target: { value: '2026-11-20' } });
    fireEvent.click(within(screen.getByRole('dialog')).getAllByRole('button').at(-1)!);
    await waitFor(() => expect(baseInstaladaService.transicionarStatus).toHaveBeenCalledWith(1, expect.objectContaining({
      status: 'ATIVO', data_evento: '2026-11-20',
    })));
  });

  it('exibe campo de motivo obrigatório para transições que requerem', () => {
    render(<StatusTransitionModal {...defaultProps} />);
    expect(screen.getByLabelText('Motivo')).toHaveAttribute('aria-required', 'true');
    expect(screen.getByPlaceholderText(/Descreva o motivo/)).toBeTruthy();
  });

  it('bloqueia envio sem motivo, com erro junto ao campo', async () => {
    render(<StatusTransitionModal {...defaultProps} />);
    // Botão de confirmar no rodapé (o título é um h2)
    fireEvent.click(screen.getByRole('button', { name: 'Solicitar devolução' }));
    await waitFor(() => {
      expect(screen.getAllByText(/motivo é obrigatório/i).length).toBeGreaterThan(0);
    });
    const motivo = screen.getByLabelText('Motivo');
    expect(motivo).toHaveAttribute('aria-invalid', 'true');
    expect(motivo).toHaveAccessibleDescription(/motivo é obrigatório/i);
    await waitFor(() => expect(motivo).toHaveFocus());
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

  it('envia a versão carregada do ciclo (bloco B10, ABI-14: o servidor recusa o ciclo alterado nesse meio-tempo)', async () => {
    vi.mocked(baseInstaladaService.transicionarStatus).mockResolvedValueOnce({
      data: { data: { status: 'EM_PROCESSO_DEVOLUCAO', situacao: 'ATIVO', proximas_transicoes: [] } },
    } as any);

    render(<StatusTransitionModal {...defaultProps} version={4} />);
    fireEvent.change(screen.getByPlaceholderText(/Descreva o motivo/), { target: { value: 'Contrato encerrado' } });
    fireEvent.click(screen.getByRole('button', { name: 'Solicitar devolução' }));

    await waitFor(() => {
      expect(baseInstaladaService.transicionarStatus).toHaveBeenCalledWith(1, expect.objectContaining({ status: 'EM_PROCESSO_DEVOLUCAO', version: 4 }));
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

  it('ação final (CANCELADO) usa confirmação destrutiva com consequência definitiva (D-09/D-13)', () => {
    const targetCancelar: TransitionTarget = { status: 'CANCELADO', label: 'Cancelado', requires: ['motivo'], enabled: true };
    render(<StatusTransitionModal {...defaultProps} target={targetCancelar} />);
    const alerta = screen.getByRole('alertdialog', { name: 'Cancelar ciclo' });
    expect(within(alerta).getByText(/definitiva e não pode ser desfeita/i)).toBeTruthy();
    expect(within(alerta).getByRole('button', { name: 'Voltar' })).toBeTruthy();
    expect(within(alerta).getByRole('button', { name: 'Cancelar ciclo' }).className).toContain('bg-danger-solid');
  });

  it('não exibe aviso definitivo para ações que não são finais', () => {
    render(<StatusTransitionModal {...defaultProps} target={TARGET_DEVOLUCAO} />);
    expect(screen.queryByText(/definitiva e não pode ser desfeita/i)).toBeNull();
    expect(screen.queryByRole('alertdialog')).toBeNull();
  });

  it('ENCERRADO requer motivo e bloqueia envio sem ele', async () => {
    render(<StatusTransitionModal {...defaultProps} target={TARGET_ENCERRADO} currentStatus="DEVOLVIDO" />);
    fireEvent.click(screen.getByRole('button', { name: 'Encerrar ciclo' }));
    await waitFor(() => {
      expect(screen.getByText(/motivo é obrigatório/i)).toBeTruthy();
    });
    expect(baseInstaladaService.transicionarStatus).not.toHaveBeenCalled();
  });

  it('ENCERRADO com motivo chama a transição', async () => {
    vi.mocked(baseInstaladaService.transicionarStatus).mockResolvedValueOnce({
      data: { data: { status: 'ENCERRADO', situacao: 'ENCERRADO', proximas_transicoes: [] } },
    } as any);
    const onSuccess = vi.fn();
    render(<StatusTransitionModal {...defaultProps} target={TARGET_ENCERRADO} currentStatus="DEVOLVIDO" onSuccess={onSuccess} />);
    fireEvent.change(screen.getByLabelText('Motivo'), { target: { value: 'Fim do contrato' } });
    fireEvent.click(screen.getByRole('button', { name: 'Encerrar ciclo' }));
    await waitFor(() => expect(onSuccess).toHaveBeenCalledWith('ENCERRADO', 'ENCERRADO', []));
    expect(baseInstaladaService.transicionarStatus).toHaveBeenCalledWith(1, expect.objectContaining({ status: 'ENCERRADO', motivo: 'Fim do contrato' }));
  });

  it('cancelar com alterações pede confirmação de descarte (UX-014)', async () => {
    const onClose = vi.fn();
    render(<StatusTransitionModal {...defaultProps} onClose={onClose} />);
    fireEvent.change(screen.getByLabelText('Motivo'), { target: { value: 'rascunho' } });
    fireEvent.click(screen.getByRole('button', { name: 'Cancelar' }));
    expect(await screen.findByText('Descartar alterações?')).toBeTruthy();
    expect(onClose).not.toHaveBeenCalled();
  });
});
