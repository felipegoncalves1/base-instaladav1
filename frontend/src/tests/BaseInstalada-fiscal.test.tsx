import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { BaseInstalada } from '../pages/BaseInstalada';

// ─── Mocks ────────────────────────────────────────────────────────────────────

vi.mock('../context/AuthContext', () => ({
  useAuth: () => ({
    activeBU: { business_unit_id: 1, business_unit_name: 'BU Teste', business_unit_code: 'TST', role_id: 1, role_name: 'Administrador' },
    permissions: [
      { module_name: 'base_instalada', can_read: true, can_create: true, can_update: true, can_delete: true },
      { module_name: 'ativos', can_read: true, can_create: false, can_update: false, can_delete: false },
      { module_name: 'clientes', can_read: true, can_create: false, can_update: false, can_delete: false },
      { module_name: 'projetos', can_read: true, can_create: false, can_update: false, can_delete: false },
    ],
  }),
}));

const MOCK_CICLO_FISCAL = {
  id: 1, business_unit_id: 1, ciclo_codigo: 'BI-2026-000001',
  ativo_id: 10, cliente_id: 20, projeto_id: 30, contrato_id: 40,
  id_pricing: null, numero_serial_logico: null, status: 'ATIVO',
  status_operacional: null, situacao: 'ATIVO', monitoramento: 'SIM',
  motivo_monitoramento: 'UBS', nf_saida: 'NF-2026-001', xml_nf: null, nf_devolucao: null,
  troca_tecnica: 'NAO', ciclo_substituto_id: null, observacao: null,
  localizacao: 'Datacenter SP', valor_amortizacao: null, parcela_total: null,
  parcela_atual: null, saldo_residual: null, data_inicio: '2026-01-01',
  data_fim: null, created_at: '2026-01-01T00:00:00Z', updated_at: '2026-01-01T00:00:00Z',
  cliente_razao_social: 'Cliente ABC SA',
  codigo_projeto: 'PJ-001', projeto_nome: 'Implantação Rede SP',
  numero_contrato: 'CTR-2026-001', tipo_contrato: 'CONTRATO',
  // fiscal fields
  nf_saida_serie: '1',
  filial_saida_id: 5,
  filial_saida_codigo: 'SP01',
  filial_saida_nome: 'Filial São Paulo',
  data_nf_saida: '2026-01-15',
  chave_acesso_nf_saida: '44444444444444444444444444444444444444444444',
  observacao_fiscal: 'Obs fiscal de teste',
  total_anexos: 2,
  historico: [],
};

const MOCK_GRUPO = {
  ativo_id: 10, descricao: 'Switch Cisco 2960', numero_serie: 'SN-ABC-001', patrimonio: 'PAT-001',
  status_ativo: 'ATIVO', tipo_ativo: 'Switch', fabricante: 'Cisco', modelo: 'Catalyst 2960',
  total_ciclos: 1, status_atual: 'ATIVO', projeto_id_atual: 30,
  projeto_codigo_atual: 'PJ-001', projeto_nome_atual: 'Implantação Rede SP',
  ciclos: [MOCK_CICLO_FISCAL],
};

vi.mock('../services/baseInstaladaService', () => ({
  baseInstaladaService: {
    listPorAtivo: vi.fn(), list: vi.fn(), getById: vi.fn(),
    create: vi.fn(), update: vi.fn(), encerrar: vi.fn(), delete: vi.fn(), getTimeline: vi.fn(),
    getDanfe: vi.fn(), parseNfe: vi.fn().mockResolvedValue({ data: { success: true, data: {} } }),
  },
}));

vi.mock('../services/contratosService', () => ({
  contratosService: {
    list: vi.fn().mockResolvedValue({ data: { data: { data: [], total: 0 } } }),
    getById: vi.fn(), create: vi.fn(), update: vi.fn(), delete: vi.fn(),
  },
}));

vi.mock('../services/ativosService', () => ({
  ativosService: {
    list: vi.fn().mockResolvedValue({ data: { data: { data: [
      { id: 10, descricao: 'Switch Cisco 2960', numero_serie: 'SN-ABC-001', patrimonio: 'PAT-001', status: 'ATIVO' },
    ], total: 1 } } }),
    getById: vi.fn(), create: vi.fn(), update: vi.fn(), delete: vi.fn(),
  },
}));

vi.mock('../services/clientesService', () => ({
  clientesService: {
    list: vi.fn().mockResolvedValue({ data: { data: { data: [
      { id: 20, razao_social: 'Cliente ABC SA', cnpj: '12345678000190', status: 'ATIVO' },
    ], total: 1 } } }),
    getById: vi.fn(), create: vi.fn(), update: vi.fn(), delete: vi.fn(),
    listProjetos: vi.fn().mockResolvedValue({ data: { data: [] } }),
    listContratos: vi.fn().mockResolvedValue({ data: { data: [] } }),
  },
}));

vi.mock('../services/projetosService', () => ({
  projetosService: {
    list: vi.fn().mockResolvedValue({ data: { data: { data: [], total: 0 } } }),
    getById: vi.fn(), create: vi.fn(), update: vi.fn(), delete: vi.fn(),
  },
}));

vi.mock('../services/api', () => ({
  default: { get: vi.fn().mockResolvedValue({ data: { data: [] } }), post: vi.fn(), put: vi.fn(), delete: vi.fn() },
}));

import { baseInstaladaService } from '../services/baseInstaladaService';

function renderPage() {
  return render(<MemoryRouter><BaseInstalada /></MemoryRouter>);
}

// Select the ativo card so the right-panel "Novo Ciclo" button becomes available
async function renderAndSelectAtivo() {
  renderPage();
  await waitFor(() => expect(screen.getByText('Switch Cisco 2960')).toBeInTheDocument());
  const card = screen.getByText('Switch Cisco 2960').closest('button')!;
  fireEvent.click(card);
  await waitFor(() => expect(screen.getByRole('button', { name: /novo ciclo/i })).toBeInTheDocument());
}

// ─── Setup ────────────────────────────────────────────────────────────────────

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(baseInstaladaService.listPorAtivo).mockResolvedValue({
    data: { success: true, data: { data: [MOCK_GRUPO], total: 1, page: 1, pageSize: 15 } },
  } as any);
  vi.mocked(baseInstaladaService.list).mockResolvedValue({ data: { data: { data: [], total: 0 } } } as any);
  vi.mocked(baseInstaladaService.getById).mockResolvedValue({ data: { success: true, data: MOCK_CICLO_FISCAL } } as any);
  vi.mocked(baseInstaladaService.update).mockResolvedValue({ data: { success: true } } as any);
  vi.mocked(baseInstaladaService.getTimeline).mockResolvedValue({ data: { success: true, data: { ciclo: {}, timeline: [], resumo: { duracao_total: null, situacao: 'ATIVO', duracao_por_status: [] } } } } as any);
});

// ─── Seção Dados Fiscais no formulário ────────────────────────────────────────

describe('BaseInstalada — Dados Fiscais na criação de ciclo', () => {
  it('exibe seção NF de Envio ao Cliente no formulário ao criar ciclo', async () => {
    await renderAndSelectAtivo();
    fireEvent.click(screen.getByRole('button', { name: /novo ciclo/i }));
    await waitFor(() => {
      expect(screen.getByText('NF de Envio ao Cliente')).toBeInTheDocument();
    });
  });

  it('exibe campo Número da NF no formulário', async () => {
    await renderAndSelectAtivo();
    fireEvent.click(screen.getByRole('button', { name: /novo ciclo/i }));
    await waitFor(() => {
      expect(screen.getByText('Número da NF')).toBeInTheDocument();
    });
  });

  it('exibe campo XML da NF de Envio no formulário', async () => {
    await renderAndSelectAtivo();
    fireEvent.click(screen.getByRole('button', { name: /novo ciclo/i }));
    await waitFor(() => {
      expect(screen.getByText(/XML da NF de Envio/i)).toBeInTheDocument();
    });
  });

  it('exibe mensagem informativa sobre anexos em novo ciclo', async () => {
    await renderAndSelectAtivo();
    fireEvent.click(screen.getByRole('button', { name: /novo ciclo/i }));
    await waitFor(() => {
      expect(screen.getByText(/após criar o ciclo/i)).toBeInTheDocument();
    });
  });

  it('textarea XML tem placeholder com instrução de cole o XML', async () => {
    await renderAndSelectAtivo();
    fireEvent.click(screen.getByRole('button', { name: /novo ciclo/i }));
    await waitFor(() => {
      const xmlArea = screen.getByPlaceholderText(/cole aqui o xml da nf-e/i);
      expect(xmlArea).toBeInTheDocument();
    });
  });

  it('textarea XML usa fonte mono para exibir o XML', async () => {
    await renderAndSelectAtivo();
    fireEvent.click(screen.getByRole('button', { name: /novo ciclo/i }));
    await waitFor(() => {
      const xmlArea = screen.getByPlaceholderText(/cole aqui o xml da nf-e/i);
      expect(xmlArea.className).toContain('font-mono');
    });
  });
});

// ─── Filial de Saída como SearchableSelect ────────────────────────────────────

describe('BaseInstalada — Filial de Saída como SearchableSelect', () => {
  it('exibe seletor de Filial de Saída no formulário', async () => {
    await renderAndSelectAtivo();
    fireEvent.click(screen.getByRole('button', { name: /novo ciclo/i }));
    await waitFor(() => {
      expect(screen.getByText('Filial de Saída')).toBeInTheDocument();
    });
  });

  it('placeholder padrão do seletor é "— Nenhuma —"', async () => {
    await renderAndSelectAtivo();
    fireEvent.click(screen.getByRole('button', { name: /novo ciclo/i }));
    await waitFor(() => {
      expect(screen.getByText('— Nenhuma —')).toBeInTheDocument();
    });
  });
});
