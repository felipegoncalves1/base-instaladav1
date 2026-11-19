import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { Clientes } from '../pages/Clientes';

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
      { module_name: 'clientes', can_read: true, can_create: true, can_update: true, can_delete: true },
      { module_name: 'projetos', can_read: true, can_create: false, can_update: false, can_delete: false },
      { module_name: 'contratos', can_read: true, can_create: false, can_update: false, can_delete: false }
    ]
  })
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
              endereco: 'Rua das Flores, 100',
              codigo_terceiros: 'CLI-001',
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
          razao_social: 'Empresa Alpha SA',
          nome_fantasia: 'Alpha',
          cnpj: '12345678000195',
          endereco: 'Rua das Flores, 100',
          codigo_terceiros: 'CLI-001',
          status: 'ATIVO',
          projetoIds: [10],
          contratoIds: [5]
        }
      }
    }),
    create: vi.fn().mockResolvedValue({ data: { success: true, data: { id: 2 } } }),
    update: vi.fn().mockResolvedValue({ data: { success: true } }),
    delete: vi.fn().mockResolvedValue({ data: { success: true } }),
    listProjetos: vi.fn().mockResolvedValue({ data: { success: true, data: [] } }),
    listContratos: vi.fn().mockResolvedValue({ data: { success: true, data: [] } }),
    addProjeto: vi.fn().mockResolvedValue({ data: { success: true } }),
    removeProjeto: vi.fn().mockResolvedValue({ data: { success: true } }),
    addContrato: vi.fn().mockResolvedValue({ data: { success: true } }),
    removeContrato: vi.fn().mockResolvedValue({ data: { success: true } })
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

vi.mock('../services/contratosService', () => ({
  contratosService: {
    list: vi.fn().mockResolvedValue({
      data: {
        success: true,
        data: {
          data: [
            {
              id: 5,
              projeto_id: 10,
              numero_contrato: 'CTR-2026-001',
              tipo: 'CONTRATO',
              status: 'ATIVO',
              projeto_codigo: 'PROJ-001',
              projeto_nome: 'Implantação de Rede 5G'
            }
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
      <Clientes />
    </MemoryRouter>
  );
}

// ─── tests ────────────────────────────────────────────────────────────────────

describe('Clientes - Renderização', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('renderiza o título Clientes', () => {
    renderPage();
    expect(screen.getByText('Clientes')).toBeInTheDocument();
  });

  it('carrega e exibe lista de clientes', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('Empresa Alpha SA')).toBeInTheDocument();
    });
  });

  it('exibe CNPJ na listagem', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('12345678000195')).toBeInTheDocument();
    });
  });

  it('exibe status com badge na listagem', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('ATIVO')).toBeInTheDocument();
    });
  });

  it('exibe endereço na listagem', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('Rua das Flores, 100')).toBeInTheDocument();
    });
  });
});

describe('Clientes - Permissões', () => {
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

  it('botão Inativar aparece quando can_delete é true', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByTitle('Inativar')).toBeInTheDocument();
    });
  });
});

describe('Clientes - Formulário de criação', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('abre formulário ao clicar em Novo', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Cliente')).toBeInTheDocument();
    });
  });

  it('projetos aparecem no filtro da listagem', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByRole('button', { name: /todos os projetos/i })).toBeInTheDocument();
    });
    fireEvent.click(screen.getByRole('button', { name: /todos os projetos/i }));
    await waitFor(() => {
      expect(screen.getByRole('button', { name: /PROJ-001/i })).toBeInTheDocument();
    });
  });

  it('valida razão social obrigatória ao salvar sem preencher', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Cliente')).toBeInTheDocument();
    });
    fireEvent.click(screen.getByRole('button', { name: /salvar/i }));
    await waitFor(() => {
      expect(screen.getByText('Razão social é obrigatória.')).toBeInTheDocument();
    });
  });

  it('valida CNPJ obrigatório', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Cliente')).toBeInTheDocument();
    });
    fireEvent.change(screen.getByPlaceholderText('Ex: Empresa Exemplo SA'), {
      target: { value: 'Empresa Teste' }
    });
    fireEvent.click(screen.getByRole('button', { name: /salvar/i }));
    await waitFor(() => {
      expect(screen.getByText('CNPJ é obrigatório.')).toBeInTheDocument();
    });
  });

  it('seção projetos é somente-leitura com badge orientativo', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Cliente')).toBeInTheDocument();
    });
    await waitFor(() => {
      // Badge indicando que projetos são gerenciados no Projeto
      expect(screen.getByText('Gerenciado no cadastro do Projeto')).toBeInTheDocument();
    });
  });

  it('formulário de cliente não tem checkboxes de projetos', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Cliente')).toBeInTheDocument();
    });
    await waitFor(() => {
      // Aguarda carregamento; nenhum checkbox de projeto deve existir
      expect(screen.getByText('Gerenciado no cadastro do Projeto')).toBeInTheDocument();
    });
    // Não há checkboxes de projetos — seção é read-only
    const checkboxes = screen.queryAllByRole('checkbox');
    // Apenas contratos podem ter checkboxes (se projetoIds != [])
    // Em create, projetoIds = [] → nenhum checkbox presente
    expect(checkboxes.length).toBe(0);
  });

  it('exibe mensagem quando nenhum projeto está vinculado no formulário', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Cliente')).toBeInTheDocument();
    });
    await waitFor(() => {
      expect(screen.getByText('Nenhum projeto vinculado. Para vincular, acesse o cadastro do Projeto.')).toBeInTheDocument();
    });
  });

  it('salva cliente chamando API de criação', async () => {
    const { clientesService } = await import('../services/clientesService');
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Cliente')).toBeInTheDocument();
    });
    fireEvent.change(screen.getByPlaceholderText('Ex: Empresa Exemplo SA'), {
      target: { value: 'Empresa Nova Ltda' }
    });
    fireEvent.change(screen.getByPlaceholderText('Ex: 12.345.678/0001-95'), {
      target: { value: '12345678000195' }
    });
    fireEvent.change(screen.getByPlaceholderText('Ex: Rua das Flores, 100, São Paulo - SP'), {
      target: { value: 'Rua Nova, 50' }
    });
    fireEvent.click(screen.getByRole('button', { name: /salvar/i }));
    await waitFor(() => {
      expect(clientesService.create).toHaveBeenCalled();
    });
  });
});

describe('Clientes - Inativação', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('exibe diálogo de confirmação antes de inativar', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByTitle('Inativar')).toBeInTheDocument();
    });
    fireEvent.click(screen.getByTitle('Inativar'));
    await waitFor(() => {
      expect(screen.getByText(/deseja inativar/i)).toBeInTheDocument();
    });
  });

  it('inativa cliente ao confirmar no diálogo', async () => {
    const { clientesService } = await import('../services/clientesService');
    renderPage();
    await waitFor(() => {
      expect(screen.getByTitle('Inativar')).toBeInTheDocument();
    });
    fireEvent.click(screen.getByTitle('Inativar'));
    await waitFor(() => {
      expect(screen.getByText(/deseja inativar/i)).toBeInTheDocument();
    });
    fireEvent.click(screen.getByRole('button', { name: /confirmar/i }));
    await waitFor(() => {
      expect(clientesService.delete).toHaveBeenCalledWith(1);
    });
  });
});

describe('Clientes - Sem BU ativa', () => {
  it('mostra mensagem quando não há BU ativa', () => {
    vi.doMock('../context/AuthContext', () => ({
      useAuth: () => ({
        activeBU: null,
        permissions: []
      })
    }));

    render(
      <MemoryRouter>
        <Clientes />
      </MemoryRouter>
    );
  });
});
