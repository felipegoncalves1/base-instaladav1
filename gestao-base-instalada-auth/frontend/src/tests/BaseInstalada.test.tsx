import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { act, render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { MemoryRouter, Route, Routes, useLocation, useNavigate } from 'react-router-dom';
import { BaseInstalada } from '../pages/BaseInstalada';
import { AppToaster, notify } from '../components/ui/Toast';

// ─── Mocks ────────────────────────────────────────────────────────────────────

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
    cancelar: vi.fn(),
    getTimeline: vi.fn(),
    getConferenciaOe: vi.fn(),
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

/** Loja do lookup do formulário do ciclo (AJ-BI-01). */
const LOJA_OPCAO = {
  id: 20, label: '000100/01 — Loja ABC — Campinas',
  meta: { codigo_terceiros: '000100/01', nome_fantasia: 'Loja ABC', razao_social: 'Cliente ABC SA', cidade: 'Campinas', uf: 'SP', status: 'ATIVO' },
};

const LocationProbe = () => {
  const location = useLocation();
  return <output data-testid="location">{location.search}</output>;
};

const BackButton = () => {
  const navigate = useNavigate();
  return <button type="button" onClick={() => navigate(-1)}>Voltar (navegador)</button>;
};

function renderPage(initialEntry = '/base-instalada/geral') {
  return render(
    <MemoryRouter initialEntries={[initialEntry]}>
      <AppToaster />
      <Routes>
        <Route path="/base-instalada/geral" element={<><BaseInstalada /><LocationProbe /><BackButton /></>} />
      </Routes>
    </MemoryRouter>,
  );
}

const currentSearch = () => new URLSearchParams(screen.getByTestId('location').textContent ?? '');
const dialog = () => screen.getByRole('dialog');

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
  fireEvent.click(screen.getByRole('tab', { name: /^Ciclos/ }));
  await waitFor(() => expect(screen.getByText('BI-2026-000001')).toBeInTheDocument());
}

async function openNewCicloForm() {
  renderPage();
  await waitFor(() => expect(screen.getByRole('button', { name: 'Novo ciclo' })).toBeInTheDocument());
  fireEvent.click(screen.getByRole('button', { name: 'Novo ciclo' }));
  await waitFor(() => expect(screen.getByRole('heading', { name: 'Novo ciclo' })).toBeInTheDocument());
}

async function selectAtivoNoFormulario() {
  fireEvent.click(within(dialog()).getByRole('button', { name: /selecione um ativo/i }));
  fireEvent.click(await screen.findByRole('option', { name: 'Switch Cisco 2960 — SN: SN-ABC-001 — Pat: PAT-001' }));
}

/** Bloco B11 (ABI-10): o ciclo Pendente nasce com Projeto. */
async function selectProjetoNoFormulario() {
  fireEvent.click(within(dialog()).getByRole('button', { name: /^Projeto/ }));
  fireEvent.click(await screen.findByRole('option', { name: 'PJ-001 — Implantação Rede SP' }));
}

/** Bloco B11 (ABI-07): o cancelamento só existe em Pendente e Em implantação. */
function comCicloPendente() {
  vi.mocked(baseInstaladaService.listPorAtivo).mockResolvedValue({
    data: { success: true, data: { data: [{ ...MOCK_GRUPO, status_atual: 'PENDENTE', ciclos: [{ ...MOCK_CICLO, status: 'PENDENTE' }] }], total: 1 } },
  } as any);
}

// ─── Setup mock ───────────────────────────────────────────────────────────────

beforeEach(() => {
  vi.clearAllMocks();
  sessao.activeProject = null;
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
          { id: 'evt-3', tipo: 'ALTERACAO_STATUS_OPERACIONAL', titulo: 'Status operacional', descricao: '→ EM_MANUTENCAO', data_hora: '2026-01-04T09:00:00Z', usuario: 'Analista', status_anterior: null, status_novo: null, duracao_status_anterior: null, metadados: {} },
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
  vi.mocked(baseInstaladaService.cancelar).mockResolvedValue({ data: { success: true } } as any);
  vi.mocked(baseInstaladaService.getConferenciaOe).mockResolvedValue({
    data: { success: true, data: { ciclo_id: 1, ciclo_codigo: 'BI-2026-000001', status: 'ATIVO', pendencias: [], total: 0 } },
  } as any);
  vi.mocked(api.get).mockResolvedValue({ data: { data: [] } });
});

afterEach(() => { act(() => { notify.dismiss(); }); });

// ─── Layout mestre-detalhe ───────────────────────────────────────────────────

describe('BaseInstalada - Layout mestre-detalhe', () => {
  it('renderiza título único da visão geral (h1)', () => {
    renderPage();
    expect(screen.getByRole('heading', { level: 1, name: 'Visão geral da Base Instalada' })).toBeInTheDocument();
    expect(screen.getAllByRole('heading', { level: 1 })).toHaveLength(1);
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

  it('exibe badge de status do ativo no card (rótulo do registro)', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getAllByText('Ativo').length).toBeGreaterThan(0);
    });
  });

  it('exibe código do projeto do ativo no card', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('PJ-001')).toBeInTheDocument();
    });
  });

  it('link de voltar leva à grade de projetos e favorito usa rota própria da visão geral', async () => {
    renderPage();
    expect(screen.getByRole('link', { name: 'Voltar para projetos' })).toHaveAttribute('href', '/base-instalada');
  });
});

// ─── Seleção de ativo e painel direito ───────────────────────────────────────

describe('BaseInstalada - Seleção de ativo', () => {
  it('painel direito exibe nome do ativo ao selecionar card', async () => {
    await renderAndSelectAtivo();
    expect(screen.getByRole('heading', { level: 2, name: 'Switch Cisco 2960' })).toBeInTheDocument();
  });

  it('painel direito exibe abas Visão geral, Ciclos, Histórico, Documentos, Financeiro', async () => {
    await renderAndSelectAtivo();
    expect(screen.getByRole('tab', { name: 'Visão geral' })).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByRole('tab', { name: /^Ciclos/ })).toHaveTextContent('1');
    expect(screen.getByRole('tab', { name: 'Histórico' })).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: 'Documentos' })).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: 'Financeiro' })).toBeInTheDocument();
  });

  it('painel direito exibe KPIs do ativo com data formatada', async () => {
    await renderAndSelectAtivo();
    expect(screen.getByText('Início do ciclo')).toBeInTheDocument();
    expect(screen.getByText('01/01/2026')).toBeInTheDocument();
    expect(screen.queryByText('2026-01-01')).not.toBeInTheDocument();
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

// ─── Endereço (UX-006) ────────────────────────────────────────────────────────

describe('BaseInstalada - estado no endereço (UX-006)', () => {
  it('seleção do ativo e aba ficam na URL', async () => {
    await renderAndSelectAtivo();
    expect(currentSearch().get('ativo')).toBe('10');
    fireEvent.click(screen.getByRole('tab', { name: 'Histórico' }));
    await waitFor(() => expect(currentSearch().get('aba')).toBe('historico'));
  });

  it('abrir a URL com ativo e aba restaura a seleção e carrega o histórico', async () => {
    renderPage('/base-instalada/geral?ativo=10&aba=historico');
    await waitFor(() => expect(screen.getByRole('heading', { level: 2, name: 'Switch Cisco 2960' })).toBeInTheDocument());
    expect(screen.getByRole('tab', { name: 'Histórico' })).toHaveAttribute('aria-selected', 'true');
    await waitFor(() => expect(baseInstaladaService.getTimeline).toHaveBeenCalledWith(1));
  });

  it('ativo inexistente na lista: painel pede seleção e o parâmetro sai da URL', async () => {
    renderPage('/base-instalada/geral?ativo=999999');
    await waitFor(() => expect(screen.getByText('Switch Cisco 2960')).toBeInTheDocument());
    await waitFor(() => expect(currentSearch().get('ativo')).toBeNull());
    expect(screen.getByText('Selecione um ativo')).toBeInTheDocument();
  });

  it('?action=new (Ações Rápidas da Início) abre o Novo ciclo e sai da URL', async () => {
    renderPage('/base-instalada/geral?action=new');
    await waitFor(() => expect(screen.getByRole('heading', { name: 'Novo ciclo' })).toBeInTheDocument());
    await waitFor(() => expect(currentSearch().get('action')).toBeNull());
  });

  it('parâmetro de status inválido é ignorado e removido', async () => {
    renderPage('/base-instalada/geral?status=QUALQUER');
    await waitFor(() => expect(currentSearch().get('status')).toBeNull());
    expect(baseInstaladaService.listPorAtivo).toHaveBeenCalledWith(expect.objectContaining({ status: undefined }));
  });

  it('voltar do navegador restaura o filtro de status anterior', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Switch Cisco 2960')).toBeInTheDocument());
    fireEvent.click(screen.getByRole('button', { name: 'Pendente' }));
    await waitFor(() => expect(currentSearch().get('status')).toBe('PENDENTE'));
    fireEvent.click(screen.getByRole('button', { name: 'Ativo' }));
    await waitFor(() => expect(currentSearch().get('status')).toBe('ATIVO'));

    fireEvent.click(screen.getByRole('button', { name: 'Voltar (navegador)' }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Pendente' })).toHaveAttribute('aria-pressed', 'true'));
    expect(screen.getByRole('button', { name: 'Ativo' })).toHaveAttribute('aria-pressed', 'false');
    expect(baseInstaladaService.listPorAtivo).toHaveBeenLastCalledWith(expect.objectContaining({ status: 'PENDENTE' }));
  });

  it('busca aplicada vai para a URL e "Mais filtros" expõe aria-expanded', async () => {
    renderPage();
    await waitFor(() => expect(baseInstaladaService.listPorAtivo).toHaveBeenCalledTimes(1));
    fireEvent.change(screen.getByRole('searchbox', { name: 'Buscar na base instalada' }), { target: { value: 'cisco' } });
    fireEvent.click(screen.getByRole('button', { name: 'Pesquisar' }));
    await waitFor(() => expect(currentSearch().get('busca')).toBe('cisco'));

    const toggle = screen.getByRole('button', { name: /^Mais filtros/ });
    expect(toggle).toHaveAttribute('aria-expanded', 'false');
    fireEvent.click(toggle);
    expect(toggle).toHaveAttribute('aria-expanded', 'true');
    // A busca não conta no botão, mas habilita "Limpar todos os filtros", que limpa a busca também.
    expect(toggle).toHaveAccessibleName('Mais filtros');
    fireEvent.click(screen.getByRole('button', { name: 'Limpar todos os filtros' }));
    await waitFor(() => expect(currentSearch().get('busca')).toBeNull());
    expect(screen.getByRole('searchbox', { name: 'Buscar na base instalada' })).toHaveValue('');
  });

  it('padrão de filtros: busca e Status à vista; Situação, loja, Projeto, Contrato, Equipamento e período em "Mais filtros", com contador', async () => {
    renderPage('/base-instalada/geral?situacao=ATIVO&inicio=2026-01-01&fim=2026-01-31&status=PENDENTE');
    await waitFor(() => expect(baseInstaladaService.listPorAtivo).toHaveBeenCalled());
    expect(screen.getByRole('group', { name: 'Filtrar por status' })).toBeInTheDocument();
    expect(screen.queryByLabelText('Situação')).not.toBeInTheDocument();
    const mais = screen.getByRole('button', { name: /^Mais filtros/ });
    // O período conta como 1 filtro.
    expect(mais).toHaveAccessibleName('Mais filtros, 2 filtros aplicados');
    fireEvent.click(mais);
    const painel = screen.getByRole('group', { name: 'Mais filtros' });
    expect(within(painel).getByLabelText('Situação')).toHaveValue('ATIVO');
    for (const nome of [/^Cliente \(loja\)/, /^Projeto/, /^Contrato/, /^Equipamento/]) expect(within(painel).getByRole('button', { name: nome })).toBeInTheDocument();
    expect(within(painel).getByRole('group', { name: 'Período do ciclo' })).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Limpar todos os filtros' }));
    await waitFor(() => expect(currentSearch().get('situacao')).toBeNull());
    expect(currentSearch().get('status')).toBeNull();
    expect(currentSearch().get('inicio')).toBeNull();
    expect(mais).toHaveAccessibleName('Mais filtros');
  });

  it('etiquetas dos filtros avançados: período e situação legíveis, cada uma remove só o seu', async () => {
    renderPage('/base-instalada/geral?situacao=ATIVO&inicio=2026-01-01&fim=2026-01-31');
    const etiquetas = await screen.findByRole('list', { name: 'Filtros aplicados' });
    expect(within(etiquetas).getByText(/01\/01\/2026 a 31\/01\/2026/)).toBeInTheDocument();
    fireEvent.click(within(etiquetas).getByRole('button', { name: /^Remover filtro Período do ciclo:/ }));
    await waitFor(() => expect(currentSearch().get('inicio')).toBeNull());
    expect(currentSearch().get('fim')).toBeNull();
    expect(currentSearch().get('situacao')).toBe('ATIVO');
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

  it('distingue status e situação do ciclo (situação rotulada)', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    expect(screen.getAllByText('Ativo').length).toBeGreaterThan(0);
    expect(screen.getAllByText(/Situação:/).length).toBeGreaterThan(0);
  });

  it('exibe botão Editar quando situacao = ATIVO', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    expect(screen.getByRole('button', { name: 'Editar ciclo BI-2026-000001' })).toBeInTheDocument();
  });

  it('exibe botão Encerrar ciclo quando situacao = ATIVO', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    expect(screen.getByRole('button', { name: 'Encerrar ciclo BI-2026-000001' })).toBeInTheDocument();
  });

  // Bloco B11 (ABI-07): Ativo → Cancelado deixou de existir (depois de Ativo, o ciclo é encerrado).
  it('não exibe Cancelar ciclo no ciclo Ativo', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    expect(screen.queryByRole('button', { name: 'Cancelar ciclo BI-2026-000001' })).not.toBeInTheDocument();
  });

  it('exibe botão Cancelar ciclo no ciclo Pendente', async () => {
    comCicloPendente();
    await renderSelectAtivoAndOpenCiclosTab();
    expect(screen.getByRole('button', { name: 'Cancelar ciclo BI-2026-000001' })).toBeInTheDocument();
  });

  it('exibe botão Ver histórico em cada ciclo', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    expect(screen.getByRole('button', { name: 'Ver histórico do ciclo BI-2026-000001' })).toHaveAttribute('aria-expanded', 'false');
  });

  it('trocar de tab para Visão geral oculta código do ciclo', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByRole('tab', { name: 'Visão geral' }));
    await waitFor(() => {
      expect(screen.queryByText('BI-2026-000001')).not.toBeInTheDocument();
    });
  });
});

// ─── Permissões e ações ───────────────────────────────────────────────────────

describe('BaseInstalada - Permissões e ações', () => {
  it('exibe um único botão primário "Novo ciclo" no cabeçalho quando can_create é true', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Switch Cisco 2960')).toBeInTheDocument());
    expect(screen.getByRole('button', { name: 'Novo ciclo' })).toBeInTheDocument();
  });

  it('ações do ciclo atual são neutras (D-09): uma à vista, o resto em "Mais ações"', async () => {
    comCicloPendente();
    await renderAndSelectAtivo();
    const grupo = screen.getByRole('group', { name: 'Ações do ciclo' });
    for (const name of ['Editar ciclo', 'Mais ações']) {
      const btn = within(grupo).getByRole('button', { name });
      expect(btn.className).toContain('bg-white');
      expect(btn.className).not.toMatch(/bg-primary|bg-danger|red-|amber-/);
    }
    fireEvent.keyDown(within(grupo).getByRole('button', { name: 'Mais ações' }), { key: 'ArrowDown' });
    const menu = await screen.findByRole('menu');
    for (const name of ['Novo ciclo deste ativo', 'Encerrar ciclo', 'Cancelar ciclo']) {
      expect(within(menu).getByRole('menuitem', { name }).className).not.toMatch(/danger|red-|amber-/);
    }
  });

  it('no ciclo Ativo, "Mais ações" não oferece Cancelar ciclo (ABI-07)', async () => {
    await renderAndSelectAtivo();
    fireEvent.keyDown(screen.getByRole('button', { name: 'Mais ações' }), { key: 'ArrowDown' });
    const menu = await screen.findByRole('menu');
    expect(within(menu).getByRole('menuitem', { name: 'Encerrar ciclo' })).toBeInTheDocument();
    expect(within(menu).queryByRole('menuitem', { name: 'Cancelar ciclo' })).not.toBeInTheDocument();
  });

  // Bloco B11 (ABI-10): a consulta dos ciclos com pendência para o OE sai do cabeçalho da visão geral.
  it('o cabeçalho leva às Pendências para o OE', async () => {
    render(
      <MemoryRouter initialEntries={['/base-instalada/geral']}>
        <Routes>
          <Route path="/base-instalada/geral" element={<BaseInstalada />} />
          <Route path="/base-instalada/pendencias-oe" element={<p>Tela de pendências</p>} />
        </Routes>
      </MemoryRouter>,
    );
    fireEvent.click(await screen.findByRole('button', { name: 'Pendências para o OE' }));
    expect(await screen.findByText('Tela de pendências')).toBeInTheDocument();
  });

  it('"Novo ciclo deste ativo" fica em "Mais ações" e abre o formulário com o ativo', async () => {
    await renderAndSelectAtivo();
    fireEvent.keyDown(screen.getByRole('button', { name: 'Mais ações' }), { key: 'ArrowDown' });
    fireEvent.click(await screen.findByRole('menuitem', { name: /novo ciclo deste ativo/i }));
    await waitFor(() => expect(screen.getByRole('heading', { name: 'Novo ciclo' })).toBeInTheDocument());
  });
});

// ─── Formulário de criação ────────────────────────────────────────────────────

describe('BaseInstalada - Formulário de criação', () => {
  it('abre formulário ao clicar em Novo ciclo (cabeçalho)', async () => {
    await openNewCicloForm();
    expect(within(dialog()).getByText('Campos com * são obrigatórios.')).toBeInTheDocument();
  });

  it('abre formulário com o ativo já escolhido a partir do painel direito', async () => {
    await renderAndSelectAtivo();
    fireEvent.keyDown(screen.getByRole('button', { name: 'Mais ações' }), { key: 'ArrowDown' });
    fireEvent.click(await screen.findByRole('menuitem', { name: /novo ciclo deste ativo/i }));
    await waitFor(() => expect(screen.getByRole('heading', { name: 'Novo ciclo' })).toBeInTheDocument());
    expect(within(dialog()).getByRole('button', { name: /Switch Cisco 2960 — SN: SN-ABC-001/ })).toBeInTheDocument();
  });

  it('valida todos os campos de uma vez, junto ao campo, com foco no primeiro inválido (UX-015)', async () => {
    await openNewCicloForm();
    fireEvent.click(screen.getByRole('button', { name: 'Criar ciclo' }));

    // Bloco B11 (ABI-10): o Projeto é obrigatório para Pendente (sem Projeto ativo), junto com os outros erros.
    expect(await screen.findByText('3 campos precisam de atenção')).toBeInTheDocument();
    const ativo = within(dialog()).getByRole('button', { name: /selecione um ativo/i });
    await waitFor(() => expect(ativo).toHaveFocus());
    expect(ativo).toHaveAttribute('aria-invalid', 'true');
    expect(ativo).toHaveAccessibleDescription(/Ativo é obrigatório\./);
    const projeto = within(dialog()).getAllByRole('button', { name: /^Projeto/ }).find(b => b.getAttribute('aria-invalid') === 'true');
    expect(projeto).toHaveAccessibleDescription(/Projeto é obrigatório para Pendente\./);
    const motivo = within(dialog()).getByLabelText('Motivo sem monitoramento');
    expect(motivo).toHaveAttribute('aria-invalid', 'true');
    expect(motivo).toHaveAccessibleDescription(/Informe o motivo quando o monitoramento for “Não”\./);
    expect(screen.queryByText(/= NAO/)).not.toBeInTheDocument();
    expect(baseInstaladaService.create).not.toHaveBeenCalled();
  });

  it('erro some ao corrigir o campo', async () => {
    await openNewCicloForm();
    fireEvent.click(screen.getByRole('button', { name: 'Criar ciclo' }));
    await screen.findByText('3 campos precisam de atenção');
    const motivo = within(dialog()).getByLabelText('Motivo sem monitoramento');
    fireEvent.change(motivo, { target: { value: 'USB' } });
    fireEvent.blur(motivo);
    await waitFor(() => expect(motivo).not.toHaveAttribute('aria-invalid', 'true'));
  });

  it('abre com Status operacional = Alocado e motivo vazio (D-14 / UX-021)', async () => {
    await openNewCicloForm();
    const statusOperacional = within(dialog()).getByLabelText('Status operacional') as HTMLSelectElement;
    expect(statusOperacional.value).toBe('ALOCADO');
    expect(statusOperacional.selectedOptions[0].text).toBe('Alocado');

    const motivo = within(dialog()).getByLabelText('Motivo sem monitoramento') as HTMLSelectElement;
    expect(motivo.value).toBe('');
    expect(motivo.selectedOptions[0].text).toBe('Selecione o motivo');
    const valores = Array.from(motivo.options).map(o => o.value);
    expect(valores).toContain('USB');
    expect(valores).not.toContain('UBS');
  });

  it('opções exibem rótulos em pt-BR, sem código cru (UX-035)', async () => {
    await openNewCicloForm();
    const selects = within(dialog()).getAllByRole('combobox') as HTMLSelectElement[];
    const textos = selects.flatMap(s => Array.from(s.options).map(o => o.text));
    // "USB" é a sigla aprovada (D-14), não um código interno.
    expect(textos.filter(t => /^[A-Z_]{3,}$/.test(t) && t !== 'USB')).toEqual([]);
    const monitoramento = within(dialog()).getByLabelText('Monitoramento') as HTMLSelectElement;
    expect(Array.from(monitoramento.options).map(o => o.text)).toEqual(['Sim', 'Não']);
  });

  it('salva ciclo chamando a API de criação com USB e Alocado', async () => {
    await openNewCicloForm();
    await selectAtivoNoFormulario();
    await selectProjetoNoFormulario();
    fireEvent.change(within(dialog()).getByLabelText('Motivo sem monitoramento'), { target: { value: 'USB' } });

    fireEvent.click(screen.getByRole('button', { name: 'Criar ciclo' }));
    await waitFor(() => { expect(baseInstaladaService.create).toHaveBeenCalled(); });
    expect(baseInstaladaService.create).toHaveBeenCalledWith(expect.objectContaining({
      ativo_id: 10,
      projeto_id: 30,
      status: 'PENDENTE',
      status_operacional: 'ALOCADO',
      monitoramento: 'NAO',
      motivo_monitoramento: 'USB',
    }));
    expect(await screen.findByText('Ciclo criado com sucesso.')).toBeInTheDocument();
  });

  it('monitoramento Sim dispensa o motivo', async () => {
    await openNewCicloForm();
    await selectAtivoNoFormulario();
    await selectProjetoNoFormulario();
    fireEvent.change(within(dialog()).getByLabelText('Monitoramento'), { target: { value: 'SIM' } });
    expect(within(dialog()).queryByLabelText('Motivo sem monitoramento')).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Criar ciclo' }));
    await waitFor(() => expect(baseInstaladaService.create).toHaveBeenCalledWith(expect.objectContaining({
      monitoramento: 'SIM', motivo_monitoramento: undefined,
    })));
  });

  it('erro da API aparece no topo do formulário com role=alert', async () => {
    vi.mocked(baseInstaladaService.create).mockRejectedValueOnce({ response: { data: { error: { message: 'Ativo já possui ciclo ativo.' } } } });
    await openNewCicloForm();
    await selectAtivoNoFormulario();
    await selectProjetoNoFormulario();
    fireEvent.change(within(dialog()).getByLabelText('Motivo sem monitoramento'), { target: { value: 'REDE' } });
    fireEvent.click(screen.getByRole('button', { name: 'Criar ciclo' }));
    const alerta = await within(dialog()).findByText('Ativo já possui ciclo ativo.');
    expect(alerta.closest('[role="alert"]')).toBeInTheDocument();
  });

  it('seções opcionais começam recolhidas (UX-020)', async () => {
    await openNewCicloForm();
    expect(within(dialog()).getByRole('button', { name: /^Ciclo/ })).toHaveAttribute('aria-expanded', 'true');
    for (const nome of [/^NF de envio ao cliente/, /^Financeiro/, /^Troca técnica/]) {
      expect(within(dialog()).getByRole('button', { name: nome })).toHaveAttribute('aria-expanded', 'false');
    }
  });

  it('ajuda dos campos de domínio ligada por aria-describedby', async () => {
    await openNewCicloForm();
    expect(within(dialog()).getByLabelText(/^ID Pricing/)).toHaveAccessibleDescription(/precificação/);
    expect(within(dialog()).getByLabelText(/^Serial lógico/)).toHaveAccessibleDescription(/série lógico/);
  });

  it('fechar com alterações pede confirmação (UX-014)', async () => {
    await openNewCicloForm();
    fireEvent.change(within(dialog()).getByLabelText(/^ID Pricing/), { target: { value: 'PRC-1' } });
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Cancelar' }));
    expect(await screen.findByText('Descartar alterações?')).toBeInTheDocument();
  });

  // AJ-BI-01 (bloco B08): a ordem é Projeto → Contrato → loja; a loja vem do servidor (as Ativas com vínculo vigente) — no lugar do combo de
  // clientes carregado inteiro.
  it('Projeto → Contrato → loja: a loja é buscada no servidor pelo Projeto, Contrato e data e vai no payload', async () => {
    vi.mocked(api.get).mockImplementation(async (url: string) => (url === '/v1/lookups/lojas-ciclo'
      ? { data: { data: [LOJA_OPCAO] } }
      : { data: { data: [] } }) as any);
    await openNewCicloForm();
    expect(within(dialog()).getByRole('button', { name: /^Cliente \(loja\)/ })).toBeDisabled();
    await selectAtivoNoFormulario();

    fireEvent.click(within(dialog()).getByRole('button', { name: /^Projeto/ }));
    fireEvent.click(await screen.findByRole('option', { name: 'PJ-001 — Implantação Rede SP' }));
    const { contratosService } = await import('../services/contratosService');
    await waitFor(() => expect(contratosService.list).toHaveBeenCalledWith(expect.objectContaining({ projeto_id: 30, status: 'ATIVO', tipo: 'CONTRATO' })));
    fireEvent.click(within(dialog()).getByRole('button', { name: /^Contrato/ }));
    fireEvent.click(await screen.findByRole('option', { name: /CTR-2026-001/ }));

    const loja = within(dialog()).getByRole('button', { name: /^Cliente \(loja\)/ });
    await waitFor(() => expect(loja).not.toBeDisabled());
    fireEvent.click(loja);
    fireEvent.click(await screen.findByRole('option', { name: '000100/01 — Loja ABC — Campinas' }));
    expect(api.get).toHaveBeenCalledWith('/v1/lookups/lojas-ciclo', {
      params: expect.objectContaining({ projeto_id: 30, contrato_id: 40, pageSize: 20, data: expect.stringMatching(/^\d{4}-\d{2}-\d{2}$/) }),
    });

    fireEvent.change(within(dialog()).getByLabelText('Motivo sem monitoramento'), { target: { value: 'USB' } });
    fireEvent.click(screen.getByRole('button', { name: 'Criar ciclo' }));
    await waitFor(() => expect(baseInstaladaService.create).toHaveBeenCalledWith(expect.objectContaining({
      cliente_id: 20, projeto_id: 30, contrato_id: 40,
    })));
    expect(vi.mocked(baseInstaladaService.create).mock.calls[0][0]).not.toHaveProperty('localidade_id');
  });
});

// ─── Edição ───────────────────────────────────────────────────────────────────

describe('BaseInstalada - Edição', () => {
  it('na edição mantém o status operacional salvo', async () => {
    vi.mocked(baseInstaladaService.listPorAtivo).mockResolvedValue({
      data: { success: true, data: { data: [{ ...MOCK_GRUPO, ciclos: [{ ...MOCK_CICLO, status_operacional: 'EM_MANUTENCAO' }] }], total: 1 } },
    } as any);
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByRole('button', { name: 'Editar ciclo BI-2026-000001' }));
    await waitFor(() => expect(screen.getByRole('heading', { name: 'Editar ciclo BI-2026-000001' })).toBeInTheDocument());
    expect((within(dialog()).getByLabelText('Status operacional') as HTMLSelectElement).value).toBe('EM_MANUTENCAO');
  });
});

// ─── Encerramento ─────────────────────────────────────────────────────────────

describe('BaseInstalada - Encerramento', () => {
  async function abrirEncerrar() {
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByRole('button', { name: 'Encerrar ciclo BI-2026-000001' }));
    return screen.findByRole('alertdialog');
  }

  it('abre confirmação destrutiva com consequência definitiva (D-13)', async () => {
    const alerta = await abrirEncerrar();
    expect(within(alerta).getByRole('heading', { name: 'Encerrar ciclo' })).toBeInTheDocument();
    expect(within(alerta).getByText(/definitiva e não pode ser desfeita/)).toBeInTheDocument();
    expect(within(alerta).getByRole('button', { name: 'Voltar' })).toBeInTheDocument();
  });

  it('valida motivo obrigatório no encerramento', async () => {
    const alerta = await abrirEncerrar();
    fireEvent.click(within(alerta).getByRole('button', { name: 'Encerrar ciclo' }));
    await waitFor(() => {
      expect(within(alerta).getByText('Motivo de encerramento é obrigatório.')).toBeInTheDocument();
    });
    expect(baseInstaladaService.encerrar).not.toHaveBeenCalled();
  });

  // Bloco B11 (ABI-07): o encerramento é a passagem para Encerrado — sem escolha de status final nem NF de devolução.
  it('o encerramento leva a Encerrado, sem status final nem NF de devolução', async () => {
    const alerta = await abrirEncerrar();
    expect(within(alerta).getByText('Encerrado')).toBeInTheDocument();
    expect(within(alerta).queryByLabelText('Status final')).not.toBeInTheDocument();
    expect(within(alerta).queryByLabelText(/^NF de devolução/)).not.toBeInTheDocument();
  });

  it('encerra ciclo chamando API encerrar', async () => {
    const alerta = await abrirEncerrar();
    fireEvent.change(within(alerta).getByLabelText('Motivo do encerramento'), { target: { value: 'Contrato expirado' } });
    fireEvent.click(within(alerta).getByRole('button', { name: 'Encerrar ciclo' }));
    await waitFor(() => {
      expect(baseInstaladaService.encerrar).toHaveBeenCalledWith(1, expect.objectContaining({ motivoEncerramento: 'Contrato expirado' }));
    });
    expect(vi.mocked(baseInstaladaService.encerrar).mock.calls[0][1]).not.toHaveProperty('statusFinal');
    expect(await screen.findByText('Ciclo encerrado.')).toBeInTheDocument();
  });
});

// ─── Cancelamento ─────────────────────────────────────────────────────────────

describe('BaseInstalada - Cancelamento', () => {
  // Bloco B11 (ABI-07): o cancelamento é a passagem para Cancelado (só em Pendente e Em implantação), com motivo; o ciclo continua visível.
  it('exibe diálogo de confirmação ao clicar Cancelar ciclo na tab Ciclos', async () => {
    comCicloPendente();
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByRole('button', { name: 'Cancelar ciclo BI-2026-000001' }));
    const alerta = await screen.findByRole('alertdialog');
    expect(within(alerta).getByText(/continuará visível na consulta/i)).toBeInTheDocument();
    expect(within(alerta).getByLabelText('Motivo do cancelamento')).toBeInTheDocument();
    expect(within(alerta).getByText(/definitiva e não pode ser desfeita/)).toBeInTheDocument();
    expect(within(alerta).queryByRole('button', { name: /^Cancelar$/ })).not.toBeInTheDocument();
  });

  it('o motivo do cancelamento é obrigatório', async () => {
    comCicloPendente();
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByRole('button', { name: 'Cancelar ciclo BI-2026-000001' }));
    const alerta = await screen.findByRole('alertdialog');
    fireEvent.click(within(alerta).getByRole('button', { name: 'Cancelar ciclo' }));
    expect(await within(alerta).findByText('Informe o motivo do cancelamento.')).toBeInTheDocument();
    expect(baseInstaladaService.cancelar).not.toHaveBeenCalled();
  });

  it('cancela ciclo ao confirmar, com o motivo', async () => {
    comCicloPendente();
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByRole('button', { name: 'Cancelar ciclo BI-2026-000001' }));
    const alerta = await screen.findByRole('alertdialog');
    fireEvent.change(within(alerta).getByLabelText('Motivo do cancelamento'), { target: { value: 'Pedido desistido' } });
    fireEvent.click(within(alerta).getByRole('button', { name: 'Cancelar ciclo' }));
    await waitFor(() => { expect(baseInstaladaService.cancelar).toHaveBeenCalledWith(1, { motivo: 'Pedido desistido' }); });
    expect(await screen.findByText('Ciclo cancelado.')).toBeInTheDocument();
  });
});

// ─── Localidade e Troca Técnica no formulário (P2-C0) ─────────────────────────

describe('BaseInstalada — Localidade no formulário (P2-C0)', () => {
  // AJ-BI-01 (bloco B08): o campo Localidade saiu do formulário; a loja (Cliente) fica desabilitada até o Projeto.
  it('o campo Localidade saiu do formulário', async () => {
    await openNewCicloForm();
    expect(within(dialog()).queryByText('Localidade')).not.toBeInTheDocument();
    expect(within(dialog()).queryByRole('button', { name: /^Localidade/ })).not.toBeInTheDocument();
  });

  it('a loja (Cliente) fica desabilitada sem projeto selecionado', async () => {
    await openNewCicloForm();
    expect(within(dialog()).getByRole('button', { name: /^Cliente \(loja\)/ })).toBeDisabled();
    expect(within(dialog()).getAllByText('Selecione um projeto primeiro.').length).toBeGreaterThan(0);
  });

  it('NÃO exibe campo texto Localização no formulário', async () => {
    await openNewCicloForm();
    const localizacaoInputs = document.querySelectorAll('input[placeholder*="localiza" i], input[name="localizacao"]');
    expect(localizacaoInputs).toHaveLength(0);
    expect(screen.queryByText('Localização')).not.toBeInTheDocument();
  });

  it('exibe campo Troca técnica? no formulário', async () => {
    await openNewCicloForm();
    expect(within(dialog()).getByText('Troca técnica?')).toBeInTheDocument();
  });

  it('valor padrão de Troca técnica é Não (NAO)', async () => {
    await openNewCicloForm();
    const trocaTecSelect = within(dialog()).getByLabelText('Troca técnica?') as HTMLSelectElement;
    expect(trocaTecSelect.value).toBe('NAO');
    expect(Array.from(trocaTecSelect.options).map(o => o.text)).toEqual(['Não', 'Sim']);
  });

  it('ao selecionar Sim em Troca técnica exibe campo de busca de ciclo substituído (obrigatório)', async () => {
    await openNewCicloForm();
    fireEvent.click(within(dialog()).getByRole('button', { name: /^Troca técnica/ }));
    fireEvent.change(within(dialog()).getByLabelText('Troca técnica?'), { target: { value: 'SIM' } });
    await waitFor(() => {
      expect(within(dialog()).getByLabelText('Equipamento ou ciclo substituído')).toHaveAttribute('aria-required', 'true');
    });
  });

  it('filtro de status possui chip Pendente', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Switch Cisco 2960')).toBeInTheDocument());
    expect(screen.getByRole('button', { name: 'Pendente' })).toHaveAttribute('aria-pressed', 'false');
    expect(screen.getByRole('button', { name: 'Todos' })).toHaveAttribute('aria-pressed', 'true');
  });
});

// ─── Detalhe ──────────────────────────────────────────────────────────────────

describe('BaseInstalada - Detalhe', () => {
  it('abre drawer de detalhe ao clicar no código do ciclo na tab Ciclos', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByText('BI-2026-000001'));
    await waitFor(() => {
      expect(screen.getByText('Detalhe do ciclo')).toBeInTheDocument();
    });
  });

  it('exibe seção de histórico com ação e resultado legíveis', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByText('BI-2026-000001'));
    await waitFor(() => expect(screen.getByText('Detalhe do ciclo')).toBeInTheDocument());
    await waitFor(() => {
      // "Histórico" é a aba e o título da seção no drawer
      expect(screen.getAllByText('Histórico').length).toBeGreaterThan(1);
    });
    expect(within(dialog()).getByText('Ciclo criado')).toBeInTheDocument();
    expect(within(dialog()).getByText('Sucesso')).toBeInTheDocument();
    expect(within(dialog()).queryByText('SUCCESS')).not.toBeInTheDocument();
  });
});

// ─── Loja no formulário e no filtro (AJ-BI-01, bloco B08) ─────────────────────
// No lugar de "Filtro projetos por cliente": os Projetos não dependem mais do cliente (as ligações antigas saíram); a loja é buscada depois.

describe('BaseInstalada - Loja no formulário e no filtro (AJ-BI-01)', () => {
  it('os Projetos do formulário são os Ativos da empresa (sem escolher cliente antes) e os Contratos vêm do Projeto', async () => {
    const { projetosService } = await import('../services/projetosService');
    const { contratosService } = await import('../services/contratosService');
    await openNewCicloForm();
    await waitFor(() => expect(projetosService.list).toHaveBeenCalledWith({ status: 'ATIVO', pageSize: 200 }));
    expect(within(dialog()).getByRole('button', { name: /^Contrato/ })).toBeDisabled();
    fireEvent.click(within(dialog()).getByRole('button', { name: /^Projeto/ }));
    fireEvent.click(await screen.findByRole('option', { name: 'PJ-001 — Implantação Rede SP' }));
    await waitFor(() => expect(contratosService.list).toHaveBeenCalledWith({ projeto_id: 30, status: 'ATIVO', tipo: 'CONTRATO', pageSize: 200 }));
    expect(within(dialog()).getByRole('button', { name: /^Contrato/ })).not.toBeDisabled();
  });

  it('nenhuma chamada vai às rotas antigas (/lookups/localidades e /clientes/:id/projetos|contratos)', async () => {
    await openNewCicloForm();
    fireEvent.click(within(dialog()).getByRole('button', { name: /^Projeto/ }));
    fireEvent.click(await screen.findByRole('option', { name: 'PJ-001 — Implantação Rede SP' }));
    const loja = within(dialog()).getByRole('button', { name: /^Cliente \(loja\)/ });
    await waitFor(() => expect(loja).not.toBeDisabled());
    fireEvent.click(loja);
    await waitFor(() => expect(api.get).toHaveBeenCalledWith('/v1/lookups/lojas-ciclo', expect.anything()));
    const urls = vi.mocked(api.get).mock.calls.map(c => String(c[0]));
    expect(urls.filter(u => u.includes('/lookups/localidades') || /\/clientes\/\d+\/(projetos|contratos)/.test(u))).toEqual([]);
  });

  it('na edição a loja gravada aparece pelo rótulo, sem carregar a lista', async () => {
    vi.mocked(baseInstaladaService.listPorAtivo).mockResolvedValue({
      data: { success: true, data: { data: [{ ...MOCK_GRUPO, ciclos: [{ ...MOCK_CICLO, cliente_codigo_terceiros: '000100/01', cliente_nome_fantasia: 'Loja ABC', cliente_cidade: 'Campinas' }] }], total: 1 } },
    } as any);
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByRole('button', { name: 'Editar ciclo BI-2026-000001' }));
    await waitFor(() => expect(screen.getByRole('heading', { name: 'Editar ciclo BI-2026-000001' })).toBeInTheDocument());
    expect(within(dialog()).getByRole('button', { name: /^Cliente \(loja\) 000100\/01 — Loja ABC — Campinas/ })).toBeInTheDocument();
    expect(vi.mocked(api.get).mock.calls.some(c => c[0] === '/v1/lookups/lojas-ciclo')).toBe(false);
  });

  it('o filtro "Localidade" saiu e o filtro "Cliente (loja)" busca a loja no servidor', async () => {
    vi.mocked(api.get).mockImplementation(async (url: string) => (url === '/v1/lookups/clientes'
      ? { data: { data: [{ id: 20, label: 'Cliente ABC SA', meta: { nome_fantasia: 'Loja ABC', cnpj: '12345678000190', codigo_terceiros: '000100/01' } }] } }
      : { data: { data: [] } }) as any);
    renderPage();
    await waitFor(() => expect(screen.getByText('Switch Cisco 2960')).toBeInTheDocument());
    fireEvent.click(screen.getByRole('button', { name: /^Mais filtros/ }));
    expect(screen.queryByText('Localidade')).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /^Cliente \(loja\)/ }));
    fireEvent.click(await screen.findByRole('option', { name: '000100/01 — Loja ABC' }));
    await waitFor(() => expect(currentSearch().get('cliente')).toBe('20'));
    expect(api.get).toHaveBeenCalledWith('/v1/lookups/clientes', { params: { pageSize: 20 } });
    await waitFor(() => expect(baseInstaladaService.listPorAtivo).toHaveBeenLastCalledWith(expect.objectContaining({ cliente_id: 20 })));
    expect(vi.mocked(baseInstaladaService.listPorAtivo).mock.calls.at(-1)![0]).not.toHaveProperty('localidade_id');
  });

  it('?localidade= antigo é ignorado (não filtra mais)', async () => {
    renderPage('/base-instalada/geral?localidade=5');
    await waitFor(() => expect(baseInstaladaService.listPorAtivo).toHaveBeenCalled());
    expect(vi.mocked(baseInstaladaService.listPorAtivo).mock.calls[0][0]).not.toHaveProperty('localidade_id');
  });
});

// ─── API call ─────────────────────────────────────────────────────────────────

describe('BaseInstalada - Integração API', () => {
  it('chama listPorAtivo ao montar o componente', async () => {
    renderPage();
    await waitFor(() => { expect(baseInstaladaService.listPorAtivo).toHaveBeenCalled(); });
  });

  it('erro ao carregar mostra "Tentar novamente"', async () => {
    vi.mocked(baseInstaladaService.listPorAtivo).mockRejectedValueOnce(new Error('falha'));
    renderPage();
    expect(await screen.findByText('Não foi possível carregar a base instalada.')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Tentar novamente' }));
    await waitFor(() => expect(screen.getByText('Switch Cisco 2960')).toBeInTheDocument());
  });

  it('lista vazia com filtro oferece "Limpar filtros"', async () => {
    vi.mocked(baseInstaladaService.listPorAtivo).mockResolvedValue({ data: { data: { data: [], total: 0 } } } as any);
    renderPage('/base-instalada/geral?status=PENDENTE');
    expect(await screen.findByText('Nenhum ativo encontrado para os filtros aplicados.')).toBeInTheDocument();
    expect(screen.getByText('Nenhum ativo para exibir')).toBeInTheDocument();
    fireEvent.click(screen.getAllByRole('button', { name: 'Limpar filtros' })[0]);
    await waitFor(() => expect(currentSearch().get('status')).toBeNull());
  });
});

// ─── Timeline ─────────────────────────────────────────────────────────────────

const timelineRegion = () => screen.findByRole('region', { name: 'Histórico do ciclo BI-2026-000001' });

describe('BaseInstalada - Timeline', () => {
  async function renderWithTimeline() {
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByRole('button', { name: 'Ver histórico do ciclo BI-2026-000001' }));
    return timelineRegion();
  }

  it('botão de timeline aparece em cada ciclo da tab Ciclos', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    expect(screen.getByRole('button', { name: 'Ver histórico do ciclo BI-2026-000001' })).toBeInTheDocument();
  });

  it('clicar no botão chama getTimeline', async () => {
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByRole('button', { name: 'Ver histórico do ciclo BI-2026-000001' }));
    await waitFor(() => { expect(baseInstaladaService.getTimeline).toHaveBeenCalledWith(1); });
  });

  it('exibe SkeletonTimelineEntry ao carregar timeline', async () => {
    vi.mocked(baseInstaladaService.getTimeline).mockImplementation(
      () => new Promise(resolve => setTimeout(() => resolve({
        data: { success: true, data: { ciclo: { id: 1, ciclo_codigo: 'BI-2026-000001', status_atual: 'ATIVO', situacao: 'ATIVO', data_inicio: '2026-01-01', data_fim: null }, timeline: [], resumo: { duracao_total: null, situacao: 'ATIVO', duracao_por_status: [] }, limitacao: 'Sem dados' } },
      } as any), 500)),
    );
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByRole('button', { name: 'Ver histórico do ciclo BI-2026-000001' }));
    expect(document.querySelector('[data-skeleton]')).toBeInTheDocument();
  });

  it('exibe status com rótulo do registro (sem código cru)', async () => {
    const region = await renderWithTimeline();
    expect(within(region).getAllByText('Pendente').length).toBeGreaterThan(0);
    expect(within(region).getAllByText('Ativo').length).toBeGreaterThan(0);
    expect(within(region).queryByText('PENDENTE')).not.toBeInTheDocument();
    expect(within(region).queryByText('ATIVO')).not.toBeInTheDocument();
  });

  it('exibe duração no histórico de status', async () => {
    const region = await renderWithTimeline();
    expect(within(region).getAllByText(/2 dias/).length).toBeGreaterThan(0);
  });

  it('exibe seção de histórico de status', async () => {
    const region = await renderWithTimeline();
    expect(within(region).getByText('Histórico de status')).toBeInTheDocument();
  });

  it('eventos secundários mostram o tipo por extenso e textos sem código (UX-046/UX-035)', async () => {
    const region = await renderWithTimeline();
    expect(within(region).getByText('Status operacional:')).toBeInTheDocument();
    expect(within(region).getByText('→ Em manutenção')).toBeInTheDocument();
  });

  it('marcadores usam no máximo dois tons (neutro e o do status vigente)', async () => {
    const region = await renderWithTimeline();
    const dots = Array.from(region.querySelectorAll('span[aria-hidden="true"].rounded-full'));
    const tons = new Set(dots.map(d => Array.from(d.classList).find(c => c.startsWith('bg-'))));
    expect(tons.size).toBeLessThanOrEqual(2);
    expect(tons.has('bg-slate-400')).toBe(true);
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
    fireEvent.click(screen.getByRole('button', { name: 'Ver histórico do ciclo BI-2026-000001' }));
    await waitFor(() => {
      expect(screen.getByText(/histórico detalhado ainda não disponível/i)).toBeInTheDocument();
    });
  });

  it('recolhe timeline ao clicar novamente', async () => {
    await renderWithTimeline();
    const btn = screen.getByRole('button', { name: 'Ocultar histórico do ciclo BI-2026-000001' });
    expect(btn).toHaveAttribute('aria-expanded', 'true');
    fireEvent.click(btn);
    await waitFor(() => {
      expect(screen.queryByText('Histórico do ciclo BI-2026-000001')).not.toBeInTheDocument();
    });
  });

  it('ações do ciclo continuam disponíveis com timeline aberta', async () => {
    await renderWithTimeline();
    expect(screen.getByRole('button', { name: 'Editar ciclo BI-2026-000001' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Encerrar ciclo BI-2026-000001' })).toBeInTheDocument();
    // Bloco B11 (ABI-07): o ciclo Ativo não é cancelado (é encerrado).
    expect(screen.queryByRole('button', { name: 'Cancelar ciclo BI-2026-000001' })).not.toBeInTheDocument();
  });
});

// ─── Histórico de Status ──────────────────────────────────────────────────────

describe('BaseInstalada - Histórico de Status', () => {
  async function renderWithTimeline() {
    await renderSelectAtivoAndOpenCiclosTab();
    fireEvent.click(screen.getByRole('button', { name: 'Ver histórico do ciclo BI-2026-000001' }));
    return timelineRegion();
  }

  it('exibe label Início e Fim para cada período', async () => {
    const region = await renderWithTimeline();
    expect(within(region).getAllByText('Início')).toHaveLength(2);
    expect(within(region).getAllByText('Fim')).toHaveLength(2);
  });

  it('exibe status Pendente com início formatado', async () => {
    const region = await renderWithTimeline();
    expect(within(region).getByText('01/01/2026 08:20')).toBeInTheDocument();
  });

  it('exibe data 03/01/2026 14:10 (fim Pendente / início Ativo)', async () => {
    const region = await renderWithTimeline();
    expect(within(region).getAllByText('03/01/2026 14:10').length).toBeGreaterThan(0);
  });

  it('exibe status Ativo com fim Vigente', async () => {
    const region = await renderWithTimeline();
    expect(within(region).getAllByText(/Vigente/).length).toBeGreaterThan(0);
  });
});

// ─── Pesquisa ────────────────────────────────────────────────────────────────

describe('BaseInstalada - Pesquisa', () => {
  it('digitar no campo de busca não chama API imediatamente (debounce)', async () => {
    renderPage();
    await waitFor(() => { expect(baseInstaladaService.listPorAtivo).toHaveBeenCalledTimes(1); });
    const input = screen.getByRole('searchbox', { name: 'Buscar na base instalada' });
    fireEvent.change(input, { target: { value: 'switch' } });
    expect(baseInstaladaService.listPorAtivo).toHaveBeenCalledTimes(1);
  });

  it('busca é aplicada sozinha depois de 300 ms sem digitar', async () => {
    renderPage();
    await waitFor(() => { expect(baseInstaladaService.listPorAtivo).toHaveBeenCalledTimes(1); });
    fireEvent.change(screen.getByRole('searchbox', { name: 'Buscar na base instalada' }), { target: { value: 'switch' } });
    await waitFor(() => {
      expect(baseInstaladaService.listPorAtivo).toHaveBeenLastCalledWith(expect.objectContaining({ search: 'switch' }));
    });
  });

  it('clicar em Pesquisar dispara a busca', async () => {
    renderPage();
    await waitFor(() => { expect(baseInstaladaService.listPorAtivo).toHaveBeenCalledTimes(1); });
    const input = screen.getByRole('searchbox', { name: 'Buscar na base instalada' });
    fireEvent.change(input, { target: { value: 'switch' } });
    fireEvent.click(screen.getByRole('button', { name: 'Pesquisar' }));
    await waitFor(() => {
      expect(baseInstaladaService.listPorAtivo).toHaveBeenCalledTimes(2);
    });
  });

  it('Enter no campo (envio do formulário de busca) dispara a pesquisa', async () => {
    renderPage();
    await waitFor(() => { expect(baseInstaladaService.listPorAtivo).toHaveBeenCalledTimes(1); });
    const input = screen.getByRole('searchbox', { name: 'Buscar na base instalada' });
    fireEvent.change(input, { target: { value: 'cisco' } });
    // O jsdom não faz o envio implícito do Enter; o navegador envia o form role="search".
    fireEvent.submit(screen.getByRole('search'));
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
    expect(screen.getByRole('button', { name: 'Ativo' })).toHaveAttribute('aria-pressed', 'true');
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
    // A visão geral mostra "PJ-001 — Implantação Rede SP"
    expect(screen.getByText(/Implantação Rede SP/)).toBeInTheDocument();
  });

  it('exibe fabricante no painel direito após seleção', async () => {
    await renderAndSelectAtivo();
    expect(screen.getAllByText('Cisco').length).toBeGreaterThan(0);
  });
});

describe('BaseInstalada - Projeto ativo (AJ-BI-02)', () => {
  const P1 = { id: 30, codigo: 'PJ-001', nome: 'Implantação Rede SP', label: 'PJ-001 - Implantação Rede SP' };

  it('com Projeto ativo, a lista e o filtro ficam nele (sem consultar os Projetos) e o filtro "Projeto" vem desabilitado', async () => {
    sessao.activeProject = P1;
    renderPage();
    await waitFor(() => expect(baseInstaladaService.listPorAtivo).toHaveBeenCalledWith(expect.objectContaining({ projeto_id: 30 })));
    expect(screen.getByText('Equipamentos e ciclos do Projeto ativo PJ-001 — Implantação Rede SP.')).toBeInTheDocument();
    const { projetosService } = await import('../services/projetosService');
    expect(projetosService.list).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole('button', { name: /^Mais filtros/ }));
    expect(screen.getByRole('button', { name: /^Projeto/ })).toBeDisabled();
    // O Projeto ativo é o contexto, não uma etiqueta de filtro removível.
    expect(screen.queryByRole('button', { name: /Remover filtro Projeto/ })).not.toBeInTheDocument();
  });

  it('com Projeto ativo, o Novo ciclo nasce nele (Projeto fixo no formulário)', async () => {
    sessao.activeProject = P1;
    await openNewCicloForm();
    expect(within(dialog()).getByText('Projeto (fixo)')).toBeInTheDocument();
    expect(within(dialog()).getByText('PJ-001 — Implantação Rede SP')).toBeInTheDocument();
  });

  it('com "Todos os Projetos", o filtro "Projeto" oferece os da abrangência, como antes', async () => {
    renderPage();
    const { projetosService } = await import('../services/projetosService');
    await waitFor(() => expect(projetosService.list).toHaveBeenCalled());
    await waitFor(() => expect(baseInstaladaService.listPorAtivo).toHaveBeenCalledWith(expect.objectContaining({ projeto_id: undefined })));
    fireEvent.click(screen.getByRole('button', { name: /^Mais filtros/ }));
    expect(screen.getByRole('button', { name: /^Projeto/ })).toBeEnabled();
  });
});
