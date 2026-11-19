import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { BaseInstalada } from '../pages/BaseInstalada';

// ─── Mocks ────────────────────────────────────────────────────────────────────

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
      { module_name: 'base_instalada', can_read: true, can_create: true, can_update: true, can_delete: true },
      { module_name: 'ativos', can_read: true, can_create: false, can_update: false, can_delete: false },
      { module_name: 'clientes', can_read: true, can_create: false, can_update: false, can_delete: false },
      { module_name: 'projetos', can_read: true, can_create: false, can_update: false, can_delete: false },
    ],
  }),
}));

const MOCK_CICLO = {
  id: 1, business_unit_id: 1, ciclo_codigo: 'BI-2026-000001',
  ativo_id: 10, cliente_id: 20, projeto_id: 30, contrato_id: 40,
  id_pricing: null, numero_serial_logico: null, status: 'ATIVO',
  status_operacional: null, situacao: 'ATIVO', monitoramento: 'SIM',
  motivo_monitoramento: null, nf_saida: null, xml_nf: null, nf_devolucao: null,
  troca_tecnica: 'NAO', ciclo_substituto_id: null, observacao: null,
  localizacao: 'Datacenter SP', valor_amortizacao: null, parcela_total: null,
  parcela_atual: null, saldo_residual: null, data_inicio: '2026-01-01',
  data_fim: null, created_at: '2026-01-01T00:00:00Z', updated_at: '2026-01-01T00:00:00Z',
  cliente_razao_social: 'Cliente ABC SA',
  codigo_projeto: 'PJ-001', projeto_nome: 'Implantação Rede SP',
  numero_contrato: 'CTR-2026-001', tipo_contrato: 'CONTRATO',
};

const MOCK_GRUPO = {
  ativo_id: 10,
  descricao: 'Switch Cisco 2960',
  numero_serie: 'SN-ABC-001',
  patrimonio: 'PAT-001',
  status_ativo: 'ATIVO',
  tipo_ativo: 'Switch',
  fabricante: 'Cisco',
  modelo: 'Catalyst 2960',
  total_ciclos: 1,
  status_atual: 'ATIVO',
  projeto_id_atual: 30,
  projeto_codigo_atual: 'PJ-001',
  projeto_nome_atual: 'Implantação Rede SP',
  ciclos: [MOCK_CICLO],
};

vi.mock('../services/baseInstaladaService', () => ({
  baseInstaladaService: {
    listPorAtivo: vi.fn(),
    list: vi.fn(),
    getById: vi.fn(),
    create: vi.fn(),
    update: vi.fn(),
    encerrar: vi.fn(),
    delete: vi.fn(),
    getTimeline: vi.fn(),
  },
}));

vi.mock('../services/contratosService', () => ({
  contratosService: {
    list: vi.fn().mockResolvedValue({
      data: { data: { data: [
        { id: 40, projeto_id: 30, numero_contrato: 'CTR-2026-001', tipo: 'CONTRATO', status: 'ATIVO' },
      ], total: 1 } },
    }),
    getById: vi.fn(), create: vi.fn(), update: vi.fn(), delete: vi.fn(),
  },
}));

vi.mock('../services/ativosService', () => ({
  ativosService: {
    list: vi.fn().mockResolvedValue({
      data: { data: { data: [
        { id: 10, descricao: 'Switch Cisco 2960', numero_serie: 'SN-ABC-001', patrimonio: 'PAT-001', status: 'ATIVO' },
      ], total: 1 } },
    }),
    getById: vi.fn(), create: vi.fn(), update: vi.fn(), delete: vi.fn(),
  },
}));

vi.mock('../services/clientesService', () => ({
  clientesService: {
    list: vi.fn().mockResolvedValue({
      data: { data: { data: [
        { id: 20, razao_social: 'Cliente ABC SA', cnpj: '12345678000190', status: 'ATIVO' },
      ], total: 1 } },
    }),
    getById: vi.fn(), create: vi.fn(), update: vi.fn(), delete: vi.fn(),
    listProjetos: vi.fn().mockResolvedValue({
      data: { data: [{ projeto_id: 30, codigo_projeto: 'PJ-001', nome_projeto: 'Implantação Rede SP', projeto_status: 'ATIVO' }] },
    }),
    listContratos: vi.fn().mockResolvedValue({
      data: { data: [{ contrato_id: 40, numero_contrato: 'CTR-2026-001', tipo: 'CONTRATO', contrato_status: 'ATIVO', projeto_id: 30 }] },
    }),
  },
}));

vi.mock('../services/projetosService', () => ({
  projetosService: {
    list: vi.fn().mockResolvedValue({
      data: { data: { data: [
        { id: 30, codigo_projeto: 'PJ-001', nome_projeto: 'Implantação Rede SP', status: 'ATIVO' },
      ], total: 1 } },
    }),
    getById: vi.fn(), create: vi.fn(), update: vi.fn(), delete: vi.fn(),
  },
}));

vi.mock('../services/api', () => ({
  default: { get: vi.fn(), post: vi.fn(), put: vi.fn(), delete: vi.fn() },
}));

import { baseInstaladaService } from '../services/baseInstaladaService';
import api from '../services/api';

// ─── Helpers ──────────────────────────────────────────────────────────────────

function renderPage() {
  return render(<MemoryRouter><BaseInstalada /></MemoryRouter>);
}

// Renders the page and selects the ativo card in the left panel
async function renderAndSelectAtivo() {
  renderPage();
  await waitFor(() => expect(screen.getByText('Switch Cisco 2960')).toBeInTheDocument());
  const card = screen.getByText('Switch Cisco 2960').closest('button')!;
  fireEvent.click(card);
  await waitFor(() => expect(screen.getByRole('heading', { level: 2, name: 'Switch Cisco 2960' })).toBeInTheDocument());
}

// Renders, selects ativo, and opens the Ciclos tab
async function renderSelectAtivoAndOpenCiclosTab() {
  await renderAndSelectAtivo();
  fireEvent.click(screen.getByText('Ciclos (1)'));
  await waitFor(() => expect(screen.getByText('BI-2026-000001')).toBeInTheDocument());
}

// ─── Setup mock ───────────────────────────────────────────────────────────────

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(baseInstaladaService.listPorAtivo).mockResolvedValue({
    data: { success: true, data: { data: [MOCK_GRUPO], total: 1, page: 1, pageSize: 15 } },
  } as any);
  vi.mocked(baseInstaladaService.list).mockResolvedValue({ data: { data: { data: [], total: 0 } } } as any);
  vi.mocked(baseInstaladaService.getTimeline).mockResolvedValue({
    data: {
      success: true,
      data: {
        ciclo: { id: 1, ciclo_codigo: 'BI-2026-000001', status_atual: 'ATIVO', situacao: 'ATIVO', data_inicio: '2026-01-01', data_fim: null },
        timeline: [
          { id: 'evt-1', tipo: 'CRIACAO', titulo: 'Ciclo criado', descricao: 'Ciclo criado com status PENDENTE', data_hora: '2026-01-01T08:20:00Z', usuario: 'Felipe', status_anterior: null, status_novo: 'PENDENTE', duracao_status_anterior: null, metadados: {} },
          { id: 'evt-2', tipo: 'ALTERACAO_STATUS', titulo: 'Status alterado', descricao: 'PENDENTE → ATIVO', data_hora: '2026-01-03T14:10:00Z', usuario: 'Analista', status_anterior: 'PENDENTE', status_novo: 'ATIVO', duracao_status_anterior: { dias: 2, horas: 5, minutos: 50, texto: '2 dias 5h 50min' }, metadados: {} },
        ],
        resumo: {
          duracao_total: { dias: 5, horas: 0, minutos: 0, texto: '5 dias' },
          situacao: 'ATIVO',
          duracao_por_status: [
            { status: 'PENDENTE', duracao: { dias: 2, horas: 5, minutos: 50, texto: '2 dias 5h 50min' }, em_aberto: false },
            { status: 'ATIVO', duracao: { dias: 3, horas: 0, minutos: 0, texto: '3 dias' }, em_aberto: true },
          ],
          periodos_status: [
            { status: 'PENDENTE', inicio: '2026-01-01T08:20:00Z', fim: '2026-01-03T14:10:00Z', vigente: false, inicio_formatado: '01/01/2026 08:20', fim_formatado: '03/01/2026 14:10' },
            { status: 'ATIVO', inicio: '2026-01-03T14:10:00Z', fim: null, vigente: true, inicio_formatado: '03/01/2026 14:10', fim_formatado: 'Vigente' },
          ],
        },
      },
    },
  } as any);
  vi.mocked(baseInstaladaService.getById).mockResolvedValue({
    data: {
      success: true,
      data: {
        ...MOCK_CICLO,
        ativo_descricao: 'Switch Cisco 2960',
        numero_serie: 'SN-ABC-001',
        patrimonio: 'PAT-001',
        historico: [
          { id: 10, action: 'criacao_ciclo', result: 'SUCCESS', data_hora: '2026-01-01T00:00:00Z', usuario: 'Admin', old_values: null, new_values: null },
        ],
      },
    },
  } as any);
  vi.mocked(baseInstaladaService.create).mockResolvedValue({ data: { success: true, data: { id: 2, ciclo_codigo: 'BI-2026-000002' } } } as any);
  vi.mocked(baseInstaladaService.update).mockResolvedValue({ data: { success: true } } as any);
  vi.mocked(baseInstaladaService.encerrar).mockResolvedValue({ data: { success: true } } as any);
  vi.mocked(baseInstaladaService.delete).mockResolvedValue({ data: { success: true } } as any);
  vi.mocked(api.get).mockResolvedValue({ data: { data: [] } });
});

// ─── Layout mestre-detalhe ───────────────────────────────────────────────────

describe('BaseInstalada - Layout mestre-detalhe', () => {
  it('renderiza título Base Instalada', () => {
    renderPage();
    expect(screen.getByText('Base Instalada')).toBeInTheDocument();
  });

  it('exibe lista de ativos no painel esquerdo', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('Switch Cisco 2960')).toBeInTheDocument();
    });
  });

  it('exibe estado vazio no painel direito antes de selecionar ativo', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Switch Cisco 2960')).toBeInTheDocument());
    expect(screen.getByText('Selecione um ativo')).toBeInTheDocument();
  });

  it('exibe contagem de ativos encontrados', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText(/1 ativo encontrado/i)).toBeInTheDocument();
    });
  });

  it('exibe badge de status do ativo no card (cicloStatusLabel)', async () => {
    renderPage();
    await waitFor(() => {
      // cicloStatusLabel('ATIVO') = 'Ativo'
      expect(screen.getAllByText('Ativo').length).toBeGreaterThan(0);
    });
  });

  it('exibe código do projeto do ativo no card', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('PJ-001')).toBeInTheDocument();
    });
  });
});

// ─── Seleção de ativo e painel direito ───────────────────────────────────────

describe('BaseInstalada - Seleção de ativo', () => {
  it('painel direito exibe nome do ativo ao selecionar card', async () => {
    await renderAndSelectAtivo();
    expect(screen.getByRole('heading', { level: 2, name: 'Switch Cisco 2960' })).toBeInTheDocument();
  });

  it('painel direito exibe tabs Visão Geral, Ciclos, Histórico, Documentos, Financeiro', async () => {
    await renderAndSelectAtivo();
    expect(screen.getByText('Visão Geral')).toBeInTheDocument();
    expect(screen.getByText('Ciclos (1)')).toBeInTheDocument();
    expect(screen.getByText('Histórico')).toBeInTheDocument();
    expect(screen.getByText('Documentos')).toBeInTheDocument();
    expect(screen.getByText('Financeiro')).toBeInTheDocument();
  });

  it('painel direito exibe KPI de ciclos', async () => {
    await renderAndSelectAtivo();
    // KPI card shows total_ciclos = 1
    const ciclosKpi = document.querySelector('[class*="rounded-xl"]');
    expect(ciclosKpi).toBeTruthy();
  });

  it('painel direito exibe código do projeto ativo', async () => {
    await renderAndSelectAtivo();
    const pjCodes = screen.getAllByText('PJ-001');
    expect(pjCodes.length).toBeGreaterThan(0);
  });

  it('estado vazio desaparece após selecionar ativo', async () => {
    await renderAndSelectAtivo();
    expect(screen.queryByText('Selecione um ativo')).not.toBeInTheDocument();
  });

  it('painel direito exibe status badge do ciclo ativo', async () => {
    await renderAndSelectAtivo();
    const ativoBadges = screen.getAllByText('Ativo');
    expect(ativoBadges.length).toBeGreaterThan(1); // card + detail header
  });
});

// ─── Tab Ciclos ───────────────────────────────────────────────────────────────

describe('BaseInstalada - Tab Ciclos', () => {
  it('exibe código do ciclo na tab Ciclos', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    expect(screen.getByText('BI-2026-000001')).toBeInTheDocument();
  });

  it('exibe cliente na tab Ciclos', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    const matches = screen.getAllByText('Cliente ABC SA');
    expect(matches.length).toBeGreaterThan(0);
  });

  it('exibe código do projeto na tab Ciclos', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    const pjElements = screen.getAllByText('PJ-001');
    expect(pjElements.length).toBeGreaterThan(0);
  });

  it('exibe status Ativo no ciclo da tab Ciclos', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    const badges = screen.getAllByText('Ativo');
    expect(badges.length).toBeGreaterThan(0);
  });

  it('exibe botão Editar quando situacao = ATIVO', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    expect(screen.getByTitle('Editar')).toBeInTheDocument();
  });

  it('exibe botão Encerrar ciclo quando situacao = ATIVO', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    expect(screen.getByTitle('Encerrar ciclo')).toBeInTheDocument();
  });

  it('exibe botão Cancelar ciclo quando situacao = ATIVO', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    expect(screen.getByTitle('Cancelar ciclo')).toBeInTheDocument();
  });

  it('exibe botão Ver histórico em cada ciclo', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    expect(screen.getByTitle('Ver histórico')).toBeInTheDocument();
  });

  it('trocar de tab para Visão Geral oculta código do ciclo', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByText('Visão Geral'));
    await waitFor(() => {
      expect(screen.queryByText('BI-2026-000001')).not.toBeInTheDocument();
    });
  });
});

// ─── Permissões e ações ───────────────────────────────────────────────────────

describe('BaseInstalada - Permissões e ações', () => {
  it('exibe botão Novo no painel esquerdo quando can_create é true', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Switch Cisco 2960')).toBeInTheDocument());
    expect(screen.getByTitle('Novo Ciclo')).toBeInTheDocument();
  });

  it('botão Novo do painel esquerdo tem title="Novo Ciclo"', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Switch Cisco 2960')).toBeInTheDocument());
    const btn = screen.getByTitle('Novo Ciclo');
    expect(btn.textContent).toContain('Novo');
  });

  it('exibe botão Novo Ciclo no painel direito após selecionar ativo', async () => {
    await renderAndSelectAtivo();
    expect(screen.getByRole('button', { name: /novo ciclo/i })).toBeInTheDocument();
  });
});

// ─── Formulário de criação ────────────────────────────────────────────────────

describe('BaseInstalada - Formulário de criação', () => {
  it('abre formulário ao clicar em Novo Ciclo (painel esquerdo)', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByTitle('Novo Ciclo')).toBeInTheDocument());
    fireEvent.click(screen.getByTitle('Novo Ciclo'));
    await waitFor(() => {
      expect(screen.getByText('Novo Ciclo da Base Instalada')).toBeInTheDocument();
    });
  });

  it('abre formulário ao clicar em Novo Ciclo no painel direito', async () => {
    await renderAndSelectAtivo();
    fireEvent.click(screen.getByRole('button', { name: /novo ciclo/i }));
    await waitFor(() => {
      expect(screen.getByText('Novo Ciclo da Base Instalada')).toBeInTheDocument();
    });
  });

  it('valida ativo obrigatório ao salvar', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByTitle('Novo Ciclo')).toBeInTheDocument());
    fireEvent.click(screen.getByTitle('Novo Ciclo'));
    await waitFor(() => expect(screen.getByText('Novo Ciclo da Base Instalada')).toBeInTheDocument());
    fireEvent.click(screen.getByRole('button', { name: /^salvar$/i }));
    await waitFor(() => {
      expect(screen.getByText('Ativo é obrigatório.')).toBeInTheDocument();
    });
  });

  it('salva ciclo chamando a API de criação', async () => {
    const { baseInstaladaService } = await import('../services/baseInstaladaService');
    renderPage();
    await waitFor(() => expect(screen.getByTitle('Novo Ciclo')).toBeInTheDocument());
    fireEvent.click(screen.getByTitle('Novo Ciclo'));
    await waitFor(() => expect(screen.getByText('Novo Ciclo da Base Instalada')).toBeInTheDocument());

    fireEvent.click(screen.getByRole('button', { name: /selecione um ativo/i }));
    // SearchableSelect option has accessible name "Switch Cisco 2960 — SN: SN-ABC-001 — Pat: PAT-001"
    await waitFor(() => fireEvent.click(screen.getByRole('button', { name: 'Switch Cisco 2960 — SN: SN-ABC-001 — Pat: PAT-001' })));

    const monitoramentoSel = screen.getAllByRole('combobox').find(s => {
      const el = s as HTMLSelectElement;
      return Array.from(el.options).some(o => o.value === 'SIM' && o.text === 'SIM') &&
             Array.from(el.options).some(o => o.value === 'NAO');
    });
    if (monitoramentoSel) fireEvent.change(monitoramentoSel, { target: { value: 'SIM' } });

    fireEvent.click(screen.getByRole('button', { name: /^salvar$/i }));
    await waitFor(() => { expect(baseInstaladaService.create).toHaveBeenCalled(); });
  });

  it('exibe campo motivo quando monitoramento = NAO', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByTitle('Novo Ciclo')).toBeInTheDocument());
    fireEvent.click(screen.getByTitle('Novo Ciclo'));
    await waitFor(() => expect(screen.getByText('Novo Ciclo da Base Instalada')).toBeInTheDocument());
    expect(screen.getAllByText(/Motivo/i).length).toBeGreaterThan(0);
  });

  it('carrega combo de clientes no formulário', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByTitle('Novo Ciclo')).toBeInTheDocument());
    fireEvent.click(screen.getByTitle('Novo Ciclo'));
    await waitFor(() => expect(screen.getByText('Novo Ciclo da Base Instalada')).toBeInTheDocument());
    fireEvent.click(screen.getByRole('button', { name: 'Selecione um cliente' }));
    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Cliente ABC SA' })).toBeInTheDocument();
    });
  });
});

// ─── Encerramento ─────────────────────────────────────────────────────────────

describe('BaseInstalada - Encerramento', () => {
  it('abre modal de encerramento ao clicar Encerrar ciclo na tab Ciclos', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByTitle('Encerrar ciclo'));
    await waitFor(() => {
      expect(screen.getByRole('heading', { name: 'Encerrar Ciclo' })).toBeInTheDocument();
    });
  });

  it('valida motivo obrigatório no encerramento', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByTitle('Encerrar ciclo'));
    await waitFor(() => expect(screen.getByRole('heading', { name: 'Encerrar Ciclo' })).toBeInTheDocument());
    const encerrarBtn = screen.getAllByRole('button').find(b => b.textContent?.includes('Encerrar Ciclo'));
    if (encerrarBtn) fireEvent.click(encerrarBtn);
    await waitFor(() => {
      expect(screen.getByText('Motivo de encerramento é obrigatório.')).toBeInTheDocument();
    });
  });

  it('exibe campo NF Devolução quando statusFinal = DEVOLVIDO', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByTitle('Encerrar ciclo'));
    await waitFor(() => expect(screen.getByRole('heading', { name: 'Encerrar Ciclo' })).toBeInTheDocument());
    expect(screen.getByText('NF Devolução')).toBeInTheDocument();
  });

  it('encerra ciclo chamando API encerrar', async () => {
    const { baseInstaladaService } = await import('../services/baseInstaladaService');
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByTitle('Encerrar ciclo'));
    await waitFor(() => expect(screen.getByRole('heading', { name: 'Encerrar Ciclo' })).toBeInTheDocument());
    const motivoTextarea = screen.getAllByRole('textbox').find(t =>
      (t as HTMLTextAreaElement).placeholder?.includes('motivo')
    );
    if (motivoTextarea) fireEvent.change(motivoTextarea, { target: { value: 'Contrato expirado' } });
    const encerrarBtn = screen.getAllByRole('button').find(b => b.textContent?.includes('Encerrar Ciclo'));
    if (encerrarBtn) fireEvent.click(encerrarBtn);
    await waitFor(() => {
      expect(baseInstaladaService.encerrar).toHaveBeenCalledWith(1, expect.objectContaining({ statusFinal: 'DEVOLVIDO' }));
    });
  });
});

// ─── Cancelamento ─────────────────────────────────────────────────────────────

describe('BaseInstalada - Cancelamento', () => {
  it('exibe diálogo de confirmação ao clicar Cancelar ciclo na tab Ciclos', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByTitle('Cancelar ciclo'));
    await waitFor(() => {
      expect(screen.getByText(/deseja cancelar/i)).toBeInTheDocument();
    });
  });

  it('cancela ciclo ao confirmar', async () => {
    const { baseInstaladaService } = await import('../services/baseInstaladaService');
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByTitle('Cancelar ciclo'));
    await waitFor(() => expect(screen.getByText(/deseja cancelar/i)).toBeInTheDocument());
    fireEvent.click(screen.getByRole('button', { name: /confirmar/i }));
    await waitFor(() => { expect(baseInstaladaService.delete).toHaveBeenCalledWith(1); });
  });
});

// ─── Localidade e Troca Técnica no formulário (P2-C0) ─────────────────────────

describe('BaseInstalada — Localidade no formulário (P2-C0)', () => {
  async function openNewCicloForm() {
    renderPage();
    await waitFor(() => expect(screen.getByTitle('Novo Ciclo')).toBeInTheDocument());
    fireEvent.click(screen.getByTitle('Novo Ciclo'));
    await waitFor(() => expect(screen.getByText('Novo Ciclo da Base Instalada')).toBeInTheDocument());
  }

  it('exibe campo Localidade no formulário', async () => {
    await openNewCicloForm();
    expect(screen.getByText('Localidade')).toBeInTheDocument();
  });

  it('campo Localidade fica desabilitado sem cliente selecionado', async () => {
    await openNewCicloForm();
    const localidadeLabel = screen.getByText('Localidade');
    const localidadeBtn = localidadeLabel.closest('div')?.querySelector('button');
    expect(localidadeBtn).toBeDisabled();
  });

  it('NÃO exibe campo texto Localização no formulário', async () => {
    await openNewCicloForm();
    const localizacaoInputs = document.querySelectorAll('input[placeholder*="localiza" i], input[name="localizacao"]');
    expect(localizacaoInputs).toHaveLength(0);
    expect(screen.queryByText('Localização')).not.toBeInTheDocument();
  });

  it('exibe campo Troca Técnica? no formulário', async () => {
    await openNewCicloForm();
    expect(screen.getByText('Troca Técnica?')).toBeInTheDocument();
  });

  it('valor padrão de Troca Técnica é Não (NAO)', async () => {
    await openNewCicloForm();
    const trocaTecSelect = screen.getAllByRole('combobox').find(s => {
      const opts = Array.from((s as HTMLSelectElement).options).map(o => o.text);
      return opts.includes('Não') && opts.includes('Sim');
    });
    expect(trocaTecSelect).toBeTruthy();
    expect((trocaTecSelect as HTMLSelectElement).value).toBe('NAO');
  });

  it('ao selecionar SIM em Troca Técnica exibe campo de busca de ciclo substituído', async () => {
    await openNewCicloForm();
    const trocaTecSelect = screen.getAllByRole('combobox').find(s => {
      const opts = Array.from((s as HTMLSelectElement).options).map(o => o.text);
      return opts.includes('Não') && opts.includes('Sim');
    }) as HTMLSelectElement;
    fireEvent.change(trocaTecSelect, { target: { value: 'SIM' } });
    await waitFor(() => {
      expect(screen.getByText('Equipamento / Ciclo Substituído *')).toBeInTheDocument();
    });
  });

  it('filtro de status possui chip Pendente', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Switch Cisco 2960')).toBeInTheDocument());
    expect(screen.getByRole('button', { name: 'Pendente' })).toBeInTheDocument();
  });
});

// ─── Detalhe ──────────────────────────────────────────────────────────────────

describe('BaseInstalada - Detalhe', () => {
  it('abre modal de detalhe ao clicar no código do ciclo na tab Ciclos', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByText('BI-2026-000001'));
    await waitFor(() => {
      expect(screen.getByText('Detalhe do Ciclo')).toBeInTheDocument();
    });
  });

  it('exibe seção de histórico quando retornado pelo getById', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByText('BI-2026-000001'));
    await waitFor(() => expect(screen.getByText('Detalhe do Ciclo')).toBeInTheDocument());
    await waitFor(() => {
      // "Histórico" appears both as a tab button and as a section heading in the detail drawer
      expect(screen.getAllByText('Histórico').length).toBeGreaterThan(1);
    });
  });
});

// ─── Filtro projetos por cliente ──────────────────────────────────────────────

describe('BaseInstalada - Filtro projetos por cliente', () => {
  it('chama listProjetos ao selecionar cliente no formulário', async () => {
    const { clientesService } = await import('../services/clientesService');
    renderPage();
    await waitFor(() => expect(screen.getByTitle('Novo Ciclo')).toBeInTheDocument());
    fireEvent.click(screen.getByTitle('Novo Ciclo'));
    await waitFor(() => expect(screen.getByText('Novo Ciclo da Base Instalada')).toBeInTheDocument());
    fireEvent.click(screen.getByRole('button', { name: 'Selecione um cliente' }));
    await waitFor(() => fireEvent.click(screen.getByRole('button', { name: 'Cliente ABC SA' })));
    await waitFor(() => { expect(clientesService.listProjetos).toHaveBeenCalledWith(20); });
  });

  it('exibe mensagem quando não há projetos vinculados ao cliente', async () => {
    const { clientesService } = await import('../services/clientesService');
    vi.mocked(clientesService.listProjetos).mockResolvedValueOnce({ data: { data: [] } } as any);
    renderPage();
    await waitFor(() => expect(screen.getByTitle('Novo Ciclo')).toBeInTheDocument());
    fireEvent.click(screen.getByTitle('Novo Ciclo'));
    await waitFor(() => expect(screen.getByText('Novo Ciclo da Base Instalada')).toBeInTheDocument());
    fireEvent.click(screen.getByRole('button', { name: 'Selecione um cliente' }));
    await waitFor(() => fireEvent.click(screen.getByRole('button', { name: 'Cliente ABC SA' })));
    await waitFor(() => { expect(screen.getByText(/nenhum projeto vinculado/i)).toBeInTheDocument(); });
  });

  it('chama listContratos ao selecionar projeto no formulário', async () => {
    const { clientesService } = await import('../services/clientesService');
    renderPage();
    await waitFor(() => expect(screen.getByTitle('Novo Ciclo')).toBeInTheDocument());
    fireEvent.click(screen.getByTitle('Novo Ciclo'));
    await waitFor(() => expect(screen.getByText('Novo Ciclo da Base Instalada')).toBeInTheDocument());
    fireEvent.click(screen.getByRole('button', { name: 'Selecione um cliente' }));
    await waitFor(() => fireEvent.click(screen.getByRole('button', { name: 'Cliente ABC SA' })));
    await waitFor(() => expect(clientesService.listProjetos).toHaveBeenCalled());
    let projetoBtn: HTMLElement | undefined;
    await waitFor(() => {
      const btns = screen.getAllByRole('button', { name: 'Selecione' });
      projetoBtn = btns.find(b => !b.hasAttribute('disabled'));
      expect(projetoBtn).toBeTruthy();
    });
    fireEvent.click(projetoBtn!);
    // SearchableSelect option shows "PJ-001 — Implantação Rede SP"
    await waitFor(() => fireEvent.click(screen.getByRole('button', { name: /PJ-001 — Implantação Rede SP/ })));
    await waitFor(() => { expect(clientesService.listContratos).toHaveBeenCalledWith(20, 30); });
  });
});

// ─── API call ─────────────────────────────────────────────────────────────────

describe('BaseInstalada - Integração API', () => {
  it('chama listPorAtivo ao montar o componente', async () => {
    renderPage();
    await waitFor(() => { expect(baseInstaladaService.listPorAtivo).toHaveBeenCalled(); });
  });
});

// ─── Timeline ─────────────────────────────────────────────────────────────────

describe('BaseInstalada - Timeline', () => {
  async function renderWithTimeline() {
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByTitle('Ver histórico'));
    return screen.getByTitle('Ocultar histórico');
  }

  it('botão de timeline aparece em cada ciclo da tab Ciclos', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    expect(screen.getByTitle('Ver histórico')).toBeInTheDocument();
  });

  it('clicar no botão chama getTimeline', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByTitle('Ver histórico'));
    await waitFor(() => { expect(baseInstaladaService.getTimeline).toHaveBeenCalledWith(1); });
  });

  it('exibe SkeletonTimelineEntry ao carregar timeline', async () => {
    vi.mocked(baseInstaladaService.getTimeline).mockImplementation(
      () => new Promise(resolve => setTimeout(() => resolve({
        data: { success: true, data: { ciclo: {id:1,ciclo_codigo:'BI-2026-000001',status_atual:'ATIVO',situacao:'ATIVO',data_inicio:'2026-01-01',data_fim:null}, timeline:[], resumo:{duracao_total:null,situacao:'ATIVO',duracao_por_status:[]}, limitacao:'Sem dados' } }
      } as any), 500))
    );
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByTitle('Ver histórico'));
    expect(document.querySelector('[data-skeleton]')).toBeInTheDocument();
  });

  it('exibe histórico de status após carregar', async () => {
    await renderWithTimeline();
    await waitFor(() => {
      const pendentes = screen.getAllByText('PENDENTE');
      expect(pendentes.length).toBeGreaterThan(0);
    });
  });

  it('exibe status PENDENTE e ATIVO no histórico', async () => {
    await renderWithTimeline();
    await waitFor(() => {
      expect(screen.getAllByText('PENDENTE').length).toBeGreaterThan(0);
    });
    expect(screen.getAllByText('ATIVO').length).toBeGreaterThan(0);
  });

  it('exibe duração no histórico de status', async () => {
    await renderWithTimeline();
    await waitFor(() => expect(screen.getAllByText('PENDENTE').length).toBeGreaterThan(0));
    const duracoes = screen.getAllByText(/2 dias/);
    expect(duracoes.length).toBeGreaterThan(0);
  });

  it('exibe seção de histórico de status', async () => {
    await renderWithTimeline();
    await waitFor(() => expect(screen.getAllByText('PENDENTE').length).toBeGreaterThan(0));
    const headings = screen.queryAllByText(/histórico de status/i);
    expect(headings.length).toBeGreaterThan(0);
  });

  it('exibe mensagem de fallback quando não há histórico', async () => {
    vi.mocked(baseInstaladaService.getTimeline).mockResolvedValueOnce({
      data: {
        success: true,
        data: {
          ciclo: { id: 1, ciclo_codigo: 'BI-2026-000001', status_atual: 'ATIVO', situacao: 'ATIVO', data_inicio: null, data_fim: null },
          timeline: [],
          resumo: { duracao_total: null, situacao: 'ATIVO', duracao_por_status: [] },
          limitacao: 'Histórico detalhado ainda não disponível para este ciclo.',
        },
      },
    } as any);
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByTitle('Ver histórico'));
    await waitFor(() => {
      expect(screen.getByText(/histórico detalhado ainda não disponível/i)).toBeInTheDocument();
    });
  });

  it('recolhe timeline ao clicar novamente', async () => {
    await renderWithTimeline();
    await waitFor(() => expect(screen.getAllByText('PENDENTE').length).toBeGreaterThan(0));
    const btn = screen.getByTitle('Ocultar histórico');
    fireEvent.click(btn);
    await waitFor(() => {
      expect(screen.queryByText('Histórico · BI-2026-000001')).not.toBeInTheDocument();
    });
  });

  it('ações do ciclo continuam disponíveis com timeline aberta', async () => {
    await renderWithTimeline();
    await waitFor(() => expect(screen.getAllByText('PENDENTE').length).toBeGreaterThan(0));
    expect(screen.getByTitle('Editar')).toBeInTheDocument();
    expect(screen.getByTitle('Encerrar ciclo')).toBeInTheDocument();
    expect(screen.getByTitle('Cancelar ciclo')).toBeInTheDocument();
  });
});

// ─── Histórico de Status ──────────────────────────────────────────────────────

describe('BaseInstalada - Histórico de Status', () => {
  async function renderWithTimeline() {
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByTitle('Ver histórico'));
    await waitFor(() => expect(screen.getAllByText('PENDENTE').length).toBeGreaterThan(0));
  }

  it('exibe seção Histórico de Status com badges', async () => {
    await renderWithTimeline();
    const headings = screen.queryAllByText(/histórico de status/i);
    expect(headings.length).toBeGreaterThan(0);
  });

  it('exibe label Início para cada período', async () => {
    await renderWithTimeline();
    const incios = screen.getAllByText('Início');
    expect(incios.length).toBeGreaterThan(0);
  });

  it('exibe label Fim para cada período', async () => {
    await renderWithTimeline();
    const fins = screen.getAllByText('Fim');
    expect(fins.length).toBeGreaterThan(0);
  });

  it('exibe status PENDENTE com início formatado', async () => {
    await renderWithTimeline();
    expect(screen.getByText('01/01/2026 08:20')).toBeInTheDocument();
  });

  it('exibe data 03/01/2026 14:10 (fim PENDENTE / início ATIVO)', async () => {
    await renderWithTimeline();
    const matches = screen.getAllByText('03/01/2026 14:10');
    expect(matches.length).toBeGreaterThan(0);
  });

  it('exibe status ATIVO com fim Vigente', async () => {
    await renderWithTimeline();
    const vigentes = screen.getAllByText(/Vigente/);
    expect(vigentes.length).toBeGreaterThan(0);
  });

  it('exibe status PENDENTE e ATIVO como badges de status', async () => {
    await renderWithTimeline();
    expect(screen.getAllByText('PENDENTE').length).toBeGreaterThan(0);
    expect(screen.getAllByText('ATIVO').length).toBeGreaterThan(0);
  });

  it('duração exibida nos cards de status', async () => {
    await renderWithTimeline();
    const duracoes = screen.getAllByText(/2 dias/);
    expect(duracoes.length).toBeGreaterThan(0);
  });
});

// ─── Pesquisa com botão ───────────────────────────────────────────────────────

describe('BaseInstalada - Pesquisa com botão', () => {
  it('digitar no campo de busca não chama API imediatamente', async () => {
    renderPage();
    await waitFor(() => { expect(baseInstaladaService.listPorAtivo).toHaveBeenCalledTimes(1); });
    const input = screen.getByPlaceholderText(/buscar ciclo/i);
    fireEvent.change(input, { target: { value: 'switch' } });
    expect(baseInstaladaService.listPorAtivo).toHaveBeenCalledTimes(1);
  });

  it('clicar em Pesquisar dispara a busca', async () => {
    renderPage();
    await waitFor(() => { expect(baseInstaladaService.listPorAtivo).toHaveBeenCalledTimes(1); });
    const input = screen.getByPlaceholderText(/buscar ciclo/i);
    fireEvent.change(input, { target: { value: 'switch' } });
    const pesquisarBtn = screen.getByRole('button', { name: 'Pesquisar' });
    fireEvent.click(pesquisarBtn);
    await waitFor(() => {
      expect(baseInstaladaService.listPorAtivo).toHaveBeenCalledTimes(2);
    });
  });

  it('pressionar Enter no campo de busca dispara a pesquisa', async () => {
    renderPage();
    await waitFor(() => { expect(baseInstaladaService.listPorAtivo).toHaveBeenCalledTimes(1); });
    const input = screen.getByPlaceholderText(/buscar ciclo/i);
    fireEvent.change(input, { target: { value: 'cisco' } });
    fireEvent.keyDown(input, { key: 'Enter', code: 'Enter' });
    await waitFor(() => {
      expect(baseInstaladaService.listPorAtivo).toHaveBeenCalledTimes(2);
    });
  });

  it('clicar em chip de status aplica filtro automaticamente', async () => {
    renderPage();
    await waitFor(() => { expect(baseInstaladaService.listPorAtivo).toHaveBeenCalledTimes(1); });
    fireEvent.click(screen.getByRole('button', { name: 'Ativo' }));
    await waitFor(() => {
      expect(baseInstaladaService.listPorAtivo).toHaveBeenCalledTimes(2);
    });
  });
});

// ─── Dados do projeto no painel ───────────────────────────────────────────────

describe('BaseInstalada - Projeto no painel direito', () => {
  it('exibe código do projeto no card do ativo', async () => {
    renderPage();
    await waitFor(() => { expect(screen.getByText('PJ-001')).toBeInTheDocument(); });
  });

  it('exibe nome do projeto no painel direito após seleção', async () => {
    await renderAndSelectAtivo();
    // Overview tab shows "PJ-001 — Implantação Rede SP" as combined label
    expect(screen.getByText(/Implantação Rede SP/)).toBeInTheDocument();
  });

  it('exibe fabricante no painel direito após seleção', async () => {
    await renderAndSelectAtivo();
    // "Cisco" appears in both the header info bar and the overview tab
    expect(screen.getAllByText('Cisco').length).toBeGreaterThan(0);
  });
});
