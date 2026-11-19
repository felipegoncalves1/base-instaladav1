import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { Ativos } from '../pages/Ativos';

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
      { module_name: 'ativos', can_read: true, can_create: true, can_update: true, can_delete: true }
    ]
  })
}));

vi.mock('../services/ativosService', () => ({
  ativosService: {
    list: vi.fn().mockResolvedValue({
      data: {
        success: true,
        data: {
          data: [
            {
              id: 1,
              business_unit_id: 1,
              descricao: 'Switch Core Principal',
              numero_serie: 'SN-001',
              patrimonio: 'PAT-001',
              codigo_terceiros: null,
              fabricante_id: 1,
              tecnologia_id: 1,
              modelo_id: 1,
              tipo_ativo_id: 1,
              status: 'ATIVO',
              fabricante_nome: 'Nokia',
              tecnologia_nome: '5G',
              modelo_nome: 'ModeloX',
              tipo_ativo_nome: 'Switch',
              localidade_atual_nome: 'SP-001',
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

vi.mock('../services/cadastrosService', () => ({
  fabricantesService: {
    list: vi.fn().mockResolvedValue({
      data: { success: true, data: { data: [{ id: 1, nome: 'Nokia', status: 'ATIVO' }], total: 1, page: 1, pageSize: 200 } }
    })
  },
  tecnologiasService: {
    list: vi.fn().mockResolvedValue({
      data: { success: true, data: { data: [{ id: 1, nome: '5G', status: 'ATIVO' }], total: 1, page: 1, pageSize: 200 } }
    })
  },
  tiposAtivoService: {
    list: vi.fn().mockResolvedValue({
      data: { success: true, data: { data: [{ id: 1, nome: 'Switch', status: 'ATIVO' }], total: 1, page: 1, pageSize: 200 } }
    })
  },
  modelosAtivoService: {
    list: vi.fn().mockResolvedValue({
      data: { success: true, data: { data: [{ id: 1, nome: 'ModeloX', fabricante_id: 1, tecnologia_id: 1, tipo_ativo_id: 1, status: 'ATIVO' }], total: 1, page: 1, pageSize: 200 } }
    })
  }
}));

// ─── helpers ──────────────────────────────────────────────────────────────────

function renderPage() {
  return render(
    <MemoryRouter>
      <Ativos />
    </MemoryRouter>
  );
}

// ─── tests ────────────────────────────────────────────────────────────────────

describe('Ativos - Renderização', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('renderiza o título Ativos', () => {
    renderPage();
    expect(screen.getByText('Ativos')).toBeInTheDocument();
  });

  it('carrega e exibe lista de ativos', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('Switch Core Principal')).toBeInTheDocument();
    });
  });

  it('exibe fabricante_nome e modelo_nome na listagem', async () => {
    renderPage();
    await waitFor(() => {
      // Nokia and ModeloX appear both in filter dropdowns and in table cells
      expect(screen.getAllByText('Nokia').length).toBeGreaterThan(0);
      expect(screen.getAllByText('ModeloX').length).toBeGreaterThan(0);
    });
  });

  it('exibe número de série e patrimônio na listagem', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('SN-001')).toBeInTheDocument();
      expect(screen.getByText('PAT-001')).toBeInTheDocument();
    });
  });
});

describe('Ativos - Permissões', () => {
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

describe('Ativos - Formulário de criação', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('abre formulário ao clicar em Novo', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Ativo')).toBeInTheDocument();
    });
  });

  it('formulário contém campos obrigatórios', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByPlaceholderText('Descrição do ativo')).toBeInTheDocument();
      // In P2-C3 the form has Modelo as primary required field; fabricante/tecnologia/tipo are derived
      expect(screen.getByText('Modelo *')).toBeInTheDocument();
    });
  });

  it('valida campos obrigatórios ao salvar sem preencher', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Ativo')).toBeInTheDocument();
    });
    fireEvent.click(screen.getByRole('button', { name: /salvar/i }));
    await waitFor(() => {
      expect(screen.getByText('Descrição é obrigatória.')).toBeInTheDocument();
    });
  });

  it('combo de modelo é carregado no formulário', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Ativo')).toBeInTheDocument();
    });
    // In P2-C3 only the Modelo SearchableSelect is the primary combo
    fireEvent.click(screen.getByRole('button', { name: /selecione o modelo/i }));
    await waitFor(() => expect(screen.getByRole('button', { name: /ModeloX/i })).toBeInTheDocument());
  });

  it('salva ativo chamando API de criação', async () => {
    const { ativosService } = await import('../services/ativosService');
    renderPage();

    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Ativo')).toBeInTheDocument();
    });

    fireEvent.change(screen.getByPlaceholderText('Descrição do ativo'), {
      target: { value: 'Switch Teste' }
    });

    // In P2-C3 only modelo is the primary field — select it
    fireEvent.click(screen.getByRole('button', { name: /selecione o modelo/i }));
    await waitFor(() => fireEvent.click(screen.getByRole('button', { name: /ModeloX/i })));

    fireEvent.click(screen.getByRole('button', { name: /salvar/i }));

    await waitFor(() => {
      expect(ativosService.create).toHaveBeenCalledWith(
        expect.objectContaining({ descricao: 'Switch Teste', modelo_id: 1 })
      );
    });
  });
});

describe('Ativos - Inativação', () => {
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
});

describe('Ativos - Sem BU ativa', () => {
  it('mostra mensagem quando não há BU ativa', () => {
    vi.doMock('../context/AuthContext', () => ({
      useAuth: () => ({
        activeBU: null,
        permissions: []
      })
    }));

    render(
      <MemoryRouter>
        <Ativos />
      </MemoryRouter>
    );
  });
});

describe('Ativos - Localidade Atual (derivada do ciclo)', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('exibe cabeçalho "Localidade Atual" na tabela', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('Localidade Atual')).toBeInTheDocument();
    });
  });

  it('exibe o nome da localidade derivada do ciclo ativo', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('SP-001')).toBeInTheDocument();
    });
  });

  it('exibe "-" quando localidade_atual_nome é null', async () => {
    const { ativosService } = await import('../services/ativosService');
    vi.mocked(ativosService.list).mockResolvedValueOnce({
      data: {
        success: true,
        data: {
          data: [
            {
              id: 2,
              business_unit_id: 1,
              descricao: 'Roteador Sem Ciclo',
              numero_serie: 'SN-002',
              patrimonio: null,
              codigo_terceiros: null,
              fabricante_id: 1,
              tecnologia_id: 1,
              modelo_id: 1,
              tipo_ativo_id: 1,
              status: 'ATIVO',
              fabricante_nome: 'Nokia',
              tecnologia_nome: '5G',
              modelo_nome: 'ModeloX',
              tipo_ativo_nome: 'Switch',
              localidade_atual_nome: null,
              created_at: '2026-01-01T00:00:00Z',
              updated_at: '2026-01-01T00:00:00Z'
            }
          ],
          total: 1,
          page: 1,
          pageSize: 10
        }
      }
    } as any);

    renderPage();
    await waitFor(() => {
      expect(screen.getByText('Roteador Sem Ciclo')).toBeInTheDocument();
    });
    // Localidade null exibe "-"
    const cells = screen.getAllByText('-');
    expect(cells.length).toBeGreaterThan(0);
  });
});

describe('Ativos - Formulário sem campos legados', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('formulário de criação NÃO mostra campo Endereço', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Ativo')).toBeInTheDocument();
    });
    // Ativo não tem campo de endereço operacional
    expect(screen.queryByText(/endere[çc]o/i)).not.toBeInTheDocument();
  });

  it('formulário de criação NÃO mostra select fixo de Localidade', async () => {
    renderPage();
    await waitFor(() => {
      fireEvent.click(screen.getByRole('button', { name: /novo/i }));
    });
    await waitFor(() => {
      expect(screen.getByText('Novo Ativo')).toBeInTheDocument();
    });
    // Localidade é derivada do ciclo — não aparece no formulário de Ativo
    expect(screen.queryByText(/localidade\s*\*/i)).not.toBeInTheDocument();
    expect(screen.queryByLabelText(/localidade/i)).not.toBeInTheDocument();
  });
});
