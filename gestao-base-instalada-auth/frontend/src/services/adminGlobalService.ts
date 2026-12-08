import api from './api';

// ─── Privilégio de administrador global (bloco B01 — AJ-USR-01) ──────────────

export interface AdministradorSemPrivilegio {
  user_id: number;
  name: string;
  login: string;
  email: string;
  status: string;
  empresas: Array<{ id: number; code: string; name: string }>;
}

export const adminGlobalService = {
  /** Usuários com o perfil Administrador em alguma empresa e sem o privilégio (os que usavam a passagem sem empresa). */
  relatorioAdministradores: () =>
    api.get<{ success: boolean; data: AdministradorSemPrivilegio[] }>('/v1/admin-global/relatorio-administradores'),

  /** Concede (true) ou retira (false) o privilégio; o último administrador global ativo não perde o privilégio. */
  definir: (userId: number, isGlobalAdmin: boolean) =>
    api.put<{ success: boolean; message: string; data: { user_id: number; is_global_admin: boolean } }>(
      `/users/${userId}/global-admin`,
      { is_global_admin: isGlobalAdmin },
    ),
};
