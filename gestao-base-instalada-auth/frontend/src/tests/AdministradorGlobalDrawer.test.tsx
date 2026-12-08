/**
 * Bloco B01 — AJ-USR-01: o campo "Administrador global" na edição do usuário aparece só para o administrador global, e a concessão/retirada
 * vai pela rota própria (PUT /users/:id/global-admin), com a recusa do último administrador global mostrada na seção.
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { UserAccessDrawer } from '../components/UserAccessDrawer';

vi.mock('../services/api', () => ({
  default: { get: vi.fn(), patch: vi.fn(), put: vi.fn(), delete: vi.fn() },
}));

import api from '../services/api';

const ACCESS = {
  user: { id: 1, name: 'Felipe Teste', email: 'felipe@test.com', login: 'fteste', status: 'ATIVO', auth_type: 'local' },
  businessUnits: [],
  availableRoles: [{ id: 1, name: 'Administrador' }],
  availableBusinessUnits: [{ id: 10, name: 'Empresa Principal', code: 'EMP01' }],
};

function mockUser(isGlobalAdmin: boolean) {
  vi.mocked(api.get).mockImplementation(async (url: string) => {
    if (url.includes('/access')) return { data: { data: ACCESS } };
    if (url.includes('/users/')) return { data: { data: { ...ACCESS.user, department: 'TI', position: '', isGlobalAdmin } } };
    return { data: { data: [] } };
  });
}

function renderDrawer(canManageGlobalAdmin: boolean) {
  return render(
    <UserAccessDrawer userId={1} currentUserId={99} canManageGlobalAdmin={canManageGlobalAdmin} onClose={vi.fn()} onSaved={vi.fn()} />,
  );
}

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(api.put).mockResolvedValue({ data: { success: true, data: { user_id: 1, is_global_admin: true } } });
  vi.mocked(api.patch).mockResolvedValue({ data: { success: true } });
});

describe('Edição do usuário — campo "Administrador global"', () => {
  it('não aparece para quem não é administrador global', async () => {
    mockUser(false);
    renderDrawer(false);
    await waitFor(() => screen.getByText('Dados do usuário'));
    expect(screen.queryByLabelText('Administrador global')).not.toBeInTheDocument();
  });

  it('o administrador global concede o privilégio pela rota própria', async () => {
    mockUser(false);
    renderDrawer(true);
    const campo = await screen.findByLabelText('Administrador global');
    expect(campo).not.toBeChecked();
    fireEvent.click(campo);
    fireEvent.click(screen.getByRole('button', { name: 'Salvar alterações' }));
    await waitFor(() => expect(api.put).toHaveBeenCalledWith('/users/1/global-admin', { is_global_admin: true }));
  });

  it('a recusa do último administrador global aparece na seção e o campo continua marcado', async () => {
    mockUser(true);
    vi.mocked(api.put).mockRejectedValue({
      response: { status: 400, data: { success: false, error: 'Não é possível retirar o último administrador global ativo.' } },
    });
    renderDrawer(true);
    const campo = await screen.findByLabelText('Administrador global');
    expect(campo).toBeChecked();
    fireEvent.click(campo);
    fireEvent.click(screen.getByRole('button', { name: 'Salvar alterações' }));
    expect(await screen.findByText(/Não é possível retirar o último administrador global ativo\./)).toBeInTheDocument();
  });
});
