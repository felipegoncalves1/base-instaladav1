import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { SelecionarEmpresa } from '../pages/SelecionarEmpresa';
import { ProtectedLayout } from '../App';

// "Selecione a empresa" (CTX-01): substitui o modal obrigatório "Escolha a unidade de negócio (BU) de trabalho" — a cobertura do modal (lista,
// escolha conferida pelo servidor, erro anunciado, conteúdo retido até a escolha) passou para a tela própria.

const mockSelectBU = vi.fn();
const mockLogout = vi.fn();
const authState: { value: Record<string, unknown> } = { value: {} };

vi.mock('../context/AuthContext', () => ({
  useAuth: () => authState.value,
}));

const { mockEmpresas } = vi.hoisted(() => ({ mockEmpresas: vi.fn() }));
vi.mock('../services/contextoService', async (original) => ({
  ...(await original<typeof import('../services/contextoService')>()),
  contextoService: { empresas: mockEmpresas, projetos: vi.fn(), escolherEmpresa: vi.fn(), definir: vi.fn() },
}));

const EMPRESAS = [
  { id: 1, codigo: 'ALFA', nome: 'Empresa Alfa', status: 'ATIVA', somente_consulta: false, role_name: 'Administrador', label: 'ALFA - Empresa Alfa' },
  { id: 2, codigo: 'BETA', nome: 'Unidade Beta', status: 'ATIVA', somente_consulta: false, role_name: 'Operador', label: 'BETA - Unidade Beta' },
  { id: 3, codigo: 'GAMA', nome: 'Gama', status: 'INATIVA', somente_consulta: true, role_name: 'Administrador global', label: 'GAMA - Gama (somente consulta)' },
];

function renderPage() {
  return render(<MemoryRouter><SelecionarEmpresa /></MemoryRouter>);
}

async function abrirLista() {
  await waitFor(() => expect(mockEmpresas).toHaveBeenCalled());
  fireEvent.click(screen.getByRole('button', { name: /^Empresa/ }));
}

describe('Selecione a empresa (CTX-01)', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    authState.value = { selectBU: mockSelectBU, logout: mockLogout };
    mockEmpresas.mockResolvedValue(EMPRESAS);
    mockSelectBU.mockResolvedValue(undefined);
  });

  it('mostra a tela no layout do login com as empresas "CÓDIGO - Nome", inclusive a de somente consulta', async () => {
    renderPage();
    expect(screen.getByRole('heading', { name: 'Selecione a empresa' })).toBeInTheDocument();
    await abrirLista();
    expect(await screen.findByRole('option', { name: /ALFA - Empresa Alfa/ })).toBeInTheDocument();
    expect(screen.getByRole('option', { name: /BETA - Unidade Beta/ })).toBeInTheDocument();
    expect(screen.getByRole('option', { name: /GAMA - Gama \(somente consulta\)/ })).toBeInTheDocument();
  });

  it('a busca "B" mostra as empresas com "B" no código ou no nome', async () => {
    renderPage();
    await abrirLista();
    fireEvent.change(await screen.findByRole('combobox'), { target: { value: 'b' } });
    await waitFor(() => expect(screen.queryByRole('option', { name: /GAMA/ })).not.toBeInTheDocument());
    expect(screen.getByRole('option', { name: /BETA - Unidade Beta/ })).toBeInTheDocument();
  });

  it('"Continuar" confirma a escolha no servidor', async () => {
    renderPage();
    await abrirLista();
    fireEvent.click(await screen.findByRole('option', { name: /BETA - Unidade Beta/ }));
    fireEvent.click(screen.getByRole('button', { name: 'Continuar' }));
    await waitFor(() => expect(mockSelectBU).toHaveBeenCalledWith(2));
  });

  it('sem escolha, "Continuar" pede a empresa', async () => {
    renderPage();
    await waitFor(() => expect(mockEmpresas).toHaveBeenCalled());
    fireEvent.click(screen.getByRole('button', { name: 'Continuar' }));
    expect(await screen.findByText('Selecione a empresa.')).toBeInTheDocument();
    expect(mockSelectBU).not.toHaveBeenCalled();
  });

  it('anuncia a recusa do servidor', async () => {
    mockSelectBU.mockRejectedValue({ response: { data: { error: 'A empresa selecionada não está disponível para você.' } } });
    renderPage();
    await abrirLista();
    fireEvent.click(await screen.findByRole('option', { name: /ALFA - Empresa Alfa/ }));
    fireEvent.click(screen.getByRole('button', { name: 'Continuar' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('A empresa selecionada não está disponível para você.');
  });

  it('"Sair" encerra a sessão', async () => {
    renderPage();
    fireEvent.click(screen.getByRole('button', { name: 'Sair' }));
    expect(mockLogout).toHaveBeenCalledTimes(1);
  });
});

// A lista da "Empresa" (relato com print): não pode ser cortada pelo cartão (overflow-hidden), não mostra "Nenhuma empresa disponível" junto
// com as empresas, vem na ordem do código e a busca é por código ou nome.
describe('Selecione a empresa — a lista da Empresa', () => {
  const NUMERADAS = [
    { id: 10, codigo: '10', nome: 'Almaq', status: 'ATIVA', somente_consulta: false, role_name: 'Operador', label: '10 - Almaq' },
    { id: 1, codigo: '01', nome: 'TecnoSet', status: 'ATIVA', somente_consulta: false, role_name: 'Administrador', label: '01 - TecnoSet' },
    { id: 2, codigo: '02', nome: 'Gama Serviços', status: 'ATIVA', somente_consulta: false, role_name: 'Operador', label: '02 - Gama Serviços' },
  ];
  const textos = () => screen.getAllByRole('option').map(o => o.querySelector('span span')?.textContent);

  beforeEach(() => {
    vi.clearAllMocks();
    authState.value = { selectBU: mockSelectBU, logout: mockLogout };
    mockEmpresas.mockResolvedValue(NUMERADAS);
    mockSelectBU.mockResolvedValue(undefined);
  });

  it('abre fora do cartão (portal), na ordem do código, só com as empresas (sem a linha "Nenhuma empresa disponível")', async () => {
    renderPage();
    await abrirLista();
    const lista = await screen.findByRole('listbox');
    expect(document.querySelector('main')!.contains(lista)).toBe(false);
    expect(textos()).toEqual(['01 - TecnoSet', '02 - Gama Serviços', '10 - Almaq']);
    expect(screen.queryByText('Nenhuma empresa disponível')).not.toBeInTheDocument();
    expect(screen.queryByRole('status')).not.toBeInTheDocument();
  });

  it('a busca filtra por código ou nome, e o estado vazio só aparece quando nada é encontrado', async () => {
    renderPage();
    await abrirLista();
    const busca = await screen.findByRole('combobox');
    fireEvent.change(busca, { target: { value: 'almaq' } });
    await waitFor(() => expect(textos()).toEqual(['10 - Almaq']));
    fireEvent.change(busca, { target: { value: '02' } });
    await waitFor(() => expect(textos()).toEqual(['02 - Gama Serviços']));
    expect(screen.queryByRole('status')).not.toBeInTheDocument();
    fireEvent.change(busca, { target: { value: 'xyz' } });
    await waitFor(() => expect(screen.queryAllByRole('option')).toHaveLength(0));
    expect(screen.getByRole('status')).toHaveTextContent('Nenhuma empresa encontrada');
  });

  it('teclado: setas e Enter escolhem; Esc fecha só a lista e devolve o foco ao campo', async () => {
    renderPage();
    await abrirLista();
    const busca = await screen.findByRole('combobox');
    // Sem escolha, o destaque começa na primeira empresa (não há linha "nenhuma"): ↓ vai à segunda.
    expect(busca).toHaveAttribute('aria-activedescendant', screen.getAllByRole('option')[0].id);
    fireEvent.keyDown(busca, { key: 'ArrowDown' });
    fireEvent.keyDown(busca, { key: 'Enter' });
    await waitFor(() => expect(screen.queryByRole('listbox')).not.toBeInTheDocument());
    const campo = screen.getByRole('button', { name: /^Empresa/ });
    expect(campo).toHaveTextContent('02 - Gama Serviços');

    fireEvent.click(campo);
    fireEvent.keyDown(await screen.findByRole('combobox'), { key: 'Escape' });
    await waitFor(() => expect(screen.queryByRole('listbox')).not.toBeInTheDocument());
    await waitFor(() => expect(campo).toHaveFocus());
    fireEvent.click(screen.getByRole('button', { name: 'Continuar' }));
    await waitFor(() => expect(mockSelectBU).toHaveBeenCalledWith(2));
  });
});

describe('Área autenticada antes da escolha (CTX-01)', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mockEmpresas.mockResolvedValue(EMPRESAS);
  });

  it('com mais de uma empresa e nenhuma escolhida, mostra "Selecione a empresa" e nenhum dado nem menu', async () => {
    authState.value = {
      token: 'tok', loading: false, user: { id: 1, name: 'Ana', businessUnits: [] }, requiresBusinessUnitSelection: true,
      selectBU: mockSelectBU, logout: mockLogout,
    };
    render(
      <MemoryRouter initialEntries={['/']}>
        <Routes>
          <Route element={<ProtectedLayout />}>
            <Route path="/" element={<div>Conteúdo principal</div>} />
          </Route>
        </Routes>
      </MemoryRouter>,
    );
    expect(await screen.findByRole('heading', { name: 'Selecione a empresa' })).toBeInTheDocument();
    expect(screen.queryByText('Conteúdo principal')).not.toBeInTheDocument();
    expect(screen.queryByRole('navigation', { name: 'Menu principal' })).not.toBeInTheDocument();
  });
});
