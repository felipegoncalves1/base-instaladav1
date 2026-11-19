import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { AuthenticatedLayout } from '../AuthenticatedLayout';

const mockNavigate = vi.fn();
const mockSelectBU = vi.fn();
const mockLogout = vi.fn();

vi.mock('react-router-dom', () => ({
  useNavigate: () => mockNavigate,
  useLocation: () => ({ pathname: '/' })
}));

vi.mock('../../context/AuthContext', () => ({
  useAuth: () => ({
    user: {
      id: 10,
      name: 'Usuário Teste',
      email: 'teste@empresa.com',
      login: 'teste.user',
      auth_type: 'local',
      status: 'ATIVO',
      businessUnits: [
        {
          business_unit_id: 1,
          business_unit_name: 'BU Matriz',
          business_unit_code: 'MATRIZ',
          role_id: 1,
          role_name: 'Administrador'
        },
        {
          business_unit_id: 2,
          business_unit_name: 'BU Filial',
          business_unit_code: 'FILIAL',
          role_id: 2,
          role_name: 'Operador'
        }
      ]
    },
    activeBU: null,
    permissions: [],
    requiresBusinessUnitSelection: true,
    logout: mockLogout,
    selectBU: mockSelectBU
  })
}));

describe('AuthenticatedLayout', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('shows a blocking BU selection modal when the user has multiple BUs and none is active', async () => {
    mockSelectBU.mockResolvedValue(undefined);

    render(
      <AuthenticatedLayout>
        <div>Página protegida</div>
      </AuthenticatedLayout>
    );

    expect(screen.getByText('Escolha a Business Unit de trabalho')).toBeInTheDocument();
    expect(screen.getByText('BU Matriz')).toBeInTheDocument();
    expect(screen.getByText('BU Filial')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: /BU Filial/i }));

    await waitFor(() => {
      expect(mockSelectBU).toHaveBeenCalledWith(2);
    });
  });
});
