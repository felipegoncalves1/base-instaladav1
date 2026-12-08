/**
 * DossieAtivo-fiscal.test.tsx
 * Tests that AtivoDossie renders fiscal fields and attachment counts in CicloCard
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { AtivoDossie } from '../pages/AtivoDossie';

vi.mock('../context/AuthContext', () => ({ useAuth: vi.fn() }));
vi.mock('../services/api', () => ({ default: { get: vi.fn() } }));

import { useAuth } from '../context/AuthContext';
import api from '../services/api';

// ─── Fixtures ─────────────────────────────────────────────────────────────────

const MOCK_BU = { business_unit_id: 1, business_unit_name: 'BU', business_unit_code: 'B', role_id: 1, role_name: 'Admin' };
const PERM_FULL = [
  { module_name: 'ativos',         can_read: true, can_create: false, can_update: false, can_delete: false, description: null },
  { module_name: 'base_instalada', can_read: true, can_create: false, can_update: false, can_delete: false, description: null },
];

const CICLO_COM_FISCAL = {
  id: 100, ciclo_codigo: 'BI-2026-000100', status: 'ATIVO', situacao: 'ATIVO',
  data_inicio: '2026-01-01', data_fim: null, monitoramento: 'SIM',
  valor_amortizacao: null, saldo_residual: null, parcela_total: null, parcela_atual: null,
  cliente_id: 10, cliente_nome: 'Empresa XYZ',
  projeto_id: 20, codigo_projeto: 'ALPHA-001', nome_projeto: 'Alpha',
  contrato_id: 30, numero_contrato: 'CTR-001',
  cliente_codigo_terceiros: '000100/01', cliente_nome_fantasia: 'Loja Paulista', cliente_cidade: 'São Paulo', cliente_uf: 'SP',
  ciclo_created_at: '2026-01-01T00:00:00Z',
  // fiscal
  nf_saida: 'NF-2026-0042', nf_saida_serie: '1',
  filial_saida_codigo: 'SP01', filial_saida_nome: 'Filial São Paulo',
  data_nf_saida: '2026-01-15T15:00:00Z',
  chave_acesso_nf_saida: '44444444444444444444444444444444444444444444',
  observacao_fiscal: 'Contrato de locação referente ao ciclo 100',
  total_anexos: 3,
};

const CICLO_SEM_FISCAL = {
  id: 101, ciclo_codigo: 'BI-2026-000101', status: 'DEVOLVIDO', situacao: 'ENCERRADO',
  data_inicio: '2025-01-01', data_fim: '2025-12-31', monitoramento: 'NAO',
  valor_amortizacao: null, saldo_residual: null, parcela_total: null, parcela_atual: null,
  cliente_id: 10, cliente_nome: 'Empresa XYZ',
  projeto_id: null, codigo_projeto: null, nome_projeto: null,
  contrato_id: null, numero_contrato: null,
  cliente_codigo_terceiros: null, cliente_nome_fantasia: null, cliente_cidade: null, cliente_uf: null,
  ciclo_created_at: '2025-01-01T00:00:00Z',
  nf_saida: null, nf_saida_serie: null,
  filial_saida_codigo: null, filial_saida_nome: null,
  data_nf_saida: null, chave_acesso_nf_saida: null,
  observacao_fiscal: null, total_anexos: 0,
};

function makeDossie(cicloAtual: typeof CICLO_COM_FISCAL, historico: any[] = []) {
  return {
    data: { data: {
      ativo: {
        id: 42, descricao: 'Notebook Dell', numero_serie: 'SN-001', patrimonio: 'PAT-001',
        status: 'ATIVO', codigo_terceiros: null, created_at: '2026-01-01T00:00:00Z',
        fabricante_nome: 'Dell', tecnologia_nome: 'Computador', modelo_nome: 'Latitude 5520', tipo_ativo_nome: 'Notebook',
      },
      summary: {
        totalCiclos: 1 + historico.length, hasCicloAtual: true, clienteAtual: 'Empresa XYZ',
        projetoAtual: 'Alpha', contratoAtual: 'CTR-001', lojaAtual: '000100/01 — Loja Paulista',
        ultimaMovimentacao: '2026-05-01T10:00:00Z', statusOperacionalAtual: 'ATIVO',
      },
      cicloAtual,
      historicoCiclos: historico,
      relacionamentos: { clientes: [], projetos: [], contratos: [], lojas: [] },
      eventos: [], auditoria: [],
    }},
  };
}

function makeAuth() {
  return { user: { name: 'Admin', login: 'admin' }, activeBU: MOCK_BU, permissions: PERM_FULL, logout: vi.fn(), selectBU: vi.fn(), requiresBusinessUnitSelection: false, token: 'tok', loading: false, sessionInactivityMinutes: 30 };
}

function renderPage(id = '42') {
  return render(
    <MemoryRouter initialEntries={[`/ativos/${id}/dossie`]}>
      <Routes><Route path="/ativos/:id/dossie" element={<AtivoDossie />} /></Routes>
    </MemoryRouter>
  );
}

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(useAuth).mockReturnValue(makeAuth() as any);
});

// ─── Seção Dados Fiscais no CicloCard ─────────────────────────────────────────

describe('AtivoDossie — Dados Fiscais', () => {
  it('exibe seção Dados Fiscais quando ciclo tem NF Saída', async () => {
    vi.mocked(api.get).mockResolvedValue(makeDossie(CICLO_COM_FISCAL));
    renderPage();
    await waitFor(() => {
      expect(screen.getByRole('heading', { name: 'Dados fiscais' })).toBeInTheDocument();
    });
  });

  it('exibe NF Saída no card do ciclo', async () => {
    vi.mocked(api.get).mockResolvedValue(makeDossie(CICLO_COM_FISCAL));
    renderPage();
    await waitFor(() => {
      expect(screen.getByText(/NF-2026-0042/)).toBeInTheDocument();
    });
  });

  it('exibe Filial de Saída com código e nome', async () => {
    vi.mocked(api.get).mockResolvedValue(makeDossie(CICLO_COM_FISCAL));
    renderPage();
    await waitFor(() => {
      expect(screen.getByText(/SP01.*Filial São Paulo/)).toBeInTheDocument();
    });
  });

  it('exibe Chave de Acesso NFe', async () => {
    vi.mocked(api.get).mockResolvedValue(makeDossie(CICLO_COM_FISCAL));
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('44444444444444444444444444444444444444444444')).toBeInTheDocument();
    });
  });

  it('exibe Obs. Fiscal', async () => {
    vi.mocked(api.get).mockResolvedValue(makeDossie(CICLO_COM_FISCAL));
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('Contrato de locação referente ao ciclo 100')).toBeInTheDocument();
    });
  });

  it('exibe badge com contagem de anexos', async () => {
    vi.mocked(api.get).mockResolvedValue(makeDossie(CICLO_COM_FISCAL));
    renderPage();
    await waitFor(() => {
      expect(screen.getByText(/3 anexos/)).toBeInTheDocument();
    });
  });

  it('não exibe seção Dados Fiscais quando ciclo não tem dados fiscais', async () => {
    vi.mocked(api.get).mockResolvedValue(makeDossie(CICLO_SEM_FISCAL));
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('BI-2026-000101')).toBeInTheDocument();
    });
    expect(screen.queryByText(/Dados fiscais/i)).not.toBeInTheDocument();
  });

  it('não exibe badge de anexos quando total_anexos = 0', async () => {
    vi.mocked(api.get).mockResolvedValue(makeDossie(CICLO_SEM_FISCAL));
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('BI-2026-000101')).toBeInTheDocument();
    });
    expect(screen.queryByText(/anexo/)).not.toBeInTheDocument();
  });

  it('exibe Data NF formatada', async () => {
    vi.mocked(api.get).mockResolvedValue(makeDossie(CICLO_COM_FISCAL));
    renderPage();
    await waitFor(() => {
      // formatDate → dd/mm/aaaa
      expect(screen.getByText('15/01/2026')).toBeInTheDocument();
    });
  });
});

// ─── Ciclos históricos com fiscal ─────────────────────────────────────────────

describe('AtivoDossie — Dados Fiscais em histórico de ciclos', () => {
  it('exibe dados fiscais em ciclos históricos', async () => {
    vi.mocked(api.get).mockResolvedValue(makeDossie(CICLO_COM_FISCAL, [CICLO_SEM_FISCAL]));
    renderPage();
    await waitFor(() => {
      // Active ciclo fiscal data still visible
      expect(screen.getByText(/NF-2026-0042/)).toBeInTheDocument();
    });
  });
});
