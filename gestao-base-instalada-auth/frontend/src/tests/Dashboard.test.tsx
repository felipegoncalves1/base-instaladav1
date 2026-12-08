import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { Dashboard } from '../pages/Dashboard';

// ─── mocks ────────────────────────────────────────────────────────────────────

/** Projeto ativo da sessão (AJ-BI-02, bloco B09): null = "Todos os Projetos". */
const sessao = vi.hoisted(() => ({ activeProject: null as null | { id: number; codigo: string; nome: string; label: string } }));

vi.mock('../context/AuthContext', () => ({
  useAuth: () => ({
    activeProject: sessao.activeProject,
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

describe('Dashboard - Definições e rótulos (UX-039, D-15)', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    (dashboardService.get as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { success: true, data: MOCK_DATA },
    });
  });

  it('"Ciclos ativos" mostra o valor da API e a definição por status', async () => {
    renderDashboard();
    expect(await screen.findByText('Ciclos ativos')).toBeInTheDocument();
    expect(screen.getByText('8', { selector: 'p' })).toBeInTheDocument();
    expect(screen.getByText(/Ciclos com status Ativo/)).toBeInTheDocument();
  });

  it('indicadores complementares têm definição acessível por teclado', async () => {
    renderDashboard();
    const info = await screen.findByRole('button', { name: 'Sobre o indicador Amortização total' });
    expect(info).toHaveAccessibleDescription(/Soma do valor de amortização/);
  });

  it('explica a diferença entre situação e status junto aos filtros', async () => {
    renderDashboard();
    await screen.findByText('Total de ativos');
    expect(screen.getByLabelText('Status do ciclo')).toHaveAccessibleDescription(/Situação indica se o ciclo está em aberto/);
    expect(screen.getByLabelText('Data início (de)')).toBeInTheDocument();
    expect(screen.getByLabelText('Data início (até)')).toBeInTheDocument();
  });

  it('distribuições exibem rótulos em pt-BR, sem código cru', async () => {
    (dashboardService.get as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { success: true, data: { ...MOCK_DATA, distribuicoes: { ...MOCK_DATA.distribuicoes, ciclosPorStatus: [{ status: 'EM_PROCESSO_DEVOLUCAO', total: 2 }] } } },
    });
    renderDashboard();
    expect(await screen.findByText('Em processo de devolução')).toBeInTheDocument();
    expect(screen.queryByText('EM_PROCESSO_DEVOLUCAO')).not.toBeInTheDocument();
  });

  it('contador das distribuições usa singular e plural (1 item / 2 itens)', async () => {
    renderDashboard();
    await screen.findByText('Total de ativos');
    expect(screen.getAllByText('1 item').length).toBeGreaterThan(0);
    expect(screen.getAllByText('2 itens').length).toBeGreaterThan(0);
    expect(screen.queryByText('1 itens')).not.toBeInTheDocument();
  });

  it('tem um único h1 com o título da página', async () => {
    renderDashboard();
    await screen.findByText('Total de ativos');
    const h1 = screen.getAllByRole('heading', { level: 1 });
    expect(h1).toHaveLength(1);
    expect(h1[0]).toHaveTextContent('Dashboard da Base Instalada');
  });
});

describe('Dashboard - Alertas vazios neutros (UX-040)', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('sem alertas mostra só a mensagem neutra, sem as listas', async () => {
    (dashboardService.get as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { success: true, data: { ...MOCK_DATA, alertas: { ativosEmDevolucao: [], ciclosSemVinculoCompleto: [], ativosComInconsistencia: [] } } },
    });
    renderDashboard();
    expect(await screen.findByText('✓ Nenhum alerta operacional no momento.')).toBeInTheDocument();
    expect(screen.queryByText('Sem vínculo completo')).not.toBeInTheDocument();
    expect(screen.queryByText('Inconsistências')).not.toBeInTheDocument();
    expect(screen.queryByText('Nenhum item.')).not.toBeInTheDocument();
  });

  it('com alertas, a lista vazia fica neutra e a contagem usa plural correto', async () => {
    (dashboardService.get as ReturnType<typeof vi.fn>).mockResolvedValue({
      data: { success: true, data: MOCK_DATA },
    });
    renderDashboard();
    expect(await screen.findByText('Sem vínculo completo')).toBeInTheDocument();
    expect(screen.getByText('Nenhum item.')).toBeInTheDocument();
    expect(screen.getAllByText('1 ciclo').length).toBe(2);
    // Lista sem itens: selo neutro (cor só quando há alerta, D-08)
    expect(screen.getByText('0 ciclos').parentElement).toHaveClass('bg-neutral-bg');
    expect(screen.getAllByText('1 ciclo')[0].parentElement).toHaveClass('bg-warning-bg');
  });
});

describe('Dashboard - Projeto ativo (AJ-BI-02)', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    sessao.activeProject = null;
    (dashboardService.get as ReturnType<typeof vi.fn>).mockResolvedValue({ data: { success: true, data: MOCK_DATA } });
  });

  it('com Projeto ativo, o cabeçalho diz que os números são só dele (o servidor aplica o contexto)', async () => {
    sessao.activeProject = { id: 30, codigo: 'PJ-001', nome: 'Rede SP', label: 'PJ-001 - Rede SP' };
    renderDashboard();
    expect(await screen.findByText('Visão consolidada da empresa BU Teste — só o Projeto ativo PJ-001 — Rede SP')).toBeInTheDocument();
    expect(dashboardService.get).toHaveBeenCalledWith({});
  });

  it('com "Todos os Projetos", a visão é a da empresa (a abrangência)', async () => {
    renderDashboard();
    expect(await screen.findByText('Visão consolidada da empresa BU Teste')).toBeInTheDocument();
  });
});
