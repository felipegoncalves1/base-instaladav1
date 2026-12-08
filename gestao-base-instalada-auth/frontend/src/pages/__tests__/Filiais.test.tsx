import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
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
const mockInativar = vi.fn();
const mockReativar = vi.fn();

vi.mock('../../services/filiaisService', () => ({
  filiaisService: {
    list: (...args: any[]) => mockList(...args),
    create: (...args: any[]) => mockCreate(...args),
    update: (...args: any[]) => mockUpdate(...args),
    inativar: (...args: any[]) => mockInativar(...args),
    reativar: (...args: any[]) => mockReativar(...args),
  },
}));

const mockNotify = vi.hoisted(() => ({
  success: vi.fn(), error: vi.fn(), info: vi.fn(), warning: vi.fn(), dismiss: vi.fn(),
}));

vi.mock('../../components/ui/Toast', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../../components/ui/Toast')>();
  return { ...actual, notify: mockNotify };
});

vi.mock('../../components/AppDrawer', () => ({
  AppDrawer: ({ open, children, title, footer }: any) =>
    open ? React.createElement('div', { 'data-testid': 'drawer' },
      React.createElement('h2', null, title),
      children,
      footer,
    ) : null,
}));

vi.mock('../../components/AppModal', () => ({
  AppModal: ({ open, children, title, description, footer }: any) =>
    open ? React.createElement('div', { 'data-testid': 'modal' },
      React.createElement('h2', null, title),
      React.createElement('p', null, description),
      children,
      footer,
    ) : null,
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
    mockInativar.mockResolvedValue({ data: { data: makeFilial({ status: 'INATIVO' }) } });
    mockReativar.mockResolvedValue({ data: { data: makeFilial() } });
  });

  // ── Listagem ────────────────────────────────────────────────────────────────

  it('exibe título Filiais', async () => {
    render(<Filiais />);
    expect(await screen.findByRole('heading', { level: 1, name: /filiais/i })).toBeInTheDocument();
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

  it('exibe CNPJ com máscara mesmo quando gravado só com dígitos', async () => {
    mockList.mockResolvedValue(listResponse([makeFilial({ cnpj: '99888777000166' })]));
    render(<Filiais />);
    expect(await screen.findByText('99.888.777/0001-66')).toBeInTheDocument();
  });

  it('exibe estado vazio quando API retorna lista vazia', async () => {
    mockList.mockResolvedValue(listResponse([]));
    render(<Filiais />);
    expect(await screen.findByText(/nenhuma filial encontrada/i)).toBeInTheDocument();
  });

  it('exibe erro quando API falha, com "Tentar novamente"', async () => {
    mockList.mockRejectedValue({ response: { data: { error: 'Erro de conexão' } } });
    render(<Filiais />);
    expect(await screen.findByText('Erro de conexão')).toBeInTheDocument();
    expect(screen.getByRole('alert')).toHaveTextContent('Não foi possível carregar filiais.');
    mockList.mockResolvedValue(listResponse([makeFilial()]));
    fireEvent.click(screen.getByRole('button', { name: 'Tentar novamente' }));
    expect(await screen.findByText('SP01')).toBeInTheDocument();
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

  it('botões de ação aparecem com can_update e can_delete, nomeados com o registro (sem exclusão)', async () => {
    render(<Filiais />);
    await screen.findByText('SP01');
    expect(screen.getByRole('button', { name: 'Editar filial Filial São Paulo' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Inativar filial Filial São Paulo' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /^Excluir filial/ })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /^Reativar filial/ })).not.toBeInTheDocument(); // a ação que não cabe não aparece
  });

  it('Inativar só com can_delete; Reativar só para a Inativa e com can_update', async () => {
    permissionsConfig = mockPermissions({ can_delete: false });
    mockList.mockResolvedValue(listResponse([makeFilial(), makeFilial({ id: 2, codigo: 'RJ01', nome: 'Filial Rio', status: 'INATIVO' })]));
    render(<Filiais />);
    await screen.findByText('SP01');
    expect(screen.queryByRole('button', { name: 'Inativar filial Filial São Paulo' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Reativar filial Filial Rio' })).toBeInTheDocument();
  });

  it('botão editar não aparece sem can_update', async () => {
    permissionsConfig = mockPermissions({ can_update: false });
    render(<Filiais />);
    await screen.findByText('SP01');
    expect(screen.queryByRole('button', { name: /^Editar filial/ })).not.toBeInTheDocument();
  });

  it('sem editar nem excluir, não há coluna Ações e as colunas ficam alinhadas', async () => {
    permissionsConfig = mockPermissions({ can_update: false, can_delete: false });
    render(<Filiais />);
    await screen.findByText('SP01');
    expect(screen.queryByRole('columnheader', { name: 'Ações' })).not.toBeInTheDocument();
    const headerCells = screen.getAllByRole('columnheader').length;
    expect(within(screen.getAllByRole('row')[1]).getAllByRole('cell')).toHaveLength(headerCells);
  });

  // ── Formulário ──────────────────────────────────────────────────────────────

  it('abre drawer Nova Filial ao clicar no botão', async () => {
    render(<Filiais />);
    await screen.findByText('SP01');
    fireEvent.click(screen.getByRole('button', { name: /nova filial/i }));
    expect(await screen.findByTestId('drawer')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Nova filial' })).toBeInTheDocument();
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

    fireEvent.change(screen.getByLabelText('Código da Filial no ERP'), { target: { value: 'RJ01' } });
    fireEvent.change(screen.getByPlaceholderText(/descrição da filial/i), { target: { value: 'Filial RJ' } });
    fireEvent.click(screen.getByRole('button', { name: /criar filial/i }));

    await waitFor(() => {
      expect(mockCreate).toHaveBeenCalledWith(expect.objectContaining({ codigo: 'RJ01', nome: 'Filial RJ', cnpj: null }));
    });
    expect(mockCreate.mock.calls[0][0]).not.toHaveProperty('status'); // nasce Ativa no servidor
    await waitFor(() => expect(screen.queryByTestId('drawer')).not.toBeInTheDocument());
    expect(mockNotify.success).toHaveBeenCalledWith('Filial criada com sucesso.');
  });

  it('valida todos os obrigatórios de uma vez, junto aos campos, sem chamar a API', async () => {
    render(<Filiais />);
    await screen.findByText('SP01');
    fireEvent.click(screen.getByRole('button', { name: /nova filial/i }));
    await screen.findByTestId('drawer');
    fireEvent.click(screen.getByRole('button', { name: /criar filial/i }));

    expect(await screen.findByText('2 campos precisam de atenção')).toBeInTheDocument();
    expect(screen.getAllByText('O campo Código da Filial no ERP é obrigatório.').length).toBeGreaterThan(0);
    expect(screen.getAllByText('O campo Descrição é obrigatório.').length).toBeGreaterThan(0);
    await waitFor(() => expect(screen.getByLabelText('Código da Filial no ERP')).toHaveAttribute('aria-invalid', 'true'));
    expect(screen.getByLabelText('Descrição')).toHaveAttribute('aria-invalid', 'true');
    expect(mockCreate).not.toHaveBeenCalled();
  });

  it('confere tamanho do código e formato do CNPJ antes de enviar; o formulário não tem Situação', async () => {
    render(<Filiais />);
    await screen.findByText('SP01');
    fireEvent.click(screen.getByRole('button', { name: /nova filial/i }));
    const drawer = await screen.findByTestId('drawer');
    expect(within(drawer).queryByLabelText('Situação')).not.toBeInTheDocument();
    fireEvent.change(screen.getByLabelText('Código da Filial no ERP'), { target: { value: 'X'.repeat(31) } });
    fireEvent.change(screen.getByLabelText('Descrição'), { target: { value: 'Filial' } });
    fireEvent.change(screen.getByLabelText('CNPJ'), { target: { value: '12.ABC' } });
    fireEvent.click(screen.getByRole('button', { name: /criar filial/i }));
    expect((await screen.findAllByText('O campo Código da Filial no ERP permite no máximo 30 caracteres.')).length).toBeGreaterThan(0);
    expect(screen.getAllByText('O CNPJ informado é inválido.').length).toBeGreaterThan(0);
    expect(mockCreate).not.toHaveBeenCalled();
  });

  it('CNPJ alfanumérico digitado em minúsculas vai em maiúsculas e sem máscara', async () => {
    render(<Filiais />);
    await screen.findByText('SP01');
    fireEvent.click(screen.getByRole('button', { name: /nova filial/i }));
    await screen.findByTestId('drawer');
    fireEvent.change(screen.getByLabelText('Código da Filial no ERP'), { target: { value: 'RJ01' } });
    fireEvent.change(screen.getByLabelText('Descrição'), { target: { value: 'Filial RJ' } });
    fireEvent.change(screen.getByLabelText('CNPJ'), { target: { value: '12.abc.345/01de-35' } });
    fireEvent.click(screen.getByRole('button', { name: /criar filial/i }));
    await waitFor(() => expect(mockCreate).toHaveBeenCalledWith(expect.objectContaining({ cnpj: '12ABC34501DE35' })));
  });

  it('erro da API aparece no formulário, anunciado', async () => {
    mockCreate.mockRejectedValue({ response: { data: { error: 'Código já cadastrado.' } } });
    render(<Filiais />);
    await screen.findByText('SP01');
    fireEvent.click(screen.getByRole('button', { name: /nova filial/i }));
    await screen.findByTestId('drawer');
    fireEvent.change(screen.getByLabelText('Código da Filial no ERP'), { target: { value: 'SP01' } });
    fireEvent.change(screen.getByLabelText('Descrição'), { target: { value: 'Outra' } });
    fireEvent.click(screen.getByRole('button', { name: /criar filial/i }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Código já cadastrado.');
    expect(screen.getByTestId('drawer')).toBeInTheDocument();
  });

  it('abre drawer de edição com dados da filial', async () => {
    render(<Filiais />);
    await screen.findByText('SP01');
    fireEvent.click(screen.getByRole('button', { name: 'Editar filial Filial São Paulo' }));
    await screen.findByTestId('drawer');
    expect(screen.getByText('Editar filial')).toBeInTheDocument();
    expect(screen.getByDisplayValue('SP01')).toBeInTheDocument();
    expect(screen.getByDisplayValue('Filial São Paulo')).toBeInTheDocument();
  });

  // ── Inativar e reativar (FIL-01) ────────────────────────────────────────────

  it('inativar pede a justificativa e não chama a API sem ela', async () => {
    render(<Filiais />);
    await screen.findByText('SP01');
    fireEvent.click(screen.getByRole('button', { name: 'Inativar filial Filial São Paulo' }));
    const modal = await screen.findByTestId('modal');
    expect(within(modal).getByRole('heading', { name: 'Inativar filial' })).toBeInTheDocument();
    expect(within(modal).getByText('SP01 - Filial São Paulo')).toBeInTheDocument();
    fireEvent.click(within(modal).getByRole('button', { name: 'Inativar filial' }));
    expect((await within(modal).findAllByText('Informe a justificativa.')).length).toBeGreaterThan(0);
    expect(mockInativar).not.toHaveBeenCalled();
  });

  it('inativar com justificativa chama a API e avisa', async () => {
    render(<Filiais />);
    await screen.findByText('SP01');
    fireEvent.click(screen.getByRole('button', { name: 'Inativar filial Filial São Paulo' }));
    const modal = await screen.findByTestId('modal');
    fireEvent.change(within(modal).getByLabelText('Justificativa'), { target: { value: ' Filial fechada ' } });
    fireEvent.click(within(modal).getByRole('button', { name: 'Inativar filial' }));
    await waitFor(() => expect(mockInativar).toHaveBeenCalledWith(1, 'Filial fechada', undefined));
    await waitFor(() => expect(mockNotify.success).toHaveBeenCalledWith('Filial inativada com sucesso.'));
    await waitFor(() => expect(screen.queryByTestId('modal')).not.toBeInTheDocument());
  });

  it('inativação recusada pela filial em uso lista os ciclos não encerrados', async () => {
    mockInativar.mockRejectedValue({
      response: {
        status: 409,
        data: {
          success: false,
          error: {
            code: 'FILIAL_EM_USO',
            message: 'A filial é usada em ciclos não encerrados e não pode ser inativada.',
            details: [{ code: 'CICLO_NAO_ENCERRADO', ciclo_id: 9, ciclo_codigo: 'BI-2026-000009', status: 'ATIVO', uso: 'NF_ENVIO' }],
          },
        },
      },
    });
    render(<Filiais />);
    await screen.findByText('SP01');
    fireEvent.click(screen.getByRole('button', { name: 'Inativar filial Filial São Paulo' }));
    const modal = await screen.findByTestId('modal');
    fireEvent.change(within(modal).getByLabelText('Justificativa'), { target: { value: 'Fechada' } });
    fireEvent.click(within(modal).getByRole('button', { name: 'Inativar filial' }));
    expect(await within(modal).findByRole('alert')).toHaveTextContent('A filial é usada em ciclos não encerrados e não pode ser inativada.');
    const lista = within(modal).getByTestId('filial-ciclos-em-uso');
    expect(lista).toHaveTextContent('BI-2026-000009');
    expect(lista).toHaveTextContent('filial de saída da NF de Envio');
  });

  it('reativar a filial Inativa com justificativa', async () => {
    mockList.mockResolvedValue(listResponse([makeFilial({ status: 'INATIVO' })]));
    render(<Filiais />);
    await screen.findByText('SP01');
    expect(screen.queryByRole('button', { name: 'Inativar filial Filial São Paulo' })).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Reativar filial Filial São Paulo' }));
    const modal = await screen.findByTestId('modal');
    fireEvent.change(within(modal).getByLabelText('Justificativa'), { target: { value: 'Reaberta' } });
    fireEvent.click(within(modal).getByRole('button', { name: 'Reativar filial' }));
    await waitFor(() => expect(mockReativar).toHaveBeenCalledWith(1, 'Reaberta', undefined));
    await waitFor(() => expect(mockNotify.success).toHaveBeenCalledWith('Filial reativada com sucesso.'));
  });
});
