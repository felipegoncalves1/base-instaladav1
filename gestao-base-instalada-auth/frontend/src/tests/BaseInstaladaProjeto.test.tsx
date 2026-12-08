/**
 * BaseInstaladaProjeto.test.tsx
 * Tests for the dedicated project Base Instalada page
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { MemoryRouter, Route, Routes, useLocation } from 'react-router-dom';
import { BaseInstaladaProjeto } from '../pages/BaseInstaladaProjeto';
import { AppToaster } from '../components/ui/Toast';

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
    projetoOverview: vi.fn(),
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
import { ativosService } from '../services/ativosService';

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

const LocationProbe = () => <output data-testid="location">{useLocation().search}</output>;

function renderPage(projectId = '515', search = '') {
  return render(
    <MemoryRouter initialEntries={[`/base-instalada/projeto/${projectId}${search}`]}>
      <AppToaster />
      <Routes>
        <Route path="/base-instalada/projeto/:projectId" element={<><BaseInstaladaProjeto /><LocationProbe /></>} />
      </Routes>
    </MemoryRouter>,
  );
}

const currentSearch = () => new URLSearchParams(screen.getByTestId('location').textContent ?? '');
const dialog = () => screen.getByRole('dialog');
const kpis = () => screen.getByRole('region', { name: 'Indicadores do projeto' });
const kpi = (label: string) => within(kpis()).getByText(label).closest('[data-kpi]') as HTMLElement;
/** Situação e Cliente (loja) ficam em "Mais filtros" (padrão global de filtros); a busca e o Status ficam à vista. */
const abrirFiltros = () => fireEvent.click(screen.getByRole('button', { name: /^Mais filtros/ }));

async function openNewCicloForm() {
  renderPage();
  await waitFor(() => screen.getByText('000030002'));
  fireEvent.click(screen.getByRole('button', { name: 'Novo ciclo' }));
  await waitFor(() => expect(screen.getByRole('heading', { name: 'Novo ciclo' })).toBeInTheDocument());
}

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(useAuth).mockReturnValue(makeAuth() as any);
  vi.mocked(api.get).mockResolvedValue({ data: { data: MOCK_OVERVIEW } });
  // A visão do projeto passa pelo service, que chama a API (simulada acima).
  vi.mocked(baseInstaladaService.projetoOverview).mockImplementation(
    (id: number) => api.get(`/v1/base-instalada/projetos/${id}/overview`) as any,
  );
  vi.mocked(baseInstaladaService.listPorAtivo).mockResolvedValue(MOCK_GRUPOS as any);
});

// ─── Header e identidade ──────────────────────────────────────────────────────

describe('BaseInstaladaProjeto — cabeçalho do projeto', () => {
  it('exibe código do projeto', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('000030002')).toBeInTheDocument());
  });

  it('exibe nome do projeto como h1 único', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'ATACADÃO' })).toBeInTheDocument());
    expect(screen.getAllByRole('heading', { level: 1 })).toHaveLength(1);
  });

  it('exibe "Base instalada do projeto" com período formatado', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText(/base instalada do projeto/i)).toBeInTheDocument());
    expect(screen.getByText(/01\/01\/2025 a 31\/12\/2028/)).toBeInTheDocument();
  });

  it('exibe status do projeto com rótulo do registro', async () => {
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    const badge = screen.getAllByText('Ativo').find(el => el.closest('[data-status="ATIVO"]'));
    expect(badge).toBeTruthy();
    expect(screen.queryByText('ATIVO')).not.toBeInTheDocument();
  });

  it('exibe link Voltar para projetos', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByRole('link', { name: /Voltar para Projetos/i })).toHaveAttribute('href', '/base-instalada'));
  });

  it('acesso direto à visão geral com destaque de ação (UX-041)', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByRole('link', { name: 'Ver toda a base' })).toHaveAttribute('href', '/base-instalada/geral'));
  });

  it('não usa degradê nem famílias de cor decorativas (UX-046)', async () => {
    const { container } = renderPage();
    await waitFor(() => screen.getByText('000030002'));
    expect(container.innerHTML).not.toMatch(/\b(?:bg|text|border|from|to)-(?:purple|teal|indigo|cyan|violet|emerald|gray)-/);
    expect(container.innerHTML).not.toMatch(/bg-gradient/);
  });
});

// ─── KPI cards ────────────────────────────────────────────────────────────────

describe('BaseInstaladaProjeto — cards de resumo', () => {
  it('exibe card Total de ativos', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Total de ativos')).toBeInTheDocument());
  });

  it('exibe card Ciclos ativos com a definição como descrição acessível (D-15)', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Ciclos ativos')).toBeInTheDocument());
    expect(kpi('Ciclos ativos')).toHaveAccessibleDescription('Ciclos com status Ativo');
  });

  it('faixa fina: número e rótulo na mesma linha, sem legenda sob o rótulo', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Ciclos ativos'));
    expect(kpi('Ciclos ativos')).toHaveTextContent(/^8Ciclos ativos$/);
    // A definição existe só para leitor de tela (e na dica); não estica o cartão
    expect(within(kpis()).getByText('Ciclos com status Ativo')).toHaveClass('sr-only');
  });

  it('clicar em Ciclos ativos filtra pelo STATUS Ativo (não pela situação)', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Ciclos ativos'));
    const card = screen.getByText('Ciclos ativos').closest('button')!;
    fireEvent.click(card);
    await waitFor(() => {
      expect(vi.mocked(baseInstaladaService.listPorAtivo)).toHaveBeenLastCalledWith(
        expect.objectContaining({ status: 'ATIVO', situacao: undefined }),
      );
    });
    expect(card).toHaveAttribute('aria-pressed', 'true');
    expect(currentSearch().get('status')).toBe('ATIVO');
  });

  it('exibe card Em implantação', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Em implantação')).toBeInTheDocument());
  });

  it('clientes e contratos vão no subtítulo do projeto, não na faixa', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText(/3 clientes · 2 contratos/)).toBeInTheDocument());
    expect(within(kpis()).queryByText('Clientes')).not.toBeInTheDocument();
    expect(within(kpis()).queryByText('Contratos')).not.toBeInTheDocument();
  });

  it('etapas zeradas não aparecem na faixa; filtradas pelo endereço, aparecem para poder desmarcar', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Em implantação'));
    expect(within(kpis()).queryByText('Em devolução')).not.toBeInTheDocument();
    expect(within(kpis()).getByText('Devolvidos')).toBeInTheDocument();
  });

  it('etapa zerada mas filtrada continua na faixa, marcada', async () => {
    renderPage('515', '?status=EM_PROCESSO_DEVOLUCAO');
    await waitFor(() => screen.getByText('Em devolução'));
    expect(kpi('Em devolução')).toHaveAttribute('aria-pressed', 'true');
  });

  it('indicadores são neutros; só Pendentes > 0 usa o tom de atenção (UX-046)', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Pendentes'));
    expect(kpi('Pendentes').className).toContain('border-warning-border');
    for (const label of ['Total de ativos', 'Ciclos ativos', 'Em implantação', 'Devolvidos']) {
      expect(kpi(label).className).toContain('border-slate-200');
      expect(kpi(label).innerHTML).not.toMatch(/warning|success|info|danger/);
    }
  });

  it('Pendentes = 0 fica neutro', async () => {
    vi.mocked(api.get).mockResolvedValue({ data: { data: { ...MOCK_OVERVIEW, summary: { ...MOCK_OVERVIEW.summary, pendentes: 0 } } } });
    renderPage();
    await waitFor(() => screen.getByText('Pendentes'));
    expect(kpi('Pendentes').className).toContain('border-slate-200');
    expect(kpi('Pendentes').innerHTML).not.toMatch(/warning/);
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

  it('Situação e Cliente começam recolhidos em "Mais filtros"; a busca e o Status ficam à vista', async () => {
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    const toggle = screen.getByRole('button', { name: /^Mais filtros/ });
    expect(toggle).toHaveAttribute('aria-expanded', 'false');
    expect(screen.queryByLabelText('Situação')).not.toBeInTheDocument();
    expect(screen.getByLabelText('Status')).toBeVisible();
    expect(screen.getByRole('searchbox', { name: 'Buscar no projeto' })).toBeVisible();
  });

  it('exibe filtro de status rotulado sem abrir o painel; "Mais filtros" abre e recolhe a Situação', async () => {
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    expect(screen.getByText('Todos os status')).toBeVisible();
    expect(screen.getByLabelText('Status')).toBeVisible();
    abrirFiltros();
    expect(screen.getByRole('button', { name: /^Mais filtros/ })).toHaveAttribute('aria-expanded', 'true');
    expect(screen.getByLabelText('Situação')).toBeVisible();
    abrirFiltros();
    expect(screen.queryByLabelText('Situação')).not.toBeInTheDocument();
  });

  it('exibe filtro de lojas (Cliente) do projeto', async () => {
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    abrirFiltros();
    // AJ-BI-01 (bloco B08): o filtro é da loja (Cliente), pelas lojas com Vínculo de Cliente Ativo no Projeto.
    expect(screen.getByText('Todas as lojas')).toBeVisible();
    expect(screen.getByText('Cliente (loja)')).toBeVisible();
  });

  it('exibe campo de busca textual', async () => {
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    expect(screen.getByRole('searchbox', { name: 'Buscar no projeto' }))
      .toHaveAttribute('placeholder', 'Ciclo, ativo, nº de série, patrimônio, Código de Terceiros, loja ou Contrato');
  });

  it('filtro do painel vindo do endereço aparece na contagem do botão "Mais filtros" (recolhido) e habilita "Limpar todos os filtros"', async () => {
    renderPage('515', '?status=PENDENTE&cliente=7');
    await waitFor(() => screen.getByText('000030002'));
    const mais = screen.getByRole('button', { name: /^Mais filtros/ });
    expect(mais).toHaveAccessibleName('Mais filtros, 1 filtro aplicado');
    expect(mais).toHaveAttribute('aria-expanded', 'false');
    expect((screen.getByLabelText('Status') as HTMLSelectElement).value).toBe('PENDENTE');
    fireEvent.click(screen.getByRole('button', { name: 'Limpar todos os filtros' }));
    await waitFor(() => expect(currentSearch().get('cliente')).toBeNull());
    expect(currentSearch().get('status')).toBeNull();
    expect(mais).toHaveAccessibleName('Mais filtros');
  });

  it('etiquetas mostram os filtros do painel aplicados (com o painel recolhido) e removem só o seu', async () => {
    renderPage('515', '?status=PENDENTE&situacao=ATIVO');
    const etiquetas = await screen.findByRole('list', { name: 'Filtros aplicados' });
    // O Status fica à vista (filtro exposto): só a Situação, do painel, vira etiqueta.
    expect(within(etiquetas).getAllByRole('listitem')).toHaveLength(1);
    fireEvent.click(within(etiquetas).getByRole('button', { name: /^Remover filtro Situação:/ }));
    await waitFor(() => expect(currentSearch().get('situacao')).toBeNull());
    expect(currentSearch().get('status')).toBe('PENDENTE');
  });

  it('sem filtro do painel, sem etiquetas', async () => {
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    expect(screen.queryByRole('list', { name: 'Filtros aplicados' })).not.toBeInTheDocument();
  });

  it('clicar num indicador filtra pelo Status à vista e habilita "Limpar todos os filtros"', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Pendentes'));
    fireEvent.click(kpi('Pendentes'));
    await waitFor(() => expect((screen.getByLabelText('Status') as HTMLSelectElement).value).toBe('PENDENTE'));
    expect(screen.getByRole('button', { name: 'Limpar todos os filtros' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /^Mais filtros/ })).toHaveAccessibleName('Mais filtros');
  });

  it('chama API com projeto_id fixo ao buscar', async () => {
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    expect(vi.mocked(baseInstaladaService.listPorAtivo)).toHaveBeenCalledWith(
      expect.objectContaining({ projeto_id: 515 }),
    );
  });

  it('filtros do endereço são aplicados ao abrir (UX-006)', async () => {
    renderPage('515', '?status=PENDENTE&busca=nokia');
    await waitFor(() => {
      expect(vi.mocked(baseInstaladaService.listPorAtivo)).toHaveBeenCalledWith(
        expect.objectContaining({ status: 'PENDENTE', search: 'nokia', projeto_id: 515 }),
      );
    });
    expect((screen.getByLabelText('Status') as HTMLSelectElement).value).toBe('PENDENTE');
  });
});

// ─── Lista agrupada ───────────────────────────────────────────────────────────

describe('BaseInstaladaProjeto — lista agrupada', () => {
  async function selecionarAtivoEAbrirCiclos() {
    renderPage();
    await waitFor(() => screen.getByText('Switch Nokia'));
    fireEvent.click(screen.getByText('Switch Nokia').closest('button')!);
    await waitFor(() => expect(screen.getByRole('heading', { level: 2, name: 'Switch Nokia' })).toBeInTheDocument());
    fireEvent.click(screen.getByRole('tab', { name: /^Ciclos/ }));
  }

  it('renderiza ativo da lista', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Switch Nokia')).toBeInTheDocument());
  });

  it('seleciona ativo e mostra ciclos na aba Ciclos', async () => {
    await selecionarAtivoEAbrirCiclos();
    await waitFor(() => expect(screen.getByText('BI-2026-000001')).toBeInTheDocument());
    expect(currentSearch().get('ativo')).toBe('1');
    expect(currentSearch().get('aba')).toBe('ciclos');
  });

  it('mostra cliente do ciclo', async () => {
    await selecionarAtivoEAbrirCiclos();
    await waitFor(() => {
      // ATACADÃO aparece no cabeçalho do projeto e no ciclo
      expect(screen.getAllByText('ATACADÃO').length).toBeGreaterThan(1);
    });
  });

  it('item da lista em duas linhas: nome + status; identificação + fabricante', async () => {
    renderPage();
    const item = (await screen.findByText('Switch Nokia')).closest('button')!;
    expect(within(item).getByText('SN: SN-001 · Pat: PAT-001')).toBeInTheDocument();
    expect(within(item).getByText('Nokia')).toBeInTheDocument();
    expect(within(item).getByText('Ativo')).toBeInTheDocument();
  });

  it('ativo sem número de série nem patrimônio: "Sem identificação"', async () => {
    const grupo = MOCK_GRUPOS.data.data.data[0];
    vi.mocked(baseInstaladaService.listPorAtivo).mockResolvedValue({
      data: { data: { data: [{ ...grupo, numero_serie: null, patrimonio: null }], total: 1 } },
    } as any);
    renderPage();
    const item = (await screen.findByText('Switch Nokia')).closest('button')!;
    expect(within(item).getByText('Sem identificação')).toBeInTheDocument();
  });

  it('cabeçalho do detalhe não repete contrato e fabricante: ficam só na Visão geral', async () => {
    renderPage();
    fireEvent.click((await screen.findByText('Switch Nokia')).closest('button')!);
    const detalhe = await screen.findByRole('region', { name: 'Detalhe do ativo' });
    await within(detalhe).findByRole('heading', { name: 'Ciclo atual' });
    expect(within(detalhe).getAllByText('CTR-001')).toHaveLength(1);
    expect(within(detalhe).getAllByText('Nokia')).toHaveLength(1);
    expect(within(detalhe).getByText('Início do ciclo')).toBeInTheDocument();
    expect(within(detalhe).getByText('3/12')).toBeInTheDocument();
  });

  it('uma ação à vista (Editar ciclo); as demais em "Mais ações", neutras (D-09)', async () => {
    renderPage();
    fireEvent.click((await screen.findByText('Switch Nokia')).closest('button')!);
    const grupo = await screen.findByRole('group', { name: 'Ações do ciclo' });
    expect(within(grupo).getAllByRole('button').map(b => b.textContent)).toEqual(['Editar ciclo', 'Mais ações']);

    fireEvent.keyDown(within(grupo).getByRole('button', { name: 'Mais ações' }), { key: 'ArrowDown' });
    const menu = await screen.findByRole('menu');
    const itens = within(menu).getAllByRole('menuitem');
    // Bloco B11 (ABI-07): o ciclo Ativo é encerrado, não cancelado (o Cancelar ciclo é só de Pendente e Em implantação). Bloco B12: as movimentações
    // do ciclo Ativo (ABI-08, ABI-09, ABI-17) vêm depois, também neutras.
    expect(itens.map(i => i.textContent)).toEqual(['Novo ciclo deste ativo', 'Encerrar ciclo', 'Troca de Endereço', 'Mudar Contrato ou Projeto',
      'Troca técnica']);
    for (const item of itens) expect(item.className).not.toMatch(/danger/);
  });

  it('"Encerrar ciclo" do menu abre a confirmação', async () => {
    renderPage();
    fireEvent.click((await screen.findByText('Switch Nokia')).closest('button')!);
    fireEvent.keyDown(await screen.findByRole('button', { name: 'Mais ações' }), { key: 'ArrowDown' });
    fireEvent.click(await screen.findByRole('menuitem', { name: 'Encerrar ciclo' }));
    const alerta = await screen.findByRole('alertdialog');
    expect(within(alerta).getByRole('heading', { name: 'Encerrar ciclo' })).toBeInTheDocument();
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
      // Cabeçalho + estado vazio
      expect(screen.getAllByRole('button', { name: 'Novo ciclo' }).length).toBe(2);
    });
  });

  it('avisa quando projeto não tem lojas com Vínculo de Cliente', async () => {
    vi.mocked(api.get).mockResolvedValue({ data: { data: { ...MOCK_OVERVIEW, summary: { ...MOCK_OVERVIEW.summary, clientes: 0 } } } });
    vi.mocked(baseInstaladaService.listPorAtivo).mockResolvedValue({ data: { data: { data: [], total: 0 } } } as any);
    renderPage();
    // AJ-PRJ-01 (bloco B08): as lojas do Projeto vêm dos Vínculos de Cliente (o Projeto não escolhe mais clientes).
    await waitFor(() => expect(screen.getByText(/não tem lojas com Vínculo de Cliente Ativo/i)).toBeInTheDocument());
    expect(screen.getByText(/Cadastre os vínculos em Vínculos de Clientes/)).toBeInTheDocument();
  });

  it('filtro sem resultado oferece "Limpar filtros"', async () => {
    vi.mocked(baseInstaladaService.listPorAtivo).mockResolvedValue({ data: { data: { data: [], total: 0 } } } as any);
    renderPage('515', '?status=DEVOLVIDO');
    expect(await screen.findByText('Nenhum equipamento encontrado para os filtros aplicados.')).toBeInTheDocument();
    fireEvent.click(screen.getAllByRole('button', { name: 'Limpar filtros' })[0]);
    await waitFor(() => expect(currentSearch().get('status')).toBeNull());
  });
});

// ─── Novo Ciclo — projeto fixo ────────────────────────────────────────────────

describe('BaseInstaladaProjeto — Novo Ciclo com projeto fixo', () => {
  it('abre o drawer Novo ciclo ao clicar no botão', async () => {
    await openNewCicloForm();
    expect(within(dialog()).getByText('Projeto (fixo)')).toBeInTheDocument();
  });

  it('exibe nome do projeto no formulário como informação (não select)', async () => {
    await openNewCicloForm();
    expect(within(dialog()).getByText('000030002 — ATACADÃO')).toBeInTheDocument();
  });

  it('não exibe select de projeto no formulário', async () => {
    await openNewCicloForm();
    expect(screen.queryByText('Selecione o projeto')).not.toBeInTheDocument();
    expect(within(dialog()).queryByLabelText('Projeto')).not.toBeInTheDocument();
  });

  it('abre com Status operacional = Alocado e motivo vazio (D-14)', async () => {
    await openNewCicloForm();
    expect((within(dialog()).getByLabelText('Status operacional') as HTMLSelectElement).value).toBe('ALOCADO');
    expect((within(dialog()).getByLabelText('Motivo sem monitoramento') as HTMLSelectElement).value).toBe('');
  });

  it('valida ativo, data de início e motivo de uma vez', async () => {
    await openNewCicloForm();
    fireEvent.click(screen.getByRole('button', { name: 'Criar ciclo' }));
    expect(await screen.findByText('3 campos precisam de atenção')).toBeInTheDocument();
    expect(within(dialog()).getByLabelText('Data de início')).toHaveAccessibleDescription(/Data de início é obrigatória\./);
    expect(baseInstaladaService.create).not.toHaveBeenCalled();
  });

  it('cria ciclo com projeto_id fixo, USB e Alocado', async () => {
    vi.mocked(ativosService.list).mockResolvedValueOnce({
      data: { data: { data: [{ id: 1, descricao: 'Switch Nokia', numero_serie: 'SN-001', patrimonio: null, status: 'ATIVO' }] } },
    } as any);
    vi.mocked(baseInstaladaService.create).mockResolvedValue({} as any);
    await openNewCicloForm();

    fireEvent.click(within(dialog()).getByRole('button', { name: /selecione um ativo/i }));
    fireEvent.click(await screen.findByRole('option', { name: 'Switch Nokia — SN: SN-001' }));
    fireEvent.change(within(dialog()).getByLabelText('Data de início'), { target: { value: '2026-01-01' } });
    fireEvent.change(within(dialog()).getByLabelText('Motivo sem monitoramento'), { target: { value: 'USB' } });

    fireEvent.click(screen.getByRole('button', { name: 'Criar ciclo' }));
    await waitFor(() => expect(baseInstaladaService.create).toHaveBeenCalled());
    expect(vi.mocked(baseInstaladaService.create).mock.calls[0][0]).toEqual(expect.objectContaining({
      ativo_id: 1,
      projeto_id: 515,
      data_inicio: '2026-01-01',
      status_operacional: 'ALOCADO',
      monitoramento: 'NAO',
      motivo_monitoramento: 'USB',
    }));
  });
});

// ─── Permissões ───────────────────────────────────────────────────────────────

describe('BaseInstaladaProjeto — permissões', () => {
  it('não exibe botão Novo ciclo sem can_create', async () => {
    vi.mocked(useAuth).mockReturnValue(makeAuth([
      { module_name: 'base_instalada', can_read: true, can_create: false, can_update: false, can_delete: false, description: null },
    ]) as any);
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    expect(screen.queryByText('Novo ciclo')).not.toBeInTheDocument();
  });

  it('só pode criar: a ação à vista é "Novo ciclo deste ativo", sem menu', async () => {
    vi.mocked(useAuth).mockReturnValue(makeAuth([
      { module_name: 'base_instalada', can_read: true, can_create: true, can_update: false, can_delete: false, description: null },
    ]) as any);
    renderPage();
    fireEvent.click((await screen.findByText('Switch Nokia')).closest('button')!);
    const grupo = await screen.findByRole('group', { name: 'Ações do ciclo' });
    expect(within(grupo).getAllByRole('button').map(b => b.textContent)).toEqual(['Novo ciclo deste ativo']);
  });

  it('só leitura: sem ações do ciclo', async () => {
    vi.mocked(useAuth).mockReturnValue(makeAuth([
      { module_name: 'base_instalada', can_read: true, can_create: false, can_update: false, can_delete: false, description: null },
    ]) as any);
    renderPage();
    fireEvent.click((await screen.findByText('Switch Nokia')).closest('button')!);
    await screen.findByRole('heading', { level: 2, name: 'Switch Nokia' });
    expect(screen.queryByRole('group', { name: 'Ações do ciclo' })).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Ver dossiê do ativo' })).toBeInTheDocument();
  });
});

// ─── Erro e loading ───────────────────────────────────────────────────────────

describe('BaseInstaladaProjeto — error states', () => {
  it('exibe mensagem de erro quando projeto não encontrado (404)', async () => {
    vi.mocked(api.get).mockRejectedValue({ response: { status: 404, data: { error: 'Projeto não encontrado.' } } });
    renderPage();
    await waitFor(() => expect(screen.getByText(/não encontrado/i)).toBeInTheDocument());
    expect(screen.getByRole('button', { name: 'Tentar novamente' })).toBeInTheDocument();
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

  it('erro na lista mostra "Tentar novamente"', async () => {
    vi.mocked(baseInstaladaService.listPorAtivo).mockRejectedValueOnce(new Error('falha'));
    renderPage();
    expect(await screen.findByText('Não foi possível carregar a base instalada do projeto.')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Tentar novamente' }));
    await waitFor(() => expect(screen.getByText('Switch Nokia')).toBeInTheDocument());
  });
});

// ─── Card Pendentes (P2-C0) ───────────────────────────────────────────────────

describe('BaseInstaladaProjeto — card Pendentes (P2-C0)', () => {
  it('exibe card Pendentes', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Pendentes')).toBeInTheDocument());
  });

  it('card Pendentes é um botão de verdade', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Pendentes'));
    const pendentesCard = screen.getByText('Pendentes').closest('button');
    expect(pendentesCard).toBeInTheDocument();
    expect(pendentesCard).toHaveAttribute('aria-pressed', 'false');
  });

  it('clicar no card Pendentes aplica filtro PENDENTE na listagem', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Pendentes'));
    const pendentesCard = screen.getByText('Pendentes').closest('button')!;
    fireEvent.click(pendentesCard);
    await waitFor(() => {
      expect(vi.mocked(baseInstaladaService.listPorAtivo)).toHaveBeenCalledWith(
        expect.objectContaining({ status: 'PENDENTE' }),
      );
    });
  });

  it('filtro de status possui opção PENDENTE com rótulo legível', async () => {
    renderPage();
    await waitFor(() => screen.getByText('000030002'));
    abrirFiltros();
    const statusSelect = screen.getAllByRole('combobox').find(s =>
      Array.from((s as HTMLSelectElement).options).some(o => o.value === 'PENDENTE'),
    ) as HTMLSelectElement;
    expect(statusSelect).toBeTruthy();
    expect(Array.from(statusSelect.options).find(o => o.value === 'PENDENTE')?.text).toBe('Pendente');
  });
});

// ─── Localidade e Troca Técnica no formulário (P2-C0) ─────────────────────────

describe('BaseInstaladaProjeto — Localidade no formulário (P2-C0)', () => {
  // AJ-BI-01 (bloco B08): o campo Localidade saiu; com o Projeto fixo, a loja é buscada no servidor pelo Projeto (e o Contrato escolhido).
  it('o campo Localidade saiu do formulário', async () => {
    await openNewCicloForm();
    expect(within(dialog()).queryByText('Localidade')).not.toBeInTheDocument();
    expect(within(dialog()).queryByRole('button', { name: /^Localidade/ })).not.toBeInTheDocument();
  });

  it('com o Projeto fixo, a loja (Cliente) é buscada no servidor pelas lojas com vínculo vigente', async () => {
    const overview = { data: { data: MOCK_OVERVIEW } };
    vi.mocked(api.get).mockImplementation(async (url: string) => (url === '/v1/lookups/lojas-ciclo'
      ? { data: { data: [{ id: 7, label: '000244/04 — Loja Centro — Recife', meta: {} }] } }
      : overview) as any);
    await openNewCicloForm();
    const loja = within(dialog()).getByRole('button', { name: /^Cliente \(loja\)/ });
    expect(loja).not.toBeDisabled();
    fireEvent.click(loja);
    expect(await screen.findByRole('option', { name: '000244/04 — Loja Centro — Recife' })).toBeInTheDocument();
    expect(api.get).toHaveBeenCalledWith('/v1/lookups/lojas-ciclo', { params: expect.objectContaining({ projeto_id: 515, pageSize: 20 }) });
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
  });

  it('ao selecionar Sim em Troca técnica exibe campo de busca de ciclo substituído', async () => {
    await openNewCicloForm();
    fireEvent.click(within(dialog()).getByRole('button', { name: /^Troca técnica/ }));
    fireEvent.change(within(dialog()).getByLabelText('Troca técnica?'), { target: { value: 'SIM' } });
    await waitFor(() => {
      expect(within(dialog()).getByLabelText('Equipamento ou ciclo substituído')).toBeInTheDocument();
    });
  });
});

// ─── Projeto ativo (AJ-BI-02, bloco B09) ──────────────────────────────────────

describe('BaseInstaladaProjeto — Projeto ativo (AJ-BI-02)', () => {
  const P1 = { id: 515, codigo: '000030002', nome: 'ATACADÃO', label: '000030002 - ATACADÃO' };

  it('com Projeto ativo, a tela é a Base Instalada dele, sem o "Voltar para projetos" (não há escolha de Projeto)', async () => {
    vi.mocked(useAuth).mockReturnValue({ ...makeAuth(), activeProject: P1 } as any);
    renderPage();
    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'ATACADÃO' })).toBeInTheDocument());
    expect(screen.queryByRole('link', { name: /Voltar para Projetos/i })).not.toBeInTheDocument();
  });

  it('com Projeto ativo, outro Projeto pela URL mostra que está fora do contexto da sessão', async () => {
    vi.mocked(useAuth).mockReturnValue({ ...makeAuth(), activeProject: P1 } as any);
    vi.mocked(api.get).mockRejectedValue({
      response: { status: 403, data: { success: false, error: { code: 'projeto-fora-do-contexto', message: 'O registro é de um Projeto fora do contexto da sessão.' } } },
    });
    renderPage('516');
    expect(await screen.findByText('Este Projeto está fora do contexto da sessão: o Projeto ativo é outro. Para vê-lo, use “Trocar empresa ou Projeto”.'))
      .toBeInTheDocument();
  });
});
