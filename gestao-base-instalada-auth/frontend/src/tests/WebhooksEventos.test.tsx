/**
 * WebhooksEventos — glossário pt-BR (UX-037), diálogos comuns (UX-009/UX-018),
 * formulário com validação completa (UX-015) e proteção de descarte (UX-014).
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor, fireEvent, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { WebhooksEventos } from '../pages/WebhooksEventos';

vi.mock('../context/AuthContext', () => ({ useAuth: vi.fn() }));
vi.mock('../services/webhookService', () => ({
  webhookService: {
    getEventCatalog: vi.fn(),
    listSubscriptions: vi.fn(),
    listDeliveries: vi.fn(),
    getHealth: vi.fn(),
    getDelivery: vi.fn(),
    retryDelivery: vi.fn(),
    cancelDelivery: vi.fn(),
    createSubscription: vi.fn(),
    updateSubscription: vi.fn(),
    toggleSubscription: vi.fn(),
    deleteSubscription: vi.fn(),
  },
}));

import { useAuth } from '../context/AuthContext';
import { webhookService } from '../services/webhookService';

const FULL = [{ module_name: 'webhook_events', can_read: true, can_create: true, can_update: true, can_delete: true, description: null }];

const SUB = {
  id: 7, business_unit_id: 1, name: 'Middleware BI', description: 'Envio ao BI', event_type: 'ciclo.criado',
  status_filter: null, filter_json: null, target_url: 'https://bi.example.com/hook', http_method: 'POST',
  headers_json: null, secret_masked: '***', signature_algorithm: 'hmac-sha256', is_active: true,
  timeout_ms: 10000, max_retries: 3, retry_strategy_json: null, created_by: 1, updated_by: 1,
  deleted_at: null, created_at: '2026-01-01T10:00:00Z', updated_at: '2026-01-01T10:00:00Z',
};

const DELIV_FAILED = {
  id: 31, subscription_id: 7, business_unit_id: 1, domain_event_id: 1, event_id: 'evt-31', event_type: 'ciclo.criado',
  payload_schema_version: '1', status: 'FAILED', attempts_count: 4, next_retry_at: null, last_error: 'HTTP 500',
  correlation_id: null, idempotency_key: 'idem-31', dispatched_at: null, created_at: '2026-01-02T10:00:00Z', updated_at: '2026-01-02T10:00:00Z',
};
const DELIV_PENDING = { ...DELIV_FAILED, id: 32, event_id: 'evt-32', status: 'PENDING', attempts_count: 0, last_error: null };

function makeAuth(perms = FULL) {
  return {
    user: { name: 'Admin', login: 'admin' },
    activeBU: { business_unit_id: 1, business_unit_name: 'BU', business_unit_code: 'B', role_id: 1, role_name: 'Admin' },
    permissions: perms,
  };
}

function renderPage() {
  return render(<MemoryRouter><WebhooksEventos /></MemoryRouter>);
}

async function openTab(name: RegExp) {
  fireEvent.mouseDown(await screen.findByRole('tab', { name }));
}

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(useAuth).mockReturnValue(makeAuth() as any);
  vi.mocked(webhookService.getEventCatalog).mockResolvedValue({ data: { data: [
    { eventType: 'ciclo.criado', description: 'Ciclo criado', aggregateType: 'ciclo' },
    { eventType: 'ativo.criado', description: 'Ativo criado', aggregateType: 'ativo' },
  ] } } as any);
  vi.mocked(webhookService.listSubscriptions).mockResolvedValue({ data: { data: { data: [SUB], total: 1 } } } as any);
  vi.mocked(webhookService.listDeliveries).mockResolvedValue({ data: { data: { data: [DELIV_FAILED, DELIV_PENDING], total: 2 } } } as any);
  vi.mocked(webhookService.getHealth).mockResolvedValue({ data: { data: { worker_enabled: true, worker_running: false, deliveries: { DELIVERED: 5, FAILED: 1 } } } } as any);
  vi.mocked(webhookService.deleteSubscription).mockResolvedValue({} as any);
  vi.mocked(webhookService.retryDelivery).mockResolvedValue({} as any);
  vi.mocked(webhookService.cancelDelivery).mockResolvedValue({} as any);
});

describe('WebhooksEventos — acesso e glossário', () => {
  it('mostra acesso negado sem permissão de leitura', async () => {
    vi.mocked(useAuth).mockReturnValue(makeAuth([]) as any);
    renderPage();
    expect(await screen.findByText('Acesso negado')).toBeInTheDocument();
    expect(webhookService.listSubscriptions).not.toHaveBeenCalled();
  });

  it('título, abas e colunas em pt-BR, sem "Subscriptions", "dispatcher", "Health" ou "Retries"', async () => {
    renderPage();
    expect(await screen.findByText('Middleware BI')).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1, name: 'Webhooks de Eventos' })).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: /Webhooks/ })).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByRole('tab', { name: /Entregas/ })).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: /Saúde do envio/ })).toBeInTheDocument();
    expect(screen.getByText('Máx. tentativas')).toBeInTheDocument();
    const texto = document.body.textContent ?? '';
    expect(texto).not.toMatch(/Subscriptions|dispatcher|Health|Retries/);
  });

  it('ações da linha têm nome acessível com o webhook (UX-011)', async () => {
    renderPage();
    await screen.findByText('Middleware BI');
    expect(screen.getByRole('button', { name: 'Editar webhook Middleware BI' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Inativar webhook Middleware BI' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Ver entregas do webhook Middleware BI' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Excluir webhook Middleware BI' })).toBeInTheDocument();
  });

  // AJ-PRJ-01/CLI-07 (bloco B08): os tipos que saíram do catálogo (projeto.cliente_vinculado, localidade.criada…) continuam nas assinaturas, com o aviso.
  it('assinatura de tipo retirado do catálogo mostra o aviso; a do tipo do catálogo, não', async () => {
    vi.mocked(webhookService.listSubscriptions).mockResolvedValue({ data: { data: { data: [
      SUB, { ...SUB, id: 8, name: 'Antigo', event_type: 'projeto.cliente_vinculado' },
    ], total: 2 } } } as any);
    renderPage();
    await screen.findByText('Antigo');
    expect(screen.getAllByText('Tipo de evento retirado do catálogo')).toHaveLength(1);
    const linha = screen.getByText('projeto.cliente_vinculado').closest('tr')!;
    expect(within(linha).getByText('Tipo de evento retirado do catálogo')).toBeInTheDocument();
  });
});

describe('WebhooksEventos — confirmações (UX-009 / UX-018)', () => {
  it('excluir webhook usa o ConfirmDialog com verbo + objeto e saída "Voltar"', async () => {
    const confirmSpy = vi.spyOn(window, 'confirm');
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Excluir webhook Middleware BI' }));

    const dialog = await screen.findByRole('alertdialog');
    expect(within(dialog).getByRole('heading', { name: 'Excluir webhook' })).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Voltar' })).toBeInTheDocument();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Excluir webhook' }));

    await waitFor(() => expect(webhookService.deleteSubscription).toHaveBeenCalledWith(7));
    expect(confirmSpy).not.toHaveBeenCalled();
    confirmSpy.mockRestore();
  });

  it('entregas mostram status por extenso e reprocessar pede confirmação', async () => {
    const confirmSpy = vi.spyOn(window, 'confirm');
    renderPage();
    await screen.findByText('Middleware BI');
    await openTab(/Entregas/);

    expect(await screen.findByText('Falhou')).toBeInTheDocument();
    expect(screen.queryByText('FAILED')).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Reprocessar entrega 31' }));
    const dialog = await screen.findByRole('alertdialog');
    expect(within(dialog).queryByText(/PENDING/)).not.toBeInTheDocument();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Reprocessar entrega' }));

    await waitFor(() => expect(webhookService.retryDelivery).toHaveBeenCalledWith(31));
    expect(confirmSpy).not.toHaveBeenCalled();
    confirmSpy.mockRestore();
  });

  it('entregas: busca única no servidor (tipo, ID do evento, webhook), Status à vista, Webhook (ID) e período em "Mais filtros"', async () => {
    renderPage();
    await screen.findByText('Middleware BI');
    await openTab(/Entregas/);
    await screen.findByText('Falhou');
    for (const antigo of ['Tipo de evento', 'ID do evento (parcial)', 'Webhook (ID)']) expect(screen.queryByLabelText(antigo)).not.toBeInTheDocument();

    fireEvent.change(screen.getByRole('searchbox', { name: 'Buscar entregas' }), { target: { value: 'evt-123' } });
    await waitFor(() => expect(webhookService.listDeliveries).toHaveBeenLastCalledWith(expect.objectContaining({ search: 'evt-123', page: 1 })));
    expect(vi.mocked(webhookService.listDeliveries).mock.calls.at(-1)?.[0]?.eventType).toBeUndefined();

    const mais = screen.getByRole('button', { name: /^Mais filtros/ });
    fireEvent.click(mais);
    fireEvent.change(screen.getByLabelText('Webhook (ID)'), { target: { value: '7' } });
    await waitFor(() => expect(webhookService.listDeliveries).toHaveBeenLastCalledWith(expect.objectContaining({ subscriptionId: 7 })));
    expect(mais).toHaveAccessibleName('Mais filtros, 1 filtro aplicado');

    fireEvent.click(screen.getByRole('button', { name: 'Limpar todos os filtros' }));
    await waitFor(() => expect(webhookService.listDeliveries).toHaveBeenLastCalledWith(
      expect.objectContaining({ search: undefined, subscriptionId: undefined })));
    expect(mais).toHaveAccessibleName('Mais filtros');
  });

  it('cancelar entrega é destrutivo, definitivo e tem saída "Voltar"', async () => {
    renderPage();
    await screen.findByText('Middleware BI');
    await openTab(/Entregas/);

    fireEvent.click(await screen.findByRole('button', { name: 'Cancelar entrega 32' }));
    const dialog = await screen.findByRole('alertdialog');
    expect(within(dialog).getByText(/definitiva/)).toBeInTheDocument();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Voltar' }));
    await waitFor(() => expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument());
    expect(webhookService.cancelDelivery).not.toHaveBeenCalled();
  });
});

describe('WebhooksEventos — formulário', () => {
  it('salvar vazio mostra todos os erros junto dos campos e não chama a API', async () => {
    renderPage();
    await screen.findByText('Middleware BI');
    fireEvent.click(screen.getByRole('button', { name: 'Novo webhook' }));

    const dialog = await screen.findByRole('dialog');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Criar webhook' }));

    await waitFor(() => {
      expect(within(dialog).getByLabelText('Nome')).toHaveAttribute('aria-invalid', 'true');
    });
    expect(within(dialog).getByLabelText('Nome')).toHaveAccessibleDescription(/Nome é obrigatório\./);
    expect(within(dialog).getByLabelText('URL de destino')).toHaveAccessibleDescription(/URL de destino é obrigatória\./);
    expect(within(dialog).getByLabelText('Segredo de assinatura')).toHaveAccessibleDescription(/O segredo é obrigatório na criação\./);
    expect(within(dialog).getByRole('alert')).toHaveTextContent('4 campos precisam de atenção');
    expect(webhookService.createSubscription).not.toHaveBeenCalled();
  });

  it('com alterações, "Cancelar" pede confirmação de descarte (UX-014)', async () => {
    renderPage();
    await screen.findByText('Middleware BI');
    fireEvent.click(screen.getByRole('button', { name: 'Novo webhook' }));

    const dialog = await screen.findByRole('dialog');
    fireEvent.change(within(dialog).getByLabelText('Nome'), { target: { value: 'Rascunho' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancelar' }));

    expect(await screen.findByText('Descartar alterações?')).toBeInTheDocument();
  });

  it('editar envia o mesmo payload de antes (sem segredo quando em branco)', async () => {
    vi.mocked(webhookService.updateSubscription).mockResolvedValue({} as any);
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Editar webhook Middleware BI' }));

    const dialog = await screen.findByRole('dialog');
    fireEvent.change(within(dialog).getByLabelText('Nome'), { target: { value: 'Middleware BI 2' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar alterações' }));

    await waitFor(() => expect(webhookService.updateSubscription).toHaveBeenCalledWith(7, {
      name: 'Middleware BI 2', description: 'Envio ao BI',
      targetUrl: 'https://bi.example.com/hook', httpMethod: 'POST',
      headersJson: null, isActive: true, timeoutMs: 10000, maxRetries: 3,
      retryStrategyJson: null, statusFilter: null, filterJson: null,
    }));
  });
});

describe('WebhooksEventos — saúde do envio', () => {
  it('mostra "Sim"/"Não" e contagens com rótulos de status', async () => {
    renderPage();
    await screen.findByText('Middleware BI');
    await openTab(/Saúde do envio/);

    expect(await screen.findByText('Envio automático habilitado')).toBeInTheDocument();
    expect(screen.getByText('Sim')).toBeInTheDocument();
    expect(screen.getByText('Não')).toBeInTheDocument();
    expect(screen.getByText('Entregue')).toBeInTheDocument();
    expect(screen.queryByText('DELIVERED')).not.toBeInTheDocument();
  });
});
