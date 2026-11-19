/**
 * P2-C3: Ativos — modelo como campo primário no formulário;
 *        campos derivados lidos do modelo (readonly);
 *        ativo.codigo_terceiros editável.
 */

import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { Ativos } from '../pages/Ativos';

// ─── mocks ────────────────────────────────────────────────────────────────────

vi.mock('../context/AuthContext', () => ({
  useAuth: () => ({
    activeBU: { business_unit_id: 1, business_unit_name: 'BU Teste', business_unit_code: 'TST', role_id: 1, role_name: 'Administrador' },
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
              id: 1, business_unit_id: 1, descricao: 'Switch Alpha', numero_serie: 'SN-001',
              patrimonio: 'PAT-001', codigo_terceiros: null,
              fabricante_id: 1, tecnologia_id: null, modelo_id: 1, tipo_ativo_id: 1,
              status: 'ATIVO',
              fabricante_nome: 'Nokia', fabricante_codigo_terceiros: 'NOK-001',
              tecnologia_nome: null, tecnologia_codigo_terceiros: null,
              modelo_nome: 'Roteador X', modelo_part_number: 'RT-100', modelo_codigo_terceiros: 'EXT-RT',
              tipo_ativo_nome: 'Switch', tipo_ativo_codigo_terceiros: null,
              localidade_atual_nome: 'SP-001',
              created_at: '2026-01-01T00:00:00Z', updated_at: '2026-01-01T00:00:00Z'
            }
          ],
          total: 1, page: 1, pageSize: 10
        }
      }
    }),
    create: vi.fn().mockResolvedValue({ data: { success: true, data: { id: 99 } } }),
    update: vi.fn().mockResolvedValue({ data: { success: true } }),
    delete: vi.fn().mockResolvedValue({ data: { success: true } })
  }
}));

vi.mock('../services/cadastrosService', () => ({
  fabricantesService: {
    list: vi.fn().mockResolvedValue({ data: { success: true, data: { data: [{ id: 1, nome: 'Nokia', codigo_terceiros: 'NOK-001', status: 'ATIVO' }], total: 1, page: 1, pageSize: 200 } } })
  },
  tecnologiasService: {
    list: vi.fn().mockResolvedValue({ data: { success: true, data: { data: [], total: 0, page: 1, pageSize: 200 } } })
  },
  tiposAtivoService: {
    list: vi.fn().mockResolvedValue({ data: { success: true, data: { data: [{ id: 1, nome: 'Switch', status: 'ATIVO' }], total: 1, page: 1, pageSize: 200 } } })
  },
  modelosAtivoService: {
    list: vi.fn().mockResolvedValue({
      data: {
        success: true,
        data: {
          data: [
            {
              id: 1, nome: 'Roteador X',
              fabricante_id: 1, fabricante_nome: 'Nokia', fabricante_codigo_terceiros: 'NOK-001',
              tecnologia_id: null, tecnologia_nome: null, tecnologia_codigo_terceiros: null,
              tipo_ativo_id: 1, tipo_ativo_nome: 'Switch', tipo_ativo_codigo_terceiros: null,
              part_number: 'RT-100', codigo_terceiros: 'EXT-RT',
              status: 'ATIVO'
            }
          ],
          total: 1, page: 1, pageSize: 200
        }
      }
    })
  }
}));

import { ativosService } from '../services/ativosService';

function renderPage() {
  return render(
    <MemoryRouter>
      <Ativos />
    </MemoryRouter>
  );
}

// ─── tests ────────────────────────────────────────────────────────────────────

describe('P2-C3 Ativos — tabela com part_number', () => {
  beforeEach(() => vi.clearAllMocks());

  it('exibe part_number do modelo na tabela de ativos', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('RT-100')).toBeTruthy();
    });
  });

  it('exibe nome do modelo na tabela de ativos', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('Roteador X')).toBeTruthy();
    });
  });
});

describe('P2-C3 Ativos — formulário com modelo como campo primário', () => {
  beforeEach(() => vi.clearAllMocks());

  it('formulário mostra "Modelo" como campo obrigatório primeiro', async () => {
    renderPage();
    const btnNovo = await screen.findByText('Novo');
    fireEvent.click(btnNovo);

    await waitFor(() => {
      expect(screen.getByText('Modelo *')).toBeTruthy();
    });
  });

  it('formulário NÃO tem campo "Fabricante *" como editable select independente', async () => {
    renderPage();
    const btnNovo = await screen.findByText('Novo');
    fireEvent.click(btnNovo);

    await waitFor(() => {
      const labels = screen.queryAllByText('Fabricante *');
      expect(labels.length).toBe(0);
    });
  });

  it('ao selecionar modelo exibe informações derivadas em painel read-only', async () => {
    renderPage();
    const btnNovo = await screen.findByText('Novo');
    fireEvent.click(btnNovo);

    await waitFor(() => {
      expect(screen.getByText(/fabricante, tipo e tecnologia são derivados/i)).toBeTruthy();
    });
  });

  it('campo Código de Terceiros do ativo é editável', async () => {
    renderPage();
    const btnNovo = await screen.findByText('Novo');
    fireEvent.click(btnNovo);

    await waitFor(() => {
      const inputCodigo = screen.getByPlaceholderText(/código em sistema externo/i);
      expect(inputCodigo).toBeTruthy();
      fireEvent.change(inputCodigo, { target: { value: 'MEUCODIGO' } });
      expect((inputCodigo as HTMLInputElement).value).toBe('MEUCODIGO');
    });
  });

  it('ao salvar sem modelo_id exibe mensagem de erro e não chama API', async () => {
    renderPage();
    const btnNovo = await screen.findByText('Novo');
    fireEvent.click(btnNovo);

    const inputDescricao = await screen.findByPlaceholderText('Descrição do ativo');
    fireEvent.change(inputDescricao, { target: { value: 'Novo Ativo Teste' } });

    const btnSalvar = screen.getByText('Salvar');
    fireEvent.click(btnSalvar);

    await waitFor(() => {
      expect(screen.getByText('Modelo é obrigatório.')).toBeTruthy();
    });
    expect(vi.mocked(ativosService.create)).not.toHaveBeenCalled();
  });
});
