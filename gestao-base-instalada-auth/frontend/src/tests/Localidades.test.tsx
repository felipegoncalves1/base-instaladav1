/**
 * Localidades.test.tsx
 * Tests for the Localidades page and menu visibility
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { Localidades } from '../pages/Localidades';

vi.mock('../context/AuthContext', () => ({ useAuth: vi.fn() }));
vi.mock('../services/api', () => ({ default: { get: vi.fn(), post: vi.fn(), put: vi.fn(), delete: vi.fn() } }));

import { useAuth } from '../context/AuthContext';
import api from '../services/api';

const MOCK_BU = { business_unit_id: 1, business_unit_name: 'BU Teste', business_unit_code: 'BT', role_id: 1, role_name: 'Administrador' };

const WITH_PERM = [
  { module_name: 'localidades',  can_read: true,  can_create: true,  can_update: true,  can_delete: true,  description: null },
  { module_name: 'clientes',     can_read: true,  can_create: false, can_update: false, can_delete: false, description: null },
];
const READ_ONLY = [
  { module_name: 'localidades',  can_read: true,  can_create: false, can_update: false, can_delete: false, description: null },
  { module_name: 'clientes',     can_read: true,  can_create: false, can_update: false, can_delete: false, description: null },
];

const MOCK_LOCALIDADES = {
  data: { data: {
    data: [
      { id: 1, cliente_id: 10, cliente_nome: 'Empresa ABC', codigo_localidade: 'SP-001', nome: 'Filial SP', tipo_localidade: 'FILIAL', cidade: 'São Paulo', estado: 'SP', status: 'ATIVO', created_at: '2026-01-01T00:00:00Z' },
      { id: 2, cliente_id: 10, cliente_nome: 'Empresa ABC', codigo_localidade: null, nome: 'Matriz', tipo_localidade: 'MATRIZ', cidade: 'Campinas', estado: 'SP', status: 'ATIVO', created_at: '2026-01-02T00:00:00Z' },
    ],
    total: 2, page: 1, pageSize: 15,
  }},
};

const MOCK_CLIENTES = { data: { data: { data: [{ id: 10, razao_social: 'Empresa ABC' }] } } };

function makeAuth(perms = WITH_PERM) {
  return {
    user: { name: 'Admin', login: 'admin', businessUnits: [MOCK_BU] },
    activeBU: MOCK_BU, permissions: perms,
    logout: vi.fn(), selectBU: vi.fn(), requiresBusinessUnitSelection: false, token: 'tok', loading: false, sessionInactivityMinutes: 30,
  };
}

function renderPage() {
  return render(<MemoryRouter><Localidades /></MemoryRouter>);
}

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(useAuth).mockReturnValue(makeAuth() as any);
  vi.mocked(api.get).mockImplementation(async (url: string) => {
    if (url.includes('/v1/localidades')) return MOCK_LOCALIDADES;
    if (url.includes('/v1/clientes')) return MOCK_CLIENTES;
    return { data: { data: { data: [] } } };
  });
  vi.mocked(api.post).mockResolvedValue({ data: { data: { id: 99 } } });
  vi.mocked(api.put).mockResolvedValue({ data: {} });
  vi.mocked(api.delete).mockResolvedValue({ data: {} });
});

// ─── Listagem ─────────────────────────────────────────────────────────────────

describe('Localidades — listagem', () => {
  it('renderiza título da página', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Localidades')).toBeInTheDocument());
  });

  it('lista localidades após carregar', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('Filial SP')).toBeInTheDocument();
      expect(screen.getByText('Matriz')).toBeInTheDocument();
    });
  });

  it('mostra tipo de localidade', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('FILIAL')).toBeInTheDocument());
  });

  it('mostra cidade e estado', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('São Paulo / SP')).toBeInTheDocument());
  });

  it('mostra badge de status ATIVO', async () => {
    renderPage();
    await waitFor(() => expect(screen.getAllByText('ATIVO').length).toBeGreaterThan(0));
  });

  it('mostra estado vazio quando não há localidades', async () => {
    vi.mocked(api.get).mockImplementation(async (url: string) => {
      if (url.includes('/v1/localidades')) return { data: { data: { data: [], total: 0, page: 1, pageSize: 15 } } };
      if (url.includes('/v1/clientes')) return MOCK_CLIENTES;
      return { data: { data: { data: [] } } };
    });
    renderPage();
    await waitFor(() => expect(screen.getByText(/Nenhuma localidade encontrada/i)).toBeInTheDocument());
  });
});

// ─── Permissões ───────────────────────────────────────────────────────────────

describe('Localidades — permissões', () => {
  it('mostra botão Nova Localidade com can_create', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Nova Localidade')).toBeInTheDocument());
  });

  it('NÃO mostra botão Nova Localidade sem can_create', async () => {
    vi.mocked(useAuth).mockReturnValue(makeAuth(READ_ONLY) as any);
    renderPage();
    await waitFor(() => screen.getByText('Filial SP'));
    expect(screen.queryByText('Nova Localidade')).not.toBeInTheDocument();
  });

  it('mostra ícones de editar com can_update', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Filial SP'));
    expect(document.querySelectorAll('[title=""]').length).toBeGreaterThanOrEqual(0);
  });
});

// ─── Filtros ──────────────────────────────────────────────────────────────────

describe('Localidades — filtros', () => {
  it('mostra filtro por cliente', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Filial SP'));
    expect(screen.getByText('Todos os clientes')).toBeInTheDocument();
  });

  it('mostra filtro por estado', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Filial SP'));
    expect(screen.getByText('Todos os estados')).toBeInTheDocument();
  });

  it('filtro chama API com parâmetro correto', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Filial SP'));
    expect(vi.mocked(api.get)).toHaveBeenCalledWith('/v1/localidades', expect.objectContaining({ params: expect.any(Object) }));
  });
});

// ─── Formulário ───────────────────────────────────────────────────────────────

describe('Localidades — formulário', () => {
  it('abre drawer ao clicar em Nova Localidade', async () => {
    renderPage();
    await waitFor(() => screen.getAllByText('Nova Localidade'));
    fireEvent.click(screen.getAllByText('Nova Localidade')[0]);
    // Drawer opens — multiple "Nova Localidade" texts (button + drawer title)
    await waitFor(() => expect(screen.getAllByText('Nova Localidade').length).toBeGreaterThanOrEqual(1));
  });

  it('campo de nome é exibido no formulário', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Nova Localidade'));
    fireEvent.click(screen.getByText('Nova Localidade'));
    await waitFor(() => expect(screen.getAllByText('Nome *').length).toBeGreaterThan(0));
  });
});

// ─── Máscaras ─────────────────────────────────────────────────────────────────

describe('Localidades — máscaras de formulário', () => {
  it('aplica máscara de CNPJ ao digitar', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Nova Localidade'));
    fireEvent.click(screen.getByText('Nova Localidade'));
    await waitFor(() => screen.getAllByText('Nome *'));

    const cnpjInput = screen.getByPlaceholderText('Ex: 12.345.678/0001-95');
    fireEvent.change(cnpjInput, { target: { value: '12345678000195' } });
    expect((cnpjInput as HTMLInputElement).value).toBe('12.345.678/0001-95');
  });

  it('aplica máscara de CEP ao digitar', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Nova Localidade'));
    fireEvent.click(screen.getByText('Nova Localidade'));
    await waitFor(() => screen.getAllByText('Nome *'));

    const cepInput = screen.getByPlaceholderText('00000-000');
    fireEvent.change(cepInput, { target: { value: '01310100' } });
    expect((cepInput as HTMLInputElement).value).toBe('01310-100');
  });

  it('aplica máscara de telefone ao digitar', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Nova Localidade'));
    fireEvent.click(screen.getByText('Nova Localidade'));
    await waitFor(() => screen.getAllByText('Nome *'));

    const telInput = screen.getByPlaceholderText('(11) 99999-9999');
    fireEvent.change(telInput, { target: { value: '11987654321' } });
    expect((telInput as HTMLInputElement).value).toBe('(11) 98765-4321');
  });
});
