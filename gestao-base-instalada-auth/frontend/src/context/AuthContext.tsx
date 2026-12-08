import React, { createContext, useState, useEffect, useContext, useMemo, useRef } from 'react';
import api, { clearLocalSession } from '../services/api';
import { CONTEXT_NOTICE_EVENT, type ContextNotice } from '../services/contextNotice';
import { contextoService, descartarFiltrosDoContexto, type ProjetoContexto } from '../services/contextoService';
import { notify } from '../components/ui/Toast';
import {
  DEFAULT_PREFERENCES,
  normalizePreferences,
  useAppearance,
  type InterfacePreferences,
} from '../theme/appearance';
import type { PasswordPolicy } from '../components/profile/passwordPolicy';

/** Foto do perfil: só a versão (a imagem vem de GET /auth/me/photo?v=versão). */
export interface ProfilePhotoMeta {
  version: string;
}

export interface UserBU {
  business_unit_id: number;
  business_unit_name: string;
  business_unit_code: string;
  role_id: number;
  role_name: string;
}

export interface UserPermission {
  module_name: string;
  description: string | null;
  can_create: boolean;
  can_read: boolean;
  can_update: boolean;
  can_delete: boolean;
}

export interface User {
  id: number;
  name: string;
  email: string;
  login: string;
  auth_type: string;
  status: string;
  businessUnits: UserBU[];
  activeBusinessUnit?: UserBU | null;
  activeBusinessUnitId?: number | null;
  role?: { id: number; name: string } | null;
  permissions?: UserPermission[];
  projects?: any[];
  requiresBusinessUnitSelection?: boolean;
  selectionMode?: 'automatic' | 'manual' | null;
  /** Personalização da conta (posição do menu, tema, cor do menu). */
  preferences?: InterfacePreferences;
  photo?: ProfilePhotoMeta | null;
  /** Conta com senha local (mostra "Alterar senha"); contas de rede (AD) trocam no Windows/AD. */
  isLocalAccount?: boolean;
  /** Senha provisória ainda não trocada. */
  mustChangePassword?: boolean;
  /** Regras de senha vigentes (só para conta local). */
  passwordPolicy?: PasswordPolicy | null;
  /** Privilégio de administrador global (todas as permissões, em qualquer empresa; menu "Administração Global"). */
  isGlobalAdmin?: boolean;
  /** Projeto ativo da sessão (CTX-03); null = "Todos os Projetos". */
  activeProject?: ProjetoContexto | null;
  /** Empresa Inativa/Encerrada no contexto do administrador global: só consulta (CTX-02). */
  somenteConsulta?: boolean;
  /** Aviso do contexto desta requisição (contexto retirado ou passagem para somente consulta). */
  contextNotice?: ContextNotice | null;
}

interface AuthContextType {
  user: User | null;
  token: string | null;
  refreshToken: string | null;
  activeBU: UserBU | null;
  permissions: UserPermission[];
  requiresBusinessUnitSelection: boolean;
  /** A conta tem o privilégio de administrador global (AJ-USR-01). */
  isGlobalAdmin: boolean;
  /**
   * Projeto ativo da sessão (CTX-03): null = "Todos os Projetos". A tela de Projetos (PRJ-05) considera no atalho "Ver os contratos do projeto".
   */
  activeProjectId?: number | null;
  /** Projeto ativo com código e nome (cabeçalho do contexto, CTX-04). */
  activeProject: ProjetoContexto | null;
  /** Empresa só de consulta no contexto do administrador global: o cabeçalho mostra "Somente consulta" (CTX-02). */
  somenteConsulta: boolean;
  /**
   * Troca da empresa e do Projeto juntos, conferida pelo servidor (CTX-04). Devolve se mudou (o mesmo contexto não muda nada). A tela
   * recarrega no novo contexto — quem chama decide (o seletor recarrega a página sem os parâmetros e sem os filtros guardados).
   */
  setContext: (businessUnitId: number, projetoId: number | null) => Promise<boolean>;
  loading: boolean;
  sessionInactivityMinutes: number;
  login: (loginVal: string, passwordVal: string) => Promise<any>;
  logout: () => Promise<void>;
  selectBU: (buId: number) => Promise<void>;
  refreshProfile: () => Promise<void>;
  /** Preferências da conta (padrão enquanto não há sessão). */
  preferences: InterfacePreferences;
  /** Grava na conta só o que mudou e aplica na hora (sem recarregar). */
  savePreferences: (changes: Partial<InterfacePreferences>) => Promise<InterfacePreferences>;
  /** Atualiza a foto da sessão depois de enviar (nova versão) ou remover (null). */
  setPhoto: (photo: ProfilePhotoMeta | null) => void;
  /**
   * Troca voluntária da senha (conta local). O servidor encerra as outras sessões e
   * devolve tokens novos para esta, que são guardados no lugar dos antigos.
   */
  changePassword: (currentPassword: string, newPassword: string) => Promise<void>;
  /**
   * Primeiro acesso com senha provisória: grava a nova senha e abre a sessão (mesmo
   * resultado do login). Login e senha provisória ficam só na memória da tela de login.
   */
  completeRequiredPasswordChange: (loginVal: string, currentPassword: string, newPassword: string) => Promise<any>;
}

const AuthContext = createContext<AuthContextType | undefined>(undefined);

export const AuthProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const [user, setUser] = useState<User | null>(null);
  const [token, setToken] = useState<string | null>(localStorage.getItem('token'));
  const [refreshToken, setRefreshToken] = useState<string | null>(localStorage.getItem('refresh_token'));
  const [activeBU, setActiveBU] = useState<UserBU | null>(null);
  const [permissions, setPermissions] = useState<UserPermission[]>([]);
  const [loading, setLoading] = useState(true);
  const [sessionInactivityMinutes, setSessionInactivityMinutes] = useState<number>(30);

  const applyUserContext = (uData: User) => {
    setUser(uData);

    const nextPermissions = Array.isArray(uData.permissions) ? uData.permissions : [];
    setPermissions(nextPermissions);
    localStorage.setItem('permissions', JSON.stringify(nextPermissions));

    // A empresa ativa vem só da sessão do servidor (CTX-02): com uma empresa só, o servidor já a assumiu (CTX-01). O active_bu_id guardado no
    // navegador serve só de chave dos retratos das listas (useRestorableState) — não vai mais para o servidor.
    const nextActiveBU = uData.activeBusinessUnit || null;
    setActiveBU(nextActiveBU);
    if (nextActiveBU) localStorage.setItem('active_bu_id', nextActiveBU.business_unit_id.toString());
    else localStorage.removeItem('active_bu_id');
  };

  const handleClearSession = () => {
    setUser(null);
    setToken(null);
    setRefreshToken(null);
    setActiveBU(null);
    setPermissions([]);
    clearLocalSession();
  };

  // Aviso do contexto ajustado pelo servidor (CTX-02): mostra a mensagem e recarrega o contexto (a tela volta à escolha da empresa ou passa a
  // "Todos os Projetos"/"Somente consulta"). Requisições paralelas que recebem o mesmo aviso mostram e recarregam uma vez.
  const lastNotice = useRef<{ message: string; at: number } | null>(null);
  const [noticeReload, setNoticeReload] = useState(0);
  function showContextNotice(notice: ContextNotice): boolean {
    const now = Date.now();
    if (lastNotice.current && lastNotice.current.message === notice.message && now - lastNotice.current.at < 3000) return false;
    lastNotice.current = { message: notice.message, at: now };
    notify.warning(notice.message);
    return true;
  }
  useEffect(() => {
    const onNotice = (event: Event) => {
      const notice = (event as CustomEvent<ContextNotice>).detail;
      if (notice?.message && showContextNotice(notice)) setNoticeReload(n => n + 1);
    };
    window.addEventListener(CONTEXT_NOTICE_EVENT, onNotice);
    return () => window.removeEventListener(CONTEXT_NOTICE_EVENT, onNotice);
  }, []);

  const refreshProfile = async () => {
    try {
      const response = await api.get('/auth/me');
      if (response.data && response.data.success) {
        const payload = response.data.data;
        const uData: User = payload;
        applyUserContext(uData);
        if (payload?.contextNotice?.message) showContextNotice(payload.contextNotice);
        // Load session inactivity from the me response (added by backend)
        if (typeof payload.sessionInactivityMinutes === 'number' && payload.sessionInactivityMinutes >= 5) {
          setSessionInactivityMinutes(payload.sessionInactivityMinutes);
        }
      }
    } catch (err) {
      console.error('Falha ao carregar perfil ativo:', err);
      handleClearSession();
    }
  };

  useEffect(() => {
    if (token) {
      refreshProfile().finally(() => setLoading(false));
    } else {
      setLoading(false);
    }
  }, [token]);

  useEffect(() => {
    if (noticeReload > 0 && token) void refreshProfile();
  }, [noticeReload]);

  /** Guarda os tokens recebidos (login, troca de senha). Devolve o access token, se veio. */
  const storeSessionTokens = (payload: any): string | null => {
    const accessToken = payload?.accessToken;
    const nextRefreshToken = payload?.refreshToken;

    if (accessToken) {
      setToken(accessToken);
      localStorage.setItem('token', accessToken);
    }

    if (nextRefreshToken) {
      setRefreshToken(nextRefreshToken);
      localStorage.setItem('refresh_token', nextRefreshToken);
    }

    return accessToken || null;
  };

  const login = async (loginVal: string, passwordVal: string) => {
    const response = await api.post('/auth/login', { login: loginVal, password: passwordVal });
    if (response.data && response.data.success) {
      const payload = response.data.data || response.data;
      const accessToken = storeSessionTokens(payload);

      if (accessToken) {
        await refreshProfile();
      }

      return payload;
    }
    return response.data?.data || response.data;
  };

  const completeRequiredPasswordChange = async (loginVal: string, currentPassword: string, newPassword: string) => {
    const response = await api.post('/auth/login/change-password', { login: loginVal, currentPassword, newPassword });
    const payload = response.data?.data || response.data;
    if (storeSessionTokens(payload)) {
      await refreshProfile();
    }
    return payload;
  };

  const changePassword = async (currentPassword: string, newPassword: string) => {
    const response = await api.put('/auth/me/password', { currentPassword, newPassword });
    storeSessionTokens(response.data?.data);
  };

  const logout = async () => {
    try {
      const currentRefreshToken = localStorage.getItem('refresh_token') || refreshToken;
      await api.post('/auth/logout', { refreshToken: currentRefreshToken });
    } catch {
      console.warn('Logout request failed; clearing local session anyway.');
    } finally {
      handleClearSession();
      if (window.location.pathname !== '/login') {
        window.location.href = '/login';
      }
    }
  };

  /** Escolha da empresa ("Selecione a empresa", CTX-01): com "Todos os Projetos", conferida pelo servidor. */
  const selectBU = async (buId: number) => {
    if (!user) return;

    const uData: User | undefined = await contextoService.escolherEmpresa(buId);
    if (uData) applyUserContext({ ...user, ...uData });
  };

  const setContext = async (businessUnitId: number, projetoId: number | null) => {
    const sameContext = activeBU?.business_unit_id === businessUnitId && (user?.activeProject?.id ?? null) === projetoId;
    if (sameContext) return false;
    const { user: uData } = await contextoService.definir(businessUnitId, projetoId);
    descartarFiltrosDoContexto();
    if (uData && user) applyUserContext({ ...user, ...uData });
    return true;
  };

  // ── Personalização da conta ────────────────────────────────────────────────
  const userPreferences = user?.preferences;
  const preferences = useMemo(
    () => (userPreferences ? normalizePreferences(userPreferences) : DEFAULT_PREFERENCES),
    [userPreferences],
  );
  // Tema e cor do menu no documento: da conta com sessão; da dica do navegador no login.
  useAppearance(user ? preferences : null);

  const savePreferences = async (changes: Partial<InterfacePreferences>) => {
    const response = await api.put('/auth/me/preferences', changes);
    const next = normalizePreferences(response.data?.data ?? { ...preferences, ...changes });
    setUser(current => (current ? { ...current, preferences: next } : current));
    return next;
  };

  const setPhoto = (photo: ProfilePhotoMeta | null) => {
    setUser(current => (current ? { ...current, photo } : current));
  };

  return (
    <AuthContext.Provider
      value={{
        user,
        token,
        refreshToken,
        activeBU,
        permissions,
        requiresBusinessUnitSelection: !!user?.requiresBusinessUnitSelection,
        isGlobalAdmin: !!user?.isGlobalAdmin,
        activeProjectId: user?.activeProject?.id ?? null,
        activeProject: user?.activeProject ?? null,
        somenteConsulta: !!user?.somenteConsulta,
        setContext,
        loading,
        sessionInactivityMinutes,
        login,
        logout,
        selectBU,
        refreshProfile,
        preferences,
        savePreferences,
        setPhoto,
        changePassword,
        completeRequiredPasswordChange
      }}
    >
      {children}
    </AuthContext.Provider>
  );
};

export const useAuth = () => {
  const context = useContext(AuthContext);
  if (context === undefined) {
    throw new Error('useAuth deve ser utilizado dentro de um AuthProvider');
  }
  return context;
};
