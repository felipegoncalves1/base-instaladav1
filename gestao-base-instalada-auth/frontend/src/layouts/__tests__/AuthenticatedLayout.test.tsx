import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ContextoSwitcher } from '../ContextoSwitcher';
import { AuthenticatedLayout } from '../AuthenticatedLayout';

// Troca do contexto (CTX-04): a janela "Trocar empresa ou Projeto" do cabeçalho e do menu da conta. Substitui o modal obrigatório de BU (a
// escolha depois do login é a tela "Selecione a empresa", testada em tests/SelecionarEmpresa.test.tsx).

const mockSetContext = vi.fn();
const mockLogout = vi.fn();
const authState: { value: Record<string, unknown> } = { value: {} };

vi.mock('../../context/AuthContext', () => ({
  useAuth: () => authState.value,
}));

const { mockEmpresas, mockProjetos } = vi.hoisted(() => ({ mockEmpresas: vi.fn(), mockProjetos: vi.fn() }));
vi.mock('../../services/contextoService', async (original) => ({
  ...(await original<typeof import('../../services/contextoService')>()),
  contextoService: { empresas: mockEmpresas, projetos: mockProjetos, escolherEmpresa: vi.fn(), definir: vi.fn() },
}));

const { mockHasUnsaved } = vi.hoisted(() => ({ mockHasUnsaved: vi.fn(() => false) }));
vi.mock('../../hooks/useUnsavedChangesGuard', async (original) => ({
  ...(await original<typeof import('../../hooks/useUnsavedChangesGuard')>()),
  hasUnsavedChanges: mockHasUnsaved,
}));

const BU_A = { business_unit_id: 1, business_unit_name: 'Empresa Alfa', business_unit_code: 'ALFA', role_id: 1, role_name: 'Administrador' };
const BU_B = { business_unit_id: 2, business_unit_name: 'Empresa Beta', business_unit_code: 'BETA', role_id: 2, role_name: 'Operador' };

const baseAuth = (overrides: Record<string, unknown> = {}) => ({
  user: { id: 10, name: 'Usuário Teste', login: 'teste.user', auth_type: 'local', businessUnits: [BU_A, BU_B] },
  activeBU: BU_A,
  activeProject: { id: 11, codigo: 'P1', nome: 'Projeto Um', label: 'P1 - Projeto Um' },
  somenteConsulta: false,
  permissions: [],
  requiresBusinessUnitSelection: false,
  sessionInactivityMinutes: 30,
  logout: mockLogout,
  setContext: mockSetContext,
  ...overrides,
});

const EMPRESAS = [
  { id: 1, codigo: 'ALFA', nome: 'Empresa Alfa', status: 'ATIVA', somente_consulta: false, role_name: 'Administrador', label: 'ALFA - Empresa Alfa' },
  { id: 2, codigo: 'BETA', nome: 'Empresa Beta', status: 'ATIVA', somente_consulta: false, role_name: 'Operador', label: 'BETA - Empresa Beta' },
];

const projetosDe = (bu: number) => Promise.resolve(bu === 1
  ? [{ id: 11, codigo: 'P1', nome: 'Projeto Um', label: 'P1 - Projeto Um' }, { id: 12, codigo: 'P2', nome: 'Projeto Dois', label: 'P2 - Projeto Dois' }]
  : [{ id: 21, codigo: 'B1', nome: 'Projeto Beta', label: 'B1 - Projeto Beta' }]);

const onChanged = vi.fn();

function renderSwitcher() {
  return render(
    <MemoryRouter>
      <ContextoSwitcher onChanged={onChanged} />
    </MemoryRouter>,
  );
}

async function abrirJanela() {
  fireEvent.click(screen.getByRole('button', { name: /Trocar empresa ou Projeto/i }));
  const dialog = await screen.findByRole('dialog', { name: 'Trocar empresa ou Projeto' });
  await waitFor(() => expect(mockEmpresas).toHaveBeenCalled());
  return dialog;
}

async function escolher(dialog: HTMLElement, campo: string, opcao: string) {
  fireEvent.click(within(dialog).getByRole('button', { name: new RegExp(`^${campo}`) }));
  fireEvent.click(await screen.findByRole('option', { name: new RegExp(opcao) }));
}

describe('ContextoSwitcher (CTX-04)', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    authState.value = baseAuth();
    mockEmpresas.mockResolvedValue(EMPRESAS);
    mockProjetos.mockImplementation(projetosDe);
    mockHasUnsaved.mockReturnValue(false);
    mockSetContext.mockResolvedValue(true);
  });

  it('abre com as caixas Empresa e Projeto no contexto atual', async () => {
    renderSwitcher();
    const dialog = await abrirJanela();
    expect(within(dialog).getByText('Empresa')).toBeInTheDocument();
    expect(within(dialog).getByText('Projeto')).toBeInTheDocument();
    await waitFor(() => expect(mockProjetos).toHaveBeenCalledWith(1));
    expect(within(dialog).getByText('ALFA - Empresa Alfa')).toBeInTheDocument();
    expect(within(dialog).getByText('P1 - Projeto Um')).toBeInTheDocument();
  });

  it('ao mudar a empresa, o Projeto volta a "Todos os Projetos" e a troca vai ao servidor e recarrega a tela', async () => {
    renderSwitcher();
    const dialog = await abrirJanela();
    await escolher(dialog, 'Empresa', 'BETA - Empresa Beta');
    await waitFor(() => expect(mockProjetos).toHaveBeenCalledWith(2));
    expect(within(dialog).getByText('Todos os Projetos')).toBeInTheDocument();

    fireEvent.click(within(dialog).getByRole('button', { name: 'Trocar' }));
    await waitFor(() => expect(mockSetContext).toHaveBeenCalledWith(2, null));
    expect(onChanged).toHaveBeenCalledTimes(1);
  });

  it('o "Projeto" lista "Todos os Projetos" no início e troca para um Projeto da empresa', async () => {
    renderSwitcher();
    const dialog = await abrirJanela();
    await waitFor(() => expect(mockProjetos).toHaveBeenCalledWith(1));
    fireEvent.click(within(dialog).getByRole('button', { name: /^Projeto/ }));
    const opcoes = await screen.findAllByRole('option');
    expect(opcoes[0]).toHaveTextContent('Todos os Projetos');
    fireEvent.click(screen.getByRole('option', { name: /P2 - Projeto Dois/ }));
    fireEvent.click(within(dialog).getByRole('button', { name: 'Trocar' }));
    await waitFor(() => expect(mockSetContext).toHaveBeenCalledWith(1, 12));
  });

  it('o mesmo contexto não faz nada', async () => {
    renderSwitcher();
    const dialog = await abrirJanela();
    await waitFor(() => expect(mockProjetos).toHaveBeenCalled());
    fireEvent.click(within(dialog).getByRole('button', { name: 'Trocar' }));
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Trocar empresa ou Projeto' })).not.toBeInTheDocument());
    expect(mockSetContext).not.toHaveBeenCalled();
    expect(onChanged).not.toHaveBeenCalled();
  });

  it('com alteração não salva: "Voltar" não muda nada e "Descartar e trocar" troca', async () => {
    mockHasUnsaved.mockReturnValue(true);
    renderSwitcher();
    const dialog = await abrirJanela();
    await escolher(dialog, 'Empresa', 'BETA - Empresa Beta');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Trocar' }));

    const aviso = await screen.findByRole('alertdialog', { name: 'Alterações não salvas' });
    fireEvent.click(within(aviso).getByRole('button', { name: 'Voltar' }));
    expect(mockSetContext).not.toHaveBeenCalled();

    fireEvent.click(within(dialog).getByRole('button', { name: 'Trocar' }));
    fireEvent.click(within(await screen.findByRole('alertdialog', { name: 'Alterações não salvas' })).getByRole('button', { name: 'Descartar e trocar' }));
    await waitFor(() => expect(mockSetContext).toHaveBeenCalledWith(2, null));
    expect(onChanged).toHaveBeenCalled();
  });

  it('a recusa do servidor aparece na janela e o contexto não muda', async () => {
    mockSetContext.mockRejectedValue({ response: { data: { error: 'O Projeto selecionado não está disponível para você.' } } });
    renderSwitcher();
    const dialog = await abrirJanela();
    await waitFor(() => expect(mockProjetos).toHaveBeenCalled());
    fireEvent.click(within(dialog).getByRole('button', { name: /^Projeto/ }));
    fireEvent.click(await screen.findByRole('option', { name: /P2 - Projeto Dois/ }));
    fireEvent.click(within(dialog).getByRole('button', { name: 'Trocar' }));
    expect(await within(dialog).findByText('O Projeto selecionado não está disponível para você.')).toBeInTheDocument();
    expect(onChanged).not.toHaveBeenCalled();
  });
});

// As listas da janela (relato com print): a janela era estreita, a lista da Empresa abria dentro do corpo do modal e era cortada pela
// rolagem dele (1 ou 2 itens), e "Nenhuma empresa disponível" aparecia junto com as empresas.
describe('ContextoSwitcher — as listas de Empresa e Projeto', () => {
  const NUMERADAS = [
    { id: 10, codigo: '10', nome: 'Almaq', status: 'ATIVA', somente_consulta: false, role_name: 'Operador', label: '10 - Almaq' },
    { id: 1, codigo: '01', nome: 'TecnoSet', status: 'ATIVA', somente_consulta: false, role_name: 'Administrador', label: '01 - TecnoSet' },
    { id: 2, codigo: '02', nome: 'Gama Serviços', status: 'ATIVA', somente_consulta: false, role_name: 'Operador', label: '02 - Gama Serviços' },
  ];
  const PROJETOS = [
    { id: 30, codigo: 'P10', nome: 'Décimo', label: 'P10 - Décimo' },
    { id: 31, codigo: 'P2', nome: 'Segundo', label: 'P2 - Segundo' },
  ];
  const textos = () => screen.getAllByRole('option').map(o => o.textContent);

  beforeEach(() => {
    vi.clearAllMocks();
    authState.value = baseAuth({ activeProject: null });
    mockEmpresas.mockResolvedValue(NUMERADAS);
    mockProjetos.mockResolvedValue(PROJETOS);
    mockHasUnsaved.mockReturnValue(false);
    mockSetContext.mockResolvedValue(true);
  });

  it('a janela é mais larga e a lista da Empresa abre fora do corpo do modal, na ordem do código, sem "Nenhuma empresa disponível"', async () => {
    renderSwitcher();
    const dialog = await abrirJanela();
    expect(dialog.className).toContain('max-w-xl');
    fireEvent.click(within(dialog).getByRole('button', { name: /^Empresa/ }));
    const lista = await screen.findByRole('listbox');
    expect(dialog.contains(lista)).toBe(false);
    expect(textos()).toEqual(['01 - TecnoSet', '02 - Gama Serviços', '10 - Almaq']);
    expect(screen.queryByText('Nenhuma empresa disponível')).not.toBeInTheDocument();
    expect(screen.queryByRole('status')).not.toBeInTheDocument();
  });

  it('a busca filtra por código ou nome, e o estado vazio só aparece quando nada é encontrado', async () => {
    renderSwitcher();
    const dialog = await abrirJanela();
    fireEvent.click(within(dialog).getByRole('button', { name: /^Empresa/ }));
    const busca = await screen.findByRole('combobox');
    fireEvent.change(busca, { target: { value: 'tecno' } });
    await waitFor(() => expect(textos()).toEqual(['01 - TecnoSet']));
    fireEvent.change(busca, { target: { value: '10' } });
    await waitFor(() => expect(textos()).toEqual(['10 - Almaq']));
    expect(screen.queryByRole('status')).not.toBeInTheDocument();
    fireEvent.change(busca, { target: { value: 'nada disso' } });
    await waitFor(() => expect(screen.queryAllByRole('option')).toHaveLength(0));
    expect(screen.getByRole('status')).toHaveTextContent('Nenhuma empresa encontrada');
  });

  it('Esc fecha só a lista (a janela continua aberta) e devolve o foco ao campo', async () => {
    renderSwitcher();
    const dialog = await abrirJanela();
    const campo = within(dialog).getByRole('button', { name: /^Empresa/ });
    fireEvent.click(campo);
    fireEvent.keyDown(await screen.findByRole('combobox'), { key: 'Escape' });
    await waitFor(() => expect(screen.queryByRole('listbox')).not.toBeInTheDocument());
    expect(screen.getByRole('dialog', { name: 'Trocar empresa ou Projeto' })).toBeInTheDocument();
    await waitFor(() => expect(campo).toHaveFocus());
  });

  it('setas e Enter escolhem a empresa, e o Projeto volta a "Todos os Projetos"', async () => {
    renderSwitcher();
    const dialog = await abrirJanela();
    fireEvent.click(within(dialog).getByRole('button', { name: /^Empresa/ }));
    const busca = await screen.findByRole('combobox');
    // O destaque começa na empresa atual (01 - TecnoSet, id 1); ↓ vai à seguinte.
    expect(busca).toHaveAttribute('aria-activedescendant', screen.getByRole('option', { name: /01 - TecnoSet/ }).id);
    fireEvent.keyDown(busca, { key: 'ArrowDown' });
    fireEvent.keyDown(busca, { key: 'Enter' });
    await waitFor(() => expect(mockProjetos).toHaveBeenCalledWith(2));
    expect(within(dialog).getByRole('button', { name: /^Empresa/ })).toHaveTextContent('02 - Gama Serviços');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Trocar' }));
    await waitFor(() => expect(mockSetContext).toHaveBeenCalledWith(2, null));
  });

  it('Projeto: também fora do modal, com "Todos os Projetos" uma vez só, no início, e os Projetos na ordem do código', async () => {
    renderSwitcher();
    const dialog = await abrirJanela();
    await waitFor(() => expect(mockProjetos).toHaveBeenCalledWith(1));
    fireEvent.click(within(dialog).getByRole('button', { name: /^Projeto/ }));
    const lista = await screen.findByRole('listbox');
    expect(dialog.contains(lista)).toBe(false);
    await waitFor(() => expect(textos()).toEqual(['Todos os Projetos', 'P2 - Segundo', 'P10 - Décimo']));
    fireEvent.change(screen.getByRole('combobox'), { target: { value: 'p10' } });
    await waitFor(() => expect(textos()).toEqual(['P10 - Décimo']));
    fireEvent.click(screen.getByRole('option', { name: /P10 - Décimo/ }));
    fireEvent.click(within(dialog).getByRole('button', { name: 'Trocar' }));
    await waitFor(() => expect(mockSetContext).toHaveBeenCalledWith(1, 30));
  });
});

describe('AuthenticatedLayout — "Trocar empresa ou Projeto" no menu da conta', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    authState.value = baseAuth();
    mockEmpresas.mockResolvedValue(EMPRESAS);
    mockProjetos.mockImplementation(projetosDe);
  });

  it('o item do menu da conta abre a mesma janela', async () => {
    render(
      <MemoryRouter initialEntries={['/']}>
        <AuthenticatedLayout>
          <div>Página protegida</div>
        </AuthenticatedLayout>
      </MemoryRouter>,
    );
    expect(screen.getByText('Página protegida')).toBeInTheDocument();
    const conta = screen.getAllByRole('button', { name: /Usuário Teste/ })[0];
    fireEvent.keyDown(conta, { key: 'ArrowDown' });
    const menu = await screen.findByRole('menu');
    fireEvent.click(within(menu).getByRole('menuitem', { name: 'Trocar empresa ou Projeto' }));
    expect(await screen.findByRole('dialog', { name: 'Trocar empresa ou Projeto' })).toBeInTheDocument();
  });
});
