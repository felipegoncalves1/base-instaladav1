import db from '../config/db';
import type { OperationalScope } from './OperationalScopeService';
import type { EffectivePermission } from './UserService';
import { FavoritesService } from './FavoritesService';

// ─── Types ────────────────────────────────────────────────────────────────────

interface WelcomeData {
  userName: string;
  activeBusinessUnit: { id: number; name: string };
  roleName: string;
  authType: string;
  businessUnitsCount: number;
  accessMode: 'GLOBAL_BU' | 'PROJECT_RESTRICTED';
  authorizedProjectsCount: number | null;
}

interface QuickAction {
  key: string;
  label: string;
  /** Frase curta com a intenção da ação (exibida sob o rótulo). */
  description: string;
  route: string;
  moduleName: string;
  icon: string;
}

interface PendingItem {
  key: string;
  label: string;
  count: number;
  description: string;
  route: string;
  severity: 'danger' | 'warning' | 'info';
}

interface AuthorizedProjectsData {
  mode: 'GLOBAL_BU' | 'PROJECT_RESTRICTED';
  message: string;
  items: Array<{ id: number; codigo_projeto: string; nome_projeto: string; status: string }>;
}

// ─── Destinos ─────────────────────────────────────────────────────────────────
// Rotas que existem em frontend/src/App.tsx. Atalhos e pendências apontam para
// a tela que executa a tarefa (D-21: a aprovação fica em /aprovacoes/usuarios).

export const HOME_ROUTES = {
  aprovacaoUsuarios: '/aprovacoes/usuarios',
  baseInstaladaGeral: '/base-instalada/geral',
  ativos: '/ativos',
  contratos: '/contratos',
} as const;

/** Visão geral da Base Instalada já filtrada (a tela lê ?status= e ?situacao=). */
const baseInstaladaFiltrada = (filtros: { status?: string; situacao?: string }) => {
  const qs = new URLSearchParams(Object.entries(filtros).filter(([, v]) => !!v) as [string, string][]).toString();
  return qs ? `${HOME_ROUTES.baseInstaladaGeral}?${qs}` : HOME_ROUTES.baseInstaladaGeral;
};

// ─── Quick actions catalog ────────────────────────────────────────────────────
// D-20 / UX-042: só ações de tarefa, com destino direto. Atalhos de navegação
// (Dashboard, Ativos, Clientes…) ficam no menu e não se repetem aqui.
// "?action=new" abre o formulário de criação nas telas que leem o parâmetro
// (Base Instalada geral, Ativos, Contratos, Projetos, Clientes).

export type QuickActionDefinition = QuickAction & { requiredAction: 'create' | 'read' };

export const QUICK_ACTIONS_CATALOG: ReadonlyArray<QuickActionDefinition> = [
  { key: 'novo_ciclo',       label: 'Novo ciclo',       description: 'Registrar a instalação de um equipamento', route: `${HOME_ROUTES.baseInstaladaGeral}?action=new`, moduleName: 'base_instalada', icon: 'plus-circle', requiredAction: 'create' },
  { key: 'novo_ativo',       label: 'Novo ativo',       description: 'Cadastrar um equipamento',                 route: '/ativos?action=new',           moduleName: 'ativos',             icon: 'hard-drive',  requiredAction: 'create' },
  { key: 'novo_contrato',    label: 'Novo contrato',    description: 'Cadastrar um contrato ou aditivo',         route: '/contratos?action=new',        moduleName: 'contratos',          icon: 'file-plus',   requiredAction: 'create' },
  { key: 'novo_projeto',     label: 'Novo projeto',     description: 'Abrir um projeto de implantação',          route: '/projetos?action=new',         moduleName: 'projetos',           icon: 'folder-plus', requiredAction: 'create' },
  { key: 'novo_cliente',     label: 'Novo cliente',     description: 'Cadastrar um cliente',                     route: '/clientes?action=new',         moduleName: 'clientes',           icon: 'user-plus',   requiredAction: 'create' },
  { key: 'aprovar_usuarios', label: 'Aprovar usuários', description: 'Analisar solicitações de acesso',          route: HOME_ROUTES.aprovacaoUsuarios,  moduleName: 'aprovacao_usuarios', icon: 'user-check',  requiredAction: 'read' },
];

// ─── HomeService ──────────────────────────────────────────────────────────────

export class HomeService {

  private static can(perms: EffectivePermission[], mod: string, action: 'create' | 'read' | 'update' | 'delete'): boolean {
    const p = perms.find(p => p.module_name === mod);
    if (!p) return false;
    if (action === 'create') return p.can_create;
    if (action === 'read')   return p.can_read;
    if (action === 'update') return p.can_update;
    if (action === 'delete') return p.can_delete;
    return false;
  }

  /** Ações rápidas permitidas ao perfil (mesma regra de permissão de antes). */
  public static buildQuickActions(perms: EffectivePermission[]): QuickAction[] {
    return QUICK_ACTIONS_CATALOG
      .filter(a => HomeService.can(perms, a.moduleName, a.requiredAction))
      .map(({ key, label, description, route, moduleName, icon }) => ({ key, label, description, route, moduleName, icon }));
  }

  // Apply PROJECT_RESTRICTED filter to a query.
  // Ciclo sem projeto entra, como na listagem da Base Instalada e no dashboard
  // (antes a Início escondia essas pendências de quem tem acesso restrito).
  private static applyProjectScope<T extends object>(
    q: any,
    scope: OperationalScope,
    projectIdColumn = 'projeto_id'
  ) {
    if (!scope.isGlobalBuAccess && scope.allowedProjectIds.length > 0) {
      q = q.where(function (this: any) {
        this.whereIn(projectIdColumn, scope.allowedProjectIds).orWhereNull(projectIdColumn);
      });
    } else if (!scope.isGlobalBuAccess && scope.allowedProjectIds.length === 0) {
      // No access at all
      q = q.whereRaw('1 = 0');
    }
    return q;
  }

  public static async getHomeData(
    userId: number,
    buId: number,
    scope: OperationalScope,
    user: { name: string; auth_type: string },
  ) {
    const perms = scope.permissions;

    // Parallel: welcome + quickActions + pending + projects + favorites
    const [
      buAssignments,
      pendingData,
      authorizedProjectsData,
      favoritesData,
    ] = await Promise.all([
      // Count all active BUs for this user
      db('user_business_units').where({ user_id: userId }).whereNull('deleted_at').count('id as cnt').first(),

      // Pending items (filtered by permission)
      HomeService.calculatePending(buId, scope, perms),

      // Authorized projects
      HomeService.calculateAuthorizedProjects(buId, scope, perms),

      // Favorites
      FavoritesService.list(userId, perms),
    ]);

    const buCount = Number((buAssignments as any)?.cnt ?? 1);

    // Welcome
    const buRecord = await db('business_units').where({ id: buId }).whereNull('deleted_at').first();
    const roleRecord = await db('roles').where({ id: scope.roleId }).whereNull('deleted_at').first();

    const welcome: WelcomeData = {
      userName: user.name,
      activeBusinessUnit: { id: buId, name: buRecord?.name ?? '' },
      roleName: roleRecord?.name ?? '',
      authType: user.auth_type === 'ad' ? 'AD / LDAP' : 'Senha Local',
      businessUnitsCount: buCount,
      accessMode: scope.accessMode,
      authorizedProjectsCount: scope.accessMode === 'PROJECT_RESTRICTED' ? scope.allowedProjectIds.length : null,
    };

    const quickActions = HomeService.buildQuickActions(perms);

    return { welcome, quickActions, pending: pendingData, authorizedProjects: authorizedProjectsData, favorites: favoritesData };
  }

  // ── Pending items ──────────────────────────────────────────────────────────

  private static async calculatePending(
    buId: number,
    scope: OperationalScope,
    perms: EffectivePermission[]
  ): Promise<PendingItem[]> {
    const items: PendingItem[] = [];

    const canBaseInst = HomeService.can(perms, 'base_instalada', 'read');
    const canAtivos    = HomeService.can(perms, 'ativos', 'read');
    const canContratos = HomeService.can(perms, 'contratos', 'read');
    const canAprovacao = HomeService.can(perms, 'aprovacao_usuarios', 'read');

    // Run all queries in parallel for performance
    const [
      pendingUsers,
      devolucaoCnt,
      pendenteCnt,
      implantacaoCnt,
      semMonitoramento,
      ativosSemelCiclo,
      contratosVencendo,
    ] = await Promise.all([
      // Users pending approval
      canAprovacao
        ? db('users').where({ status: 'PENDENTE' }).whereNull('deleted_at').count('id as cnt').first()
        : Promise.resolve(null),

      // Cycles in devolution
      canBaseInst ? (async () => {
        let q = db('base_instalada_ciclos').where({ business_unit_id: buId, status: 'EM_PROCESSO_DEVOLUCAO', situacao: 'ATIVO' }).whereNull('deleted_at');
        q = HomeService.applyProjectScope(q, scope);
        return q.count('id as cnt').first();
      })() : Promise.resolve(null),

      // Cycles pending
      canBaseInst ? (async () => {
        let q = db('base_instalada_ciclos').where({ business_unit_id: buId, status: 'PENDENTE', situacao: 'ATIVO' }).whereNull('deleted_at');
        q = HomeService.applyProjectScope(q, scope);
        return q.count('id as cnt').first();
      })() : Promise.resolve(null),

      // Cycles in implantation
      canBaseInst ? (async () => {
        let q = db('base_instalada_ciclos').where({ business_unit_id: buId, status: 'EM_IMPLANTACAO', situacao: 'ATIVO' }).whereNull('deleted_at');
        q = HomeService.applyProjectScope(q, scope);
        return q.count('id as cnt').first();
      })() : Promise.resolve(null),

      // Cycles without monitoring (active non-terminal cycles)
      canBaseInst ? (async () => {
        let q = db('base_instalada_ciclos')
          .where({ business_unit_id: buId, situacao: 'ATIVO', monitoramento: false })
          .whereIn('status', ['PENDENTE', 'EM_IMPLANTACAO', 'ATIVO', 'EM_PROCESSO_DEVOLUCAO'])
          .whereNull('deleted_at');
        q = HomeService.applyProjectScope(q, scope);
        return q.count('id as cnt').first();
      })() : Promise.resolve(null),

      // Assets without active cycle
      canAtivos && canBaseInst ? (async () => {
        const q = db('ativos as a')
          .where({ 'a.business_unit_id': buId, 'a.status': 'ATIVO' })
          .whereNull('a.deleted_at')
          .whereNotExists(
            db('base_instalada_ciclos as c')
              .whereRaw('c.ativo_id = a.id')
              .where({ 'c.situacao': 'ATIVO' })
              .whereNull('c.deleted_at')
              .select(db.raw('1'))
          )
          .count('a.id as cnt').first();
        return q;
      })() : Promise.resolve(null),

      // Contracts expiring within 60 days
      canContratos ? db('contratos')
        .where({ business_unit_id: buId, status: 'ATIVO' })
        .whereNotNull('data_fim')
        .where('data_fim', '>', db.raw('CURDATE()'))
        .where('data_fim', '<=', db.raw("DATE_ADD(CURDATE(), INTERVAL 60 DAY)"))
        .whereNull('deleted_at')
        .count('id as cnt').first()
        : Promise.resolve(null),
    ]);

    const n = (r: any) => Number(r?.cnt ?? 0);

    if (canAprovacao && n(pendingUsers) > 0) {
      items.push({
        key: 'usuarios_pendentes',
        label: `${n(pendingUsers)} usuário${n(pendingUsers) > 1 ? 's' : ''} aguardando aprovação`,
        count: n(pendingUsers),
        description: 'Solicitações aguardando análise administrativa',
        route: HOME_ROUTES.aprovacaoUsuarios,
        severity: 'warning',
      });
    }

    if (canBaseInst && n(devolucaoCnt) > 0) {
      items.push({
        key: 'ciclos_devolucao',
        label: `${n(devolucaoCnt)} ciclo${n(devolucaoCnt) > 1 ? 's' : ''} em processo de devolução`,
        count: n(devolucaoCnt),
        description: 'Equipamentos aguardando conclusão da devolução',
        route: baseInstaladaFiltrada({ status: 'EM_PROCESSO_DEVOLUCAO', situacao: 'ATIVO' }),
        severity: 'danger',
      });
    }

    if (canBaseInst && n(pendenteCnt) > 0) {
      items.push({
        key: 'ciclos_pendentes',
        label: `${n(pendenteCnt)} ciclo${n(pendenteCnt) > 1 ? 's' : ''} pendente${n(pendenteCnt) > 1 ? 's' : ''}`,
        count: n(pendenteCnt),
        description: 'Ciclos criados mas ainda não em implantação',
        route: baseInstaladaFiltrada({ status: 'PENDENTE', situacao: 'ATIVO' }),
        severity: 'info',
      });
    }

    if (canBaseInst && n(implantacaoCnt) > 0) {
      items.push({
        key: 'ciclos_implantacao',
        label: `${n(implantacaoCnt)} ciclo${n(implantacaoCnt) > 1 ? 's' : ''} em implantação`,
        count: n(implantacaoCnt),
        description: 'Equipamentos em processo de implantação',
        route: baseInstaladaFiltrada({ status: 'EM_IMPLANTACAO', situacao: 'ATIVO' }),
        severity: 'info',
      });
    }

    if (canBaseInst && n(semMonitoramento) > 0) {
      items.push({
        key: 'ciclos_sem_monitoramento',
        label: `${n(semMonitoramento)} ciclo${n(semMonitoramento) > 1 ? 's' : ''} sem monitoramento`,
        count: n(semMonitoramento),
        description: 'Equipamentos ativos sem monitoramento ativado',
        // Não há filtro de monitoramento na lista: abre os ciclos em aberto.
        route: baseInstaladaFiltrada({ situacao: 'ATIVO' }),
        severity: 'warning',
      });
    }

    if (canAtivos && canBaseInst && n(ativosSemelCiclo) > 0) {
      items.push({
        key: 'ativos_sem_ciclo',
        label: `${n(ativosSemelCiclo)} ativo${n(ativosSemelCiclo) > 1 ? 's' : ''} sem ciclo ativo`,
        count: n(ativosSemelCiclo),
        description: 'Equipamentos cadastrados sem ciclo de base instalada ativo',
        route: HOME_ROUTES.ativos,
        severity: 'info',
      });
    }

    if (canContratos && n(contratosVencendo) > 0) {
      items.push({
        key: 'contratos_vencendo',
        label: `${n(contratosVencendo)} contrato${n(contratosVencendo) > 1 ? 's' : ''} próximo${n(contratosVencendo) > 1 ? 's' : ''} do vencimento`,
        count: n(contratosVencendo),
        description: 'Contratos ativos com vencimento nos próximos 60 dias',
        route: HOME_ROUTES.contratos,
        severity: 'warning',
      });
    }

    return items;
  }

  // ── Authorized projects ───────────────────────────────────────────────────

  private static async calculateAuthorizedProjects(
    buId: number,
    scope: OperationalScope,
    perms: EffectivePermission[]
  ): Promise<AuthorizedProjectsData> {
    const canProjetos = HomeService.can(perms, 'projetos', 'read');

    if (scope.accessMode === 'GLOBAL_BU') {
      let items: any[] = [];
      if (canProjetos) {
        items = await db('projetos')
          .where({ business_unit_id: buId, status: 'ATIVO' })
          .whereNull('deleted_at')
          .orderBy('nome_projeto', 'asc')
          .limit(10)
          .select('id', 'codigo_projeto', 'nome_projeto', 'status');
      }
      return {
        mode: 'GLOBAL_BU',
        message: 'Você possui acesso a todos os projetos da BU ativa.',
        items,
      };
    }

    // PROJECT_RESTRICTED
    if (scope.allowedProjectIds.length === 0) {
      return {
        mode: 'PROJECT_RESTRICTED',
        message: 'Nenhum projeto autorizado configurado para esta BU.',
        items: [],
      };
    }

    const items = await db('projetos')
      .whereIn('id', scope.allowedProjectIds)
      .where({ business_unit_id: buId })
      .whereNull('deleted_at')
      .orderBy('nome_projeto', 'asc')
      .select('id', 'codigo_projeto', 'nome_projeto', 'status');

    return {
      mode: 'PROJECT_RESTRICTED',
      message: `${items.length} projeto${items.length !== 1 ? 's' : ''} autorizado${items.length !== 1 ? 's' : ''} para esta BU.`,
      items,
    };
  }
}
