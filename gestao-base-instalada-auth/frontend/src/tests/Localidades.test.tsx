/**
 * Localidades.test.tsx
 * Tests for the Localidades page and menu visibility
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { Localidades } from '../pages/Localidades';
import { AppToaster } from '../components/ui/Toast';

vi.mock('../context/AuthContext', () => ({ useAuth: vi.fn() }));
vi.mock('../services/api', () => ({ default: { get: vi.fn(), post: vi.fn(), put: vi.fn(), delete: vi.fn() } }));

import { useAuth } from '../context/AuthContext';
import api from '../services/api';

const MOCK_BU = { business_unit_id: 1, business_unit_name: 'BU Teste', business_unit_code: 'BT', role_id: 1, role_name: 'Administrador' };

const WITH_PERM = [
  { module_name: 'localidades',  can_read: true,  can_create: true,  can_update: true,  can_delete: true,  description: null },
  { module_name: 'clientes',     can_read: true,  can_create: false, can_update: false, can_delete: false, description: null },
];
const READ_ONLY = [
  { module_name: 'localidades',  can_read: true,  can_create: false, can_update: false, can_delete: false, description: null },
  { module_name: 'clientes',     can_read: true,  can_create: false, can_update: false, can_delete: false, description: null },
];

const MOCK_LOCALIDADES = {
  data: { data: {
    data: [
      { id: 1, cliente_id: 10, cliente_nome: 'Empresa ABC', codigo_localidade: 'SP-001', nome: 'Filial SP', tipo_localidade: 'FILIAL', cidade: 'São Paulo', estado: 'SP', status: 'ATIVO', created_at: '2026-01-01T00:00:00Z' },
      { id: 2, cliente_id: 10, cliente_nome: 'Empresa ABC', codigo_localidade: null, nome: 'Matriz', tipo_localidade: 'MATRIZ', cidade: 'Campinas', estado: 'SP', status: 'ATIVO', created_at: '2026-01-02T00:00:00Z' },
    ],
    total: 2, page: 1, pageSize: 15,
  }},
};

const MOCK_CLIENTES = { data: { data: { data: [{ id: 10, razao_social: 'Empresa ABC' }] } } };

function makeAuth(perms = WITH_PERM) {
  return {
    user: { name: 'Admin', login: 'admin', businessUnits: [MOCK_BU] },
    activeBU: MOCK_BU, permissions: perms,
    logout: vi.fn(), selectBU: vi.fn(), requiresBusinessUnitSelection: false, token: 'tok', loading: false, sessionInactivityMinutes: 30,
  };
}

function renderPage() {
  return render(<MemoryRouter><AppToaster /><Localidades /></MemoryRouter>);
}

async function openNovaLocalidade() {
  renderPage();
  fireEvent.click(await screen.findByRole('button', { name: /nova localidade/i }));
  return screen.findByRole('dialog');
}

beforeEach(() => {
  vi.clearAllMocks();
  vi.mocked(useAuth).mockReturnValue(makeAuth() as any);
  vi.mocked(api.get).mockImplementation(async (url: string) => {
    if (url.includes('/v1/localidades')) return MOCK_LOCALIDADES;
    if (url.includes('/v1/clientes')) return MOCK_CLIENTES;
    return { data: { data: { data: [] } } };
  });
  vi.mocked(api.post).mockResolvedValue({ data: { data: { id: 99 } } });
  vi.mocked(api.put).mockResolvedValue({ data: {} });
  vi.mocked(api.delete).mockResolvedValue({ data: {} });
});

// ─── Listagem ─────────────────────────────────────────────────────────────────

describe('Localidades — listagem', () => {
  it('renderiza título da página como único h1', async () => {
    renderPage();
    expect(await screen.findByRole('heading', { level: 1, name: 'Localidades' })).toBeInTheDocument();
    expect(screen.getAllByRole('heading', { level: 1 })).toHaveLength(1);
  });

  it('lista localidades após carregar', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('Filial SP')).toBeInTheDocument();
      // "Matriz" é o nome de uma localidade e também o rótulo do tipo dela
      expect(screen.getAllByText('Matriz')).toHaveLength(2);
    });
    expect(screen.getAllByRole('row')).toHaveLength(3);
  });

  it('mostra tipo de localidade com rótulo legível', async () => {
    renderPage();
    await screen.findByText('Filial SP');
    const table = screen.getByRole('table');
    expect(within(table).getByText('Filial')).toBeInTheDocument();
    expect(within(table).queryByText('FILIAL')).not.toBeInTheDocument();
  });

  it('mostra cidade e estado', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('São Paulo / SP')).toBeInTheDocument());
  });

  it('mostra badge de status com rótulo pt-BR (sem código cru)', async () => {
    renderPage();
    await screen.findByText('Filial SP');
    const table = screen.getByRole('table');
    expect(within(table).getAllByText('Ativo').length).toBe(2);
    expect(within(table).queryByText('ATIVO')).not.toBeInTheDocument();
  });

  it('mostra estado vazio quando não há localidades', async () => {
    vi.mocked(api.get).mockImplementation(async (url: string) => {
      if (url.includes('/v1/localidades')) return { data: { data: { data: [], total: 0, page: 1, pageSize: 15 } } };
      if (url.includes('/v1/clientes')) return MOCK_CLIENTES;
      return { data: { data: { data: [] } } };
    });
    renderPage();
    await waitFor(() => expect(screen.getByText(/Nenhuma localidade encontrada/i)).toBeInTheDocument());
  });

  it('mostra erro com "Tentar novamente" e refaz a consulta', async () => {
    let fail = true;
    vi.mocked(api.get).mockImplementation(async (url: string) => {
      if (url.includes('/v1/localidades')) {
        if (fail) throw { response: { data: { error: 'Falha no servidor' } } };
        return MOCK_LOCALIDADES;
      }
      if (url.includes('/v1/clientes')) return MOCK_CLIENTES;
      return { data: { data: { data: [] } } };
    });
    renderPage();
    const alert = await screen.findByRole('alert');
    expect(within(alert).getByText('Não foi possível carregar localidades.')).toBeInTheDocument();
    expect(within(alert).getByText('Falha no servidor')).toBeInTheDocument();
    fail = false;
    fireEvent.click(within(alert).getByRole('button', { name: 'Tentar novamente' }));
    expect(await screen.findByText('Filial SP')).toBeInTheDocument();
  });

  it('erro no envelope da API (objeto com code e message) mostra a mensagem', async () => {
    vi.mocked(api.get).mockImplementation(async (url: string) => {
      if (url.includes('/v1/localidades')) throw { response: { status: 500, data: { error: { code: 'INTERNAL_ERROR', message: 'Erro ao listar localidades.' } } } };
      if (url.includes('/v1/clientes')) return MOCK_CLIENTES;
      return { data: { data: { data: [] } } };
    });
    renderPage();
    const alert = await screen.findByRole('alert');
    expect(within(alert).getByText('Erro ao listar localidades.')).toBeInTheDocument();
  });

  // CLI-07 (bloco B08): depois da conversão a rota não existe mais (404); a tela avisa onde ficaram as lojas.
  it('depois da conversão das Localidades (rota 404) avisa que as lojas estão em Clientes', async () => {
    vi.mocked(api.get).mockImplementation(async (url: string) => {
      if (url.includes('/v1/localidades')) throw { response: { status: 404, data: { error: { code: 'ROUTE_NOT_FOUND', message: 'Rota não encontrada.' } } } };
      if (url.includes('/v1/clientes')) return MOCK_CLIENTES;
      return { data: { data: { data: [] } } };
    });
    renderPage();
    expect(await screen.findByText('As Localidades foram convertidas em Clientes (lojas).')).toBeInTheDocument();
    expect(screen.getByText(/as lojas estão em Clientes/)).toBeInTheDocument();
    expect(screen.queryByText('Não foi possível carregar localidades.')).not.toBeInTheDocument();
  });
});

// ─── Permissões ───────────────────────────────────────────────────────────────

describe('Localidades — permissões', () => {
  it('mostra botão Nova localidade com can_create', async () => {
    renderPage();
    expect(await screen.findByRole('button', { name: /nova localidade/i })).toBeInTheDocument();
  });

  it('NÃO mostra botão Nova localidade nem a coluna Ações sem permissões de escrita', async () => {
    vi.mocked(useAuth).mockReturnValue(makeAuth(READ_ONLY) as any);
    renderPage();
    await waitFor(() => screen.getByText('Filial SP'));
    expect(screen.queryByRole('button', { name: /nova localidade/i })).not.toBeInTheDocument();
    expect(screen.queryByRole('columnheader', { name: 'Ações' })).not.toBeInTheDocument();
    const headerCells = screen.getAllByRole('columnheader').length;
    const firstRowCells = within(screen.getAllByRole('row')[1]).getAllByRole('cell').length;
    expect(firstRowCells).toBe(headerCells);
  });

  it('botões de ação da linha têm nome acessível com o registro', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Filial SP'));
    expect(screen.getByRole('button', { name: 'Editar localidade Filial SP' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Excluir localidade Filial SP' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Ações' })).toBeInTheDocument();
  });
});

// ─── Filtros ──────────────────────────────────────────────────────────────────

describe('Localidades — filtros', () => {
  it('mostra filtro por cliente em "Mais filtros"', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Filial SP'));
    expect(screen.queryByText('Todos os clientes')).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /^Mais filtros/ }));
    expect(screen.getByText('Todos os clientes')).toBeInTheDocument();
  });

  it('mostra filtro por estado em "Mais filtros"', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Filial SP'));
    fireEvent.click(screen.getByRole('button', { name: /^Mais filtros/ }));
    expect(screen.getByText('Todos os estados')).toBeInTheDocument();
  });

  it('padrão de filtros: o Estado escolhido conta no botão "Mais filtros" e "Limpar todos os filtros" volta tudo ao padrão', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Filial SP'));
    const mais = screen.getByRole('button', { name: /^Mais filtros/ });
    fireEvent.click(mais);
    fireEvent.click(within(screen.getByRole('group', { name: 'Mais filtros' })).getByRole('button', { name: /^Estado \(UF\)/ }));
    fireEvent.click(await screen.findByRole('option', { name: /SP/ }));
    await waitFor(() => expect(vi.mocked(api.get)).toHaveBeenCalledWith('/v1/localidades', expect.objectContaining({
      params: expect.objectContaining({ estado: 'SP' }),
    })));
    expect(mais).toHaveAccessibleName('Mais filtros, 1 filtro aplicado');
    fireEvent.click(screen.getByRole('button', { name: 'Limpar todos os filtros' }));
    expect(mais).toHaveAccessibleName('Mais filtros');
    await waitFor(() => expect(vi.mocked(api.get)).toHaveBeenLastCalledWith('/v1/localidades', expect.objectContaining({
      params: expect.objectContaining({ estado: undefined }),
    })));
  });

  it('filtro chama API com parâmetro correto', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Filial SP'));
    expect(vi.mocked(api.get)).toHaveBeenCalledWith('/v1/localidades', expect.objectContaining({ params: expect.any(Object) }));
  });

  it('filtro de status envia o código e exibe o rótulo', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Filial SP'));
    const status = screen.getByLabelText('Status');
    expect(within(status).getByRole('option', { name: 'Inativo' })).toBeInTheDocument();
    fireEvent.change(status, { target: { value: 'INATIVO' } });
    await waitFor(() => {
      expect(vi.mocked(api.get)).toHaveBeenCalledWith('/v1/localidades', expect.objectContaining({
        params: expect.objectContaining({ status: 'INATIVO' }),
      }));
    });
  });

  it('busca é aplicada sem botão, após parar de digitar', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Filial SP'));
    fireEvent.change(screen.getByRole('searchbox', { name: 'Buscar localidades' }), { target: { value: 'Campinas' } });
    await waitFor(() => {
      expect(vi.mocked(api.get)).toHaveBeenCalledWith('/v1/localidades', expect.objectContaining({
        params: expect.objectContaining({ search: 'Campinas' }),
      }));
    });
  });

  it('vazio com filtro oferece "Limpar filtros"', async () => {
    vi.mocked(api.get).mockImplementation(async (url: string, cfg?: any) => {
      if (url.includes('/v1/localidades')) {
        return cfg?.params?.status ? { data: { data: { data: [], total: 0 } } } : MOCK_LOCALIDADES;
      }
      if (url.includes('/v1/clientes')) return MOCK_CLIENTES;
      return { data: { data: { data: [] } } };
    });
    renderPage();
    await waitFor(() => screen.getByText('Filial SP'));
    fireEvent.change(screen.getByLabelText('Status'), { target: { value: 'INATIVO' } });
    fireEvent.click(await screen.findByRole('button', { name: 'Limpar filtros' }));
    expect(await screen.findByText('Filial SP')).toBeInTheDocument();
    expect((screen.getByLabelText('Status') as HTMLSelectElement).value).toBe('');
  });
});

// ─── Formulário ───────────────────────────────────────────────────────────────

describe('Localidades — formulário', () => {
  it('abre drawer ao clicar em Nova localidade', async () => {
    const dialog = await openNovaLocalidade();
    expect(within(dialog).getByRole('heading', { name: 'Nova localidade' })).toBeInTheDocument();
  });

  it('campo de nome é exibido no formulário com rótulo ligado', async () => {
    const dialog = await openNovaLocalidade();
    expect(within(dialog).getByLabelText('Nome')).toHaveAttribute('aria-required', 'true');
  });

  it('valida todos os obrigatórios de uma vez, junto aos campos, sem chamar a API', async () => {
    const dialog = await openNovaLocalidade();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar' }));
    expect(await within(dialog).findByText('2 campos precisam de atenção')).toBeInTheDocument();
    expect(within(dialog).getAllByText('Cliente é obrigatório.').length).toBeGreaterThan(0);
    expect(within(dialog).getAllByText('Nome é obrigatório.').length).toBeGreaterThan(0);
    await waitFor(() => expect(within(dialog).getByLabelText('Nome')).toHaveAttribute('aria-invalid', 'true'));
    expect(within(dialog).getByRole('button', { name: /^Cliente Selecione/ })).toHaveAttribute('aria-invalid', 'true');
    expect(api.post).not.toHaveBeenCalled();
  });

  it('cria localidade com o payload esperado e avisa o sucesso', async () => {
    const dialog = await openNovaLocalidade();
    fireEvent.click(within(dialog).getByRole('button', { name: /^Cliente Selecione/ }));
    fireEvent.click(await screen.findByRole('option', { name: 'Empresa ABC' }));
    fireEvent.change(within(dialog).getByLabelText('Nome'), { target: { value: 'Loja Centro' } });
    fireEvent.change(within(dialog).getByLabelText('Tipo'), { target: { value: 'LOJA' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar' }));
    await waitFor(() => {
      expect(api.post).toHaveBeenCalledWith('/v1/localidades', expect.objectContaining({
        cliente_id: 10, nome: 'Loja Centro', tipo_localidade: 'LOJA', status: 'ATIVO', cnpj_unidade: null,
      }));
    });
    expect(await screen.findByText('Localidade criada com sucesso.')).toBeInTheDocument();
  });

  it('cancelar com alteração pede confirmação antes de descartar', async () => {
    const dialog = await openNovaLocalidade();
    fireEvent.change(within(dialog).getByLabelText('Nome'), { target: { value: 'Rascunho' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancelar' }));
    const confirm = await screen.findByRole('alertdialog');
    expect(within(confirm).getByText('Descartar alterações?')).toBeInTheDocument();
    fireEvent.click(within(confirm).getByRole('button', { name: 'Continuar editando' }));
    await waitFor(() => expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument());
    expect(within(screen.getByRole('dialog')).getByLabelText('Nome')).toHaveValue('Rascunho');
  });

  it('opções de tipo exibem rótulo e enviam o código', async () => {
    const dialog = await openNovaLocalidade();
    const tipo = within(dialog).getByLabelText('Tipo') as HTMLSelectElement;
    expect(within(tipo).getByRole('option', { name: 'Escritório' })).toHaveValue('ESCRITORIO');
  });
});

// ─── Exclusão ─────────────────────────────────────────────────────────────────

describe('Localidades — exclusão', () => {
  it('confirma com título e botão específicos, saída "Voltar" e aviso com o mesmo verbo', async () => {
    renderPage();
    await waitFor(() => screen.getByText('Filial SP'));
    fireEvent.click(screen.getByRole('button', { name: 'Excluir localidade Filial SP' }));
    const dialog = await screen.findByRole('alertdialog');
    expect(within(dialog).getByRole('heading', { name: 'Excluir localidade' })).toBeInTheDocument();
    expect(within(dialog).getByText(/só o suporte conseguirá recuperá-lo/i)).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Voltar' })).toBeInTheDocument();
    expect(within(dialog).queryByRole('button', { name: 'Cancelar' })).not.toBeInTheDocument();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Excluir localidade' }));
    await waitFor(() => expect(api.delete).toHaveBeenCalledWith('/v1/localidades/1'));
    expect(await screen.findByText('Localidade excluída.')).toBeInTheDocument();
  });
});

// ─── Máscaras ─────────────────────────────────────────────────────────────────

describe('Localidades — máscaras de formulário', () => {
  it('aplica máscara de CNPJ ao digitar', async () => {
    const dialog = await openNovaLocalidade();
    const cnpjInput = within(dialog).getByLabelText('CNPJ da unidade');
    fireEvent.change(cnpjInput, { target: { value: '12345678000195' } });
    expect((cnpjInput as HTMLInputElement).value).toBe('12.345.678/0001-95');
  });

  it('aplica máscara de CEP ao digitar', async () => {
    const dialog = await openNovaLocalidade();
    const cepInput = within(dialog).getByPlaceholderText('00000-000');
    fireEvent.change(cepInput, { target: { value: '01310100' } });
    expect((cepInput as HTMLInputElement).value).toBe('01310-100');
  });

  it('aplica máscara de telefone ao digitar', async () => {
    const dialog = await openNovaLocalidade();
    const telInput = within(dialog).getByPlaceholderText('(11) 99999-9999');
    fireEvent.change(telInput, { target: { value: '11987654321' } });
    expect((telInput as HTMLInputElement).value).toBe('(11) 98765-4321');
  });
});
