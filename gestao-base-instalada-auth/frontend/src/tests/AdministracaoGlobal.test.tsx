/**
 * Bloco B01 — menu "Administração Global" (só para o administrador global; "Unidades de negócio (BU)" saiu de Configurações) e o relatório
 * dos Administradores sem o privilégio (AJ-USR-01).
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { NAVIGATION, filterNavigation, flattenNavigation } from '../layouts/navigation';
import { AdministradoresGlobais } from '../pages/AdministradoresGlobais';

let mockAuth: Record<string, unknown> = { isGlobalAdmin: true };
vi.mock('../context/AuthContext', () => ({ useAuth: () => mockAuth }));

vi.mock('../services/adminGlobalService', () => ({
  adminGlobalService: { relatorioAdministradores: vi.fn(), definir: vi.fn() },
}));

import { adminGlobalService } from '../services/adminGlobalService';

const labels = (isGlobalAdmin: boolean, canRead: (m: string) => boolean = () => true) =>
  flattenNavigation(filterNavigation(NAVIGATION, canRead, isGlobalAdmin)).map(({ item, group }) => `${group?.label ?? ''}/${item.label}`);

describe('Menu "Administração Global"', () => {
  it('aparece só para o administrador global, com "Empresas"', () => {
    expect(labels(true)).toContain('Administração Global/Empresas');
    expect(labels(false)).not.toContain('Administração Global/Empresas');
    // Um Administrador com todas as permissões de módulo, sem o privilégio, não vê o grupo.
    expect(filterNavigation(NAVIGATION, () => true, false).some(e => e.kind === 'group' && e.label === 'Administração Global')).toBe(false);
  });

  it('"Unidades de negócio (BU)" saiu de Configurações', () => {
    expect(labels(true).some(l => l.includes('Unidades de negócio'))).toBe(false);
  });
});

const LINHA = {
  user_id: 42, name: 'Felipe Teste', login: 'felipe.teste', email: 'felipe@techub.com.br', status: 'ATIVO',
  empresas: [{ id: 1, code: 'BU1', name: 'Unidade Alfa' }],
};

describe('Relatório dos Administradores (AJ-USR-01)', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mockAuth = { isGlobalAdmin: true };
    vi.mocked(adminGlobalService.relatorioAdministradores).mockResolvedValue({ data: { success: true, data: [LINHA] } } as never);
    vi.mocked(adminGlobalService.definir).mockResolvedValue({ data: { success: true, message: 'ok', data: { user_id: 42, is_global_admin: true } } } as never);
  });

  it('lista o usuário com as empresas e concede o privilégio depois da confirmação', async () => {
    render(<MemoryRouter><AdministradoresGlobais /></MemoryRouter>);
    const table = await screen.findByRole('table', { name: 'Administradores sem o privilégio de administrador global' });
    await waitFor(() => expect(within(table).getByText('Felipe Teste')).toBeInTheDocument());
    expect(within(table).getByText('BU1 — Unidade Alfa')).toBeInTheDocument();

    fireEvent.click(within(table).getByRole('button', { name: 'Conceder o privilégio de administrador global a Felipe Teste' }));
    const confirm = await screen.findByRole('alertdialog');
    fireEvent.click(within(confirm).getByRole('button', { name: 'Conceder privilégio' }));
    await waitFor(() => expect(adminGlobalService.definir).toHaveBeenCalledWith(42, true));
  });

  it('quem não é administrador global vê o aviso', () => {
    mockAuth = { isGlobalAdmin: false };
    render(<MemoryRouter><AdministradoresGlobais /></MemoryRouter>);
    expect(screen.getByText('Acesso restrito ao administrador global.')).toBeInTheDocument();
    expect(adminGlobalService.relatorioAdministradores).not.toHaveBeenCalled();
  });
});
