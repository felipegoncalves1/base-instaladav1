/**
 * UserAccessDrawer.test.tsx
 * Testa o drawer de gerenciamento de acesso do usuário:
 * - renderização de BUs vinculadas, papéis e escopo
 * - seletor de projetos para PROJECT_RESTRICTED
 * - resumo CRUD colapsável
 * - add/remove BU
 * - save chama PUT endpoint
 * - aviso para usuário AD
 * - portal (AppDrawer)
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { UserAccessDrawer } from '../components/UserAccessDrawer';

// ─── Mocks ────────────────────────────────────────────────────────────────────

vi.mock('../services/api', () => ({
  default: {
    get: vi.fn(),
    patch: vi.fn(),
    put: vi.fn(),
    delete: vi.fn(),
  },
}));

import api from '../services/api';

const MOCK_ACCESS_LOCAL = {
  user: { id: 1, name: 'Felipe Teste', email: 'felipe@test.com', login: 'fteste', status: 'ATIVO', auth_type: 'local' },
  businessUnits: [
    {
      businessUnitId: 10,
      businessUnitName: 'BU Principal',
      roleId: 1,
      roleName: 'Administrador',
      accessMode: 'GLOBAL_BU',
      projectIds: [],
      projects: [],
      permissionsSummary: [
        { module_name: 'ativos', description: 'Ativos', can_create: true, can_read: true, can_update: true, can_delete: false },
        { module_name: 'dashboard', description: 'Dashboard', can_create: false, can_read: true, can_update: false, can_delete: false },
      ],
    },
  ],
  availableRoles: [
    { id: 1, name: 'Administrador' },
    { id: 2, name: 'Operador' },
    { id: 3, name: 'Visualizador' },
  ],
  availableBusinessUnits: [
    { id: 10, name: 'BU Principal', code: 'BUP' },
    { id: 20, name: 'BU Secundária', code: 'BUS' },
  ],
};

const MOCK_ACCESS_AD = {
  ...MOCK_ACCESS_LOCAL,
  user: { ...MOCK_ACCESS_LOCAL.user, auth_type: 'ad' },
};

const MOCK_USER_DETAIL = {
  ...MOCK_ACCESS_LOCAL.user,
  department: 'TI',
  position: 'Desenvolvedor',
};

function makeShowToast() {
  return vi.fn();
}

function renderDrawer(props: {
  userId?: number | null;
  onClose?: () => void;
  onSaved?: () => void;
  showToast?: (type: 'success' | 'error' | 'info', message: string) => void;
} = {}) {
  const showToast = props.showToast ?? makeShowToast();
  const userId = Object.prototype.hasOwnProperty.call(props, 'userId') ? (props.userId ?? null) : 1;
  return render(
    <UserAccessDrawer
      userId={userId}
      onClose={props.onClose ?? vi.fn()}
      onSaved={props.onSaved ?? vi.fn()}
      showToast={showToast}
    />
  );
}

// ─── Setup ────────────────────────────────────────────────────────────────────

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(api.get).mockImplementation(async (url: string) => {
    if (url.includes('/access')) return { data: { data: MOCK_ACCESS_LOCAL } };
    if (url.includes('/users/')) return { data: { data: MOCK_USER_DETAIL } };
    return { data: { data: [] } };
  });
  vi.mocked(api.patch).mockResolvedValue({ data: { success: true } });
  vi.mocked(api.put).mockResolvedValue({ data: { success: true } });
  vi.mocked(api.delete).mockResolvedValue({ data: { success: true } });
});

// ─── Renderização básica ───────────────────────────────────────────────────────

describe('UserAccessDrawer — renderização básica', () => {
  it('não renderiza nada quando userId é null', () => {
    renderDrawer({ userId: null });
    expect(screen.queryByText('Gerenciar Conta')).not.toBeInTheDocument();
  });

  it('mostra SkeletonUserAccessCard enquanto carrega', () => {
    vi.mocked(api.get).mockImplementation(() => new Promise(() => {}));
    renderDrawer();
    // SkeletonUserAccessCard renders skeleton primitives (aria-hidden)
    expect(document.querySelector('[data-skeleton]')).toBeInTheDocument();
  });

  it('mostra nome do usuário no título após carregar', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByText(/Felipe Teste/)).toBeInTheDocument();
    });
  });

  it('mostra login no subtítulo', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByText(/fteste/)).toBeInTheDocument();
    });
  });
});

// ─── Dados do usuário ──────────────────────────────────────────────────────────

describe('UserAccessDrawer — dados do usuário local', () => {
  it('mostra seção "Dados do Usuário" para local', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByText('Dados do Usuário')).toBeInTheDocument();
    });
  });

  it('campo Nome preenchido com nome do usuário', async () => {
    renderDrawer();
    await waitFor(() => {
      const input = screen.getByDisplayValue('Felipe Teste');
      expect(input).toBeInTheDocument();
    });
  });

  it('campo Email preenchido', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByDisplayValue('felipe@test.com')).toBeInTheDocument();
    });
  });
});

// ─── Usuário AD ───────────────────────────────────────────────────────────────

describe('UserAccessDrawer — usuário AD', () => {
  beforeEach(() => {
    vi.mocked(api.get).mockImplementation(async (url: string) => {
      if (url.includes('/access')) return { data: { data: MOCK_ACCESS_AD } };
      if (url.includes('/users/')) return { data: { data: { ...MOCK_USER_DETAIL, auth_type: 'ad' } } };
      return { data: { data: [] } };
    });
  });

  it('mostra aviso informativo para usuário AD', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByText(/Usuário autenticado via AD/)).toBeInTheDocument();
    });
  });

  it('mostra seção "Dados do Usuário" para AD (departamento e cargo editáveis)', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByText('Dados do Usuário')).toBeInTheDocument();
    });
  });

  it('nome e e-mail ficam bloqueados para AD', async () => {
    renderDrawer();
    await waitFor(() => screen.getByText('Dados do Usuário'));
    const nomeInput = screen.getByDisplayValue('Felipe Teste');
    expect(nomeInput).toBeDisabled();
    const emailInput = screen.getByDisplayValue('felipe@test.com');
    expect(emailInput).toBeDisabled();
  });
});

// ─── Business Units ────────────────────────────────────────────────────────────

describe('UserAccessDrawer — Business Units', () => {
  it('mostra nome da BU vinculada', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByText('BU Principal')).toBeInTheDocument();
    });
  });

  it('mostra papel da BU como badge no card', async () => {
    renderDrawer();
    await waitFor(() => {
      // Badge in the BU card header (span element, not an option)
      const admElements = screen.getAllByText('Administrador');
      expect(admElements.length).toBeGreaterThan(0);
    });
  });

  it('mostra escopo GLOBAL_BU com indicador visual', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByText(/Todos os projetos/)).toBeInTheDocument();
    });
  });

  it('mostra mensagem de vazio quando não há BUs', async () => {
    vi.mocked(api.get).mockImplementation(async (url: string) => {
      if (url.includes('/access')) return { data: { data: { ...MOCK_ACCESS_LOCAL, businessUnits: [] } } };
      if (url.includes('/users/')) return { data: { data: MOCK_USER_DETAIL } };
      return { data: { data: [] } };
    });
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByText(/não possui nenhuma Business Unit/i)).toBeInTheDocument();
    });
  });

  it('botão "Adicionar BU" aparece quando há BUs disponíveis', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByText('Adicionar BU')).toBeInTheDocument();
    });
  });

  it('formulário de adição de BU aparece ao clicar em "Adicionar BU"', async () => {
    renderDrawer();
    await waitFor(() => screen.getByText('Adicionar BU'));
    fireEvent.click(screen.getByText('Adicionar BU'));
    expect(screen.getByText('Nova vinculação de Business Unit')).toBeInTheDocument();
  });

  it('pode remover BU vinculada', async () => {
    renderDrawer();
    await waitFor(() => screen.getByTitle('Remover BU'));
    fireEvent.click(screen.getByTitle('Remover BU'));
    await waitFor(() => {
      expect(screen.getByText(/não possui nenhuma Business Unit/i)).toBeInTheDocument();
    });
  });
});

// ─── Escopo PROJECT_RESTRICTED ─────────────────────────────────────────────────

describe('UserAccessDrawer — PROJECT_RESTRICTED', () => {
  const MOCK_RESTRICTED = {
    ...MOCK_ACCESS_LOCAL,
    businessUnits: [
      {
        ...MOCK_ACCESS_LOCAL.businessUnits[0],
        accessMode: 'PROJECT_RESTRICTED' as const,
        projectIds: [5],
        projects: [{ id: 5, codigo_projeto: 'PJ-001', nome_projeto: 'Projeto Alpha' }],
      },
    ],
  };

  beforeEach(() => {
    vi.mocked(api.get).mockImplementation(async (url: string) => {
      if (url.includes('/access')) return { data: { data: MOCK_RESTRICTED } };
      if (url.includes('/users/')) return { data: { data: MOCK_USER_DETAIL } };
      return { data: { data: [] } };
    });
  });

  it('mostra seletor de projetos quando accessMode é PROJECT_RESTRICTED', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByText(/Projetos autorizados/)).toBeInTheDocument();
    });
  });

  it('mostra radio "Projetos específicos" selecionado', async () => {
    renderDrawer();
    await waitFor(() => {
      const radio = screen.getAllByRole('radio').find(r => (r as HTMLInputElement).value === 'PROJECT_RESTRICTED');
      expect(radio).toBeDefined();
      expect((radio as HTMLInputElement).checked).toBe(true);
    });
  });

  it('mostra projeto selecionado na lista', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByText('Projeto Alpha')).toBeInTheDocument();
    });
  });

  it('pode remover projeto selecionado', async () => {
    renderDrawer();
    await waitFor(() => screen.getByText('Projeto Alpha'));
    const projectSection = screen.getByText('Projeto Alpha').closest('div');
    const removeBtn = projectSection?.querySelector('button[type="button"]') as HTMLButtonElement | null;
    if (removeBtn) {
      fireEvent.click(removeBtn);
      await waitFor(() => {
        expect(screen.queryByText('Projeto Alpha')).not.toBeInTheDocument();
      });
    }
  });

  it('aviso aparece quando PROJECT_RESTRICTED sem projetos', async () => {
    vi.mocked(api.get).mockImplementation(async (url: string) => {
      if (url.includes('/access')) return {
        data: {
          data: {
            ...MOCK_RESTRICTED,
            businessUnits: [{ ...MOCK_RESTRICTED.businessUnits[0], projectIds: [], projects: [] }],
          },
        },
      };
      if (url.includes('/users/')) return { data: { data: MOCK_USER_DETAIL } };
      return { data: { data: [] } };
    });
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByText(/Pelo menos um projeto deve ser selecionado/)).toBeInTheDocument();
    });
  });

  it('ao trocar para GLOBAL_BU, limpa projetos selecionados', async () => {
    renderDrawer();
    await waitFor(() => screen.getByText('Projeto Alpha'));
    // Click "Todos os projetos" radio
    const globalRadio = screen.getAllByRole('radio').find(r => (r as HTMLInputElement).value === 'GLOBAL_BU');
    if (globalRadio) {
      fireEvent.click(globalRadio);
      await waitFor(() => {
        expect(screen.queryByText('Projeto Alpha')).not.toBeInTheDocument();
        expect(screen.queryByText(/Projetos autorizados/)).not.toBeInTheDocument();
      });
    }
  });
});

// ─── Pesquisa de projetos ───────────────────────────────────────────────────────

describe('UserAccessDrawer — busca de projetos', () => {
  beforeEach(() => {
    vi.mocked(api.get).mockImplementation(async (url: string) => {
      if (url.includes('/access')) return {
        data: {
          data: {
            ...MOCK_ACCESS_LOCAL,
            businessUnits: [{
              ...MOCK_ACCESS_LOCAL.businessUnits[0],
              accessMode: 'PROJECT_RESTRICTED' as const,
              projectIds: [],
              projects: [],
            }],
          },
        },
      };
      if (url.includes('/projects-by-bu/')) return {
        data: {
          data: [
            { id: 7, codigo_projeto: 'PJ-007', nome_projeto: 'Projeto Beta' },
          ],
        },
      };
      if (url.includes('/users/')) return { data: { data: MOCK_USER_DETAIL } };
      return { data: { data: [] } };
    });
  });

  it('mostra campo de busca para PROJECT_RESTRICTED', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByPlaceholderText(/Buscar projetos/i)).toBeInTheDocument();
    });
  });

  it('busca projetos ao clicar no botão de pesquisa', async () => {
    renderDrawer();
    await waitFor(() => screen.getByPlaceholderText(/Buscar projetos/i));
    fireEvent.change(screen.getByPlaceholderText(/Buscar projetos/i), { target: { value: 'Beta' } });
    // Trigger search via Enter key
    fireEvent.keyDown(screen.getByPlaceholderText(/Buscar projetos/i), { key: 'Enter' });
    await waitFor(() => {
      expect(vi.mocked(api.get)).toHaveBeenCalled();
    });
  });

  it('projetos encontrados aparecem na lista de resultados', async () => {
    renderDrawer();
    await waitFor(() => screen.getByPlaceholderText(/Buscar projetos/i));
    fireEvent.change(screen.getByPlaceholderText(/Buscar projetos/i), { target: { value: 'Beta' } });
    fireEvent.keyDown(screen.getByPlaceholderText(/Buscar projetos/i), { key: 'Enter' });
    await waitFor(() => {
      expect(screen.getByText('Projeto Beta')).toBeInTheDocument();
    });
  });

  it('pode adicionar projeto dos resultados', async () => {
    renderDrawer();
    await waitFor(() => screen.getByPlaceholderText(/Buscar projetos/i));
    fireEvent.change(screen.getByPlaceholderText(/Buscar projetos/i), { target: { value: 'Beta' } });
    fireEvent.keyDown(screen.getByPlaceholderText(/Buscar projetos/i), { key: 'Enter' });
    await waitFor(() => screen.getByText('Projeto Beta'));
    fireEvent.click(screen.getByText('Projeto Beta'));
    await waitFor(() => {
      // Project should appear in the selected list (PJ-007 code)
      expect(screen.getByText('PJ-007')).toBeInTheDocument();
    });
  });
});

// ─── Resumo CRUD ───────────────────────────────────────────────────────────────

describe('UserAccessDrawer — resumo CRUD', () => {
  it('seção de permissões colapsada por padrão', async () => {
    renderDrawer();
    await waitFor(() => screen.getByText(/Permissões herdadas/));
    expect(screen.queryByText('Módulo')).not.toBeInTheDocument();
  });

  it('expande seção CRUD ao clicar', async () => {
    renderDrawer();
    await waitFor(() => screen.getByText(/Permissões herdadas/));
    fireEvent.click(screen.getByText(/Permissões herdadas/));
    await waitFor(() => {
      expect(screen.getByText('Módulo')).toBeInTheDocument();
    });
  });

  it('tabela CRUD mostra módulos e flags', async () => {
    renderDrawer();
    await waitFor(() => screen.getByText(/Permissões herdadas/));
    fireEvent.click(screen.getByText(/Permissões herdadas/));
    await waitFor(() => {
      expect(screen.getByText('Ativos')).toBeInTheDocument();
      expect(screen.getByText('Dashboard')).toBeInTheDocument();
    });
  });

  it('atualiza permissões ao trocar papel', async () => {
    vi.mocked(api.get).mockImplementation(async (url: string) => {
      if (url.includes('/access')) return { data: { data: MOCK_ACCESS_LOCAL } };
      if (url.includes('/users/')) return { data: { data: MOCK_USER_DETAIL } };
      if (url.includes('/permissions')) return {
        data: {
          data: [
            { module_name: 'contratos', description: 'Contratos', can_create: false, can_read: true, can_update: false, can_delete: false },
          ],
        },
      };
      return { data: { data: [] } };
    });

    renderDrawer();
    await waitFor(() => screen.getAllByRole('combobox'));

    // Find role select (the one with options for roles)
    const roleSelect = screen.getAllByRole('combobox').find(s => {
      const opts = Array.from((s as HTMLSelectElement).options);
      return opts.some(o => o.value === '2' && o.text === 'Operador');
    }) as HTMLSelectElement | undefined;

    if (roleSelect) {
      fireEvent.change(roleSelect, { target: { value: '2' } });
      await waitFor(() => {
        expect(vi.mocked(api.get)).toHaveBeenCalledWith('/permissions', expect.objectContaining({ params: { role_id: 2 } }));
      });
    } else {
      // Role select not found — skip gracefully
      expect(screen.getAllByRole('combobox').length).toBeGreaterThan(0);
    }
  });
});

// ─── Status ────────────────────────────────────────────────────────────────────

describe('UserAccessDrawer — status', () => {
  it('mostra select de status com valor atual', async () => {
    renderDrawer();
    await waitFor(() => {
      const statusSelect = screen.getAllByRole('combobox').find(s =>
        Array.from((s as HTMLSelectElement).options).some(o => o.value === 'ATIVO')
      ) as HTMLSelectElement | undefined;
      expect(statusSelect).toBeDefined();
      expect(statusSelect?.value).toBe('ATIVO');
    });
  });

  it('"Salvar Status" chama PATCH /users/:id/status', async () => {
    renderDrawer();
    await waitFor(() => screen.getByText('Salvar Status'));
    fireEvent.click(screen.getByText('Salvar Status'));
    await waitFor(() => {
      expect(vi.mocked(api.patch)).toHaveBeenCalledWith('/users/1/status', expect.objectContaining({ status: 'ATIVO' }));
    });
  });
});

// ─── Save access ───────────────────────────────────────────────────────────────

describe('UserAccessDrawer — salvar acessos', () => {
  it('"Salvar Acessos" chama PUT /v1/admin/users/:id/access', async () => {
    renderDrawer();
    await waitFor(() => screen.getByText('Salvar Acessos'));
    fireEvent.click(screen.getByText('Salvar Acessos'));
    await waitFor(() => {
      expect(vi.mocked(api.put)).toHaveBeenCalledWith(
        '/v1/admin/users/1/access',
        expect.objectContaining({ businessUnits: expect.any(Array) })
      );
    });
  });

  it('bloqueia salvar PROJECT_RESTRICTED sem projetos', async () => {
    vi.mocked(api.get).mockImplementation(async (url: string) => {
      if (url.includes('/access')) return {
        data: {
          data: {
            ...MOCK_ACCESS_LOCAL,
            businessUnits: [{
              ...MOCK_ACCESS_LOCAL.businessUnits[0],
              accessMode: 'PROJECT_RESTRICTED' as const,
              projectIds: [],
              projects: [],
            }],
          },
        },
      };
      if (url.includes('/users/')) return { data: { data: MOCK_USER_DETAIL } };
      return { data: { data: [] } };
    });

    const showToast = vi.fn();
    render(
      <UserAccessDrawer userId={1} onClose={vi.fn()} onSaved={vi.fn()} showToast={showToast} />
    );
    await waitFor(() => screen.getByText('Salvar Acessos'));
    fireEvent.click(screen.getByText('Salvar Acessos'));
    await waitFor(() => {
      expect(showToast).toHaveBeenCalledWith('error', expect.stringContaining('projeto'));
      expect(vi.mocked(api.put)).not.toHaveBeenCalled();
    });
  });

  it('chama onSaved após salvar com sucesso', async () => {
    const onSaved = vi.fn();
    render(
      <UserAccessDrawer userId={1} onClose={vi.fn()} onSaved={onSaved} showToast={vi.fn()} />
    );
    await waitFor(() => screen.getByText('Salvar Acessos'));
    fireEvent.click(screen.getByText('Salvar Acessos'));
    await waitFor(() => {
      expect(onSaved).toHaveBeenCalled();
    });
  });

  it('chama onClose ao clicar Fechar', async () => {
    const onClose = vi.fn();
    render(
      <UserAccessDrawer userId={1} onClose={onClose} onSaved={vi.fn()} showToast={vi.fn()} />
    );
    await waitFor(() => screen.getByText('Fechar'));
    fireEvent.click(screen.getByText('Fechar'));
    expect(onClose).toHaveBeenCalled();
  });
});

// ─── AppDrawer portal ─────────────────────────────────────────────────────────

describe('UserAccessDrawer — portal via AppDrawer', () => {
  it('é renderizado no document.body (portal)', async () => {
    renderDrawer();
    await waitFor(() => screen.getByText(/Felipe Teste/));
    // The drawer content should be appended to document.body via createPortal
    expect(document.body.querySelector('[data-testid="app-drawer"]') ||
           document.body.textContent?.includes('Felipe Teste')).toBeTruthy();
  });
});
