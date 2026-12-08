import { act, renderHook, waitFor } from '@testing-library/react';
import React from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { AuthProvider, useAuth } from '../AuthContext';

const { mockApiPost, mockApiGet, mockApiPut, mockClearLocalSession, mockNotifyWarning } = vi.hoisted(() => ({
  mockApiPost: vi.fn(),
  mockApiGet: vi.fn(),
  mockApiPut: vi.fn(),
  mockNotifyWarning: vi.fn(),
  mockClearLocalSession: vi.fn(() => {
    localStorage.clear();
  })
}));

vi.mock('../../components/ui/Toast', () => ({
  notify: { warning: mockNotifyWarning, success: vi.fn(), error: vi.fn(), info: vi.fn(), dismiss: vi.fn() },
}));

vi.mock('../../services/api', () => ({
  default: {
    post: mockApiPost,
    get: mockApiGet,
    put: mockApiPut
  },
  clearLocalSession: mockClearLocalSession
}));

describe('AuthContext session flow', () => {
  const wrapper = ({ children }: { children: React.ReactNode }) => <AuthProvider>{children}</AuthProvider>;

  beforeEach(() => {
    localStorage.clear();
    vi.clearAllMocks();
    window.history.pushState({}, '', '/settings/users');
  });

  it('stores access and refresh tokens after login and applies active BU returned by /auth/me', async () => {
    mockApiPost.mockResolvedValueOnce({
      data: {
        success: true,
        data: {
          accessToken: 'access-token',
          refreshToken: 'refresh-token',
          user: { id: 10 }
        }
      }
    });

    mockApiGet.mockResolvedValue({
      data: {
        success: true,
        data: {
          id: 10,
          name: 'Teste',
          email: 'teste@empresa.com',
          login: 'teste.user',
          auth_type: 'local',
          status: 'ATIVO',
          businessUnits: [
            {
              business_unit_id: 7,
              business_unit_name: 'BU Matriz',
              business_unit_code: 'MATRIZ',
              role_id: 1,
              role_name: 'Administrador'
            }
          ],
          activeBusinessUnit: {
            business_unit_id: 7,
            business_unit_name: 'BU Matriz',
            business_unit_code: 'MATRIZ',
            role_id: 1,
            role_name: 'Administrador'
          },
          permissions: [
            {
              module_name: 'usuarios',
              description: 'Permissão de usuários',
              can_create: true,
              can_read: true,
              can_update: true,
              can_delete: true
            }
          ],
          projects: [],
          requiresBusinessUnitSelection: false
        }
      }
    });

    const { result } = renderHook(() => useAuth(), { wrapper });

    await act(async () => {
      await result.current.login('teste.user', 'Senha123!');
    });

    expect(localStorage.getItem('token')).toBe('access-token');
    expect(localStorage.getItem('refresh_token')).toBe('refresh-token');
    expect(localStorage.getItem('active_bu_id')).toBe('7');
    expect(result.current.user?.id).toBe(10);
    expect(result.current.activeBU?.business_unit_id).toBe(7);
    expect(result.current.permissions).toHaveLength(1);
  });

  it('keeps active BU empty and requires manual selection when /auth/me returns multiple BUs without active context', async () => {
    localStorage.setItem('token', 'access-token');
    localStorage.setItem('refresh_token', 'refresh-token');

    mockApiGet.mockResolvedValue({
      data: {
        success: true,
        data: {
          id: 10,
          name: 'Teste',
          email: 'teste@empresa.com',
          login: 'teste.user',
          auth_type: 'local',
          status: 'ATIVO',
          businessUnits: [
            {
              business_unit_id: 7,
              business_unit_name: 'BU Matriz',
              business_unit_code: 'MATRIZ',
              role_id: 1,
              role_name: 'Administrador'
            },
            {
              business_unit_id: 8,
              business_unit_name: 'BU Filial',
              business_unit_code: 'FILIAL',
              role_id: 2,
              role_name: 'Operador'
            }
          ],
          activeBusinessUnit: null,
          permissions: [],
          projects: [],
          requiresBusinessUnitSelection: true
        }
      }
    });

    const { result } = renderHook(() => useAuth(), { wrapper });

    await waitFor(() => {
      expect(result.current.loading).toBe(false);
    });

    expect(result.current.activeBU).toBeNull();
    expect(result.current.requiresBusinessUnitSelection).toBe(true);
    expect(localStorage.getItem('active_bu_id')).toBeNull();
  });

  it('selects an active BU through backend validation and updates permissions without full reload', async () => {
    localStorage.setItem('token', 'access-token');
    localStorage.setItem('refresh_token', 'refresh-token');

    mockApiGet.mockResolvedValueOnce({
      data: {
        success: true,
        data: {
          id: 10,
          name: 'Teste',
          email: 'teste@empresa.com',
          login: 'teste.user',
          auth_type: 'local',
          status: 'ATIVO',
          businessUnits: [
            {
              business_unit_id: 7,
              business_unit_name: 'BU Matriz',
              business_unit_code: 'MATRIZ',
              role_id: 1,
              role_name: 'Administrador'
            },
            {
              business_unit_id: 8,
              business_unit_name: 'BU Filial',
              business_unit_code: 'FILIAL',
              role_id: 2,
              role_name: 'Operador'
            }
          ],
          activeBusinessUnit: null,
          permissions: [],
          projects: [],
          requiresBusinessUnitSelection: true
        }
      }
    });

    mockApiPost.mockResolvedValueOnce({
      data: {
        success: true,
        data: {
          id: 10,
          name: 'Teste',
          email: 'teste@empresa.com',
          login: 'teste.user',
          auth_type: 'local',
          status: 'ATIVO',
          businessUnits: [
            {
              business_unit_id: 7,
              business_unit_name: 'BU Matriz',
              business_unit_code: 'MATRIZ',
              role_id: 1,
              role_name: 'Administrador'
            },
            {
              business_unit_id: 8,
              business_unit_name: 'BU Filial',
              business_unit_code: 'FILIAL',
              role_id: 2,
              role_name: 'Operador'
            }
          ],
          activeBusinessUnit: {
            business_unit_id: 8,
            business_unit_name: 'BU Filial',
            business_unit_code: 'FILIAL',
            role_id: 2,
            role_name: 'Operador'
          },
          permissions: [
            {
              module_name: 'usuarios',
              description: 'Permissão de usuários',
              can_create: false,
              can_read: true,
              can_update: true,
              can_delete: false
            }
          ],
          projects: [],
          requiresBusinessUnitSelection: false
        }
      }
    });

    const { result } = renderHook(() => useAuth(), { wrapper });

    await waitFor(() => {
      expect(result.current.loading).toBe(false);
    });

    await act(async () => {
      await result.current.selectBU(8);
    });

    expect(mockApiPost).toHaveBeenCalledWith('/v1/auth/active-business-unit', { businessUnitId: 8 });
    expect(result.current.activeBU?.business_unit_id).toBe(8);
    expect(result.current.permissions[0]?.can_update).toBe(true);
    expect(localStorage.getItem('active_bu_id')).toBe('8');
  });

  it('clears local session on logout even if backend fails', async () => {
    localStorage.setItem('token', 'access-token');
    localStorage.setItem('refresh_token', 'refresh-token');
    localStorage.setItem('active_bu_id', '1');

    mockApiGet.mockResolvedValue({
      data: {
        success: true,
        data: {
          id: 10,
          name: 'Teste',
          email: 'teste@empresa.com',
          login: 'teste.user',
          auth_type: 'local',
          status: 'ATIVO',
          businessUnits: []
        }
      }
    });

    mockApiPost.mockRejectedValueOnce(new Error('falha logout'));

    const { result } = renderHook(() => useAuth(), { wrapper });

    window.history.pushState({}, '', '/login');

    await act(async () => {
      await result.current.logout();
    });

    expect(mockClearLocalSession).toHaveBeenCalled();
    expect(localStorage.getItem('token')).toBeNull();
    expect(localStorage.getItem('refresh_token')).toBeNull();
    expect(localStorage.getItem('active_bu_id')).toBeNull();
  });

  it('troca a empresa e o Projeto pelo servidor (CTX-04), descarta os filtros guardados e não faz nada no mesmo contexto', async () => {
    localStorage.setItem('token', 'access-token');
    localStorage.setItem('refresh_token', 'refresh-token');
    sessionStorage.setItem('bi.lista.7.contratos', JSON.stringify({ status: 'ATIVO' }));
    const contextoA = {
      id: 10, name: 'Teste', email: 't@e.com', login: 'teste.user', auth_type: 'local', status: 'ATIVO',
      businessUnits: [
        { business_unit_id: 7, business_unit_name: 'Matriz', business_unit_code: 'MATRIZ', role_id: 1, role_name: 'Administrador' },
        { business_unit_id: 8, business_unit_name: 'Filial', business_unit_code: 'FILIAL', role_id: 1, role_name: 'Administrador' },
      ],
      activeBusinessUnit: { business_unit_id: 7, business_unit_name: 'Matriz', business_unit_code: 'MATRIZ', role_id: 1, role_name: 'Administrador' },
      activeProject: null, somenteConsulta: false, permissions: [], requiresBusinessUnitSelection: false,
    };
    mockApiGet.mockResolvedValue({ data: { success: true, data: contextoA } });
    mockApiPut.mockResolvedValueOnce({
      data: {
        success: true, message: 'Contexto definido com sucesso.',
        data: { ...contextoA, activeBusinessUnit: contextoA.businessUnits[1], activeProject: { id: 30, codigo: 'P30', nome: 'Projeto 30', label: 'P30 - Projeto 30' } },
      },
    });

    const { result } = renderHook(() => useAuth(), { wrapper });
    await waitFor(() => expect(result.current.loading).toBe(false));

    let mudou = false;
    await act(async () => { mudou = await result.current.setContext(8, 30); });
    expect(mudou).toBe(true);
    expect(mockApiPut).toHaveBeenCalledWith('/auth/context', { business_unit_id: 8, projeto_id: 30 });
    expect(result.current.activeBU?.business_unit_id).toBe(8);
    expect(result.current.activeProjectId).toBe(30);
    expect(result.current.activeProject?.label).toBe('P30 - Projeto 30');
    expect(sessionStorage.getItem('bi.lista.7.contratos')).toBeNull();

    await act(async () => { mudou = await result.current.setContext(8, 30); });
    expect(mudou).toBe(false);
    expect(mockApiPut).toHaveBeenCalledTimes(1);
  });

  it('o aviso do contexto ajustado pelo servidor (CTX-02) aparece e recarrega o contexto', async () => {
    localStorage.setItem('token', 'access-token');
    localStorage.setItem('refresh_token', 'refresh-token');
    mockApiGet.mockResolvedValue({
      data: { success: true, data: { id: 10, name: 'Teste', login: 'teste.user', businessUnits: [], activeBusinessUnit: null, permissions: [], somenteConsulta: true } },
    });

    const { result } = renderHook(() => useAuth(), { wrapper });
    await waitFor(() => expect(result.current.loading).toBe(false));
    expect(result.current.somenteConsulta).toBe(true);
    const chamadas = mockApiGet.mock.calls.length;

    await act(async () => {
      window.dispatchEvent(new CustomEvent('techub:context-notice', {
        detail: { code: 'context_invalidated', target: 'empresa', message: 'A empresa selecionada deixou de estar disponível para você. Selecione a empresa para continuar.' },
      }));
    });
    expect(mockNotifyWarning).toHaveBeenCalledWith('A empresa selecionada deixou de estar disponível para você. Selecione a empresa para continuar.');
    await waitFor(() => expect(mockApiGet.mock.calls.length).toBe(chamadas + 1));
    expect(mockApiGet).toHaveBeenLastCalledWith('/auth/me');
  });
});
