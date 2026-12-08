import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor, fireEvent, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { Filiais } from '../pages/Filiais';

// ─── mocks ────────────────────────────────────────────────────────────────────

vi.mock('../context/AuthContext', () => {
  // Stable reference — prevents useEffect([activeBU]) from re-firing every render
  const stableAuth = {
    activeBU: { business_unit_id: 1, business_unit_name: 'BU Teste', business_unit_code: 'TST', role_id: 1, role_name: 'Administrador' },
    permissions: [
      { module_name: 'filiais', can_read: true, can_create: true, can_update: true, can_delete: true },
    ],
  };
  return { useAuth: () => stableAuth };
});

vi.mock('../services/filiaisService', () => {
  const mockFiliais = [
    { id: 1, business_unit_id: 1, codigo: 'SP01', nome: 'Filial São Paulo', cnpj: '12.345.678/0001-99', cidade: 'São Paulo', estado: 'SP', codigo_terceiros: 'ERP-SP01', status: 'ATIVO', created_at: '2026-01-01T00:00:00Z' },
    { id: 2, business_unit_id: 1, codigo: 'RJ01', nome: 'Filial Rio de Janeiro', cnpj: null, cidade: 'Rio de Janeiro', estado: 'RJ', codigo_terceiros: null, status: 'INATIVO', created_at: '2026-01-01T00:00:00Z' },
  ];
  return {
    filiaisService: {
      list: vi.fn().mockResolvedValue({ data: { success: true, data: { data: mockFiliais, total: 2, page: 1, pageSize: 15 } } }),
      getById: vi.fn().mockResolvedValue({ data: { success: true, data: mockFiliais[0] } }),
      create: vi.fn().mockResolvedValue({ data: { success: true, data: { id: 3, codigo: 'MG01', nome: 'Filial MG', status: 'ATIVO' } } }),
      update: vi.fn().mockResolvedValue({ data: { success: true } }),
      remove: vi.fn().mockResolvedValue({ data: { success: true } }),
    },
  };
});

function renderPage() {
  return render(<MemoryRouter><Filiais /></MemoryRouter>);
}

// ─── Renderização ─────────────────────────────────────────────────────────────

describe('Filiais - Renderização', () => {
  beforeEach(() => vi.clearAllMocks());

  it('renderiza o título Filiais como único h1', () => {
    renderPage();
    expect(screen.getByRole('heading', { level: 1, name: 'Filiais' })).toBeInTheDocument();
    expect(screen.getAllByRole('heading', { level: 1 })).toHaveLength(1);
  });

  it('renderiza subtítulo', () => {
    renderPage();
    expect(screen.getByText(/cadastro de filiais/i)).toBeInTheDocument();
  });

  it('carrega e exibe lista de filiais', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('Filial São Paulo')).toBeInTheDocument();
    });
  });

  it('exibe código na listagem', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('SP01')).toBeInTheDocument();
    });
  });

  it('exibe CNPJ na listagem', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('12.345.678/0001-99')).toBeInTheDocument();
    });
  });

  it('exibe Cidade/UF na listagem', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('São Paulo/SP')).toBeInTheDocument();
    });
  });

  it('exibe badge Ativa para situação ATIVO (FIL-01: Ativa/Inativa)', async () => {
    renderPage();
    await screen.findByText('Filial São Paulo');
    expect(within(screen.getByRole('table')).getByText('Ativa')).toBeInTheDocument();
  });

  it('exibe badge Inativa para situação INATIVO', async () => {
    renderPage();
    await screen.findByText('Filial São Paulo');
    expect(within(screen.getByRole('table')).getByText('Inativa')).toBeInTheDocument();
  });

  it('exibe código de terceiros na listagem', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('ERP-SP01')).toBeInTheDocument();
    });
  });

  it('exibe traço para CNPJ vazio', async () => {
    renderPage();
    await waitFor(() => {
      const cells = screen.getAllByText('—');
      expect(cells.length).toBeGreaterThan(0);
    });
  });

  it('exibe as duas filiais carregadas na tabela', async () => {
    renderPage();
    await waitFor(() => {
      // Both records must appear — proves total=2 was returned by the service
      expect(screen.getByText('Filial São Paulo')).toBeInTheDocument();
      expect(screen.getByText('Filial Rio de Janeiro')).toBeInTheDocument();
    });
  });
});

// ─── Permissões ───────────────────────────────────────────────────────────────

describe('Filiais - Permissões', () => {
  beforeEach(() => vi.clearAllMocks());

  it('exibe botão Nova Filial quando can_create=true', () => {
    renderPage();
    expect(screen.getByRole('button', { name: /nova filial/i })).toBeInTheDocument();
  });
});


// ─── Filtros e pesquisa ────────────────────────────────────────────────────────

describe('Filiais - Filtros', () => {
  beforeEach(() => vi.clearAllMocks());

  it('renderiza campo de busca', () => {
    renderPage();
    expect(screen.getByPlaceholderText(/código, descrição, cnpj/i)).toBeInTheDocument();
  });

  it('renderiza seletor de status', () => {
    renderPage();
    const selects = screen.getAllByRole('combobox');
    expect(selects.length).toBeGreaterThanOrEqual(1);
  });

  it('busca é aplicada sem botão "Buscar", após parar de digitar', async () => {
    const { filiaisService } = await import('../services/filiaisService');
    renderPage();
    await screen.findByText('Filial São Paulo');
    expect(screen.queryByRole('button', { name: /^buscar$/i })).not.toBeInTheDocument();
    fireEvent.change(screen.getByPlaceholderText(/código, descrição, cnpj/i), { target: { value: 'RJ' } });
    await waitFor(() => {
      expect(filiaisService.list).toHaveBeenCalledWith(expect.objectContaining({ search: 'RJ', page: 1 }));
    });
  });

  it('filtro de situação exibe rótulos e envia o código', async () => {
    const { filiaisService } = await import('../services/filiaisService');
    renderPage();
    await screen.findByText('Filial São Paulo');
    const status = screen.getByLabelText('Situação');
    expect(within(status).getByRole('option', { name: 'Inativa' })).toHaveValue('INATIVO');
    fireEvent.change(status, { target: { value: 'INATIVO' } });
    await waitFor(() => {
      expect(filiaisService.list).toHaveBeenCalledWith(expect.objectContaining({ status: 'INATIVO' }));
    });
  });
});
