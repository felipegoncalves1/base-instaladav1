/** Histórico de alterações campo a campo ("quem mudou o quê, de → para"). */
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, within } from '@testing-library/react';
import { HistorySection, HistoryTimeline, defaultFormatValue, humanizeField } from '../components/HistoryTimeline';
import { HISTORY_FIELD_LABELS, historyFormatter } from '../components/historyLabels';

const service = vi.hoisted(() => ({ get: vi.fn() }));
vi.mock('../services/historyService', () => ({ historyService: service }));

const ENTRIES = [
  {
    id: 2, at: '2026-11-20T14:30:00Z', actor: { id: 7, name: 'Ana Souza' }, action: 'edicao_cliente', type: 'update',
    changes: [
      { field: 'razao_social', oldValue: 'Acme', newValue: 'Acme SA' },
      { field: 'projetoIds', oldValue: ['000001 - Projeto A'], newValue: ['000001 - Projeto A', '000002 - Projeto B'] },
    ],
  },
  {
    id: 1, at: '2026-11-01T09:00:00Z', actor: null, action: 'criacao_cliente', type: 'create',
    changes: [{ field: 'cnpj', oldValue: null, newValue: '12ABC34501DE35' }],
  },
];

beforeEach(() => {
  vi.clearAllMocks();
  service.get.mockResolvedValue({ data: { data: ENTRIES } });
});

describe('HistoryTimeline', () => {
  const renderTimeline = () => render(
    <HistoryTimeline resource="clientes" recordId={5} fieldLabels={HISTORY_FIELD_LABELS.clientes} formatValue={historyFormatter('clientes')} />,
  );

  it('mostra cada evento com tipo, quem fez e o que mudou, de → para', async () => {
    renderTimeline();
    const list = await screen.findByRole('list', { name: 'Histórico de alterações' });
    const [edicao, cadastro] = within(list).getAllByRole('listitem');
    expect(edicao).toHaveTextContent('Alteração');
    expect(edicao).toHaveTextContent('Ana Souza');
    expect(within(edicao).getByText('Razão Social:')).toBeInTheDocument(); // rótulo da CLI-01 (bloco B06)
    expect(within(edicao).getByText('Acme')).toBeInTheDocument();
    expect(within(edicao).getByText('Acme SA')).toBeInTheDocument();
    expect(within(edicao).getByText('000001 - Projeto A, 000002 - Projeto B')).toBeInTheDocument();
    expect(cadastro).toHaveTextContent('Sistema ou integração');
    expect(within(cadastro).getByText('12.ABC.345/01DE-35')).toBeInTheDocument();
    expect(service.get).toHaveBeenCalledWith('clientes', 5);
  });

  it('falha: só o bloco do histórico mostra o erro, com "Tentar novamente"', async () => {
    service.get.mockRejectedValueOnce({ response: { status: 500, data: {} } });
    renderTimeline();
    fireEvent.click(await screen.findByRole('button', { name: 'Tentar novamente' }));
    expect(await screen.findByRole('list', { name: 'Histórico de alterações' })).toBeInTheDocument();
  });

  it('sem alterações registradas: estado vazio', async () => {
    service.get.mockResolvedValue({ data: { data: [] } });
    renderTimeline();
    expect(await screen.findByText('Nenhuma alteração registrada')).toBeInTheDocument();
  });
});

describe('HistorySection', () => {
  it('só carrega ao abrir a seção', async () => {
    render(<HistorySection resource="filiais" recordId={3} fieldLabels={HISTORY_FIELD_LABELS.filiais} />);
    expect(service.get).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole('button', { name: 'Histórico de alterações' }));
    expect(await screen.findByRole('list', { name: 'Histórico de alterações' })).toBeInTheDocument();
    expect(service.get).toHaveBeenCalledWith('filiais', 3);
  });
});

describe('formatação', () => {
  it('valores legíveis: vazio, sim/não, datas e listas', () => {
    expect(defaultFormatValue('x', null)).toBe('—');
    expect(defaultFormatValue('troca_tecnica', 'SIM')).toBe('Sim');
    expect(defaultFormatValue('data_inicio', '2026-01-31')).toBe('31/01/2026');
    expect(defaultFormatValue('itens', [])).toBe('—');
  });

  it('campo sem nome cadastrado: nome legível a partir da chave', () => {
    expect(humanizeField('inscricao_estadual')).toBe('Inscricao estadual');
    expect(humanizeField('cliente_id')).toBe('Cliente');
  });

  it('status do ciclo usa o registro de status do ciclo', () => {
    expect(historyFormatter('base-instalada')('status', 'PENDENTE')).toBe('Pendente');
  });
});
