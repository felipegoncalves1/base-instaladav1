import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';

// ─── Bloco B12 — ABI-08 (Troca de Endereço), ABI-09 (Mudar Contrato ou Projeto) e ABI-17 (troca técnica) ───
// As ações que a tela oferece (pelo status e pelos ciclos do mesmo Ativo), a trava do
// destino da Troca de Endereço ainda não efetivada, o aviso da conclusão, os diálogos de
// cada operação (campos, resumo, chamada e erros do servidor) e o detalhe do ciclo com a
// origem, os derivados e os dois sentidos da troca técnica.

const service = vi.hoisted(() => ({
  trocaEndereco: vi.fn(), concluirTrocaEndereco: vi.fn(), desistirTrocaEndereco: vi.fn(), converterTrocaEnderecoDevolucao: vi.fn(),
  mudarVinculo: vi.fn(), trocaTecnica: vi.fn(), getConferenciaOe: vi.fn(), getDanfe: vi.fn(),
}));
vi.mock('../services/baseInstaladaService', () => ({ baseInstaladaService: service }));

const lookup = vi.hoisted(() => ({ lojasCiclo: vi.fn(), contratos: vi.fn(), projetos: vi.fn(), ativos: vi.fn() }));
vi.mock('../services/lookupService', () => ({ lookupService: lookup }));

vi.mock('../components/HistoryTimeline', () => ({ HistorySection: () => null }));

import { MovimentacaoDialogs } from '../components/baseInstalada/MovimentacaoDialogs';
import { CicloDetailDrawer } from '../components/baseInstalada/CicloDialogs';
import { AtivoDetailPanel } from '../components/baseInstalada/AtivoPanels';
import { acoesDeMovimentacao, avisoDaTroca, destinoNaoEfetivado } from '../utils/movimentacoes';
import type { AtivoComCiclos, Ciclo } from '../services/baseInstaladaService';
import type { MovimentacaoAlvo } from '../components/baseInstalada/MovimentacaoDialogs';

const ciclo = (over: Partial<Ciclo>): Ciclo => ({
  id: 1, business_unit_id: 1, ciclo_codigo: 'BI-2026-000001', ativo_id: 10, cliente_id: 100, projeto_id: 20, contrato_id: 30, id_pricing: null,
  numero_serial_logico: null, status: 'ATIVO', status_operacional: null, situacao: 'ATIVO', monitoramento: 'SIM', motivo_monitoramento: null,
  nf_saida: null, xml_nf: null, nf_devolucao: null, troca_tecnica: 'NAO', ciclo_substituto_id: null, observacao: null, localizacao: null,
  valor_amortizacao: null, parcela_total: null, parcela_atual: null, saldo_residual: null, data_inicio: '2026-02-01', data_fim: null,
  created_at: '2026-02-01T10:00:00Z', updated_at: '2026-02-01T10:00:00Z', codigo_projeto: 'PRJ-1', projeto_nome: 'Projeto 1', version: 3,
  ...over,
});

const origemEmMovimentacao = ciclo({ id: 1, ciclo_codigo: 'BI-2026-000001', status: 'EM_MOVIMENTACAO' });
const destinoPendente = ciclo({ id: 2, ciclo_codigo: 'BI-2026-000002', status: 'PENDENTE', cliente_id: 101, ciclo_origem_id: 1,
  motivo_movimentacao: 'TROCA_ENDERECO', data_saida_localidade_origem: '2026-11-10' });
const TODAS = { canCreate: true, canUpdate: true };

beforeEach(() => {
  vi.clearAllMocks();
  lookup.lojasCiclo.mockResolvedValue({ data: { success: true, data: [
    { id: 100, label: '000100/01 — Loja Origem', meta: {} }, { id: 101, label: '000200/01 — Loja Norte', meta: {} },
  ] } });
  lookup.contratos.mockResolvedValue({ data: { success: true, data: [
    { id: 30, label: 'CT-001', meta: {} }, { id: 31, label: 'CT-002', meta: {} },
  ] } });
  lookup.projetos.mockResolvedValue({ data: { success: true, data: [{ id: 20, label: 'PRJ-1 - Projeto 1', meta: {} }, { id: 21, label: 'PRJ-2 - Projeto 2', meta: {} }] } });
  lookup.ativos.mockResolvedValue({ data: { success: true, data: [{ id: 10, label: 'Notebook 1', meta: {} }, { id: 11, label: 'Notebook 2', meta: {} }] } });
  service.getConferenciaOe.mockResolvedValue({ data: { success: true, data: { ciclo_id: 1, ciclo_codigo: 'x', status: 'ATIVO', pendencias: [] } } });
});

const dialog = () => screen.getByRole('alertdialog');

async function escolher(rotulo: RegExp, opcao: string) {
  fireEvent.click(within(dialog()).getByRole('button', { name: rotulo }));
  fireEvent.click(await screen.findByRole('option', { name: opcao }));
}

describe('Movimentações — o que a tela oferece', () => {
  it('ciclo Ativo: Troca de Endereço e Mudar Contrato ou Projeto com alterar; a troca técnica exige incluir e alterar', () => {
    const ativo = ciclo({});
    expect(acoesDeMovimentacao(ativo, [ativo], TODAS)).toEqual(['troca-endereco', 'mudar-vinculo', 'troca-tecnica']);
    expect(acoesDeMovimentacao(ativo, [ativo], { canCreate: false, canUpdate: true })).toEqual(['troca-endereco', 'mudar-vinculo']);
    expect(acoesDeMovimentacao(ativo, [ativo], { canCreate: true, canUpdate: false })).toEqual([]);
    expect(acoesDeMovimentacao(ciclo({ status: 'PENDENTE' }), [], TODAS)).toEqual([]);
  });

  it('origem Em movimentação: desistir (destino não efetivado) ou concluir (destino Ativo) e converter; o destino travado só desiste', () => {
    const ciclos = [origemEmMovimentacao, destinoPendente];
    expect(acoesDeMovimentacao(origemEmMovimentacao, ciclos, TODAS)).toEqual(['desistir-troca', 'converter-devolucao']);
    expect(acoesDeMovimentacao(destinoPendente, ciclos, TODAS)).toEqual(['desistir-troca']);
    expect(destinoNaoEfetivado(destinoPendente, ciclos)).toBe(true);
    expect(avisoDaTroca(ciclos)).toBeNull();

    const destinoAtivo = { ...destinoPendente, status: 'ATIVO' };
    expect(acoesDeMovimentacao(origemEmMovimentacao, [origemEmMovimentacao, destinoAtivo], TODAS)).toEqual(['concluir-troca', 'converter-devolucao']);
    expect(destinoNaoEfetivado(destinoAtivo, [origemEmMovimentacao, destinoAtivo])).toBe(false);
    expect(avisoDaTroca([origemEmMovimentacao, destinoAtivo])?.destino.id).toBe(2);
    // O destino Cancelado (desistência anterior) não conta.
    expect(acoesDeMovimentacao(origemEmMovimentacao, [origemEmMovimentacao, { ...destinoPendente, status: 'CANCELADO' }], TODAS)).toEqual(['converter-devolucao']);
  });
});

describe('Painel do ativo com a Troca de Endereço em andamento', () => {
  const grupo = (ciclos: Ciclo[]): AtivoComCiclos => ({
    ativo_id: 10, descricao: 'Notebook 1', numero_serie: 'SN-1', numero_serie_logico: null, patrimonio: null, status_ativo: 'ATIVO', tipo_ativo: null,
    fabricante: null, modelo: null, total_ciclos: ciclos.length, status_atual: ciclos[0].status, projeto_id_atual: 20, projeto_codigo_atual: 'PRJ-1',
    projeto_nome_atual: 'Projeto 1', ciclos,
  } as unknown as AtivoComCiclos);

  const renderPanel = (ciclos: Ciclo[], onMovimentar = vi.fn()) => {
    render(
      <MemoryRouter>
        <AtivoDetailPanel grupo={grupo(ciclos)} tab="visao-geral" onTabChange={vi.fn()}
          perm={{ canRead: true, canCreate: true, canUpdate: true, canDelete: true }} timelines={new Map()} onToggleTimeline={vi.fn()}
          onRetryTimeline={vi.fn()} onOpenDetail={vi.fn()} onCreate={vi.fn()} onEdit={vi.fn()} onEncerrar={vi.fn()} onCancelar={vi.fn()}
          onMovimentar={onMovimentar} onBack={vi.fn()} />
      </MemoryRouter>,
    );
    return onMovimentar;
  };

  it('o destino não efetivado não oferece Encerrar nem Cancelar; o menu traz a desistência e a conversão da origem', async () => {
    const onMovimentar = renderPanel([destinoPendente, origemEmMovimentacao]);
    fireEvent.keyDown(await screen.findByRole('button', { name: 'Mais ações' }), { key: 'ArrowDown' });
    const itens = within(await screen.findByRole('menu')).getAllByRole('menuitem').map(i => i.textContent);
    expect(itens).toEqual(['Novo ciclo deste ativo', 'Desistir da Troca de Endereço', 'Converter em devolução (BI-2026-000001)']);
    expect(itens).not.toContain('Encerrar ciclo');
    expect(itens).not.toContain('Cancelar ciclo');
    fireEvent.click(screen.getByRole('menuitem', { name: 'Converter em devolução (BI-2026-000001)' }));
    expect(onMovimentar).toHaveBeenCalledWith('converter-devolucao', origemEmMovimentacao);
  });

  it('com o destino Ativo, mostra o aviso "destino ativo — encerre o ciclo de origem" com a conclusão', () => {
    const destinoAtivo = { ...destinoPendente, status: 'ATIVO' };
    const onMovimentar = renderPanel([destinoAtivo, origemEmMovimentacao]);
    const aviso = screen.getByText('Troca de Endereço: destino ativo — encerre o ciclo de origem').closest('[role="status"]') as HTMLElement;
    expect(aviso).toHaveTextContent('Troca de Endereço: destino ativo — encerre o ciclo de origem');
    expect(aviso).toHaveTextContent('BI-2026-000001 → BI-2026-000002');
    fireEvent.click(within(aviso).getByRole('button', { name: 'Concluir Troca de Endereço' }));
    expect(onMovimentar).toHaveBeenCalledWith('concluir-troca', origemEmMovimentacao);
    expect(screen.getByText('Troca de Endereço', { selector: 'p' })).toBeInTheDocument(); // o motivo do ciclo atual (o destino)
  });
});

describe('Diálogos das movimentações', () => {
  const abrir = (acao: MovimentacaoAlvo) => {
    const onDone = vi.fn();
    render(<MovimentacaoDialogs alvo={acao} onClose={vi.fn()} onDone={onDone} />);
    return onDone;
  };

  it('Troca de Endereço: exige a loja; envia loja, Data de Saída, status e versão; mostra o erro do servidor no campo', async () => {
    const ativo = ciclo({});
    const onDone = abrir({ acao: 'troca-endereco', ciclo: ativo, ciclos: [ativo] });
    expect(within(dialog()).getByRole('heading', { name: 'Troca de Endereço' })).toBeInTheDocument();
    expect(dialog()).toHaveTextContent('passará para Em movimentação');

    fireEvent.click(within(dialog()).getByRole('button', { name: 'Registrar Troca de Endereço' }));
    expect(await within(dialog()).findByText('Informe a loja de destino.')).toBeInTheDocument();
    expect(service.trocaEndereco).not.toHaveBeenCalled();

    // A loja de origem não aparece entre as opções.
    fireEvent.click(within(dialog()).getByRole('button', { name: /Loja de destino/ }));
    expect(await screen.findByRole('option', { name: '000200/01 — Loja Norte' })).toBeInTheDocument();
    expect(screen.queryByRole('option', { name: '000100/01 — Loja Origem' })).toBeNull();
    fireEvent.click(screen.getByRole('option', { name: '000200/01 — Loja Norte' }));
    fireEvent.change(within(dialog()).getByLabelText(/Data de Saída da Localidade de Origem/), { target: { value: '2026-02-28' } });

    service.trocaEndereco.mockRejectedValueOnce({ response: { data: { error: {
      message: 'A Data de Saída da Localidade de Origem não pode ser anterior à Data de Implantação.',
      details: [{ field: 'data_saida', message: 'A Data de Saída da Localidade de Origem não pode ser anterior à Data de Implantação.' }],
    } } } });
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Registrar Troca de Endereço' }));
    await waitFor(() => expect(within(dialog()).getAllByText('A Data de Saída da Localidade de Origem não pode ser anterior à Data de Implantação.')).toHaveLength(2));
    expect(service.trocaEndereco).toHaveBeenCalledWith(1, { cliente_id: 101, data_saida: '2026-02-28', status_destino: 'PENDENTE', version: 3 });

    service.trocaEndereco.mockResolvedValueOnce({ data: { success: true, data: { outro: { id: 5, ciclo_codigo: 'BI-2026-000005', status: 'PENDENTE' } } } });
    fireEvent.change(within(dialog()).getByLabelText(/Data de Saída da Localidade de Origem/), { target: { value: '2026-11-10' } });
    fireEvent.change(within(dialog()).getByLabelText('Status do ciclo de destino'), { target: { value: 'ATIVO' } });
    fireEvent.change(within(dialog()).getByLabelText(/Data de Implantação do destino/), { target: { value: '2026-11-12' } });
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Registrar Troca de Endereço' }));
    await waitFor(() => expect(onDone).toHaveBeenCalled());
    expect(service.trocaEndereco).toHaveBeenLastCalledWith(1, { cliente_id: 101, data_saida: '2026-11-10', status_destino: 'ATIVO',
      data_ativacao: '2026-11-12', version: 3 });
  });

  it('desistência exige a justificativa e envia pelo ciclo aberto; a conversão exige o motivo', async () => {
    const onDone = abrir({ acao: 'desistir-troca', ciclo: destinoPendente, ciclos: [origemEmMovimentacao, destinoPendente] });
    expect(dialog()).toHaveTextContent('BI-2026-000002 passará para Cancelado');
    expect(dialog()).toHaveTextContent('BI-2026-000001 voltará a Ativo');
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Desistir da Troca de Endereço' }));
    expect(await within(dialog()).findByText('Informe a justificativa da desistência.')).toBeInTheDocument();
    service.desistirTrocaEndereco.mockResolvedValueOnce({ data: { success: true } });
    fireEvent.change(within(dialog()).getByLabelText(/Justificativa da desistência/), { target: { value: 'Cliente desistiu' } });
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Desistir da Troca de Endereço' }));
    await waitFor(() => expect(onDone).toHaveBeenCalled());
    expect(service.desistirTrocaEndereco).toHaveBeenCalledWith(2, { justificativa: 'Cliente desistiu', version: 3 });
  });

  it('conversão em devolução e conclusão chamam as rotas da origem', async () => {
    const onDone = abrir({ acao: 'converter-devolucao', ciclo: origemEmMovimentacao, ciclos: [origemEmMovimentacao, destinoPendente] });
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Converter em devolução' }));
    expect(await within(dialog()).findByText('Informe o motivo da solicitação de devolução.')).toBeInTheDocument();
    service.converterTrocaEnderecoDevolucao.mockResolvedValueOnce({ data: { success: true } });
    fireEvent.change(within(dialog()).getByLabelText(/Motivo da devolução/), { target: { value: 'Voltou para a base' } });
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Converter em devolução' }));
    await waitFor(() => expect(onDone).toHaveBeenCalled());
    expect(service.converterTrocaEnderecoDevolucao).toHaveBeenCalledWith(1, { motivo: 'Voltou para a base', version: 3 });
  });

  it('conclusão: o servidor recusa sem o destino Ativo e a mensagem aparece no diálogo', async () => {
    abrir({ acao: 'concluir-troca', ciclo: origemEmMovimentacao, ciclos: [origemEmMovimentacao, { ...destinoPendente, status: 'ATIVO' }] });
    expect(dialog()).toHaveTextContent('com o motivo "Troca de Endereço"');
    service.concluirTrocaEndereco.mockRejectedValueOnce({ response: { data: { error: { message: 'Não há Troca de Endereço em andamento neste ciclo.' } } } });
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Concluir Troca de Endereço' }));
    expect(await within(dialog()).findByText('Não há Troca de Endereço em andamento neste ciclo.')).toBeInTheDocument();
    expect(service.concluirTrocaEndereco).toHaveBeenCalledWith(1, { version: 3 });
  });

  it('Mudar Contrato ou Projeto: o Contrato novo do mesmo Projeto, com a data efetiva', async () => {
    const ativo = ciclo({});
    const onDone = abrir({ acao: 'mudar-vinculo', ciclo: ativo, ciclos: [ativo] });
    expect(dialog()).toHaveTextContent('Mudança de Contrato');
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Registrar mudança' }));
    expect(await within(dialog()).findByText('Informe o Contrato novo.')).toBeInTheDocument();
    const contrato = within(dialog()).getByLabelText(/Contrato novo/) as HTMLSelectElement;
    await waitFor(() => expect(Array.from(contrato.options).map(o => o.textContent)).toEqual(['Selecione o Contrato', 'CT-002'])); // o atual fica fora
    fireEvent.change(contrato, { target: { value: '31' } });
    fireEvent.change(within(dialog()).getByLabelText(/Data efetiva da mudança/), { target: { value: '2026-11-01' } });
    service.mudarVinculo.mockResolvedValueOnce({ data: { success: true, data: { outro: { id: 9, ciclo_codigo: 'BI-2026-000009', status: 'ATIVO' } } } });
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Registrar mudança' }));
    await waitFor(() => expect(onDone).toHaveBeenCalled());
    expect(service.mudarVinculo).toHaveBeenCalledWith(1, { contrato_id: 31, data_efetiva: '2026-11-01', version: 3 });
    expect(lookup.contratos).toHaveBeenCalledWith({ projeto_id: 20, tipo: 'CONTRATO', pageSize: 50 });
  });

  it('Mudar Contrato ou Projeto: escolher outro Projeto envia o Projeto e muda o resumo', async () => {
    const ativo = ciclo({});
    abrir({ acao: 'mudar-vinculo', ciclo: ativo, ciclos: [ativo] });
    await escolher(/Projeto/, 'PRJ-2 - Projeto 2');
    expect(dialog()).toHaveTextContent('Mudança de Projeto');
    const contrato = within(dialog()).getByLabelText(/Contrato novo/) as HTMLSelectElement;
    await waitFor(() => expect(contrato.options.length).toBe(3));
    fireEvent.change(contrato, { target: { value: '30' } });
    service.mudarVinculo.mockResolvedValueOnce({ data: { success: true, data: { outro: null } } });
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Registrar mudança' }));
    await waitFor(() => expect(service.mudarVinculo).toHaveBeenCalled());
    expect(service.mudarVinculo.mock.calls[0][1]).toMatchObject({ projeto_id: 21, contrato_id: 30 });
  });

  it('troca técnica: o Ativo novo (outro), a data e o status do ciclo novo', async () => {
    const ativo = ciclo({});
    const onDone = abrir({ acao: 'troca-tecnica', ciclo: ativo, ciclos: [ativo] });
    expect(dialog()).toHaveTextContent('Em processo de devolução');
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Registrar troca técnica' }));
    expect(await within(dialog()).findByText('Informe o Ativo novo.')).toBeInTheDocument();
    fireEvent.click(within(dialog()).getByRole('button', { name: /Ativo novo/ }));
    expect(await screen.findByRole('option', { name: 'Notebook 2' })).toBeInTheDocument();
    expect(screen.queryByRole('option', { name: 'Notebook 1' })).toBeNull(); // o próprio Ativo do substituído fica fora
    fireEvent.click(screen.getByRole('option', { name: 'Notebook 2' }));
    fireEvent.change(within(dialog()).getByLabelText(/Data da troca técnica/), { target: { value: '2026-11-25' } });
    fireEvent.change(within(dialog()).getByLabelText('Status do ciclo novo'), { target: { value: 'EM_IMPLANTACAO' } });
    service.trocaTecnica.mockResolvedValueOnce({ data: { success: true, data: { id: 12, ciclo_codigo: 'BI-2026-000012' } } });
    fireEvent.click(within(dialog()).getByRole('button', { name: 'Registrar troca técnica' }));
    await waitFor(() => expect(onDone).toHaveBeenCalled());
    expect(service.trocaTecnica).toHaveBeenCalledWith(1, { ativo_id: 11, status: 'EM_IMPLANTACAO', data_troca: '2026-11-25', monitoramento: 'SIM', version: 3 });
  });
});

describe('Detalhe do ciclo com a movimentação', () => {
  it('mostra a origem, o motivo, a Data de Saída, os derivados e os dois sentidos da troca técnica, com links', () => {
    const onOpenCiclo = vi.fn();
    const item = ciclo({
      id: 2, ciclo_codigo: 'BI-2026-000002', status: 'ATIVO', ciclo_origem_id: 1, ciclo_origem_codigo: 'BI-2026-000001',
      motivo_movimentacao: 'TROCA_ENDERECO', data_saida_localidade_origem: '2026-11-10', troca_tecnica: 'SIM', ciclo_substituto_id: 7,
      substituido_por_id: 8, substituido_por_codigo: 'BI-2026-000008',
      ciclos_derivados: [{ id: 9, ciclo_codigo: 'BI-2026-000009', status: 'PENDENTE', motivo_movimentacao: 'DEVOLUCAO_CICLO_NOVO' }],
      troca_endereco: { papel: 'DESTINO', origem_id: 1, origem_codigo: 'BI-2026-000001', origem_status: 'EM_MOVIMENTACAO', destino_id: 2,
        destino_codigo: 'BI-2026-000002', destino_status: 'ATIVO', efetivada: true, aviso: null },
    });
    (item as Ciclo & Record<string, unknown>).ciclo_substituido_codigo = 'BI-2026-000007';
    render(<CicloDetailDrawer open loading={false} item={item} onClose={vi.fn()} onOpenCiclo={onOpenCiclo} />);

    expect(screen.getByText('Motivo da movimentação').nextSibling).toHaveTextContent('Troca de Endereço');
    expect(screen.getByText('Data de Saída da Localidade de Origem').nextSibling).toHaveTextContent('10/11/2026');
    fireEvent.click(screen.getByRole('button', { name: 'BI-2026-000001' }));
    expect(onOpenCiclo).toHaveBeenLastCalledWith(1);
    expect(screen.getByText(/Substitui o ciclo/)).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'BI-2026-000007' }));
    expect(onOpenCiclo).toHaveBeenLastCalledWith(7);
    expect(screen.getByText(/Substituído pelo ciclo/)).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'BI-2026-000008' }));
    expect(onOpenCiclo).toHaveBeenLastCalledWith(8);
    const derivados = screen.getByText('Ciclos que nasceram deste').nextSibling as HTMLElement;
    expect(derivados).toHaveTextContent('Devolução com ciclo novo');
    fireEvent.click(within(derivados).getByRole('button', { name: 'BI-2026-000009' }));
    expect(onOpenCiclo).toHaveBeenLastCalledWith(9);
  });

  it('a origem Em movimentação com o destino Ativo mostra o aviso da conclusão', () => {
    const item = ciclo({ status: 'EM_MOVIMENTACAO', troca_endereco: { papel: 'ORIGEM', origem_id: 1, origem_codigo: 'BI-2026-000001',
      origem_status: 'EM_MOVIMENTACAO', destino_id: 2, destino_codigo: 'BI-2026-000002', destino_status: 'ATIVO', efetivada: true,
      aviso: 'Troca de Endereço: destino ativo — encerre o ciclo de origem' } });
    render(<CicloDetailDrawer open loading={false} item={item} onClose={vi.fn()} />);
    expect(screen.getByText('Troca de Endereço: destino ativo — encerre o ciclo de origem')).toBeInTheDocument();
  });
});
