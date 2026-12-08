/**
 * MenuVisibilidade.test.tsx
 * Testa que o menu lateral renderiza itens apenas quando o usuário tem permissão.
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';

// Mock react-router-dom navigation
import { AuthenticatedLayout } from '../layouts/AuthenticatedLayout';

vi.mock('../assets/logo.svg', () => ({ default: 'logo.svg' }));

vi.mock('../context/AuthContext', () => ({
  useAuth: vi.fn(),
}));

import { useAuth } from '../context/AuthContext';

function makeAuth(permissions: { module_name: string; can_read: boolean; can_create: boolean; can_update: boolean; can_delete: boolean }[], buName = 'BU Teste') {
  return {
    user: {
      name: 'Test User', login: 'test',
      businessUnits: [{ business_unit_id: 1, business_unit_name: buName, business_unit_code: 'TST', role_id: 1, role_name: 'Test' }],
    },
    activeBU: { business_unit_id: 1, business_unit_name: buName, business_unit_code: 'TST', role_id: 1, role_name: 'Test' },
    permissions,
    logout: vi.fn(),
    selectBU: vi.fn(),
    requiresBusinessUnitSelection: false,
    token: 'tok',
    loading: false,
  };
}

function renderLayout(permissions: { module_name: string; can_read: boolean; can_create: boolean; can_update: boolean; can_delete: boolean }[]) {
  vi.mocked(useAuth).mockReturnValue(makeAuth(permissions) as any);
  return render(
    <MemoryRouter initialEntries={['/']}>
      <AuthenticatedLayout><div>content</div></AuthenticatedLayout>
    </MemoryRouter>
  );
}

const ADMIN_ALL = [
  { module_name: 'dashboard',          can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'base_instalada',     can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'ativos',             can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'projetos',           can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'contratos',          can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'clientes',           can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'fabricantes',        can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'tecnologias',        can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'tipos_ativo',        can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'modelos_ativo',      can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'usuarios',           can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'papeis_permissoes',  can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'business_units',     can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'smtp',               can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'auditoria',          can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'seguranca',          can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'configuracoes_ldap', can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'aprovacao_usuarios', can_read: true, can_create: false, can_update: true, can_delete: false },
];

describe('Menu — Administrador (acesso completo)', () => {
  beforeEach(() => { vi.clearAllMocks(); });

  it('exibe Dashboard', () => {
    renderLayout(ADMIN_ALL);
    expect(screen.getByText('Dashboard')).toBeInTheDocument();
  });
  it('exibe Base Instalada', () => {
    renderLayout(ADMIN_ALL);
    expect(screen.getByText('Base Instalada')).toBeInTheDocument();
  });
  it('exibe Ativos dentro do grupo Base Instalada, com Ciclos', () => {
    renderLayout(ADMIN_ALL);
    // Fora do primeiro nível: só aparece ao abrir o grupo.
    expect(screen.queryByText('Ativos')).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /base instalada/i }));
    const grupo = document.getElementById('lateral-grupo-base-instalada')!;
    expect(within(grupo).getByText('Ciclos')).toBeInTheDocument();
    expect(within(grupo).getByText('Ativos')).toBeInTheDocument();
  });
  it('exibe Configurações', () => {
    renderLayout(ADMIN_ALL);
    expect(screen.getByText('Configurações')).toBeInTheDocument();
  });
  it('exibe Aprovação de Usuários dentro de Configurações quando tem aprovacao_usuarios.read (D-17)', () => {
    renderLayout(ADMIN_ALL);
    // Não é mais item de primeiro nível: só aparece ao expandir Configurações, uma vez, logo depois de Usuários
    expect(screen.queryByText('Aprovação de Usuários')).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /configurações/i }));
    const config = document.getElementById('lateral-grupo-configuracoes')!;
    expect(within(config).getAllByText('Aprovação de Usuários')).toHaveLength(1);
    expect(screen.getAllByText('Aprovação de Usuários')).toHaveLength(1);
    const textos = Array.from(config.querySelectorAll('li')).map(li => li.textContent?.trim());
    expect(textos.slice(0, 2)).toEqual(['Usuários', 'Aprovação de Usuários']);
  });

  it('Aprovação de Usuários é um link real para /aprovacoes/usuarios', () => {
    renderLayout(ADMIN_ALL);
    fireEvent.click(screen.getByRole('button', { name: /configurações/i }));
    const link = screen.getByRole('link', { name: /aprovação de usuários/i });
    expect(link).toHaveAttribute('href', '/aprovacoes/usuarios');
  });
  it('exibe grupo Cadastros', () => {
    renderLayout(ADMIN_ALL);
    expect(screen.getByText('Cadastros')).toBeInTheDocument();
  });

  it('a seção "Catálogo de Equipamentos" reúne Fabricantes, Tecnologias de Equipamento, Tipos de Ativo e Modelos (bloco B05)', () => {
    renderLayout(ADMIN_ALL);
    fireEvent.click(screen.getByRole('button', { name: /cadastros/i }));
    const nav = screen.getByRole('navigation', { name: 'Menu principal' });
    const lista = within(nav).getByText('Catálogo de Equipamentos').closest('ul')!;
    const textos = Array.from(lista.querySelectorAll('li')).map(li => li.textContent?.trim());
    const inicio = textos.indexOf('Catálogo de Equipamentos');
    expect(textos.slice(inicio, inicio + 5)).toEqual(['Catálogo de Equipamentos', 'Fabricantes', 'Tecnologias de Equipamento', 'Tipos de Ativo', 'Modelos']);
    expect(within(nav).getByRole('link', { name: 'Modelos' })).toHaveAttribute('href', '/cadastros/modelos-ativo');
  });

  it('a seção "Gestão de Clientes" do grupo Cadastros reúne Clientes (bloco B06)', () => {
    renderLayout(ADMIN_ALL);
    fireEvent.click(screen.getByRole('button', { name: /cadastros/i }));
    const nav = screen.getByRole('navigation', { name: 'Menu principal' });
    const lista = within(nav).getByText('Gestão de Clientes').closest('ul')!;
    const textos = Array.from(lista.querySelectorAll('li')).map(li => li.textContent?.trim());
    const inicio = textos.indexOf('Gestão de Clientes');
    expect(textos.slice(inicio, inicio + 2)).toEqual(['Gestão de Clientes', 'Clientes']);
    expect(within(nav).getByRole('link', { name: 'Clientes' })).toHaveAttribute('href', '/clientes');
  });
});

describe('Menu — Visualizador (sem permissões administrativas)', () => {
  beforeEach(() => { vi.clearAllMocks(); });

  const VIEWER_PERMS = [
    { module_name: 'ativos',         can_read: true,  can_create: false, can_update: false, can_delete: false },
    { module_name: 'projetos',       can_read: true,  can_create: false, can_update: false, can_delete: false },
    { module_name: 'base_instalada', can_read: true,  can_create: false, can_update: false, can_delete: false },
    { module_name: 'dashboard',      can_read: true,  can_create: false, can_update: false, can_delete: false },
  ];

  it('Não exibe Aprovação de Usuários (sem aprovacao_usuarios)', () => {
    renderLayout(VIEWER_PERMS);
    expect(screen.queryByText('Aprovação de Usuários')).not.toBeInTheDocument();
  });

  it('Não exibe grupo Configurações (sem permissions de settings)', () => {
    renderLayout(VIEWER_PERMS);
    expect(screen.queryByText('Configurações')).not.toBeInTheDocument();
  });

  it('Cadastros mostra só Projetos (único cadastro com projetos.read) e nenhum item administrativo', () => {
    // Projetos fica dentro de Cadastros; com projetos.read o grupo aparece só com ele.
    renderLayout(VIEWER_PERMS);
    fireEvent.click(screen.getByRole('button', { name: /cadastros/i }));
    const nav = screen.getByRole('navigation', { name: 'Menu principal' });
    expect(within(nav).getByText('Projetos')).toBeInTheDocument();
    for (const item of ['Clientes', 'Localidades', 'Contratos', 'Fabricantes', 'Tecnologias de Equipamento', 'Tipos de Ativo', 'Modelos', 'Filiais',
      'Catálogo de Equipamentos']) {
      expect(within(nav).queryByText(item)).not.toBeInTheDocument();
    }
  });

  it('exibe Ativos (can_read=true) no grupo Base Instalada', () => {
    renderLayout(VIEWER_PERMS);
    fireEvent.click(screen.getByRole('button', { name: /base instalada/i }));
    expect(screen.getByRole('link', { name: 'Ativos' })).toHaveAttribute('href', '/ativos');
  });

  it('exibe Base Instalada (can_read=true)', () => {
    renderLayout(VIEWER_PERMS);
    expect(screen.getByText('Base Instalada')).toBeInTheDocument();
  });

  it('exibe Dashboard (can_read=true)', () => {
    renderLayout(VIEWER_PERMS);
    expect(screen.getByText('Dashboard')).toBeInTheDocument();
  });
});

describe('Menu — sem nenhuma permissão', () => {
  beforeEach(() => { vi.clearAllMocks(); });

  it('Não exibe Dashboard sem permissão', () => {
    renderLayout([]);
    expect(screen.queryByText('Dashboard')).not.toBeInTheDocument();
  });

  it('Não exibe Ativos sem permissão', () => {
    renderLayout([]);
    expect(screen.queryByText('Ativos')).not.toBeInTheDocument();
  });

  it('Não exibe Cadastros sem permissão', () => {
    renderLayout([]);
    expect(screen.queryByText('Cadastros')).not.toBeInTheDocument();
  });

  it('Não exibe Configurações sem permissão', () => {
    renderLayout([]);
    expect(screen.queryByText('Configurações')).not.toBeInTheDocument();
  });

  it('exibe sempre Início (não requer permissão)', () => {
    renderLayout([]);
    const nav = screen.getByRole('navigation', { name: 'Menu principal' });
    expect(within(nav).getByText('Início')).toBeInTheDocument();
  });
});

describe('Menu — aprovacao_usuarios isolado', () => {
  beforeEach(() => { vi.clearAllMocks(); });

  it('com apenas aprovacao_usuarios.read, Configurações aparece só com Aprovação de Usuários (D-17)', () => {
    renderLayout([{ module_name: 'aprovacao_usuarios', can_read: true, can_create: false, can_update: false, can_delete: false }]);
    fireEvent.click(screen.getByRole('button', { name: /configurações/i }));
    const config = document.getElementById('lateral-grupo-configuracoes')!;
    expect(within(config).getAllByRole('link').map(a => a.textContent)).toEqual(['Aprovação de Usuários']);
  });

  it('Não exibe Aprovação de Usuários nem Configurações quando aprovacao_usuarios.read=false', () => {
    renderLayout([{ module_name: 'aprovacao_usuarios', can_read: false, can_create: false, can_update: false, can_delete: false }]);
    expect(screen.queryByText('Aprovação de Usuários')).not.toBeInTheDocument();
    expect(screen.queryByText('Configurações')).not.toBeInTheDocument();
  });

  it('Aprovação de Usuários não aparece sem a permissão', () => {
    // Viewer permissions — no aprovacao_usuarios
    renderLayout([
      { module_name: 'dashboard', can_read: true, can_create: false, can_update: false, can_delete: false },
    ]);
    // Even if Configurações was visible (it won't be in this case), "Aprovação de Usuários" should not be there
    expect(screen.queryByText('Aprovação de Usuários')).not.toBeInTheDocument();
  });
});

describe('Menu — Integrações (D-17)', () => {
  beforeEach(() => { vi.clearAllMocks(); });

  it('Eventos de Domínio e Webhooks ficam dentro de Integrações, não de Configurações', () => {
    renderLayout([
      ...ADMIN_ALL,
      { module_name: 'integracoes',     can_read: true, can_create: false, can_update: false, can_delete: false },
      { module_name: 'eventos_dominio', can_read: true, can_create: false, can_update: false, can_delete: false },
      { module_name: 'webhook_events',  can_read: true, can_create: false, can_update: false, can_delete: false },
    ]);
    fireEvent.click(screen.getByRole('button', { name: /integrações/i }));
    const integracoes = document.getElementById('lateral-grupo-integracoes')!;
    expect(within(integracoes).getByText('Eventos de Domínio')).toBeInTheDocument();
    expect(within(integracoes).getByText('Webhooks de Eventos')).toBeInTheDocument();
    expect(within(integracoes).getByText('Escopo contratado')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: /configurações/i }));
    const config = document.getElementById('lateral-grupo-configuracoes')!;
    expect(within(config).queryByText('Eventos de Domínio')).not.toBeInTheDocument();
    expect(within(config).queryByText('Webhooks de Eventos')).not.toBeInTheDocument();
  });

  it('Integrações aparece só com webhook_events.read (sem integracoes)', () => {
    renderLayout([{ module_name: 'webhook_events', can_read: true, can_create: false, can_update: false, can_delete: false }]);
    fireEvent.click(screen.getByRole('button', { name: /integrações/i }));
    expect(screen.getByText('Webhooks de Eventos')).toBeInTheDocument();
    expect(screen.queryByText('Escopo contratado')).not.toBeInTheDocument();
  });

  it('sem leitura de webhook_events, Webhooks de Eventos fica oculto', () => {
    renderLayout([{ module_name: 'integracoes', can_read: true, can_create: false, can_update: false, can_delete: false }]);
    fireEvent.click(screen.getByRole('button', { name: /integrações/i }));
    expect(screen.queryByText('Webhooks de Eventos')).not.toBeInTheDocument();
  });
});
