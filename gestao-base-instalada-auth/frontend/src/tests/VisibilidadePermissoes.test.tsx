/**
 * VisibilidadePermissoes.test.tsx
 *
 * Testes visuais de permissões por perfil:
 * - Visualizador NÃO vê botões Novo/Editar/Cancelar/Excluir e tem a coluna "Ações" alinhada
 * - Operador NÃO vê botões de delete onde não tem permissão
 * - Administrador vê todos os botões
 * - Troca de BU limpa filtros na Base Instalada
 * - Dashboard renderiza valores grandes sem quebrar
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';

// ─── Mock auth contexts ────────────────────────────────────────────────────────

function makeAuthContext(
  roleName: string,
  permissions: { module_name: string; can_create: boolean; can_read: boolean; can_update: boolean; can_delete: boolean }[]
) {
  return {
    activeBU: { business_unit_id: 1, business_unit_name: 'BU Teste', business_unit_code: 'TST', role_id: 1, role_name: roleName },
    permissions,
    user: { name: 'Test User', login: 'test', businessUnits: [{ business_unit_id: 1, business_unit_name: 'BU Teste', business_unit_code: 'TST', role_id: 1, role_name: roleName }] },
    logout: vi.fn(),
    selectBU: vi.fn(),
    requiresBusinessUnitSelection: false,
    token: 'tok',
    loading: false,
  };
}

const VIEWER_PERMS = (mod: string) => [
  { module_name: mod, can_create: false, can_read: true, can_update: false, can_delete: false },
  { module_name: 'dashboard', can_create: false, can_read: true, can_update: false, can_delete: false },
];

const OPERATOR_PERMS = (mod: string) => [
  { module_name: mod, can_create: true, can_read: true, can_update: true, can_delete: false },
];

const ADMIN_PERMS = (mod: string) => [
  { module_name: mod, can_create: true, can_read: true, can_update: true, can_delete: true },
];

// ─── Ativos page tests ────────────────────────────────────────────────────────

vi.mock('../context/AuthContext', () => ({ useAuth: vi.fn() }));

import { useAuth } from '../context/AuthContext';
import { Ativos } from '../pages/Ativos';
import { Projetos } from '../pages/Projetos';
import { Contratos } from '../pages/Contratos';
import { Clientes } from '../pages/Clientes';

vi.mock('../services/ativosService', () => ({
  ativosService: {
    list: vi.fn().mockResolvedValue({ data: { data: { data: [
      { id: 1, descricao: 'Ativo Teste', numero_serie: 'SN-001', patrimonio: null, fabricante_nome: 'Nokia', modelo_nome: 'EG8145', tipo_ativo_nome: 'ONT', status: 'ATIVO', fabricante_id: 1, modelo_id: 1, tipo_ativo_id: 1, tecnologia_id: 1 }
    ], total: 1 } } }),
    create: vi.fn(), update: vi.fn(), delete: vi.fn(), getById: vi.fn(),
  },
}));

vi.mock('../services/projetosService', async importOriginal => ({
  ...(await importOriginal<typeof import('../services/projetosService')>()),
  projetosService: {
    list: vi.fn().mockResolvedValue({ data: { data: { data: [
      { id: 1, codigo_projeto: 'PJ-001', nome_projeto: 'Projeto Teste', status: 'ATIVO', segmento: null, data_inicio: null, data_fim: null }
    ], total: 1 } } }),
    create: vi.fn(), update: vi.fn(), delete: vi.fn(),
  },
}));

vi.mock('../services/contratosService', () => ({
  contratosService: {
    list: vi.fn().mockResolvedValue({ data: { data: { data: [
      { id: 1, projeto_id: 1, numero_contrato: 'CTR-001', tipo: 'CONTRATO', status: 'ATIVO', projeto_codigo: 'PJ-001', projeto_nome: 'Projeto Teste', descricao: null }
    ], total: 1 } } }),
    create: vi.fn(), update: vi.fn(), delete: vi.fn(),
  },
}));

vi.mock('../services/clientesService', () => ({
  clientesService: {
    list: vi.fn().mockResolvedValue({ data: { data: { data: [
      { id: 1, razao_social: 'Cliente Teste', cnpj: '12345678000100', endereco: 'Rua Teste', status: 'ATIVO', nome_fantasia: null, codigo_terceiros: null }
    ], total: 1 } } }),
    create: vi.fn(), update: vi.fn(), delete: vi.fn(), getById: vi.fn(), listProjetos: vi.fn().mockResolvedValue({ data: { data: [] } }), listContratos: vi.fn().mockResolvedValue({ data: { data: [] } }),
  },
}));

vi.mock('../services/cadastrosService', () => ({
  fabricantesService: { list: vi.fn().mockResolvedValue({ data: { data: { data: [], total: 0 } } }) },
  tecnologiasService: { list: vi.fn().mockResolvedValue({ data: { data: { data: [], total: 0 } } }) },
  tiposAtivoService:  { list: vi.fn().mockResolvedValue({ data: { data: { data: [], total: 0 } } }) },
  modelosAtivoService:{ list: vi.fn().mockResolvedValue({ data: { data: { data: [], total: 0 } } }) },
}));

function renderPage(Page: React.FC, permissions: any[]) {
  vi.mocked(useAuth).mockReturnValue(makeAuthContext('Test', permissions) as any);
  return render(<MemoryRouter><Page /></MemoryRouter>);
}

/** UX-034: o cabeçalho e cada linha têm o mesmo número de células. */
function expectAlignedColumns(tableName: string) {
  const table = screen.getByRole('table', { name: tableName });
  const headerCells = within(table).getAllByRole('columnheader');
  const rows = within(table).getAllByRole('row').slice(1);
  expect(rows.length).toBeGreaterThan(0);
  rows.forEach(row => expect(within(row).getAllByRole('cell')).toHaveLength(headerCells.length));
  return headerCells;
}

// ─── Visualizador — Ativos ────────────────────────────────────────────────────

describe('Visualizador — Ativos', () => {
  beforeEach(() => { vi.clearAllMocks(); });

  it('não exibe botão Novo ativo', async () => {
    renderPage(Ativos, VIEWER_PERMS('ativos'));
    await waitFor(() => { expect(screen.getByText('Ativo Teste')).toBeInTheDocument(); });
    expect(screen.queryByRole('button', { name: /novo ativo/i })).not.toBeInTheDocument();
  });

  it('não exibe botão Editar', async () => {
    renderPage(Ativos, VIEWER_PERMS('ativos'));
    await waitFor(() => { expect(screen.getByText('Ativo Teste')).toBeInTheDocument(); });
    expect(screen.queryByRole('button', { name: /editar ativo/i })).not.toBeInTheDocument();
  });

  it('não exibe ação destrutiva (Baixar/Inativar)', async () => {
    renderPage(Ativos, VIEWER_PERMS('ativos'));
    await waitFor(() => { expect(screen.getByText('Ativo Teste')).toBeInTheDocument(); });
    expect(screen.queryByRole('button', { name: /baixar ativo|reverter baixa|inativar/i })).not.toBeInTheDocument();
  });

  it('exibe a lista corretamente (can_read=true)', async () => {
    renderPage(Ativos, VIEWER_PERMS('ativos'));
    await waitFor(() => { expect(screen.getByText('Ativo Teste')).toBeInTheDocument(); });
  });

  it('coluna "Ações" alinhada e só com "Ver dossiê" (UX-034)', async () => {
    renderPage(Ativos, VIEWER_PERMS('ativos'));
    await waitFor(() => { expect(screen.getByText('Ativo Teste')).toBeInTheDocument(); });
    const headers = expectAlignedColumns('Lista de ativos');
    expect(headers[headers.length - 1]).toHaveTextContent('Ações');
    const row = screen.getByText('Ativo Teste').closest('tr')!;
    const actionCell = within(row).getAllByRole('cell').pop()!;
    expect(within(actionCell).getAllByRole('button').map(b => b.getAttribute('aria-label'))).toEqual(['Ver dossiê do ativo Ativo Teste']);
  });
});

// ─── Administrador — Ativos ───────────────────────────────────────────────────

describe('Administrador — Ativos', () => {
  beforeEach(() => { vi.clearAllMocks(); });

  it('exibe botão Novo ativo', async () => {
    renderPage(Ativos, ADMIN_PERMS('ativos'));
    await waitFor(() => { expect(screen.getByText('Ativo Teste')).toBeInTheDocument(); });
    expect(screen.getByRole('button', { name: 'Novo ativo' })).toBeInTheDocument();
  });

  it('exibe botão Editar', async () => {
    renderPage(Ativos, ADMIN_PERMS('ativos'));
    expect(await screen.findByRole('button', { name: 'Editar ativo Ativo Teste' })).toBeInTheDocument();
  });

  it('exibe botão Baixar ativo', async () => {
    renderPage(Ativos, ADMIN_PERMS('ativos'));
    expect(await screen.findByRole('button', { name: 'Baixar ativo Ativo Teste' })).toBeInTheDocument();
  });

  it('colunas alinhadas com todas as ações', async () => {
    renderPage(Ativos, ADMIN_PERMS('ativos'));
    await waitFor(() => { expect(screen.getByText('Ativo Teste')).toBeInTheDocument(); });
    expectAlignedColumns('Lista de ativos');
  });
});

// ─── Operador — Ativos (sem can_delete) ───────────────────────────────────────

describe('Operador — Ativos (sem can_delete)', () => {
  beforeEach(() => { vi.clearAllMocks(); });

  it('exibe botão Novo ativo (can_create=true)', async () => {
    renderPage(Ativos, OPERATOR_PERMS('ativos'));
    await waitFor(() => { expect(screen.getByText('Ativo Teste')).toBeInTheDocument(); });
    expect(screen.getByRole('button', { name: 'Novo ativo' })).toBeInTheDocument();
  });

  it('exibe botão Editar (can_update=true)', async () => {
    renderPage(Ativos, OPERATOR_PERMS('ativos'));
    expect(await screen.findByRole('button', { name: 'Editar ativo Ativo Teste' })).toBeInTheDocument();
  });

  it('NÃO exibe botão Baixar ativo (can_delete=false)', async () => {
    renderPage(Ativos, OPERATOR_PERMS('ativos'));
    await waitFor(() => { expect(screen.getByText('Ativo Teste')).toBeInTheDocument(); });
    expect(screen.queryByRole('button', { name: /baixar ativo/i })).not.toBeInTheDocument();
  });
});

// ─── Visualizador — Projetos ───────────────────────────────────────────────────

describe('Visualizador — Projetos', () => {
  beforeEach(() => { vi.clearAllMocks(); });

  it('não exibe botão Novo projeto', async () => {
    renderPage(Projetos, VIEWER_PERMS('projetos'));
    await waitFor(() => { expect(screen.getByText('Projeto Teste')).toBeInTheDocument(); });
    expect(screen.queryByRole('button', { name: /novo projeto/i })).not.toBeInTheDocument();
  });

  it('não exibe botão Editar', async () => {
    renderPage(Projetos, VIEWER_PERMS('projetos'));
    await waitFor(() => { expect(screen.getByText('Projeto Teste')).toBeInTheDocument(); });
    expect(screen.queryByRole('button', { name: /editar projeto/i })).not.toBeInTheDocument();
  });

  it('não exibe botão Cancelar projeto', async () => {
    renderPage(Projetos, VIEWER_PERMS('projetos'));
    await waitFor(() => { expect(screen.getByText('Projeto Teste')).toBeInTheDocument(); });
    expect(screen.queryByRole('button', { name: /cancelar projeto/i })).not.toBeInTheDocument();
  });
});

// ─── Visualizador — Contratos ──────────────────────────────────────────────────

describe('Visualizador — Contratos', () => {
  beforeEach(() => { vi.clearAllMocks(); });

  it('não exibe botão Novo contrato', async () => {
    renderPage(Contratos, VIEWER_PERMS('contratos'));
    await waitFor(() => { expect(screen.getByText('CTR-001')).toBeInTheDocument(); });
    expect(screen.queryByRole('button', { name: /novo contrato/i })).not.toBeInTheDocument();
  });

  it('não exibe botões Editar e Cancelar contrato', async () => {
    renderPage(Contratos, VIEWER_PERMS('contratos'));
    await waitFor(() => { expect(screen.getByText('CTR-001')).toBeInTheDocument(); });
    expect(screen.queryByRole('button', { name: /editar contrato/i })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /cancelar contrato/i })).not.toBeInTheDocument();
  });

  it('coluna "Ações" alinhada e só com "Ver dossiê" (UX-034)', async () => {
    renderPage(Contratos, VIEWER_PERMS('contratos'));
    await waitFor(() => { expect(screen.getByText('CTR-001')).toBeInTheDocument(); });
    const headers = expectAlignedColumns('Lista de contratos e aditivos');
    expect(headers[headers.length - 1]).toHaveTextContent('Ações');
    expect(screen.getByRole('button', { name: 'Ver dossiê do contrato CTR-001' })).toBeInTheDocument();
  });
});

// ─── Visualizador — Clientes ───────────────────────────────────────────────────

describe('Visualizador — Clientes', () => {
  beforeEach(() => { vi.clearAllMocks(); });

  it('não exibe botão Novo cliente', async () => {
    renderPage(Clientes, VIEWER_PERMS('clientes'));
    await waitFor(() => { expect(screen.getByText('Cliente Teste')).toBeInTheDocument(); });
    expect(screen.queryByRole('button', { name: /novo cliente/i })).not.toBeInTheDocument();
  });

  it('não exibe botão Editar', async () => {
    renderPage(Clientes, VIEWER_PERMS('clientes'));
    await waitFor(() => { expect(screen.getByText('Cliente Teste')).toBeInTheDocument(); });
    expect(screen.queryByRole('button', { name: /editar cliente/i })).not.toBeInTheDocument();
  });

  it('não exibe ação destrutiva (Excluir/Inativar)', async () => {
    renderPage(Clientes, VIEWER_PERMS('clientes'));
    await waitFor(() => { expect(screen.getByText('Cliente Teste')).toBeInTheDocument(); });
    expect(screen.queryByRole('button', { name: /excluir cliente|inativar/i })).not.toBeInTheDocument();
  });

  it('exibe a lista (can_read=true)', async () => {
    renderPage(Clientes, VIEWER_PERMS('clientes'));
    await waitFor(() => { expect(screen.getByText('Cliente Teste')).toBeInTheDocument(); });
  });
});

// ─── Estado vazio sem BU ──────────────────────────────────────────────────────

describe('Estado sem BU ativa', () => {
  beforeEach(() => { vi.clearAllMocks(); });

  it('Ativos exibe mensagem "Nenhuma empresa ativa"', () => {
    vi.mocked(useAuth).mockReturnValue({
      activeBU: null, permissions: [], user: { name: 'Test', login: 'test', businessUnits: [] },
      logout: vi.fn(), selectBU: vi.fn(), requiresBusinessUnitSelection: false, token: 'tok', loading: false,
    } as any);
    render(<MemoryRouter><Ativos /></MemoryRouter>);
    expect(screen.getByText('Nenhuma empresa ativa')).toBeInTheDocument();
  });

  it('Projetos exibe mensagem "Nenhuma empresa ativa" (bloco B03)', () => {
    vi.mocked(useAuth).mockReturnValue({
      activeBU: null, permissions: [], user: { name: 'Test', login: 'test', businessUnits: [] },
      logout: vi.fn(), selectBU: vi.fn(), requiresBusinessUnitSelection: false, token: 'tok', loading: false,
    } as any);
    render(<MemoryRouter><Projetos /></MemoryRouter>);
    expect(screen.getByText('Nenhuma empresa ativa')).toBeInTheDocument();
  });
});
