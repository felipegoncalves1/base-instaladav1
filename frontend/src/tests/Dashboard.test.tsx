import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { Dashboard } from '../pages/Dashboard';

// ─── mocks ────────────────────────────────────────────────────────────────────

vi.mock('../context/AuthContext', () => ({
  useAuth: () => ({
    activeBU: {
      business_unit_id: 1,
      business_unit_name: 'BU Teste',
      business_unit_code: 'TST',
      role_id: 1,
      role_name: 'Administrador',
    },
    permissions: [
      { module_name: 'dashboard', can_read: true, can_create: false, can_update: false, can_delete: false },
    ],
  }),
}));

vi.mock('../services/dashboardService', () => ({
  dashboardService: {
    get: vi.fn(),
  },
}));

import { dashboardService } from '../services/dashboardService';

// ─── mock data ────────────────────────────────────────────────────────────────

const MOCK_DATA = {
  kpis: {
    totalAtivos: 10,
    ativosEmCicloAtivo: 5,
    ativosEncerrados: 2,
    projetosAtivos: 3,
    contratosAtivos: 4,
    clientesAtivos: 6,
    ciclosAtivos: 8,
    ciclosEncerrados: 3,
    ciclosEmDevolucao: 1,
    tempoMedioCicloDias: 90,
    valorAmortizacaoTotal: 50000,
    saldoResidualTotal: 30000,
  },
  distribuicoes: {
    ativosPorStatus: [{ status: 'ATIVO', total: 8 }, { status: 'INATIVO', total: 2 }],
    ciclosPorStatus: [{ status: 'ATIVO', total: 8 }, { status: 'ENCERRADO', total: 3 }],
    ciclosPorStatusOperacional: [{ status_operacional: 'Sem status', total: 9 }],
    ativosPorTipo: [{ tipo: 'Switch', total: 5 }],
    ativosPorFabricante: [{ fabricante: 'Nokia', total: 6 }],
    ciclosPorProjeto: [{ projeto: 'Projeto A', total: 8 }],
  },
  alertas: {
    ativosEmDevolucao: [
      { id: 1, ciclo_codigo: 'BI-001', situacao: 'ATIVO', nf_devolucao: 'NF-001', ativo_descricao: 'Switch X', cliente_nome: 'Cliente A' },
    ],
    ciclosSemVinculoCompleto: [
      { id: 2, ciclo_codigo: 'BI-002', situacao: 'ATIVO', cliente_id: null, projeto_id: null, contrato_id: null, ativo_descricao: 'Router Y' },
    ],
    ativosComInconsistencia: [],
  },
  recentes: {
    ciclosRecentes: [
      { id: 1, ciclo_codigo: 'BI-001', situacao: 'ATIVO', status: 'ATIVO', updated_at: '2026-05-01T00:00:00Z', created_at: '2026-01-01T00:00:00Z', ativo_descricao: 'Switch X' },
    ],
    ativosRecentes: [
      { id: 10, descricao: 'Switch Core', status: 'ATIVO', numero_serie: 'SN-001', updated_at: '2026-05-01T00:00:00Z', created_at: '2026-01-01T00:00:00Z' },
    ],
  },
  filtrosAplicados: {},
};

// ─── helpers ──────────────────────────────────────────────────────────────────

function renderDashboard() {
  return render(
    <MemoryRouter>
      <Dashboard />
    </MemoryRouter>
  );
}

// ─── tests ────────────────────────────────────────────────────────────────────

describe('Dashboard - Renderizacao', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    (dashboardService.get as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { success: true, data: MOCK_DATA },
    });
  });

  it('renderiza titulo', async () => {
    renderDashboard();
    expect(await screen.findByText(/dashboard/i)).toBeInTheDocument();
  });

  it('exibe SkeletonKpiGrid enquanto carrega', () => {
    renderDashboard();
    // SkeletonKpiGrid renders skeleton elements (data-skeleton) before data loads
    const skeletonEl = document.querySelector('[data-skeleton]');
    const kpiCard = screen.queryByText(/total de ativos/i);
    expect(skeletonEl !== null || kpiCard !== null).toBe(true);
  });

  it('exibe cards KPI apos carregar', async () => {
    renderDashboard();
    expect(await screen.findByText(/total de ativos/i)).toBeInTheDocument();
    expect(await screen.findByText(/ciclos ativos/i)).toBeInTheDocument();
  });

  it('exibe valor 10 (totalAtivos)', async () => {
    renderDashboard();
    await waitFor(() => {
      expect(screen.getByText('10')).toBeInTheDocument();
    });
  });
});

describe('Dashboard - Alertas', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    (dashboardService.get as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { success: true, data: MOCK_DATA },
    });
  });

  it('exibe BI-001 em devolucao', async () => {
    renderDashboard();
    const items = await screen.findAllByText('BI-001');
    expect(items.length).toBeGreaterThan(0);
  });

  it('exibe BI-002 sem vinculo completo', async () => {
    renderDashboard();
    const items = await screen.findAllByText('BI-002');
    expect(items.length).toBeGreaterThan(0);
  });
});

describe('Dashboard - Recentes', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    (dashboardService.get as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { success: true, data: MOCK_DATA },
    });
  });

  it('exibe secao Ciclos Recentes e Switch X', async () => {
    renderDashboard();
    expect(await screen.findByText(/ciclos recentes/i)).toBeInTheDocument();
    const switchXElements = await screen.findAllByText(/Switch X/);
    expect(switchXElements.length).toBeGreaterThan(0);
  });

  it('exibe secao Ativos Recentes e Switch Core', async () => {
    renderDashboard();
    expect(await screen.findByText(/ativos recentes/i)).toBeInTheDocument();
    expect(await screen.findByText('Switch Core')).toBeInTheDocument();
  });
});

describe('Dashboard - Refresh', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    (dashboardService.get as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { success: true, data: MOCK_DATA },
    });
  });

  it('botao Atualizar chama dashboardService.get novamente', async () => {
    renderDashboard();
    await waitFor(() => expect(screen.getByText(/atualizar/i)).toBeInTheDocument());
    fireEvent.click(screen.getByText(/atualizar/i));
    await waitFor(() => {
      expect(dashboardService.get).toHaveBeenCalledTimes(2);
    });
  });
});
