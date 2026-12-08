/**
 * AtivoDossie.test.tsx
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor, within, fireEvent } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { AtivoDossie } from '../pages/AtivoDossie';

vi.mock('../context/AuthContext', () => ({ useAuth: vi.fn() }));
vi.mock('../services/api', () => ({ default: { get: vi.fn() } }));

import { useAuth } from '../context/AuthContext';
import api from '../services/api';

const MOCK_BU = { business_unit_id: 1, business_unit_name: 'BU', business_unit_code: 'B', role_id: 1, role_name: 'Admin' };

const PERM_FULL = [
  { module_name: 'ativos',         can_read: true, can_create: false, can_update: false, can_delete: false, description: null },
  { module_name: 'base_instalada', can_read: true, can_create: false, can_update: false, can_delete: false, description: null },
];
const PERM_NO_ATIVOS = [
  { module_name: 'base_instalada', can_read: true, can_create: false, can_update: false, can_delete: false, description: null },
];
const PERM_NO_BI = [
  { module_name: 'ativos', can_read: true, can_create: false, can_update: false, can_delete: false, description: null },
];

const MOCK_DOSSIE = {
  data: { data: {
    ativo: {
      id: 42, descricao: 'Notebook Dell', numero_serie: 'SN-001', patrimonio: 'PAT-001',
      status: 'ATIVO', codigo_terceiros: null, created_at: '2026-01-01T00:00:00Z',
      fabricante_nome: 'Dell', tecnologia_nome: 'Computador', modelo_nome: 'Latitude 5520', tipo_ativo_nome: 'Notebook',
    },
    summary: {
      totalCiclos: 2, hasCicloAtual: true, clienteAtual: 'Empresa XYZ',
      projetoAtual: 'Alpha', contratoAtual: 'CTR-001', lojaAtual: '000100/01 — Loja Paulista',
      ultimaMovimentacao: '2026-05-01T10:00:00Z', statusOperacionalAtual: 'ATIVO',
    },
    cicloAtual: {
      id: 100, ciclo_codigo: 'BI-2026-000100', status: 'ATIVO', situacao: 'ATIVO',
      data_inicio: '2026-01-01', data_fim: null, monitoramento: 'SIM',
      cliente_id: 10, cliente_nome: 'Empresa XYZ',
      projeto_id: 20, codigo_projeto: 'ALPHA-001', nome_projeto: 'Alpha',
      contrato_id: 30, numero_contrato: 'CTR-001',
      cliente_codigo_terceiros: '000100/01', cliente_nome_fantasia: 'Loja Paulista', cliente_cidade: 'São Paulo', cliente_uf: 'SP',
      ciclo_created_at: '2026-01-01T00:00:00Z',
    },
    historicoCiclos: [],
    relacionamentos: {
      clientes: [{ id: 10, nome: 'Empresa XYZ' }],
      projetos: [{ id: 20, codigo: 'ALPHA-001', nome: 'Alpha' }],
      contratos: [{ id: 30, numero: 'CTR-001' }],
      lojas: [{ id: 10, codigo_terceiros: '000100/01', nome_fantasia: 'Loja Paulista', cidade: 'São Paulo', uf: 'SP' }],
    },
    eventos: [],
    auditoria: [],
  }},
};

function makeAuth(perms = PERM_FULL) {
  return { user: { name: 'Admin', login: 'admin' }, activeBU: MOCK_BU, permissions: perms, logout: vi.fn(), selectBU: vi.fn(), requiresBusinessUnitSelection: false, token: 'tok', loading: false, sessionInactivityMinutes: 30 };
}

function renderPage(id = '42') {
  return render(
    <MemoryRouter initialEntries={[`/ativos/${id}/dossie`]}>
      <Routes>
        <Route path="/ativos/:id/dossie" element={<AtivoDossie />} />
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

describe('AtivoDossie — permissões', () => {
  it('nega acesso sem permissão ativos', async () => {
    vi.mocked(useAuth).mockReturnValue(makeAuth(PERM_NO_ATIVOS) as any);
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
    await waitFor(() => expect(screen.getAllByText(/Notebook Dell/).length).toBeGreaterThan(0));
  });
});

// ─── Carregamento ─────────────────────────────────────────────────────────────

describe('AtivoDossie — carregamento', () => {
  it('chama API com o ID correto', async () => {
    renderPage('42');
    await waitFor(() => screen.getAllByText(/Notebook Dell/));
    expect(vi.mocked(api.get)).toHaveBeenCalledWith('/v1/ativos/42/dossie');
  });

  it('mostra skeleton durante carregamento', () => {
    vi.mocked(api.get).mockImplementation(() => new Promise(() => {}));
    renderPage();
    expect(document.querySelector('[data-skeleton]')).toBeInTheDocument();
  });

  it('mostra erro da API', async () => {
    vi.mocked(api.get).mockRejectedValue({ response: { data: { error: 'Ativo não encontrado.' } } });
    renderPage();
    await waitFor(() => expect(screen.getByText('Ativo não encontrado.')).toBeInTheDocument());
    expect(screen.getByRole('alert')).toHaveTextContent('Não foi possível carregar o dossiê do ativo.');
  });

  it('"Tentar novamente" refaz a consulta e mostra o dossiê', async () => {
    vi.mocked(api.get)
      .mockRejectedValueOnce({ response: { data: { error: 'Falha temporária.' } } })
      .mockResolvedValueOnce(MOCK_DOSSIE);
    renderPage();
    const retry = await screen.findByRole('button', { name: 'Tentar novamente' });
    fireEvent.click(retry);
    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: /Dossiê — Notebook Dell/ })).toBeInTheDocument());
    expect(vi.mocked(api.get)).toHaveBeenCalledTimes(2);
    expect(vi.mocked(api.get)).toHaveBeenLastCalledWith('/v1/ativos/42/dossie');
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('ativo inexistente (404) mostra "não encontrado" com volta para Ativos', async () => {
    vi.mocked(api.get).mockRejectedValue({ response: { status: 404, data: { error: 'Ativo não encontrado ou não pertence à BU ativa.' } } });
    renderPage();
    expect(await screen.findByRole('heading', { level: 1, name: 'Ativo não encontrado' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Voltar para Ativos' })).toHaveAttribute('href', '/ativos');
  });
});

// ─── Dados do dossiê ──────────────────────────────────────────────────────────

describe('AtivoDossie — dados', () => {
  it('mostra descrição do ativo no header (h1 único) e link de volta', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: /Dossiê — Notebook Dell/ })).toBeInTheDocument());
    expect(screen.getAllByRole('heading', { level: 1 })).toHaveLength(1);
    expect(screen.getByRole('link', { name: 'Voltar para Ativos' })).toHaveAttribute('href', '/ativos');
  });

  it('mostra número de série no subtítulo do header', async () => {
    renderPage();
    // "#42 · Nº de série: SN-001 · Patrimônio: PAT-001" no subtítulo do cabeçalho
    await waitFor(() => expect(screen.getByText(/Nº de série: SN-001/)).toBeInTheDocument());
  });

  it('mostra KPI de totalCiclos', async () => {
    renderPage();
    const kpi = (await screen.findByText('Total de ciclos')).closest('[data-kpi]') as HTMLElement;
    expect(within(kpi).getByText('2')).toBeInTheDocument();
  });

  it('mostra status em pt-BR (sem código cru)', async () => {
    renderPage();
    await waitFor(() => screen.getAllByText(/Notebook Dell/));
    const header = document.querySelector('header') as HTMLElement;
    expect(within(header).getByText('Ativo')).toBeInTheDocument();
    expect(screen.queryByText('ATIVO')).not.toBeInTheDocument();
    const kpi = screen.getByText('Status do ciclo atual').closest('[data-kpi]') as HTMLElement;
    expect(within(kpi).getByText('Ativo')).toBeInTheDocument();
  });

  it('mostra datas em dd/mm/aaaa', async () => {
    renderPage();
    await waitFor(() => screen.getAllByText(/Notebook Dell/));
    expect(screen.getAllByText('01/01/2026').length).toBeGreaterThan(0);
    expect(screen.getByText(/^01\/05\/2026 \d{2}:\d{2}$/)).toBeInTheDocument();
    expect(screen.queryByText(/2026-01-01/)).not.toBeInTheDocument();
  });

  it('mostra monitoramento, status operacional e motivo com rótulos (D-14)', async () => {
    const dossie = structuredClone(MOCK_DOSSIE);
    Object.assign(dossie.data.data.cicloAtual, {
      monitoramento: 'NAO', status_operacional: 'EM_MANUTENCAO', motivo_monitoramento: 'NAO_COMUNICAVEL',
    });
    vi.mocked(api.get).mockResolvedValue(dossie);
    renderPage();
    await waitFor(() => screen.getByText('BI-2026-000100'));
    expect(screen.getByText('Não')).toBeInTheDocument();
    expect(screen.getByText('Em manutenção')).toBeInTheDocument();
    expect(screen.getByText('Não comunicável')).toBeInTheDocument();
    expect(screen.queryByText('EM_MANUTENCAO')).not.toBeInTheDocument();
    expect(screen.queryByText('NAO_COMUNICAVEL')).not.toBeInTheDocument();
  });

  it('sem ciclo em andamento mostra estado vazio', async () => {
    const dossie = structuredClone(MOCK_DOSSIE);
    (dossie.data.data as any).cicloAtual = null;
    vi.mocked(api.get).mockResolvedValue(dossie);
    renderPage();
    expect(await screen.findByText('Nenhum ciclo em andamento no momento.')).toBeInTheDocument();
  });

  it('mostra clienteAtual no KPI', async () => {
    renderPage();
    await waitFor(() => expect(screen.getAllByText('Empresa XYZ').length).toBeGreaterThan(0));
  });

  it('mostra fabricante nos dados cadastrais', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Dell')).toBeInTheDocument());
  });

  it('mostra ciclo atual com código', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('BI-2026-000100')).toBeInTheDocument());
  });

  // AJ-BI-01 (bloco B08): a loja (Cliente) no lugar da Localidade — no KPI e no ciclo.
  it('mostra a loja atual no KPI e a loja do ciclo, sem a Localidade', async () => {
    renderPage();
    expect(await screen.findByText('Loja atual')).toBeInTheDocument();
    expect(screen.getByText('000100/01 — Loja Paulista')).toBeInTheDocument();
    expect(screen.getByText('000100/01 — Loja Paulista — São Paulo/SP')).toBeInTheDocument();
    expect(screen.queryByText(/Localidade/)).not.toBeInTheDocument();
  });
});

// ─── Tabs ─────────────────────────────────────────────────────────────────────

describe('AtivoDossie — tabs', () => {
  it('renderiza abas acessíveis', async () => {
    renderPage();
    await waitFor(() => screen.getAllByText(/Notebook Dell/));
    expect(screen.getByRole('tablist', { name: 'Seções do dossiê do ativo' })).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: /Ciclo atual/i })).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByRole('tab', { name: /Histórico/i })).toHaveAttribute('aria-selected', 'false');
    expect(screen.getByRole('tab', { name: /Vínculos/i })).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: /Eventos/i })).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: /Auditoria/i })).toBeInTheDocument();
  });

  it('troca de aba mostra o conteúdo correspondente', async () => {
    renderPage();
    await waitFor(() => screen.getAllByText(/Notebook Dell/));
    fireEvent.mouseDown(screen.getByRole('tab', { name: /Vínculos/i }));
    await waitFor(() => expect(screen.getByRole('tab', { name: /Vínculos/i })).toHaveAttribute('aria-selected', 'true'));
    expect(screen.getByText('CTR-001')).toBeInTheDocument();
    expect(screen.getByText('ALPHA-001 — Alpha')).toBeInTheDocument();
    expect(screen.getByText('Lojas')).toBeInTheDocument(); // AJ-BI-01: "Lojas" no lugar de "Localidades"
  });
});
