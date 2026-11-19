/**
 * AtivoDossie.test.tsx
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { AtivoDossie } from '../pages/AtivoDossie';

vi.mock('../context/AuthContext', () => ({ useAuth: vi.fn() }));
vi.mock('../services/api', () => ({ default: { get: vi.fn() } }));

import { useAuth } from '../context/AuthContext';
import api from '../services/api';

const MOCK_BU = { business_unit_id: 1, business_unit_name: 'BU', business_unit_code: 'B', role_id: 1, role_name: 'Admin' };

const PERM_FULL = [
  { module_name: 'ativos',         can_read: true, can_create: false, can_update: false, can_delete: false, description: null },
  { module_name: 'base_instalada', can_read: true, can_create: false, can_update: false, can_delete: false, description: null },
];
const PERM_NO_ATIVOS = [
  { module_name: 'base_instalada', can_read: true, can_create: false, can_update: false, can_delete: false, description: null },
];
const PERM_NO_BI = [
  { module_name: 'ativos', can_read: true, can_create: false, can_update: false, can_delete: false, description: null },
];

const MOCK_DOSSIE = {
  data: { data: {
    ativo: {
      id: 42, descricao: 'Notebook Dell', numero_serie: 'SN-001', patrimonio: 'PAT-001',
      status: 'ATIVO', codigo_terceiros: null, created_at: '2026-01-01T00:00:00Z',
      fabricante_nome: 'Dell', tecnologia_nome: 'Computador', modelo_nome: 'Latitude 5520', tipo_ativo_nome: 'Notebook',
    },
    summary: {
      totalCiclos: 2, hasCicloAtual: true, clienteAtual: 'Empresa XYZ',
      projetoAtual: 'Alpha', contratoAtual: 'CTR-001', localidadeAtual: 'SP-001',
      ultimaMovimentacao: '2026-05-01T10:00:00Z', statusOperacionalAtual: 'ATIVO',
    },
    cicloAtual: {
      id: 100, ciclo_codigo: 'BI-2026-000100', status: 'ATIVO', situacao: 'ATIVO',
      data_inicio: '2026-01-01', data_fim: null, monitoramento: 'SIM',
      cliente_id: 10, cliente_nome: 'Empresa XYZ',
      projeto_id: 20, codigo_projeto: 'ALPHA-001', nome_projeto: 'Alpha',
      contrato_id: 30, numero_contrato: 'CTR-001',
      localidade_id: 40, localidade_nome: 'SP-001', localidade_cidade: 'São Paulo', localidade_estado: 'SP',
      ciclo_created_at: '2026-01-01T00:00:00Z',
    },
    historicoCiclos: [],
    relacionamentos: {
      clientes: [{ id: 10, nome: 'Empresa XYZ' }],
      projetos: [{ id: 20, codigo: 'ALPHA-001', nome: 'Alpha' }],
      contratos: [{ id: 30, numero: 'CTR-001' }],
      localidades: [{ id: 40, nome: 'SP-001', cidade: 'São Paulo', estado: 'SP' }],
    },
    eventos: [],
    auditoria: [],
  }},
};

function makeAuth(perms = PERM_FULL) {
  return { user: { name: 'Admin', login: 'admin' }, activeBU: MOCK_BU, permissions: perms, logout: vi.fn(), selectBU: vi.fn(), requiresBusinessUnitSelection: false, token: 'tok', loading: false, sessionInactivityMinutes: 30 };
}

function renderPage(id = '42') {
  return render(
    <MemoryRouter initialEntries={[`/ativos/${id}/dossie`]}>
      <Routes>
        <Route path="/ativos/:id/dossie" element={<AtivoDossie />} />
      </Routes>
    </MemoryRouter>
  );
}

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(useAuth).mockReturnValue(makeAuth() as any);
  vi.mocked(api.get).mockResolvedValue(MOCK_DOSSIE);
});

// ─── Permissões ───────────────────────────────────────────────────────────────

describe('AtivoDossie — permissões', () => {
  it('nega acesso sem permissão ativos', async () => {
    vi.mocked(useAuth).mockReturnValue(makeAuth(PERM_NO_ATIVOS) as any);
    renderPage();
    await waitFor(() => expect(screen.getByText(/Acesso negado/i)).toBeInTheDocument());
  });

  it('nega acesso sem permissão base_instalada', async () => {
    vi.mocked(useAuth).mockReturnValue(makeAuth(PERM_NO_BI) as any);
    renderPage();
    await waitFor(() => expect(screen.getByText(/Acesso negado/i)).toBeInTheDocument());
  });

  it('carrega com ambas as permissões', async () => {
    renderPage();
    await waitFor(() => expect(screen.getAllByText(/Notebook Dell/).length).toBeGreaterThan(0));
  });
});

// ─── Carregamento ─────────────────────────────────────────────────────────────

describe('AtivoDossie — carregamento', () => {
  it('chama API com o ID correto', async () => {
    renderPage('42');
    await waitFor(() => screen.getAllByText(/Notebook Dell/));
    expect(vi.mocked(api.get)).toHaveBeenCalledWith('/v1/ativos/42/dossie');
  });

  it('mostra skeleton durante carregamento', () => {
    vi.mocked(api.get).mockImplementation(() => new Promise(() => {}));
    renderPage();
    expect(document.querySelector('[data-skeleton]')).toBeInTheDocument();
  });

  it('mostra erro da API', async () => {
    vi.mocked(api.get).mockRejectedValue({ response: { data: { error: 'Ativo não encontrado.' } } });
    renderPage();
    await waitFor(() => expect(screen.getByText('Ativo não encontrado.')).toBeInTheDocument());
  });
});

// ─── Dados do dossiê ──────────────────────────────────────────────────────────

describe('AtivoDossie — dados', () => {
  it('mostra descrição do ativo no header', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText(/Dossiê — Notebook Dell/)).toBeInTheDocument());
  });

  it('mostra número de série no subtítulo do header', async () => {
    renderPage();
    // #42 · S/N: SN-001 appears in header subtitle
    await waitFor(() => expect(screen.getByText(/S\/N: SN-001/)).toBeInTheDocument());
  });

  it('mostra KPI de totalCiclos', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('2')).toBeInTheDocument());
  });

  it('mostra clienteAtual no KPI', async () => {
    renderPage();
    await waitFor(() => expect(screen.getAllByText('Empresa XYZ').length).toBeGreaterThan(0));
  });

  it('mostra fabricante nos dados cadastrais', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Dell')).toBeInTheDocument());
  });

  it('mostra ciclo atual com código', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('BI-2026-000100')).toBeInTheDocument());
  });
});

// ─── Tabs ─────────────────────────────────────────────────────────────────────

describe('AtivoDossie — tabs', () => {
  it('renderiza abas', async () => {
    renderPage();
    await waitFor(() => screen.getAllByText(/Notebook Dell/));
    expect(screen.getByText(/Ciclo Atual/i)).toBeInTheDocument();
    expect(screen.getByText(/Histórico/i)).toBeInTheDocument();
    expect(screen.getByText(/Vínculos/i)).toBeInTheDocument();
    // "Eventos" appears in tabs and possibly other places — just check tab text includes it
    expect(screen.getAllByText(/Eventos/i).length).toBeGreaterThan(0);
    expect(screen.getAllByText(/Auditoria/i).length).toBeGreaterThan(0);
  });
});
