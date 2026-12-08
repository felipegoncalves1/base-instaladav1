import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';

// ─── Bloco B02 — AJ-BI-03: filial nas NFs do ciclo ────────────────────────────
// Opções só com as filiais Ativas ("Código - Descrição"); a já gravada aparece
// mesmo Inativa, com "(inativa)"; a NF de devolução escolhe a filial de entrada.

const apiGet = vi.hoisted(() => vi.fn());
vi.mock('../services/api', () => ({
  default: { get: apiGet, post: vi.fn(), put: vi.fn(), patch: vi.fn(), delete: vi.fn() },
}));

const getById = vi.hoisted(() => vi.fn());
const update = vi.hoisted(() => vi.fn());
const transicionarStatus = vi.hoisted(() => vi.fn());
vi.mock('../services/baseInstaladaService', () => ({
  baseInstaladaService: {
    getById, update, transicionarStatus, create: vi.fn(), parseNfe: vi.fn(), getDanfe: vi.fn(),
    getProximasTransicoes: vi.fn(), getStatusHistory: vi.fn(),
  },
}));

vi.mock('../services/clientesService', () => ({
  clientesService: {
    listProjetos: vi.fn().mockResolvedValue({ data: { data: [] } }),
    listContratos: vi.fn().mockResolvedValue({ data: { data: [] } }),
  },
}));

const lookupFiliais = vi.hoisted(() => vi.fn());
vi.mock('../services/lookupService', () => ({
  lookupService: { filiais: lookupFiliais },
}));

import { CicloFormDrawer } from '../components/baseInstalada/CicloFormDrawer';
import { ConfirmarDevolucaoModal } from '../components/StatusTransitionModal';

const SP01 = { id: 5, label: 'SP01 - São Paulo', meta: {} };

// Linha da lista (ciclos-por-ativo): não traz a filial nem a NF de devolução.
const LINHA = {
  id: 1, business_unit_id: 1, ciclo_codigo: 'BI-2026-000001', ativo_id: 10, cliente_id: null, projeto_id: null, contrato_id: null,
  status: 'ATIVO', situacao: 'ATIVO', monitoramento: 'SIM', troca_tecnica: 'NAO', data_inicio: '2026-06-01',
  created_at: '2026-06-01T00:00:00Z', updated_at: '2026-06-01T00:00:00Z',
};

// Detalhe: a filial de saída gravada (RJ01), inativada depois, e a NF de devolução com a filial de entrada.
const DETALHE = {
  ...LINHA, version: 3, nf_saida: '123', filial_saida_id: 7, filial_saida_codigo: 'RJ01', filial_saida_nome: 'Rio', filial_saida_status: 'INATIVO',
  nf_devolucao_numero: '77', nf_devolucao_filial_entrada_id: 7, nf_devolucao_filial_entrada_codigo: 'RJ01',
  nf_devolucao_filial_entrada_nome: 'Rio', nf_devolucao_filial_entrada_status: 'INATIVO',
};

function renderDrawer() {
  return render(
    <CicloFormDrawer
      open
      ciclo={LINHA as any}
      ativos={[{ id: 10, descricao: 'Notebook', numero_serie: 'SN-1', status: 'ATIVO' } as any]}
      canUpdate
      onClose={vi.fn()}
      onSaved={vi.fn()}
      onStatusChanged={vi.fn()}
    />,
  );
}

describe('AJ-BI-03 — filial de saída no ciclo', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    apiGet.mockImplementation((url: string) =>
      Promise.resolve({ data: { data: url === '/v1/lookups/filiais' ? [SP01] : [] } }));
    getById.mockResolvedValue({ data: { data: DETALHE } });
    update.mockResolvedValue({ data: { success: true } });
  });

  it('a filial gravada e inativada depois aparece como "RJ01 - Rio (inativa)"; as opções novas são só as Ativas', async () => {
    renderDrawer();
    const filial = await screen.findByRole('button', { name: /^Filial de saída/ });
    await waitFor(() => expect(filial).toHaveTextContent('RJ01 - Rio (inativa)'));

    fireEvent.click(filial);
    const opcoes = (await screen.findAllByRole('option')).map(o => o.textContent);
    expect(opcoes).toContain('SP01 - São Paulo');
    expect(opcoes).toContain('RJ01 - Rio (inativa)'); // só por estar gravada no ciclo
    expect(apiGet).toHaveBeenCalledWith('/v1/lookups/filiais', expect.anything());
  });

  it('alterar outro campo grava com a filial já gravada (o valor não muda)', async () => {
    renderDrawer();
    const filial = await screen.findByRole('button', { name: /^Filial de saída/ });
    await waitFor(() => expect(filial).toHaveTextContent('RJ01 - Rio (inativa)'));

    fireEvent.change(screen.getByLabelText(/^Observação$/), { target: { value: 'Conferido' } });
    fireEvent.click(screen.getByRole('button', { name: 'Salvar alterações' }));

    await waitFor(() => expect(update).toHaveBeenCalled());
    expect(update).toHaveBeenCalledWith(1, expect.objectContaining({ observacao: 'Conferido', filial_saida_id: 7, nf_saida: '123', version: 3 }));
  });

  it('a NF de devolução mostra a filial de entrada gravada com "(inativa)"', async () => {
    renderDrawer();
    const secao = await screen.findByRole('button', { name: /NF de devolução\/retorno/ });
    const conteudo = document.getElementById(secao.getAttribute('aria-controls')!)!;
    expect(within(conteudo).getByText('Filial de entrada')).toBeInTheDocument();
    expect(within(conteudo).getByText('RJ01 - Rio (inativa)')).toBeInTheDocument();
  });
});

describe('AJ-BI-03 — filial de entrada na confirmação da devolução', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    lookupFiliais.mockResolvedValue({ data: { success: true, data: [SP01] } });
    transicionarStatus.mockResolvedValue({ data: { data: { id: 1, status: 'DEVOLVIDO', situacao: 'ATIVO', proximas_transicoes: [] } } });
  });

  it('escolhe a filial de entrada entre as Ativas e envia na gravação da NF de devolução', async () => {
    const onSuccess = vi.fn();
    render(
      <ConfirmarDevolucaoModal
        cicloId={1}
        currentStatus="EM_PROCESSO_DEVOLUCAO"
        target={{ status: 'DEVOLVIDO', label: 'Devolvido', requires: [], enabled: true }}
        onSuccess={onSuccess}
        onClose={vi.fn()}
      />,
    );
    await waitFor(() => expect(lookupFiliais).toHaveBeenCalledWith({ pageSize: 200 }));

    fireEvent.click(screen.getByRole('button', { name: /^Filial de entrada/ }));
    fireEvent.click(await screen.findByRole('option', { name: 'SP01 - São Paulo' }));
    fireEvent.change(screen.getByLabelText(/Motivo da devolução/), { target: { value: 'fim' } });
    fireEvent.change(screen.getByLabelText(/Número da NF/), { target: { value: '77' } });
    fireEvent.change(screen.getByLabelText(/XML da NF de devolução/), { target: { value: '<nfe/>' } });
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar devolução' }));

    await waitFor(() => expect(transicionarStatus).toHaveBeenCalledWith(1, expect.objectContaining({
      status: 'DEVOLVIDO', nf_devolucao_numero: '77', nf_devolucao_filial_entrada_id: 5,
    })));
    await waitFor(() => expect(onSuccess).toHaveBeenCalled());
  });

  it('recusa da filial de entrada inativa aparece no modal', async () => {
    transicionarStatus.mockRejectedValue({ response: { status: 400, data: { success: false, message: 'Filial de entrada não está ativa.' } } });
    render(
      <ConfirmarDevolucaoModal
        cicloId={1}
        currentStatus="EM_PROCESSO_DEVOLUCAO"
        target={{ status: 'DEVOLVIDO', label: 'Devolvido', requires: [], enabled: true }}
        onSuccess={vi.fn()}
        onClose={vi.fn()}
      />,
    );
    fireEvent.change(screen.getByLabelText(/Motivo da devolução/), { target: { value: 'fim' } });
    fireEvent.change(screen.getByLabelText(/Número da NF/), { target: { value: '77' } });
    fireEvent.change(screen.getByLabelText(/XML da NF de devolução/), { target: { value: '<nfe/>' } });
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar devolução' }));

    expect(await screen.findByText('Filial de entrada não está ativa.')).toBeInTheDocument();
  });
});
