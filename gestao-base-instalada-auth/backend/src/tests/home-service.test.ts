/**
 * HomeService — catálogo da Início (D-20, D-21, UX-042, UX-024).
 * Testes sem banco: o knex é substituído por uma cadeia simulada.
 */

const chain: any = {
  where: jest.fn().mockReturnThis(),
  whereNull: jest.fn().mockReturnThis(),
  whereNotNull: jest.fn().mockReturnThis(),
  whereIn: jest.fn().mockReturnThis(),
  whereRaw: jest.fn().mockReturnThis(),
  whereNotExists: jest.fn().mockReturnThis(),
  select: jest.fn().mockReturnThis(),
  orderBy: jest.fn().mockReturnThis(),
  limit: jest.fn().mockReturnThis(),
  count: jest.fn().mockReturnThis(),
  first: jest.fn(),
};

jest.mock('../config/db', () => {
  const fn = jest.fn(() => chain);
  (fn as any).raw = jest.fn((sql: string) => sql);
  return fn;
});

jest.mock('../services/FavoritesService', () => ({
  FavoritesService: { list: jest.fn().mockResolvedValue([]) },
}));

import { HomeService, QUICK_ACTIONS_CATALOG, HOME_ROUTES } from '../services/HomeService';
import type { EffectivePermission } from '../services/UserService';
import type { OperationalScope } from '../services/OperationalScopeService';

const perm = (module_name: string, flags: Partial<EffectivePermission> = {}): EffectivePermission => ({
  module_name,
  description: null,
  can_create: false,
  can_read: false,
  can_update: false,
  can_delete: false,
  ...flags,
});

const FULL = (m: string) => perm(m, { can_create: true, can_read: true, can_update: true, can_delete: true });

const ALL_MODULES = ['base_instalada', 'ativos', 'contratos', 'projetos', 'clientes', 'aprovacao_usuarios', 'dashboard'];

// Rotas autenticadas existentes em frontend/src/App.tsx (sem query string).
const FRONTEND_ROUTES = [
  '/', '/dashboard', '/ativos', '/projetos', '/contratos', '/clientes', '/base-instalada',
  '/base-instalada/geral', '/aprovacoes/usuarios', '/localidades', '/eventos-dominio',
];

beforeEach(() => {
  jest.clearAllMocks();
  chain.first.mockReset();
});

describe('HomeService — catálogo de ações rápidas', () => {
  it('tem cerca de 6 ações, todas de tarefa (sem atalhos de navegação do menu)', () => {
    expect(QUICK_ACTIONS_CATALOG.length).toBeGreaterThanOrEqual(5);
    expect(QUICK_ACTIONS_CATALOG.length).toBeLessThanOrEqual(7);
    expect(QUICK_ACTIONS_CATALOG.some(a => a.key.startsWith('ver_'))).toBe(false);
    QUICK_ACTIONS_CATALOG.forEach(a => {
      expect(a.label).toBeTruthy();
      expect(a.description).toBeTruthy();
    });
  });

  it('"Aprovar usuários" aponta para /aprovacoes/usuarios (D-21)', () => {
    const action = QUICK_ACTIONS_CATALOG.find(a => a.key === 'aprovar_usuarios');
    expect(action?.route).toBe('/aprovacoes/usuarios');
    expect(QUICK_ACTIONS_CATALOG.some(a => a.route.includes('/settings/approvals'))).toBe(false);
  });

  it('as ações de criação abrem o formulário nas telas que leem ?action=new', () => {
    const byKey = Object.fromEntries(QUICK_ACTIONS_CATALOG.map(a => [a.key, a.route]));
    expect(byKey.novo_ativo).toBe('/ativos?action=new');
    expect(byKey.novo_contrato).toBe('/contratos?action=new');
    expect(byKey.novo_projeto).toBe('/projetos?action=new');
    expect(byKey.novo_cliente).toBe('/clientes?action=new');
    // Novo ciclo vai direto à visão geral da base (não à grade de projetos).
    expect(byKey.novo_ciclo.split('?')[0]).toBe('/base-instalada/geral');
  });

  it('todas as rotas do catálogo existem no frontend', () => {
    QUICK_ACTIONS_CATALOG.forEach(a => {
      expect(FRONTEND_ROUTES).toContain(a.route.split('?')[0]);
    });
    Object.values(HOME_ROUTES).forEach(r => expect(FRONTEND_ROUTES).toContain(r));
  });

  it('respeita as permissões: sem "criar" não há ações de criação', () => {
    const readOnly = ALL_MODULES.map(m => perm(m, { can_read: true }));
    const actions = HomeService.buildQuickActions(readOnly);
    expect(actions.map(a => a.key)).toEqual(['aprovar_usuarios']);
  });

  it('sem nenhuma permissão não devolve ações', () => {
    expect(HomeService.buildQuickActions([])).toEqual([]);
  });

  it('com permissão total devolve o catálogo completo, sem o campo interno requiredAction', () => {
    const actions = HomeService.buildQuickActions(ALL_MODULES.map(FULL));
    expect(actions).toHaveLength(QUICK_ACTIONS_CATALOG.length);
    actions.forEach(a => expect(a).not.toHaveProperty('requiredAction'));
  });
});

describe('HomeService — pendências', () => {
  const scope = (permissions: EffectivePermission[]): OperationalScope => ({
    userId: 1,
    businessUnitId: 1,
    roleId: 1,
    isGlobalBuAccess: true,
    allowedProjectIds: [],
    permissions,
    accessMode: 'GLOBAL_BU',
  });

  it('a pendência de aprovação e os atalhos apontam para as telas reais', async () => {
    chain.first.mockResolvedValue({ cnt: 2, name: 'BU Teste' });
    const data = await HomeService.getHomeData(1, 1, scope(ALL_MODULES.map(FULL)), { name: 'Teste', auth_type: 'local' });

    const byKey = Object.fromEntries(data.pending.map(p => [p.key, p]));
    expect(byKey.usuarios_pendentes.route).toBe('/aprovacoes/usuarios');
    // Pendências de ciclo abrem a visão geral já filtrada pelo status (UX-042)
    expect(byKey.ciclos_pendentes.route).toBe('/base-instalada/geral?status=PENDENTE&situacao=ATIVO');
    expect(byKey.ciclos_devolucao.route).toBe('/base-instalada/geral?status=EM_PROCESSO_DEVOLUCAO&situacao=ATIVO');
    expect(byKey.ciclos_implantacao.route).toBe('/base-instalada/geral?status=EM_IMPLANTACAO&situacao=ATIVO');
    expect(byKey.ciclos_sem_monitoramento.route).toBe('/base-instalada/geral?situacao=ATIVO');
    expect(byKey.ativos_sem_ciclo.route).toBe('/ativos');
    expect(byKey.contratos_vencendo.route).toBe('/contratos');
    data.pending.forEach(p => expect(p.route).not.toContain('/settings/approvals'));

    expect(data.quickActions.find(a => a.key === 'aprovar_usuarios')?.route).toBe('/aprovacoes/usuarios');
  });

  it('sem permissão de aprovação não lista a pendência de usuários', async () => {
    chain.first.mockResolvedValue({ cnt: 3, name: 'BU Teste' });
    const perms = ALL_MODULES.filter(m => m !== 'aprovacao_usuarios').map(FULL);
    const data = await HomeService.getHomeData(1, 1, scope(perms), { name: 'Teste', auth_type: 'local' });
    expect(data.pending.find(p => p.key === 'usuarios_pendentes')).toBeUndefined();
  });
});
