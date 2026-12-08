/**
 * UserAccessDrawer.test.tsx
 * Testa o drawer "Gerenciar conta":
 * - renderização de BUs vinculadas, perfis e escopo
 * - seletor de projetos para PROJECT_RESTRICTED
 * - resumo de permissões recolhível
 * - adicionar/remover BU
 * - salvamento único que envia só as seções alteradas (UX-016 / D-11)
 * - confirmação ao fechar com alterações pendentes
 * - bloqueio de autoexclusão/autobloqueio (D-12)
 * - aviso para usuário de rede (AD)
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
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

function renderDrawer(props: {
  userId?: number | null;
  currentUserId?: number | null;
  onClose?: () => void;
  onSaved?: () => void;
} = {}) {
  const userId = Object.prototype.hasOwnProperty.call(props, 'userId') ? (props.userId ?? null) : 1;
  return render(
    <UserAccessDrawer
      userId={userId}
      currentUserId={props.currentUserId ?? 99}
      onClose={props.onClose ?? vi.fn()}
      onSaved={props.onSaved ?? vi.fn()}
    />
  );
}

const saveButton = () => screen.getByRole('button', { name: 'Salvar alterações' });
// O "X" do cabeçalho também se chama "Fechar"; o do rodapé tem o texto visível.
const footerCloseButton = () => screen.getByText('Fechar', { selector: 'button' });

async function waitLoaded() {
  await waitFor(() => screen.getByText('Dados do usuário'));
}

function statusSelect() {
  return screen.getAllByRole('combobox').find(s =>
    Array.from((s as HTMLSelectElement).options).some(o => o.value === 'BLOQUEADO')
  ) as HTMLSelectElement;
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
    expect(screen.queryByText(/Gerenciar conta/)).not.toBeInTheDocument();
  });

  it('mostra SkeletonUserAccessCard enquanto carrega', () => {
    vi.mocked(api.get).mockImplementation(() => new Promise(() => {}));
    renderDrawer();
    expect(document.querySelector('[data-skeleton]')).toBeInTheDocument();
  });

  it('mostra nome do usuário no título após carregar', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByText('Gerenciar conta: Felipe Teste')).toBeInTheDocument();
    });
  });

  it('mostra tipo de login (glossário "Local") e login no subtítulo', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByText('Local · fteste')).toBeInTheDocument();
    });
  });

  it('mostra erro com "Tentar novamente" quando o carregamento falha', async () => {
    vi.mocked(api.get).mockRejectedValue({ response: { data: { error: 'Falhou' } } });
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByText('Não foi possível carregar os dados do usuário.')).toBeInTheDocument();
      expect(screen.getByRole('button', { name: /Tentar novamente/ })).toBeInTheDocument();
    });
  });
});

// ─── Dados do usuário ──────────────────────────────────────────────────────────

describe('UserAccessDrawer — dados do usuário local', () => {
  it('mostra seção "Dados do usuário" para local', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByRole('heading', { name: 'Dados do usuário' })).toBeInTheDocument();
    });
  });

  it('campos têm rótulo ligado e vêm preenchidos', async () => {
    renderDrawer();
    await waitLoaded();
    expect(screen.getByLabelText('Nome')).toHaveValue('Felipe Teste');
    expect(screen.getByLabelText('E-mail')).toHaveValue('felipe@test.com');
    expect(screen.getByLabelText('Cargo / Função')).toHaveValue('Desenvolvedor');
  });
});

// ─── Usuário AD ───────────────────────────────────────────────────────────────

describe('UserAccessDrawer — usuário de rede (AD)', () => {
  beforeEach(() => {
    vi.mocked(api.get).mockImplementation(async (url: string) => {
      if (url.includes('/access')) return { data: { data: MOCK_ACCESS_AD } };
      if (url.includes('/users/')) return { data: { data: { ...MOCK_USER_DETAIL, auth_type: 'ad' } } };
      return { data: { data: [] } };
    });
  });

  it('mostra aviso informativo para usuário de rede (AD)', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByText(/Usuário de rede \(AD\)\. Nome, e-mail e login são gerenciados pelo Active Directory/)).toBeInTheDocument();
    });
  });

  it('subtítulo usa o termo "Rede (AD)"', async () => {
    renderDrawer();
    await waitFor(() => expect(screen.getByText('Rede (AD) · fteste')).toBeInTheDocument());
  });

  it('nome e e-mail ficam bloqueados para AD', async () => {
    renderDrawer();
    await waitLoaded();
    expect(screen.getByDisplayValue('Felipe Teste')).toBeDisabled();
    expect(screen.getByDisplayValue('felipe@test.com')).toBeDisabled();
  });

  it('salva só departamento e cargo para AD', async () => {
    renderDrawer();
    await waitLoaded();
    fireEvent.change(screen.getByLabelText('Departamento'), { target: { value: 'Compras' } });
    fireEvent.click(saveButton());
    await waitFor(() => {
      expect(api.patch).toHaveBeenCalledWith('/users/1', { department: 'Compras', position: 'Desenvolvedor' });
    });
  });
});

// ─── Business Units ────────────────────────────────────────────────────────────

describe('UserAccessDrawer — BUs', () => {
  it('mostra nome da BU vinculada', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByText('BU Principal')).toBeInTheDocument();
    });
  });

  it('mostra perfil da BU como selo no cartão', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getAllByText('Administrador').length).toBeGreaterThan(0);
    });
  });

  it('mostra escopo GLOBAL_BU selecionado', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByLabelText('Todos os Projetos da empresa')).toBeChecked();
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
      expect(screen.getByText(/não tem nenhuma empresa vinculada/i)).toBeInTheDocument();
    });
  });

  it('botão "Adicionar BU" aparece quando há BUs disponíveis', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Adicionar empresa' })).toBeInTheDocument();
    });
  });

  it('formulário de adição de BU aparece ao clicar em "Adicionar BU"', async () => {
    renderDrawer();
    await waitFor(() => screen.getByRole('button', { name: 'Adicionar empresa' }));
    fireEvent.click(screen.getByRole('button', { name: 'Adicionar empresa' }));
    expect(screen.getByText('Vincular nova empresa')).toBeInTheDocument();
  });

  it('Empresa e Perfil de "Vincular nova empresa": lista fora da gaveta (portal) e sem a linha "Nenhuma…" junto com os resultados', async () => {
    renderDrawer();
    await waitFor(() => screen.getByRole('button', { name: 'Adicionar empresa' }));
    fireEvent.click(screen.getByRole('button', { name: 'Adicionar empresa' }));
    fireEvent.click(screen.getByRole('button', { name: /^Empresa Selecione a empresa/ }));
    const lista = await screen.findByRole('listbox');
    expect(within(lista).getAllByRole('option').length).toBeGreaterThan(0);
    expect(screen.queryByText('Nenhuma empresa disponível')).not.toBeInTheDocument();
    // Portal: o painel não fica dentro da gaveta (a rolagem dela não corta a lista).
    expect(screen.getByRole('dialog', { hidden: true }).contains(lista)).toBe(false);
    fireEvent.keyDown(screen.getByRole('combobox', { name: /^Pesquisar/ }), { key: 'Escape' });
    fireEvent.click(screen.getByRole('button', { name: /^Perfil Selecione o perfil/ }));
    expect(within(await screen.findByRole('listbox')).getAllByRole('option').length).toBeGreaterThan(0);
    expect(screen.queryByText('Nenhum perfil encontrado')).not.toBeInTheDocument();
  });

  it('valida BU e perfil junto aos campos ao vincular sem selecionar', async () => {
    renderDrawer();
    await waitFor(() => screen.getByRole('button', { name: 'Adicionar empresa' }));
    fireEvent.click(screen.getByRole('button', { name: 'Adicionar empresa' }));
    fireEvent.click(screen.getByRole('button', { name: 'Vincular empresa' }));
    expect(await screen.findByText('Selecione a empresa.')).toBeInTheDocument();
    expect(screen.getByText('Selecione o perfil.')).toBeInTheDocument();
    // AJ-USR-02: a abrangência não vem marcada — é escolha explícita.
    expect(screen.getByText('Escolha a abrangência: Todos os Projetos da empresa ou Projetos selecionados.')).toBeInTheDocument();
  });

  it('pode remover BU vinculada (botão com nome acessível)', async () => {
    renderDrawer();
    const remove = await screen.findByRole('button', { name: 'Remover acesso à empresa BU Principal' });
    fireEvent.click(remove);
    await waitFor(() => {
      expect(screen.getByText(/não tem nenhuma empresa vinculada/i)).toBeInTheDocument();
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
      expect(screen.getByText(/Projetos selecionados — /)).toBeInTheDocument();
    });
  });

  it('mostra radio "Projetos selecionados" selecionado', async () => {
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
    const remove = await screen.findByRole('button', { name: 'Remover projeto Projeto Alpha' });
    fireEvent.click(remove);
    await waitFor(() => {
      expect(screen.queryByText('Projeto Alpha')).not.toBeInTheDocument();
    });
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
    const globalRadio = screen.getAllByRole('radio').find(r => (r as HTMLInputElement).value === 'GLOBAL_BU')!;
    fireEvent.click(globalRadio);
    await waitFor(() => {
      expect(screen.queryByText('Projeto Alpha')).not.toBeInTheDocument();
      expect(screen.queryByText(/Projetos autorizados/)).not.toBeInTheDocument();
    });
  });
});

// ─── Pesquisa de projetos ───────────────────────────────────────────────────────

describe('UserAccessDrawer — vínculo sem abrangência (AJ-USR-02)', () => {
  const MOCK_SEM_ABRANGENCIA = {
    ...MOCK_ACCESS_LOCAL,
    businessUnits: [{ ...MOCK_ACCESS_LOCAL.businessUnits[0], accessMode: null }],
  };

  beforeEach(() => {
    vi.mocked(api.get).mockImplementation(async (url: string) => {
      if (url.includes('/access')) return { data: { data: MOCK_SEM_ABRANGENCIA } };
      if (url.includes('/users/')) return { data: { data: MOCK_USER_DETAIL } };
      return { data: { data: [] } };
    });
  });

  it('nenhuma abrangência vem marcada, o aviso explica e salvar exige a escolha', async () => {
    renderDrawer();
    await waitLoaded();
    expect(await screen.findByText('Abrangência não definida: o usuário não vê nenhum Projeto desta empresa até você escolher.')).toBeInTheDocument();
    expect(screen.getByLabelText('Todos os Projetos da empresa')).not.toBeChecked();
    expect(screen.getByLabelText('Projetos selecionados')).not.toBeChecked();

    fireEvent.click(screen.getByLabelText('Projetos selecionados'));
    fireEvent.click(screen.getByLabelText('Todos os Projetos da empresa'));
    fireEvent.click(saveButton());
    await waitFor(() => expect(api.put).toHaveBeenCalledWith('/v1/admin/users/1/access', expect.objectContaining({
      businessUnits: [expect.objectContaining({ businessUnitId: 10, accessMode: 'GLOBAL_BU' })],
    })));
  });
});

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

  it('mostra campo de busca rotulado para PROJECT_RESTRICTED', async () => {
    renderDrawer();
    await waitFor(() => {
      expect(screen.getByPlaceholderText(/Buscar projetos/i)).toBeInTheDocument();
      expect(screen.getByLabelText('Buscar projetos da empresa BU Principal')).toBeInTheDocument();
    });
  });

  it('busca projetos ao pressionar Enter', async () => {
    renderDrawer();
    await waitFor(() => screen.getByPlaceholderText(/Buscar projetos/i));
    fireEvent.change(screen.getByPlaceholderText(/Buscar projetos/i), { target: { value: 'Beta' } });
    fireEvent.keyDown(screen.getByPlaceholderText(/Buscar projetos/i), { key: 'Enter' });
    await waitFor(() => {
      expect(vi.mocked(api.get)).toHaveBeenCalledWith('/v1/admin/projects-by-bu/10', { params: { search: 'Beta' } });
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
      expect(screen.getByText('PJ-007')).toBeInTheDocument();
    });
  });
});

// ─── Resumo de permissões ──────────────────────────────────────────────────────

describe('UserAccessDrawer — permissões herdadas', () => {
  it('seção de permissões recolhida por padrão', async () => {
    renderDrawer();
    const toggle = await screen.findByRole('button', { name: /Permissões herdadas/ });
    expect(toggle).toHaveAttribute('aria-expanded', 'false');
    expect(screen.queryByText('Módulo')).not.toBeInTheDocument();
  });

  it('expande ao clicar e mostra módulos', async () => {
    renderDrawer();
    fireEvent.click(await screen.findByRole('button', { name: /Permissões herdadas/ }));
    await waitFor(() => {
      expect(screen.getByText('Módulo')).toBeInTheDocument();
      expect(screen.getByText('Ativos')).toBeInTheDocument();
      expect(screen.getByText('Dashboard')).toBeInTheDocument();
    });
  });

  it('atualiza permissões ao trocar o perfil', async () => {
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
    await waitLoaded();
    fireEvent.click(screen.getByRole('button', { name: /^Perfil/ }));
    fireEvent.click(await screen.findByRole('option', { name: 'Operador' }));
    await waitFor(() => {
      expect(vi.mocked(api.get)).toHaveBeenCalledWith('/permissions', expect.objectContaining({ params: { role_id: 2 } }));
    });
  });
});

// ─── Status ────────────────────────────────────────────────────────────────────

describe('UserAccessDrawer — status', () => {
  it('mostra select de status com valor atual', async () => {
    renderDrawer();
    await waitLoaded();
    expect(statusSelect().value).toBe('ATIVO');
  });
});

// ─── Salvamento único (UX-016 / D-11) ──────────────────────────────────────────

describe('UserAccessDrawer — "Salvar alterações" único', () => {
  it('cenário 1: começa desabilitado e sem marcadores', async () => {
    renderDrawer();
    await waitLoaded();
    expect(saveButton()).toBeDisabled();
    expect(screen.queryByText('Alterações não salvas')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Salvar Dados' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Salvar Status' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Salvar Acessos' })).not.toBeInTheDocument();
  });

  it('cenários 2 e 3: marca as seções alteradas e envia só dados e acessos', async () => {
    const onSaved = vi.fn();
    renderDrawer({ onSaved });
    await waitLoaded();

    fireEvent.change(screen.getByLabelText('Cargo / Função'), { target: { value: 'Coordenador' } });
    fireEvent.click(screen.getByRole('button', { name: 'Remover acesso à empresa BU Principal' }));

    await waitFor(() => expect(screen.getAllByText('Alterações não salvas')).toHaveLength(2));
    const dadosSection = screen.getByRole('region', { name: 'Dados do usuário' });
    const acessosSection = screen.getByRole('region', { name: 'Acesso por empresa' });
    const statusSection = screen.getByRole('region', { name: 'Status de acesso' });
    expect(within(dadosSection).getByText('Alterações não salvas')).toBeInTheDocument();
    expect(within(acessosSection).getByText('Alterações não salvas')).toBeInTheDocument();
    expect(within(statusSection).queryByText('Alterações não salvas')).not.toBeInTheDocument();
    expect(saveButton()).toBeEnabled();

    fireEvent.click(saveButton());

    await waitFor(() => {
      expect(api.patch).toHaveBeenCalledWith('/users/1', expect.objectContaining({ position: 'Coordenador', name: 'Felipe Teste' }));
      expect(api.put).toHaveBeenCalledWith('/v1/admin/users/1/access', { businessUnits: [] });
    });
    expect(api.patch).not.toHaveBeenCalledWith('/users/1/status', expect.anything());
    await waitFor(() => expect(onSaved).toHaveBeenCalled());
  });

  it('cenário 4: "Fechar" com pendência pede confirmação e descarta sem requisição', async () => {
    const onClose = vi.fn();
    renderDrawer({ onClose });
    await waitLoaded();

    fireEvent.click(screen.getByRole('button', { name: 'Remover acesso à empresa BU Principal' }));
    fireEvent.click(footerCloseButton());

    expect(await screen.findByText('Descartar alterações?')).toBeInTheDocument();
    expect(onClose).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole('button', { name: 'Descartar' }));
    await waitFor(() => expect(onClose).toHaveBeenCalled());
    expect(api.patch).not.toHaveBeenCalled();
    expect(api.put).not.toHaveBeenCalled();
  });

  it('"Fechar" sem alterações fecha direto', async () => {
    const onClose = vi.fn();
    renderDrawer({ onClose });
    await waitLoaded();
    fireEvent.click(footerCloseButton());
    expect(onClose).toHaveBeenCalled();
    expect(screen.queryByText('Descartar alterações?')).not.toBeInTheDocument();
  });

  it('cenário 5: nome apagado mostra erro junto ao campo e não envia nada', async () => {
    renderDrawer();
    await waitLoaded();
    fireEvent.change(screen.getByLabelText('Nome'), { target: { value: '' } });
    fireEvent.click(saveButton());

    const nome = screen.getByLabelText('Nome');
    await waitFor(() => expect(nome).toHaveAttribute('aria-invalid', 'true'));
    expect(screen.getAllByText('Nome é obrigatório.').length).toBeGreaterThan(0);
    expect(screen.getByText('1 campo precisa de atenção')).toBeInTheDocument();
    expect(api.patch).not.toHaveBeenCalled();
    expect(api.put).not.toHaveBeenCalled();
  });

  it('bloqueia salvar acesso por projetos sem projeto, com erro no cartão da BU', async () => {
    renderDrawer();
    await waitLoaded();
    fireEvent.click(screen.getByLabelText('Projetos selecionados'));
    fireEvent.click(saveButton());
    await waitFor(() => {
      expect(screen.getAllByText('Selecione ao menos um Projeto ou escolha Todos os Projetos da empresa. (BU Principal)', { exact: false }).length).toBeGreaterThan(0);
    });
    expect(api.put).not.toHaveBeenCalled();
  });

  it('cenário 6: falha parcial identifica a seção e mantém o marcador nela', async () => {
    vi.mocked(api.patch).mockImplementation(async (url: string) => {
      if (url.endsWith('/status')) throw { response: { data: { error: 'Status inválido.' } } };
      return { data: { success: true } };
    });
    const onSaved = vi.fn();
    renderDrawer({ onSaved });
    await waitLoaded();

    fireEvent.change(statusSelect(), { target: { value: 'INATIVO' } });
    fireEvent.click(screen.getByRole('button', { name: 'Remover acesso à empresa BU Principal' }));
    fireEvent.click(saveButton());

    await waitFor(() => {
      expect(screen.getByText(/Não foi possível salvar "Status de acesso": Status inválido\./)).toBeInTheDocument();
    });
    expect(api.patch).toHaveBeenCalledWith('/users/1/status', { status: 'INATIVO' });
    expect(api.put).toHaveBeenCalledWith('/v1/admin/users/1/access', { businessUnits: [] });

    const statusSection = screen.getByRole('region', { name: 'Status de acesso' });
    const acessosSection = screen.getByRole('region', { name: 'Acesso por empresa' });
    expect(within(statusSection).getByText('Alterações não salvas')).toBeInTheDocument();
    expect(within(acessosSection).queryByText('Alterações não salvas')).not.toBeInTheDocument();
    expect(onSaved).toHaveBeenCalled();
  });
});

// ─── Excluir usuário e própria conta (UX-018 / D-12) ──────────────────────────

describe('UserAccessDrawer — excluir usuário', () => {
  it('usa ConfirmDialog destrutivo com consequência (sem window.confirm)', async () => {
    const confirmSpy = vi.spyOn(window, 'confirm');
    const onClose = vi.fn();
    const onSaved = vi.fn();
    renderDrawer({ onClose, onSaved });
    await waitLoaded();

    fireEvent.click(screen.getByRole('button', { name: 'Excluir usuário' }));
    const dialog = await screen.findByRole('alertdialog');
    expect(within(dialog).getByText('A conta de Felipe Teste será excluída.')).toBeInTheDocument();
    expect(within(dialog).getByText(/só o suporte conseguirá recuperá-lo/)).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Voltar' })).toBeInTheDocument();

    fireEvent.click(within(dialog).getByRole('button', { name: 'Excluir usuário' }));
    await waitFor(() => {
      expect(api.delete).toHaveBeenCalledWith('/users/1');
      expect(onSaved).toHaveBeenCalled();
      expect(onClose).toHaveBeenCalled();
    });
    expect(confirmSpy).not.toHaveBeenCalled();
    confirmSpy.mockRestore();
  });

  it('D-12: impede excluir ou bloquear a própria conta, com explicação', async () => {
    renderDrawer({ userId: 1, currentUserId: 1 });
    await waitLoaded();

    const excluir = screen.getByRole('button', { name: 'Excluir usuário' });
    expect(excluir).toBeDisabled();
    expect(excluir).toHaveAccessibleDescription(/Você não pode excluir ou bloquear a própria conta\./);
    expect(statusSelect()).toBeDisabled();
    expect(screen.getAllByText(/Você não pode excluir ou bloquear a própria conta\./).length).toBeGreaterThan(0);
  });

  it('conta de outro usuário pode ser excluída e bloqueada', async () => {
    renderDrawer({ userId: 1, currentUserId: 2 });
    await waitLoaded();
    expect(screen.getByRole('button', { name: 'Excluir usuário' })).toBeEnabled();
    expect(statusSelect()).toBeEnabled();
    expect(screen.queryByText(/Você não pode excluir ou bloquear a própria conta\./)).not.toBeInTheDocument();
  });
});
