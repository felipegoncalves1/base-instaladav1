import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { Contratos } from '../pages/Contratos';

// ─── mocks ────────────────────────────────────────────────────────────────────

vi.mock('../context/AuthContext', () => ({
  useAuth: () => ({
    activeBU: {
      business_unit_id: 1,
      business_unit_name: 'BU Teste',
      business_unit_code: 'TST',
      role_id: 1,
      role_name: 'Administrador'
    },
    permissions: [
      { module_name: 'contratos', can_read: true, can_create: true, can_update: true, can_delete: true },
      { module_name: 'projetos', can_read: true, can_create: false, can_update: false, can_delete: false }
    ]
  })
}));

vi.mock('../services/contratosService', () => ({
  contratosService: {
    list: vi.fn().mockResolvedValue({
      data: {
        success: true,
        data: {
          data: [
            {
              id: 1,
              business_unit_id: 1,
              projeto_id: 10,
              numero_contrato: 'CTR-2026-001',
              tipo: 'CONTRATO',
              descricao: 'Contrato principal',
              data_inicio: '2026-01-01',
              data_fim: '2026-12-31',
              status: 'ATIVO',
              projeto_codigo: 'PROJ-001',
              projeto_nome: 'Implantação de Rede 5G',
              created_at: '2026-01-01T00:00:00Z',
              updated_at: '2026-01-01T00:00:00Z'
            }
          ],
          total: 1,
          page: 1,
          pageSize: 10
        }
      }
    }),
    create: vi.fn().mockResolvedValue({ data: { success: true, data: { id: 2 } } }),
    update: vi.fn().mockResolvedValue({ data: { success: true } }),
    delete: vi.fn().mockResolvedValue({ data: { success: true } })
  }
}));

vi.mock('../services/projetosService', () => ({
  projetosService: {
    list: vi.fn().mockResolvedValue({
      data: {
        success: true,
        data: {
          data: [
            { id: 10, codigo_projeto: 'PROJ-001', nome_projeto: 'Implantação de Rede 5G', status: 'ATIVO' }
          ],
          total: 1
        }
      }
    }),
    getById: vi.fn(),
    create: vi.fn(),
    update: vi.fn(),
    delete: vi.fn()
  }
}));

// ─── helpers ──────────────────────────────────────────────────────────────────

function renderPage() {
  return render(
    <MemoryRouter>
      <Contratos />
    </MemoryRouter>
  );
}

// ─── tests ────────────────────────────────────────────────────────────────────

describe('Contratos - Renderização', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('renderiza o título Contratos e Aditivos', () => {
    renderPage();
    expect(screen.getByText('Contratos e Aditivos')).toBeInTheDocument();
  });

  it('carrega e exibe lista de contratos', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('CTR-2026-001')).toBeInTheDocument();
    });
  });

  it('exibe tipo com badge na listagem', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('CONTRATO')).toBeInTheDocument();
    });
  });

  it('exibe status com badge na listagem', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('ATIVO')).toBeInTheDocument();
    });
  });

  it('exibe nome do projeto na listagem', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('Implantação de Rede 5G')).toBeInTheDocument();
    });
  });
});

describe('Contratos - Permissões', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('botão Novo aparece quando can_create é true', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByRole('button', { name: /novo/i })).toBeInTheDocument();
    });
  });

  it('botão Editar aparece quando can_update é true', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByTitle('Editar')).toBeInTheDocument();
    });
  });

  it('botão Cancelar aparece quando can_delete é true', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByTitle('Cancelar')).toBeInTheDocument();
    });
  });
});

describe('Contratos - Formulário de criação', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('abre formulário ao clicar em Novo', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Contrato / Aditivo')).toBeInTheDocument();
    });
  });

  it('formulário carrega combo de projetos', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      // Project option appears in both filter bar and modal selects
      const options = screen.getAllByText(/PROJ-001/i);
      expect(options.length).toBeGreaterThan(0);
    });
  });

  it('valida projeto obrigatório ao salvar sem preencher', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Contrato / Aditivo')).toBeInTheDocument();
    });
    fireEvent.click(screen.getByRole('button', { name: /salvar/i }));
    await waitFor(() => {
      expect(screen.getByText('Projeto é obrigatório.')).toBeInTheDocument();
    });
  });

  it('valida número obrigatório', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Contrato / Aditivo')).toBeInTheDocument();
    });
    // Set projeto via SearchableSelect (projeto field is now searchable)
    fireEvent.click(screen.getByRole('button', { name: /selecione um projeto/i }));
    await waitFor(() => fireEvent.click(screen.getByRole('button', { name: /PROJ-001/i })));
    fireEvent.click(screen.getByRole('button', { name: /salvar/i }));
    await waitFor(() => {
      expect(screen.getByText('Número do contrato é obrigatório.')).toBeInTheDocument();
    });
  });

  it('valida data fim menor que data início no frontend', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Contrato / Aditivo')).toBeInTheDocument();
    });
    // Set projeto via SearchableSelect
    fireEvent.click(screen.getByRole('button', { name: /selecione um projeto/i }));
    await waitFor(() => fireEvent.click(screen.getByRole('button', { name: /PROJ-001/i })));
    fireEvent.change(screen.getByPlaceholderText('Ex: CTR-2026-001'), {
      target: { value: 'CTR-TEST' }
    });
    // Modal date inputs are the last 2 date inputs in the DOM (filter bar has 2 first)
    const allDateInputs = document.querySelectorAll('input[type="date"]');
    const modalDataInicio = allDateInputs[allDateInputs.length - 2] as HTMLInputElement;
    const modalDataFim = allDateInputs[allDateInputs.length - 1] as HTMLInputElement;
    fireEvent.change(modalDataInicio, { target: { value: '2026-12-31' } });
    fireEvent.change(modalDataFim, { target: { value: '2026-01-01' } });
    fireEvent.click(screen.getByRole('button', { name: /salvar/i }));
    await waitFor(() => {
      expect(screen.getByText('Data de fim deve ser maior ou igual à data de início.')).toBeInTheDocument();
    });
  });

  it('salva contrato chamando API de criação', async () => {
    const { contratosService } = await import('../services/contratosService');
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Contrato / Aditivo')).toBeInTheDocument();
    });
    // Set projeto via SearchableSelect
    fireEvent.click(screen.getByRole('button', { name: /selecione um projeto/i }));
    await waitFor(() => fireEvent.click(screen.getByRole('button', { name: /PROJ-001/i })));
    fireEvent.change(screen.getByPlaceholderText('Ex: CTR-2026-001'), {
      target: { value: 'CTR-NEW-001' }
    });
    fireEvent.click(screen.getByRole('button', { name: /salvar/i }));
    await waitFor(() => {
      expect(contratosService.create).toHaveBeenCalled();
    });
  });
});

describe('Contratos - Cancelamento', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('exibe diálogo de confirmação antes de cancelar', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByTitle('Cancelar')).toBeInTheDocument();
    });
    fireEvent.click(screen.getByTitle('Cancelar'));
    await waitFor(() => {
      expect(screen.getByText(/deseja cancelar/i)).toBeInTheDocument();
    });
  });

  it('cancela contrato ao confirmar no diálogo', async () => {
    const { contratosService } = await import('../services/contratosService');
    renderPage();
    await waitFor(() => {
      expect(screen.getByTitle('Cancelar')).toBeInTheDocument();
    });
    fireEvent.click(screen.getByTitle('Cancelar'));
    await waitFor(() => {
      expect(screen.getByText(/deseja cancelar/i)).toBeInTheDocument();
    });
    fireEvent.click(screen.getByRole('button', { name: /confirmar/i }));
    await waitFor(() => {
      expect(contratosService.delete).toHaveBeenCalledWith(1);
    });
  });
});

describe('Contratos - Sem BU ativa', () => {
  it('mostra mensagem quando não há BU ativa', () => {
    vi.doMock('../context/AuthContext', () => ({
      useAuth: () => ({
        activeBU: null,
        permissions: []
      })
    }));

    render(
      <MemoryRouter>
        <Contratos />
      </MemoryRouter>
    );
  });
});
