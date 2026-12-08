/**
 * Home.test.tsx
 * Tests for the redesigned Home page (central operacional)
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { Home } from '../pages/Home';
import { AppToaster } from '../components/ui/Toast';

// ─── Mocks ────────────────────────────────────────────────────────────────────

vi.mock('../context/AuthContext', () => ({
  useAuth: vi.fn(),
}));

vi.mock('../services/api', () => ({
  default: { get: vi.fn(), post: vi.fn(), delete: vi.fn() },
}));

const DEFAULT_FAVORITES_HOOK = {
  favorites: [],
  loading: false,
  toggling: null,
  isFavorited: () => false,
  toggle: vi.fn().mockResolvedValue(true),
  error: null,
  reload: vi.fn(),
};

const mockUseFavorites = vi.fn().mockReturnValue(DEFAULT_FAVORITES_HOOK);

vi.mock('../hooks/useFavorites', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../hooks/useFavorites')>()),
  useFavorites: () => mockUseFavorites(),
}));

import { useAuth } from '../context/AuthContext';
import api from '../services/api';

const MOCK_ACTIVE_BU = {
  business_unit_id: 1, business_unit_name: 'BU Teste', business_unit_code: 'BT', role_id: 1, role_name: 'Administrador',
};

const MOCK_USER = {
  name: 'Felipe Teste', login: 'fteste', email: 'ft@t.com', auth_type: 'local',
  businessUnits: [MOCK_ACTIVE_BU],
};

const MOCK_HOME = {
  welcome: {
    userName: 'Felipe Teste',
    activeBusinessUnit: { id: 1, name: 'BU Teste' },
    roleName: 'Administrador',
    authType: 'Senha Local',
    businessUnitsCount: 1,
    accessMode: 'GLOBAL_BU',
    authorizedProjectsCount: null,
  },
  quickActions: [
    { key: 'ver_dashboard', label: 'Dashboard', route: '/dashboard', moduleName: 'dashboard', icon: 'layout-dashboard' },
    { key: 'ver_base',      label: 'Base Instalada', route: '/base-instalada', moduleName: 'base_instalada', icon: 'database' },
    { key: 'novo_ciclo',    label: 'Novo Ciclo', route: '/base-instalada', moduleName: 'base_instalada', icon: 'plus-circle' },
  ],
  pending: [
    { key: 'ciclos_devolucao', label: '2 ciclos em processo de devolução', count: 2, description: 'Desc', route: '/base-instalada', severity: 'danger' },
  ],
  authorizedProjects: {
    mode: 'GLOBAL_BU',
    message: 'Você possui acesso a todos os projetos da BU ativa.',
    items: [{ id: 1, codigo_projeto: 'PJ-001', nome_projeto: 'Projeto Alpha', status: 'ATIVO' }],
  },
  favorites: [
    { id: 1, type: 'MENU', key: 'base_instalada', label: 'Base Instalada', route: '/base-instalada', icon: 'database', module_name: 'base_instalada' },
  ],
};

function makeAuth(overrides = {}) {
  return { user: MOCK_USER, activeBU: MOCK_ACTIVE_BU, permissions: [], logout: vi.fn(), selectBU: vi.fn(), requiresBusinessUnitSelection: false, token: 'tok', loading: false, ...overrides };
}

function renderHome() {
  return render(<MemoryRouter><AppToaster /><Home /></MemoryRouter>);
}

beforeEach(() => {
  vi.clearAllMocks();
  mockUseFavorites.mockReturnValue(DEFAULT_FAVORITES_HOOK);
  vi.mocked(useAuth).mockReturnValue(makeAuth() as any);
  vi.mocked(api.get).mockResolvedValue({ data: { data: MOCK_HOME } });
});

// ─── Boas-vindas ──────────────────────────────────────────────────────────────

describe('Home — boas-vindas inteligente', () => {
  it('mostra saudação com nome do usuário', async () => {
    renderHome();
    await waitFor(() => {
      expect(screen.getByText(/Felipe/)).toBeInTheDocument();
    });
  });

  it('a saudação é o único h1 da página (UX-003)', async () => {
    renderHome();
    await waitFor(() => screen.getByText(/Felipe/));
    const headings = screen.getAllByRole('heading', { level: 1 });
    expect(headings).toHaveLength(1);
    expect(headings[0]).toHaveTextContent(/Felipe!/);
  });

  it('mostra nome da BU ativa', async () => {
    renderHome();
    await waitFor(() => {
      expect(screen.getByText(/BU Teste/)).toBeInTheDocument();
    });
  });

  it('mostra papel ativo (Administrador)', async () => {
    renderHome();
    await waitFor(() => {
      expect(screen.getAllByText('Administrador').length).toBeGreaterThan(0);
    });
  });

  it('mostra tipo de login com o termo do glossário (D-16: "Local")', async () => {
    renderHome();
    await waitFor(() => {
      expect(screen.getByText('Local')).toBeInTheDocument();
    });
    expect(screen.queryByText('Senha Local')).not.toBeInTheDocument();
  });

  it('mostra "Rede (AD)" para usuário de rede', async () => {
    vi.mocked(api.get).mockResolvedValue({ data: { data: { ...MOCK_HOME, welcome: { ...MOCK_HOME.welcome, authType: 'AD / LDAP' } } } });
    renderHome();
    await waitFor(() => {
      expect(screen.getByText('Rede (AD)')).toBeInTheDocument();
    });
  });

  it('mostra escopo GLOBAL_BU', async () => {
    renderHome();
    await waitFor(() => {
      // Appears in welcome card scope text
      const elements = screen.getAllByText(/acesso a todos os projetos/i);
      expect(elements.length).toBeGreaterThan(0);
    });
  });
});

// ─── Ações rápidas ────────────────────────────────────────────────────────────

describe('Home — ações rápidas', () => {
  it('mostra ações retornadas pela API', async () => {
    renderHome();
    await waitFor(() => {
      // getAllByText handles duplicates (e.g. "Dashboard" in actions + favorites)
      expect(screen.getAllByText('Dashboard').length).toBeGreaterThan(0);
      expect(screen.getAllByText('Base Instalada').length).toBeGreaterThan(0);
      expect(screen.getByText('Novo Ciclo')).toBeInTheDocument();
    });
  });

  it('mostra seção "Ações rápidas"', async () => {
    renderHome();
    await waitFor(() => {
      expect(screen.getByRole('heading', { name: 'Ações rápidas' })).toBeInTheDocument();
    });
  });

  it('não mostra ações quando quickActions é vazio', async () => {
    vi.mocked(api.get).mockResolvedValue({ data: { data: { ...MOCK_HOME, quickActions: [] } } });
    renderHome();
    await waitFor(() => screen.getByText(/Felipe/));
    expect(screen.queryByText('Ações rápidas')).not.toBeInTheDocument();
  });

  it('cada ação é um link para o destino direto informado pelo catálogo (D-20)', async () => {
    const catalogo = [
      { key: 'novo_ciclo', label: 'Novo ciclo', description: 'Registrar a instalação de um equipamento', route: '/base-instalada/geral', moduleName: 'base_instalada', icon: 'plus-circle' },
      { key: 'novo_ativo', label: 'Novo ativo', description: 'Cadastrar um equipamento', route: '/ativos?action=new', moduleName: 'ativos', icon: 'hard-drive' },
      { key: 'aprovar_usuarios', label: 'Aprovar usuários', description: 'Analisar solicitações de acesso', route: '/aprovacoes/usuarios', moduleName: 'aprovacao_usuarios', icon: 'user-check' },
    ];
    vi.mocked(api.get).mockResolvedValue({ data: { data: { ...MOCK_HOME, quickActions: catalogo } } });
    renderHome();
    const novoAtivo = await screen.findByRole('link', { name: /Novo ativo/ });
    expect(novoAtivo).toHaveAttribute('href', '/ativos?action=new');
    expect(screen.getByRole('link', { name: /Novo ciclo/ })).toHaveAttribute('href', '/base-instalada/geral');
    expect(screen.getByRole('link', { name: /Aprovar usuários/ })).toHaveAttribute('href', '/aprovacoes/usuarios');
    // A intenção aparece junto do rótulo
    expect(screen.getByText('Cadastrar um equipamento')).toBeInTheDocument();
  });
});

// ─── Pendências ───────────────────────────────────────────────────────────────

describe('Home — pendências', () => {
  it('mostra pendências retornadas pela API', async () => {
    renderHome();
    await waitFor(() => {
      expect(screen.getByText(/ciclos em processo de devolução/)).toBeInTheDocument();
    });
  });

  it('pendência é um link para a lista correspondente', async () => {
    vi.mocked(api.get).mockResolvedValue({ data: { data: { ...MOCK_HOME, pending: [
      { key: 'usuarios_pendentes', label: '2 usuários aguardando aprovação', count: 2, description: 'Solicitações aguardando análise administrativa', route: '/aprovacoes/usuarios', severity: 'warning' },
    ] } } });
    renderHome();
    const link = await screen.findByRole('link', { name: /usuários aguardando aprovação/ });
    expect(link).toHaveAttribute('href', '/aprovacoes/usuarios');
  });

  it('mostra "Tudo em dia" quando não há pendências', async () => {
    vi.mocked(api.get).mockResolvedValue({ data: { data: { ...MOCK_HOME, pending: [] } } });
    renderHome();
    await waitFor(() => {
      expect(screen.getByText('Tudo em dia!')).toBeInTheDocument();
    });
  });
});

// ─── Projetos autorizados ─────────────────────────────────────────────────────

describe('Home — projetos autorizados', () => {
  it('mostra mensagem de acesso global em GLOBAL_BU', async () => {
    renderHome();
    await waitFor(() => {
      const elements = screen.getAllByText(/acesso a todos os projetos/i);
      expect(elements.length).toBeGreaterThan(0);
    });
  });

  it('mostra projetos da BU', async () => {
    renderHome();
    await waitFor(() => {
      expect(screen.getByText('Projeto Alpha')).toBeInTheDocument();
    });
  });

  it('pesquisa de projeto ignora acentos e tem rótulo acessível', async () => {
    vi.mocked(api.get).mockResolvedValue({ data: { data: { ...MOCK_HOME, authorizedProjects: {
      ...MOCK_HOME.authorizedProjects,
      items: [
        { id: 1, codigo_projeto: 'PJ-001', nome_projeto: 'Projeto Alpha', status: 'ATIVO' },
        { id: 2, codigo_projeto: 'PJ-002', nome_projeto: 'Implantação São Paulo', status: 'ATIVO' },
      ],
    } } } });
    renderHome();
    const busca = await screen.findByLabelText('Pesquisar projeto');
    fireEvent.change(busca, { target: { value: 'sao paulo' } });
    expect(screen.getByText('Implantação São Paulo')).toBeInTheDocument();
    expect(screen.queryByText('Projeto Alpha')).not.toBeInTheDocument();
  });

  it('mostra mensagem quando PROJECT_RESTRICTED sem projetos', async () => {
    vi.mocked(api.get).mockResolvedValue({ data: { data: { ...MOCK_HOME, authorizedProjects: { mode: 'PROJECT_RESTRICTED', message: 'Nenhum projeto.', items: [] } } } });
    renderHome();
    await waitFor(() => {
      expect(screen.getByText('Nenhum projeto autorizado')).toBeInTheDocument();
    });
  });
});

// ─── Favoritos ────────────────────────────────────────────────────────────────

describe('Home — favoritos', () => {
  it('mostra favorito quando lista não está vazia', async () => {
    // Override mockUseFavorites to return a non-empty list
    mockUseFavorites.mockReturnValueOnce({
      favorites: [{ id: 1, type: 'MENU', key: 'base_instalada', label: 'Base Instalada', route: '/base-instalada', icon: 'database', module_name: 'base_instalada' }],
      loading: false, toggling: null, isFavorited: () => true, toggle: vi.fn().mockResolvedValue(false), reload: vi.fn(),
    });
    renderHome();
    await waitFor(() => {
      expect(screen.getByRole('heading', { name: 'Meus favoritos' })).toBeInTheDocument();
    });
  });

  it('falha ao remover favorito: mostra erro e mantém o favorito (UX-026)', async () => {
    const toggle = vi.fn().mockResolvedValue(null);
    mockUseFavorites.mockReturnValue({
      ...DEFAULT_FAVORITES_HOOK,
      favorites: [{ id: 1, type: 'MENU', key: 'base_instalada', label: 'Base Instalada', route: '/base-instalada', icon: 'database', module_name: 'base_instalada' }],
      isFavorited: () => true,
      toggle,
    });
    renderHome();
    const remover = await screen.findByRole('button', { name: 'Remover Base Instalada dos favoritos' });
    fireEvent.click(remover);

    await waitFor(() => {
      expect(screen.getByText('Não foi possível atualizar os favoritos. Tente novamente.')).toBeInTheDocument();
    });
    expect(toggle).toHaveBeenCalledWith(expect.objectContaining({ key: 'base_instalada', type: 'MENU' }));
    expect(screen.queryByText('Removido dos favoritos.')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Remover Base Instalada dos favoritos' })).toBeInTheDocument();
  });

  it('remoção bem-sucedida tira o favorito da lista', async () => {
    const toggle = vi.fn().mockResolvedValue(false);
    mockUseFavorites.mockReturnValue({ ...DEFAULT_FAVORITES_HOOK, toggle });
    renderHome();
    const remover = await screen.findByRole('button', { name: 'Remover Base Instalada dos favoritos' });
    fireEvent.click(remover);
    await waitFor(() => {
      expect(screen.queryByRole('button', { name: 'Remover Base Instalada dos favoritos' })).not.toBeInTheDocument();
    });
    expect(screen.getByText(/Nenhum favorito ainda/)).toBeInTheDocument();
  });

  it('mostra estado vazio de favoritos quando sem nenhum', async () => {
    vi.mocked(api.get).mockResolvedValue({ data: { data: { ...MOCK_HOME, favorites: [] } } });
    renderHome();
    await waitFor(() => {
      expect(screen.getByText(/Nenhum favorito ainda/)).toBeInTheDocument();
      expect(screen.getByText(/Use a estrela/)).toBeInTheDocument();
    });
  });
});

// ─── Estado sem BU ────────────────────────────────────────────────────────────

describe('Home — sem BU ativa', () => {
  it('mostra mensagem quando não há BU ativa', () => {
    vi.mocked(useAuth).mockReturnValue(makeAuth({ activeBU: null }) as any);
    renderHome();
    expect(screen.getByText(/Nenhuma unidade de negócio \(BU\) ativa/)).toBeInTheDocument();
  });
});

// ─── Loading e erro ───────────────────────────────────────────────────────────

describe('Home — loading e erro', () => {
  it('mostra skeleton durante carregamento', () => {
    vi.mocked(api.get).mockImplementation(() => new Promise(() => {}));
    renderHome();
    expect(document.querySelector('[data-skeleton]')).toBeInTheDocument();
  });

  it('mostra erro amigável quando API falha', async () => {
    vi.mocked(api.get).mockRejectedValue({ response: { data: { error: 'Erro de teste' } } });
    renderHome();
    await waitFor(() => {
      expect(screen.getByText('Erro de teste')).toBeInTheDocument();
    });
    const alerta = screen.getAllByRole('alert').find(el => el.textContent?.includes('Não foi possível carregar a tela Início.'));
    expect(alerta).toBeDefined();
  });

  it('botão "Tentar novamente" recarrega os dados', async () => {
    vi.mocked(api.get).mockRejectedValueOnce({ response: { data: { error: 'Erro' } } }).mockResolvedValueOnce({ data: { data: MOCK_HOME } });
    renderHome();
    await waitFor(() => screen.getByText('Tentar novamente'));
    fireEvent.click(screen.getByText('Tentar novamente'));
    await waitFor(() => {
      expect(vi.mocked(api.get)).toHaveBeenCalledTimes(2);
    });
  });
});
