/**
 * P2-C3: Ativos — modelo como campo primário no formulário;
 *        campos derivados lidos do modelo (readonly);
 *        ativo.codigo_terceiros editável.
 */

import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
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
              loja_atual: '000100/01 — Loja Centro',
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
              part_number: 'RT-100', codigo_produto: 'EXT-RT',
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

async function openCreateDrawer() {
  renderPage();
  fireEvent.click(await screen.findByRole('button', { name: 'Novo ativo' }));
  return screen.findByRole('dialog', { name: 'Novo ativo' });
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

  it('formulário mostra "Modelo" como campo obrigatório logo após a descrição', async () => {
    const dialog = await openCreateDrawer();
    const modelo = within(dialog).getByRole('button', { name: /^Modelo Selecione o modelo/ });
    expect(modelo).toHaveAttribute('aria-required', 'true');
    // ordem dos campos: Descrição, Modelo, depois os opcionais
    const labels = within(dialog).getAllByText(/^(Descrição|Modelo|Número de série|Patrimônio)$/).map(el => el.textContent);
    expect(labels.slice(0, 2)).toEqual(['Descrição', 'Modelo']);
  });

  it('formulário NÃO tem campo "Fabricante" como select editável independente', async () => {
    const dialog = await openCreateDrawer();
    expect(within(dialog).queryByLabelText(/fabricante/i)).not.toBeInTheDocument();
    expect(within(dialog).queryByRole('button', { name: /fabricante/i })).not.toBeInTheDocument();
  });

  it('explica que fabricante, tipo e tecnologia vêm do modelo', async () => {
    const dialog = await openCreateDrawer();
    expect(within(dialog).getByText(/fabricante, tipo e tecnologia são derivados/i)).toBeTruthy();
  });

  it('ao selecionar modelo exibe informações derivadas em painel somente leitura', async () => {
    const dialog = await openCreateDrawer();
    fireEvent.click(within(dialog).getByRole('button', { name: /selecione o modelo/i }));
    fireEvent.click(await screen.findByRole('option', { name: /Roteador X/ }));

    const painel = await within(dialog).findByRole('region', { name: 'Dados do modelo' });
    expect(within(painel).getByText('Nokia')).toBeInTheDocument();
    expect(within(painel).getByText('NOK-001')).toBeInTheDocument();
    expect(within(painel).getByText('Switch')).toBeInTheDocument();
    expect(within(painel).getByText('RT-100')).toBeInTheDocument();
    expect(within(painel).getByText('EXT-RT')).toBeInTheDocument();
    expect(within(painel).getByText('Código do Produto')).toBeInTheDocument(); // bloco B05 (CAT-02)
    expect(within(painel).queryByRole('textbox')).not.toBeInTheDocument();
  });

  it('o Modelo gravado e Inativo (fora das opções) aparece com "(inativo)" na edição (bloco B05)', async () => {
    vi.mocked(ativosService.list).mockResolvedValueOnce({
      data: { success: true, data: { data: [{
        id: 2, business_unit_id: 1, descricao: 'Switch Beta', numero_serie: 'SN-002', patrimonio: null, codigo_terceiros: null,
        fabricante_id: 1, tecnologia_id: null, modelo_id: 9, tipo_ativo_id: 1, status: 'ATIVO',
        modelo_nome: 'Roteador Antigo', modelo_part_number: 'RA-1', created_at: '2026-01-01T00:00:00Z', updated_at: '2026-01-01T00:00:00Z',
      }], total: 1, page: 1, pageSize: 10 } },
    } as any);
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: /Editar ativo Switch Beta/ }));
    const dialog = await screen.findByRole('dialog', { name: 'Editar ativo' });
    expect(within(dialog).getByRole('button', { name: /^Modelo/ })).toHaveTextContent('Roteador Antigo [RA-1] (inativo)');
  });

  it('campo Código de terceiros do ativo é editável', async () => {
    const dialog = await openCreateDrawer();
    const inputCodigo = within(dialog).getByLabelText('Código de terceiros');
    expect(inputCodigo).toHaveAttribute('placeholder', expect.stringMatching(/código em sistema externo/i));
    fireEvent.change(inputCodigo, { target: { value: 'MEUCODIGO' } });
    expect((inputCodigo as HTMLInputElement).value).toBe('MEUCODIGO');
  });

  it('ao salvar sem modelo_id exibe mensagem junto do campo e não chama API', async () => {
    const dialog = await openCreateDrawer();
    fireEvent.change(within(dialog).getByLabelText('Descrição'), { target: { value: 'Novo Ativo Teste' } });

    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar' }));

    await waitFor(() => {
      expect(within(dialog).getAllByText('Modelo é obrigatório.').length).toBeGreaterThan(0);
    });
    expect(within(dialog).queryByText('Descrição é obrigatória.')).not.toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: /^Modelo Selecione o modelo/ })).toHaveAttribute('aria-invalid', 'true');
    expect(vi.mocked(ativosService.create)).not.toHaveBeenCalled();
  });
});
