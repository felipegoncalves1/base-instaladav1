/**
 * Home.test.tsx
 * Tests for the redesigned Home page (central operacional)
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { Home } from '../pages/Home';

// ─── Mocks ────────────────────────────────────────────────────────────────────

vi.mock('../context/AuthContext', () => ({
  useAuth: vi.fn(),
}));

vi.mock('../services/api', () => ({
  default: { get: vi.fn(), post: vi.fn(), delete: vi.fn() },
}));

const mockUseFavorites = vi.fn().mockReturnValue({
  favorites: [],
  loading: false,
  toggling: null,
  isFavorited: () => false,
  toggle: vi.fn().mockResolvedValue(true),
  reload: vi.fn(),
});

vi.mock('../hooks/useFavorites', () => ({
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
  return render(<MemoryRouter><Home /></MemoryRouter>);
}

beforeEach(() => {
  vi.clearAllMocks();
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

  it('mostra tipo de autenticação (Senha Local)', async () => {
    renderHome();
    await waitFor(() => {
      expect(screen.getByText('Senha Local')).toBeInTheDocument();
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

  it('mostra seção "Ações Rápidas"', async () => {
    renderHome();
    await waitFor(() => {
      expect(screen.getByText('Ações Rápidas')).toBeInTheDocument();
    });
  });

  it('não mostra ações quando quickActions é vazio', async () => {
    vi.mocked(api.get).mockResolvedValue({ data: { data: { ...MOCK_HOME, quickActions: [] } } });
    renderHome();
    await waitFor(() => {
      expect(screen.queryByText('Ações Rápidas')).not.toBeInTheDocument();
    });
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
      expect(screen.getByText('Meus Favoritos')).toBeInTheDocument();
    });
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
    expect(screen.getByText(/Nenhuma Business Unit ativa/)).toBeInTheDocument();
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
