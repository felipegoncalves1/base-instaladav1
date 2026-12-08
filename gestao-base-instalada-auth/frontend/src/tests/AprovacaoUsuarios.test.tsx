/**
 * AprovacaoUsuarios.test.tsx
 * Tests for the dedicated approval page
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { AprovacaoUsuarios } from '../pages/AprovacaoUsuarios';

vi.mock('../context/AuthContext', () => ({ useAuth: vi.fn() }));
vi.mock('../services/api', () => ({ default: { get: vi.fn(), post: vi.fn() } }));
vi.mock('../components/ApprovalUserDrawer', () => ({
  ApprovalUserDrawer: ({ userId, onClose }: { userId: number | null; onClose: () => void }) =>
    userId ? <div data-testid="approval-drawer">Drawer for {userId} <button onClick={onClose}>Fechar</button></div> : null,
}));

import { useAuth } from '../context/AuthContext';
import api from '../services/api';

const WITH_PERM = [
  { module_name: 'aprovacao_usuarios', can_read: true, can_create: false, can_update: true, can_delete: false, description: null },
];
const READ_ONLY = [
  { module_name: 'aprovacao_usuarios', can_read: true, can_create: false, can_update: false, can_delete: false, description: null },
];
const NO_PERM: any[] = [];

const MOCK_AUTH = (perms = WITH_PERM) => ({
  user: { name: 'Admin', login: 'admin', auth_type: 'local', businessUnits: [] },
  activeBU: { business_unit_id: 1, business_unit_name: 'BU', business_unit_code: 'BU', role_id: 1, role_name: 'Admin' },
  permissions: perms, logout: vi.fn(), selectBU: vi.fn(),
  requiresBusinessUnitSelection: false, token: 'tok', loading: false, sessionInactivityMinutes: 30,
});

const MOCK_PENDING = [
  { id: 1, name: 'Felipe Test', email: 'ft@t.com', login: 'felipe.test', auth_type: 'local', status: 'PENDENTE', registered_at: '2026-01-01T10:00:00Z', request_id: 10, request_status: 'PENDENTE' },
  { id: 2, name: 'Ana AD', email: 'ana@t.com', login: 'ana.ad', auth_type: 'ad', status: 'PENDENTE', registered_at: '2026-01-02T10:00:00Z', request_id: 11, request_status: 'PENDENTE' },
];

function renderPage(path = '/aprovacoes/usuarios') {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <Routes>
        <Route path="/aprovacoes/usuarios" element={<AprovacaoUsuarios />} />
      </Routes>
    </MemoryRouter>
  );
}

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(useAuth).mockReturnValue(MOCK_AUTH() as any);
  vi.mocked(api.get).mockResolvedValue({ data: { data: MOCK_PENDING } });
});

// ─── Permissões ────────────────────────────────────────────────────────────

describe('AprovacaoUsuarios — permissões', () => {
  it('mostra acesso negado sem permissão aprovacao_usuarios.read', async () => {
    vi.mocked(useAuth).mockReturnValue(MOCK_AUTH(NO_PERM) as any);
    renderPage();
    await waitFor(() => expect(screen.getByText(/Acesso negado/i)).toBeInTheDocument());
  });

  it('mostra tela com permissão read (h1 único)', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Aprovação de Usuários' })).toBeInTheDocument());
    expect(screen.getAllByRole('heading', { level: 1 })).toHaveLength(1);
  });

  it('NÃO chama API sem permissão', async () => {
    vi.mocked(useAuth).mockReturnValue(MOCK_AUTH(NO_PERM) as any);
    renderPage();
    await waitFor(() => screen.getByText(/Acesso negado/i));
    expect(vi.mocked(api.get)).not.toHaveBeenCalled();
  });
});

// ─── Listagem ─────────────────────────────────────────────────────────────

describe('AprovacaoUsuarios — listagem', () => {
  it('carrega e lista cadastros pendentes', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('Felipe Test')).toBeInTheDocument();
      expect(screen.getByText('Ana AD')).toBeInTheDocument();
    });
  });

  it('mostra estado vazio quando não há pendentes', async () => {
    vi.mocked(api.get).mockResolvedValue({ data: { data: [] } });
    renderPage();
    await waitFor(() => expect(screen.getByText(/Nenhum cadastro pendente/i)).toBeInTheDocument());
  });

  it('mostra o tipo de login com o glossário (Local / Rede (AD))', async () => {
    renderPage();
    const table = await screen.findByRole('table', { name: 'Cadastros aguardando aprovação' });
    await waitFor(() => {
      expect(within(table).getByText('Local')).toBeInTheDocument();
      expect(within(table).getByText('Rede (AD)')).toBeInTheDocument();
    });
    expect(screen.queryByText('AD / LDAP')).not.toBeInTheDocument();
  });

  it('mostra o status com rótulo legível, não o código', async () => {
    renderPage();
    const table = await screen.findByRole('table', { name: 'Cadastros aguardando aprovação' });
    await waitFor(() => expect(within(table).getAllByText('Pendente')).toHaveLength(2));
    expect(within(table).queryByText('PENDENTE')).not.toBeInTheDocument();
  });

  it('mostra erro com "Tentar novamente" e refaz a consulta', async () => {
    vi.mocked(api.get).mockRejectedValueOnce({ response: { data: { error: 'Falha de rede' } } });
    renderPage();
    expect(await screen.findByText('Não foi possível carregar os cadastros pendentes.')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /Tentar novamente/ }));
    await waitFor(() => expect(screen.getByText('Felipe Test')).toBeInTheDocument());
    expect(api.get).toHaveBeenCalledTimes(2);
  });

  it('busca sem diferenciar acentos e oferece "Limpar filtros" quando não há resultado', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Felipe Test'));
    fireEvent.change(screen.getByLabelText('Buscar cadastros'), { target: { value: 'ÁNA' } });
    await waitFor(() => expect(screen.queryByText('Felipe Test')).not.toBeInTheDocument());
    expect(screen.getByText('Ana AD')).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText('Buscar cadastros'), { target: { value: 'zzz' } });
    expect(await screen.findByText('Nenhum cadastro encontrado para os filtros aplicados.')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Limpar filtros' }));
    await waitFor(() => {
      expect(screen.getByText('Felipe Test')).toBeInTheDocument();
      expect(screen.getByText('Ana AD')).toBeInTheDocument();
    });
  });
});

// ─── requestId na URL ─────────────────────────────────────────────────────

describe('AprovacaoUsuarios — requestId na URL', () => {
  it('abre drawer quando requestId está na URL e usuário existe', async () => {
    renderPage('/aprovacoes/usuarios?requestId=10');
    await waitFor(() => {
      expect(screen.getByText('Felipe Test')).toBeInTheDocument();
    });
    await waitFor(() => {
      // request_id=10 matches user.id=1
      expect(screen.getByTestId('approval-drawer')).toBeInTheDocument();
    });
  });
});

// ─── Ações ────────────────────────────────────────────────────────────────

describe('AprovacaoUsuarios — ações', () => {
  it('botão Analisar abre drawer', async () => {
    renderPage();
    await waitFor(() => screen.getAllByText('Analisar'));
    fireEvent.click(screen.getAllByText('Analisar')[0]);
    await waitFor(() => expect(screen.getByTestId('approval-drawer')).toBeInTheDocument());
  });

  it('com can_update=false mostra "Ver" em vez de "Analisar"', async () => {
    vi.mocked(useAuth).mockReturnValue(MOCK_AUTH(READ_ONLY) as any);
    renderPage();
    await waitFor(() => screen.getAllByText('Ver'));
    expect(screen.queryByText('Analisar')).not.toBeInTheDocument();
  });
});
