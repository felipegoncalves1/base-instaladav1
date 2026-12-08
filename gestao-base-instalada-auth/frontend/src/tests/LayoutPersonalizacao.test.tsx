/**
 * Layout personalizado pela conta: menu no topo × lateral (recolhível com
 * Ctrl+[), menu da conta com Foto do perfil e Preferências, e as ações na
 * paleta de comando.
 */
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { AuthenticatedLayout } from '../layouts/AuthenticatedLayout';
import type { InterfacePreferences } from '../theme/appearance';

vi.mock('../assets/logo.svg', () => ({ default: 'logo.svg' }));
vi.mock('../context/AuthContext', () => ({ useAuth: vi.fn() }));
import { useAuth } from '../context/AuthContext';

const PERMS = ['dashboard', 'base_instalada', 'ativos', 'clientes', 'fabricantes', 'usuarios', 'aprovacao_usuarios']
  .map(module_name => ({ module_name, can_read: true, can_create: true, can_update: true, can_delete: true }));

const BU = { business_unit_id: 1, business_unit_name: 'BU Principal', business_unit_code: 'BUP', role_id: 1, role_name: 'Administrador' };

function mockAuth(preferences: InterfacePreferences, extra: Record<string, unknown> = {}) {
  const savePreferences = vi.fn().mockResolvedValue(preferences);
  vi.mocked(useAuth).mockReturnValue({
    user: { id: 1, name: 'Felipe Teste', login: 'fteste', businessUnits: [BU], photo: null },
    activeBU: BU,
    permissions: PERMS,
    logout: vi.fn(),
    selectBU: vi.fn(),
    requiresBusinessUnitSelection: false,
    token: 'tok',
    loading: false,
    sessionInactivityMinutes: 30,
    preferences,
    savePreferences,
    setPhoto: vi.fn(),
    ...extra,
  } as any);
  return { savePreferences };
}

const renderLayout = (path = '/') => render(
  <MemoryRouter initialEntries={[path]}>
    <AuthenticatedLayout><div>Conteúdo principal</div></AuthenticatedLayout>
  </MemoryRouter>,
);

const nav = () => screen.getByRole('navigation', { name: 'Menu principal' });

beforeEach(() => {
  vi.clearAllMocks();
  localStorage.clear();
});

describe('Menu no topo', () => {
  beforeEach(() => mockAuth({ menuLayout: 'top', theme: 'light', menuColor: 'verde' }));

  it('mostra telas soltas como links e grupos como menus suspensos, sem o botão de recolher', () => {
    renderLayout('/');
    expect(within(nav()).getByRole('link', { name: 'Início' })).toHaveAttribute('aria-current', 'page');
    expect(within(nav()).getByRole('link', { name: 'Dashboard' })).toHaveAttribute('href', '/dashboard');
    const cadastros = within(nav()).getByRole('button', { name: /Cadastros/ });
    expect(cadastros).toHaveAttribute('aria-haspopup', 'menu');
    expect(within(nav()).getByRole('button', { name: /Base Instalada/ })).toHaveAttribute('aria-haspopup', 'menu');
    expect(screen.queryByTitle('Recolher menu')).not.toBeInTheDocument();
  });

  it('o grupo Base Instalada lista Ciclos e Ativos', async () => {
    renderLayout('/');
    fireEvent.keyDown(within(nav()).getByRole('button', { name: /Base Instalada/ }), { key: 'ArrowDown' });
    const menu = await screen.findByRole('menu');
    expect(within(menu).getByRole('menuitem', { name: 'Ciclos' })).toHaveAttribute('href', '/base-instalada');
    expect(within(menu).getByRole('menuitem', { name: 'Ativos' })).toHaveAttribute('href', '/ativos');
  });

  it('o grupo abre pelo teclado e lista as telas como links', async () => {
    renderLayout('/');
    fireEvent.keyDown(within(nav()).getByRole('button', { name: /Cadastros/ }), { key: 'ArrowDown' });
    const menu = await screen.findByRole('menu');
    expect(within(menu).getByRole('menuitem', { name: 'Clientes' })).toHaveAttribute('href', '/clientes');
    expect(within(menu).getByRole('menuitem', { name: 'Fabricantes' })).toHaveAttribute('href', '/cadastros/fabricantes');
  });

  it('destaca o grupo da tela atual', () => {
    renderLayout('/settings/users');
    expect(within(nav()).getByRole('button', { name: /Configurações/ })).toHaveAttribute('aria-current', 'true');
  });

  it('a conta fica no canto da barra, com Foto do perfil e Preferências', async () => {
    renderLayout('/');
    fireEvent.keyDown(screen.getByRole('button', { name: 'Menu da conta: Felipe Teste' }), { key: 'ArrowDown' });
    const menu = await screen.findByRole('menu');
    expect(within(menu).getByRole('menuitem', { name: 'Foto do perfil' })).toBeInTheDocument();
    expect(within(menu).getByRole('menuitem', { name: 'Preferências' })).toBeInTheDocument();
    expect(within(menu).getByRole('menuitem', { name: 'Encerrar sessão' })).toBeInTheDocument();
  });

  it('o conteúdo da tela continua montado e com a trilha', () => {
    renderLayout('/settings/users');
    expect(screen.getByText('Conteúdo principal')).toBeInTheDocument();
    expect(screen.getByText('Configurações › Usuários')).toBeInTheDocument();
  });
});

describe('Menu lateral', () => {
  beforeEach(() => mockAuth({ menuLayout: 'side', theme: 'light', menuColor: 'verde' }));

  it('Ctrl+[ recolhe e abre o menu (e o botão anuncia o atalho)', () => {
    renderLayout('/');
    const toggle = screen.getByTitle('Recolher menu');
    expect(toggle).toHaveAttribute('aria-keyshortcuts', 'Control+[');
    expect(toggle).toHaveTextContent('Ctrl+[');

    fireEvent.keyDown(window, { key: '[', ctrlKey: true });
    expect(screen.getByTitle('Expandir menu')).toBeInTheDocument();
    expect(localStorage.getItem('sidebarCollapsed')).toBe('true');

    fireEvent.keyDown(window, { key: '[', ctrlKey: true });
    expect(screen.getByTitle('Recolher menu')).toBeInTheDocument();
  });

  it('Ctrl+Alt+[ (AltGr) não recolhe', () => {
    renderLayout('/');
    fireEvent.keyDown(window, { key: '[', ctrlKey: true, altKey: true });
    expect(screen.getByTitle('Recolher menu')).toBeInTheDocument();
  });

  it('o menu da conta no rodapé abre Preferências e salva a posição do menu', async () => {
    const { savePreferences } = mockAuth({ menuLayout: 'side', theme: 'light', menuColor: 'verde' });
    renderLayout('/');
    fireEvent.keyDown(screen.getByRole('button', { name: /Felipe Teste/ }), { key: 'ArrowDown' });
    fireEvent.click(await screen.findByRole('menuitem', { name: 'Preferências' }));

    const dialog = await screen.findByRole('dialog', { name: 'Preferências' });
    fireEvent.click(within(dialog).getByLabelText(/Menu no topo/));
    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar' }));
    await waitFor(() => expect(savePreferences).toHaveBeenCalledWith({ menuLayout: 'top' }));
  });

  it('a busca (Ctrl+K) encontra "Preferências" e abre a janela', async () => {
    renderLayout('/');
    fireEvent.click(screen.getByRole('button', { name: /buscar telas/i }));
    const search = await screen.findByRole('combobox', { name: 'Buscar telas' });
    fireEvent.change(search, { target: { value: 'tema escuro' } });
    fireEvent.click(await screen.findByRole('option', { name: /Preferências/ }));
    expect(await screen.findByRole('dialog', { name: 'Preferências' })).toBeInTheDocument();
  });
});
