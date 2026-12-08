import React, { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  LayoutDashboard, Database, HardDrive, UserCheck, UserPlus, FolderKanban, FolderPlus, Link2,
  FileText, FilePlus, ShieldCheck, Globe, Lock, Star, CheckCircle, ChevronRight, Building,
  PlusCircle, RefreshCw, FolderOpen, Activity, Search, KeyRound,
} from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { FAVORITE_ERROR_MESSAGE, useFavorites } from '../hooks/useFavorites';
import { homeService } from '../services/homeService';
import { SolicitacoesOeCard } from '../components/solicitacoesOe/SolicitacoesOeCard';
import { SkeletonList } from '../components/ui/SkeletonList';
import { Skeleton } from '../components/ui/Skeleton';
import {
  Badge, Button, EmptyState, ErrorState, Field, IconButton, Input, PageHeader, StatusBadge, notify,
} from '../components/ui';
import type { StatusTone } from '../utils/statusRegistry';
import { authTypeLabel } from '../utils/enumLabels';
import { pluralize } from '../utils/format';
import { matchesSearch } from '../utils/search';
import { cn } from '../lib/utils';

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
  key: string; label: string; route: string; moduleName: string; icon: string;
  /** Intenção da ação (catálogo novo do backend; opcional para compatibilidade). */
  description?: string;
}

interface PendingItem {
  key: string; label: string; count: number; description: string;
  route: string; severity: 'danger' | 'warning' | 'info';
}

interface AuthorizedProject {
  id: number; codigo_projeto: string; nome_projeto: string; status: string;
}

interface AuthorizedProjectsData {
  mode: 'GLOBAL_BU' | 'PROJECT_RESTRICTED';
  message: string;
  items: AuthorizedProject[];
}

interface FavoriteItem {
  id: number; type: string; key: string; label: string;
  route: string; icon: string | null; module_name: string | null;
}

interface HomeData {
  welcome: WelcomeData;
  quickActions: QuickAction[];
  pending: PendingItem[];
  authorizedProjects: AuthorizedProjectsData;
  favorites: FavoriteItem[];
}

// ─── Icon registry ────────────────────────────────────────────────────────────

const ICON_MAP: Record<string, React.ReactElement> = {
  'layout-dashboard': <LayoutDashboard className="h-4 w-4" aria-hidden="true" />,
  'database':         <Database className="h-4 w-4" aria-hidden="true" />,
  'plus-circle':      <PlusCircle className="h-4 w-4" aria-hidden="true" />,
  'hard-drive':       <HardDrive className="h-4 w-4" aria-hidden="true" />,
  'user-check':       <UserCheck className="h-4 w-4" aria-hidden="true" />,
  'user-plus':        <UserPlus className="h-4 w-4" aria-hidden="true" />,
  'link':             <Link2 className="h-4 w-4" aria-hidden="true" />, // Vínculos de Clientes (bloco B07)
  'folder-kanban':    <FolderKanban className="h-4 w-4" aria-hidden="true" />,
  'folder-plus':      <FolderPlus className="h-4 w-4" aria-hidden="true" />,
  'file-text':        <FileText className="h-4 w-4" aria-hidden="true" />,
  'file-plus':        <FilePlus className="h-4 w-4" aria-hidden="true" />,
  'star':             <Star className="h-4 w-4" aria-hidden="true" />,
};

const getIcon = (key: string | null | undefined): React.ReactElement =>
  ICON_MAP[key ?? ''] ?? <Activity className="h-4 w-4" aria-hidden="true" />;

// Pendência pede ação: o tom vem da gravidade informada pelo backend (D-08).
const SEVERITY_TONE: Record<PendingItem['severity'], StatusTone> = {
  danger: 'danger',
  warning: 'warning',
  info: 'info',
};

// Glossário (D-16): tipo de login "Local" e "Rede (AD)". O backend ainda envia
// os textos antigos; a tela converte para o termo aprovado.
const LEGACY_AUTH_LABELS: Record<string, string> = {
  'Senha Local': 'Local',
  'AD / LDAP': 'Rede (AD)',
};
const authTypeDisplay = (value: string) => LEGACY_AUTH_LABELS[value] ?? authTypeLabel(value);

const cardClass = 'rounded-xl border border-slate-200 bg-white shadow-sm';
const sectionTitleClass = 'flex items-center gap-2 text-base font-semibold text-slate-900';
const rowLinkClass =
  'flex w-full items-center gap-3 rounded-lg border border-transparent p-2.5 text-left transition-colors hover:border-slate-200 hover:bg-slate-50';

// ─── Loading skeleton ─────────────────────────────────────────────────────────

const HomeSkeleton: React.FC = () => (
  <div className="space-y-5">
    <p role="status" className="sr-only">Carregando a tela Início...</p>
    <div className="space-y-5" aria-hidden="true">
      <div className={`${cardClass} space-y-4 p-6`}>
        <div className="flex items-center gap-3">
          <Skeleton variant="circular" width={40} height={40} />
          <div className="flex-1 space-y-2">
            <Skeleton variant="text" width="35%" height="20px" />
            <Skeleton variant="text" width="55%" height="12px" />
          </div>
        </div>
        <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
          {[1, 2, 3, 4].map(i => <Skeleton key={i} variant="rounded" height={60} />)}
        </div>
      </div>
      <div className={`${cardClass} space-y-3 p-5`}>
        <Skeleton variant="text" width="20%" height="14px" />
        <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-2 lg:grid-cols-3">
          {[1, 2, 3, 4, 5, 6].map(i => <Skeleton key={i} variant="rounded" height={60} />)}
        </div>
      </div>
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-3">
        <SkeletonList items={3} />
        <SkeletonList items={3} />
        <SkeletonList items={3} />
      </div>
    </div>
  </div>
);

// ─── Main component ───────────────────────────────────────────────────────────

export const Home: React.FC = () => {
  const { activeBU } = useAuth();
  const { favorites, toggle: toggleFav, toggling } = useFavorites();

  const [data, setData]       = useState<HomeData | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError]     = useState<string | null>(null);
  const [projectSearch, setProjectSearch] = useState('');
  // Favoritos removidos nesta tela (evita voltar a exibir a lista inicial da Home).
  const [removedFavKeys, setRemovedFavKeys] = useState<Set<string>>(() => new Set());

  const load = useCallback(async () => {
    if (!activeBU) return;
    setLoading(true);
    setError(null);
    try {
      const res = await homeService.get();
      setData(res.data?.data ?? null);
    } catch (err: any) {
      setError(err.response?.data?.error || 'Erro ao carregar dados da tela Início.');
    } finally {
      setLoading(false);
    }
  }, [activeBU]);

  useEffect(() => { load(); }, [load]);

  const removeFavorite = async (fav: FavoriteItem) => {
    const result = await toggleFav({
      type: 'MENU', key: fav.key, label: fav.label, route: fav.route, moduleName: fav.module_name, icon: fav.icon,
    });
    // UX-026: falha na gravação → erro e o favorito continua na lista.
    if (result === null || result === undefined) {
      notify.error(FAVORITE_ERROR_MESSAGE);
      return;
    }
    if (result === false) {
      setRemovedFavKeys(prev => new Set(prev).add(fav.key));
      notify.success('Removido dos favoritos.');
    }
  };

  // No active BU
  if (!activeBU) {
    return (
      <div className="space-y-5">
        <PageHeader title="Início" />
        <div className={cardClass}>
          <EmptyState
            icon={<Building className="h-6 w-6" />}
            title="Nenhuma unidade de negócio (BU) ativa"
            description="Selecione uma BU no seletor do cabeçalho para ver sua central operacional."
          />
        </div>
      </div>
    );
  }

  if (loading) return <HomeSkeleton />;

  if (error) {
    return (
      <div className="space-y-5">
        <PageHeader title="Início" />
        <div className={cardClass}>
          <ErrorState title="Não foi possível carregar a tela Início." description={error} onRetry={load} />
        </div>
      </div>
    );
  }

  if (!data) return null;

  const { welcome, quickActions, pending, authorizedProjects } = data;
  const h = new Date().getHours();
  const greeting = h < 12 ? 'Bom dia' : h < 18 ? 'Boa tarde' : 'Boa noite';
  const firstName = welcome.userName.split(' ')[0];

  // A lista do hook é a mais atual depois de favoritar/desfavoritar.
  const liveFavs: FavoriteItem[] = (favorites.length > 0 ? favorites : data.favorites)
    .filter(f => !removedFavKeys.has(f.key));

  const projectsCount = welcome.authorizedProjectsCount ?? 0;
  const filteredProjects = projectSearch.trim()
    ? authorizedProjects.items.filter(p => matchesSearch(`${p.codigo_projeto} ${p.nome_projeto}`, projectSearch))
    : authorizedProjects.items;

  const summary = [
    { label: 'Perfil ativo', value: welcome.roleName, icon: <ShieldCheck className="h-4 w-4" aria-hidden="true" /> },
    { label: 'BUs autorizadas', value: `${welcome.businessUnitsCount}`, icon: <Building className="h-4 w-4" aria-hidden="true" /> },
    { label: 'Projetos', value: welcome.accessMode === 'GLOBAL_BU' ? 'Todos' : `${projectsCount}`, icon: <FolderKanban className="h-4 w-4" aria-hidden="true" /> },
    { label: 'Tipo de login', value: authTypeDisplay(welcome.authType), icon: <KeyRound className="h-4 w-4" aria-hidden="true" /> },
  ];

  return (
    <div className="space-y-5">
      <PageHeader
        title={`${greeting}, ${firstName}!`}
        documentTitle="Início"
        description={`${welcome.activeBusinessUnit.name} · ${welcome.roleName}`}
        actions={
          <Button variant="secondary" leftIcon={<RefreshCw className="h-4 w-4" aria-hidden="true" />} onClick={load}>
            Atualizar
          </Button>
        }
      />

      {/* ── Resumo do acesso ──────────────────────────────────────────────── */}
      <section aria-label="Resumo do acesso" className={cardClass}>
        <dl className="grid grid-cols-2 divide-slate-200 sm:grid-cols-4 sm:divide-x">
          {summary.map(({ label, value, icon }) => (
            <div key={label} className="min-w-0 px-4 py-3">
              <dt className="flex items-center gap-1.5 text-xs font-medium text-slate-600">
                <span className="flex-shrink-0 text-slate-500">{icon}</span>
                {label}
              </dt>
              <dd className="truncate pl-[1.375rem] text-sm font-semibold text-slate-900" title={value}>{value}</dd>
            </div>
          ))}
        </dl>
        <p className="flex items-center gap-1.5 border-t border-slate-200 px-4 py-2.5 text-xs text-slate-600">
          {welcome.accessMode === 'GLOBAL_BU' ? (
            <><Globe className="h-3.5 w-3.5 text-slate-500" aria-hidden="true" /> Acesso a todos os projetos da BU</>
          ) : (
            <><Lock className="h-3.5 w-3.5 text-slate-500" aria-hidden="true" /> {pluralize(projectsCount, 'projeto autorizado', 'projetos autorizados')}</>
          )}
        </p>
      </section>

      {/* ── Ações rápidas (D-20: só tarefas, com destino direto) ──────────── */}
      {quickActions.length > 0 && (
        <section aria-labelledby="home-acoes" className={`${cardClass} space-y-3 p-5`}>
          <h2 id="home-acoes" className={sectionTitleClass}>Ações rápidas</h2>
          <ul className="grid grid-cols-1 gap-2.5 sm:grid-cols-2 lg:grid-cols-3">
            {quickActions.map(action => (
              <li key={action.key}>
                <Link
                  to={action.route}
                  className="group flex h-full items-center gap-3 rounded-lg border border-slate-200 bg-white px-3 py-3 transition-colors hover:border-slate-400 hover:bg-slate-50"
                >
                  <span className="flex h-9 w-9 flex-shrink-0 items-center justify-center rounded-lg bg-slate-100 text-slate-700">
                    {getIcon(action.icon)}
                  </span>
                  <span className="min-w-0 flex-1">
                    <span className="block text-sm font-semibold text-slate-900">{action.label}</span>
                    {action.description && (
                      <span className="block text-xs text-slate-600">{action.description}</span>
                    )}
                  </span>
                  <ChevronRight className="h-4 w-4 flex-shrink-0 text-slate-400 group-hover:text-slate-600" aria-hidden="true" />
                </Link>
              </li>
            ))}
          </ul>
        </section>
      )}

      {/* ── Solicitações do OE (bloco B13, ABI-02): só com solicitacoes_oe consultar ── */}
      <SolicitacoesOeCard />

      {/* ── Pendências | Projetos | Favoritos ─────────────────────────────── */}
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-3">

        {/* Pendências */}
        <section aria-labelledby="home-pendencias" className={`${cardClass} space-y-3 p-4`}>
          <h2 id="home-pendencias" className={sectionTitleClass}>Pendências</h2>
          {pending.length === 0 ? (
            <div className="flex flex-col items-center space-y-1.5 py-6 text-center">
              <CheckCircle className="h-8 w-8 text-success" aria-hidden="true" />
              <p className="text-sm font-semibold text-slate-900">Tudo em dia!</p>
              <p className="text-xs text-slate-600">Nenhuma pendência identificada.</p>
            </div>
          ) : (
            <ul className="space-y-1.5">
              {pending.map(item => (
                <li key={item.key}>
                  <Link to={item.route} className={cn(rowLinkClass, 'items-start border-slate-200')}>
                    <Badge tone={SEVERITY_TONE[item.severity] ?? 'neutral'} className="mt-0.5 tabular-nums">{item.count}</Badge>
                    <span className="min-w-0 flex-1">
                      <span className="block text-sm font-semibold leading-snug text-slate-900">{item.label}</span>
                      <span className="mt-0.5 block text-xs text-slate-600">{item.description}</span>
                    </span>
                    <ChevronRight className="mt-0.5 h-4 w-4 flex-shrink-0 text-slate-400" aria-hidden="true" />
                  </Link>
                </li>
              ))}
            </ul>
          )}
        </section>

        {/* Projetos autorizados */}
        <section aria-labelledby="home-projetos" className={`${cardClass} space-y-3 p-4`}>
          <h2 id="home-projetos" className={sectionTitleClass}>Projetos autorizados</h2>
          {authorizedProjects.mode === 'GLOBAL_BU' && (
            <p className="flex items-start gap-2 rounded-lg border border-slate-200 bg-slate-50 p-2.5 text-xs text-slate-700">
              <Globe className="mt-0.5 h-3.5 w-3.5 flex-shrink-0 text-slate-500" aria-hidden="true" />
              Acesso a todos os projetos da BU ativa.
            </p>
          )}
          {authorizedProjects.items.length > 0 && (
            <Field label="Pesquisar projeto" hideLabel>
              {p => (
                <div className="relative">
                  <Search className="pointer-events-none absolute left-2.5 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-500" aria-hidden="true" />
                  <Input
                    {...p}
                    type="search"
                    size="sm"
                    value={projectSearch}
                    onChange={e => setProjectSearch(e.target.value)}
                    placeholder="Pesquisar projeto..."
                    className="pl-8"
                  />
                </div>
              )}
            </Field>
          )}
          {authorizedProjects.items.length === 0 && authorizedProjects.mode === 'PROJECT_RESTRICTED' ? (
            <EmptyState
              compact
              icon={<FolderOpen className="h-6 w-6" />}
              title="Nenhum projeto autorizado"
              description="Contate o administrador."
            />
          ) : filteredProjects.length === 0 && projectSearch.trim() ? (
            <EmptyState
              compact
              icon={<FolderOpen className="h-6 w-6" />}
              title="Nenhum projeto encontrado para a pesquisa informada."
              action={<Button variant="secondary" size="sm" onClick={() => setProjectSearch('')}>Limpar pesquisa</Button>}
            />
          ) : (
            <ul className="max-h-52 space-y-1 overflow-y-auto">
              {filteredProjects.map(p => (
                <li key={p.id}>
                  <Link to={`/base-instalada/projeto/${p.id}`} className={rowLinkClass}>
                    <FolderOpen className="h-4 w-4 flex-shrink-0 text-slate-500" aria-hidden="true" />
                    <span className="min-w-0 flex-1">
                      <span className="block text-xs text-slate-600" title={p.codigo_projeto}>{p.codigo_projeto}</span>
                      <span className="block truncate text-sm font-medium text-slate-900" title={p.nome_projeto}>{p.nome_projeto}</span>
                    </span>
                    <StatusBadge domain="projeto" status={p.status} className="flex-shrink-0" />
                  </Link>
                </li>
              ))}
            </ul>
          )}
        </section>

        {/* Favoritos */}
        <section aria-labelledby="home-favoritos" className={`${cardClass} space-y-3 p-4`}>
          <h2 id="home-favoritos" className={sectionTitleClass}>Meus favoritos</h2>
          {liveFavs.length === 0 ? (
            <EmptyState
              compact
              icon={<Star className="h-6 w-6" />}
              title="Nenhum favorito ainda"
              description="Use a estrela ★ no topo das páginas para fixar seus acessos mais usados."
            />
          ) : (
            <ul className="max-h-52 space-y-1 overflow-y-auto">
              {liveFavs.map(fav => (
                <li key={fav.id} className="flex items-center gap-1">
                  <Link to={fav.route} className={cn(rowLinkClass, 'min-w-0 flex-1')}>
                    <span className="flex-shrink-0 text-slate-500">{getIcon(fav.icon)}</span>
                    <span className="truncate text-sm font-medium text-slate-900">{fav.label}</span>
                  </Link>
                  <IconButton
                    label={`Remover ${fav.label} dos favoritos`}
                    icon={<Star fill="currentColor" />}
                    size="md"
                    className="text-warning hover:text-slate-700"
                    disabled={toggling === fav.key}
                    onClick={() => removeFavorite(fav)}
                  />
                </li>
              ))}
            </ul>
          )}
        </section>

      </div>
    </div>
  );
};
