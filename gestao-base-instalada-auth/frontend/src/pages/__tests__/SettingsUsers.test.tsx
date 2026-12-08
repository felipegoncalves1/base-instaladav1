import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { Settings } from '../Settings';
import api from '../../services/api';
import React from 'react';

// Mock react-router-dom
const mockNavigate = vi.fn();
let mockParams: { tab?: string } = { tab: 'users' };
vi.mock('react-router-dom', () => ({
  useNavigate: () => mockNavigate,
  useParams: () => mockParams,
  Link: ({ children, to }: { children: React.ReactNode; to: string }) => <a href={to}>{children}</a>,
  Navigate: ({ to }: { to: string }) => <span data-testid="navigate">{to}</span>,
}));

// Mock do usuário logado
const ALL_READ = ['usuarios', 'papeis_permissoes', 'configuracoes_ldap', 'smtp', 'auditoria', 'seguranca']
  .map(module_name => ({ module_name, description: null, can_create: true, can_read: true, can_update: true, can_delete: true }));
let mockAuth: any = { user: { id: 99, name: 'Admin' }, permissions: ALL_READ };
vi.mock('../../context/AuthContext', () => ({
  useAuth: () => mockAuth,
}));

// Mock api service
vi.mock('../../services/api', () => {
  return {
    default: {
      get: vi.fn(),
      patch: vi.fn(),
      post: vi.fn(),
      put: vi.fn(),
      delete: vi.fn(),
    },
  };
});

// Mock UserAccessDrawer — its behavior is tested in UserAccessDrawer.test.tsx
vi.mock('../../components/UserAccessDrawer', () => ({
  UserAccessDrawer: ({ userId, currentUserId, canManageGlobalAdmin, onClose }: { userId: number | null; currentUserId?: number | null; canManageGlobalAdmin?: boolean; onClose: () => void; onSaved: () => void }) => {
    if (!userId) return null;
    return React.createElement('div', { 'data-testid': 'user-access-drawer' },
      React.createElement('span', null, `Gerenciar Conta: Drawer userId=${userId} logado=${currentUserId}`),
      React.createElement('span', null, `adminGlobal=${canManageGlobalAdmin ? 'sim' : 'nao'}`),
      React.createElement('button', { onClick: onClose }, 'Fechar'),
      React.createElement('button', null, 'Salvar alterações'),
    );
  },
}));

const USERS_RESPONSE = {
  data: {
    success: true,
    data: {
      total: 1,
      data: [
        {
          id: 1,
          name: 'Felipe Gonçalves',
          email: 'felipe@test.com',
          login: 'felipe.goncalves',
          auth_type: 'local',
          status: 'ATIVO',
          businessUnits: [],
        },
      ],
    },
  },
};

function mockGet(routes: Record<string, any>) {
  (api.get as any).mockImplementation((url: string) => {
    if (url in routes) return Promise.resolve(routes[url]);
    return Promise.resolve({ data: { success: true, data: [] } });
  });
}

describe('Settings — Usuários', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mockParams = { tab: 'users' };
    mockAuth = { user: { id: 99, name: 'Admin' }, permissions: ALL_READ };
  });

  it('loads and renders users list', async () => {
    mockGet({ '/users': USERS_RESPONSE });

    render(<Settings />);

    // Um único h1 com o nome da aba (UX-003)
    expect(screen.getByRole('heading', { level: 1, name: 'Usuários' })).toBeInTheDocument();

    // Tabela em carregamento (esqueleto + aria-busy)
    expect(screen.getByRole('table', { name: 'Lista de usuários' })).toHaveAttribute('aria-busy', 'true');

    const table = screen.getByRole('table', { name: 'Lista de usuários' });
    await waitFor(() => {
      expect(within(table).getByText('Felipe Gonçalves')).toBeInTheDocument();
      expect(within(table).getByText('felipe@test.com')).toBeInTheDocument();
      expect(within(table).getByText('felipe.goncalves')).toBeInTheDocument();
      // Status e tipo de login com rótulos legíveis (UX-033, D-16)
      expect(within(table).getByText('Ativo')).toBeInTheDocument();
      expect(within(table).getByText('Local')).toBeInTheDocument();
    });
    expect(within(table).queryByText('ATIVO')).not.toBeInTheDocument();
  });

  it('relatório "Vínculos sem abrangência" lista usuário, empresa e papel e abre "Gerenciar conta" (AJ-USR-02)', async () => {
    mockGet({
      '/users': USERS_RESPONSE,
      '/v1/admin/relatorios/vinculos-sem-abrangencia': {
        data: { success: true, data: [{ user_id: 1, user_name: 'Felipe Gonçalves', user_login: 'felipe.goncalves', user_status: 'ATIVO', business_unit_id: 7, business_unit_code: 'ALFA', business_unit_name: 'Empresa Alfa', role_id: 2, role_name: 'Operador' }] },
      },
    });
    render(<Settings />);
    fireEvent.click(screen.getByRole('button', { name: 'Vínculos sem abrangência' }));
    const dialog = await screen.findByRole('dialog', { name: 'Vínculos sem abrangência' });
    const lista = await within(dialog).findByRole('list', { name: 'Vínculos sem abrangência' });
    expect(within(lista).getByText(/ALFA - Empresa Alfa · Perfil: Operador/)).toBeInTheDocument();
    fireEvent.click(within(lista).getByRole('button', { name: 'Gerenciar conta' }));
    expect(await screen.findByText(/Gerenciar Conta: Drawer userId=1/)).toBeInTheDocument();
  });

  it('can open manage account drawer when Gerenciar is clicked', async () => {
    mockGet({ '/users': USERS_RESPONSE });

    render(<Settings />);

    await waitFor(() => {
      expect(screen.getByText('Felipe Gonçalves')).toBeInTheDocument();
    });

    expect(screen.queryByTestId('user-access-drawer')).not.toBeInTheDocument();

    const manageBtn = screen.getByRole('button', { name: 'Gerenciar conta de Felipe Gonçalves' });
    fireEvent.click(manageBtn);

    // Abre com o usuário escolhido e o usuário logado (D-12)
    await waitFor(() => {
      expect(screen.getByTestId('user-access-drawer')).toBeInTheDocument();
      expect(screen.getByText('Gerenciar Conta: Drawer userId=1 logado=99')).toBeInTheDocument();
    });

    expect(screen.getByText('Fechar')).toBeInTheDocument();
    expect(screen.getByText('Salvar alterações')).toBeInTheDocument();
  });

  it('busca com debounce, sem botão "Filtrar"', async () => {
    mockGet({ '/users': USERS_RESPONSE });
    render(<Settings />);
    await waitFor(() => screen.getByText('Felipe Gonçalves'));
    expect(screen.queryByRole('button', { name: 'Filtrar' })).not.toBeInTheDocument();

    fireEvent.change(screen.getByLabelText('Buscar usuários'), { target: { value: 'felipe' } });
    await waitFor(() => {
      expect(api.get).toHaveBeenCalledWith('/users', { params: expect.objectContaining({ query: 'felipe', page: 1 }) });
    });
  });

  it('mostra erro com "Tentar novamente" quando a lista falha', async () => {
    (api.get as any).mockImplementation((url: string) => {
      if (url === '/users') return Promise.reject({ response: { data: { error: 'Indisponível' } } });
      return Promise.resolve({ data: { success: true, data: [] } });
    });
    render(<Settings />);
    expect(await screen.findByText('Não foi possível carregar os usuários.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Tentar novamente/ })).toBeInTheDocument();
  });

  it('"Novo usuário" abre drawer (sem sobreposição própria) e valida o login junto ao campo', async () => {
    mockGet({ '/users': USERS_RESPONSE });
    render(<Settings />);
    await waitFor(() => screen.getByText('Felipe Gonçalves'));

    fireEvent.click(screen.getByRole('button', { name: 'Novo usuário' }));
    const dialog = await screen.findByRole('dialog', { name: 'Novo usuário' });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Consultar na rede (AD)' }));
    expect(await within(dialog).findByText('Informe o login de rede para consultar.')).toBeInTheDocument();
    expect(within(dialog).getByLabelText('Login de rede')).toHaveAttribute('aria-invalid', 'true');
    expect(api.post).not.toHaveBeenCalled();
  });
});

describe('Settings — aba desconhecida (UX-024)', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mockAuth = { user: { id: 99, name: 'Admin' }, permissions: ALL_READ };
    mockGet({});
  });

  it('mostra "Página não encontrada" com link para a primeira aba permitida', () => {
    mockParams = { tab: 'ldap' };
    render(<Settings />);
    expect(screen.getByRole('heading', { level: 1, name: 'Página não encontrada' })).toBeInTheDocument();
    expect(screen.getByText('Esta seção de Configurações não existe ou mudou de endereço.')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Ir para Usuários' })).toHaveAttribute('href', '/settings/users');
    expect(api.get).not.toHaveBeenCalled();
  });

  it('respeita as permissões ao escolher o destino do link', () => {
    mockParams = { tab: 'qualquer' };
    mockAuth = {
      user: { id: 5 },
      permissions: [{ module_name: 'smtp', description: null, can_create: false, can_read: true, can_update: false, can_delete: false }],
    };
    render(<Settings />);
    expect(screen.getByRole('link', { name: 'Ir para E-mail/SMTP' })).toHaveAttribute('href', '/settings/smtp');
  });

  it('sem nenhuma aba permitida, oferece voltar ao início', () => {
    mockParams = { tab: 'qualquer' };
    mockAuth = { user: { id: 5 }, permissions: [] };
    render(<Settings />);
    expect(screen.getByRole('link', { name: 'Voltar ao início' })).toHaveAttribute('href', '/');
  });
});

describe('Settings — Unidades de negócio (BU) viraram Empresas (bloco B01)', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mockAuth = { user: { id: 99, name: 'Admin' }, permissions: ALL_READ };
  });

  it('a aba antiga "bus" leva para Administração Global › Empresas', () => {
    mockParams = { tab: 'bus' };
    render(<Settings />);
    expect(screen.getByTestId('navigate')).toHaveTextContent('/admin-global/empresas');
    expect(screen.queryByRole('heading', { name: 'Unidades de negócio (BU)' })).not.toBeInTheDocument();
  });
});

describe('Settings — Perfis e Permissões', () => {
  const ROLES = [
    { id: 1, name: 'Administrador', description: 'Acesso total' },
    { id: 2, name: 'Operador', description: 'Operação diária' },
    { id: 3, name: 'Visualizador', description: null },
  ];
  const PERMS = [
    { id: 11, module_name: 'ativos', display_name: 'Ativos', parent_key: 'operacao', parent_label: 'Operação', can_create: true, can_read: true, can_update: false, can_delete: false },
    { id: 12, module_name: 'clientes', display_name: 'Clientes', parent_key: 'operacao', parent_label: 'Operação', can_create: false, can_read: true, can_update: false, can_delete: false },
  ];

  beforeEach(() => {
    vi.resetAllMocks();
    mockParams = { tab: 'roles' };
    mockAuth = { user: { id: 99, name: 'Admin' }, permissions: ALL_READ };
    (api.get as any).mockImplementation((url: string) => {
      if (url === '/roles') return Promise.resolve({ data: { success: true, data: ROLES } });
      if (url === '/permissions') return Promise.resolve({ data: { success: true, data: PERMS } });
      return Promise.resolve({ data: { success: true, data: [] } });
    });
  });

  async function openOperador() {
    render(<Settings />);
    fireEvent.click(await screen.findByRole('button', { name: 'Operador' }));
    await screen.findByRole('heading', { level: 2, name: 'Operador' });
    await screen.findByRole('columnheader', { name: 'Módulo / Função' });
  }

  it('usa "Perfil" no título e nos botões (glossário D-16)', async () => {
    render(<Settings />);
    expect(screen.getByRole('heading', { level: 1, name: 'Perfis e Permissões' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Novo perfil' })).toBeInTheDocument();
    expect(screen.queryByText(/Papéis|Papel/)).not.toBeInTheDocument();
  });

  it('matriz com cabeçalho e corpo no mesmo rolamento e "Excluir" visível (UX-029)', async () => {
    await openOperador();
    const container = screen.getByTestId('matriz-permissoes');
    const table = within(container).getByRole('table');
    expect(within(table).getByRole('columnheader', { name: 'Módulo / Função' })).toBeInTheDocument();
    expect(within(table).getByRole('columnheader', { name: 'Excluir' })).toBeInTheDocument();
    expect(within(table).getByRole('checkbox', { name: 'Excluir — Operação (todos)' })).toBeInTheDocument();
    expect(container.className).toMatch(/overflow-auto/);
  });

  it('caixas da matriz têm nome acessível e salvar envia a matriz', async () => {
    (api.put as any).mockResolvedValue({ data: { success: true } });
    await openOperador();
    fireEvent.click(screen.getByRole('button', { name: /Operação/ }));
    const excluirAtivos = await screen.findByRole('checkbox', { name: 'Excluir — Ativos' });
    expect(screen.getByRole('button', { name: 'Salvar permissões' })).toBeDisabled();
    fireEvent.click(excluirAtivos);
    expect(screen.getByText('Alterações não salvas')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Salvar permissões' }));
    await waitFor(() => {
      expect(api.put).toHaveBeenCalledWith('/roles/2/permissions', expect.arrayContaining([
        expect.objectContaining({ permission_id: 11, can_delete: true }),
      ]));
    });
  });

  it('trocar de perfil com a matriz alterada pede confirmação (UX-014)', async () => {
    await openOperador();
    fireEvent.click(screen.getByRole('checkbox', { name: 'Criar — Operação (todos)' }));
    fireEvent.click(screen.getByRole('button', { name: 'Visualizador' }));
    expect(await screen.findByText('Descartar alterações?')).toBeInTheDocument();
    // Com o diálogo aberto, o restante da página fica aria-hidden
    expect(screen.getByRole('heading', { level: 2, name: 'Operador', hidden: true })).toBeInTheDocument();
    expect(api.get).not.toHaveBeenCalledWith('/permissions', { params: { role_id: 3 } });
  });

  it('"Excluir perfil" usa ConfirmDialog destrutivo, sem window.confirm', async () => {
    const confirmSpy = vi.spyOn(window, 'confirm');
    (api.delete as any).mockResolvedValue({ data: { success: true } });
    await openOperador();

    fireEvent.click(screen.getByRole('button', { name: 'Excluir perfil' }));
    const dialog = await screen.findByRole('alertdialog');
    expect(within(dialog).getByText('O perfil "Operador" será excluído.')).toBeInTheDocument();
    expect(within(dialog).getByText(/só o suporte conseguirá recuperá-lo/)).toBeInTheDocument();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Excluir perfil' }));
    await waitFor(() => expect(api.delete).toHaveBeenCalledWith('/roles/2'));
    expect(confirmSpy).not.toHaveBeenCalled();
    confirmSpy.mockRestore();
  });

  it('perfil Administrador é somente leitura', async () => {
    render(<Settings />);
    await screen.findByRole('heading', { level: 2, name: 'Administrador' });
    await screen.findByRole('columnheader', { name: 'Módulo / Função' });
    expect(screen.getByRole('checkbox', { name: 'Criar — Operação (todos)' })).toBeDisabled();
    expect(screen.queryByRole('button', { name: 'Excluir perfil' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Salvar permissões' })).not.toBeInTheDocument();
  });
});

describe('Settings — demais abas', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    mockAuth = { user: { id: 99, name: 'Admin' }, permissions: ALL_READ };
  });

  it('Auditoria mostra "Sucesso"/"Falha" em vez do código', async () => {
    mockParams = { tab: 'audit' };
    mockGet({
      '/audit-logs': {
        data: {
          success: true,
          data: {
            total: 2,
            data: [
              { id: 1, action: 'login', entity: 'users', record_id: 1, actor_name: 'Admin', ip_address: '::1', result: 'SUCCESS', created_at: '2026-06-15T10:00:00Z' },
              { id: 2, action: 'login', entity: 'users', record_id: 2, actor_name: 'Ana', ip_address: '10.0.0.1', result: 'ERROR', created_at: '2026-06-15T11:00:00Z' },
            ],
          },
        },
      },
    });
    render(<Settings />);
    const table = await screen.findByRole('table', { name: 'Registros de auditoria' });
    await waitFor(() => {
      expect(within(table).getByText('Sucesso')).toBeInTheDocument();
      expect(within(table).getByText('Falha')).toBeInTheDocument();
    });
    expect(within(table).queryByText('SUCCESS')).not.toBeInTheDocument();
  });

  it('SMTP valida junto ao campo e mantém a senha mascarada ao salvar', async () => {
    mockParams = { tab: 'smtp' };
    (api.put as any).mockResolvedValue({ data: { success: true } });
    mockGet({
      '/settings/smtp': {
        data: {
          success: true,
          data: { smtp_host: 'smtp.x.com', smtp_port: 587, smtp_user: 'user', smtp_password: '********', smtp_from_email: 'no-reply@x.com', smtp_from_name: 'X' },
        },
      },
    });
    render(<Settings />);
    const host = await screen.findByLabelText('Servidor SMTP');
    expect(screen.getByLabelText('Senha SMTP')).toHaveValue('********');

    fireEvent.change(host, { target: { value: '' } });
    fireEvent.click(screen.getByRole('button', { name: 'Salvar configurações' }));
    expect(await screen.findByText('1 campo precisa de atenção')).toBeInTheDocument();
    expect(host).toHaveAttribute('aria-invalid', 'true');
    expect(api.put).not.toHaveBeenCalled();

    fireEvent.change(host, { target: { value: 'smtp.novo.com' } });
    fireEvent.click(screen.getByRole('button', { name: 'Salvar configurações' }));
    await waitFor(() => {
      expect(api.put).toHaveBeenCalledWith('/settings/smtp', expect.objectContaining({
        smtp_host: 'smtp.novo.com',
        smtp_port: 587,
        smtp_password: '********',
      }));
    });
  });

  it('Autenticação de rede (AD) exige teste antes de salvar', async () => {
    mockParams = { tab: 'auth' };
    mockGet({
      '/settings/ldap': {
        data: {
          success: true,
          data: { ldap_url: 'ldap://ad.x.com:389', ldap_base_dn: 'DC=x', ldap_auth_username: 'svc', ldap_auth_password: '********', ldap_timeout_ms: 5000 },
        },
      },
    });
    render(<Settings />);
    expect(await screen.findByRole('heading', { level: 1, name: 'Autenticação de rede (AD)' })).toBeInTheDocument();
    await screen.findByLabelText('URL do servidor LDAP');

    fireEvent.click(screen.getByRole('button', { name: 'Salvar configurações' }));
    expect(await screen.findByText(/Execute o teste LDAP com sucesso antes de salvar/)).toBeInTheDocument();
    expect(api.put).not.toHaveBeenCalled();

    // Testar com a senha mascarada pede a senha junto ao campo
    fireEvent.click(screen.getByRole('button', { name: 'Testar autenticação LDAP' }));
    await waitFor(() => {
      expect(screen.getAllByText('Digite a senha para testar: a senha salva não é exibida.').length).toBeGreaterThan(0);
    });
    expect(screen.getByLabelText('Senha de autenticação LDAP')).toHaveAttribute('aria-invalid', 'true');
    expect(api.post).not.toHaveBeenCalled();
  });
});
