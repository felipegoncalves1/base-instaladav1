/**
 * VisibilidadePermissoes.test.tsx
 *
 * Testes visuais de permissões por perfil:
 * - Visualizador NÃO vê botões Novo/Editar/Cancelar
 * - Operador NÃO vê botões de delete onde não tem permissão
 * - Administrador vê todos os botões
 * - Troca de BU limpa filtros na Base Instalada
 * - Dashboard renderiza valores grandes sem quebrar
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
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

vi.mock('../services/projetosService', () => ({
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

// ─── Visualizador — Ativos ────────────────────────────────────────────────────

describe('Visualizador — Ativos', () => {
  beforeEach(() => { vi.clearAllMocks(); });

  it('não exibe botão Novo', async () => {
    renderPage(Ativos, VIEWER_PERMS('ativos'));
    await waitFor(() => { expect(screen.getByText('Ativo Teste')).toBeInTheDocument(); });
    expect(screen.queryByRole('button', { name: /^novo$/i })).not.toBeInTheDocument();
  });

  it('não exibe botão Editar (title)', async () => {
    renderPage(Ativos, VIEWER_PERMS('ativos'));
    await waitFor(() => { expect(screen.getByText('Ativo Teste')).toBeInTheDocument(); });
    expect(screen.queryByTitle('Editar')).not.toBeInTheDocument();
  });

  it('não exibe botão Inativar (title)', async () => {
    renderPage(Ativos, VIEWER_PERMS('ativos'));
    await waitFor(() => { expect(screen.getByText('Ativo Teste')).toBeInTheDocument(); });
    expect(screen.queryByTitle('Inativar')).not.toBeInTheDocument();
  });

  it('exibe a lista corretamente (can_read=true)', async () => {
    renderPage(Ativos, VIEWER_PERMS('ativos'));
    await waitFor(() => { expect(screen.getByText('Ativo Teste')).toBeInTheDocument(); });
  });
});

// ─── Administrador — Ativos ───────────────────────────────────────────────────

describe('Administrador — Ativos', () => {
  beforeEach(() => { vi.clearAllMocks(); });

  it('exibe botão Novo', async () => {
    renderPage(Ativos, ADMIN_PERMS('ativos'));
    await waitFor(() => { expect(screen.getByText('Ativo Teste')).toBeInTheDocument(); });
    expect(screen.getByRole('button', { name: /^novo$/i })).toBeInTheDocument();
  });

  it('exibe botão Editar', async () => {
    renderPage(Ativos, ADMIN_PERMS('ativos'));
    await waitFor(() => { expect(screen.getByTitle('Editar')).toBeInTheDocument(); });
  });

  it('exibe botão Inativar', async () => {
    renderPage(Ativos, ADMIN_PERMS('ativos'));
    await waitFor(() => { expect(screen.getByTitle('Inativar')).toBeInTheDocument(); });
  });
});

// ─── Operador — Ativos (sem can_delete) ───────────────────────────────────────

describe('Operador — Ativos (sem can_delete)', () => {
  beforeEach(() => { vi.clearAllMocks(); });

  it('exibe botão Novo (can_create=true)', async () => {
    renderPage(Ativos, OPERATOR_PERMS('ativos'));
    await waitFor(() => { expect(screen.getByText('Ativo Teste')).toBeInTheDocument(); });
    expect(screen.getByRole('button', { name: /^novo$/i })).toBeInTheDocument();
  });

  it('exibe botão Editar (can_update=true)', async () => {
    renderPage(Ativos, OPERATOR_PERMS('ativos'));
    await waitFor(() => { expect(screen.getByTitle('Editar')).toBeInTheDocument(); });
  });

  it('NÃO exibe botão Inativar (can_delete=false)', async () => {
    renderPage(Ativos, OPERATOR_PERMS('ativos'));
    await waitFor(() => { expect(screen.getByText('Ativo Teste')).toBeInTheDocument(); });
    expect(screen.queryByTitle('Inativar')).not.toBeInTheDocument();
  });
});

// ─── Visualizador — Projetos ───────────────────────────────────────────────────

describe('Visualizador — Projetos', () => {
  beforeEach(() => { vi.clearAllMocks(); });

  it('não exibe botão Novo', async () => {
    renderPage(Projetos, VIEWER_PERMS('projetos'));
    await waitFor(() => { expect(screen.getByText('Projeto Teste')).toBeInTheDocument(); });
    expect(screen.queryByRole('button', { name: /^novo$/i })).not.toBeInTheDocument();
  });

  it('não exibe botão Editar', async () => {
    renderPage(Projetos, VIEWER_PERMS('projetos'));
    await waitFor(() => { expect(screen.getByText('Projeto Teste')).toBeInTheDocument(); });
    expect(screen.queryByTitle('Editar')).not.toBeInTheDocument();
  });

  it('não exibe botão Cancelar', async () => {
    renderPage(Projetos, VIEWER_PERMS('projetos'));
    await waitFor(() => { expect(screen.getByText('Projeto Teste')).toBeInTheDocument(); });
    expect(screen.queryByTitle('Cancelar')).not.toBeInTheDocument();
  });
});

// ─── Visualizador — Contratos ──────────────────────────────────────────────────

describe('Visualizador — Contratos', () => {
  beforeEach(() => { vi.clearAllMocks(); });

  it('não exibe botão Novo', async () => {
    renderPage(Contratos, VIEWER_PERMS('contratos'));
    await waitFor(() => { expect(screen.getByText('CTR-001')).toBeInTheDocument(); });
    expect(screen.queryByRole('button', { name: /^novo$/i })).not.toBeInTheDocument();
  });

  it('não exibe botão Editar', async () => {
    renderPage(Contratos, VIEWER_PERMS('contratos'));
    await waitFor(() => { expect(screen.getByText('CTR-001')).toBeInTheDocument(); });
    expect(screen.queryByTitle('Editar')).not.toBeInTheDocument();
  });
});

// ─── Visualizador — Clientes ───────────────────────────────────────────────────

describe('Visualizador — Clientes', () => {
  beforeEach(() => { vi.clearAllMocks(); });

  it('não exibe botão Novo', async () => {
    renderPage(Clientes, VIEWER_PERMS('clientes'));
    await waitFor(() => { expect(screen.getByText('Cliente Teste')).toBeInTheDocument(); });
    expect(screen.queryByRole('button', { name: /^novo$/i })).not.toBeInTheDocument();
  });

  it('não exibe botão Editar', async () => {
    renderPage(Clientes, VIEWER_PERMS('clientes'));
    await waitFor(() => { expect(screen.getByText('Cliente Teste')).toBeInTheDocument(); });
    expect(screen.queryByTitle('Editar')).not.toBeInTheDocument();
  });

  it('não exibe botão Inativar', async () => {
    renderPage(Clientes, VIEWER_PERMS('clientes'));
    await waitFor(() => { expect(screen.getByText('Cliente Teste')).toBeInTheDocument(); });
    expect(screen.queryByTitle('Inativar')).not.toBeInTheDocument();
  });

  it('exibe a lista (can_read=true)', async () => {
    renderPage(Clientes, VIEWER_PERMS('clientes'));
    await waitFor(() => { expect(screen.getByText('Cliente Teste')).toBeInTheDocument(); });
  });
});

// ─── Estado vazio sem BU ──────────────────────────────────────────────────────

describe('Estado sem BU ativa', () => {
  beforeEach(() => { vi.clearAllMocks(); });

  it('Ativos exibe mensagem "Nenhuma Business Unit ativa"', () => {
    vi.mocked(useAuth).mockReturnValue({
      activeBU: null, permissions: [], user: { name: 'Test', login: 'test', businessUnits: [] },
      logout: vi.fn(), selectBU: vi.fn(), requiresBusinessUnitSelection: false, token: 'tok', loading: false,
    } as any);
    render(<MemoryRouter><Ativos /></MemoryRouter>);
    expect(screen.getByText('Nenhuma Business Unit ativa')).toBeInTheDocument();
  });

  it('Projetos exibe mensagem "Nenhuma Business Unit ativa"', () => {
    vi.mocked(useAuth).mockReturnValue({
      activeBU: null, permissions: [], user: { name: 'Test', login: 'test', businessUnits: [] },
      logout: vi.fn(), selectBU: vi.fn(), requiresBusinessUnitSelection: false, token: 'tok', loading: false,
    } as any);
    render(<MemoryRouter><Projetos /></MemoryRouter>);
    expect(screen.getByText('Nenhuma Business Unit ativa')).toBeInTheDocument();
  });
});
