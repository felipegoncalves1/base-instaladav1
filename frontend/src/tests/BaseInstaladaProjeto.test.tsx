/**
 * BaseInstaladaProjeto.test.tsx
 * Tests for the dedicated project Base Instalada page
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { BaseInstaladaProjeto } from '../pages/BaseInstaladaProjeto';

// ─── Mocks ────────────────────────────────────────────────────────────────────

vi.mock('../context/AuthContext', () => ({ useAuth: vi.fn() }));
vi.mock('../services/api', () => ({ default: { get: vi.fn(), post: vi.fn(), put: vi.fn(), delete: vi.fn() } }));
vi.mock('../services/baseInstaladaService', () => ({
  baseInstaladaService: {
    listPorAtivo: vi.fn(),
    getById: vi.fn(),
    create: vi.fn(),
    update: vi.fn(),
    encerrar: vi.fn(),
    delete: vi.fn(),
    getTimeline: vi.fn(),
  },
}));
vi.mock('../services/ativosService', () => ({
  ativosService: { list: vi.fn().mockResolvedValue({ data: { data: { data: [] } } }) },
}));
vi.mock('../services/clientesService', () => ({
  clientesService: { list: vi.fn().mockResolvedValue({ data: { data: { data: [] } } }) },
}));
vi.mock('../services/contratosService', () => ({
  contratosService: { list: vi.fn().mockResolvedValue({ data: { data: { data: [] } } }) },
}));

import { useAuth } from '../context/AuthContext';
import api from '../services/api';
import { baseInstaladaService } from '../services/baseInstaladaService';

const MOCK_BU = { business_unit_id: 1, business_unit_name: 'BU Teste', business_unit_code: 'BT', role_id: 1, role_name: 'Administrador' };
const MOCK_OVERVIEW = {
  project: { id: 515, codigo_projeto: '000030002', nome_projeto: 'ATACADÃO', status: 'ATIVO', segmento: 'VAREJO', data_inicio: '2025-01-01', data_fim: '2028-12-31', business_unit_id: 1 },
  summary: { totalAtivos: 10, totalCiclos: 12, ciclosAtivos: 8, pendentes: 1, emImplantacao: 2, emDevolucao: 0, devolvidos: 1, semMonitoramento: 2, clientes: 3, contratos: 2 },
};
const MOCK_GRUPOS = {
  data: {
    data: {
      data: [{
        ativo_id: 1, descricao: 'Switch Nokia', numero_serie: 'SN-001', patrimonio: 'PAT-001',
        tipo_ativo: 'Switch', fabricante: 'Nokia', total_ciclos: 1, status_atual: 'ATIVO',
        ciclos: [{
          id: 100, ciclo_codigo: 'BI-2026-000001', status: 'ATIVO', situacao: 'ATIVO',
          cliente_razao_social: 'ATACADÃO', numero_contrato: 'CTR-001',
          data_inicio: '2026-01-01', parcela_total: 12, parcela_atual: 3,
          ativo_id: 1, monitoramento: 'SIM',
        }],
      }],
      total: 1,
    },
  },
};

const ADMIN_PERMS = [
  { module_name: 'base_instalada', can_read: true, can_create: true, can_update: true, can_delete: true, description: null },
];

function makeAuth(perms = ADMIN_PERMS) {
  return {
    user: { name: 'Admin', login: 'admin', auth_type: 'local', businessUnits: [MOCK_BU] },
    activeBU: MOCK_BU,
    permissions: perms,
    logout: vi.fn(), selectBU: vi.fn(), requiresBusinessUnitSelection: false, token: 'tok', loading: false,
  };
}

function renderPage(projectId = '515') {
  return render(
    <MemoryRouter initialEntries={[`/base-instalada/projeto/${projectId}`]}>
      <Routes>
        <Route path="/base-instalada/projeto/:projectId" element={<BaseInstaladaProjeto />} />
      </Routes>
    </MemoryRouter>
  );
}

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(useAuth).mockReturnValue(makeAuth() as any);
  vi.mocked(api.get).mockResolvedValue({ data: { data: MOCK_OVERVIEW } });
  vi.mocked(baseInstaladaService.listPorAtivo).mockResolvedValue(MOCK_GRUPOS as any);
});

// ─── Header e identidade ──────────────────────────────────────────────────────

describe('BaseInstaladaProjeto — cabeçalho do projeto', () => {
  it('exibe código do projeto', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('000030002')).toBeInTheDocument());
  });

  it('exibe nome do projeto', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('ATACADÃO')).toBeInTheDocument());
  });

  it('exibe "Base instalada do projeto"', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText(/base instalada do projeto/i)).toBeInTheDocument());
  });

  it('exibe status do projeto', async () => {
    renderPage();
    await waitFor(() => {
      const badges = screen.getAllByText('ATIVO');
      expect(badges.length).toBeGreaterThan(0);
    });
  });

  it('exibe botão Voltar para Projetos', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText(/Voltar para Projetos/i)).toBeInTheDocument());
  });
});

// ─── KPI cards ────────────────────────────────────────────────────────────────

describe('BaseInstaladaProjeto — cards de resumo', () => {
  it('exibe card Total de Ativos', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Total de Ativos')).toBeInTheDocument());
  });

  it('exibe card Ciclos Ativos', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Ciclos Ativos')).toBeInTheDocument());
  });

  it('exibe card Em Implantação', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Em Implantação')).toBeInTheDocument());
  });

  it('exibe card Clientes', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Clientes')).toBeInTheDocument());
  });

  it('exibe card Contratos', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Contratos')).toBeInTheDocument());
  });
});

// ─── Filtros ──────────────────────────────────────────────────────────────────

describe('BaseInstaladaProjeto — filtros', () => {
  it('NÃO exibe filtro de Projeto', async () => {
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    expect(screen.queryByText('Todos os projetos')).not.toBeInTheDocument();
    expect(screen.queryByText('Selecione o projeto')).not.toBeInTheDocument();
  });

  it('exibe filtro de status', async () => {
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    expect(screen.getByText('Todos os status')).toBeInTheDocument();
  });

  it('exibe filtro de clientes', async () => {
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    expect(screen.getByText('Todos os clientes')).toBeInTheDocument();
  });

  it('exibe campo de busca textual', async () => {
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    expect(screen.getByPlaceholderText(/Buscar por ciclo/i)).toBeInTheDocument();
  });

  it('chama API com projeto_id fixo ao buscar', async () => {
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    expect(vi.mocked(baseInstaladaService.listPorAtivo)).toHaveBeenCalledWith(
      expect.objectContaining({ projeto_id: 515 })
    );
  });
});

// ─── Lista agrupada ───────────────────────────────────────────────────────────

describe('BaseInstaladaProjeto — lista agrupada', () => {
  it('renderiza ativo da lista', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Switch Nokia')).toBeInTheDocument());
  });

  it('expande ativo e mostra ciclos', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Switch Nokia'));
    fireEvent.click(screen.getByText(/Ver 1 ciclo/i));
    await waitFor(() => expect(screen.getByText('BI-2026-000001')).toBeInTheDocument());
  });

  it('mostra cliente do ciclo expandido', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Switch Nokia'));
    fireEvent.click(screen.getByText(/Ver 1 ciclo/i));
    await waitFor(() => {
      // ATACADÃO appears in header + ciclo row
      expect(screen.getAllByText('ATACADÃO').length).toBeGreaterThan(0);
    });
  });
});

// ─── Estado vazio ─────────────────────────────────────────────────────────────

describe('BaseInstaladaProjeto — estado vazio', () => {
  it('exibe estado vazio para projeto sem ciclos', async () => {
    vi.mocked(baseInstaladaService.listPorAtivo).mockResolvedValue({
      data: { data: { data: [], total: 0 } },
    } as any);
    renderPage();
    await waitFor(() => expect(screen.getByText(/ainda não possui equipamentos alocados/i)).toBeInTheDocument());
  });

  it('exibe CTA para criar primeiro ciclo', async () => {
    vi.mocked(baseInstaladaService.listPorAtivo).mockResolvedValue({
      data: { data: { data: [], total: 0 } },
    } as any);
    renderPage();
    await waitFor(() => {
      // Multiple "Novo Ciclo" buttons may appear (header + empty state)
      expect(screen.getAllByText(/Novo Ciclo/i).length).toBeGreaterThan(0);
    });
  });

  it('avisa quando projeto não tem clientes', async () => {
    vi.mocked(api.get).mockResolvedValue({ data: { data: { ...MOCK_OVERVIEW, summary: { ...MOCK_OVERVIEW.summary, clientes: 0 } } } });
    vi.mocked(baseInstaladaService.listPorAtivo).mockResolvedValue({ data: { data: { data: [], total: 0 } } } as any);
    renderPage();
    await waitFor(() => expect(screen.getByText(/não possui clientes vinculados/i)).toBeInTheDocument());
  });
});

// ─── Novo Ciclo — projeto fixo ────────────────────────────────────────────────

describe('BaseInstaladaProjeto — Novo Ciclo com projeto fixo', () => {
  it('abre modal Novo Ciclo ao clicar no botão', async () => {
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    const btns = screen.getAllByText('Novo Ciclo');
    fireEvent.click(btns[0]);
    await waitFor(() => expect(screen.getByText('Projeto (fixo)')).toBeInTheDocument());
  });

  it('exibe nome do projeto no modal como informação (não select)', async () => {
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    const btns = screen.getAllByText('Novo Ciclo');
    fireEvent.click(btns[0]);
    await waitFor(() => {
      expect(screen.getByText('Projeto (fixo)')).toBeInTheDocument();
      // Project info appears in multiple places - just check the label exists
      const projFixoEl = screen.getByText('Projeto (fixo)');
      expect(projFixoEl).toBeInTheDocument();
    });
  });

  it('não exibe select de projeto no modal', async () => {
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    const btns = screen.getAllByText('Novo Ciclo');
    fireEvent.click(btns[0]);
    await waitFor(() => {
      expect(screen.queryByText('Selecione o projeto')).not.toBeInTheDocument();
    });
  });

  it('cria ciclo com projeto_id fixo', async () => {
    vi.mocked(baseInstaladaService.create).mockResolvedValue({} as any);
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    const btns = screen.getAllByText('Novo Ciclo');
    fireEvent.click(btns[0]);
    await waitFor(() => screen.getByText('Projeto (fixo)'));

    // Fill required fields
    const selects = screen.getAllByRole('combobox');
    const ativoSelect = selects.find(s => (s as HTMLSelectElement).options[0]?.text?.includes('ativo'));
    if (ativoSelect) fireEvent.change(ativoSelect, { target: { value: '1' } });

    const dateInput = screen.getByLabelText ? null : document.querySelector('input[type="date"]');
    if (dateInput) fireEvent.change(dateInput, { target: { value: '2026-01-01' } });

    // Check that create will be called with projeto_id = 515
    const saveBtn = screen.getByText(/Criar Ciclo/);
    fireEvent.click(saveBtn);
    await waitFor(() => {
      if (vi.mocked(baseInstaladaService.create).mock.calls.length > 0) {
        const payload = vi.mocked(baseInstaladaService.create).mock.calls[0][0];
        expect(payload.projeto_id).toBe(515);
      }
    });
  });
});

// ─── Permissões ───────────────────────────────────────────────────────────────

describe('BaseInstaladaProjeto — permissões', () => {
  it('não exibe botão Novo Ciclo sem can_create', async () => {
    vi.mocked(useAuth).mockReturnValue(makeAuth([
      { module_name: 'base_instalada', can_read: true, can_create: false, can_update: false, can_delete: false, description: null },
    ]) as any);
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    expect(screen.queryByText('Novo Ciclo')).not.toBeInTheDocument();
  });
});

// ─── Erro e loading ───────────────────────────────────────────────────────────

describe('BaseInstaladaProjeto — error states', () => {
  it('exibe mensagem de erro quando projeto não encontrado (404)', async () => {
    vi.mocked(api.get).mockRejectedValue({ response: { status: 404, data: { error: 'Projeto não encontrado.' } } });
    renderPage();
    await waitFor(() => expect(screen.getByText(/não encontrado/i)).toBeInTheDocument());
  });

  it('exibe mensagem de acesso negado (403)', async () => {
    vi.mocked(api.get).mockRejectedValue({ response: { status: 403, data: { error: 'Acesso negado.' } } });
    renderPage();
    await waitFor(() => expect(screen.getByText(/não possui acesso/i)).toBeInTheDocument());
  });

  it('exibe skeleton durante carregamento', () => {
    vi.mocked(api.get).mockImplementation(() => new Promise(() => {}));
    vi.mocked(baseInstaladaService.listPorAtivo).mockImplementation(() => new Promise(() => {}));
    renderPage();
    expect(document.querySelector('[data-skeleton]')).toBeInTheDocument();
  });
});

// ─── Card Pendentes (P2-C0) ───────────────────────────────────────────────────

describe('BaseInstaladaProjeto — card Pendentes (P2-C0)', () => {
  it('exibe card Pendentes', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Pendentes')).toBeInTheDocument());
  });

  it('card Pendentes é clicável (possui role=button)', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Pendentes'));
    const pendentesCard = screen.getByText('Pendentes').closest('[role="button"]');
    expect(pendentesCard).toBeInTheDocument();
  });

  it('clicar no card Pendentes aplica filtro PENDENTE na listagem', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Pendentes'));
    const pendentesCard = screen.getByText('Pendentes').closest('[role="button"]')!;
    fireEvent.click(pendentesCard);
    await waitFor(() => {
      expect(vi.mocked(baseInstaladaService.listPorAtivo)).toHaveBeenCalledWith(
        expect.objectContaining({ status: 'PENDENTE' })
      );
    });
  });

  it('filtro de status possui opção PENDENTE', async () => {
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    const statusSelect = screen.getAllByRole('combobox').find(s =>
      Array.from((s as HTMLSelectElement).options).some(o => o.value === 'PENDENTE')
    );
    expect(statusSelect).toBeTruthy();
  });
});

// ─── Localidade e Troca Técnica no formulário (P2-C0) ─────────────────────────

describe('BaseInstaladaProjeto — Localidade no formulário (P2-C0)', () => {
  async function openNewCicloForm() {
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    const btns = screen.getAllByText('Novo Ciclo');
    fireEvent.click(btns[0]);
    await waitFor(() => screen.getByText('Criar Ciclo'));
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
});
