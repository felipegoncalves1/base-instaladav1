/**
 * Troca de senha na sessão (AuthContext): rotas chamadas, tokens novos guardados no
 * lugar dos antigos e nenhuma senha gravada no navegador (só memória).
 */
import React from 'react';
import { act, renderHook, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { AuthProvider, useAuth } from '../context/AuthContext';

const { mockPost, mockGet, mockPut } = vi.hoisted(() => ({ mockPost: vi.fn(), mockGet: vi.fn(), mockPut: vi.fn() }));

vi.mock('../services/api', () => ({
  default: { post: mockPost, get: mockGet, put: mockPut },
  clearLocalSession: vi.fn(() => localStorage.clear()),
}));

const PROVISIONAL = 'Provisoria@1';
const NEXT = 'Nova#Senha2026';

const me = {
  data: {
    success: true,
    data: {
      id: 7, name: 'Ana Souza', email: 'ana@empresa.com', login: 'ana.souza', auth_type: 'local', status: 'ATIVO',
      businessUnits: [], permissions: [], isLocalAccount: true, mustChangePassword: false,
      passwordPolicy: { strong: true, minLength: 8, maxLength: 64 },
    },
  },
};

const storedValues = () => [
  ...Object.keys(localStorage).map((k) => localStorage.getItem(k) ?? ''),
  ...Object.keys(sessionStorage).map((k) => sessionStorage.getItem(k) ?? ''),
].join('|');

const wrapper = ({ children }: { children: React.ReactNode }) => <AuthProvider>{children}</AuthProvider>;

describe('AuthContext — troca de senha', () => {
  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    vi.clearAllMocks();
    mockGet.mockResolvedValue(me);
  });

  it('login com senha provisória: recusa (409) sem guardar token nem senha', async () => {
    mockPost.mockRejectedValueOnce({ response: { status: 409, data: { error: { code: 'PASSWORD_CHANGE_REQUIRED' } } } });
    const { result } = renderHook(() => useAuth(), { wrapper });
    await waitFor(() => expect(result.current.loading).toBe(false));

    await act(async () => {
      await expect(result.current.login('ana.souza', PROVISIONAL)).rejects.toBeTruthy();
    });
    expect(localStorage.getItem('token')).toBeNull();
    expect(storedValues()).not.toContain(PROVISIONAL);
  });

  it('primeiro acesso: grava a nova senha, guarda a sessão devolvida e carrega o perfil', async () => {
    mockPost.mockResolvedValueOnce({ data: { success: true, data: { accessToken: 'access-1', refreshToken: 'refresh-1', expiresIn: 900 } } });
    const { result } = renderHook(() => useAuth(), { wrapper });
    await waitFor(() => expect(result.current.loading).toBe(false));

    await act(async () => {
      await result.current.completeRequiredPasswordChange('ana.souza', PROVISIONAL, NEXT);
    });

    expect(mockPost).toHaveBeenCalledWith('/auth/login/change-password', { login: 'ana.souza', currentPassword: PROVISIONAL, newPassword: NEXT });
    expect(localStorage.getItem('token')).toBe('access-1');
    expect(localStorage.getItem('refresh_token')).toBe('refresh-1');
    await waitFor(() => expect(result.current.user?.isLocalAccount).toBe(true));
    expect(storedValues()).not.toContain(PROVISIONAL);
    expect(storedValues()).not.toContain(NEXT);
  });

  it('troca voluntária: chama PUT /auth/me/password e troca os tokens pelos novos', async () => {
    localStorage.setItem('token', 'access-antigo');
    localStorage.setItem('refresh_token', 'refresh-antigo');
    mockPut.mockResolvedValueOnce({ data: { success: true, data: { accessToken: 'access-2', refreshToken: 'refresh-2', expiresIn: 900 } } });
    const { result } = renderHook(() => useAuth(), { wrapper });
    await waitFor(() => expect(result.current.user).not.toBeNull());

    await act(async () => {
      await result.current.changePassword(PROVISIONAL, NEXT);
    });

    expect(mockPut).toHaveBeenCalledWith('/auth/me/password', { currentPassword: PROVISIONAL, newPassword: NEXT });
    expect(localStorage.getItem('token')).toBe('access-2');
    expect(localStorage.getItem('refresh_token')).toBe('refresh-2');
    expect(storedValues()).not.toContain(NEXT);
  });

  it('troca voluntária recusada: mantém a sessão atual', async () => {
    localStorage.setItem('token', 'access-antigo');
    localStorage.setItem('refresh_token', 'refresh-antigo');
    mockPut.mockRejectedValueOnce({ response: { status: 400, data: { error: { code: 'CURRENT_PASSWORD_INVALID' } } } });
    const { result } = renderHook(() => useAuth(), { wrapper });
    await waitFor(() => expect(result.current.user).not.toBeNull());

    await act(async () => {
      await expect(result.current.changePassword('Errada@1', NEXT)).rejects.toBeTruthy();
    });
    expect(localStorage.getItem('token')).toBe('access-antigo');
    expect(localStorage.getItem('refresh_token')).toBe('refresh-antigo');
  });
});
