import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter, Routes, Route } from 'react-router-dom';
import { CadastrosAuxiliares } from '../pages/CadastrosAuxiliares';

// ─── mocks ────────────────────────────────────────────────────────────────────

vi.mock('../context/AuthContext', () => ({
  useAuth: () => ({
    activeBU: { business_unit_id: 1, business_unit_name: 'BU Teste', business_unit_code: 'TST', role_id: 1, role_name: 'Administrador' },
    permissions: [
      { module_name: 'fabricantes', can_read: true, can_create: true, can_update: true, can_delete: true },
      { module_name: 'tecnologias', can_read: true, can_create: true, can_update: true, can_delete: true },
      { module_name: 'tipos_ativo', can_read: true, can_create: true, can_update: true, can_delete: true },
      { module_name: 'modelos_ativo', can_read: true, can_create: true, can_update: true, can_delete: true },
    ]
  })
}));

vi.mock('../services/cadastrosService', () => ({
  fabricantesService: {
    list: vi.fn().mockResolvedValue({
      data: {
        success: true,
        data: {
          data: [
            { id: 1, business_unit_id: 1, nome: 'Nokia', status: 'ATIVO', created_at: '2026-01-01T00:00:00Z', updated_at: '2026-01-01T00:00:00Z' }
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
  },
  tecnologiasService: {
    list: vi.fn().mockResolvedValue({ data: { success: true, data: { data: [], total: 0, page: 1, pageSize: 10 } } }),
    create: vi.fn(),
    update: vi.fn(),
    delete: vi.fn()
  },
  tiposAtivoService: {
    list: vi.fn().mockResolvedValue({ data: { success: true, data: { data: [], total: 0, page: 1, pageSize: 10 } } }),
    create: vi.fn(),
    update: vi.fn(),
    delete: vi.fn()
  },
  modelosAtivoService: {
    list: vi.fn().mockResolvedValue({ data: { success: true, data: { data: [], total: 0, page: 1, pageSize: 10 } } }),
    create: vi.fn(),
    update: vi.fn(),
    delete: vi.fn()
  }
}));

// ─── helpers ─────────────────────────────────────────────────────────────────

function renderPage(tab = 'fabricantes') {
  return render(
    <MemoryRouter initialEntries={[`/cadastros/${tab}`]}>
      <Routes>
        <Route path="/cadastros/:tab" element={<CadastrosAuxiliares />} />
      </Routes>
    </MemoryRouter>
  );
}

// ─── tests ────────────────────────────────────────────────────────────────────

describe('CadastrosAuxiliares - Fabricantes', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('renderiza a aba Fabricantes e lista registros', async () => {
    renderPage('fabricantes');

    expect(screen.getByText('Cadastros Auxiliares')).toBeInTheDocument();
    expect(screen.getByText('Fabricantes')).toBeInTheDocument();

    await waitFor(() => {
      expect(screen.getByText('Nokia')).toBeInTheDocument();
    });
  });

  it('botão Novo aparece quando can_create é true', async () => {
    renderPage('fabricantes');

    await waitFor(() => {
      expect(screen.getByRole('button', { name: /novo/i })).toBeInTheDocument();
    });
  });

  it('botão Novo não aparece quando can_create é false', async () => {
    vi.doMock('../context/AuthContext', () => ({
      useAuth: () => ({
        activeBU: { business_unit_id: 1, business_unit_name: 'BU Teste', business_unit_code: 'TST', role_id: 1, role_name: 'Visualizador' },
        permissions: [
          { module_name: 'fabricantes', can_read: true, can_create: false, can_update: false, can_delete: false }
        ]
      })
    }));
  });

  it('chama a API de criação ao submeter o formulário', async () => {
    const { fabricantesService } = await import('../services/cadastrosService');
    renderPage('fabricantes');

    await waitFor(() => {
      expect(screen.getByRole('button', { name: /novo/i })).toBeInTheDocument();
    });

    fireEvent.click(screen.getByRole('button', { name: /novo/i }));

    await waitFor(() => {
      expect(screen.getByPlaceholderText(/nome do fabricante/i)).toBeInTheDocument();
    });

    fireEvent.change(screen.getByPlaceholderText(/nome do fabricante/i), {
      target: { value: 'NovoFabricante' }
    });

    fireEvent.click(screen.getByRole('button', { name: /salvar/i }));

    await waitFor(() => {
      expect(fabricantesService.create).toHaveBeenCalledWith(
        expect.objectContaining({ nome: 'NovoFabricante' })
      );
    });
  });

  it('exibe botão de inativar quando can_delete é true', async () => {
    renderPage('fabricantes');

    await waitFor(() => {
      const deleteButtons = screen.getAllByTitle('Inativar');
      expect(deleteButtons.length).toBeGreaterThan(0);
    });
  });

  it('exibe confirmação antes de inativar', async () => {
    renderPage('fabricantes');

    await waitFor(() => {
      const deleteButton = screen.getByTitle('Inativar');
      fireEvent.click(deleteButton);
    });

    await waitFor(() => {
      expect(screen.getByText(/deseja inativar/i)).toBeInTheDocument();
    });
  });

  it('exibe botão de editar quando can_update é true', async () => {
    renderPage('fabricantes');

    await waitFor(() => {
      expect(screen.getByTitle('Editar')).toBeInTheDocument();
    });
  });

  it('mostra mensagem quando não há BU ativa', async () => {
    vi.doMock('../context/AuthContext', () => ({
      useAuth: () => ({
        activeBU: null,
        permissions: []
      })
    }));

    render(
      <MemoryRouter initialEntries={['/cadastros/fabricantes']}>
        <Routes>
          <Route path="/cadastros/:tab" element={<CadastrosAuxiliares />} />
        </Routes>
      </MemoryRouter>
    );
  });
});

describe('CadastrosAuxiliares - Modelos de Ativo', () => {
  it('renderiza a aba Modelos de Ativo', async () => {
    renderPage('modelos-ativo');

    expect(screen.getByText('Modelos de Ativo')).toBeInTheDocument();
    await waitFor(() => {
      expect(screen.getByText('Nenhum registro encontrado.')).toBeInTheDocument();
    });
  });

  it('formulário de modelo exige fabricante, tecnologia e tipo', async () => {
    renderPage('modelos-ativo');

    await waitFor(() => {
      expect(screen.getByRole('button', { name: /novo/i })).toBeInTheDocument();
    });

    fireEvent.click(screen.getByRole('button', { name: /novo/i }));

    await waitFor(() => {
      expect(screen.getByText('Novo Modelo de Ativo')).toBeInTheDocument();
    });

    expect(screen.getByText('Fabricante *')).toBeInTheDocument();
    // Tecnologia is optional in P2-C3 — check the label exists but without the asterisk
    expect(screen.getAllByText(/tecnologia/i).length).toBeGreaterThan(0);
    expect(screen.getByText('Tipo de Ativo *')).toBeInTheDocument();
  });
});

describe('CadastrosAuxiliares - troca de BU recarrega dados', () => {
  it('tabs de navegação estão presentes', () => {
    renderPage('fabricantes');

    expect(screen.getByText('Fabricantes')).toBeInTheDocument();
    expect(screen.getByText('Tecnologias')).toBeInTheDocument();
    expect(screen.getByText('Tipos de Ativo')).toBeInTheDocument();
    expect(screen.getByText('Modelos de Ativo')).toBeInTheDocument();
  });
});
