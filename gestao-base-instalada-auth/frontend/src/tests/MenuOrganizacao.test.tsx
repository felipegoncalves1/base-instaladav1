/**
 * Organização do menu (pedido do usuário, dez/2026): "Base Instalada" vira grupo com Ciclos e Ativos (e a fila das Solicitações do OE),
 * "Aprovação de Usuários" entra em Configurações, "Integração com o OE" junta-se às Integrações e as conversões da Administração Global
 * ficam na seção "Conversões". Contadores: o grupo recolhido mostra a soma (o "1" verdinho em Configurações) e, aberto, o item de onde
 * vem a pendência mostra o seu. Rotas e permissões não mudam.
 */
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { AuthenticatedLayout } from '../layouts/AuthenticatedLayout';
import {
  NAVIGATION,
  filterNavigation,
  flattenNavigation,
  getRouteMeta,
  groupBadge,
  itemBadge,
  onlyGlobalAdministration,
  type NavGroup,
  type NavItem,
} from '../layouts/navigation';

vi.mock('../assets/logo.svg', () => ({ default: 'logo.svg' }));
vi.mock('../context/AuthContext', () => ({ useAuth: vi.fn() }));
import { useAuth } from '../context/AuthContext';

const { mockListPending, mockResumoSolicitacoes, mockResumoPendencias } = vi.hoisted(() => ({
  mockListPending: vi.fn(),
  mockResumoSolicitacoes: vi.fn(),
  mockResumoPendencias: vi.fn(),
}));
vi.mock('../services/approvalService', async (original) => ({
  ...(await original<typeof import('../services/approvalService')>()),
  approvalService: { listPending: mockListPending },
}));
vi.mock('../services/solicitacoesOeService', async (original) => ({
  ...(await original<typeof import('../services/solicitacoesOeService')>()),
  solicitacoesOeService: { resumo: mockResumoSolicitacoes },
}));
vi.mock('../services/pendenciasIntegracaoService', async (original) => ({
  ...(await original<typeof import('../services/pendenciasIntegracaoService')>()),
  pendenciasIntegracaoService: { resumo: mockResumoPendencias },
}));

const BU = { business_unit_id: 1, business_unit_name: 'BU Principal', business_unit_code: 'BUP', role_id: 1, role_name: 'Administrador' };

function mockAuth(modules: string[], extra: Record<string, unknown> = {}) {
  vi.mocked(useAuth).mockReturnValue({
    user: { id: 1, name: 'Felipe Teste', login: 'fteste', businessUnits: [BU], photo: null },
    activeBU: BU,
    permissions: modules.map(module_name => ({ module_name, can_read: true, can_create: true, can_update: true, can_delete: true })),
    logout: vi.fn(),
    selectBU: vi.fn(),
    requiresBusinessUnitSelection: false,
    token: 'tok',
    loading: false,
    sessionInactivityMinutes: 30,
    ...extra,
  } as any);
}

/** O contador de aprovações só consulta com um token de acesso ainda válido (o interceptor não renova token em "/approval/"). */
const freshToken = () => `h.${btoa(JSON.stringify({ exp: Math.floor(Date.now() / 1000) + 3600 }))}.s`;

const renderLayout = (path = '/') => render(
  <MemoryRouter initialEntries={[path]}>
    <AuthenticatedLayout><div>Conteúdo principal</div></AuthenticatedLayout>
  </MemoryRouter>,
);

const nav = () => screen.getByRole('navigation', { name: 'Menu principal' });
const group = (key: string, entries = NAVIGATION) => entries.find((e): e is NavGroup => e.kind === 'group' && e.key === key);

beforeEach(() => {
  vi.clearAllMocks();
  localStorage.clear();
  mockListPending.mockResolvedValue({ data: { data: [] } });
  mockResumoSolicitacoes.mockResolvedValue({ data: { data: { aguardando_analise: 0, em_reanalise: 0 } } });
  mockResumoPendencias.mockResolvedValue({ data: { data: { contadores: { total: 0 } } } });
});

// ─── Agrupamento ─────────────────────────────────────────────────────────────

describe('Organização do menu — agrupamento', () => {
  it('no primeiro nível ficam Início, Dashboard e os grupos por assunto (nada mais solto)', () => {
    expect(filterNavigation(NAVIGATION, () => true, true).map(e => e.label)).toEqual([
      'Início', 'Dashboard', 'Base Instalada', 'Integrações', 'Cadastros', 'Configurações', 'Administração Global',
    ]);
  });

  it('Base Instalada reúne Ciclos (a tela da Base Instalada), Ativos e Solicitações do OE, com as mesmas rotas', () => {
    expect(group('base-instalada')!.items.map(i => [i.label, i.to])).toEqual([
      ['Ciclos', '/base-instalada'],
      ['Ativos', '/ativos'],
      ['Solicitações do OE', '/solicitacoes-oe'],
    ]);
  });

  it('Configurações tem Aprovação de Usuários logo depois de Usuários; Integração com o OE fica em Integrações', () => {
    expect(group('configuracoes')!.items.map(i => i.key)).toEqual(['usuarios', 'aprovacoes', 'perfis', 'ldap', 'smtp', 'auditoria', 'seguranca']);
    expect(group('integracoes')!.items.map(i => i.key)).toEqual(['pendencias-integracao', 'integracoes-escopo', 'eventos-dominio', 'webhooks', 'integracao-oe']);
  });

  it('Administração Global: as cinco conversões ficam na seção "Conversões", na ordem dos blocos', () => {
    const itens = group('admin-global')!.items;
    expect(itens.filter(i => !i.section).map(i => i.key)).toEqual(['empresas', 'administradores']);
    expect(itens.filter(i => i.section === 'Conversões').map(i => i.key)).toEqual([
      'conversao-filiais', 'conversao-projetos', 'conversao-catalogo', 'conversao-contratos-ativos', 'conversao-localidades',
    ]);
    expect(getRouteMeta('/admin-global/conversao-filiais').trail).toEqual(['Administração Global', 'Conversões', 'Conversão das filiais']);
  });

  it('nenhuma tela saiu do menu e nenhuma rota ou permissão mudou', () => {
    const regra = (i: NavItem) => i.globalAdminOnly ? 'global'
      : i.anyOf ? `anyOf:${i.anyOf.join(',')}`
        : `${i.module ?? ''}${i.globalAdminAlso ? '+global' : ''}`;
    const atual = Object.fromEntries(flattenNavigation(NAVIGATION).map(({ item }) => [item.to, regra(item)]));
    expect(atual).toEqual({
      '/': '',
      '/dashboard': 'dashboard',
      '/base-instalada': 'base_instalada',
      '/ativos': 'ativos',
      '/solicitacoes-oe': 'solicitacoes_oe',
      '/integracoes/pendencias': 'anyOf:webhook_events,eventos_dominio,integracoes',
      '/integracoes/escopo-contratado': 'integracoes',
      '/eventos-dominio': 'eventos_dominio',
      '/webhooks/eventos': 'webhook_events',
      '/settings/integracao-oe': 'integracoes+global',
      '/projetos': 'projetos',
      '/contratos': 'contratos',
      '/cadastros/filiais': 'filiais',
      '/localidades': 'localidades',
      '/clientes': 'clientes',
      '/vinculos-clientes': 'vinculos_clientes',
      '/cadastros/fabricantes': 'fabricantes',
      '/cadastros/tecnologias': 'tecnologias',
      '/cadastros/tipos-ativo': 'tipos_ativo',
      '/cadastros/modelos-ativo': 'modelos_ativo',
      '/settings/users': 'usuarios',
      '/aprovacoes/usuarios': 'aprovacao_usuarios',
      '/settings/roles': 'papeis_permissoes',
      '/settings/auth': 'configuracoes_ldap',
      '/settings/smtp': 'smtp',
      '/settings/audit': 'auditoria',
      '/settings/security': 'seguranca',
      '/admin-global/empresas': 'global',
      '/admin-global/administradores': 'global',
      '/admin-global/conversao-filiais': 'global',
      '/admin-global/conversao-projetos': 'global',
      '/admin-global/conversao-catalogo': 'global',
      '/admin-global/conversao-contratos-ativos': 'global',
      '/admin-global/conversao-localidades': 'global',
    });
  });

  it('trilha: "Base Instalada › Ciclos", com as subpáginas (Pendências para o OE, Visão geral) sob Ciclos', () => {
    expect(getRouteMeta('/base-instalada').trail).toEqual(['Base Instalada', 'Ciclos']);
    expect(getRouteMeta('/base-instalada/pendencias-oe')).toMatchObject({ title: 'Pendências para o OE', trail: ['Base Instalada', 'Ciclos', 'Pendências para o OE'] });
    expect(getRouteMeta('/base-instalada/geral').trail).toEqual(['Base Instalada', 'Ciclos', 'Visão geral']);
    expect(getRouteMeta('/aprovacoes/usuarios').trail).toEqual(['Configurações', 'Aprovação de Usuários']);
    expect(getRouteMeta('/settings/integracao-oe').trail).toEqual(['Integrações', 'Integração com o OE']);
  });

  it('o grupo Base Instalada abre sozinho nas telas dele, com o item certo ativo', () => {
    mockAuth(['base_instalada', 'ativos']);
    renderLayout('/base-instalada/pendencias-oe');
    expect(within(nav()).getByRole('button', { name: /Base Instalada/ })).toHaveAttribute('aria-expanded', 'true');
    expect(within(nav()).getByRole('link', { name: 'Ciclos' })).toHaveAttribute('aria-current', 'page');
    expect(within(nav()).getByRole('link', { name: 'Ativos' })).not.toHaveAttribute('aria-current');
  });
});

// ─── Visibilidade por permissão ──────────────────────────────────────────────

describe('Organização do menu — visibilidade por permissão', () => {
  it('o grupo Base Instalada aparece com qualquer um dos submenus, só com os que a pessoa pode ver', () => {
    const casos: Array<[string, string]> = [['base_instalada', 'ciclos'], ['ativos', 'ativos'], ['solicitacoes_oe', 'solicitacoes-oe']];
    for (const [modulo, chave] of casos) {
      const grupo = group('base-instalada', filterNavigation(NAVIGATION, m => m === modulo));
      expect(grupo?.items.map(i => i.key)).toEqual([chave]);
    }
    expect(group('base-instalada', filterNavigation(NAVIGATION, m => m === 'dashboard'))).toBeUndefined();
  });

  it('só com ativos, o grupo Base Instalada abre só com Ativos', () => {
    mockAuth(['ativos']);
    renderLayout('/');
    fireEvent.click(within(nav()).getByRole('button', { name: /Base Instalada/ }));
    const lista = document.getElementById('lateral-grupo-base-instalada')!;
    expect(within(lista).getAllByRole('link').map(a => a.textContent)).toEqual(['Ativos']);
  });

  it('sem nenhum dos módulos da Base Instalada, o grupo não aparece', () => {
    mockAuth(['dashboard']);
    renderLayout('/');
    expect(within(nav()).queryByText('Base Instalada')).not.toBeInTheDocument();
  });

  it('Integração com o OE: visível ao administrador global sem o módulo, em Integrações (Configurações não aparece por causa dela)', () => {
    const entries = filterNavigation(NAVIGATION, () => false, true);
    expect(group('integracoes', entries)?.items.map(i => i.key)).toEqual(['integracao-oe']);
    expect(group('configuracoes', entries)).toBeUndefined();
    // Administrador global sem empresa no contexto (CTX-01): a configuração da integração e a Administração Global.
    expect(onlyGlobalAdministration(filterNavigation(NAVIGATION, () => true, true)).map(e => e.label)).toEqual(['Integrações', 'Administração Global']);
  });
});

// ─── Contadores ──────────────────────────────────────────────────────────────

describe('Contadores do menu — regras (itemBadge e groupBadge)', () => {
  const configuracoes = group('configuracoes')!;
  const aprovacoes = configuracoes.items.find(i => i.key === 'aprovacoes')!;

  it('sem pendência (zero, desconhecido ou sem permissão) não há contador', () => {
    for (const counts of [{}, { approvals: null }, { approvals: 0 }]) {
      expect(itemBadge(aprovacoes, counts)).toBeNull();
      expect(groupBadge(configuracoes, counts)).toBeNull();
    }
  });

  it('o item mostra o seu contador e o grupo a soma, com o texto do tipo no singular e no plural', () => {
    expect(itemBadge(aprovacoes, { approvals: 1 })).toEqual({ count: 1, noun: 'aprovação pendente' });
    expect(groupBadge(configuracoes, { approvals: 1 })).toEqual({ count: 1, noun: 'aprovação pendente' });
    expect(groupBadge(configuracoes, { approvals: 4 })).toEqual({ count: 4, noun: 'aprovações pendentes' });
    // Contador de outro grupo não entra na soma.
    expect(groupBadge(configuracoes, { solicitacoes_oe: 5 })).toBeNull();
    expect(groupBadge(group('base-instalada')!, { solicitacoes_oe: 5 })).toEqual({ count: 5, noun: 'solicitações pendentes' });
    expect(groupBadge(group('integracoes')!, { pendencias_integracao: 1 })).toEqual({ count: 1, noun: 'pendência sem ciência' });
  });

  it('grupo com contadores de tipos diferentes soma tudo e diz "pendências"', () => {
    const misto: NavGroup = { ...configuracoes, items: [aprovacoes, { ...aprovacoes, key: 'outro', badge: 'solicitacoes_oe' }] };
    expect(groupBadge(misto, { approvals: 1, solicitacoes_oe: 2 })).toEqual({ count: 3, noun: 'pendências' });
  });
});

describe('Contadores do menu — menu lateral', () => {
  it('com 1 aprovação pendente: Configurações recolhido mostra o "1"; aberto, o "1" fica em Aprovação de Usuários', async () => {
    localStorage.setItem('token', freshToken());
    mockListPending.mockResolvedValue({ data: { data: [{ id: 7 }] } });
    mockAuth(['usuarios', 'aprovacao_usuarios']);
    renderLayout('/');

    const config = await within(nav()).findByRole('button', { name: 'Configurações, 1 aprovação pendente' });
    expect(config).toHaveAttribute('aria-expanded', 'false');
    expect(within(nav()).getAllByText('1')).toHaveLength(1);

    fireEvent.click(config);
    expect(config).toHaveAttribute('aria-expanded', 'true');
    expect(config).toHaveAccessibleName('Configurações');
    expect(within(nav()).getByRole('link', { name: 'Aprovação de Usuários, 1 aprovação pendente' })).toHaveAttribute('href', '/aprovacoes/usuarios');
    expect(within(nav()).getByRole('link', { name: 'Usuários' })).toBeInTheDocument();
    expect(within(nav()).getAllByText('1')).toHaveLength(1);

    // Fechado de novo, o contador volta para o grupo.
    fireEvent.click(config);
    expect(config).toHaveAccessibleName('Configurações, 1 aprovação pendente');
    expect(within(nav()).queryByText('Aprovação de Usuários')).not.toBeInTheDocument();
  });

  it('no menu recolhido em trilho, o grupo anuncia a pendência e, aberto, o item a anuncia', async () => {
    localStorage.setItem('token', freshToken());
    localStorage.setItem('sidebarCollapsed', 'true');
    mockListPending.mockResolvedValue({ data: { data: [{ id: 7 }, { id: 8 }] } });
    mockAuth(['usuarios', 'aprovacao_usuarios']);
    renderLayout('/');

    const config = await within(nav()).findByRole('button', { name: 'Configurações (2 aprovações pendentes)' });
    fireEvent.click(config);
    expect(config).toHaveAccessibleName('Configurações');
    expect(within(nav()).getByRole('link', { name: 'Aprovação de Usuários (2 aprovações pendentes)' })).toHaveAttribute('href', '/aprovacoes/usuarios');
  });

  it('sem aprovação pendente, nenhum contador no grupo nem no item', async () => {
    localStorage.setItem('token', freshToken());
    mockListPending.mockResolvedValue({ data: { data: [] } });
    mockAuth(['usuarios', 'aprovacao_usuarios']);
    renderLayout('/');

    await waitFor(() => expect(mockListPending).toHaveBeenCalled());
    const config = within(nav()).getByRole('button', { name: 'Configurações' });
    fireEvent.click(config);
    expect(within(nav()).getByRole('link', { name: 'Aprovação de Usuários' })).toBeInTheDocument();
    expect(within(nav()).queryByText(/pendente/)).not.toBeInTheDocument();
  });

  it('sem a permissão aprovacao_usuarios, as pendências não são consultadas', async () => {
    localStorage.setItem('token', freshToken());
    mockAuth(['usuarios']);
    renderLayout('/');
    expect(within(nav()).getByRole('button', { name: 'Configurações' })).toBeInTheDocument();
    await waitFor(() => expect(mockListPending).not.toHaveBeenCalled());
  });

  it('o mesmo padrão em Base Instalada: o grupo mostra as Solicitações do OE e, aberto, o item as mostra', async () => {
    mockResumoSolicitacoes.mockResolvedValue({ data: { data: { aguardando_analise: 2, em_reanalise: 1 } } });
    mockAuth(['base_instalada', 'ativos', 'solicitacoes_oe']);
    renderLayout('/');

    const grupo = await within(nav()).findByRole('button', { name: 'Base Instalada, 3 solicitações pendentes' });
    fireEvent.click(grupo);
    expect(grupo).toHaveAccessibleName('Base Instalada');
    expect(within(nav()).getByRole('link', { name: 'Solicitações do OE, 3 solicitações pendentes' })).toHaveAttribute('href', '/solicitacoes-oe');
    expect(within(nav()).getByRole('link', { name: 'Ciclos' })).toBeInTheDocument();
  });
});

describe('Contadores do menu — menu no topo', () => {
  it('o grupo mostra a soma e, aberto o menu suspenso, o item de onde vem a pendência mostra o seu', async () => {
    localStorage.setItem('token', freshToken());
    mockListPending.mockResolvedValue({ data: { data: [{ id: 7 }] } });
    mockAuth(['usuarios', 'aprovacao_usuarios'], { preferences: { menuLayout: 'top', theme: 'light', menuColor: 'verde' } });
    renderLayout('/');

    const config = await within(nav()).findByRole('button', { name: 'Configurações, 1 aprovação pendente' });
    fireEvent.keyDown(config, { key: 'ArrowDown' });
    const menu = await screen.findByRole('menu');
    expect(within(menu).getByRole('menuitem', { name: 'Aprovação de Usuários, 1 aprovação pendente' })).toHaveAttribute('href', '/aprovacoes/usuarios');
    expect(within(menu).getByRole('menuitem', { name: 'Usuários' })).toBeInTheDocument();
  });

  it('o menu suspenso mostra as seções do grupo (ex.: "Conversões" da Administração Global)', async () => {
    mockAuth([], { isGlobalAdmin: true, preferences: { menuLayout: 'top', theme: 'light', menuColor: 'verde' } });
    renderLayout('/');
    fireEvent.keyDown(within(nav()).getByRole('button', { name: /Administração Global/ }), { key: 'ArrowDown' });
    const menu = await screen.findByRole('menu');
    expect(within(menu).getByText('Conversões')).toBeInTheDocument();
    expect(within(menu).getByRole('menuitem', { name: 'Conversão das filiais' })).toHaveAttribute('href', '/admin-global/conversao-filiais');
  });
});
