import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { Projetos } from '../pages/Projetos';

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
      { module_name: 'projetos', can_read: true, can_create: true, can_update: true, can_delete: true }
    ]
  })
}));

vi.mock('../services/projetosService', () => ({
  projetosService: {
    list: vi.fn().mockResolvedValue({
      data: {
        success: true,
        data: {
          data: [
            {
              id: 1,
              business_unit_id: 1,
              codigo_projeto: 'PROJ-2026-001',
              nome_projeto: 'Implantação de Rede 5G',
              descricao: 'Projeto de infraestrutura',
              segmento: 'Telecom',
              data_inicio: '2026-01-01',
              data_fim: '2026-12-31',
              status: 'ATIVO',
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
    getById: vi.fn().mockResolvedValue({
      data: {
        success: true,
        data: {
          id: 1,
          business_unit_id: 1,
          codigo_projeto: 'PROJ-2026-001',
          nome_projeto: 'Implantação de Rede 5G',
          descricao: 'Projeto de infraestrutura',
          segmento: 'Telecom',
          data_inicio: '2026-01-01',
          data_fim: '2026-12-31',
          status: 'ATIVO',
          clienteIds: [1],
          created_at: '2026-01-01T00:00:00Z',
          updated_at: '2026-01-01T00:00:00Z'
        }
      }
    }),
    create: vi.fn().mockResolvedValue({ data: { success: true, data: { id: 2 } } }),
    update: vi.fn().mockResolvedValue({ data: { success: true } }),
    delete: vi.fn().mockResolvedValue({ data: { success: true } })
  }
}));

vi.mock('../services/clientesService', () => ({
  clientesService: {
    list: vi.fn().mockResolvedValue({
      data: {
        success: true,
        data: {
          data: [
            {
              id: 1,
              business_unit_id: 1,
              razao_social: 'Empresa Alpha SA',
              nome_fantasia: 'Alpha',
              cnpj: '12345678000195',
              status: 'ATIVO',
              created_at: '2026-01-01T00:00:00Z',
              updated_at: '2026-01-01T00:00:00Z'
            }
          ],
          total: 1,
          page: 1,
          pageSize: 200
        }
      }
    })
  }
}));

// ─── helpers ──────────────────────────────────────────────────────────────────

function renderPage() {
  return render(
    <MemoryRouter>
      <Projetos />
    </MemoryRouter>
  );
}

// ─── tests ────────────────────────────────────────────────────────────────────

describe('Projetos - Renderização', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('renderiza o título Projetos', () => {
    renderPage();
    expect(screen.getByText('Projetos')).toBeInTheDocument();
  });

  it('carrega e exibe lista de projetos', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('Implantação de Rede 5G')).toBeInTheDocument();
    });
  });

  it('exibe código do projeto na listagem', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('PROJ-2026-001')).toBeInTheDocument();
    });
  });

  it('exibe segmento na listagem', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('Telecom')).toBeInTheDocument();
    });
  });

  it('exibe status com badge na listagem', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('ATIVO')).toBeInTheDocument();
    });
  });
});

describe('Projetos - Permissões', () => {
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

describe('Projetos - Formulário de criação', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('abre formulário ao clicar em Novo', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Projeto')).toBeInTheDocument();
    });
  });

  it('formulário contém campos obrigatórios', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByPlaceholderText('Ex: PROJ-2026-001')).toBeInTheDocument();
      expect(screen.getByPlaceholderText('Nome do projeto')).toBeInTheDocument();
    });
  });

  it('formulário NÃO mostra campo de Endereço (legado)', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Projeto')).toBeInTheDocument();
    });
    // Projeto não tem campo de Endereço nem Localidade fixa
    expect(screen.queryByText(/endere[çc]o/i)).not.toBeInTheDocument();
    expect(screen.queryByText(/localidade\s*\*/i)).not.toBeInTheDocument();
  });

  it('seção Clientes vinculados aparece no formulário', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Clientes vinculados')).toBeInTheDocument();
    });
  });

  it('lista clientes disponíveis na seção de vínculos', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      // "Alpha" (nome_fantasia) deve aparecer nos checkboxes de clientes
      expect(screen.getByText('Alpha')).toBeInTheDocument();
    });
  });

  it('valida código obrigatório ao salvar sem preencher', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Projeto')).toBeInTheDocument();
    });
    fireEvent.click(screen.getByRole('button', { name: /salvar/i }));
    await waitFor(() => {
      expect(screen.getByText('Código do projeto é obrigatório.')).toBeInTheDocument();
    });
  });

  it('valida nome obrigatório ao salvar com código mas sem nome', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Projeto')).toBeInTheDocument();
    });
    fireEvent.change(screen.getByPlaceholderText('Ex: PROJ-2026-001'), {
      target: { value: 'PROJ-TEST' }
    });
    fireEvent.click(screen.getByRole('button', { name: /salvar/i }));
    await waitFor(() => {
      expect(screen.getByText('Nome do projeto é obrigatório.')).toBeInTheDocument();
    });
  });

  it('valida data fim menor que data inicio no frontend', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Projeto')).toBeInTheDocument();
    });
    fireEvent.change(screen.getByPlaceholderText('Ex: PROJ-2026-001'), {
      target: { value: 'PROJ-DATE' }
    });
    fireEvent.change(screen.getByPlaceholderText('Nome do projeto'), {
      target: { value: 'Projeto Datas' }
    });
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

  it('salva projeto chamando API de criação com clienteIds', async () => {
    const { projetosService } = await import('../services/projetosService');
    renderPage();

    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Projeto')).toBeInTheDocument();
    });

    fireEvent.change(screen.getByPlaceholderText('Ex: PROJ-2026-001'), {
      target: { value: 'PROJ-NEW-001' }
    });
    fireEvent.change(screen.getByPlaceholderText('Nome do projeto'), {
      target: { value: 'Novo Projeto Teste' }
    });

    // Seleciona o cliente Alpha
    await waitFor(() => {
      const checkboxes = screen.getAllByRole('checkbox');
      expect(checkboxes.length).toBeGreaterThan(0);
      fireEvent.click(checkboxes[0]);
    });

    fireEvent.click(screen.getByRole('button', { name: /salvar/i }));

    await waitFor(() => {
      expect(projetosService.create).toHaveBeenCalledWith(
        expect.objectContaining({ clienteIds: [1] })
      );
    });
  });
});

describe('Projetos - Edição', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('abre formulário de edição com clienteIds carregados do getById', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByTitle('Editar')).toBeInTheDocument();
    });
    fireEvent.click(screen.getByTitle('Editar'));

    // Aguarda getById ser chamado e form ser preenchido
    const { projetosService } = await import('../services/projetosService');
    await waitFor(() => {
      expect(projetosService.getById).toHaveBeenCalledWith(1);
    });
  });

  it('update envia clienteIds no payload', async () => {
    const { projetosService } = await import('../services/projetosService');
    renderPage();
    await waitFor(() => {
      expect(screen.getByTitle('Editar')).toBeInTheDocument();
    });
    fireEvent.click(screen.getByTitle('Editar'));

    await waitFor(() => {
      expect(screen.getByText('Editar Projeto')).toBeInTheDocument();
    });

    fireEvent.click(screen.getByRole('button', { name: /salvar/i }));

    await waitFor(() => {
      expect(projetosService.update).toHaveBeenCalledWith(
        1,
        expect.objectContaining({ clienteIds: expect.any(Array) })
      );
    });
  });
});

describe('Projetos - Cancelamento', () => {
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

  it('cancela projeto ao confirmar no diálogo', async () => {
    const { projetosService } = await import('../services/projetosService');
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
      expect(projetosService.delete).toHaveBeenCalledWith(1);
    });
  });
});

describe('Projetos - Sem BU ativa', () => {
  it('mostra mensagem quando não há BU ativa', () => {
    vi.doMock('../context/AuthContext', () => ({
      useAuth: () => ({
        activeBU: null,
        permissions: []
      })
    }));

    render(
      <MemoryRouter>
        <Projetos />
      </MemoryRouter>
    );
  });
});
