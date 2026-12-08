import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, within, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { AuthenticatedLayout } from '../layouts/AuthenticatedLayout';

// ─── Mocks ──────────────────────────────────────────────────────────────────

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
  sessionInactivityMinutes: 30,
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

const nav = () => screen.getByRole('navigation', { name: 'Menu principal' });

// ─── Setup ──────────────────────────────────────────────────────────────────

beforeEach(() => {
  vi.clearAllMocks();
  localStorage.clear();
  vi.mocked(useAuth).mockReturnValue(makeAuthContext() as any);
});

// ─── Sidebar estrutura ──────────────────────────────────────────────────────

describe('AuthenticatedLayout - Sidebar', () => {
  it('renderiza o menu lateral com item Início', () => {
    renderLayout();
    expect(within(nav()).getByText('Início')).toBeInTheDocument();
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

// ─── Menus fechados por padrão na rota raiz ─────────────────────────────────

describe('AuthenticatedLayout - Menus fechados por padrão', () => {
  it('submenu Configurações não está expandido por padrão na rota /', () => {
    renderLayout('/');
    expect(screen.queryByText('Usuários')).not.toBeInTheDocument();
    expect(screen.queryByText('Perfis e Permissões')).not.toBeInTheDocument();
  });

  it('submenu Cadastros não está expandido por padrão na rota /', () => {
    renderLayout('/');
    expect(screen.queryByText('Fabricantes')).not.toBeInTheDocument();
    expect(screen.queryByText('Tecnologias de Equipamento')).not.toBeInTheDocument();
  });
});

// ─── Menus auto-expandem na rota correta ────────────────────────────────────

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

// ─── Toggle de menus ────────────────────────────────────────────────────────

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

  it('grupo expõe aria-expanded (UX-004)', () => {
    renderLayout('/');
    const cadastrosBtn = screen.getByRole('button', { name: /cadastros/i });
    expect(cadastrosBtn).toHaveAttribute('aria-expanded', 'false');
    fireEvent.click(cadastrosBtn);
    expect(cadastrosBtn).toHaveAttribute('aria-expanded', 'true');
    expect(cadastrosBtn).toHaveAttribute('aria-controls', 'lateral-grupo-cadastros');
  });
});

// ─── Itens como links e item ativo (UX-004) ─────────────────────────────────

describe('AuthenticatedLayout - Links e item ativo', () => {
  it('itens do menu são links reais (href)', () => {
    renderLayout('/');
    expect(within(nav()).getByRole('link', { name: 'Dashboard' })).toHaveAttribute('href', '/dashboard');
    // Ativos fica dentro do grupo Base Instalada (com Ciclos).
    fireEvent.click(within(nav()).getByRole('button', { name: /base instalada/i }));
    expect(within(nav()).getByRole('link', { name: 'Ativos' })).toHaveAttribute('href', '/ativos');
    expect(within(nav()).getByRole('link', { name: 'Ciclos' })).toHaveAttribute('href', '/base-instalada');
  });

  it('Início é a página atual em /', () => {
    renderLayout('/');
    const current = within(nav()).getAllByRole('link').filter(a => a.getAttribute('aria-current') === 'page');
    expect(current).toHaveLength(1);
    expect(current[0]).toHaveTextContent('Início');
  });

  it('Ativos continua ativo no dossiê do ativo', () => {
    renderLayout('/ativos/42/dossie');
    expect(within(nav()).getByRole('link', { name: 'Ativos' })).toHaveAttribute('aria-current', 'page');
  });

  it('Aprovação de Usuários fica ativa na própria rota (exatamente um item ativo)', () => {
    renderLayout('/aprovacoes/usuarios');
    const current = within(nav()).getAllByRole('link').filter(a => a.getAttribute('aria-current') === 'page');
    expect(current).toHaveLength(1);
    expect(current[0]).toHaveTextContent('Aprovação de Usuários');
  });

  it('Contratos fica ativo no dossiê do contrato e o grupo Cadastros abre', () => {
    renderLayout('/contratos/7/dossie');
    expect(within(nav()).getByRole('link', { name: 'Contratos' })).toHaveAttribute('aria-current', 'page');
  });
});

// ─── Cabeçalho (UX-003) ─────────────────────────────────────────────────────

describe('AuthenticatedLayout - Cabeçalho', () => {
  it('não renderiza h1 no cabeçalho (o h1 é da página)', () => {
    renderLayout('/settings/users');
    expect(screen.queryByRole('heading', { level: 1 })).not.toBeInTheDocument();
  });

  it('mostra a trilha "Configurações › Usuários"', () => {
    renderLayout('/settings/users');
    expect(screen.getByText('Configurações › Usuários')).toBeInTheDocument();
  });

  it('define o título da aba pela rota', async () => {
    renderLayout('/ativos');
    await waitFor(() => expect(document.title).toBe('Ativos · Gestão Base Instalada'));
  });

  it('tem link "Pular para o conteúdo" apontando para o main (UX-012)', () => {
    renderLayout('/');
    const skip = screen.getByRole('link', { name: 'Pular para o conteúdo' });
    expect(skip).toHaveAttribute('href', '#conteudo-principal');
    fireEvent.click(skip);
    expect(document.activeElement).toBe(screen.getByRole('main'));
  });

  it('tem botão "Abrir menu" para telas menores (UX-001)', () => {
    renderLayout('/');
    const btn = screen.getByRole('button', { name: 'Abrir menu' });
    expect(btn).toHaveAttribute('aria-expanded', 'false');
  });

  it('abre o menu móvel com o foco no primeiro item e fecha com "Fechar menu"', async () => {
    renderLayout('/');
    fireEvent.click(screen.getByRole('button', { name: 'Abrir menu' }));
    const dialog = await screen.findByRole('dialog', { name: 'Menu principal' });
    await waitFor(() => expect(within(dialog).getByRole('link', { name: 'Início' })).toHaveFocus());
    fireEvent.click(within(dialog).getByRole('button', { name: 'Fechar menu' }));
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Menu principal' })).not.toBeInTheDocument());
  });

  it('tem botão de busca de telas (paleta de comando)', () => {
    renderLayout('/');
    expect(screen.getByRole('button', { name: /buscar telas/i })).toBeInTheDocument();
  });
});

// ─── Sidebar colapso ────────────────────────────────────────────────────────

describe('AuthenticatedLayout - Sidebar colapso', () => {
  it('exibe botão Recolher menu quando sidebar está expandida', () => {
    renderLayout();
    expect(screen.getByTitle('Recolher menu')).toBeInTheDocument();
  });

  it('sidebar recolhe ao clicar no botão Recolher menu', () => {
    renderLayout();
    fireEvent.click(screen.getByTitle('Recolher menu'));
    // After collapse, items like "Base Instalada" text are removed from DOM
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
    expect(within(nav()).queryByText('Dashboard')).not.toBeInTheDocument();
    expect(within(nav()).queryByText('Início')).not.toBeInTheDocument();
  });

  it('no modo recolhido os itens mantêm o nome acessível (UX-004)', () => {
    renderLayout();
    fireEvent.click(screen.getByTitle('Recolher menu'));
    expect(within(nav()).getByRole('link', { name: 'Dashboard' })).toHaveAttribute('href', '/dashboard');
    // O grupo também tem nome acessível no trilho; aberto, mostra os itens (só ícones) com o nome.
    fireEvent.click(within(nav()).getByRole('button', { name: 'Base Instalada' }));
    expect(within(nav()).getByRole('link', { name: 'Ativos' })).toHaveAttribute('href', '/ativos');
  });

  it('preferência de menu recolhido persiste', () => {
    renderLayout();
    fireEvent.click(screen.getByTitle('Recolher menu'));
    expect(localStorage.getItem('sidebarCollapsed')).toBe('true');
  });
});

// ─── Contexto da sessão (CTX-04) ─────────────────────────────────────────────

describe('AuthenticatedLayout - Contexto da sessão', () => {
  it('mostra no cabeçalho a empresa "CÓDIGO - Nome" e "Todos os Projetos"', () => {
    renderLayout();
    expect(screen.getByText('BUP - BU Principal')).toBeInTheDocument();
    expect(screen.getByText('Todos os Projetos')).toBeInTheDocument();
  });

  it('o bloco do contexto é um botão com nome acessível completo que abre "Trocar empresa ou Projeto"', () => {
    renderLayout();
    const trigger = screen.getByRole('button', { name: /Contexto: BUP - BU Principal, Todos os Projetos. Trocar empresa ou Projeto/i });
    expect(trigger).toBeInTheDocument();
  });

  it('mostra o Projeto ativo e "Somente consulta" na empresa só de consulta', () => {
    vi.mocked(useAuth).mockReturnValue(makeAuthContext({
      activeProject: { id: 7, codigo: 'P1', nome: 'Projeto Um', label: 'P1 - Projeto Um' },
      somenteConsulta: true,
    }) as any);
    renderLayout();
    expect(screen.getByText('P1 - Projeto Um')).toBeInTheDocument();
    expect(screen.getByText('Somente consulta')).toBeInTheDocument();
  });

  it('administrador global sem empresa no contexto vê só a Administração Global (CTX-01)', () => {
    vi.mocked(useAuth).mockReturnValue(makeAuthContext({
      activeBU: null, isGlobalAdmin: true, user: { name: 'Felipe Teste', login: 'fteste', businessUnits: [] },
    }) as any);
    renderLayout('/admin-global/empresas');
    expect(within(nav()).getByText('Administração Global')).toBeInTheDocument();
    expect(within(nav()).queryByText('Dashboard')).not.toBeInTheDocument();
    expect(within(nav()).queryByText('Início')).not.toBeInTheDocument();
  });

  it('sem empresa disponível (administrador global sem contexto), o bloco do contexto não aparece', () => {
    vi.mocked(useAuth).mockReturnValue(makeAuthContext({ activeBU: null, user: { name: 'Felipe Teste', login: 'fteste', businessUnits: [] } }) as any);
    renderLayout();
    expect(screen.queryByRole('button', { name: /Trocar empresa ou Projeto/i })).not.toBeInTheDocument();
  });
});

// ─── Conteúdo principal ─────────────────────────────────────────────────────

describe('AuthenticatedLayout - Conteúdo', () => {
  it('renderiza children corretamente', () => {
    renderLayout();
    expect(screen.getByText('Conteúdo principal')).toBeInTheDocument();
  });

});
