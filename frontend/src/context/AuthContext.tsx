import React, { createContext, useState, useEffect, useContext } from 'react';
import api, { clearLocalSession } from '../services/api';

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
}

interface AuthContextType {
  user: User | null;
  token: string | null;
  refreshToken: string | null;
  activeBU: UserBU | null;
  permissions: UserPermission[];
  requiresBusinessUnitSelection: boolean;
  loading: boolean;
  sessionInactivityMinutes: number;
  login: (loginVal: string, passwordVal: string) => Promise<any>;
  logout: () => Promise<void>;
  selectBU: (buId: number) => Promise<void>;
  refreshProfile: () => Promise<void>;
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

    const nextActiveBU = uData.activeBusinessUnit || null;
    if (nextActiveBU) {
      setActiveBU(nextActiveBU);
      localStorage.setItem('active_bu_id', nextActiveBU.business_unit_id.toString());
      return;
    }

    if (uData.businessUnits && uData.businessUnits.length === 1) {
      const onlyBU = uData.businessUnits[0];
      setActiveBU(onlyBU);
      localStorage.setItem('active_bu_id', onlyBU.business_unit_id.toString());
      return;
    }

    setActiveBU(null);
    localStorage.removeItem('active_bu_id');
  };

  const handleClearSession = () => {
    setUser(null);
    setToken(null);
    setRefreshToken(null);
    setActiveBU(null);
    setPermissions([]);
    clearLocalSession();
  };

  const refreshProfile = async () => {
    try {
      const response = await api.get('/auth/me');
      if (response.data && response.data.success) {
        const payload = response.data.data;
        const uData: User = payload;
        applyUserContext(uData);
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

  const login = async (loginVal: string, passwordVal: string) => {
    const response = await api.post('/auth/login', { login: loginVal, password: passwordVal });
    if (response.data && response.data.success) {
      const payload = response.data.data || response.data;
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

      if (accessToken) {
        await refreshProfile();
      }

      return payload;
    }
    return response.data?.data || response.data;
  };

  const logout = async () => {
    try {
      const currentRefreshToken = localStorage.getItem('refresh_token') || refreshToken;
      await api.post('/auth/logout', { refreshToken: currentRefreshToken });
    } catch (err) {
      console.warn('Logout request failed; clearing local session anyway.');
    } finally {
      handleClearSession();
      if (window.location.pathname !== '/login') {
        window.location.href = '/login';
      }
    }
  };

  const selectBU = async (buId: number) => {
    if (!user) return;

    const response = await api.post('/v1/auth/active-business-unit', { businessUnitId: buId });
    if (response.data?.success) {
      const uData: User = response.data.data;
      applyUserContext(uData);
    }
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
        loading,
        sessionInactivityMinutes,
        login,
        logout,
        selectBU,
        refreshProfile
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
