import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within, act } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { Clientes } from '../pages/Clientes';
import { AppToaster, notify } from '../components/ui/Toast';
import { clientesService } from '../services/clientesService';

// Clientes (bloco B06 — CLI-01, CLI-02, CLI-03, CLI-08): lista com busca, rede, UF, situação, Projeto e Contrato; detalhe com origem, vínculos,
// ciclos e histórico; formulário sem Empresa, Projetos, Contratos, Situação e Origem, com o endereço em campos e a trava do Código de Terceiros.
// Bloco B07: os Vínculos de Cliente no detalhe (com a permissão vinculos_clientes) e o atalho "Ver em Vínculos de Clientes" (CLI-03/CLI-04);
// "Inativar" e "Reativar" com justificativa no lugar da exclusão (CLI-06).

// ─── mocks ────────────────────────────────────────────────────────────────────

const ACTIVE_BU = {
  business_unit_id: 1,
  business_unit_name: 'Empresa Teste',
  business_unit_code: 'TST',
  role_id: 1,
  role_name: 'Administrador',
};

const ADMIN_PERMISSIONS = [
  { module_name: 'clientes', can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'vinculos_clientes', can_read: true, can_create: true, can_update: true, can_delete: false },
  { module_name: 'projetos', can_read: true, can_create: false, can_update: false, can_delete: false },
  { module_name: 'contratos', can_read: true, can_create: false, can_update: false, can_delete: false },
  { module_name: 'base_instalada', can_read: true, can_create: false, can_update: false, can_delete: false },
];

const auth = vi.hoisted(() => ({ value: {} as { activeBU: unknown; permissions: unknown[]; activeProject?: unknown } }));
const navigate = vi.hoisted(() => vi.fn());

vi.mock('../context/AuthContext', () => ({
  useAuth: () => auth.value,
}));

vi.mock('react-router-dom', async importOriginal => ({
  ...(await importOriginal<typeof import('react-router-dom')>()),
  useNavigate: () => navigate,
}));

vi.mock('../services/historyService', () => ({ historyService: { get: vi.fn().mockResolvedValue({ data: { data: [] } }) } }));

vi.mock('../services/clientesService', () => ({
  clientesService: {
    list: vi.fn(),
    getById: vi.fn(),
    create: vi.fn(),
    update: vi.fn(),
    inativar: vi.fn(),
    reativar: vi.fn(),
  },
}));

vi.mock('../services/projetosService', () => ({
  projetosService: {
    list: vi.fn().mockResolvedValue({
      data: { success: true, data: { data: [{ id: 10, codigo_projeto: 'PROJ-001', nome_projeto: 'Implantação de Rede 5G', status: 'ATIVO' }], total: 1 } },
    }),
    getById: vi.fn(),
  },
}));

vi.mock('../services/contratosService', () => ({
  contratosService: {
    list: vi.fn().mockResolvedValue({
      data: { success: true, data: { data: [{ id: 5, projeto_id: 10, numero_contrato: 'CTR-2026-001', tipo: 'CONTRATO', status: 'ATIVO' }], total: 1 } },
    }),
  },
}));

const ALPHA = {
  id: 1,
  business_unit_id: 1,
  razao_social: 'Empresa Alpha SA',
  nome_fantasia: 'Filial Centro',
  cnpj: '12345678000195',
  endereco: 'Rua das Flores',
  numero: '100',
  complemento: null,
  bairro: 'Centro',
  cidade: 'Campinas',
  uf: 'SP',
  cep: '13010-000',
  codigo_terceiros: '000244/04',
  status: 'ATIVO',
  origem: 'INTERNO',
  created_at: '2026-01-01T00:00:00Z',
  updated_at: '2026-01-01T00:00:00Z',
};

const DETALHE = {
  ...ALPHA,
  tipo: 'LOJA',
  responsavel_nome: 'João',
  responsavel_email: 'joao@techub.com.br',
  responsavel_telefone: null,
  codigo_terceiros_bloqueado: false,
  motivo_codigo_terceiros_bloqueado: null,
  vinculos_visiveis: true,
  vinculos: [] as unknown[],
  ciclos: [] as unknown[],
  ciclos_total: 0,
  version: 0,
};

function listResponse(items: unknown[]) {
  return { data: { success: true, data: { data: items, total: items.length, page: 1, pageSize: 10 } } };
}

function detalhe(extra: Record<string, unknown> = {}) {
  return { data: { success: true, data: { ...DETALHE, ...extra } } } as never;
}

// ─── helpers ──────────────────────────────────────────────────────────────────

function renderPage(rota = '/clientes') {
  return render(
    <MemoryRouter initialEntries={[rota]}>
      <AppToaster />
      <Clientes />
    </MemoryRouter>,
  );
}

async function openCreateDrawer() {
  renderPage();
  fireEvent.click(await screen.findByRole('button', { name: 'Novo cliente' }));
  return screen.findByRole('dialog', { name: 'Novo cliente' });
}

async function openEditDrawer() {
  renderPage();
  fireEvent.click(await screen.findByRole('button', { name: 'Editar cliente Empresa Alpha SA' }));
  const dialog = await screen.findByRole('dialog', { name: 'Editar cliente' });
  await waitFor(() => expect(within(dialog).getByLabelText('Razão Social')).toHaveValue('Empresa Alpha SA'));
  return dialog;
}

async function escolherUf(dialog: HTMLElement, uf: string) {
  fireEvent.click(within(dialog).getByRole('button', { name: /^UF/ }));
  fireEvent.click(await screen.findByRole('option', { name: uf }));
}

function preencher(dialog: HTMLElement, campos: Record<string, string>) {
  for (const [label, value] of Object.entries(campos)) fireEvent.change(within(dialog).getByLabelText(label), { target: { value } });
}

beforeEach(() => {
  vi.clearAllMocks();
  auth.value = { activeBU: ACTIVE_BU, permissions: ADMIN_PERMISSIONS };
  vi.mocked(clientesService.list).mockResolvedValue(listResponse([ALPHA]) as never);
  vi.mocked(clientesService.getById).mockResolvedValue(detalhe());
  vi.mocked(clientesService.create).mockResolvedValue({ data: { success: true, data: { id: 2 } } } as never);
  vi.mocked(clientesService.update).mockResolvedValue({ data: { success: true } } as never);
  vi.mocked(clientesService.inativar).mockResolvedValue({ data: { success: true } } as never);
  vi.mocked(clientesService.reativar).mockResolvedValue({ data: { success: true } } as never);
});

afterEach(() => {
  act(() => { notify.dismiss(); });
});

// ─── tests ────────────────────────────────────────────────────────────────────

/** Os filtros além da busca e do Status ficam em "Mais filtros" (padrão global de filtros). */
const abrirMaisFiltros = () => fireEvent.click(screen.getByRole('button', { name: /^Mais filtros/ }));

describe('Clientes - Lista (CLI-03)', () => {
  it('renderiza o título Clientes como único h1', () => {
    renderPage();
    expect(screen.getByRole('heading', { level: 1, name: 'Clientes' })).toBeInTheDocument();
  });

  it('carrega a lista com Razão Social, Nome Fantasia, CNPJ, Código de Terceiros, Cidade, UF e Status', async () => {
    renderPage();
    const table = await screen.findByRole('table', { name: 'Lista de clientes' });
    await within(table).findByText('Empresa Alpha SA');
    expect(within(table).getAllByRole('columnheader').map(h => h.textContent?.trim())).toEqual(
      expect.arrayContaining(['Razão Social', 'Nome Fantasia', 'CNPJ', 'Código de Terceiros', 'Cidade', 'UF', 'Status']),
    );
    expect(within(table).getByText('Filial Centro')).toBeInTheDocument();
    expect(within(table).getByText('000244/04')).toBeInTheDocument();
    expect(within(table).getByText('Campinas')).toBeInTheDocument();
    expect(within(table).getByText('SP')).toBeInTheDocument();
    expect(clientesService.list).toHaveBeenCalledWith(expect.objectContaining({ sort: 'razao_social', order: 'asc', page: 1 }));
  });

  it('exibe CNPJ com máscara na listagem', async () => {
    renderPage();
    expect(await screen.findByText('12.345.678/0001-95')).toBeInTheDocument();
    expect(screen.queryByText('12345678000195')).not.toBeInTheDocument();
  });

  it('formata o CNPJ 99888777000166 como 99.888.777/0001-66 (UX-036)', async () => {
    vi.mocked(clientesService.list).mockResolvedValue(listResponse([{ ...ALPHA, id: 7, razao_social: 'Beta Ltda', cnpj: '99888777000166' }]) as never);
    renderPage();
    expect(await screen.findByText('99.888.777/0001-66')).toBeInTheDocument();
  });

  it('exibe status com rótulo em pt-BR no badge e o Inativo aparece na lista', async () => {
    vi.mocked(clientesService.list).mockResolvedValue(listResponse([ALPHA, { ...ALPHA, id: 2, razao_social: 'Gama Inativa', status: 'INATIVO' }]) as never);
    renderPage();
    const table = await screen.findByRole('table', { name: 'Lista de clientes' });
    await within(table).findByText('Empresa Alpha SA');
    expect(within(table).getByText('Ativo')).toBeInTheDocument();
    expect(within(table).getByText('Inativo')).toBeInTheDocument();
    expect(within(table).queryByText('ATIVO')).not.toBeInTheDocument();
  });

  it('filtro de status mostra rótulos e envia o código à API', async () => {
    renderPage();
    await screen.findByText('Empresa Alpha SA');
    const status = screen.getByLabelText('Status');
    expect(within(status).getByRole('option', { name: 'Inativo' })).toBeInTheDocument();
    fireEvent.change(status, { target: { value: 'INATIVO' } });
    await waitFor(() => {
      expect(clientesService.list).toHaveBeenLastCalledWith(expect.objectContaining({ status: 'INATIVO', page: 1 }));
    });
  });

  it('busca única com debounce envia o termo digitado à API', async () => {
    renderPage();
    await screen.findByText('Empresa Alpha SA');
    const busca = screen.getByRole('searchbox', { name: 'Buscar clientes' });
    expect(busca).toHaveAttribute('placeholder', 'Razão social, nome fantasia, CNPJ, Código de Terceiros ou cidade...');
    fireEvent.change(busca, { target: { value: 'centro campinas' } });
    expect(clientesService.list).not.toHaveBeenCalledWith(expect.objectContaining({ search: 'centro campinas' }));
    await waitFor(() => {
      expect(clientesService.list).toHaveBeenCalledWith(expect.objectContaining({ search: 'centro campinas' }));
    });
  });

  it('padrão de filtros: busca e Status à vista; Rede, UF, Projeto, Contrato e Código de Terceiros em "Mais filtros", com contador e "Limpar todos os filtros"', async () => {
    renderPage();
    await screen.findByText('Empresa Alpha SA');
    expect(screen.queryByLabelText('Rede')).not.toBeInTheDocument();
    const mais = screen.getByRole('button', { name: /^Mais filtros/ });
    fireEvent.click(mais);
    const painel = screen.getByRole('group', { name: 'Mais filtros' });
    expect(within(painel).getByLabelText('Rede')).toBeInTheDocument();
    expect(within(painel).getByRole('button', { name: /^UF/ })).toBeInTheDocument();
    expect(within(painel).getByRole('button', { name: /^Projeto/ })).toBeInTheDocument();
    expect(within(painel).getByRole('button', { name: /^Contrato/ })).toBeInTheDocument();
    expect(within(painel).getByLabelText('Código de Terceiros')).toBeInTheDocument();

    fireEvent.change(within(painel).getByLabelText('Código de Terceiros'), { target: { value: 'SEM' } });
    fireEvent.change(screen.getByLabelText('Status'), { target: { value: 'INATIVO' } });
    await waitFor(() => expect(clientesService.list).toHaveBeenLastCalledWith(expect.objectContaining({ sem_codigo_terceiros: true, status: 'INATIVO' })));
    expect(mais).toHaveAccessibleName('Mais filtros, 1 filtro aplicado');

    fireEvent.click(screen.getByRole('button', { name: 'Limpar todos os filtros' }));
    await waitFor(() => expect(clientesService.list).toHaveBeenLastCalledWith(expect.objectContaining({ sem_codigo_terceiros: undefined, status: undefined })));
    expect(mais).toHaveAccessibleName('Mais filtros');
  });

  it('filtro de rede envia o código do cliente ou a raiz do CNPJ à API', async () => {
    renderPage();
    await screen.findByText('Empresa Alpha SA');
    abrirMaisFiltros();
    fireEvent.change(screen.getByLabelText('Rede'), { target: { value: '244' } });
    await waitFor(() => expect(clientesService.list).toHaveBeenLastCalledWith(expect.objectContaining({ rede: '244', page: 1 })));
  });

  it('filtros de UF, Projeto e Contrato enviam os códigos à API', async () => {
    renderPage();
    await screen.findByText('Empresa Alpha SA');
    abrirMaisFiltros();
    fireEvent.click(screen.getByRole('button', { name: /todas as ufs/i }));
    fireEvent.click(await screen.findByRole('option', { name: 'RJ' }));
    await waitFor(() => expect(clientesService.list).toHaveBeenLastCalledWith(expect.objectContaining({ uf: 'RJ' })));

    fireEvent.click(screen.getByRole('button', { name: /todos os projetos/i }));
    fireEvent.click(await screen.findByRole('option', { name: /PROJ-001/i }));
    await waitFor(() => expect(clientesService.list).toHaveBeenLastCalledWith(expect.objectContaining({ projeto_id: 10 })));

    fireEvent.click(screen.getByRole('button', { name: /todos os contratos/i }));
    fireEvent.click(await screen.findByRole('option', { name: 'CTR-2026-001' }));
    await waitFor(() => expect(clientesService.list).toHaveBeenLastCalledWith(expect.objectContaining({ projeto_id: 10, contrato_id: 5 })));
  });

  // CLI-07 (bloco B08): as lojas convertidas sem Código de Terceiros ou com o endereço incompleto aparecem com os avisos e o filtro próprio.
  it('mostra os avisos do cadastro na lista e filtra "Sem Código de Terceiros"', async () => {
    vi.mocked(clientesService.list).mockResolvedValue(listResponse([
      ALPHA,
      { ...ALPHA, id: 2, razao_social: 'Rede Norte', codigo_terceiros: null, numero: null, avisos: ['Endereço a completar', 'Código de Terceiros obrigatório'] },
    ]) as never);
    renderPage();
    await screen.findByText('Rede Norte');
    const linha = screen.getByRole('row', { name: 'Abrir cliente Rede Norte' });
    expect(within(linha).getByText('Endereço a completar')).toBeInTheDocument();
    expect(within(linha).getByText('Código de Terceiros obrigatório')).toBeInTheDocument();
    expect(within(screen.getByRole('row', { name: 'Abrir cliente Empresa Alpha SA' })).queryByText(/obrigatório/)).not.toBeInTheDocument();

    abrirMaisFiltros();
    fireEvent.change(screen.getByLabelText('Código de Terceiros'), { target: { value: 'SEM' } });
    await waitFor(() => expect(clientesService.list).toHaveBeenLastCalledWith(expect.objectContaining({ sem_codigo_terceiros: true, page: 1 })));
  });
});

describe('Clientes - Permissões', () => {
  it('botão Novo cliente aparece quando can_create é true', async () => {
    renderPage();
    expect(await screen.findByRole('button', { name: 'Novo cliente' })).toBeInTheDocument();
  });

  it('botão Editar aparece com nome do registro quando can_update é true', async () => {
    renderPage();
    expect(await screen.findByRole('button', { name: 'Editar cliente Empresa Alpha SA' })).toBeInTheDocument();
  });

  it('CLI-06: "Inativar" aparece para o Ativo e "Reativar" para o Inativo, com o nome do registro, e não há mais "Excluir"', async () => {
    vi.mocked(clientesService.list).mockResolvedValue(listResponse([ALPHA, { ...ALPHA, id: 2, razao_social: 'Loja Fechada', status: 'INATIVO' }]) as never);
    renderPage();
    expect(await screen.findByRole('button', { name: 'Inativar cliente Empresa Alpha SA' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Reativar cliente Empresa Alpha SA' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Reativar cliente Loja Fechada' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Inativar cliente Loja Fechada' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /excluir/i })).not.toBeInTheDocument();
  });

  it('perfil somente leitura: sem ações, sem Editar no detalhe e colunas alinhadas (UX-034)', async () => {
    auth.value = {
      activeBU: ACTIVE_BU,
      permissions: [{ module_name: 'clientes', can_read: true, can_create: false, can_update: false, can_delete: false }],
    };
    renderPage();
    const table = await screen.findByRole('table', { name: 'Lista de clientes' });
    await within(table).findByText('Empresa Alpha SA');
    expect(screen.queryByRole('button', { name: 'Novo cliente' })).not.toBeInTheDocument();
    expect(within(table).queryByRole('columnheader', { name: 'Ações' })).not.toBeInTheDocument();
    const headers = within(table).getAllByRole('columnheader');
    const firstRow = within(table).getAllByRole('row')[1];
    expect(within(firstRow).getAllByRole('cell')).toHaveLength(headers.length);

    fireEvent.click(within(table).getByText('Empresa Alpha SA'));
    const drawer = await screen.findByRole('dialog', { name: 'Empresa Alpha SA' });
    await within(drawer).findByText('Rua das Flores, 100 — Centro — Campinas/SP — 13010-000');
    expect(within(drawer).queryByRole('button', { name: 'Editar' })).not.toBeInTheDocument();
  });

  it('com edição: cabeçalho e linhas têm o mesmo número de colunas', async () => {
    renderPage();
    const table = await screen.findByRole('table', { name: 'Lista de clientes' });
    await within(table).findByText('Empresa Alpha SA');
    expect(within(table).getByRole('columnheader', { name: 'Ações' })).toBeInTheDocument();
    const headers = within(table).getAllByRole('columnheader');
    const firstRow = within(table).getAllByRole('row')[1];
    expect(within(firstRow).getAllByRole('cell')).toHaveLength(headers.length);
  });
});

describe('Clientes - Detalhe (CLI-03, CLI-08)', () => {
  it('a linha abre o detalhe com os dados cadastrais, a origem, os vínculos em ordem, os ciclos e o histórico', async () => {
    vi.mocked(clientesService.getById).mockResolvedValue(detalhe({
      vinculos: [
        { id: 3, projeto_id: 11, codigo_projeto: 'PRJ-2026', nome_projeto: 'Projeto 2026', contrato_id: null, numero_contrato: null,
          vigencia_inicial: '2026-01-01', vigencia_final: '2026-01-01', status: 'ENCERRADO', encerrado_antes_do_inicio: true },
        { id: 4, projeto_id: 10, codigo_projeto: 'PROJ-001', nome_projeto: 'Rede 5G', contrato_id: 5, numero_contrato: 'CTR-2026-001',
          vigencia_inicial: '2027-01-01', vigencia_final: null, status: 'ATIVO', encerrado_antes_do_inicio: false },
      ],
      ciclos: [{ id: 9, ciclo_codigo: 'BI-2026-000009', ativo_id: 77, numero_serie: 'SN-77', ativo_descricao: 'Impressora', status: 'ATIVO',
        projeto_id: 10, codigo_projeto: 'PROJ-001' }],
      ciclos_total: 1,
    }));
    renderPage();
    fireEvent.click(await screen.findByRole('row', { name: 'Abrir cliente Empresa Alpha SA' }));
    const drawer = await screen.findByRole('dialog', { name: 'Empresa Alpha SA' });

    expect(await within(drawer).findByText('Interno')).toBeInTheDocument();
    expect(within(drawer).getByText('Loja')).toBeInTheDocument();
    expect(within(drawer).getByText('João · joao@techub.com.br')).toBeInTheDocument();
    const vinculos = within(drawer).getByRole('table', { name: 'Vínculos do cliente' });
    const linhas = within(vinculos).getAllByRole('row').slice(1);
    expect(linhas.map(l => within(l).getAllByRole('cell')[0].textContent)).toEqual(['PRJ-2026 Projeto 2026', 'PROJ-001 Rede 5G']);
    expect(within(linhas[0]).getAllByText('01/01/2026')).toHaveLength(2); // Vigência Inicial e Final
    expect(within(linhas[0]).getByText('Encerrado')).toBeInTheDocument();
    expect(within(linhas[0]).getByText('Encerrado antes do início')).toBeInTheDocument();
    expect(within(linhas[1]).getByText('CTR-2026-001')).toBeInTheDocument();
    expect(within(linhas[1]).getByText('01/01/2027')).toBeInTheDocument();
    expect(within(linhas[1]).getByText('Indeterminada')).toBeInTheDocument();
    fireEvent.click(within(drawer).getByRole('button', { name: 'Ver em Vínculos de Clientes' }));
    expect(navigate).toHaveBeenCalledWith('/vinculos-clientes?cliente_id=1');
    fireEvent.click(within(drawer).getByRole('button', { name: 'Novo vínculo' }));
    expect(navigate).toHaveBeenCalledWith('/vinculos-clientes?cliente_id=1&action=new');

    const ciclos = within(drawer).getByRole('list', { name: 'Ciclos da loja' });
    expect(within(ciclos).getByText('BI-2026-000009')).toBeInTheDocument();
    fireEvent.click(within(ciclos).getByRole('button', { name: 'Abrir ciclo BI-2026-000009' }));
    expect(navigate).toHaveBeenCalledWith('/base-instalada?busca=BI-2026-000009&ativo=77');
    expect(within(drawer).getByText(/Histórico de alterações/i)).toBeInTheDocument();
  });

  it('sem consultar Vínculos de Clientes, o detalhe não mostra os vínculos nem o atalho (CLI-03/CLI-04)', async () => {
    auth.value = { activeBU: ACTIVE_BU, permissions: ADMIN_PERMISSIONS.filter(p => p.module_name !== 'vinculos_clientes') };
    vi.mocked(clientesService.getById).mockResolvedValue(detalhe({ vinculos_visiveis: false }));
    renderPage();
    fireEvent.click(await screen.findByRole('row', { name: 'Abrir cliente Empresa Alpha SA' }));
    const drawer = await screen.findByRole('dialog', { name: 'Empresa Alpha SA' });
    await within(drawer).findByText('Interno');
    expect(within(drawer).queryByRole('heading', { name: /Vínculos/ })).not.toBeInTheDocument();
    expect(within(drawer).queryByRole('button', { name: 'Ver em Vínculos de Clientes' })).not.toBeInTheDocument();
  });

  // CLI-07 (bloco B08): a loja convertida sem código mostra os avisos, o "Código da loja na planilha" e a Localidade de origem; o cliente pai, a
  // observação "Convertido em lojas".
  it('mostra os avisos, o Código da loja na planilha, a Localidade de origem e a observação da conversão', async () => {
    vi.mocked(clientesService.getById).mockResolvedValue(detalhe({
      codigo_terceiros: null, avisos: ['Código de Terceiros obrigatório'], codigo_loja_planilha: '0012', localidade_origem_id: 40,
      observacao: 'Convertido em lojas',
    }));
    renderPage();
    fireEvent.click(await screen.findByRole('row', { name: 'Abrir cliente Empresa Alpha SA' }));
    const drawer = await screen.findByRole('dialog', { name: 'Empresa Alpha SA' });
    expect(await within(drawer).findByText('Código de Terceiros obrigatório. Código da loja na planilha: 0012.')).toBeInTheDocument();
    expect(within(drawer).getByText('Código da loja na planilha')).toBeInTheDocument();
    expect(within(drawer).getByText('0012')).toBeInTheDocument();
    expect(within(drawer).getByText('Convertido da Localidade #40')).toBeInTheDocument();
    expect(within(drawer).getByText('Convertido em lojas')).toBeInTheDocument();
  });

  it('o cliente completo não mostra avisos nem os campos da conversão', async () => {
    renderPage();
    fireEvent.click(await screen.findByRole('row', { name: 'Abrir cliente Empresa Alpha SA' }));
    const drawer = await screen.findByRole('dialog', { name: 'Empresa Alpha SA' });
    await within(drawer).findByText('Interno');
    expect(within(drawer).queryByText('Código da loja na planilha')).not.toBeInTheDocument();
    expect(within(drawer).queryByText('Localidade de origem')).not.toBeInTheDocument();
    expect(within(drawer).queryByText('Observação')).not.toBeInTheDocument();
  });

  it('mostra a origem Integração, somente leitura', async () => {
    vi.mocked(clientesService.getById).mockResolvedValue(detalhe({ origem: 'INTEGRACAO' }));
    renderPage();
    fireEvent.click(await screen.findByRole('row', { name: 'Abrir cliente Empresa Alpha SA' }));
    const drawer = await screen.findByRole('dialog', { name: 'Empresa Alpha SA' });
    expect(await within(drawer).findByText('Integração')).toBeInTheDocument();
    expect(within(drawer).queryByRole('textbox')).not.toBeInTheDocument();
  });
});

describe('Clientes - Formulário de criação (CLI-01)', () => {
  it('abre o formulário sem os campos Empresa, Projetos, Contratos, Situação e Origem', async () => {
    const dialog = await openCreateDrawer();
    for (const campo of ['Razão Social', 'Nome Fantasia', 'CNPJ', 'Código de Terceiros', 'Endereço', 'Número', 'Complemento', 'Bairro', 'Cidade', 'CEP',
      'Responsável – Nome', 'Responsável – E-mail', 'Responsável – Telefone']) {
      expect(within(dialog).getByLabelText(campo)).toBeInTheDocument();
    }
    expect(within(dialog).getByLabelText('Tipo')).toBeInTheDocument();
    for (const ausente of [/^Empresa/, /Projetos?/, /Contratos?/, /^Status/, /Situação/, /^Origem/]) {
      expect(within(dialog).queryByLabelText(ausente)).not.toBeInTheDocument();
    }
    expect(within(dialog).queryByText(/Unidade de negócio/i)).not.toBeInTheDocument();
    expect(within(dialog).queryAllByRole('checkbox')).toHaveLength(0);
  });

  it('B14 (ABI-03): o link da prévia da Solicitação do OE abre o cadastro preenchido com os dados recebidos', async () => {
    renderPage('/clientes?action=new&razao_social=Loja%20Nova%20Ltda&cnpj=11222333000181&codigo_terceiros=000200%2F01&cidade=Campinas&uf=SP');
    const dialog = await screen.findByRole('dialog', { name: 'Novo cliente' });
    expect(within(dialog).getByLabelText('Razão Social')).toHaveValue('Loja Nova Ltda');
    expect(within(dialog).getByLabelText('Código de Terceiros')).toHaveValue('000200/01');
    expect(within(dialog).getByLabelText('Cidade')).toHaveValue('Campinas');
    expect(within(dialog).getByLabelText('CNPJ')).toHaveValue('11.222.333/0001-81');
  });

  it('projetos aparecem no filtro da listagem', async () => {
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: /^Mais filtros/ }));
    fireEvent.click(await screen.findByRole('button', { name: /todos os projetos/i }));
    expect(await screen.findByRole('option', { name: /PROJ-001/i })).toBeInTheDocument();
  });

  it('mostra todos os erros de uma vez, marca os campos e foca o primeiro inválido (UX-015)', async () => {
    const dialog = await openCreateDrawer();
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));

    const summary = await within(dialog).findByRole('alert');
    expect(summary).toHaveTextContent('9 campos precisam de atenção');

    const razao = within(dialog).getByLabelText('Razão Social');
    for (const campo of ['Razão Social', 'CNPJ', 'Endereço', 'Número', 'Bairro', 'Cidade', 'CEP', 'Código de Terceiros']) {
      expect(within(dialog).getByLabelText(campo)).toHaveAttribute('aria-invalid', 'true');
    }
    expect(within(dialog).getAllByText('O campo Razão Social é obrigatório.').length).toBeGreaterThan(0);
    expect(within(dialog).getAllByText('O campo Código de Terceiros é obrigatório.').length).toBeGreaterThan(0);
    expect(within(dialog).getAllByText('O campo UF é obrigatório.').length).toBeGreaterThan(0);

    const erroRazao = document.getElementById(razao.getAttribute('aria-describedby')!.split(' ').pop()!);
    expect(erroRazao).toHaveTextContent('O campo Razão Social é obrigatório.');

    await waitFor(() => expect(razao).toHaveFocus());
    expect(clientesService.create).not.toHaveBeenCalled();
  });

  it('valida o CNPJ, o Código de Terceiros, o CEP e o e-mail com as mensagens do servidor', async () => {
    const dialog = await openCreateDrawer();
    preencher(dialog, { CNPJ: '1234', 'Código de Terceiros': '000244-04', CEP: '1301', 'Responsável – E-mail': 'joao@' });
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));
    expect((await within(dialog).findAllByText('O CNPJ informado é inválido.')).length).toBeGreaterThan(0);
    expect(within(dialog).getAllByText('Informe o Código de Terceiros no formato 000000/00 (cliente/loja).').length).toBeGreaterThan(0);
    expect(within(dialog).getAllByText('Informe o CEP no formato 00000-000.').length).toBeGreaterThan(0);
    expect(within(dialog).getAllByText('Informe um e-mail válido no campo Responsável – E-mail.').length).toBeGreaterThan(0);
  });

  it('aceita CNPJ alfanumérico (Receita, 2026): letras nas 12 primeiras posições, só números no DV', async () => {
    const dialog = await openCreateDrawer();
    const cnpj = within(dialog).getByLabelText('CNPJ');
    fireEvent.change(cnpj, { target: { value: '12abc34501deXY35' } });
    expect(cnpj).toHaveValue('12.ABC.345/01DE-35');
  });

  it('aplica máscara ao digitar o CNPJ e o CEP', async () => {
    const dialog = await openCreateDrawer();
    const cnpj = within(dialog).getByLabelText('CNPJ');
    fireEvent.change(cnpj, { target: { value: '99888777000166' } });
    expect(cnpj).toHaveValue('99.888.777/0001-66');
    const cep = within(dialog).getByLabelText('CEP');
    fireEvent.change(cep, { target: { value: '13010000' } });
    expect(cep).toHaveValue('13010-000');
  });

  it('salva o cliente chamando a API de criação com o endereço em campos e avisa o sucesso', async () => {
    const dialog = await openCreateDrawer();
    preencher(dialog, {
      'Razão Social': 'Empresa Nova Ltda', CNPJ: '12345678000195', 'Código de Terceiros': '244/4', Endereço: 'Rua Nova', Número: '50',
      Bairro: 'Centro', Cidade: 'Campinas', CEP: '13010000',
    });
    await escolherUf(dialog, 'SP');
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));
    await waitFor(() => {
      expect(clientesService.create).toHaveBeenCalledWith({
        razao_social: 'Empresa Nova Ltda',
        nome_fantasia: null,
        cnpj: '12345678000195',
        endereco: 'Rua Nova',
        numero: '50',
        complemento: null,
        bairro: 'Centro',
        cidade: 'Campinas',
        uf: 'SP',
        cep: '13010-000',
        codigo_terceiros: '244/4',
        tipo: null,
        responsavel_nome: null,
        responsavel_email: null,
        responsavel_telefone: null,
      });
    });
    expect(await screen.findByText('Cliente criado com sucesso.')).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Novo cliente' })).not.toBeInTheDocument());
    // Depois de criar, abre o detalhe do cliente novo.
    await waitFor(() => expect(clientesService.getById).toHaveBeenCalledWith(2));
  });

  it('erro de campo da API (código repetido) aparece no campo e o erro geral no topo, anunciado', async () => {
    vi.mocked(clientesService.create).mockRejectedValueOnce({
      response: { status: 400, data: { error: 'O Código de Terceiros 000244/04 já pertence ao cliente Empresa Alpha SA – Filial Centro.',
        errorCode: 'VALIDATION_ERROR',
        errorDetails: [{ field: 'codigo_terceiros', message: 'O Código de Terceiros 000244/04 já pertence ao cliente Empresa Alpha SA – Filial Centro.' }] } },
    });
    const dialog = await openCreateDrawer();
    preencher(dialog, {
      'Razão Social': 'Empresa X', CNPJ: '12345678000195', 'Código de Terceiros': '244/4', Endereço: 'Rua X', Número: '1', Bairro: 'Centro',
      Cidade: 'Campinas', CEP: '13010-000',
    });
    await escolherUf(dialog, 'SP');
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));
    expect((await within(dialog).findAllByText('O Código de Terceiros 000244/04 já pertence ao cliente Empresa Alpha SA – Filial Centro.')).length)
      .toBeGreaterThan(0);
    expect(within(dialog).getByLabelText('Código de Terceiros')).toHaveAttribute('aria-invalid', 'true');

    vi.mocked(clientesService.create).mockRejectedValueOnce({ response: { data: { error: 'Falha inesperada.' } } });
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));
    expect(await within(dialog).findByText('Falha inesperada.')).toBeInTheDocument();
  });

  it('pede confirmação antes de descartar alterações (UX-014)', async () => {
    const dialog = await openCreateDrawer();
    fireEvent.change(within(dialog).getByLabelText('Razão Social'), { target: { value: 'Rascunho' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancelar' }));
    expect(await screen.findByText('Descartar alterações?')).toBeInTheDocument();
    // O drawer continua aberto (atrás da confirmação) com o valor digitado.
    expect(dialog).toBeInTheDocument();
    expect(within(dialog).getByDisplayValue('Rascunho')).toBeInTheDocument();
  });
});

describe('Clientes - Edição (CLI-02, CLI-08)', () => {
  it('carrega os dados do cliente com o endereço em campos e o código editável sem vínculo nem ciclo', async () => {
    const dialog = await openEditDrawer();
    expect(clientesService.getById).toHaveBeenCalledWith(1);
    expect(within(dialog).getByLabelText('CNPJ')).toHaveValue('12.345.678/0001-95');
    expect(within(dialog).getByLabelText('Número')).toHaveValue('100');
    expect(within(dialog).getByLabelText('Código de Terceiros')).toHaveValue('000244/04');
    expect(within(dialog).getByLabelText('Código de Terceiros')).not.toBeDisabled();
    expect(within(dialog).queryByLabelText(/^Status/)).not.toBeInTheDocument();
  });

  it('com vínculo ou ciclo, o Código de Terceiros aparece bloqueado com o motivo e é devolvido igual', async () => {
    vi.mocked(clientesService.getById).mockResolvedValue(detalhe({
      codigo_terceiros_bloqueado: true,
      motivo_codigo_terceiros_bloqueado: 'Não pode ser alterado: o cliente tem vínculos ou ciclos, e o OE identifica a loja por este código.',
      version: 4,
    }));
    const dialog = await openEditDrawer();
    const codigo = within(dialog).getByLabelText('Código de Terceiros');
    expect(codigo).toBeDisabled();
    expect(within(dialog).getByText('Não pode ser alterado: o cliente tem vínculos ou ciclos, e o OE identifica a loja por este código.'))
      .toBeInTheDocument();

    fireEvent.change(within(dialog).getByLabelText('Razão Social'), { target: { value: 'Nova Razão' } });
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));
    await waitFor(() => expect(clientesService.update).toHaveBeenCalledWith(1, expect.objectContaining({
      razao_social: 'Nova Razão', codigo_terceiros: '000244/04', version: 4,
    })));
  });

  it('na origem Integração o código aparece bloqueado com o motivo da origem', async () => {
    vi.mocked(clientesService.getById).mockResolvedValue(detalhe({
      origem: 'INTEGRACAO',
      codigo_terceiros_bloqueado: true,
      motivo_codigo_terceiros_bloqueado: 'O Código de Terceiros de Cliente de origem Integração não pode ser alterado.',
    }));
    const dialog = await openEditDrawer();
    expect(within(dialog).getByLabelText('Código de Terceiros')).toBeDisabled();
    expect(within(dialog).getByText('O Código de Terceiros de Cliente de origem Integração não pode ser alterado.')).toBeInTheDocument();
  });

  it('cliente com o endereço numa linha só: avisa e pede os campos do endereço; o código antigo fora do formato é aceito igual', async () => {
    vi.mocked(clientesService.getById).mockResolvedValue(detalhe({
      endereco: 'Rua Velha, 10 - Campinas/SP', numero: null, bairro: null, cidade: null, uf: null, cep: null, codigo_terceiros: 'TCH-ANTIGO',
    }));
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Editar cliente Empresa Alpha SA' }));
    const dialog = await screen.findByRole('dialog', { name: 'Editar cliente' });
    expect(await within(dialog).findByText(/endereço numa linha só/i)).toBeInTheDocument();
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));
    expect((await within(dialog).findAllByText('O campo Número é obrigatório.')).length).toBeGreaterThan(0);
    expect(within(dialog).queryByText('Informe o Código de Terceiros no formato 000000/00 (cliente/loja).')).not.toBeInTheDocument();
    expect(clientesService.update).not.toHaveBeenCalled();
  });

  it('salva mandando a versão que abriu (concorrência otimista)', async () => {
    vi.mocked(clientesService.getById).mockResolvedValue(detalhe({ version: 3 }));
    const dialog = await openEditDrawer();
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));
    await waitFor(() => expect(clientesService.update).toHaveBeenCalledWith(1, expect.objectContaining({ version: 3 })));
    expect(await screen.findByText('Cliente atualizado com sucesso.')).toBeInTheDocument();
  });

  it('conflito de edição: aviso fica até fechar e "Recarregar" traz a versão atual', async () => {
    vi.mocked(clientesService.getById).mockResolvedValue(detalhe({ version: 3 }));
    vi.mocked(clientesService.update).mockRejectedValue({
      response: { status: 409, data: { error: 'Outra pessoa alterou este registro enquanto você editava.', errorCode: 'CONCURRENCY_CONFLICT', errorDetails: [] } },
    } as never);
    const dialog = await openEditDrawer();
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));

    const recarregar = await screen.findByRole('button', { name: 'Recarregar' });
    vi.mocked(clientesService.getById).mockClear();
    fireEvent.click(recarregar);
    await waitFor(() => expect(clientesService.getById).toHaveBeenCalledWith(1));
    act(() => { notify.dismiss(); });
  });
});

describe('Clientes - Inativação e reativação (CLI-06)', () => {
  it('inativar pede a justificativa, confirma chamando a API com ela e avisa; o cliente continua na lista', async () => {
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Inativar cliente Empresa Alpha SA' }));
    const dialog = await screen.findByRole('dialog', { name: 'Inativar cliente' });
    expect(within(dialog).getByText(/continua na lista e no histórico/)).toBeInTheDocument();

    fireEvent.click(within(dialog).getByRole('button', { name: 'Inativar cliente' }));
    expect(await within(dialog).findByText('Informe a justificativa.')).toBeInTheDocument();
    expect(clientesService.inativar).not.toHaveBeenCalled();

    fireEvent.change(within(dialog).getByLabelText('Justificativa'), { target: { value: 'Loja fechada' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Inativar cliente' }));
    await waitFor(() => expect(clientesService.inativar).toHaveBeenCalledWith(1, 'Loja fechada', undefined));
    expect(await screen.findByText('Cliente inativado com sucesso.')).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Inativar cliente' })).not.toBeInTheDocument());
  });

  it('recusa por ciclo não encerrado mostra a mensagem e lista os ciclos', async () => {
    vi.mocked(clientesService.inativar).mockRejectedValue({
      isAxiosError: true,
      response: {
        status: 409,
        data: {
          success: false,
          message: 'O cliente não pode ser inativado: tem os ciclos BI-2026-000005 não encerrados.',
          error: {
            code: 'CLIENTE_COM_CICLOS_NAO_ENCERRADOS',
            message: 'O cliente não pode ser inativado: tem os ciclos BI-2026-000005 não encerrados.',
            details: [{ code: 'CICLO_NAO_ENCERRADO', ciclo_id: 5, ciclo_codigo: 'BI-2026-000005', status: 'PENDENTE', projeto_id: 10 }],
          },
        },
      },
    });
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Inativar cliente Empresa Alpha SA' }));
    const dialog = await screen.findByRole('dialog', { name: 'Inativar cliente' });
    fireEvent.change(within(dialog).getByLabelText('Justificativa'), { target: { value: 'Loja fechada' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Inativar cliente' }));
    expect(await within(dialog).findByText('O cliente não pode ser inativado: tem os ciclos BI-2026-000005 não encerrados.')).toBeInTheDocument();
    expect(within(await within(dialog).findByTestId('cliente-ciclos-nao-encerrados')).getByText('BI-2026-000005')).toBeInTheDocument();
  });

  it('reativar o Inativo pelo detalhe chama a API com a justificativa; "Voltar" fecha sem chamar', async () => {
    vi.mocked(clientesService.list).mockResolvedValue(listResponse([{ ...ALPHA, status: 'INATIVO' }]) as never);
    vi.mocked(clientesService.getById).mockResolvedValue(detalhe({ status: 'INATIVO', version: 3 }));
    renderPage();
    fireEvent.click(await screen.findByRole('row', { name: 'Abrir cliente Empresa Alpha SA' }));
    const drawer = await screen.findByRole('dialog', { name: 'Empresa Alpha SA' });
    expect(within(drawer).queryByRole('button', { name: 'Inativar' })).not.toBeInTheDocument();
    fireEvent.click(await within(drawer).findByRole('button', { name: 'Reativar' }));
    let dialog = await screen.findByRole('dialog', { name: 'Reativar cliente' });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancelar' }));
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Reativar cliente' })).not.toBeInTheDocument());
    expect(clientesService.reativar).not.toHaveBeenCalled();

    fireEvent.click(within(drawer).getByRole('button', { name: 'Reativar' }));
    dialog = await screen.findByRole('dialog', { name: 'Reativar cliente' });
    expect(within(dialog).getByText(/continuam encerrados/)).toBeInTheDocument();
    fireEvent.change(within(dialog).getByLabelText('Justificativa'), { target: { value: 'Voltou' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Reativar cliente' }));
    await waitFor(() => expect(clientesService.reativar).toHaveBeenCalledWith(1, 'Voltou', 3));
    expect(await screen.findByText('Cliente reativado com sucesso.')).toBeInTheDocument();
  });
});

describe('Clientes - Estados da lista', () => {
  it('erro de carregamento oferece "Tentar novamente" e refaz a consulta (UX-025)', async () => {
    vi.mocked(clientesService.list).mockRejectedValueOnce(new Error('falha'));
    renderPage();
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Não foi possível carregar clientes.');
    const calls = vi.mocked(clientesService.list).mock.calls.length;
    fireEvent.click(within(alert).getByRole('button', { name: 'Tentar novamente' }));
    expect(await screen.findByText('Empresa Alpha SA')).toBeInTheDocument();
    expect(vi.mocked(clientesService.list).mock.calls.length).toBe(calls + 1);
  });

  it('vazio com filtro oferece "Limpar filtros"', async () => {
    renderPage();
    await screen.findByText('Empresa Alpha SA');
    vi.mocked(clientesService.list).mockResolvedValue(listResponse([]) as never);
    const status = screen.getByLabelText('Status');
    fireEvent.change(status, { target: { value: 'INATIVO' } });
    expect(await screen.findByText('Nenhum cliente encontrado para os filtros aplicados.')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Limpar filtros' }));
    expect(status).toHaveValue('');
  });
});

describe('Clientes - Sem empresa ativa', () => {
  it('mostra mensagem quando não há empresa ativa', () => {
    auth.value = { activeBU: null, permissions: [] };
    renderPage();
    expect(screen.getByText('Nenhuma empresa ativa')).toBeInTheDocument();
    expect(clientesService.list).not.toHaveBeenCalled();
  });
});

describe('Clientes - Projeto ativo (AJ-CLI-01)', () => {
  const P1 = { id: 10, codigo: 'PROJ-001', nome: 'Implantação de Rede 5G', label: 'PROJ-001 - Implantação de Rede 5G' };

  it('a lista vale para a empresa toda (sem o Projeto ativo como filtro) e o filtro "Projeto" oferece só o Projeto ativo', async () => {
    auth.value = { ...auth.value, activeProject: P1 };
    const { projetosService } = await import('../services/projetosService');
    renderPage();
    await screen.findByText('Empresa Alpha SA');
    expect(clientesService.list).toHaveBeenLastCalledWith(expect.objectContaining({ projeto_id: undefined }));
    expect(projetosService.list).not.toHaveBeenCalled();
    abrirMaisFiltros();
    fireEvent.click(screen.getByRole('button', { name: /todos os projetos/i }));
    fireEvent.click(await screen.findByRole('option', { name: 'PROJ-001 — Implantação de Rede 5G' }));
    await waitFor(() => expect(clientesService.list).toHaveBeenLastCalledWith(expect.objectContaining({ projeto_id: 10 })));
  });

  it('o detalhe diz que os vínculos e os ciclos são só os do Projeto ativo', async () => {
    auth.value = { ...auth.value, activeProject: P1 };
    renderPage();
    fireEvent.click(await screen.findByRole('row', { name: 'Abrir cliente Empresa Alpha SA' }));
    const drawer = await screen.findByRole('dialog', { name: 'Empresa Alpha SA' });
    expect(await within(drawer).findByRole('heading', { name: 'Vínculos do Projeto ativo PROJ-001 (0)' })).toBeInTheDocument();
    expect(within(drawer).getByRole('heading', { name: 'Ciclos da loja do Projeto ativo PROJ-001 (0)' })).toBeInTheDocument();
  });
});
