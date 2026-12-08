import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Link, Navigate, useLocation, useNavigationType } from 'react-router-dom';
import { isReturnNavigation, recordVisit } from '../navigation/backNavigation';
import { TablePreferencesProvider } from '../components/ui/tablePreferences';
import * as Dialog from '@radix-ui/react-dialog';
import {
  ArrowLeftRight,
  Camera,
  KeyRound,
  ChevronDown,
  ChevronRight,
  ChevronsLeft,
  ChevronsRight,
  LogOut,
  Menu,
  Search,
  SlidersHorizontal,
  X,
} from 'lucide-react';
import { useAuth } from '../context/AuthContext';
import { useSessionTimeout, setSessionExpiredMessage } from '../hooks/useSessionTimeout';
import { useDocumentTitle } from '../hooks/useDocumentTitle';
import { usePendingApprovalsCount } from '../hooks/usePendingApprovalsCount';
import { useSolicitacoesOeCount } from '../hooks/useSolicitacoesOeCount';
import { usePendenciasIntegracaoCount } from '../hooks/usePendenciasIntegracaoCount';
import { DESKTOP_QUERY } from '../hooks/useMediaQuery';
import TechubLogo from '../components/TechubLogo';
import { Tooltip } from '../components/ui/Tooltip';
import { CommandPalette, commandShortcutLabel, useCommandPaletteShortcut, type CommandPaletteItem } from '../components/CommandPalette';
import { UserMenu } from '../components/profile/UserMenu';
import { PreferencesDialog } from '../components/profile/PreferencesDialog';
import { ProfilePhotoDialog } from '../components/profile/ProfilePhotoDialog';
import { ChangePasswordDialog } from '../components/profile/ChangePasswordDialog';
import { ACCOUNT_MENU_TEXTS } from '../components/profile/profileTexts';
import { DEFAULT_PREFERENCES } from '../theme/appearance';
import { cn } from '../lib/utils';
import {
  NAVIGATION,
  filterNavigation,
  onlyGlobalAdministration,
  findActiveItem,
  findGroupKeyForPath,
  flattenNavigation,
  getRouteMeta,
  itemBadge,
  groupBadge,
  badgeText,
  type NavBadgeCounts,
  type NavEntry,
  type NavGroup,
  type NavItem,
} from './navigation';
import { NavCountBadge, NavCountDot } from './NavCountBadge';
import { ContextoSwitcher, CONTEXTO_TEXTS } from './ContextoSwitcher';
import { SessionTimeoutDialog } from './SessionTimeoutDialog';
import { TopNav } from './TopNav';

const SIDEBAR_STORAGE_KEY = 'sidebarCollapsed';
const MAIN_ID = 'conteudo-principal';
const MOBILE_MENU_ID = 'menu-movel';
/** Atalho do menu lateral (como no Jira/OE): Ctrl+[ recolhe e abre. */
export const SIDEBAR_SHORTCUT_LABEL = 'Ctrl+[';

const readCollapsed = () => {
  try { return localStorage.getItem(SIDEBAR_STORAGE_KEY) === 'true'; } catch { return false; }
};

/**
 * Ctrl+[ em todas as plataformas (no Mac, Cmd+[ é o "Voltar" do navegador).
 * Sem Alt (o AltGr do Windows chega como Ctrl+Alt e digita "[" em alguns
 * teclados), Shift ou Meta.
 */
export const isSidebarShortcut = (event: KeyboardEvent) =>
  event.ctrlKey && !event.altKey && !event.shiftKey && !event.metaKey && (event.key === '[' || event.code === 'BracketLeft');

/** Há um diálogo aberto (modal, confirmação, paleta)? Os atalhos do shell não agem sobre ele. */
const hasOpenDialog = () => !!document.querySelector('[role="dialog"][data-state="open"], [role="alertdialog"][data-state="open"]');

/** Marca reduzida (barra · ponto · barra) para o menu recolhido. */
const TechubMark: React.FC = () => (
  <span role="img" aria-label="TECHUB" className="inline-flex items-center gap-[3px]">
    <span className="h-5 w-[3px] rounded-full bg-[#ffffff]" />
    <span className="h-[7px] w-[7px] rounded-full bg-sidebar-signal" />
    <span className="h-5 w-[3px] rounded-full bg-[#ffffff]" />
  </span>
);

// ─── Navegação lateral (desktop, trilho e gaveta) ────────────────────────────

interface SidebarNavProps {
  entries: NavEntry[];
  activeKey: string | null;
  activeGroupKey: string | null;
  collapsed: boolean;
  openGroups: Record<string, boolean>;
  onToggleGroup: (key: string) => void;
  onNavigate?: () => void;
  /** Contadores (aprovações pendentes, Solicitações do OE, Pendências de integração): o item mostra o seu; o grupo fechado, a soma. */
  badgeCounts: NavBadgeCounts;
  idPrefix: string;
}

const SidebarNav: React.FC<SidebarNavProps> = ({
  entries,
  activeKey,
  activeGroupKey,
  collapsed,
  openGroups,
  onToggleGroup,
  onNavigate,
  badgeCounts,
  idPrefix,
}) => {
  const renderItem = (item: NavItem, nested: boolean) => {
    const isActive = activeKey === item.key;
    const Icon = item.icon;
    const badge = itemBadge(item, badgeCounts);
    const accessibleName = collapsed
      ? (badge ? `${item.label} (${badgeText(badge)})` : item.label)
      : undefined;

    const link = (
      <Link
        to={item.to}
        onClick={onNavigate}
        aria-current={isActive ? 'page' : undefined}
        aria-label={accessibleName}
        className={cn(
          'group relative flex w-full items-center rounded-lg text-sm font-medium transition-colors',
          collapsed ? 'h-10 justify-center' : 'min-h-10 gap-3 py-2 pr-2.5',
          !collapsed && 'pl-3',
          isActive
            ? 'bg-sidebar-active font-semibold text-white'
            : 'text-white/80 hover:bg-sidebar-hover hover:text-white',
        )}
      >
        {isActive && (
          <span aria-hidden="true" className="absolute left-0 top-1/2 h-5 w-[3px] -translate-y-1/2 rounded-r bg-sidebar-signal" />
        )}
        <Icon
          aria-hidden="true"
          className={cn('shrink-0', nested ? 'h-4 w-4' : 'h-5 w-5', isActive ? 'text-white' : 'text-white/70 group-hover:text-white')}
        />
        {!collapsed && <span className="min-w-0 flex-1 truncate">{item.label}</span>}
        {badge && (collapsed ? <NavCountDot /> : <NavCountBadge badge={badge} />)}
      </Link>
    );

    return (
      <li key={item.key}>
        {collapsed ? <Tooltip content={item.label} side="right">{link}</Tooltip> : link}
      </li>
    );
  };

  const renderGroup = (group: NavGroup) => {
    const isOpen = !!openGroups[group.key];
    const containsActive = activeGroupKey === group.key;
    const listId = `${idPrefix}-grupo-${group.key}`;
    const Icon = group.icon;
    // Fechado, o grupo mostra a soma dos contadores dos itens (ex.: "Configurações 1"); aberto, o contador fica no item de onde vem.
    const badge = isOpen ? null : groupBadge(group, badgeCounts);

    const button = (
      <button
        type="button"
        onClick={() => onToggleGroup(group.key)}
        aria-expanded={isOpen}
        aria-controls={isOpen ? listId : undefined}
        aria-label={collapsed ? (badge ? `${group.label} (${badgeText(badge)})` : group.label) : undefined}
        className={cn(
          'group relative flex w-full items-center rounded-lg text-sm font-medium transition-colors',
          collapsed ? 'h-10 justify-center' : 'min-h-10 gap-3 py-2 pl-3 pr-2.5',
          containsActive ? 'text-white' : 'text-white/80 hover:text-white',
          containsActive && !isOpen ? 'bg-sidebar-active' : 'hover:bg-sidebar-hover',
        )}
      >
        <Icon aria-hidden="true" className={cn('h-5 w-5 shrink-0', containsActive ? 'text-white' : 'text-white/70 group-hover:text-white')} />
        {!collapsed && <span className="min-w-0 flex-1 truncate text-left">{group.label}</span>}
        {badge && (collapsed ? <NavCountDot /> : <NavCountBadge badge={badge} />)}
        {!collapsed && (isOpen
          ? <ChevronDown aria-hidden="true" className="h-4 w-4 text-white/70" />
          : <ChevronRight aria-hidden="true" className="h-4 w-4 text-white/70" />)}
      </button>
    );

    return (
      <li key={group.key}>
        {collapsed ? <Tooltip content={group.label} side="right">{button}</Tooltip> : button}
        {isOpen && (
          <ul
            id={listId}
            className={cn('mt-0.5 space-y-0.5', collapsed ? '' : 'ml-5 border-l border-sidebar-border pl-2')}
          >
            {group.items.map((item, index) => {
              // Seção dentro do grupo (bloco B05: "Catálogo de Equipamentos"): subtítulo antes do primeiro item da seção.
              const inicio = !collapsed && item.section && item.section !== group.items[index - 1]?.section;
              return (
                <React.Fragment key={item.key}>
                  {inicio && (
                    <li aria-hidden="true" className="px-3 pb-0.5 pt-2 text-[11px] font-semibold uppercase tracking-wide text-white/60">
                      {item.section}
                    </li>
                  )}
                  {renderItem(item, true)}
                </React.Fragment>
              );
            })}
          </ul>
        )}
      </li>
    );
  };

  return (
    <nav aria-label="Menu principal" className="min-h-0 flex-1 overflow-y-auto p-2">
      <ul className="space-y-0.5">
        {entries.map(entry => (entry.kind === 'item' ? renderItem(entry, false) : renderGroup(entry)))}
      </ul>
    </nav>
  );
};

// ─── Rodapé do menu lateral: menu da conta + encerrar sessão ─────────────────

interface AccountProps {
  name: string;
  login: string;
  roleName?: string | null;
  photoVersion?: string | null;
  onOpenPhoto: () => void;
  onOpenPreferences: () => void;
  onLogout: () => void;
  /** "Trocar empresa ou Projeto" (CTX-04); ausente sem empresa disponível. */
  onOpenContext?: () => void;
}

const SidebarFooter: React.FC<AccountProps & { collapsed: boolean }> = ({ collapsed, onLogout, ...account }) => (
  <div
    className={cn(
      'flex-shrink-0 border-t border-sidebar-border',
      collapsed ? 'flex flex-col items-center gap-2 p-2' : 'flex items-center justify-between gap-1 p-2',
    )}
  >
    <UserMenu variant="sidebar" collapsed={collapsed} onLogout={onLogout} {...account} />
    <Tooltip content="Encerrar sessão" side={collapsed ? 'right' : 'top'}>
      <button
        type="button"
        onClick={onLogout}
        title="Encerrar Sessão"
        aria-label="Encerrar sessão"
        className="inline-flex h-9 w-9 flex-shrink-0 items-center justify-center rounded-md text-white/75 transition-colors hover:bg-sidebar-hover hover:text-white"
      >
        <LogOut className="h-4 w-4" aria-hidden="true" />
      </button>
    </Tooltip>
  </div>
);

// ─── Shell ────────────────────────────────────────────────────────────────────

export const AuthenticatedLayout: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const {
    user,
    activeBU,
    logout,
    permissions,
    isGlobalAdmin,
    sessionInactivityMinutes,
    preferences = DEFAULT_PREFERENCES,
    savePreferences,
    setPhoto,
  } = useAuth();
  const location = useLocation();
  const { pathname } = location;
  const navigationType = useNavigationType();
  const mainRef = useRef<HTMLElement>(null);
  const isTop = preferences.menuLayout === 'top';

  // ── Origem para o "Voltar" do cabeçalho (pilha curta desta aba) ─────────────
  const returning = isReturnNavigation(location, navigationType);
  useEffect(() => {
    recordVisit(pathname, `${pathname}${location.search}`, returning);
  }, [pathname, location.search, returning]);

  // ── Inatividade (UX-017) ────────────────────────────────────────────────────
  const handleInactivityExpire = useCallback(async () => {
    setSessionExpiredMessage('Sua sessão expirou por inatividade. Faça login novamente.');
    await logout();
  }, [logout]);

  const session = useSessionTimeout(sessionInactivityMinutes, handleInactivityExpire, !!user);

  // ── Permissões: cada item aparece só com can_read do módulo ─────────────────
  const canRead = useCallback(
    (mod: string) => (permissions ?? []).some((p: any) => p.module_name === mod && p.can_read),
    [permissions],
  );
  // Administrador global sem empresa no contexto: só a Administração Global (CTX-01).
  const semEmpresa = !activeBU;
  const navEntries = useMemo(() => {
    const visible = filterNavigation(NAVIGATION, canRead, !!isGlobalAdmin);
    return semEmpresa && isGlobalAdmin ? onlyGlobalAdministration(visible) : visible;
  }, [canRead, isGlobalAdmin, semEmpresa]);
  const active = useMemo(() => findActiveItem(navEntries, pathname), [navEntries, pathname]);
  const routeMeta = useMemo(() => getRouteMeta(pathname), [pathname]);
  useDocumentTitle(routeMeta.title, 0);

  const approvalsCount = usePendingApprovalsCount(canRead('aprovacao_usuarios'), pathname);
  const solicitacoesOeCount = useSolicitacoesOeCount(canRead('solicitacoes_oe') && !semEmpresa, pathname);
  const pendenciasIntegracaoCount = usePendenciasIntegracaoCount(
    (canRead('webhook_events') || canRead('eventos_dominio') || canRead('integracoes')) && !semEmpresa, pathname);
  const badgeCounts = useMemo<NavBadgeCounts>(() => ({
    approvals: approvalsCount,
    solicitacoes_oe: solicitacoesOeCount,
    pendencias_integracao: pendenciasIntegracaoCount,
  }), [approvalsCount, solicitacoesOeCount, pendenciasIntegracaoCount]);

  // ── Grupos do menu lateral: abrem sozinhos quando contêm a rota atual ───────
  const [openGroups, setOpenGroups] = useState<Record<string, boolean>>(() => {
    const key = findGroupKeyForPath(NAVIGATION, pathname);
    return key ? { [key]: true } : {};
  });
  const activeGroupKey = active?.group?.key ?? null;
  useEffect(() => {
    if (activeGroupKey) setOpenGroups(g => (g[activeGroupKey] ? g : { ...g, [activeGroupKey]: true }));
  }, [activeGroupKey]);
  const toggleGroup = useCallback((key: string) => setOpenGroups(g => ({ ...g, [key]: !g[key] })), []);

  // ── Menu lateral recolhido (≥1024px; Ctrl+[) e gaveta (<1024px ou menu do topo compacto) ─
  const [collapsed, setCollapsed] = useState(readCollapsed);
  const [mobileOpen, setMobileOpen] = useState(false);
  useEffect(() => { setMobileOpen(false); }, [pathname]);

  const firstCollapseRender = useRef(true);
  useEffect(() => {
    if (firstCollapseRender.current) { firstCollapseRender.current = false; return; }
    try { localStorage.setItem(SIDEBAR_STORAGE_KEY, String(collapsed)); } catch { /* sem armazenamento */ }
  }, [collapsed]);
  const toggleSidebar = useCallback(() => setCollapsed(c => !c), []);

  useEffect(() => {
    if (isTop || !user) return undefined;
    const onKeyDown = (event: KeyboardEvent) => {
      if (!isSidebarShortcut(event) || hasOpenDialog()) return;
      // Só com o menu lateral visível (≥1024px); sem matchMedia (testes), vale.
      if (typeof window.matchMedia === 'function' && !window.matchMedia(DESKTOP_QUERY).matches) return;
      event.preventDefault();
      toggleSidebar();
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [isTop, user, toggleSidebar]);

  // ── Personalização da conta (foto e preferências) ───────────────────────────
  const [preferencesOpen, setPreferencesOpen] = useState(false);
  const [photoOpen, setPhotoOpen] = useState(false);
  const openPreferences = useCallback(() => setPreferencesOpen(true), []);
  const openPhoto = useCallback(() => setPhotoOpen(true), []);
  // Troca de senha pela paleta (só conta local; a do menu da conta continua no UserMenu)
  const { changePassword } = useAuth();
  const canChangePassword = Boolean(user && changePassword && (user.isLocalAccount ?? (user as { auth_type?: string }).auth_type === 'local'));
  const [passwordOpen, setPasswordOpen] = useState(false);
  const openPassword = useCallback(() => setPasswordOpen(true), []);

  // ── Contexto da sessão (CTX-04): o bloco do cabeçalho e o item do menu da conta abrem a mesma janela ──
  const [contextOpen, setContextOpen] = useState(false);
  const openContext = useCallback(() => setContextOpen(true), []);
  const hasCompanies = (user?.businessUnits ?? []).length > 0;

  // ── Paleta de comando ───────────────────────────────────────────────────────
  const [paletteOpen, setPaletteOpen] = useState(false);
  const togglePalette = useCallback(() => setPaletteOpen(o => !o), []);
  useCommandPaletteShortcut(togglePalette, !!user);
  const paletteItems = useMemo<CommandPaletteItem[]>(
    () => [
      ...flattenNavigation(navEntries).map(({ item, group }) => ({
        id: item.key,
        label: item.label,
        to: item.to,
        group: group?.label ?? 'Principal',
        icon: item.icon,
        keywords: item.keywords,
      })),
      {
        id: 'conta-preferencias',
        label: ACCOUNT_MENU_TEXTS.preferences,
        group: 'Sua conta',
        icon: SlidersHorizontal,
        keywords: ['tema', 'escuro', 'claro', 'menu no topo', 'menu lateral', 'posição do menu', 'cor do menu', 'personalizar'],
        onSelect: openPreferences,
      },
      {
        id: 'conta-foto',
        label: ACCOUNT_MENU_TEXTS.photo,
        group: 'Sua conta',
        icon: Camera,
        keywords: ['avatar', 'imagem', 'perfil'],
        onSelect: openPhoto,
      },
      ...(canChangePassword ? [{
        id: 'conta-senha',
        label: ACCOUNT_MENU_TEXTS.changePassword,
        group: 'Sua conta',
        icon: KeyRound,
        keywords: ['senha', 'trocar senha', 'mudar senha', 'segurança'],
        onSelect: openPassword,
      }] : []),
      ...(hasCompanies ? [{
        id: 'conta-contexto',
        label: CONTEXTO_TEXTS.trocar,
        group: 'Sua conta',
        icon: ArrowLeftRight,
        keywords: ['empresa', 'projeto', 'contexto', 'trocar empresa', 'trocar projeto'],
        onSelect: openContext,
      }] : []),
    ],
    [navEntries, openPreferences, openPhoto, canChangePassword, openPassword, hasCompanies, openContext],
  );

  if (!user) return null;
  if (semEmpresa && isGlobalAdmin && pathname === '/') return <Navigate to="/admin-global/empresas" replace />;

  const trail = routeMeta.trail.join(' › ');
  const shortcut = commandShortcutLabel();

  const focusMain = (e: React.MouseEvent<HTMLAnchorElement>) => {
    e.preventDefault();
    mainRef.current?.focus();
  };

  const navProps = {
    entries: navEntries,
    activeKey: active?.item.key ?? null,
    activeGroupKey,
    openGroups,
    onToggleGroup: toggleGroup,
    badgeCounts,
  };

  const account: AccountProps = {
    name: user.name,
    login: user.login,
    roleName: activeBU?.role_name ?? null,
    photoVersion: user.photo?.version ?? null,
    onOpenPhoto: openPhoto,
    onOpenPreferences: openPreferences,
    onLogout: logout,
    onOpenContext: hasCompanies ? openContext : undefined,
  };

  const menuToggle = (className: string, tone: 'light' | 'dark') => (
    <button
      type="button"
      onClick={() => setMobileOpen(true)}
      aria-label={mobileOpen ? 'Fechar menu' : 'Abrir menu'}
      aria-expanded={mobileOpen}
      aria-controls={mobileOpen ? MOBILE_MENU_ID : undefined}
      className={cn(
        'inline-flex h-11 w-11 flex-shrink-0 items-center justify-center rounded-lg',
        tone === 'light' ? 'text-slate-700 hover:bg-slate-100' : 'text-white/85 hover:bg-sidebar-hover hover:text-white',
        className,
      )}
    >
      <Menu className="h-5 w-5" aria-hidden="true" />
    </button>
  );

  return (
    <div
      className={cn('flex h-screen overflow-hidden bg-slate-50 font-sans antialiased', isTop && 'flex-col')}
      // Altura do cabeçalho do app, para telas que ocupam a altura toda (topo: barra 14 + cabeçalho 12; lateral: 16)
      style={{ '--app-chrome': isTop ? '6.5rem' : '4rem' } as React.CSSProperties}
    >
      {/* Pular para o conteúdo (UX-012) — primeiro foco da página */}
      <a
        href={`#${MAIN_ID}`}
        onClick={focusMain}
        className="sr-only focus:not-sr-only focus:fixed focus:left-3 focus:top-3 focus:z-tooltip focus:rounded-lg focus:bg-white focus:px-4 focus:py-2.5 focus:text-sm focus:font-semibold focus:text-slate-900 focus:shadow-lg"
      >
        Pular para o conteúdo
      </a>

      {isTop ? (
        /* ── Menu no topo: marca, grupos e conta numa barra na cor do menu ── */
        <div data-surface="dark" className="z-sidebar flex h-14 flex-shrink-0 items-center gap-2 bg-sidebar px-2 sm:px-4 lg:gap-4 lg:px-6">
          {menuToggle('lg:hidden', 'dark')}
          <Link to="/" aria-label="Início" className="flex flex-shrink-0 items-center rounded-lg px-1 py-1">
            <TechubLogo showBackground={false} fontSize="1.5rem" />
          </Link>
          <TopNav
            entries={navEntries}
            activeKey={active?.item.key ?? null}
            activeGroupKey={activeGroupKey}
            badgeCounts={badgeCounts}
            onOpenCompactMenu={() => setMobileOpen(true)}
            compactMenuOpen={mobileOpen}
            compactMenuId={MOBILE_MENU_ID}
            className="hidden lg:flex"
          />
          <div className="ml-auto flex flex-shrink-0 items-center">
            <UserMenu variant="topbar" {...account} />
          </div>
        </div>
      ) : (
        /* ── Menu lateral (≥1024px): expandido ou recolhido em trilho ─────── */
        <aside
          data-surface="dark"
          className={cn(
            'z-sidebar hidden flex-shrink-0 flex-col bg-sidebar transition-[width] duration-200 lg:flex',
            collapsed ? 'w-16' : 'w-64',
          )}
        >
          <div className="flex h-16 flex-shrink-0 items-center justify-center border-b border-sidebar-border">
            {collapsed ? <TechubMark /> : <TechubLogo showBackground={false} fontSize="2rem" />}
          </div>

          <SidebarNav {...navProps} collapsed={collapsed} idPrefix="lateral" />

          <div className="flex-shrink-0 border-t border-sidebar-border px-2 py-1.5">
            <button
              type="button"
              onClick={toggleSidebar}
              title={collapsed ? 'Expandir menu' : 'Recolher menu'}
              aria-label={collapsed ? 'Expandir menu' : 'Recolher menu'}
              aria-keyshortcuts="Control+["
              aria-expanded={!collapsed}
              className={cn(
                'flex w-full items-center rounded-lg text-sm font-medium text-white/75 transition-colors hover:bg-sidebar-hover hover:text-white',
                collapsed ? 'h-9 justify-center' : 'h-9 gap-2.5 px-3',
              )}
            >
              {collapsed ? (
                <ChevronsRight className="h-4 w-4" aria-hidden="true" />
              ) : (
                <>
                  <ChevronsLeft className="h-4 w-4" aria-hidden="true" />
                  Recolher
                  <kbd aria-hidden="true" className="ml-auto rounded border border-sidebar-border px-1.5 py-px font-sans text-xs text-white/70">
                    {SIDEBAR_SHORTCUT_LABEL}
                  </kbd>
                </>
              )}
            </button>
          </div>

          <SidebarFooter collapsed={collapsed} {...account} />
        </aside>
      )}

      {/* ── Gaveta do menu: celular nos dois formatos; no topo, também quando os grupos não cabem ── */}
      <Dialog.Root open={mobileOpen} onOpenChange={setMobileOpen}>
        <Dialog.Portal>
          <Dialog.Overlay className={cn('fixed inset-0 z-overlay bg-slate-950/40', !isTop && 'lg:hidden')} />
          <Dialog.Content
            id={MOBILE_MENU_ID}
            data-surface="dark"
            aria-describedby={undefined}
            onOpenAutoFocus={(e) => {
              e.preventDefault();
              const first = (e.currentTarget as HTMLElement | null)?.querySelector<HTMLElement>('nav a, nav button');
              first?.focus();
            }}
            className={cn(
              'fixed inset-y-0 left-0 z-overlay flex w-[min(20rem,85vw)] flex-col bg-sidebar shadow-2xl animate-slide-in-left focus:outline-none',
              !isTop && 'lg:hidden',
            )}
          >
            <Dialog.Title className="sr-only">Menu principal</Dialog.Title>
            <div className="flex h-16 flex-shrink-0 items-center justify-between border-b border-sidebar-border pl-4 pr-2">
              <TechubLogo showBackground={false} fontSize="1.75rem" />
              <Dialog.Close asChild>
                <button
                  type="button"
                  aria-label="Fechar menu"
                  className="inline-flex h-11 w-11 items-center justify-center rounded-lg text-white/80 hover:bg-sidebar-hover hover:text-white"
                >
                  <X className="h-5 w-5" aria-hidden="true" />
                </button>
              </Dialog.Close>
            </div>
            <SidebarNav {...navProps} collapsed={false} idPrefix="movel" onNavigate={() => setMobileOpen(false)} />
            <SidebarFooter collapsed={false} {...account} />
          </Dialog.Content>
        </Dialog.Portal>
      </Dialog.Root>

      {/* ── Área principal (mesma posição nos dois formatos: trocar não remonta a tela) ── */}
      <div className="flex min-w-0 flex-1 flex-col overflow-hidden">
        <header
          className={cn(
            'z-sticky flex flex-shrink-0 items-center gap-2 border-b border-slate-200 bg-white px-3 shadow-sm sm:gap-3 sm:px-4 lg:px-8',
            isTop ? 'h-12' : 'h-16',
          )}
        >
          {!isTop && menuToggle('lg:hidden', 'light')}

          <p className="min-w-0 flex-1 truncate text-sm font-medium text-slate-600" title={trail}>
            {trail}
          </p>

          <button
            type="button"
            onClick={() => setPaletteOpen(true)}
            aria-label={`Buscar telas (${shortcut})`}
            aria-keyshortcuts="Control+K Meta+K"
            className="inline-flex h-10 flex-shrink-0 items-center gap-2 rounded-lg border border-slate-300 bg-white px-2.5 text-sm text-slate-600 transition-colors hover:bg-slate-50 hover:text-slate-900 md:min-w-[11rem]"
          >
            <Search className="h-4 w-4" aria-hidden="true" />
            <span className="hidden md:inline">Buscar telas</span>
            <kbd className="ml-auto hidden rounded border border-slate-200 bg-slate-50 px-1.5 py-px font-sans text-xs text-slate-600 md:inline">
              {shortcut}
            </kbd>
          </button>

          {activeBU && (
            <span className="hidden flex-shrink-0 items-center rounded-full border border-brand-200 bg-brand-50 px-2.5 py-0.5 text-xs font-semibold text-brand-700 xl:inline-flex">
              Perfil: {activeBU.role_name}
            </span>
          )}

          {hasCompanies && <ContextoSwitcher open={contextOpen} onOpenChange={setContextOpen} />}
        </header>

        <main
          id={MAIN_ID}
          ref={mainRef}
          tabIndex={-1}
          className="flex-1 overflow-y-auto bg-slate-50 p-6 focus:outline-none lg:p-8"
        >
          <div className={cn('mx-auto w-full animate-fade-in', routeMeta.width === 'narrow' ? 'max-w-form' : 'max-w-content')}>
            <TablePreferencesProvider>{children}</TablePreferencesProvider>
          </div>
        </main>
      </div>

      <CommandPalette items={paletteItems} open={paletteOpen} onOpenChange={setPaletteOpen} />

      <SessionTimeoutDialog
        open={session.warning}
        expiresAt={session.expiresAt}
        onContinue={session.extend}
        onLogout={logout}
      />

      {savePreferences && (
        <PreferencesDialog
          open={preferencesOpen}
          preferences={preferences}
          onClose={() => setPreferencesOpen(false)}
          onSave={savePreferences}
        />
      )}

      {setPhoto && (
        <ProfilePhotoDialog
          open={photoOpen}
          name={user.name}
          photo={user.photo ?? null}
          onClose={() => setPhotoOpen(false)}
          onChanged={setPhoto}
        />
      )}

      {canChangePassword && changePassword && (
        <ChangePasswordDialog
          open={passwordOpen}
          onClose={() => setPasswordOpen(false)}
          policy={user.passwordPolicy}
          login={user.login}
          onSubmit={changePassword}
        />
      )}
    </div>
  );
};
