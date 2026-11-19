import React, { useState, useCallback } from 'react';
import { useAuth } from '../context/AuthContext';
import { useNavigate, useLocation } from 'react-router-dom';
import { useSessionTimeout, setSessionExpiredMessage } from '../hooks/useSessionTimeout';
import {
  Home,
  Settings,
  LogOut,
  Users,
  ShieldAlert,
  Building,
  Mail,
  FileSearch,
  Key,
  ChevronDown,
  ChevronRight,
  Server,
  Package,
  Cpu,
  Layers,
  Box,
  HardDrive,
  FolderKanban,
  FileText,
  UserCheck,
  Database,
  LayoutDashboard,
  MapPin,
  Activity,
  ChevronsLeft,
  ChevronsRight,
  Plug,
  Webhook
} from 'lucide-react';
import TechubLogo from '../components/TechubLogo';

// ─── Sidebar colors ────────────────────────────────────────────────────────────
const SIDEBAR_BG   = '#1a3829';
const ITEM_ACTIVE  = 'bg-white/15 text-white font-semibold';
const ITEM_DEFAULT = 'text-white/70 hover:bg-white/10 hover:text-white';
const ICON_ACTIVE  = 'text-white';
const ICON_DEFAULT = 'text-white/50';

export const AuthenticatedLayout: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const { user, activeBU, logout, selectBU, requiresBusinessUnitSelection, permissions, sessionInactivityMinutes } = useAuth();

  // ── Session inactivity timeout ──────────────────────────────────────────────
  const handleInactivityExpire = useCallback(async () => {
    setSessionExpiredMessage('Sua sessão expirou por inatividade. Faça login novamente.');
    await logout();
  }, [logout]);

  useSessionTimeout(sessionInactivityMinutes, handleInactivityExpire, !!user);

  // Permission helpers — menu items only render when user has at least can_read
  const canRead = (mod: string) => permissions.some((p: any) => p.module_name === mod && p.can_read);
  const canReadDashboard   = canRead('dashboard');
  const canReadBaseInst    = canRead('base_instalada');
  const canReadAtivos      = canRead('ativos');
  const canReadProjetos    = canRead('projetos');
  const canReadContratos   = canRead('contratos');
  const canReadClientes    = canRead('clientes');
  const canReadLocalidades = canRead('localidades');
  const canReadAprovacoes  = canRead('aprovacao_usuarios');
  // Cadastros group
  const canReadFabricantes  = canRead('fabricantes');
  const canReadTecnologias  = canRead('tecnologias');
  const canReadTiposAtivo   = canRead('tipos_ativo');
  const canReadModelosAtivo = canRead('modelos_ativo');
  const canReadFiliais      = canRead('filiais');
  const canReadIntegracoes  = canRead('integracoes');
  const showCadastros = canReadClientes || canReadLocalidades || canReadProjetos || canReadContratos ||
                        canReadFabricantes || canReadTecnologias || canReadTiposAtivo || canReadModelosAtivo || canReadFiliais;
  // Settings group
  const canReadUsuarios       = canRead('usuarios');
  const canReadPapeis         = canRead('papeis_permissoes');
  const canReadBUs            = canRead('business_units');
  const canReadSMTP           = canRead('smtp');
  const canReadAuditoria      = canRead('auditoria');
  const canReadSeguranca      = canRead('seguranca');
  const canReadLdap           = canRead('configuracoes_ldap');
  const canReadEventosDominio = canRead('eventos_dominio');
  const canReadWebhooks       = canRead('webhook_events');
  const showSettings = canReadUsuarios || canReadPapeis || canReadBUs || canReadSMTP ||
                       canReadAuditoria || canReadSeguranca || canReadLdap || canReadAprovacoes ||
                       canReadEventosDominio || canReadWebhooks;

  const navigate = useNavigate();
  const location = useLocation();

  const [settingsOpen,  setSettingsOpen]  = useState(() => location.pathname.startsWith('/settings'));
  const [cadastrosOpen, setCadastrosOpen] = useState(() =>
    location.pathname.startsWith('/cadastros') ||
    location.pathname.startsWith('/clientes')  ||
    location.pathname.startsWith('/localidades') ||
    location.pathname.startsWith('/projetos')  ||
    location.pathname.startsWith('/contratos')
  );
  const [buDropdownOpen,    setBuDropdownOpen]    = useState(false);
  const [buSelectionLoading, setBuSelectionLoading] = useState<number | null>(null);
  const [buSelectionError,  setBuSelectionError]  = useState<string | null>(null);
  const [sidebarCollapsed,  setSidebarCollapsed]  = useState(
    () => localStorage.getItem('sidebarCollapsed') === 'true'
  );

  if (!user) return null;

  const handleNavigation = (path: string) => { navigate(path); };
  const isActive = (path: string)   => location.pathname === path;
  const isUnder  = (prefix: string) => location.pathname.startsWith(prefix);

  // ── Helper: nav classes ─────────────────────────────────────────────────────
  const navCls = (active: boolean) =>
    `w-full flex items-center ${sidebarCollapsed ? 'justify-center px-0 py-2.5' : 'px-4 py-2.5'} rounded-lg text-sm font-medium transition-all duration-200 ${active ? ITEM_ACTIVE : ITEM_DEFAULT}`;
  const iconCls = (active: boolean) =>
    `flex-shrink-0 ${sidebarCollapsed ? 'w-5 h-5' : 'w-5 h-5 mr-3'} ${active ? ICON_ACTIVE : ICON_DEFAULT}`;
  const subNavCls = (active: boolean) =>
    `w-full flex items-center ${sidebarCollapsed ? 'justify-center px-0 py-2' : 'px-4 py-2'} rounded-lg text-xs font-medium transition-all duration-200 ${active ? ITEM_ACTIVE : ITEM_DEFAULT}`;
  const subIconCls = (active: boolean) =>
    `flex-shrink-0 ${sidebarCollapsed ? 'w-4 h-4' : 'w-4 h-4 mr-2'} ${active ? ICON_ACTIVE : ICON_DEFAULT}`;

  const toggleSidebar = () => {
    const next = !sidebarCollapsed;
    setSidebarCollapsed(next);
    localStorage.setItem('sidebarCollapsed', String(next));
  };

  const handleSelectBusinessUnit = async (businessUnitId: number) => {
    try {
      setBuSelectionError(null);
      setBuSelectionLoading(businessUnitId);
      await selectBU(businessUnitId);
      setBuDropdownOpen(false);
    } catch (err: any) {
      setBuSelectionError(err?.response?.data?.error || 'Não foi possível definir a Business Unit ativa.');
    } finally {
      setBuSelectionLoading(null);
    }
  };

  const shouldHoldContent = requiresBusinessUnitSelection && user.businessUnits.length > 1 && !activeBU;
  const cadastrosActive = isUnder('/cadastros') || isUnder('/clientes') || isUnder('/localidades') || isUnder('/projetos') || isUnder('/contratos');

  return (
    <div className="flex h-screen bg-[#f8fafc] font-sans antialiased overflow-hidden">
      {requiresBusinessUnitSelection && user.businessUnits.length > 1 && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/40 p-4 backdrop-blur-sm">
          <div className="w-full max-w-lg rounded-2xl border border-border bg-white p-6 shadow-2xl">
            <p className="text-[11px] font-semibold uppercase tracking-[0.24em] text-primary">Seleção obrigatória</p>
            <h2 className="mt-2 text-2xl font-bold text-foreground">Escolha a Business Unit de trabalho</h2>
            <p className="mt-2 text-sm text-muted-foreground">
              Seu usuário possui mais de uma unidade autorizada. Selecione a BU ativa para carregarmos o perfil e o CRUD correspondente.
            </p>
            <div className="mt-6 space-y-3">
              {user.businessUnits.map((bu) => (
                <button
                  key={bu.business_unit_id}
                  type="button"
                  onClick={() => handleSelectBusinessUnit(bu.business_unit_id)}
                  disabled={buSelectionLoading !== null}
                  className="flex w-full items-center justify-between rounded-xl border border-border bg-secondary px-4 py-3 text-left transition hover:border-primary/30 hover:bg-primary/5 disabled:cursor-not-allowed disabled:opacity-60"
                >
                  <div>
                    <p className="text-sm font-semibold text-foreground">{bu.business_unit_name}</p>
                    <p className="text-xs text-muted-foreground">{bu.business_unit_code}</p>
                  </div>
                  <span className="rounded-full border border-border bg-white px-2.5 py-1 text-[11px] font-semibold text-foreground">
                    {buSelectionLoading === bu.business_unit_id ? 'Carregando...' : bu.role_name}
                  </span>
                </button>
              ))}
            </div>
            {buSelectionError && (
              <div className="mt-4 rounded-xl border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-600">
                {buSelectionError}
              </div>
            )}
          </div>
        </div>
      )}

      {/* ── Sidebar ─────────────────────────────────────────────────────────── */}
      <aside
        className={`${sidebarCollapsed ? 'w-16' : 'w-64'} flex flex-col flex-shrink-0 z-20 transition-all duration-200`}
        style={{ backgroundColor: SIDEBAR_BG }}
      >
        {/* Logo */}
        <div
          className="h-16 flex items-center justify-center flex-shrink-0 border-b"
          style={{ backgroundColor: SIDEBAR_BG, borderColor: 'rgba(255,255,255,0.08)' }}
        >
          {sidebarCollapsed ? (
            <span className="text-white font-bold text-xl select-none">T</span>
          ) : (
            <TechubLogo showBackground={false} fontSize="2rem" />
          )}
        </div>

        {/* Nav */}
        <nav className="flex-1 p-2 space-y-0.5 overflow-y-auto min-h-0">

          {/* HOME */}
          <button title="Início" onClick={() => handleNavigation('/')} className={navCls(isActive('/'))}>
            <Home className={iconCls(isActive('/'))} />
            {!sidebarCollapsed && 'Início'}
          </button>

          {/* DASHBOARD */}
          {canReadDashboard && (
            <button title="Dashboard" onClick={() => handleNavigation('/dashboard')} className={navCls(isActive('/dashboard'))}>
              <LayoutDashboard className={iconCls(isActive('/dashboard'))} />
              {!sidebarCollapsed && 'Dashboard'}
            </button>
          )}

          {/* BASE INSTALADA */}
          {canReadBaseInst && (
            <button title="Base Instalada" onClick={() => handleNavigation('/base-instalada')} className={navCls(isUnder('/base-instalada'))}>
              <Database className={iconCls(isUnder('/base-instalada'))} />
              {!sidebarCollapsed && 'Base Instalada'}
            </button>
          )}

          {/* ATIVOS */}
          {canReadAtivos && (
            <button title="Ativos" onClick={() => handleNavigation('/ativos')} className={navCls(isActive('/ativos'))}>
              <HardDrive className={iconCls(isActive('/ativos'))} />
              {!sidebarCollapsed && 'Ativos'}
            </button>
          )}

          {/* INTEGRAÇÕES */}
          {canReadIntegracoes && (
            <button title="Integrações" onClick={() => handleNavigation('/integracoes/escopo-contratado')} className={navCls(isUnder('/integracoes'))}>
              <Plug className={iconCls(isUnder('/integracoes'))} />
              {!sidebarCollapsed && 'Integrações'}
            </button>
          )}

          {/* CADASTROS */}
          {showCadastros && (
            <div>
              <button
                title={sidebarCollapsed ? 'Cadastros' : undefined}
                onClick={() => setCadastrosOpen(!cadastrosOpen)}
                className={`w-full flex items-center ${sidebarCollapsed ? 'justify-center px-0 py-2.5' : 'justify-between px-4 py-2.5'} rounded-lg text-sm font-medium transition-all duration-200 ${
                  cadastrosActive ? ITEM_ACTIVE : ITEM_DEFAULT
                }`}
              >
                <div className="flex items-center">
                  <Package className={`flex-shrink-0 ${sidebarCollapsed ? 'w-5 h-5' : 'w-5 h-5 mr-3'} ${cadastrosActive ? ICON_ACTIVE : ICON_DEFAULT}`} />
                  {!sidebarCollapsed && 'Cadastros'}
                </div>
                {!sidebarCollapsed && (
                  cadastrosOpen
                    ? <ChevronDown className="w-4 h-4 text-white/40" />
                    : <ChevronRight className="w-4 h-4 text-white/40" />
                )}
              </button>

              {cadastrosOpen && (
                <div
                  className={`mt-1 space-y-0.5 ${sidebarCollapsed ? '' : 'ml-4 pl-3'}`}
                  style={sidebarCollapsed ? {} : { borderLeft: '1px solid rgba(255,255,255,0.1)' }}
                >
                  {canReadClientes && (
                    <button title="Clientes" onClick={() => handleNavigation('/clientes')} className={subNavCls(isUnder('/clientes'))}>
                      <UserCheck className={subIconCls(isUnder('/clientes'))} />
                      {!sidebarCollapsed && 'Clientes'}
                    </button>
                  )}
                  {canReadLocalidades && (
                    <button title="Localidades" onClick={() => handleNavigation('/localidades')} className={subNavCls(isUnder('/localidades'))}>
                      <MapPin className={subIconCls(isUnder('/localidades'))} />
                      {!sidebarCollapsed && 'Localidades'}
                    </button>
                  )}
                  {canReadProjetos && (
                    <button title="Projetos" onClick={() => handleNavigation('/projetos')} className={subNavCls(isUnder('/projetos'))}>
                      <FolderKanban className={subIconCls(isUnder('/projetos'))} />
                      {!sidebarCollapsed && 'Projetos'}
                    </button>
                  )}
                  {canReadContratos && (
                    <button title="Contratos" onClick={() => handleNavigation('/contratos')} className={subNavCls(isUnder('/contratos'))}>
                      <FileText className={subIconCls(isUnder('/contratos'))} />
                      {!sidebarCollapsed && 'Contratos'}
                    </button>
                  )}
                  {canReadFabricantes && (
                    <button title="Fabricantes" onClick={() => handleNavigation('/cadastros/fabricantes')} className={subNavCls(isActive('/cadastros/fabricantes'))}>
                      <Box className={subIconCls(isActive('/cadastros/fabricantes'))} />
                      {!sidebarCollapsed && 'Fabricantes'}
                    </button>
                  )}
                  {canReadTecnologias && (
                    <button title="Tecnologias" onClick={() => handleNavigation('/cadastros/tecnologias')} className={subNavCls(isActive('/cadastros/tecnologias'))}>
                      <Cpu className={subIconCls(isActive('/cadastros/tecnologias'))} />
                      {!sidebarCollapsed && 'Tecnologias'}
                    </button>
                  )}
                  {canReadTiposAtivo && (
                    <button title="Tipos de Ativo" onClick={() => handleNavigation('/cadastros/tipos-ativo')} className={subNavCls(isActive('/cadastros/tipos-ativo'))}>
                      <Layers className={subIconCls(isActive('/cadastros/tipos-ativo'))} />
                      {!sidebarCollapsed && 'Tipos de Ativo'}
                    </button>
                  )}
                  {canReadModelosAtivo && (
                    <button title="Modelos de Ativo" onClick={() => handleNavigation('/cadastros/modelos-ativo')} className={subNavCls(isActive('/cadastros/modelos-ativo'))}>
                      <Server className={subIconCls(isActive('/cadastros/modelos-ativo'))} />
                      {!sidebarCollapsed && 'Modelos de Ativo'}
                    </button>
                  )}
                  {canReadFiliais && (
                    <button title="Filiais" onClick={() => handleNavigation('/cadastros/filiais')} className={subNavCls(isActive('/cadastros/filiais'))}>
                      <Building className={subIconCls(isActive('/cadastros/filiais'))} />
                      {!sidebarCollapsed && 'Filiais'}
                    </button>
                  )}
                </div>
              )}
            </div>
          )}

          {/* CONFIGURAÇÕES */}
          {showSettings && (
            <div>
              <button
                title={sidebarCollapsed ? 'Configurações' : undefined}
                onClick={() => setSettingsOpen(!settingsOpen)}
                className={`w-full flex items-center ${sidebarCollapsed ? 'justify-center px-0 py-2.5' : 'justify-between px-4 py-2.5'} rounded-lg text-sm font-medium transition-all duration-200 ${
                  isUnder('/settings') ? ITEM_ACTIVE : ITEM_DEFAULT
                }`}
              >
                <div className="flex items-center">
                  <Settings className={`flex-shrink-0 ${sidebarCollapsed ? 'w-5 h-5' : 'w-5 h-5 mr-3'} ${isUnder('/settings') ? ICON_ACTIVE : ICON_DEFAULT}`} />
                  {!sidebarCollapsed && 'Configurações'}
                </div>
                {!sidebarCollapsed && (
                  settingsOpen
                    ? <ChevronDown className="w-4 h-4 text-white/40" />
                    : <ChevronRight className="w-4 h-4 text-white/40" />
                )}
              </button>

              {settingsOpen && (
                <div
                  className={`mt-1 space-y-0.5 ${sidebarCollapsed ? '' : 'ml-4 pl-3'}`}
                  style={sidebarCollapsed ? {} : { borderLeft: '1px solid rgba(255,255,255,0.1)' }}
                >
                  {canReadUsuarios && (
                    <button title="Usuários" onClick={() => handleNavigation('/settings/users')} className={subNavCls(isActive('/settings/users'))}>
                      <Users className={subIconCls(isActive('/settings/users'))} />{!sidebarCollapsed && 'Usuários'}
                    </button>
                  )}
                  {canReadPapeis && (
                    <button title="Papéis e Permissões" onClick={() => handleNavigation('/settings/roles')} className={subNavCls(isActive('/settings/roles'))}>
                      <ShieldAlert className={subIconCls(isActive('/settings/roles'))} />{!sidebarCollapsed && 'Papéis e Permissões'}
                    </button>
                  )}
                  {canReadLdap && (
                    <button title="Autenticação AD" onClick={() => handleNavigation('/settings/auth')} className={subNavCls(isActive('/settings/auth'))}>
                      <Server className={subIconCls(isActive('/settings/auth'))} />{!sidebarCollapsed && 'Autenticação AD'}
                    </button>
                  )}
                  {canReadBUs && (
                    <button title="Business Units" onClick={() => handleNavigation('/settings/bus')} className={subNavCls(isActive('/settings/bus'))}>
                      <Building className={subIconCls(isActive('/settings/bus'))} />{!sidebarCollapsed && 'Business Units'}
                    </button>
                  )}
                  {canReadSMTP && (
                    <button title="E-mail/SMTP" onClick={() => handleNavigation('/settings/smtp')} className={subNavCls(isActive('/settings/smtp'))}>
                      <Mail className={subIconCls(isActive('/settings/smtp'))} />{!sidebarCollapsed && 'E-mail/SMTP'}
                    </button>
                  )}
                  {canReadAuditoria && (
                    <button title="Auditoria" onClick={() => handleNavigation('/settings/audit')} className={subNavCls(isActive('/settings/audit'))}>
                      <FileSearch className={subIconCls(isActive('/settings/audit'))} />{!sidebarCollapsed && 'Auditoria'}
                    </button>
                  )}
                  {canReadEventosDominio && (
                    <button title="Eventos de Domínio" onClick={() => handleNavigation('/eventos-dominio')} className={subNavCls(isActive('/eventos-dominio'))}>
                      <Activity className={subIconCls(isActive('/eventos-dominio'))} />{!sidebarCollapsed && 'Eventos de Domínio'}
                    </button>
                  )}
                  {canReadWebhooks && (
                    <button title="Webhooks de Eventos" onClick={() => handleNavigation('/webhooks/eventos')} className={subNavCls(isUnder('/webhooks'))}>
                      <Webhook className={subIconCls(isUnder('/webhooks'))} />{!sidebarCollapsed && 'Webhooks de Eventos'}
                    </button>
                  )}
                  {canReadSeguranca && (
                    <button title="Segurança/Sessão" onClick={() => handleNavigation('/settings/security')} className={subNavCls(isActive('/settings/security'))}>
                      <Key className={subIconCls(isActive('/settings/security'))} />{!sidebarCollapsed && 'Segurança/Sessão'}
                    </button>
                  )}
                  {canReadAprovacoes && (
                    <button title="Aprovação de Usuários" onClick={() => handleNavigation('/aprovacoes/usuarios')} className={subNavCls(isUnder('/aprovacoes'))}>
                      <Users className={subIconCls(isUnder('/aprovacoes'))} />{!sidebarCollapsed && 'Aprovação de Usuários'}
                    </button>
                  )}
                </div>
              )}
            </div>
          )}
        </nav>

        {/* Collapse toggle */}
        <div className="px-2 py-1.5 flex-shrink-0" style={{ borderTop: '1px solid rgba(255,255,255,0.05)' }}>
          <button
            onClick={toggleSidebar}
            title={sidebarCollapsed ? 'Expandir menu' : 'Recolher menu'}
            className={`w-full flex items-center ${sidebarCollapsed ? 'justify-center py-2' : 'px-4 py-2 gap-2.5'} rounded-lg text-xs font-medium text-white/30 hover:text-white/70 hover:bg-white/10 transition-all duration-200`}
          >
            {sidebarCollapsed ? (
              <ChevronsRight className="w-4 h-4" />
            ) : (
              <>
                <ChevronsLeft className="w-4 h-4" />
                Recolher
              </>
            )}
          </button>
        </div>

        {/* Footer — user info + logout */}
        <div
          className={`${sidebarCollapsed ? 'p-2 flex flex-col items-center gap-2' : 'p-4 flex items-center justify-between'} flex-shrink-0`}
          style={{ borderTop: '1px solid rgba(255,255,255,0.08)', backgroundColor: SIDEBAR_BG }}
        >
          <div className={`flex items-center ${sidebarCollapsed ? '' : 'min-w-0'}`}>
            <div
              className="w-8 h-8 rounded-full flex items-center justify-center font-bold flex-shrink-0 text-sm text-white"
              style={{ backgroundColor: 'rgba(255,255,255,0.15)' }}
            >
              {user.name.charAt(0).toUpperCase()}
            </div>
            {!sidebarCollapsed && (
              <div className="ml-3 min-w-0">
                <p className="text-xs font-semibold text-white/90 truncate leading-tight">{user.name}</p>
                <p className="text-[10px] text-white/40 truncate leading-none mt-0.5">{user.login}</p>
              </div>
            )}
          </div>
          <button
            onClick={logout}
            className="text-white/40 hover:text-red-400 p-1.5 rounded-md hover:bg-red-500/10 transition-colors"
            title="Encerrar Sessão"
          >
            <LogOut className="w-4 h-4" />
          </button>
        </div>
      </aside>

      {/* ── Main ──────────────────────────────────────────────────────────────── */}
      <div className="flex-1 flex flex-col min-w-0 overflow-hidden">
        {/* Top Navbar */}
        <header className="h-16 bg-white border-b border-border flex items-center justify-between px-6 lg:px-8 z-10 shadow-sm">
          <div className="flex items-center space-x-6">
            <h1 className="font-semibold text-lg text-foreground truncate">
              {isActive('/') ? 'Página Inicial' : 'Administração do Sistema'}
            </h1>
            {activeBU && (
              <span className="inline-flex items-center px-2.5 py-0.5 rounded-full text-[11px] font-semibold bg-primary/10 text-primary border border-primary/20 tracking-wide">
                {activeBU.role_name}
              </span>
            )}
          </div>

          {/* BU Switcher */}
          <div className="flex items-center space-x-4">
            {user.businessUnits && user.businessUnits.length > 0 && (
              <div className="relative">
                <button
                  onClick={() => setBuDropdownOpen(!buDropdownOpen)}
                  className="flex items-center space-x-2 bg-slate-50 hover:bg-slate-100 px-3.5 py-1.5 rounded-lg border border-slate-200 text-xs font-medium transition-colors text-foreground"
                >
                  <Building className="w-3.5 h-3.5 text-muted-foreground" />
                  <span>BU: {activeBU ? activeBU.business_unit_name : 'Nenhuma'}</span>
                  <ChevronDown className="w-3.5 h-3.5 text-muted-foreground" />
                </button>

                {buDropdownOpen && (
                  <div className="absolute right-0 mt-1 w-64 bg-white border border-border rounded-lg shadow-lg py-1 z-30 animate-fade-in">
                    <p className="px-3 py-1.5 text-[10px] font-bold text-muted-foreground uppercase tracking-wider border-b border-border">
                      Unidades de Negócio Autorizadas
                    </p>
                    {user.businessUnits.map((bu) => (
                      <button
                        key={bu.business_unit_id}
                        onClick={() => handleSelectBusinessUnit(bu.business_unit_id)}
                        className={`w-full text-left px-4 py-2 text-xs font-medium transition-colors duration-150 flex items-center justify-between ${
                          activeBU?.business_unit_id === bu.business_unit_id
                            ? 'bg-primary/10 text-primary font-semibold'
                            : 'text-[#374151] hover:bg-[#f9fafb]'
                        }`}
                      >
                        <span className="truncate">{bu.business_unit_name}</span>
                        <span className="text-[10px] text-muted-foreground border border-border px-1.5 py-0.5 rounded bg-white">
                          {buSelectionLoading === bu.business_unit_id ? 'Carregando...' : bu.role_name}
                        </span>
                      </button>
                    ))}
                  </div>
                )}
              </div>
            )}
          </div>
        </header>

        {/* Content */}
        <main className="flex-1 overflow-y-auto bg-[#f8fafc] p-6 lg:p-8">
          <div className="max-w-7xl mx-auto animate-fade-in">
            {shouldHoldContent ? (
              <div className="rounded-2xl border border-dashed border-border bg-secondary/50 px-6 py-10 text-center">
                <p className="text-sm font-semibold text-foreground">Seleção de Business Unit pendente</p>
                <p className="mt-2 text-sm text-muted-foreground">
                  Assim que você escolher a unidade de trabalho, carregaremos o contexto operacional com as permissões correspondentes.
                </p>
              </div>
            ) : (
              children
            )}
          </div>
        </main>
      </div>
    </div>
  );
};
