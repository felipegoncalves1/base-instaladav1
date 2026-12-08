/**
 * P2-C3 + bloco B05: Catálogo de Equipamentos — Código de Terceiros em fabricantes/tecnologias/tipos; Part Number e Código do Produto (o antigo
 * Código de Terceiros do Modelo) em modelos; Tecnologia de Equipamento obrigatória no Modelo (CAT-02).
 */

import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { MemoryRouter, Routes, Route } from 'react-router-dom';
import { CadastrosAuxiliares } from '../pages/CadastrosAuxiliares';

// ─── mocks ────────────────────────────────────────────────────────────────────

vi.mock('../context/AuthContext', () => ({
  useAuth: () => ({
    activeBU: { business_unit_id: 1, business_unit_name: 'Empresa Teste', business_unit_code: 'TST', role_id: 1, role_name: 'Administrador' },
    permissions: [
      { module_name: 'fabricantes', can_read: true, can_create: true, can_update: true, can_delete: true },
      { module_name: 'tecnologias', can_read: true, can_create: true, can_update: true, can_delete: true },
      { module_name: 'tipos_ativo', can_read: true, can_create: true, can_update: true, can_delete: true },
      { module_name: 'modelos_ativo', can_read: true, can_create: true, can_update: true, can_delete: true },
    ],
  }),
}));

const { lista, extras } = vi.hoisted(() => ({
  lista: (data: unknown[]) => ({ data: { success: true, data: { data, total: data.length, page: 1, pageSize: 10 } } }),
  extras: () => ({
    getById: vi.fn(),
    update: vi.fn().mockResolvedValue({ data: { success: true } }),
    inativar: vi.fn(),
    reativar: vi.fn(),
    empresas: vi.fn().mockResolvedValue({ data: { success: true, data: [] } }),
    destinos: vi.fn().mockResolvedValue({ data: { success: true, data: [] } }),
    destinosPorNome: vi.fn().mockResolvedValue({ data: { success: true, data: [] } }),
    replicar: vi.fn(),
  }),
}));

vi.mock('../services/cadastrosService', () => ({
  fabricantesService: {
    ...extras(),
    list: vi.fn().mockResolvedValue(lista([
      { id: 1, business_unit_id: 1, nome: 'Nokia', codigo_terceiros: 'NOK-001', status: 'ATIVO', created_at: '2026-01-01T00:00:00Z', updated_at: '2026-01-01T00:00:00Z' },
    ])),
    create: vi.fn().mockResolvedValue({ data: { success: true, data: { id: 2 } } }),
  },
  tecnologiasService: {
    ...extras(),
    list: vi.fn().mockResolvedValue(lista([
      { id: 1, business_unit_id: 1, nome: '5G', codigo_terceiros: null, status: 'ATIVO', created_at: '2026-01-01T00:00:00Z', updated_at: '2026-01-01T00:00:00Z' },
    ])),
    create: vi.fn(),
  },
  tiposAtivoService: {
    ...extras(),
    list: vi.fn().mockResolvedValue(lista([
      { id: 1, nome: 'Switch', status: 'ATIVO', created_at: '2026-01-01T00:00:00Z', updated_at: '2026-01-01T00:00:00Z' },
    ])),
    create: vi.fn(),
  },
  modelosAtivoService: {
    list: vi.fn().mockResolvedValue(lista([
      {
        id: 1, business_unit_id: 1, nome: 'Roteador X',
        fabricante_id: 1, fabricante_nome: 'Nokia', fabricante_codigo_terceiros: 'NOK-001', fabricante_status: 'ATIVO',
        tecnologia_id: 1, tecnologia_nome: '5G', tecnologia_codigo_terceiros: null, tecnologia_status: 'ATIVO',
        tipo_ativo_id: 1, tipo_ativo_nome: 'Switch', tipo_ativo_codigo_terceiros: null, tipo_ativo_status: 'INATIVO',
        part_number: 'RT-100', codigo_produto: 'PRD-RT', descricao: null,
        status: 'ATIVO', created_at: '2026-01-01T00:00:00Z', updated_at: '2026-01-01T00:00:00Z',
      },
    ])),
    getById: vi.fn(),
    create: vi.fn().mockResolvedValue({ data: { success: true, data: { id: 10 } } }),
    update: vi.fn().mockResolvedValue({ data: { success: true } }),
    inativar: vi.fn(),
    reativar: vi.fn(),
    previaReplica: vi.fn(),
    replicar: vi.fn(),
    relatorioConversao: vi.fn(),
  },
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

describe('P2-C3 Catálogo — Fabricantes com Código de Terceiros', () => {
  beforeEach(() => vi.clearAllMocks());

  it('exibe coluna "Código de terceiros" na tabela de fabricantes', async () => {
    renderPage('fabricantes');
    expect(await screen.findByRole('columnheader', { name: 'Código de terceiros' })).toBeTruthy();
  });

  it('exibe o valor do codigo_terceiros do fabricante na tabela', async () => {
    renderPage('fabricantes');
    expect(await screen.findByText('NOK-001')).toBeTruthy();
  });

  it('formulário de novo fabricante contém campo Código de Terceiros', async () => {
    renderPage('fabricantes');
    fireEvent.click(await screen.findByRole('button', { name: 'Novo fabricante' }));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByLabelText('Código de terceiros')).toHaveAttribute('placeholder', expect.stringMatching(/código em sistema externo/i));
  });

  it('ao criar fabricante envia objeto com nome e codigo_terceiros', async () => {
    renderPage('fabricantes');
    fireEvent.click(await screen.findByRole('button', { name: 'Novo fabricante' }));
    const dialog = await screen.findByRole('dialog');
    fireEvent.change(within(dialog).getByPlaceholderText(/nome do fabricante/i), { target: { value: 'Ericsson' } });
    fireEvent.change(within(dialog).getByPlaceholderText(/código em sistema externo/i), { target: { value: 'ERC-999' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar' }));

    await waitFor(() => {
      expect(vi.mocked(fabricantesService.create)).toHaveBeenCalledWith(expect.objectContaining({ nome: 'Ericsson', codigo_terceiros: 'ERC-999' }));
    });
  });
});

describe('P2-C3 Catálogo — Modelos com Part Number e Código do Produto', () => {
  beforeEach(() => vi.clearAllMocks());

  it('exibe colunas Part Number e Código do Produto na tabela de modelos', async () => {
    renderPage('modelos-ativo');
    expect(await screen.findByRole('columnheader', { name: 'Part Number' })).toBeTruthy();
    expect(screen.getByRole('columnheader', { name: 'Código do Produto' })).toBeTruthy();
  });

  it('exibe os valores part_number e codigo_produto do modelo na tabela, com "(inativo)" na relação Inativa', async () => {
    renderPage('modelos-ativo');
    expect(await screen.findByText('RT-100')).toBeTruthy();
    expect(screen.getByText('PRD-RT')).toBeTruthy();
    expect(screen.getByText('Switch (inativo)')).toBeTruthy();
  });

  it('Tecnologia de Equipamento é obrigatória no formulário (CAT-02), como Fabricante e Tipo de Ativo', async () => {
    renderPage('modelos-ativo');
    fireEvent.click(await screen.findByRole('button', { name: 'Novo modelo de ativo' }));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByRole('button', { name: /^Tecnologia de Equipamento/ })).toHaveAttribute('aria-required', 'true');
    expect(within(dialog).getByRole('button', { name: /^Fabricante/ })).toHaveAttribute('aria-required', 'true');
  });

  it('formulário de modelo contém campos Part Number e Código do Produto, sem o campo Situação', async () => {
    renderPage('modelos-ativo');
    fireEvent.click(await screen.findByRole('button', { name: 'Novo modelo de ativo' }));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByLabelText('Part Number')).toBeTruthy();
    expect(within(dialog).getByLabelText('Código do Produto')).toBeTruthy();
    expect(within(dialog).queryByLabelText('Situação')).toBeNull();
  });

  it('ao criar modelo envia as relações, Part Number e Código do Produto', async () => {
    renderPage('modelos-ativo');
    fireEvent.click(await screen.findByRole('button', { name: 'Novo modelo de ativo' }));
    const dialog = await screen.findByRole('dialog');
    fireEvent.change(within(dialog).getByPlaceholderText('Nome do modelo'), { target: { value: 'Roteador Z' } });
    fireEvent.change(within(dialog).getByLabelText('Part Number'), { target: { value: ' RZ-1 ' } });
    fireEvent.change(within(dialog).getByLabelText('Código do Produto'), { target: { value: 'PRD-RZ' } });

    fireEvent.click(within(dialog).getByRole('button', { name: /^Fabricante/ }));
    fireEvent.click(await screen.findByRole('option', { name: 'Nokia' }));
    fireEvent.click(within(dialog).getByRole('button', { name: /^Tecnologia de Equipamento/ }));
    fireEvent.click(await screen.findByRole('option', { name: '5G' }));
    fireEvent.click(within(dialog).getByRole('button', { name: /^Tipo de Ativo/ }));
    fireEvent.click(await screen.findByRole('option', { name: 'Switch' }));

    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar' }));

    await waitFor(() => {
      expect(vi.mocked(modelosAtivoService.create)).toHaveBeenCalledWith({
        fabricante_id: 1, tecnologia_id: 1, tipo_ativo_id: 1, nome: 'Roteador Z', part_number: 'RZ-1', codigo_produto: 'PRD-RZ', descricao: null,
      });
    });
  });
});
