import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';

// ─── Bloco B11 — ABI-10 (Conferência para o OE) e ABI-13 (Aditivo no ciclo) ───
// O painel "Conferência para o OE" (informativo, com o link para corrigir cada
// ponto), a tela "Pendências para o OE" (segue a abrangência; o filtro de Projeto
// começa no Projeto ativo) e o campo Aditivo e a Data de Implantação no ciclo.

const sessao = vi.hoisted(() => ({
  activeProject: null as null | { id: number; codigo: string; nome: string; label: string },
  canRead: true,
}));

vi.mock('../context/AuthContext', () => ({
  useAuth: () => ({
    activeProject: sessao.activeProject,
    activeBU: { business_unit_id: 1, business_unit_name: 'BU Teste', business_unit_code: 'TST', role_id: 1, role_name: 'Administrador' },
    permissions: [
      { module_name: 'base_instalada', can_read: sessao.canRead, can_create: true, can_update: true, can_delete: true },
    ],
  }),
}));

const service = vi.hoisted(() => ({
  list: vi.fn(), getConferenciaOe: vi.fn(), getById: vi.fn(), update: vi.fn(), create: vi.fn(), parseNfe: vi.fn(),
  getDanfe: vi.fn(), getProximasTransicoes: vi.fn(), getStatusHistory: vi.fn(), transicionarStatus: vi.fn(),
}));
vi.mock('../services/baseInstaladaService', () => ({ baseInstaladaService: service }));

const projetosList = vi.hoisted(() => vi.fn());
vi.mock('../services/projetosService', () => ({ projetosService: { list: projetosList } }));

const contratosList = vi.hoisted(() => vi.fn());
vi.mock('../services/contratosService', () => ({ contratosService: { list: contratosList } }));

const lookup = vi.hoisted(() => ({ contratos: vi.fn(), lojasCiclo: vi.fn(), filiais: vi.fn() }));
vi.mock('../services/lookupService', () => ({ lookupService: lookup }));

vi.mock('../services/api', () => ({
  default: { get: vi.fn().mockResolvedValue({ data: { data: [] } }), post: vi.fn(), put: vi.fn(), patch: vi.fn(), delete: vi.fn() },
}));

import { ConferenciaOePanel, linkDaPendencia } from '../components/baseInstalada/ConferenciaOePanel';
import { BaseInstaladaPendenciasOe } from '../pages/BaseInstaladaPendenciasOe';
import { CicloFormDrawer } from '../components/baseInstalada/CicloFormDrawer';

const PENDENCIAS = [
  {
    codigo: 'VINCULO_CLIENTE_AUSENTE', verificacao: 'Vínculo de Cliente',
    mensagem: 'A loja não tem Vínculo de Cliente vigente com o Projeto e o Contrato do ciclo.',
    link: { tipo: 'vinculos_clientes', id: 20, projeto_id: 30 },
  },
  {
    codigo: 'CONTRATO_NAO_ATIVO_OU_VENCIDO', verificacao: 'Contrato',
    mensagem: 'O Contrato do ciclo não está Ativo ou está vencido.',
    link: { tipo: 'contrato', id: 40, projeto_id: 30 },
  },
  {
    codigo: 'DATA_IMPLANTACAO_AUSENTE', verificacao: 'Data de Implantação',
    mensagem: 'O ciclo de Ativo em diante não tem a Data de Implantação.',
    link: { tipo: 'ciclo', id: 1, projeto_id: 30 },
  },
];

const conferencia = (pendencias = PENDENCIAS) => ({
  data: { success: true, data: { ciclo_id: 1, ciclo_codigo: 'BI-2026-000001', status: 'ATIVO', pendencias, total: pendencias.length } },
});

const CICLO_PENDENTE_OE = {
  id: 1, ciclo_codigo: 'BI-2026-000001', status: 'ATIVO', situacao: 'ATIVO', ativo_id: 10, ativo_descricao: 'Switch A',
  numero_serie: 'SN-1', codigo_projeto: 'PJ-001', cliente_codigo_terceiros: '000100/01', cliente_nome_fantasia: 'Loja ABC',
  cliente_razao_social: 'Cliente ABC SA', pendencias_oe: 3,
};

beforeEach(() => {
  vi.clearAllMocks();
  sessao.activeProject = null;
  sessao.canRead = true;
  service.getConferenciaOe.mockResolvedValue(conferencia());
  service.list.mockResolvedValue({ data: { success: true, data: { data: [CICLO_PENDENTE_OE], total: 1 } } });
  projetosList.mockResolvedValue({ data: { data: { data: [
    { id: 30, codigo_projeto: 'PJ-001', nome_projeto: 'Rede SP', status: 'ATIVO' },
    { id: 31, codigo_projeto: 'PJ-002', nome_projeto: 'Rede RJ', status: 'ATIVO' },
  ] } } });
  lookup.contratos.mockResolvedValue({ data: { success: true, data: [{ id: 50, label: 'AD-01 (ADITIVO)', meta: {} }] } });
  lookup.lojasCiclo.mockResolvedValue({ data: { success: true, data: [] } });
  lookup.filiais.mockResolvedValue({ data: { success: true, data: [] } });
});

// ─── Painel ───────────────────────────────────────────────────────────────────

describe('linkDaPendencia', () => {
  it('leva ao cadastro de onde vem cada ponto', () => {
    expect(linkDaPendencia(PENDENCIAS[0] as any, 'BI-1').to).toBe('/vinculos-clientes?cliente_id=20&projeto_id=30');
    expect(linkDaPendencia(PENDENCIAS[1] as any, 'BI-1').to).toBe('/contratos/40/dossie');
    expect(linkDaPendencia({ ...PENDENCIAS[0], link: { tipo: 'ativo', id: 10, projeto_id: null } } as any, 'BI-1').to).toBe('/ativos/10/dossie');
    expect(linkDaPendencia({ ...PENDENCIAS[0], link: { tipo: 'cliente', id: 20, projeto_id: null } } as any, 'BI-1').to).toBe('/clientes');
    expect(linkDaPendencia(PENDENCIAS[2] as any, 'BI-2026-000001').to).toBe('/base-instalada/geral?busca=BI-2026-000001');
  });
});

describe('ConferenciaOePanel', () => {
  const renderPanel = () => render(<MemoryRouter><ConferenciaOePanel cicloId={1} /></MemoryRouter>);

  it('lista cada ponto com a verificação, a mensagem e o link para corrigir', async () => {
    renderPanel();
    const lista = await screen.findByRole('list', { name: '3 pendência(s) para o OE' });
    expect(within(lista).getAllByRole('listitem')).toHaveLength(3);
    expect(within(lista).getByText('Vínculo de Cliente')).toBeInTheDocument();
    expect(within(lista).getByText(/não tem Vínculo de Cliente vigente/)).toBeInTheDocument();
    expect(within(lista).getByRole('link', { name: 'Abrir os Vínculos de Clientes da loja' }))
      .toHaveAttribute('href', '/vinculos-clientes?cliente_id=20&projeto_id=30');
    expect(within(lista).getByRole('link', { name: 'Abrir o Contrato' })).toHaveAttribute('href', '/contratos/40/dossie');
    expect(service.getConferenciaOe).toHaveBeenCalledWith(1);
  });

  it('sem pendências, diz que o ciclo está pronto para o OE', async () => {
    service.getConferenciaOe.mockResolvedValue(conferencia([]));
    renderPanel();
    expect(await screen.findByText('Nenhuma pendência para o OE.')).toBeInTheDocument();
  });

  it('falha na consulta mostra o erro com "Tentar novamente"', async () => {
    service.getConferenciaOe.mockRejectedValueOnce({ response: { data: { error: { message: 'Ciclo fora da abrangência.' } } } });
    renderPanel();
    expect(await screen.findByText('Ciclo fora da abrangência.')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /tentar novamente/i }));
    expect(await screen.findByRole('list', { name: '3 pendência(s) para o OE' })).toBeInTheDocument();
  });
});

// ─── Tela "Pendências para o OE" ──────────────────────────────────────────────

describe('BaseInstaladaPendenciasOe', () => {
  const renderPage = () => render(
    <MemoryRouter initialEntries={['/base-instalada/pendencias-oe']}>
      <Routes><Route path="/base-instalada/pendencias-oe" element={<BaseInstaladaPendenciasOe />} /></Routes>
    </MemoryRouter>,
  );

  it('consulta os ciclos com pendência para o OE e mostra o número de pontos', async () => {
    renderPage();
    expect(screen.getByRole('heading', { level: 1, name: 'Pendências para o OE' })).toBeInTheDocument();
    const tabela = await screen.findByRole('table', { name: 'Ciclos com pendência para o OE' });
    expect(await within(tabela).findByText('BI-2026-000001')).toBeInTheDocument();
    expect(within(tabela).getByRole('columnheader', { name: 'Pontos' })).toBeInTheDocument();
    expect(within(tabela).getByText('3')).toBeInTheDocument();
    expect(service.list).toHaveBeenCalledWith({ pendencia_oe: true, projeto_id: undefined, page: 1, pageSize: 20 });
  });

  it('o filtro de Projeto começa no Projeto ativo e pode ser limpo (segue a abrangência)', async () => {
    sessao.activeProject = { id: 30, codigo: 'PJ-001', nome: 'Rede SP', label: 'PJ-001 — Rede SP' };
    renderPage();
    await waitFor(() => expect(service.list).toHaveBeenCalledWith(expect.objectContaining({ pendencia_oe: true, projeto_id: 30 })));
    const filtro = screen.getByRole('button', { name: /^Projeto/ });
    await waitFor(() => expect(filtro).toHaveTextContent('PJ-001 — Rede SP'));
    fireEvent.click(screen.getByRole('button', { name: /limpar seleção/i }));
    await waitFor(() => expect(service.list).toHaveBeenLastCalledWith(expect.objectContaining({ pendencia_oe: true, projeto_id: undefined })));
  });

  it('a linha abre o painel "Conferência para o OE" do ciclo', async () => {
    renderPage();
    fireEvent.click(await screen.findByText('BI-2026-000001'));
    const painel = await screen.findByRole('dialog', { name: 'Conferência para o OE — BI-2026-000001' });
    expect(await within(painel).findByRole('list', { name: '3 pendência(s) para o OE' })).toBeInTheDocument();
  });

  it('sem pendências, mostra o estado vazio', async () => {
    service.list.mockResolvedValue({ data: { success: true, data: { data: [], total: 0 } } });
    renderPage();
    expect(await screen.findByText('Nenhum ciclo com pendência para o OE.')).toBeInTheDocument();
  });

  it('sem leitura da Base Instalada, não consulta', async () => {
    sessao.canRead = false;
    renderPage();
    expect(screen.getByText('Sem acesso')).toBeInTheDocument();
    expect(service.list).not.toHaveBeenCalled();
  });
});

// ─── Ciclo: Aditivo (ABI-13) e Data de Implantação (ABI-10) ───────────────────

const PROJETO = { id: 30, codigo_projeto: 'PJ-001', nome_projeto: 'Rede SP' };
const CICLO_ATIVO = {
  id: 1, business_unit_id: 1, ciclo_codigo: 'BI-2026-000001', ativo_id: 10, cliente_id: 20, projeto_id: 30, contrato_id: 40,
  aditivo_id: 50, numero_aditivo: 'AD-01', status: 'ATIVO', situacao: 'ATIVO', monitoramento: 'SIM', troca_tecnica: 'NAO',
  data_inicio: '2026-06-01', data_ativacao: '2026-06-10', cliente_codigo_terceiros: '000100/01', cliente_nome_fantasia: 'Loja ABC',
  created_at: '2026-06-01T00:00:00Z', updated_at: '2026-06-01T00:00:00Z',
};

function renderDrawer(ciclo: Record<string, unknown>) {
  return render(
    <MemoryRouter>
      <CicloFormDrawer
        open
        ciclo={ciclo as any}
        ativos={[{ id: 10, descricao: 'Switch A', numero_serie: 'SN-1', status: 'ATIVO' } as any]}
        project={PROJETO}
        projectContratos={[{ id: 40, numero_contrato: 'CTR-1', tipo: 'CONTRATO', status: 'ATIVO' } as any]}
        canUpdate
        onClose={vi.fn()}
        onSaved={vi.fn()}
        onStatusChanged={vi.fn()}
      />
    </MemoryRouter>,
  );
}

describe('CicloFormDrawer — Aditivo e Data de Implantação (bloco B11)', () => {
  beforeEach(() => {
    service.update.mockResolvedValue({ data: { success: true } });
  });

  it('o Aditivo vem dos Aditivos do Contrato escolhido; salvar sem mexer na Data de Implantação não a envia', async () => {
    service.getById.mockResolvedValue({ data: { data: { ...CICLO_ATIVO, version: 4 } } });
    renderDrawer(CICLO_ATIVO);
    await waitFor(() => expect(lookup.contratos).toHaveBeenCalledWith({ contrato_pai_id: 40, tipo: 'ADITIVO', pageSize: 50 }));
    await waitFor(() => expect(screen.getByRole('button', { name: /^Aditivo/ })).toHaveTextContent('AD-01'));
    expect(screen.getByLabelText(/^Data de Implantação/)).toHaveValue('2026-06-10');

    fireEvent.change(screen.getByLabelText(/^Observação$/), { target: { value: 'Conferido' } });
    fireEvent.click(screen.getByRole('button', { name: 'Salvar alterações' }));
    await waitFor(() => expect(service.update).toHaveBeenCalled());
    const payload = service.update.mock.calls[0][1];
    expect(payload).toEqual(expect.objectContaining({ aditivo_id: 50, observacao: 'Conferido', version: 4 }));
    expect(payload).not.toHaveProperty('data_ativacao');
  });

  it('a Data de Implantação corrigida vai na gravação', async () => {
    service.getById.mockResolvedValue({ data: { data: { ...CICLO_ATIVO, version: 4 } } });
    renderDrawer(CICLO_ATIVO);
    const data = await screen.findByLabelText(/^Data de Implantação/);
    await waitFor(() => expect(data).toHaveValue('2026-06-10'));
    fireEvent.change(data, { target: { value: '2026-06-12' } });
    fireEvent.click(screen.getByRole('button', { name: 'Salvar alterações' }));
    await waitFor(() => expect(service.update).toHaveBeenCalledWith(1, expect.objectContaining({ data_ativacao: '2026-06-12' })));
  });

  it('a Data de Implantação gravada não pode ser apagada no ciclo Ativo', async () => {
    service.getById.mockResolvedValue({ data: { data: { ...CICLO_ATIVO, version: 4 } } });
    renderDrawer(CICLO_ATIVO);
    const data = await screen.findByLabelText(/^Data de Implantação/);
    await waitFor(() => expect(data).toHaveValue('2026-06-10'));
    fireEvent.change(data, { target: { value: '' } });
    fireEvent.click(screen.getByRole('button', { name: 'Salvar alterações' }));
    expect((await screen.findAllByText('Data de Implantação é obrigatória para Ativo.')).length).toBeGreaterThan(0);
    expect(service.update).not.toHaveBeenCalled();
  });

  it('o ciclo Ativo antigo sem Data de Implantação continua editável (a falta fica no painel do OE)', async () => {
    const antigo = { ...CICLO_ATIVO, aditivo_id: null, numero_aditivo: null, data_ativacao: null };
    service.getById.mockResolvedValue({ data: { data: { ...antigo, version: 2 } } });
    renderDrawer(antigo);
    expect(await screen.findByText(/Ainda não informada \(pendência para o OE\)/)).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText(/^Observação$/), { target: { value: 'Revisado' } });
    fireEvent.click(screen.getByRole('button', { name: 'Salvar alterações' }));
    await waitFor(() => expect(service.update).toHaveBeenCalled());
    const payload = service.update.mock.calls[0][1];
    expect(payload).toEqual(expect.objectContaining({ observacao: 'Revisado', aditivo_id: null }));
    expect(payload).not.toHaveProperty('data_ativacao');
  });
});

// ─── Bloco B12 (ABI-17): a referência da troca técnica é fixa na edição ─────────
// (o formulário do ciclo é o mesmo destes testes — os dublês já estão aqui)

describe('CicloFormDrawer — troca técnica (bloco B12, ABI-17)', () => {
  it('na edição, o ciclo substituído não é removido nem trocado', async () => {
    renderDrawer({ ...CICLO_ATIVO, troca_tecnica: 'SIM', ciclo_substituto_id: 7 });
    expect(await screen.findByText('O ciclo substituído da troca técnica não pode ser removido nem trocado.')).toBeInTheDocument();
    expect(screen.getByLabelText('Troca técnica?')).toBeDisabled();
    expect(screen.getByLabelText(/Equipamento ou ciclo substituído/)).toBeDisabled();
  });
});
