/**
 * MenuVisibilidade.test.tsx
 * Testa que o menu lateral renderiza itens apenas quando o usuÀ¡rio tem permissão.
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';

// Mock react-router-dom navigation
const mockNavigate = vi.fn();
vi.mock('react-router-dom', async () => {
  const actual = await vi.importActual('react-router-dom');
  return { ...actual as any, useNavigate: () => mockNavigate };
});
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
  it('exibe Ativos', () => {
    renderLayout(ADMIN_ALL);
    expect(screen.getByText('Ativos')).toBeInTheDocument();
  });
  it('exibe Configurações', () => {
    renderLayout(ADMIN_ALL);
    expect(screen.getByText('Configurações')).toBeInTheDocument();
  });
  it('exibe Aprovação de Usuários no menu Configurações quando tem aprovacao_usuarios.read', () => {
    renderLayout(ADMIN_ALL);
    // Expand Configurações submenu
    const configBtn = screen.getByRole('button', { name: /configurações/i });
    fireEvent.click(configBtn);
    // Now "Aprovação de Usuários" should be visible
    expect(screen.getByText('Aprovação de Usuários')).toBeInTheDocument();
  });

  it('Aprovação de Usuários aponta para /aprovacoes/usuarios ao clicar', () => {
    mockNavigate.mockClear();
    renderLayout(ADMIN_ALL);
    const configBtn = screen.getByRole('button', { name: /configurações/i });
    fireEvent.click(configBtn);
    const approvalBtn = screen.getByText('Aprovação de Usuários');
    fireEvent.click(approvalBtn);
    expect(mockNavigate).toHaveBeenCalledWith('/aprovacoes/usuarios');
  });
  it('exibe grupo Cadastros', () => {
    renderLayout(ADMIN_ALL);
    expect(screen.getByText('Cadastros')).toBeInTheDocument();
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

  it('Não exibe grupo Cadastros (sem fabricantes/tecnologias/etc)', () => {
    renderLayout(VIEWER_PERMS);
    expect(screen.queryByText('Cadastros')).not.toBeInTheDocument();
  });

  it('exibe Ativos (can_read=true)', () => {
    renderLayout(VIEWER_PERMS);
    expect(screen.getByText('Ativos')).toBeInTheDocument();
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
    expect(screen.getByText('Início')).toBeInTheDocument();
  });
});

describe('Menu — aprovacao_usuarios isolado', () => {
  beforeEach(() => { vi.clearAllMocks(); });

  it('exibe Configurações quando apenas aprovacao_usuarios.read está presente', () => {
    renderLayout([{ module_name: 'aprovacao_usuarios', can_read: true, can_create: false, can_update: false, can_delete: false }]);
    expect(screen.getByText('Configurações')).toBeInTheDocument();
  });

  it('Não exibe Configurações quando aprovacao_usuarios.read=false', () => {
    renderLayout([{ module_name: 'aprovacao_usuarios', can_read: false, can_create: false, can_update: false, can_delete: false }]);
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
