/**
 * P2-C3: CadastrosAuxiliares — codigo_terceiros em fabricantes/tecnologias/tipos;
 *        part_number + codigo_terceiros em modelos; tecnologia opcional em modelos.
 */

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
            { id: 1, business_unit_id: 1, nome: 'Nokia', codigo_terceiros: 'NOK-001', status: 'ATIVO', created_at: '2026-01-01T00:00:00Z', updated_at: '2026-01-01T00:00:00Z' }
          ],
          total: 1, page: 1, pageSize: 10
        }
      }
    }),
    create: vi.fn().mockResolvedValue({ data: { success: true, data: { id: 2 } } }),
    update: vi.fn().mockResolvedValue({ data: { success: true } }),
    delete: vi.fn().mockResolvedValue({ data: { success: true } })
  },
  tecnologiasService: {
    list: vi.fn().mockResolvedValue({
      data: {
        success: true,
        data: {
          data: [
            { id: 1, business_unit_id: 1, nome: '5G', codigo_terceiros: null, status: 'ATIVO', created_at: '2026-01-01T00:00:00Z', updated_at: '2026-01-01T00:00:00Z' }
          ],
          total: 1, page: 1, pageSize: 10
        }
      }
    }),
    create: vi.fn(), update: vi.fn(), delete: vi.fn()
  },
  tiposAtivoService: {
    list: vi.fn().mockResolvedValue({
      data: {
        success: true,
        data: { data: [{ id: 1, nome: 'Switch', status: 'ATIVO', created_at: '2026-01-01T00:00:00Z', updated_at: '2026-01-01T00:00:00Z' }], total: 1, page: 1, pageSize: 10 }
      }
    }),
    create: vi.fn(), update: vi.fn(), delete: vi.fn()
  },
  modelosAtivoService: {
    list: vi.fn().mockResolvedValue({
      data: {
        success: true,
        data: {
          data: [
            {
              id: 1, business_unit_id: 1, nome: 'Roteador X',
              fabricante_id: 1, fabricante_nome: 'Nokia', fabricante_codigo_terceiros: 'NOK-001',
              tecnologia_id: null, tecnologia_nome: null, tecnologia_codigo_terceiros: null,
              tipo_ativo_id: 1, tipo_ativo_nome: 'Switch', tipo_ativo_codigo_terceiros: null,
              part_number: 'RT-100', codigo_terceiros: 'EXT-RT', descricao: null,
              status: 'ATIVO', created_at: '2026-01-01T00:00:00Z', updated_at: '2026-01-01T00:00:00Z'
            }
          ],
          total: 1, page: 1, pageSize: 10
        }
      }
    }),
    create: vi.fn().mockResolvedValue({ data: { success: true, data: { id: 10 } } }),
    update: vi.fn().mockResolvedValue({ data: { success: true } }),
    delete: vi.fn().mockResolvedValue({ data: { success: true } })
  }
}));

// Import mocked services to spy on them
import { fabricantesService, modelosAtivoService } from '../services/cadastrosService';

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

describe('P2-C3 CadastrosAuxiliares — Fabricantes com Código de Terceiros', () => {
  beforeEach(() => vi.clearAllMocks());

  it('exibe coluna "Código de Terceiros" na tabela de fabricantes', async () => {
    renderPage('fabricantes');
    await waitFor(() => {
      expect(screen.getByText('Código de Terceiros')).toBeTruthy();
    });
  });

  it('exibe o valor do codigo_terceiros do fabricante na tabela', async () => {
    renderPage('fabricantes');
    await waitFor(() => {
      expect(screen.getByText('NOK-001')).toBeTruthy();
    });
  });

  it('formulário de novo fabricante contém campo Código de Terceiros', async () => {
    renderPage('fabricantes');
    const btnNovo = await screen.findByText('Novo');
    fireEvent.click(btnNovo);

    await waitFor(() => {
      expect(screen.getByPlaceholderText(/código em sistema externo/i)).toBeTruthy();
    });
  });

  it('ao criar fabricante envia objeto com nome e codigo_terceiros', async () => {
    renderPage('fabricantes');
    const btnNovo = await screen.findByText('Novo');
    fireEvent.click(btnNovo);

    const inputNome = await screen.findByPlaceholderText(/nome do fabricante/i);
    const inputCodigo = await screen.findByPlaceholderText(/código em sistema externo/i);

    fireEvent.change(inputNome, { target: { value: 'Ericsson' } });
    fireEvent.change(inputCodigo, { target: { value: 'ERC-999' } });

    const btnSalvar = screen.getByText('Salvar');
    fireEvent.click(btnSalvar);

    await waitFor(() => {
      expect(vi.mocked(fabricantesService.create)).toHaveBeenCalledWith(
        expect.objectContaining({ nome: 'Ericsson', codigo_terceiros: 'ERC-999' })
      );
    });
  });
});

describe('P2-C3 CadastrosAuxiliares — Modelos com Part Number e Código', () => {
  beforeEach(() => vi.clearAllMocks());

  it('exibe colunas Part Number e Código de Terceiros na tabela de modelos', async () => {
    renderPage('modelos-ativo');
    await waitFor(() => {
      expect(screen.getByText('Part Number')).toBeTruthy();
      expect(screen.getByText('Código de Terceiros')).toBeTruthy();
    });
  });

  it('exibe os valores part_number e codigo_terceiros do modelo na tabela', async () => {
    renderPage('modelos-ativo');
    await waitFor(() => {
      expect(screen.getByText('RT-100')).toBeTruthy();
      expect(screen.getByText('EXT-RT')).toBeTruthy();
    });
  });

  it('tecnologia NÃO tem asterisco (*) no formulário — é opcional', async () => {
    renderPage('modelos-ativo');
    const btnNovo = await screen.findByText('Novo');
    fireEvent.click(btnNovo);

    await waitFor(() => {
      // "Tecnologia *" should NOT exist — it's optional
      const strictLabel = screen.queryByText('Tecnologia *');
      expect(strictLabel).toBeNull();
      // Instead, "Opcional" should appear
      expect(screen.getByText(/opcional/i)).toBeTruthy();
    });
  });

  it('formulário de modelo contém campos Part Number e Código de Terceiros', async () => {
    renderPage('modelos-ativo');
    const btnNovo = await screen.findByText('Novo');
    fireEvent.click(btnNovo);

    await waitFor(() => {
      expect(screen.getByPlaceholderText(/part number/i)).toBeTruthy();
      expect(screen.getByPlaceholderText(/código em sistema externo/i)).toBeTruthy();
    });
  });

  it('ao criar modelo sem tecnologia envia tecnologia_id null', async () => {
    renderPage('modelos-ativo');
    const btnNovo = await screen.findByText('Novo');
    fireEvent.click(btnNovo);

    const inputNome = await screen.findByPlaceholderText('Nome do modelo');
    fireEvent.change(inputNome, { target: { value: 'Roteador Z' } });

    // Use form selects by their default placeholder text.
    // Fabricante and Tipo both default to "Selecione..." — getAllByDisplayValue returns [fabricante, tipo].
    // Tecnologia defaults to "Nenhuma" — left empty to test null submission.
    await waitFor(() => {
      const formSelects = screen.getAllByDisplayValue('Selecione...');
      fireEvent.change(formSelects[0], { target: { value: '1' } }); // fabricante
      fireEvent.change(formSelects[1], { target: { value: '1' } }); // tipo_ativo
    });

    const btnSalvar = screen.getByText('Salvar');
    fireEvent.click(btnSalvar);

    await waitFor(() => {
      expect(vi.mocked(modelosAtivoService.create)).toHaveBeenCalledWith(
        expect.objectContaining({ fabricante_id: 1, tecnologia_id: null, tipo_ativo_id: 1 })
      );
    });
  });
});
