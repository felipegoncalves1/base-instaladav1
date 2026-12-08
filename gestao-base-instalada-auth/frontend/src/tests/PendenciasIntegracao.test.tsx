import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';

// ─── Bloco B15 — ABI-16 (Pendências de integração da aplicação) ───────────────
// As abas pela permissão que já existe, os contadores e o resumo, a entrega com falha (Reenviar), o registro de ciência (observação obrigatória), a
// recusa no recebimento, o item de importação que leva à importação e o filtro de Projeto que começa no Projeto ativo.

const sessao = vi.hoisted(() => ({
  modulos: ['webhook_events', 'eventos_dominio', 'integracoes'] as string[],
  alterar: true,
  activeProject: { id: 11, codigo: 'P1', nome: 'Projeto Um' } as { id: number; codigo: string; nome: string } | null,
}));

vi.mock('../context/AuthContext', () => ({
  useAuth: () => ({
    activeProject: sessao.activeProject,
    activeBU: { business_unit_id: 1, business_unit_name: 'BU Teste', business_unit_code: 'TST', role_id: 1, role_name: 'Administrador' },
    isGlobalAdmin: false,
    permissions: sessao.modulos.map(m => ({ module_name: m, can_read: true, can_create: false, can_update: sessao.alterar, can_delete: false })),
  }),
}));

const svc = vi.hoisted(() => ({ resumo: vi.fn(), entregas: vi.fn(), eventos: vi.fn(), importacoes: vi.fn(), recebimentos: vi.fn(), ciencia: vi.fn() }));
vi.mock('../services/pendenciasIntegracaoService', async importOriginal => ({
  ...(await importOriginal<typeof import('../services/pendenciasIntegracaoService')>()),
  pendenciasIntegracaoService: svc,
}));
const webhooks = vi.hoisted(() => ({ retryDelivery: vi.fn(), cancelDelivery: vi.fn() }));
vi.mock('../services/webhookService', () => ({ webhookService: webhooks }));
const projetosList = vi.hoisted(() => vi.fn());
vi.mock('../services/projetosService', () => ({ projetosService: { list: projetosList } }));
vi.mock('../services/api', () => ({
  default: { get: vi.fn().mockResolvedValue({ data: { data: [] } }), post: vi.fn(), put: vi.fn(), patch: vi.fn(), delete: vi.fn() },
}));

import { PendenciasIntegracao } from '../pages/PendenciasIntegracao';

const ENTREGA = {
  id: 31, event_id: 'e-31', event_type: 'conciliacao.confirmada', ciclo_id: 5, ciclo_codigo: 'BI-2026-000005', projeto_id: 11, projeto_codigo: 'P1',
  status: 'DEAD_LETTER', tentativas: 5, ultimo_erro: 'HTTP 503', criada_em: '2026-12-01T10:00:00Z', atualizada_em: '2026-12-01T11:00:00Z',
  proxima_tentativa_em: null, numero_solicitacao: '800', ciencia: null,
};
const EVENTO = {
  id: 41, event_id: 'e-41', event_type: 'ciclo.alterado', aggregate_type: 'ciclo', aggregate_id: 5, ciclo_id: 5, ciclo_codigo: 'BI-2026-000005', projeto_id: 11,
  projeto_codigo: 'P1', status: 'ERROR', mensagem: 'Falha ao montar a entrega', ocorrido_em: '2026-12-01T10:00:00Z', ciencia: null,
};
const lista = <T,>(itens: T[]) => ({ data: { success: true, data: { itens, total: itens.length, page: 1, page_size: 25 } } });

const RESUMO = {
  contadores: { entregas: 3, eventos: 2, importacoes: 0, recebimentos: 0, total: 5 }, integracao_habilitada: true,
  ultima_execucao_estado_diario: { tipo_rotulo: 'Diária', situacao: 'CONCLUIDA', situacao_rotulo: 'Concluída', iniciada_em: '2026-12-07T05:00:00Z' },
  solicitacoes_atrasadas: 4, projeto_ativo_id: 11, pode_agir_entregas: true, pode_ciencia_eventos: true, pode_ciencia_recebimentos: true,
};

const renderPagina = () => render(<MemoryRouter><PendenciasIntegracao /></MemoryRouter>);

beforeEach(() => {
  vi.clearAllMocks();
  sessao.modulos = ['webhook_events', 'eventos_dominio', 'integracoes'];
  sessao.alterar = true;
  sessao.activeProject = { id: 11, codigo: 'P1', nome: 'Projeto Um' };
  svc.resumo.mockResolvedValue({ data: { success: true, data: RESUMO } });
  svc.entregas.mockResolvedValue(lista([ENTREGA]));
  svc.eventos.mockResolvedValue(lista([EVENTO]));
  svc.importacoes.mockResolvedValue(lista([{ id: 61, importacao_id: 7, importacao_externa: 'LOTE-7', item_externo: 'IT-1', projeto_id: 11, projeto_codigo: 'P1',
    part_number: 'PN-X', mensagem: 'Modelo sem Código do Produto.', atualizado_em: '2026-12-01T10:00:00Z' }]));
  svc.recebimentos.mockResolvedValue(lista([{ id: 71, numero_solicitacao: '900', versao: 3, tipo_operacao: 'MUDANCA_STATUS', http_status: 400,
    motivo: 'Status novo é obrigatório.', recebida_em: '2026-12-01T10:00:00Z', ciencia: null }]));
  svc.ciencia.mockResolvedValue({ data: { success: true, data: { observacao: 'ok', usuario: 'Admin', em: '2026-12-07T10:00:00Z' } } });
  webhooks.retryDelivery.mockResolvedValue({ data: { success: true } });
  projetosList.mockResolvedValue({ data: { data: { data: [{ id: 11, codigo_projeto: 'P1', nome_projeto: 'Projeto Um' }, { id: 12, codigo_projeto: 'P2', nome_projeto: 'Projeto Dois' }] } } });
});

describe('ABI-16 — Pendências de integração', () => {
  it('contadores das abas e o resumo; a entrega esgotada com o ciclo, as tentativas e o último erro; Reenviar volta à fila', async () => {
    renderPagina();
    expect(await screen.findByText('HTTP 503')).toBeInTheDocument();
    expect(screen.getByText('BI-2026-000005')).toBeInTheDocument();
    expect(screen.getByText('Solicitação nº 800')).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: /Entregas com falha/ })).toHaveTextContent('3');
    expect(screen.getByRole('tab', { name: /Eventos com erro/ })).toHaveTextContent('2');
    expect(screen.getByText('Habilitada')).toBeInTheDocument();
    expect(screen.getByText(/Diária em .* · Concluída/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: '4' })).toHaveAttribute('href', '/solicitacoes-oe?somente_atrasadas=1');

    fireEvent.click(screen.getByRole('button', { name: 'Reenviar a entrega 31' }));
    await waitFor(() => expect(webhooks.retryDelivery).toHaveBeenCalledWith(31));
    await waitFor(() => expect(svc.entregas).toHaveBeenCalledTimes(2));
  });

  it('o filtro de Projeto começa no Projeto ativo; limpando, a lista vem de todos os Projetos da abrangência', async () => {
    renderPagina();
    await waitFor(() => expect(svc.entregas).toHaveBeenCalledWith(expect.objectContaining({ projeto_id: 11 })));
    const projeto = await screen.findByLabelText('Projeto');
    await waitFor(() => expect(within(projeto).getByRole('option', { name: 'P2 — Projeto Dois' })).toBeInTheDocument());
    fireEvent.change(projeto, { target: { value: '' } });
    await waitFor(() => expect(svc.entregas).toHaveBeenLastCalledWith(expect.not.objectContaining({ projeto_id: expect.anything() })));
  });

  it('sem webhook_events consultar, a aba Entregas com falha não aparece', async () => {
    sessao.modulos = ['eventos_dominio'];
    renderPagina();
    expect(await screen.findByText('Falha ao montar a entrega')).toBeInTheDocument();
    expect(screen.queryByRole('tab', { name: /Entregas com falha/ })).not.toBeInTheDocument();
    expect(svc.entregas).not.toHaveBeenCalled();
  });

  it('a ciência exige a observação; registrada, a lista recarrega (o item sai da lista padrão)', async () => {
    sessao.modulos = ['eventos_dominio', 'webhook_events'];
    renderPagina();
    fireEvent.mouseDown(await screen.findByRole('tab', { name: /Eventos com erro/ }));
    fireEvent.click(await screen.findByRole('button', { name: 'Registrar ciência do item 41' }));
    const dialogo = await screen.findByRole('alertdialog');
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Registrar ciência' }));
    expect(await within(dialogo).findByText('Informe a observação da ciência.')).toBeInTheDocument();
    expect(svc.ciencia).not.toHaveBeenCalled();
    fireEvent.change(within(dialogo).getByLabelText(/Observação/), { target: { value: 'Evento antigo' } });
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Registrar ciência' }));
    await waitFor(() => expect(svc.ciencia).toHaveBeenCalledWith('eventos', 41, 'Evento antigo'));
    await waitFor(() => expect(svc.eventos).toHaveBeenCalledTimes(2));
  });

  it('"Com ciência" filtra os itens com ciência; a recusa no recebimento mostra o Nº, a versão e o motivo; a importação abre para reparar', async () => {
    sessao.modulos = ['integracoes'];
    renderPagina();
    const link = await screen.findByRole('link', { name: 'Abrir a importação para reparar' });
    expect(link).toHaveAttribute('href', '/integracoes/escopo-contratado?importacao=7');
    fireEvent.mouseDown(screen.getByRole('tab', { name: /Solicitações do OE recusadas no recebimento/ }));
    expect(await screen.findByText('900 · v3')).toBeInTheDocument();
    expect(screen.getByText('Status novo é obrigatório.')).toBeInTheDocument();
    // "Com ciência" fica em "Mais filtros" (padrão global de filtros).
    expect(screen.queryByLabelText(/Com ciência/)).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /^Mais filtros/ }));
    fireEvent.click(screen.getByLabelText(/Com ciência/));
    await waitFor(() => expect(svc.recebimentos).toHaveBeenLastCalledWith(expect.objectContaining({ com_ciencia: true })));
    expect(screen.getByRole('button', { name: /^Mais filtros/ })).toHaveAccessibleName('Mais filtros, 1 filtro aplicado');
  });

  it('padrão de filtros: busca única (tipo, ciclo, série...) com espera, Projeto à vista, período e "Com ciência" em "Mais filtros", e "Limpar todos os filtros"', async () => {
    renderPagina();
    await waitFor(() => expect(svc.entregas).toHaveBeenCalledWith(expect.objectContaining({ projeto_id: 11 })));
    for (const antigo of ['Tipo de evento', 'Ciclo', 'Ativo']) expect(screen.queryByLabelText(antigo)).not.toBeInTheDocument();
    const busca = screen.getByRole('searchbox', { name: 'Buscar pendências' });
    fireEvent.change(busca, { target: { value: 'B' } });
    fireEvent.change(busca, { target: { value: 'BI-2026-000001' } });
    await waitFor(() => expect(svc.entregas).toHaveBeenLastCalledWith(expect.objectContaining({ busca: 'BI-2026-000001', page: 1 })));
    expect(svc.entregas.mock.calls.map(([f]) => (f as { busca?: string }).busca)).not.toContain('B');

    const mais = screen.getByRole('button', { name: /^Mais filtros/ });
    fireEvent.click(mais);
    const painel = screen.getByRole('group', { name: 'Mais filtros' });
    fireEvent.change(within(painel).getByLabelText('De'), { target: { value: '2026-12-01' } });
    await waitFor(() => expect(svc.entregas).toHaveBeenLastCalledWith(expect.objectContaining({ de: '2026-12-01' })));
    expect(mais).toHaveAccessibleName('Mais filtros, 1 filtro aplicado');

    fireEvent.click(screen.getByRole('button', { name: 'Limpar todos os filtros' }));
    await waitFor(() => {
      const f = svc.entregas.mock.calls.at(-1)?.[0] as Record<string, unknown>;
      expect(f.busca).toBeUndefined();
      expect(f.de).toBeUndefined();
      expect(f.projeto_id).toBeUndefined();
    });
    expect(busca).toHaveValue('');
    expect(mais).toHaveAccessibleName('Mais filtros');
  });

  it('sem nenhuma das permissões, "Sem acesso" e nada é consultado', async () => {
    sessao.modulos = [];
    renderPagina();
    expect(await screen.findByText('Sem acesso')).toBeInTheDocument();
    expect(svc.resumo).not.toHaveBeenCalled();
  });
});
