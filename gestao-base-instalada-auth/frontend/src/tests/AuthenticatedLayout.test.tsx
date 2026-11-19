import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { AuthenticatedLayout } from '../layouts/AuthenticatedLayout';

// â”€â”€â”€ Mocks â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

vi.mock('../assets/logo.svg', () => ({ default: 'logo.svg' }));

// Full admin permissions so ALL menu items render
const FULL_PERMS = [
  'dashboard','base_instalada','ativos','projetos','contratos','clientes',
  'fabricantes','tecnologias','tipos_ativo','modelos_ativo',
  'usuarios','papeis_permissoes','business_units','smtp','auditoria','seguranca',
  'configuracoes_ldap','aprovacao_usuarios',
].map(mod => ({ module_name: mod, can_read: true, can_create: true, can_update: true, can_delete: true }));

const makeAuthContext = (overrides = {}) => ({
  user: { name: 'Felipe Teste', login: 'fteste', businessUnits: [{ business_unit_id: 1, business_unit_name: 'BU Principal', business_unit_code: 'BUP', role_id: 1, role_name: 'Administrador' }] },
  activeBU: { business_unit_id: 1, business_unit_name: 'BU Principal', business_unit_code: 'BUP', role_id: 1, role_name: 'Administrador' },
  permissions: FULL_PERMS,
  logout: vi.fn(),
  selectBU: vi.fn(),
  requiresBusinessUnitSelection: false,
  token: 'tok',
  loading: false,
  ...overrides,
});

vi.mock('../context/AuthContext', () => ({
  useAuth: vi.fn(),
}));

import { useAuth } from '../context/AuthContext';

function renderLayout(path = '/') {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <AuthenticatedLayout>
        <div>Conteúdo principal</div>
      </AuthenticatedLayout>
    </MemoryRouter>
  );
}

// â”€â”€â”€ Setup â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

beforeEach(() => {
  vi.clearAllMocks();
  localStorage.clear();
  vi.mocked(useAuth).mockReturnValue(makeAuthContext() as any);
});

// â”€â”€â”€ Sidebar estrutura â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

describe('AuthenticatedLayout - Sidebar', () => {
  it('renderiza o menu lateral com item Início', () => {
    renderLayout();
    expect(screen.getByText('Início')).toBeInTheDocument();
  });

  it('renderiza item Dashboard quando permissão existe', () => {
    renderLayout();
    expect(screen.getByText('Dashboard')).toBeInTheDocument();
  });

  it('renderiza item Base Instalada', () => {
    renderLayout();
    expect(screen.getByText('Base Instalada')).toBeInTheDocument();
  });

  it('renderiza nome e login do usuário no rodapé', () => {
    renderLayout();
    expect(screen.getByText('Felipe Teste')).toBeInTheDocument();
    expect(screen.getByText('fteste')).toBeInTheDocument();
  });

  it('exibe botão de logout', () => {
    renderLayout();
    expect(screen.getByTitle('Encerrar Sessão')).toBeInTheDocument();
  });
});

// â”€â”€â”€ Menus fechados por padrão na rota raiz â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

describe('AuthenticatedLayout - Menus fechados por padrão', () => {
  it('submenu Configurações não está expandido por padrão na rota /', () => {
    renderLayout('/');
    expect(screen.queryByText('Usuários')).not.toBeInTheDocument();
    expect(screen.queryByText('Papéis e Permissões')).not.toBeInTheDocument();
  });

  it('submenu Cadastros não está expandido por padrão na rota /', () => {
    renderLayout('/');
    expect(screen.queryByText('Fabricantes')).not.toBeInTheDocument();
    expect(screen.queryByText('Tecnologias')).not.toBeInTheDocument();
  });
});

// â”€â”€â”€ Menus auto-expandem na rota correta â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

describe('AuthenticatedLayout - Auto-expand por rota', () => {
  it('submenu Configurações expande automaticamente em /settings/users', () => {
    renderLayout('/settings/users');
    expect(screen.getByText('Usuários')).toBeInTheDocument();
  });

  it('submenu Cadastros expande automaticamente em /cadastros/fabricantes', () => {
    renderLayout('/cadastros/fabricantes');
    expect(screen.getByText('Fabricantes')).toBeInTheDocument();
  });
});

// â”€â”€â”€ Toggle de menus â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

describe('AuthenticatedLayout - Toggle de menus', () => {
  it('clicar em Configurações expande o submenu', () => {
    renderLayout('/');
    const configBtn = screen.getByRole('button', { name: /configurações/i });
    fireEvent.click(configBtn);
    expect(screen.getByText('Usuários')).toBeInTheDocument();
  });

  it('clicar em Cadastros expande o submenu', () => {
    renderLayout('/');
    const cadastrosBtn = screen.getByRole('button', { name: /cadastros/i });
    fireEvent.click(cadastrosBtn);
    expect(screen.getByText('Fabricantes')).toBeInTheDocument();
  });

  it('clicar duas vezes em Configurações fecha o submenu', () => {
    renderLayout('/');
    const configBtn = screen.getByRole('button', { name: /configurações/i });
    fireEvent.click(configBtn);
    expect(screen.getByText('Usuários')).toBeInTheDocument();
    fireEvent.click(configBtn);
    expect(screen.queryByText('Usuários')).not.toBeInTheDocument();
  });
});

// ─── Sidebar colapso ─────────────────────────────────────────────────────────

describe('AuthenticatedLayout - Sidebar colapso', () => {
  it('exibe botão Recolher menu quando sidebar está expandida', () => {
    renderLayout();
    expect(screen.getByTitle('Recolher menu')).toBeInTheDocument();
  });

  it('sidebar recolhe ao clicar no botão Recolher menu', () => {
    renderLayout();
    fireEvent.click(screen.getByTitle('Recolher menu'));
    // After collapse, items like “Base Instalada” text are removed from DOM
    expect(screen.queryByText('Base Instalada')).not.toBeInTheDocument();
  });

  it('botão muda para Expandir menu após recolher', () => {
    renderLayout();
    fireEvent.click(screen.getByTitle('Recolher menu'));
    expect(screen.getByTitle('Expandir menu')).toBeInTheDocument();
  });

  it('sidebar expande ao clicar no botão Expandir menu', () => {
    renderLayout();
    fireEvent.click(screen.getByTitle('Recolher menu'));
    expect(screen.queryByText('Base Instalada')).not.toBeInTheDocument();
    fireEvent.click(screen.getByTitle('Expandir menu'));
    expect(screen.getByText('Base Instalada')).toBeInTheDocument();
  });

  it('botão de logout permanece visível quando sidebar está recolhida', () => {
    renderLayout();
    fireEvent.click(screen.getByTitle('Recolher menu'));
    expect(screen.getByTitle('Encerrar Sessão')).toBeInTheDocument();
  });

  it('itens de texto do menu ficam ocultos quando sidebar está recolhida', () => {
    renderLayout();
    fireEvent.click(screen.getByTitle('Recolher menu'));
    expect(screen.queryByText('Dashboard')).not.toBeInTheDocument();
    expect(screen.queryByText('Início')).not.toBeInTheDocument();
  });
});

// ─── BU switcher ──────────────────────────────────────────────────────────────

describe('AuthenticatedLayout - BU Switcher', () => {
  it('exibe nome da BU ativa no header', () => {
    renderLayout();
    expect(screen.getByText(/BU Principal/)).toBeInTheDocument();
  });
});

// â”€â”€â”€ Conteúdo principal â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

describe('AuthenticatedLayout - Conteúdo', () => {
  it('renderiza children corretamente', () => {
    renderLayout();
    expect(screen.getByText('Conteúdo principal')).toBeInTheDocument();
  });

  it('não renderiza conteúdo quando BU é obrigatória e não selecionada', () => {
    vi.mocked(useAuth).mockReturnValue(makeAuthContext({
      requiresBusinessUnitSelection: true,
      activeBU: null,
      user: {
        name: 'Felipe Teste',
        login: 'fteste',
        businessUnits: [
          { business_unit_id: 1, business_unit_name: 'BU A', business_unit_code: 'BUA', role_id: 1, role_name: 'Administrador' },
          { business_unit_id: 2, business_unit_name: 'BU B', business_unit_code: 'BUB', role_id: 1, role_name: 'Operador' },
        ],
      },
    }) as any);
    renderLayout();
    expect(screen.queryByText('Conteúdo principal')).not.toBeInTheDocument();
  });
});
