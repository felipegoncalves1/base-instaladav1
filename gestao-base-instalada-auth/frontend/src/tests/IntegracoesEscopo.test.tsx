import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor, fireEvent } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { IntegracoesEscopo } from '../pages/IntegracoesEscopo';

vi.mock('../context/AuthContext', () => ({ useAuth: vi.fn() }));
vi.mock('../services/integracoesService', () => ({
  integracoesService: {
    listImports: vi.fn(),
    listEscopoItens: vi.fn(),
  },
}));

import { useAuth } from '../context/AuthContext';
import { integracoesService } from '../services/integracoesService';

const WITH_PERM = [{ module_name: 'integracoes', can_read: true, can_create: true, can_update: true, can_delete: false }];
const NO_PERM: any[] = [];

function renderPage() {
  return render(<MemoryRouter><IntegracoesEscopo /></MemoryRouter>);
}

describe('IntegracoesEscopo — segurança operacional', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(useAuth).mockReturnValue({
      user: { name: 'Admin', login: 'admin' },
      permissions: WITH_PERM,
      logout: vi.fn(),
      selectBU: vi.fn(),
      requiresBusinessUnitSelection: false,
      token: 'tok',
      loading: false,
      sessionInactivityMinutes: 30,
    } as any);

    vi.mocked(integracoesService.listImports).mockResolvedValue({
      data: {
        data: {
          data: [{
            id: 1,
            flow_type: 'ESCOPO_CONTRATADO',
            source_system: 'ERP',
            external_id: 'EXT-1',
            correlation_id: 'corr-1',
            status: 'PROCESSADO',
            description: 'authorization=Bearer abc123 token=tok-123',
            total_items: 1,
            processed_items: 1,
            failed_items: 0,
            requested_by: 1,
            received_at: '2026-01-01T10:00:00Z',
            processed_at: '2026-01-01T10:05:00Z',
            created_at: '2026-01-01T10:00:00Z',
            total_ativos_criados: 1,
            total_ciclos_criados: 1,
          }],
          total: 1,
        },
      },
    } as any);

    vi.mocked(integracoesService.listEscopoItens).mockResolvedValue({
      data: {
        data: {
          data: [],
          total: 0,
        },
      },
    } as any);
  });

  it('bloqueia acesso sem permissão de leitura', async () => {
    vi.mocked(useAuth).mockReturnValue({
      user: { name: 'Viewer', login: 'viewer' },
      permissions: NO_PERM,
      logout: vi.fn(),
      selectBU: vi.fn(),
      requiresBusinessUnitSelection: false,
      token: 'tok',
      loading: false,
      sessionInactivityMinutes: 30,
    } as any);

    renderPage();
    await waitFor(() => expect(screen.getByText(/Sem permissão para visualizar integrações/i)).toBeInTheDocument());
  });

  it('não exibe authorization/token em detalhe técnico', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('ERP')).toBeInTheDocument());

    fireEvent.click(screen.getByText('ERP'));
    fireEvent.click(screen.getByRole('button', { name: /informações/i }));

    await waitFor(() => expect(screen.getByText(/authorization=\*\*\*MASKED\*\*\*/i)).toBeInTheDocument());
    expect(screen.queryByText(/Bearer abc123/i)).not.toBeInTheDocument();
    expect(screen.queryByText(/tok-123/i)).not.toBeInTheDocument();
  });
});
