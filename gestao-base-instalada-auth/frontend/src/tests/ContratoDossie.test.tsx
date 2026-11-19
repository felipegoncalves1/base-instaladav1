/**
 * ContratoDossie.test.tsx
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { ContratoDossie } from '../pages/ContratoDossie';

vi.mock('../context/AuthContext', () => ({ useAuth: vi.fn() }));
vi.mock('../services/api', () => ({ default: { get: vi.fn() } }));

import { useAuth } from '../context/AuthContext';
import api from '../services/api';

const MOCK_BU = { business_unit_id: 1, business_unit_name: 'BU', business_unit_code: 'B', role_id: 1, role_name: 'Admin' };

const PERM_FULL = [
  { module_name: 'contratos',      can_read: true, can_create: false, can_update: false, can_delete: false, description: null },
  { module_name: 'base_instalada', can_read: true, can_create: false, can_update: false, can_delete: false, description: null },
];
const PERM_NO_CONTRATOS = [
  { module_name: 'base_instalada', can_read: true, can_create: false, can_update: false, can_delete: false, description: null },
];
const PERM_NO_BI = [
  { module_name: 'contratos', can_read: true, can_create: false, can_update: false, can_delete: false, description: null },
];

const MOCK_BASE = {
  contrato: {
    id: 30, numero_contrato: 'CTR-XYZ-001', tipo: 'CONTRATO', status: 'ATIVO',
    descricao: 'Contrato principal', data_inicio: '2026-01-01', data_fim: '2026-12-31',
    projeto_id: 20, codigo_projeto: 'ALPHA-001', nome_projeto: 'Projeto Alpha',
    business_unit_id: 1, created_at: '2026-01-01T00:00:00Z',
  },
  summary: {
    totalCiclos: 5, ciclosAtivos: 3, emImplantacao: 1,
    emDevolucao: 0, devolvidos: 1, clientes: 2, localidades: 3,
    diasParaVencimento: 60,
  },
  baseInstalada: [
    {
      id: 100, ciclo_codigo: 'BI-2026-000100', status: 'ATIVO', situacao: 'ATIVO',
      data_inicio: '2026-01-15', data_fim: null,
      ativo_id: 42, ativo_descricao: 'Notebook Dell', numero_serie: 'SN-001', patrimonio: 'PAT-001',
      cliente_id: 10, cliente_nome: 'Empresa XYZ',
      projeto_id: 20, codigo_projeto: 'ALPHA-001', nome_projeto: 'Projeto Alpha',
      localidade_id: 40, localidade_nome: 'SP-001',
    },
  ],
  clientes: [
    { id: 10, nome: 'Empresa XYZ', ciclosCount: 4 },
    { id: 11, nome: 'Empresa ABC', ciclosCount: 1 },
  ],
  localidades: [
    { id: 40, nome: 'SP-001', ciclosCount: 2 },
  ],
  aditivos: [],
  eventos: [],
  auditoria: [],
};

const MOCK_DOSSIE = { data: { data: MOCK_BASE } };

function makeAuth(perms = PERM_FULL) {
  return { user: { name: 'Admin', login: 'admin' }, activeBU: MOCK_BU, permissions: perms, logout: vi.fn(), selectBU: vi.fn(), requiresBusinessUnitSelection: false, token: 'tok', loading: false, sessionInactivityMinutes: 30 };
}

function renderPage(id = '30') {
  return render(
    <MemoryRouter initialEntries={[`/contratos/${id}/dossie`]}>
      <Routes>
        <Route path="/contratos/:id/dossie" element={<ContratoDossie />} />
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

describe('ContratoDossie — permissões', () => {
  it('nega acesso sem permissão contratos', async () => {
    vi.mocked(useAuth).mockReturnValue(makeAuth(PERM_NO_CONTRATOS) as any);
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
    await waitFor(() => expect(screen.getAllByText(/CTR-XYZ-001/).length).toBeGreaterThan(0));
  });
});

// ─── Carregamento ─────────────────────────────────────────────────────────────

describe('ContratoDossie — carregamento', () => {
  it('chama API com o ID correto', async () => {
    renderPage('30');
    await waitFor(() => screen.getAllByText(/CTR-XYZ-001/));
    expect(vi.mocked(api.get)).toHaveBeenCalledWith('/v1/contratos/30/dossie');
  });

  it('mostra skeleton durante carregamento', () => {
    vi.mocked(api.get).mockImplementation(() => new Promise(() => {}));
    renderPage();
    expect(document.querySelector('[data-skeleton]')).toBeInTheDocument();
  });

  it('mostra erro da API', async () => {
    vi.mocked(api.get).mockRejectedValue({ response: { data: { error: 'Contrato não encontrado.' } } });
    renderPage();
    await waitFor(() => expect(screen.getByText('Contrato não encontrado.')).toBeInTheDocument());
  });
});

// ─── Dados do dossiê ──────────────────────────────────────────────────────────

describe('ContratoDossie — dados', () => {
  it('mostra número do contrato no header', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText(/Dossiê — CTR-XYZ-001/)).toBeInTheDocument());
  });

  it('mostra badge de status no header', async () => {
    renderPage();
    await waitFor(() => expect(screen.getAllByText('ATIVO').length).toBeGreaterThan(0));
  });

  it('mostra KPI de totalCiclos', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('5')).toBeInTheDocument());
  });

  it('mostra KPI de ciclosAtivos', async () => {
    renderPage();
    await waitFor(() => expect(screen.getAllByText('3').length).toBeGreaterThan(0));
  });

  it('não mostra alerta de vencimento quando > 30 dias', async () => {
    renderPage();
    await waitFor(() => screen.getAllByText(/CTR-XYZ-001/));
    expect(screen.queryByText(/Vence em/i)).not.toBeInTheDocument();
    expect(screen.queryByText(/Contrato vencido/i)).not.toBeInTheDocument();
  });

  it('mostra alerta de vencimento quando <= 30 dias', async () => {
    vi.mocked(api.get).mockResolvedValue({
      data: { data: { ...MOCK_BASE, summary: { ...MOCK_BASE.summary, diasParaVencimento: 15 } } },
    });
    renderPage();
    await waitFor(() => expect(screen.getByText(/Vence em 15 dia/i)).toBeInTheDocument());
  });

  it('mostra alerta de contrato vencido quando < 0 dias', async () => {
    vi.mocked(api.get).mockResolvedValue({
      data: { data: { ...MOCK_BASE, summary: { ...MOCK_BASE.summary, diasParaVencimento: -5 } } },
    });
    renderPage();
    await waitFor(() => expect(screen.getByText(/Contrato vencido/i)).toBeInTheDocument());
  });

  it('lista ativo na base instalada', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Notebook Dell')).toBeInTheDocument());
  });

  it('mostra projeto do contrato no subtítulo do header', async () => {
    renderPage();
    // "#30 · CONTRATO · ALPHA-001 — Projeto Alpha" — appears at least once (in header subtitle)
    await waitFor(() => expect(screen.getAllByText(/ALPHA-001/).length).toBeGreaterThan(0));
  });
});

// ─── Tabs ─────────────────────────────────────────────────────────────────────

describe('ContratoDossie — tabs', () => {
  it('renderiza abas', async () => {
    renderPage();
    await waitFor(() => screen.getAllByText(/CTR-XYZ-001/));
    expect(screen.getAllByText(/Base Instalada/i).length).toBeGreaterThan(0);
    expect(screen.getByText(/Vínculos/i)).toBeInTheDocument();
    expect(screen.getAllByText(/Eventos/i).length).toBeGreaterThan(0);
    expect(screen.getAllByText(/Auditoria/i).length).toBeGreaterThan(0);
  });
});
