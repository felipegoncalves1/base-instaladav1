import React, { useCallback, useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import {
  LayoutDashboard, Database, HardDrive, UserCheck, FolderKanban,
  FileText, Users, ShieldCheck, Globe, Lock, Star, AlertTriangle,
  CheckCircle, ChevronRight, Building, PlusCircle, RefreshCw, AlertCircle,
  FolderOpen, Activity, Search
} from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { useFavorites } from '../hooks/useFavorites';
import api from '../services/api';
import { SkeletonList } from '../components/ui/SkeletonList';
import { Skeleton } from '../components/ui/Skeleton';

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
  'layout-dashboard': <LayoutDashboard className="w-4 h-4" />,
  'database':         <Database className="w-4 h-4" />,
  'plus-circle':      <PlusCircle className="w-4 h-4" />,
  'hard-drive':       <HardDrive className="w-4 h-4" />,
  'user-check':       <UserCheck className="w-4 h-4" />,
  'user-plus':        <Users className="w-4 h-4" />,
  'folder-kanban':    <FolderKanban className="w-4 h-4" />,
  'folder-plus':      <FolderOpen className="w-4 h-4" />,
  'file-text':        <FileText className="w-4 h-4" />,
  'file-plus':        <FileText className="w-4 h-4" />,
  'star':             <Star className="w-4 h-4" />,
};

const getIcon = (key: string | null | undefined): React.ReactElement =>
  ICON_MAP[key ?? ''] ?? <Activity className="w-4 h-4" />;

// ─── Severity helpers ─────────────────────────────────────────────────────────

const SEV_BORDER: Record<string, string> = {
  danger: 'border-red-200 bg-red-50',
  warning: 'border-amber-200 bg-amber-50',
  info: 'border-blue-200 bg-blue-50',
};
const SEV_TEXT: Record<string, string> = {
  danger: 'text-red-700', warning: 'text-amber-700', info: 'text-blue-700',
};
const SEV_BADGE: Record<string, string> = {
  danger: 'bg-red-100 text-red-700', warning: 'bg-amber-100 text-amber-700', info: 'bg-blue-100 text-blue-700',
};

// ─── Loading skeleton ─────────────────────────────────────────────────────────

const HomeSkeleton: React.FC = () => (
  <div className="space-y-5" aria-hidden="true">
    <div className="bg-white rounded-xl border border-border p-6 space-y-4">
      <div className="flex items-center gap-3">
        <Skeleton variant="circular" width={40} height={40} />
        <div className="space-y-2 flex-1">
          <Skeleton variant="text" width="35%" height="20px" />
          <Skeleton variant="text" width="55%" height="12px" />
        </div>
      </div>
      <div className="grid grid-cols-2 sm:grid-cols-4 gap-3">
        {[1,2,3,4].map(i => <Skeleton key={i} variant="rounded" height={60} />)}
      </div>
    </div>
    <div className="bg-white rounded-xl border border-border p-5 space-y-3">
      <Skeleton variant="text" width="20%" height="14px" />
      <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-4 gap-2.5">
        {[1,2,3,4,5,6].map(i => <Skeleton key={i} variant="rounded" height={52} />)}
      </div>
    </div>
    <div className="grid grid-cols-1 lg:grid-cols-3 gap-4">
      <SkeletonList items={3} />
      <SkeletonList items={3} />
      <SkeletonList items={3} />
    </div>
  </div>
);

// ─── Main component ───────────────────────────────────────────────────────────

export const Home: React.FC = () => {
  const { activeBU } = useAuth();
  const navigate = useNavigate();
  const { favorites, toggle: toggleFav } = useFavorites();

  const [data, setData]       = useState<HomeData | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError]     = useState<string | null>(null);
  const [projectSearch, setProjectSearch] = useState('');

  const load = useCallback(async () => {
    if (!activeBU) return;
    setLoading(true);
    setError(null);
    try {
      const res = await api.get('/v1/home');
      setData(res.data?.data ?? null);
    } catch (err: any) {
      setError(err.response?.data?.error || 'Erro ao carregar dados da tela Início.');
    } finally {
      setLoading(false);
    }
  }, [activeBU]);

  useEffect(() => { load(); }, [load]);

  // No active BU
  if (!activeBU) {
    return (
      <div className="flex flex-col items-center justify-center py-20 space-y-4 bg-white rounded-xl border border-border">
        <Building className="w-12 h-12 text-muted-foreground/40" />
        <p className="text-base font-semibold text-foreground">Nenhuma Business Unit ativa</p>
        <p className="text-sm text-muted-foreground text-center max-w-sm">
          Selecione uma BU no seletor do cabeçalho para visualizar sua central operacional.
        </p>
      </div>
    );
  }

  if (loading) return <HomeSkeleton />;

  if (error) {
    return (
      <div className="flex flex-col items-center justify-center py-20 space-y-3 bg-white rounded-xl border border-border">
        <AlertCircle className="w-10 h-10 text-danger" />
        <p className="text-sm font-semibold text-foreground">{error}</p>
        <button onClick={load} className="text-xs font-bold text-primary hover:underline flex items-center gap-1">
          <RefreshCw className="w-3.5 h-3.5" /> Tentar novamente
        </button>
      </div>
    );
  }

  if (!data) return null;

  const { welcome, quickActions, pending, authorizedProjects } = data;
  const h = new Date().getHours();
  const greeting = h < 12 ? 'Bom dia' : h < 18 ? 'Boa tarde' : 'Boa noite';

  // Merge favorites from live hook (more up-to-date after toggles) with initial home data
  const liveFavs: FavoriteItem[] = favorites.length > 0 ? favorites : data.favorites;

  return (
    <div className="space-y-5">

      {/* ── Welcome card ────────────────────────────────────────────────── */}
      <div className="bg-white rounded-xl border border-border shadow-sm overflow-hidden">
        <div className="bg-gradient-to-r from-primary/5 to-emerald-50 px-6 py-5 border-b border-border">
          <div className="flex items-start justify-between gap-4">
            <div className="flex items-center gap-3">
              <div className="w-10 h-10 rounded-full bg-primary/15 flex items-center justify-center text-primary font-bold flex-shrink-0">
                {welcome.userName.charAt(0).toUpperCase()}
              </div>
              <div>
                <h1 className="text-lg font-bold text-foreground leading-tight">
                  {greeting}, {welcome.userName.split(' ')[0]}!
                </h1>
                <p className="text-xs text-muted-foreground">
                  {welcome.activeBusinessUnit.name} · {welcome.roleName}
                </p>
                <p className="text-[11px] text-muted-foreground mt-1 flex items-center gap-1">
                  {welcome.accessMode === 'GLOBAL_BU' ? (
                    <><Globe className="w-3 h-3 text-green-600" /> Acesso a todos os projetos da BU</>
                  ) : (
                    <><Lock className="w-3 h-3 text-blue-600" /> {welcome.authorizedProjectsCount ?? 0} projeto{welcome.authorizedProjectsCount !== 1 ? 's' : ''} autorizado{welcome.authorizedProjectsCount !== 1 ? 's' : ''}</>
                  )}
                </p>
              </div>
            </div>
            <button onClick={load} title="Atualizar" className="p-1.5 rounded-md text-muted-foreground hover:text-foreground hover:bg-white/60 transition-colors flex-shrink-0 mt-1">
              <RefreshCw className="w-4 h-4" />
            </button>
          </div>
        </div>

        {/* Info chips row */}
        <div className="grid grid-cols-2 sm:grid-cols-4 divide-x divide-border">
          {[
            { label: 'Perfil ativo',        value: welcome.roleName,  icon: <ShieldCheck className="w-4 h-4 text-primary" /> },
            { label: 'BUs autorizadas',     value: `${welcome.businessUnitsCount}`, icon: <Building className="w-4 h-4 text-blue-600" /> },
            { label: 'Projetos',            value: welcome.accessMode === 'GLOBAL_BU' ? 'Todos' : `${welcome.authorizedProjectsCount ?? 0}`, icon: <FolderKanban className="w-4 h-4 text-amber-600" /> },
            { label: 'Autenticação',        value: welcome.authType,  icon: <ShieldCheck className="w-4 h-4 text-slate-400" /> },
          ].map(({ label, value, icon }) => (
            <div key={label} className="px-4 py-3 flex items-center gap-2.5">
              <div className="flex-shrink-0">{icon}</div>
              <div className="min-w-0">
                <p className="text-[10px] font-semibold text-muted-foreground uppercase tracking-wide">{label}</p>
                <p className="text-sm font-bold text-foreground truncate">{value}</p>
              </div>
            </div>
          ))}
        </div>
      </div>

      {/* ── Quick actions ──────────────────────────────────────────────── */}
      {quickActions.length > 0 && (
        <div className="bg-white rounded-xl border border-border shadow-sm p-5 space-y-3">
          <h2 className="text-sm font-bold text-foreground flex items-center gap-2">
            <Activity className="w-4 h-4 text-primary" /> Ações Rápidas
          </h2>
          <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-4 gap-2.5">
            {quickActions.map(action => (
              <button
                key={action.key}
                type="button"
                onClick={() => navigate(action.route)}
                className="flex items-center gap-2.5 px-3 py-2.5 rounded-lg border border-border bg-[#f8fafc] hover:bg-primary/5 hover:border-primary/30 transition-all duration-150 text-left group"
              >
                <span className="text-primary group-hover:scale-110 transition-transform flex-shrink-0">
                  {getIcon(action.icon)}
                </span>
                <span className="text-xs font-semibold text-foreground truncate">{action.label}</span>
              </button>
            ))}
          </div>
        </div>
      )}

      {/* ── Bottom grid: pending | projects | favorites ─────────────────── */}
      <div className="grid grid-cols-1 lg:grid-cols-3 gap-4">

        {/* Pendências */}
        <div className="bg-white rounded-xl border border-border shadow-sm p-4 space-y-3">
          <h2 className="text-sm font-bold text-foreground flex items-center gap-2">
            <AlertTriangle className="w-4 h-4 text-amber-500" /> Pendências
          </h2>
          {pending.length === 0 ? (
            <div className="flex flex-col items-center py-6 space-y-2 text-center">
              <CheckCircle className="w-8 h-8 text-green-500" />
              <p className="text-xs font-semibold text-foreground">Tudo em dia!</p>
              <p className="text-[10px] text-muted-foreground">Nenhuma pendência identificada.</p>
            </div>
          ) : (
            <div className="space-y-2">
              {pending.map(item => (
                <button
                  key={item.key}
                  type="button"
                  onClick={() => navigate(item.route)}
                  className={`w-full text-left flex items-start gap-2.5 p-3 rounded-lg border transition-all hover:opacity-80 ${SEV_BORDER[item.severity]}`}
                >
                  <span className={`text-xs font-bold px-1.5 py-0.5 rounded flex-shrink-0 mt-0.5 ${SEV_BADGE[item.severity]}`}>{item.count}</span>
                  <div className={`flex-1 min-w-0 ${SEV_TEXT[item.severity]}`}>
                    <p className="text-xs font-semibold leading-snug">{item.label}</p>
                    <p className="text-[10px] opacity-75 mt-0.5">{item.description}</p>
                  </div>
                  <ChevronRight className={`w-3.5 h-3.5 flex-shrink-0 mt-0.5 ${SEV_TEXT[item.severity]}`} />
                </button>
              ))}
            </div>
          )}
        </div>

        {/* Projetos autorizados */}
        <div className="bg-white rounded-xl border border-border shadow-sm p-4 space-y-3">
          <h2 className="text-sm font-bold text-foreground flex items-center gap-2">
            <FolderKanban className="w-4 h-4 text-blue-600" /> Projetos Autorizados
          </h2>
          {authorizedProjects.mode === 'GLOBAL_BU' && (
            <div className="flex items-start gap-2 p-2.5 bg-green-50 border border-green-200 rounded-lg">
              <Globe className="w-4 h-4 text-green-600 flex-shrink-0 mt-0.5" />
              <p className="text-xs text-green-700 font-medium">Acesso a todos os projetos da BU ativa.</p>
            </div>
          )}
          {authorizedProjects.items.length > 0 && (
            <div className="relative">
              <Search className="w-3.5 h-3.5 text-muted-foreground absolute left-2.5 top-1/2 -translate-y-1/2 pointer-events-none" />
              <input
                type="text"
                value={projectSearch}
                onChange={e => setProjectSearch(e.target.value)}
                placeholder="Pesquisar projeto..."
                className="w-full pl-8 pr-3 py-1.5 text-xs border border-slate-200 rounded-lg bg-white focus:outline-none focus:ring-1 focus:ring-primary/30 placeholder:text-slate-400"
              />
            </div>
          )}
          {(() => {
            const q = projectSearch.toLowerCase().trim();
            const filtered = q
              ? authorizedProjects.items.filter(p =>
                  p.codigo_projeto.toLowerCase().includes(q) ||
                  p.nome_projeto.toLowerCase().includes(q)
                )
              : authorizedProjects.items;
            if (authorizedProjects.items.length === 0 && authorizedProjects.mode === 'PROJECT_RESTRICTED') {
              return (
                <div className="flex flex-col items-center py-6 text-center space-y-1">
                  <FolderOpen className="w-8 h-8 text-muted-foreground/40" />
                  <p className="text-xs font-semibold text-foreground">Nenhum projeto autorizado</p>
                  <p className="text-[10px] text-muted-foreground">Contate o administrador.</p>
                </div>
              );
            }
            if (filtered.length === 0) {
              return (
                <div className="flex flex-col items-center py-4 text-center space-y-1">
                  <FolderOpen className="w-6 h-6 text-muted-foreground/40" />
                  <p className="text-xs text-muted-foreground">Nenhum projeto encontrado para a pesquisa informada.</p>
                  <button type="button" onClick={() => setProjectSearch('')} className="text-[10px] text-primary font-semibold hover:underline">Limpar pesquisa</button>
                </div>
              );
            }
            return (
              <div className="space-y-1 max-h-52 overflow-y-auto">
                {filtered.map(p => (
                  <button
                    key={p.id}
                    type="button"
                    onClick={() => navigate(`/base-instalada/projeto/${p.id}`)}
                    className="w-full text-left flex items-center gap-2 p-2.5 rounded-lg hover:bg-[#f8fafc] border border-transparent hover:border-border transition-all"
                  >
                    <FolderOpen className="w-3.5 h-3.5 text-blue-500 flex-shrink-0" />
                    <div className="flex-1 min-w-0">
                      <p className="text-[10px] text-muted-foreground">{p.codigo_projeto}</p>
                      <p className="text-xs font-medium text-foreground truncate">{p.nome_projeto}</p>
                    </div>
                    <span className={`text-[9px] font-bold px-1.5 py-0.5 rounded-full flex-shrink-0 ${p.status === 'ATIVO' ? 'bg-green-100 text-green-700' : 'bg-slate-100 text-slate-500'}`}>
                      {p.status}
                    </span>
                  </button>
                ))}
              </div>
            );
          })()}
        </div>

        {/* Favoritos */}
        <div className="bg-white rounded-xl border border-border shadow-sm p-4 space-y-3">
          <h2 className="text-sm font-bold text-foreground flex items-center gap-2">
            <Star className="w-4 h-4 text-amber-500" fill="currentColor" /> Meus Favoritos
          </h2>
          {liveFavs.length === 0 ? (
            <div className="flex flex-col items-center py-6 text-center space-y-2">
              <Star className="w-8 h-8 text-slate-200" />
              <p className="text-xs font-semibold text-foreground">Nenhum favorito ainda</p>
              <p className="text-[10px] text-muted-foreground leading-relaxed">
                Use a estrela ★ no topo das páginas para fixar seus acessos mais usados.
              </p>
            </div>
          ) : (
            <div className="space-y-1 max-h-52 overflow-y-auto">
              {liveFavs.map(fav => (
                <div key={fav.id} className="flex items-center gap-1 group">
                  <button
                    type="button"
                    onClick={() => navigate(fav.route)}
                    className="flex-1 flex items-center gap-2 p-2.5 rounded-lg hover:bg-[#f8fafc] border border-transparent hover:border-border transition-all min-w-0 text-left"
                  >
                    <span className="text-primary flex-shrink-0">{getIcon(fav.icon)}</span>
                    <span className="text-xs font-medium text-foreground truncate">{fav.label}</span>
                  </button>
                  <button
                    type="button"
                    onClick={() => toggleFav({ type: 'MENU', key: fav.key, label: fav.label, route: fav.route, moduleName: fav.module_name, icon: fav.icon })}
                    title="Remover dos favoritos"
                    className="p-1.5 text-amber-400 hover:text-slate-400 opacity-0 group-hover:opacity-100 transition-all flex-shrink-0 rounded"
                  >
                    <Star className="w-3.5 h-3.5" fill="currentColor" />
                  </button>
                </div>
              ))}
            </div>
          )}
        </div>

      </div>
    </div>
  );
};
