/**
 * ContratoDossie.test.tsx
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor, within, fireEvent } from '@testing-library/react';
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
    emDevolucao: 0, devolvidos: 1, clientes: 2, lojas: 3,
    diasParaVencimento: 60,
  },
  baseInstalada: [
    {
      id: 100, ciclo_codigo: 'BI-2026-000100', status: 'ATIVO', situacao: 'ATIVO',
      data_inicio: '2026-01-15', data_fim: null,
      ativo_id: 42, ativo_descricao: 'Notebook Dell', numero_serie: 'SN-001', patrimonio: 'PAT-001',
      cliente_id: 10, cliente_nome: 'Empresa XYZ',
      projeto_id: 20, codigo_projeto: 'ALPHA-001', nome_projeto: 'Projeto Alpha',
      cliente_codigo_terceiros: '000100/01', cliente_nome_fantasia: 'Loja Paulista',
    },
  ],
  clientes: [
    { id: 10, nome: 'Empresa XYZ', ciclosCount: 4 },
    { id: 11, nome: 'Empresa ABC', ciclosCount: 1 },
  ],
  lojas: [
    { id: 10, nome: '000100/01 — Loja Paulista', ciclosCount: 2 },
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
    expect(screen.getByRole('alert')).toHaveTextContent('Não foi possível carregar o dossiê do contrato.');
  });

  it('"Tentar novamente" refaz a consulta e mostra o dossiê', async () => {
    vi.mocked(api.get)
      .mockRejectedValueOnce({ response: { data: { error: 'Falha temporária.' } } })
      .mockResolvedValueOnce(MOCK_DOSSIE);
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Tentar novamente' }));
    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: /Dossiê — CTR-XYZ-001/ })).toBeInTheDocument());
    expect(vi.mocked(api.get)).toHaveBeenCalledTimes(2);
    expect(vi.mocked(api.get)).toHaveBeenLastCalledWith('/v1/contratos/30/dossie');
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('contrato inexistente (404) mostra "não encontrado" com volta para Contratos', async () => {
    vi.mocked(api.get).mockRejectedValue({ response: { status: 404, data: { error: 'Contrato não encontrado ou não pertence à BU ativa.' } } });
    renderPage();
    expect(await screen.findByRole('heading', { level: 1, name: 'Contrato não encontrado' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Voltar para Contratos' })).toHaveAttribute('href', '/contratos');
  });
});

// ─── Dados do dossiê ──────────────────────────────────────────────────────────

describe('ContratoDossie — dados', () => {
  it('mostra número do contrato no header (h1 único) e link de volta', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: /Dossiê — CTR-XYZ-001/ })).toBeInTheDocument());
    expect(screen.getAllByRole('heading', { level: 1 })).toHaveLength(1);
    expect(screen.getByRole('link', { name: 'Voltar para Contratos' })).toHaveAttribute('href', '/contratos');
  });

  it('mostra badge de status no header com rótulo pt-BR', async () => {
    renderPage();
    await waitFor(() => screen.getAllByText(/CTR-XYZ-001/));
    const header = document.querySelector('header') as HTMLElement;
    const badge = header.querySelector('[data-status="ATIVO"]') as HTMLElement;
    expect(badge).toHaveTextContent('Ativo');
    expect(screen.queryByText('ATIVO')).not.toBeInTheDocument();
  });

  it('mostra tipo do contrato com rótulo pt-BR', async () => {
    renderPage();
    await waitFor(() => screen.getAllByText(/CTR-XYZ-001/));
    expect(screen.getByText(/#30 · Contrato · ALPHA-001 — Projeto Alpha/)).toBeInTheDocument();
    expect(screen.queryByText('CONTRATO')).not.toBeInTheDocument();
  });

  it('mostra KPI de totalCiclos', async () => {
    renderPage();
    const kpi = (await screen.findByText('Total de ciclos')).closest('[data-kpi]') as HTMLElement;
    expect(within(kpi).getByText('5')).toBeInTheDocument();
  });

  it('mostra KPI de ciclos ativos com a definição (só status Ativo — D-15)', async () => {
    renderPage();
    const kpi = (await screen.findByText('Ciclos ativos')).closest('[data-kpi]') as HTMLElement;
    expect(within(kpi).getByText('3')).toBeInTheDocument();
    expect(within(kpi).getByText('Só ciclos com status Ativo')).toBeInTheDocument();
  });

  // AJ-BI-01 (bloco B08): o KPI e a coluna da loja (Cliente) no lugar da Localidade.
  it('mostra o KPI de lojas e a loja de cada ciclo', async () => {
    renderPage();
    const kpi = (await screen.findByText('Lojas')).closest('[data-kpi]') as HTMLElement;
    expect(within(kpi).getByText('3')).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Loja' })).toBeInTheDocument();
    expect(screen.getByText('000100/01 — Loja Paulista')).toBeInTheDocument();
    expect(screen.queryByText('Localidades')).not.toBeInTheDocument();
  });

  it('mostra datas em dd/mm/aaaa', async () => {
    renderPage();
    await waitFor(() => screen.getAllByText(/CTR-XYZ-001/));
    expect(screen.getByText('31/12/2026')).toBeInTheDocument();
    expect(screen.getByText('15/01/2026')).toBeInTheDocument();
    expect(screen.queryByText(/2026-12-31/)).not.toBeInTheDocument();
  });

  it('o ativo da base instalada leva ao dossiê do ativo', async () => {
    vi.mocked(useAuth).mockReturnValue(makeAuth([
      ...PERM_FULL,
      { module_name: 'ativos', can_read: true, can_create: false, can_update: false, can_delete: false, description: null },
    ]) as any);
    renderPage();
    const link = await screen.findByRole('link', { name: 'Notebook Dell' });
    expect(link).toHaveAttribute('href', '/ativos/42/dossie');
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
  it('renderiza abas acessíveis', async () => {
    renderPage();
    await waitFor(() => screen.getAllByText(/CTR-XYZ-001/));
    expect(screen.getByRole('tablist', { name: 'Seções do dossiê do contrato' })).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: /Base instalada/i })).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByRole('tab', { name: /Vínculos/i })).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: /Eventos/i })).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: /Auditoria/i })).toBeInTheDocument();
  });

  it('aba Vínculos mostra clientes com a contagem de ciclos', async () => {
    renderPage();
    await waitFor(() => screen.getAllByText(/CTR-XYZ-001/));
    fireEvent.mouseDown(screen.getByRole('tab', { name: /Vínculos/i }));
    await waitFor(() => expect(screen.getByText('Empresa ABC')).toBeInTheDocument());
    expect(screen.getByText('4 ciclos')).toBeInTheDocument();
    expect(screen.getAllByText('1 ciclo').length).toBeGreaterThan(0);
  });

  // Bloco B11 (ABI-13): os Aditivos do Contrato (os que o têm como pai), com o link para o dossiê de cada um.
  it('aba Vínculos lista os Aditivos do Contrato com o link para o dossiê', async () => {
    vi.mocked(api.get).mockResolvedValue({ data: { data: { ...MOCK_BASE, aditivos: [
      { id: 31, numero_contrato: 'AD-001', status: 'ATIVO', descricao: 'Ampliação', data_inicio: '2026-03-01', data_fim: null },
    ] } } });
    renderPage();
    await waitFor(() => screen.getAllByText(/CTR-XYZ-001/));
    fireEvent.mouseDown(screen.getByRole('tab', { name: /Vínculos/i }));
    const link = await screen.findByRole('link', { name: 'AD-001' });
    expect(link).toHaveAttribute('href', '/contratos/31/dossie');
    expect(screen.queryByText(/ainda não está disponível/)).not.toBeInTheDocument();
  });

  it('aba Vínculos sem Aditivos diz que nenhum Aditivo tem o Contrato como pai', async () => {
    renderPage();
    await waitFor(() => screen.getAllByText(/CTR-XYZ-001/));
    fireEvent.mouseDown(screen.getByRole('tab', { name: /Vínculos/i }));
    expect(await screen.findByText('Nenhum Aditivo tem este Contrato como pai.')).toBeInTheDocument();
  });
});

describe('ContratoDossie — Aditivo (bloco B11, ABI-13)', () => {
  it('o Aditivo mostra o Contrato pai com o link para o dossiê dele', async () => {
    vi.mocked(api.get).mockResolvedValue({ data: { data: { ...MOCK_BASE, contrato: {
      ...MOCK_BASE.contrato, id: 31, numero_contrato: 'AD-001', tipo: 'ADITIVO', contrato_pai_id: 30, numero_contrato_pai: 'CTR-XYZ-001',
    } } } });
    renderPage('31');
    const link = await screen.findByRole('link', { name: 'CTR-XYZ-001' });
    expect(link).toHaveAttribute('href', '/contratos/30/dossie');
    expect(screen.getByText('Contrato pai')).toBeInTheDocument();
  });

  it('o Aditivo antigo sem Contrato pai mostra o aviso', async () => {
    vi.mocked(api.get).mockResolvedValue({ data: { data: { ...MOCK_BASE, contrato: {
      ...MOCK_BASE.contrato, id: 32, numero_contrato: 'AD-ANTIGO', tipo: 'ADITIVO', contrato_pai_id: null, numero_contrato_pai: null,
    } } } });
    renderPage('32');
    expect(await screen.findByText('Sem Contrato pai')).toBeInTheDocument();
  });
});
