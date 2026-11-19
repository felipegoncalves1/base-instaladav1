import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor, fireEvent } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { EventosDominio } from '../pages/EventosDominio';

vi.mock('../context/AuthContext', () => ({ useAuth: vi.fn() }));
vi.mock('../services/api', () => ({ default: { get: vi.fn() } }));

import { useAuth } from '../context/AuthContext';
import api from '../services/api';

const MOCK_BU = { business_unit_id: 1, business_unit_name: 'BU', business_unit_code: 'B', role_id: 1, role_name: 'Admin' };
const WITH_PERM = [{ module_name: 'eventos_dominio', can_read: true, can_create: false, can_update: false, can_delete: false, description: null }];
const NO_PERM: any[] = [];

const MOCK_EVENTS = {
  data: {
    data: {
      data: [
        { id: 1, event_id: 'uuid-1', event_type: 'ciclo.criado', aggregate_type: 'ciclo', aggregate_id: 100, business_unit_id: 1, actor_type: 'USER', source: 'WEB_APP', occurred_at: '2026-01-01T10:00:00Z', status: 'RECORDED', cliente_id: null, projeto_id: null, contrato_id: null, ativo_id: null, ciclo_id: 100, localidade_id: null, actor_user_id: 1 },
        { id: 2, event_id: 'uuid-2', event_type: 'ativo.criado', aggregate_type: 'ativo', aggregate_id: 55, business_unit_id: 1, actor_type: 'USER', source: 'WEB_APP', occurred_at: '2026-01-01T11:00:00Z', status: 'PROCESSED', cliente_id: null, projeto_id: null, contrato_id: null, ativo_id: 55, ciclo_id: null, localidade_id: null, actor_user_id: 1 },
      ],
      total: 2,
      page: 1,
      pageSize: 20,
    },
  },
};

function makeAuth(perms = WITH_PERM) {
  return {
    user: { name: 'Admin', login: 'admin' },
    activeBU: MOCK_BU,
    permissions: perms,
    logout: vi.fn(),
    selectBU: vi.fn(),
    requiresBusinessUnitSelection: false,
    token: 'tok',
    loading: false,
    sessionInactivityMinutes: 30,
  };
}

function renderPage() {
  return render(<MemoryRouter><EventosDominio /></MemoryRouter>);
}

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(useAuth).mockReturnValue(makeAuth() as any);
  vi.mocked(api.get).mockResolvedValue(MOCK_EVENTS as any);
});

describe('EventosDominio — permissões', () => {
  it('mostra acesso negado sem permissão', async () => {
    vi.mocked(useAuth).mockReturnValue(makeAuth(NO_PERM) as any);
    renderPage();
    await waitFor(() => expect(screen.getByText(/Acesso negado/i)).toBeInTheDocument());
  });

  it('mostra tela com permissão read', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('Eventos de Domínio')).toBeInTheDocument());
  });

  it('não chama API sem permissão', async () => {
    vi.mocked(useAuth).mockReturnValue(makeAuth(NO_PERM) as any);
    renderPage();
    await waitFor(() => screen.getByText(/Acesso negado/i));
    expect(vi.mocked(api.get)).not.toHaveBeenCalled();
  });
});

describe('EventosDominio — listagem', () => {
  it('lista eventos após carregar', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('ciclo.criado')).toBeInTheDocument();
      expect(screen.getByText('ativo.criado')).toBeInTheDocument();
    });
  });

  it('mostra aggregate_type', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('ciclo')).toBeInTheDocument());
  });

  it('mostra estado vazio quando não há eventos', async () => {
    vi.mocked(api.get).mockResolvedValue({ data: { data: { data: [], total: 0, page: 1, pageSize: 20 } } } as any);
    renderPage();
    await waitFor(() => expect(screen.getByText(/Nenhum evento encontrado/i)).toBeInTheDocument());
  });
});

describe('EventosDominio — filtros', () => {
  it('mostra campo de busca por tipo', async () => {
    renderPage();
    await waitFor(() => screen.getByText('ciclo.criado'));
    expect(screen.getByPlaceholderText(/Tipo de evento/i)).toBeInTheDocument();
  });

  it('mostra select de status', async () => {
    renderPage();
    await waitFor(() => screen.getByText('ciclo.criado'));
    expect(screen.getByText('Todos os status')).toBeInTheDocument();
  });
});

describe('EventosDominio — segurança operacional', () => {
  it('mascara dados sensíveis no detalhe e exibe requestId/correlationId', async () => {
    vi.mocked(api.get)
      .mockResolvedValueOnce(MOCK_EVENTS as any)
      .mockResolvedValueOnce({
        data: {
          data: {
            id: 1,
            event_id: 'uuid-1',
            event_type: 'ciclo.criado',
            aggregate_type: 'ciclo',
            aggregate_id: 100,
            business_unit_id: 1,
            actor_type: 'USER',
            actor_user_id: 1,
            source: 'WEB_APP',
            occurred_at: '2026-01-01T10:00:00Z',
            status: 'RECORDED',
            correlation_id: 'corr_support_1',
            payload_json: JSON.stringify({
              authorization: 'Bearer abc123',
              nested: { token: 'tok-123' },
            }),
            metadata_json: JSON.stringify({
              requestId: 'req_support_1',
            }),
            created_at: '2026-01-01T10:00:00Z',
            processed_at: null,
            error_message: null,
          },
        },
      } as any);

    const { container } = renderPage();
    await waitFor(() => screen.getByText('ciclo.criado'));

    const detailButton = container.querySelector('tbody button');
    expect(detailButton).not.toBeNull();
    fireEvent.click(detailButton!);

    await waitFor(() => expect(screen.getByText('req_support_1')).toBeInTheDocument());
    expect(screen.getByText('corr_support_1')).toBeInTheDocument();
    const payloadBlock = screen.getByText('Payload').nextElementSibling;
    expect(payloadBlock?.textContent).toContain('***MASKED***');
    expect(screen.queryByText(/Bearer abc123/i)).not.toBeInTheDocument();
    expect(screen.queryByText(/tok-123/i)).not.toBeInTheDocument();
  });
});
