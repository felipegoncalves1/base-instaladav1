import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import React from 'react';
import { Filiais } from '../Filiais';

// ─── Mocks ───────────────────────────────────────────────────────────────────

vi.mock('react-router-dom', () => ({
  useNavigate: () => vi.fn(),
  useLocation: () => ({ pathname: '/cadastros/filiais' }),
}));

const mockPermissions = (overrides: Record<string, boolean> = {}) => ({
  can_read: true,
  can_create: true,
  can_update: true,
  can_delete: true,
  ...overrides,
});

let permissionsConfig = mockPermissions();

vi.mock('../../context/AuthContext', () => ({
  useAuth: () => ({
    activeBU: { business_unit_id: 1, business_unit_name: 'BU Teste' },
    permissions: [{ module_name: 'filiais', ...permissionsConfig }],
    sessionInactivityMinutes: 30,
  }),
}));

const mockList = vi.fn();
const mockCreate = vi.fn();
const mockUpdate = vi.fn();
const mockRemove = vi.fn();

vi.mock('../../services/filiaisService', () => ({
  filiaisService: {
    list: (...args: any[]) => mockList(...args),
    create: (...args: any[]) => mockCreate(...args),
    update: (...args: any[]) => mockUpdate(...args),
    remove: (...args: any[]) => mockRemove(...args),
  },
}));

vi.mock('../../components/ui/Toast', () => ({
  Toast: ({ toast, onClose }: any) =>
    React.createElement('div', { 'data-testid': `toast-${toast.type}` },
      toast.message,
      React.createElement('button', { onClick: () => onClose(toast.id) }, 'x')
    ),
}));

vi.mock('../../components/AppDrawer', () => ({
  AppDrawer: ({ open, children, title }: any) =>
    open ? React.createElement('div', { 'data-testid': 'drawer' },
      React.createElement('h2', null, title),
      children
    ) : null,
}));

vi.mock('../../components/ConfirmDialog', () => ({
  ConfirmDialog: ({ open, title, message, confirmLabel, onConfirm, onCancel }: any) =>
    open ? React.createElement('div', { 'data-testid': 'confirm-dialog' },
      React.createElement('p', null, title),
      React.createElement('p', { 'data-testid': 'confirm-message' }, message),
      React.createElement('button', { 'data-testid': 'confirm-btn', onClick: onConfirm }, confirmLabel),
      React.createElement('button', { 'data-testid': 'cancel-btn', onClick: onCancel }, 'Cancelar'),
    ) : null,
}));

vi.mock('../../components/ui/SkeletonTable', () => ({
  SkeletonTable: () => React.createElement('div', { 'data-testid': 'skeleton' }),
}));

// ─── Fixtures ─────────────────────────────────────────────────────────────────

const makeFilial = (overrides = {}) => ({
  id: 1,
  business_unit_id: 1,
  codigo: 'SP01',
  nome: 'Filial São Paulo',
  codigo_terceiros: 'ERP-001',
  cnpj: '12.345.678/0001-99',
  inscricao_estadual: null,
  cidade: 'São Paulo',
  estado: 'SP',
  status: 'ATIVO',
  created_at: '2026-01-01T00:00:00Z',
  ...overrides,
});

const listResponse = (items: any[], total?: number) => ({
  data: { data: { data: items, total: total ?? items.length, page: 1, pageSize: 15 } },
});

// ─── Tests ────────────────────────────────────────────────────────────────────

describe('Filiais page', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    permissionsConfig = mockPermissions();
    mockList.mockResolvedValue(listResponse([makeFilial()]));
    mockCreate.mockResolvedValue({ data: { data: makeFilial() } });
    mockUpdate.mockResolvedValue({ data: { data: makeFilial() } });
    mockRemove.mockResolvedValue({});
  });

  // ── Listagem ────────────────────────────────────────────────────────────────

  it('exibe título Filiais', async () => {
    render(<Filiais />);
    expect(await screen.findByRole('heading', { name: /filiais/i })).toBeInTheDocument();
  });

  it('lista filiais retornadas pela API', async () => {
    render(<Filiais />);
    expect(await screen.findByText('SP01')).toBeInTheDocument();
    expect(screen.getByText('Filial São Paulo')).toBeInTheDocument();
  });

  it('exibe Código de Terceiros na tabela', async () => {
    render(<Filiais />);
    await screen.findByText('SP01');
    expect(screen.getByText('ERP-001')).toBeInTheDocument();
  });

  it('exibe estado vazio quando API retorna lista vazia', async () => {
    mockList.mockResolvedValue(listResponse([]));
    render(<Filiais />);
    expect(await screen.findByText(/nenhuma filial encontrada/i)).toBeInTheDocument();
  });

  it('exibe erro quando API falha', async () => {
    mockList.mockRejectedValue({ response: { data: { error: 'Erro de conexão' } } });
    render(<Filiais />);
    expect(await screen.findByText('Erro de conexão')).toBeInTheDocument();
  });

  it('exibe informação de paginação', async () => {
    mockList.mockResolvedValue(listResponse([makeFilial()], 1));
    render(<Filiais />);
    expect(await screen.findByTestId('pagination-info')).toHaveTextContent('1 filial');
  });

  // ── Permissões ──────────────────────────────────────────────────────────────

  it('botão Nova Filial aparece com can_create=true', async () => {
    render(<Filiais />);
    await screen.findByText('SP01');
    expect(screen.getByRole('button', { name: /nova filial/i })).toBeInTheDocument();
  });

  it('botão Nova Filial não aparece sem can_create', async () => {
    permissionsConfig = mockPermissions({ can_create: false });
    render(<Filiais />);
    await screen.findByText('SP01');
    expect(screen.queryByRole('button', { name: /nova filial/i })).not.toBeInTheDocument();
  });

  it('botões de ação aparecem com can_update e can_delete', async () => {
    render(<Filiais />);
    await screen.findByText('SP01');
    expect(screen.getByTitle('Editar')).toBeInTheDocument();
    expect(screen.getByTitle('Remover')).toBeInTheDocument();
  });

  it('botão editar não aparece sem can_update', async () => {
    permissionsConfig = mockPermissions({ can_update: false });
    render(<Filiais />);
    await screen.findByText('SP01');
    expect(screen.queryByTitle('Editar')).not.toBeInTheDocument();
  });

  // ── Formulário ──────────────────────────────────────────────────────────────

  it('abre drawer Nova Filial ao clicar no botão', async () => {
    render(<Filiais />);
    await screen.findByText('SP01');
    fireEvent.click(screen.getByRole('button', { name: /nova filial/i }));
    expect(await screen.findByTestId('drawer')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Nova Filial' })).toBeInTheDocument();
  });

  it('Código de Terceiros aparece no formulário', async () => {
    render(<Filiais />);
    await screen.findByText('SP01');
    fireEvent.click(screen.getByRole('button', { name: /nova filial/i }));
    await screen.findByTestId('drawer');
    expect(screen.getByPlaceholderText(/código no sistema legado/i)).toBeInTheDocument();
  });

  it('não exibe label "Código Protheus" em nenhum lugar', async () => {
    render(<Filiais />);
    await screen.findByText('SP01');
    fireEvent.click(screen.getByRole('button', { name: /nova filial/i }));
    await screen.findByTestId('drawer');
    expect(screen.queryByText(/protheus/i)).not.toBeInTheDocument();
  });

  it('criar filial envia payload e fecha drawer', async () => {
    render(<Filiais />);
    await screen.findByText('SP01');
    fireEvent.click(screen.getByRole('button', { name: /nova filial/i }));
    await screen.findByTestId('drawer');

    fireEvent.change(screen.getByPlaceholderText(/ex: sp01/i), { target: { value: 'RJ01' } });
    fireEvent.change(screen.getByPlaceholderText(/nome completo da filial/i), { target: { value: 'Filial RJ' } });
    fireEvent.click(screen.getByRole('button', { name: /criar filial/i }));

    await waitFor(() => {
      expect(mockCreate).toHaveBeenCalledWith(expect.objectContaining({ codigo: 'RJ01', nome: 'Filial RJ' }));
    });
  });

  it('abre drawer de edição com dados da filial', async () => {
    render(<Filiais />);
    await screen.findByText('SP01');
    fireEvent.click(screen.getByTitle('Editar'));
    await screen.findByTestId('drawer');
    expect(screen.getByText('Editar Filial')).toBeInTheDocument();
    expect(screen.getByDisplayValue('SP01')).toBeInTheDocument();
    expect(screen.getByDisplayValue('Filial São Paulo')).toBeInTheDocument();
  });

  // ── Inativar ────────────────────────────────────────────────────────────────

  it('abre diálogo de confirmação ao clicar em Remover', async () => {
    render(<Filiais />);
    await screen.findByText('SP01');
    fireEvent.click(screen.getByTitle('Remover'));
    expect(await screen.findByTestId('confirm-dialog')).toBeInTheDocument();
  });

  it('mensagem de confirmação menciona inativar e histórico dos ciclos', async () => {
    render(<Filiais />);
    await screen.findByText('SP01');
    fireEvent.click(screen.getByTitle('Remover'));
    await screen.findByTestId('confirm-dialog');
    const msg = screen.getByTestId('confirm-message').textContent ?? '';
    expect(msg.toLowerCase()).toContain('inativar');
    expect(msg.toLowerCase()).toContain('histórico');
  });

  it('confirmar inativar chama filiaisService.remove', async () => {
    render(<Filiais />);
    await screen.findByText('SP01');
    fireEvent.click(screen.getByTitle('Remover'));
    await screen.findByTestId('confirm-dialog');
    fireEvent.click(screen.getByTestId('confirm-btn'));
    await waitFor(() => expect(mockRemove).toHaveBeenCalledWith(1));
  });
});
