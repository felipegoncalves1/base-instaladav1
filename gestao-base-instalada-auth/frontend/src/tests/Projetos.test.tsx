/**
 * Bloco B03 — tela "Projetos": lista com busca, filtros (várias situações, Segmento, período de vigência), ordenação e a origem (PRJ-05);
 * cadastro sem Contratos, Empresa, Situação nem Origem, com o código em maiúsculas e a Data de Início obrigatória (PRJ-01); edição com o código
 * travado e o motivo, Encerrado somente leitura (PRJ-02); "Alterar situação" só com as ações possíveis, justificativa e a recusa com as listas
 * (PRJ-03); "Excluir" desabilitado com o motivo (PRJ-04); detalhe com os Contratos, as lojas e o atalho "Ver os contratos do projeto" (PRJ-05).
 * Bloco B08 (AJ-PRJ-01): o formulário não escolhe clientes; as lojas do detalhe vêm dos Vínculos de Cliente, com o Contrato, a vigência e a
 * situação (com `vinculos_clientes` consultar), e o atalho "Ver em Vínculos de Clientes".
 */
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within, act } from '@testing-library/react';
import { MemoryRouter, Route, Routes, useLocation } from 'react-router-dom';
import { Projetos } from '../pages/Projetos';
import { AppToaster, notify } from '../components/ui/Toast';

const ACTIVE_BU = { business_unit_id: 1, business_unit_name: 'Empresa Teste', business_unit_code: 'TST', role_id: 1, role_name: 'Administrador' };
const TODAS = (modulo: string) => ({ module_name: modulo, can_read: true, can_create: true, can_update: true, can_delete: true });

const auth = vi.hoisted(() => ({ value: {} as Record<string, unknown> }));
vi.mock('../context/AuthContext', () => ({ useAuth: () => auth.value }));

vi.mock('../services/projetosService', async importOriginal => {
  const original = await importOriginal<typeof import('../services/projetosService')>();
  return {
    ...original,
    projetosService: {
      list: vi.fn(),
      getById: vi.fn(),
      create: vi.fn(),
      update: vi.fn(),
      delete: vi.fn(),
      alterarSituacao: vi.fn(),
    },
  };
});
vi.mock('../services/clientesService', () => ({
  clientesService: {
    list: vi.fn().mockResolvedValue({ data: { success: true, data: { data: [
      { id: 1, razao_social: 'Empresa Alpha SA', nome_fantasia: 'Alpha', cnpj: '12345678000195', status: 'ATIVO' },
      { id: 2, razao_social: 'São Paulo Comércio Ltda', nome_fantasia: null, cnpj: '99888777000166', status: 'ATIVO' },
    ], total: 2 } } }),
  },
}));
vi.mock('../services/historyService', () => ({ historyService: { get: vi.fn().mockResolvedValue({ data: { data: [] } }) } }));

import { projetosService } from '../services/projetosService';

const PROJETO = {
  id: 1, business_unit_id: 1, codigo_projeto: 'PRJ01', nome_projeto: 'Implantação de Rede 5G', descricao: 'Infraestrutura', segmento: 'Corporativo',
  data_inicio: '2026-01-01T03:00:00.000Z', data_fim: '2026-12-31T03:00:00.000Z', status: 'ATIVO', origem: 'INTERNO',
  created_at: '2026-01-01T12:00:00.000Z', updated_at: '2026-01-01T12:00:00.000Z',
};
const DETALHE = {
  ...PROJETO, version: 2, acoes_situacao: ['INATIVAR', 'BLOQUEAR', 'ENCERRAR', 'CANCELAR'], somente_leitura: false,
  codigo_editavel: true, motivo_codigo_bloqueado: null, pode_excluir: true, motivo_exclusao_bloqueada: null,
  relacionamentos: { contratos: 0, vinculos_clientes: 0, ciclos: 0, itens_importacao: 0 },
  contratos: [
    { id: 5, numero_contrato: 'CT-A', tipo: 'CONTRATO', status: 'ATIVO', data_inicio: null, data_fim: null },
    { id: 6, numero_contrato: 'CT-B', tipo: 'ADITIVO', status: 'ENCERRADO', data_inicio: null, data_fim: null },
  ],
  lojas: [
    { id: 9, cliente_id: 1, codigo_terceiros: '000123/01', nome_fantasia: 'Loja Centro', razao_social: 'Alpha SA', cnpj: '', contrato_id: null,
      numero_contrato: null, vigencia_inicial: '2026-02-01', vigencia_final: null, status: 'ATIVO', encerrado_antes_do_inicio: false,
      created_at: '2026-02-01T12:00:00.000Z' },
    { id: 10, cliente_id: 2, codigo_terceiros: '000123/02', nome_fantasia: 'Loja Sul', razao_social: 'Alpha SA', cnpj: '', contrato_id: 5,
      numero_contrato: 'CT-A', vigencia_inicial: '2026-03-01', vigencia_final: '2026-06-30', status: 'ENCERRADO', encerrado_antes_do_inicio: false,
      created_at: '2026-03-01T12:00:00.000Z' },
    { id: 11, cliente_id: 3, codigo_terceiros: '000123/03', nome_fantasia: 'Loja Norte', razao_social: 'Alpha SA', cnpj: '', contrato_id: null,
      numero_contrato: null, vigencia_inicial: '2027-01-10', vigencia_final: '2027-01-10', status: 'ENCERRADO', encerrado_antes_do_inicio: true,
      created_at: '2026-03-01T12:00:00.000Z' },
  ],
  lojas_visiveis: true,
};

const ok = (data: unknown) => Promise.resolve({ data: { success: true, data } });
const lista = (items: unknown[]) => ok({ data: items, total: items.length, page: 1, pageSize: 15 });

const Local: React.FC = () => {
  const location = useLocation();
  return <p>Tela de contratos {location.search}</p>;
};

function renderPage(rota = '/projetos') {
  return render(
    <MemoryRouter initialEntries={[rota]}>
      <AppToaster />
      <Routes>
        <Route path="/projetos" element={<Projetos />} />
        <Route path="/contratos" element={<Local />} />
        <Route path="/vinculos-clientes" element={<Local />} />
      </Routes>
    </MemoryRouter>,
  );
}

async function abrirDetalhe() {
  renderPage();
  fireEvent.click(await screen.findByRole('button', { name: 'Abrir projeto PRJ01' }));
  return screen.findByRole('dialog', { name: 'Projeto PRJ01' });
}

async function abrirCadastro() {
  renderPage();
  fireEvent.click(await screen.findByRole('button', { name: 'Novo projeto' }));
  return screen.findByRole('dialog', { name: 'Novo projeto' });
}

beforeEach(() => {
  vi.clearAllMocks();
  auth.value = { activeBU: ACTIVE_BU, permissions: [TODAS('projetos'), TODAS('contratos')] };
  vi.mocked(projetosService.list).mockImplementation(() => lista([PROJETO]) as never);
  vi.mocked(projetosService.getById).mockImplementation(() => ok(DETALHE) as never);
  vi.mocked(projetosService.create).mockImplementation(() => ok({ id: 2 }) as never);
  vi.mocked(projetosService.update).mockImplementation(() => ok(DETALHE) as never);
  vi.mocked(projetosService.delete).mockImplementation(() => ok(null) as never);
});

afterEach(() => {
  act(() => { notify.dismiss(); });
});

describe('Projetos — lista e filtros (PRJ-05)', () => {
  it('mostra código, nome, Segmento, datas, situação e origem', async () => {
    renderPage();
    expect(screen.getByRole('heading', { level: 1, name: 'Projetos' })).toBeInTheDocument();
    expect(screen.getAllByRole('heading', { level: 1 })).toHaveLength(1);
    const table = await screen.findByRole('table', { name: 'Lista de projetos' });
    await within(table).findByText('Implantação de Rede 5G');
    for (const coluna of ['Código', 'Nome', 'Segmento', 'Data de Início', 'Data de Fim', 'Situação', 'Origem']) {
      expect(within(table).getByRole('columnheader', { name: new RegExp(coluna) })).toBeInTheDocument();
    }
    const linha = within(table).getAllByRole('row')[1];
    expect(within(linha).getByText('Corporativo')).toBeInTheDocument(); // o valor do Segmento na linha
    expect(within(table).getByText('Ativo')).toBeInTheDocument();
    expect(within(table).queryByText('ATIVO')).not.toBeInTheDocument();
    expect(within(table).getByText('Interno')).toBeInTheDocument();
    expect(within(table).getByText('01/01/2026')).toBeInTheDocument();
    expect(within(table).getByText('31/12/2026')).toBeInTheDocument();
    expect(within(table).queryByText(/2026-01-01/)).not.toBeInTheDocument();
  });

  it('o código truncado traz o texto completo no title', async () => {
    const longo = { ...PROJETO, codigo_projeto: 'PRJ-LONGO-COM-28-CARACTERES' };
    vi.mocked(projetosService.list).mockImplementation(() => lista([longo]) as never);
    renderPage();
    const codigo = await screen.findByText('PRJ-LONGO-COM-28-CARACTERES');
    expect(codigo).toHaveAttribute('title', 'PRJ-LONGO-COM-28-CARACTERES');
    expect(codigo).toHaveClass('truncate');
    expect(screen.getByText('Implantação de Rede 5G')).toHaveAttribute('title', 'Implantação de Rede 5G');
  });

  it('perfil só de consulta: a coluna "Ações" e as células ficam alinhadas aos cabeçalhos (UX-034)', async () => {
    auth.value = { activeBU: ACTIVE_BU, permissions: [{ module_name: 'projetos', can_read: true, can_create: false, can_update: false, can_delete: false }] };
    renderPage();
    const table = await screen.findByRole('table', { name: 'Lista de projetos' });
    await within(table).findByText('Implantação de Rede 5G');
    const headers = within(table).getAllByRole('columnheader');
    const firstRow = within(table).getAllByRole('row')[1];
    expect(within(firstRow).getAllByRole('cell')).toHaveLength(headers.length);
    expect(screen.queryByRole('button', { name: 'Novo projeto' })).not.toBeInTheDocument();
    expect(within(firstRow).getByRole('button', { name: 'Abrir projeto PRJ01' })).toBeInTheDocument(); // consultar continua
  });

  it('vazio com filtro oferece "Limpar filtros", que volta tudo ao padrão', async () => {
    vi.mocked(projetosService.list).mockImplementation(((params?: { search?: string }) => (params?.search ? lista([]) : lista([PROJETO]))) as never);
    renderPage();
    await screen.findByText('Implantação de Rede 5G');
    const busca = screen.getByRole('searchbox', { name: 'Buscar projetos' });
    fireEvent.change(busca, { target: { value: 'zzz' } });
    expect(await screen.findByText('Nenhum projeto encontrado para os filtros aplicados.')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Limpar filtros' }));
    expect(busca).toHaveValue('');
    expect(await screen.findByText('Implantação de Rede 5G')).toBeInTheDocument();
  });

  it('a busca única por código, nome ou descrição vai para a API', async () => {
    renderPage();
    await screen.findByText('Implantação de Rede 5G');
    fireEvent.change(screen.getByRole('searchbox', { name: 'Buscar projetos' }), { target: { value: 'expansao' } });
    // Com debounce: não consulta na hora, só depois da pausa na digitação.
    expect(projetosService.list).not.toHaveBeenCalledWith(expect.objectContaining({ search: 'expansao' }));
    await waitFor(() => expect(projetosService.list).toHaveBeenLastCalledWith(expect.objectContaining({ search: 'expansao', page: 1 })));
  });

  it('filtra por várias situações e pelo período de vigência', async () => {
    renderPage();
    await screen.findByText('Implantação de Rede 5G');
    fireEvent.click(screen.getByRole('button', { name: /Todas as situações/ }));
    const dialogo = await screen.findByRole('dialog', { name: 'Filtrar por situação' });
    fireEvent.click(within(dialogo).getByLabelText('Ativo'));
    fireEvent.click(within(dialogo).getByLabelText('Bloqueado'));
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Aplicar' }));
    await waitFor(() => expect(projetosService.list).toHaveBeenLastCalledWith(expect.objectContaining({ status: ['ATIVO', 'BLOQUEADO'] })));

    // Segmento e período ficam em "Mais filtros" (padrão global de filtros); a Situação fica à vista.
    expect(screen.queryByLabelText('Vigência de')).not.toBeInTheDocument();
    const mais = screen.getByRole('button', { name: /^Mais filtros/ });
    expect(mais).toHaveAccessibleName('Mais filtros');
    fireEvent.click(mais);
    const painel = screen.getByRole('group', { name: 'Mais filtros' });
    expect(within(painel).getByLabelText('Segmento')).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText('Vigência de'), { target: { value: '2027-01-01' } });
    fireEvent.change(screen.getByLabelText('Vigência até'), { target: { value: '2027-01-31' } });
    await waitFor(() => expect(projetosService.list).toHaveBeenLastCalledWith(
      expect.objectContaining({ periodo_inicio: '2027-01-01', periodo_fim: '2027-01-31' })));
    fireEvent.change(within(painel).getByLabelText('Segmento'), { target: { value: 'Governo' } });
    await waitFor(() => expect(projetosService.list).toHaveBeenLastCalledWith(expect.objectContaining({ segmento: 'Governo' })));
    expect(mais).toHaveAccessibleName('Mais filtros, 2 filtros aplicados');

    fireEvent.click(screen.getByRole('button', { name: 'Limpar todos os filtros' }));
    await waitFor(() => expect(projetosService.list).toHaveBeenLastCalledWith(
      expect.objectContaining({ segmento: undefined, periodo_inicio: undefined, periodo_fim: undefined })));
    expect(mais).toHaveAccessibleName('Mais filtros');
    expect(screen.getByRole('button', { name: /Todas as situações/ })).toBeInTheDocument();
  });

  it('erro de carregamento oferece "Tentar novamente"', async () => {
    vi.mocked(projetosService.list).mockImplementationOnce(() => Promise.reject(new Error('falha')) as never);
    renderPage();
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Não foi possível carregar projetos.');
    fireEvent.click(within(alert).getByRole('button', { name: 'Tentar novamente' }));
    expect(await screen.findByText('Implantação de Rede 5G')).toBeInTheDocument();
  });

  it('sem empresa ativa mostra o aviso e não consulta', () => {
    auth.value = { activeBU: null, permissions: [] };
    renderPage();
    expect(screen.getByText('Nenhuma empresa ativa')).toBeInTheDocument();
    expect(projetosService.list).not.toHaveBeenCalled();
  });
});

describe('Projetos — cadastro (PRJ-01)', () => {
  it('o formulário não tem Contratos, Empresa, Situação nem Origem para escolher', async () => {
    const dialog = await abrirCadastro();
    expect(within(dialog).getByLabelText(/Código do Projeto/)).toHaveAttribute('aria-required', 'true');
    expect(within(dialog).getByLabelText(/Nome do Projeto/)).toHaveAttribute('aria-required', 'true');
    expect(within(dialog).getByLabelText(/Data de Início/)).toHaveAttribute('aria-required', 'true');
    expect(within(dialog).getByLabelText(/Data de Fim/)).not.toHaveAttribute('aria-required', 'true');
    for (const campo of [/Contrato/, /Empresa/, /Situação/, /^Origem/]) {
      expect(within(dialog).queryByLabelText(campo)).not.toBeInTheDocument();
    }
    const segmento = within(dialog).getByLabelText('Segmento');
    expect(within(segmento).getByRole('option', { name: 'Corporativo' })).toBeInTheDocument();
    expect(within(segmento).getByRole('option', { name: 'Governo' })).toBeInTheDocument();
  });

  it('B14 (ABI-03): o link da prévia da Solicitação do OE abre o cadastro preenchido com os dados recebidos', async () => {
    renderPage('/projetos?action=new&codigo_projeto=PJ-NOVO&nome_projeto=Rede%20Nova&data_inicio=2026-12-01&data_fim=2027-12-31');
    const dialog = await screen.findByRole('dialog', { name: 'Novo projeto' });
    expect(within(dialog).getByLabelText(/Código do Projeto/)).toHaveValue('PJ-NOVO');
    expect(within(dialog).getByLabelText(/Nome do Projeto/)).toHaveValue('Rede Nova');
    expect(within(dialog).getByLabelText(/Data de Início/)).toHaveValue('2026-12-01');
    expect(within(dialog).getByLabelText(/Data de Fim/)).toHaveValue('2027-12-31');
  });

  it('não mostra campo de Endereço nem Localidade (legado)', async () => {
    const dialog = await abrirCadastro();
    expect(within(dialog).queryByText(/endere[çc]o/i)).not.toBeInTheDocument();
    expect(within(dialog).queryByLabelText(/localidade/i)).not.toBeInTheDocument();
  });

  // AJ-PRJ-01 (bloco B08): a escolha de clientes saiu do formulário (a loja se liga ao Projeto pelo Vínculo de Cliente).
  it('o formulário não tem a escolha de clientes e não consulta os clientes', async () => {
    const { clientesService } = await import('../services/clientesService');
    const dialog = await abrirCadastro();
    expect(within(dialog).queryByText('Clientes vinculados')).not.toBeInTheDocument();
    expect(within(dialog).queryByPlaceholderText('Pesquisar cliente...')).not.toBeInTheDocument();
    expect(within(dialog).queryAllByRole('checkbox')).toEqual([]);
    expect(clientesService.list).not.toHaveBeenCalled();
  });

  it('mostra todos os erros de uma vez, marca os campos e foca o primeiro inválido (UX-015)', async () => {
    const dialog = await abrirCadastro();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Criar projeto' }));
    const resumo = await within(dialog).findByRole('alert');
    expect(resumo).toHaveTextContent('3 campos precisam de atenção');
    const codigo = within(dialog).getByLabelText(/Código do Projeto/);
    expect(codigo).toHaveAttribute('aria-invalid', 'true');
    expect(within(dialog).getByLabelText(/Nome do Projeto/)).toHaveAttribute('aria-invalid', 'true');
    expect(within(dialog).getByLabelText(/Data de Início/)).toHaveAttribute('aria-invalid', 'true');
    expect(within(dialog).getAllByText('O campo Código do Projeto é obrigatório.').length).toBeGreaterThan(0);
    await waitFor(() => expect(codigo).toHaveFocus());
    expect(projetosService.create).not.toHaveBeenCalled();
  });

  it('com o código e sem o nome, recusa só o nome, com a mensagem da PRJ-01', async () => {
    const dialog = await abrirCadastro();
    fireEvent.change(within(dialog).getByLabelText(/Código do Projeto/), { target: { value: 'PRJ09' } });
    fireEvent.change(within(dialog).getByLabelText(/Data de Início/), { target: { value: '2026-06-01' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Criar projeto' }));
    expect((await within(dialog).findAllByText('O campo Nome do Projeto é obrigatório.')).length).toBeGreaterThan(0);
    expect(within(dialog).queryByText('O campo Código do Projeto é obrigatório.')).not.toBeInTheDocument();
    expect(projetosService.create).not.toHaveBeenCalled();
  });

  it('recusa na tela a Data de Fim anterior à Data de Início', async () => {
    const dialog = await abrirCadastro();
    fireEvent.change(within(dialog).getByLabelText(/Código do Projeto/), { target: { value: 'PRJ10' } });
    fireEvent.change(within(dialog).getByLabelText(/Nome do Projeto/), { target: { value: 'Datas' } });
    fireEvent.change(within(dialog).getByLabelText(/Data de Início/), { target: { value: '2026-12-31' } });
    fireEvent.change(within(dialog).getByLabelText(/Data de Fim/), { target: { value: '2026-01-01' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Criar projeto' }));
    expect((await within(dialog).findAllByText('A data de fim deve ser maior ou igual à data de início.')).length).toBeGreaterThan(0);
    expect(within(dialog).getByLabelText(/Data de Fim/)).toHaveAttribute('aria-invalid', 'true');
    expect(projetosService.create).not.toHaveBeenCalled();
  });

  it('pede confirmação antes de descartar alterações (UX-014)', async () => {
    const dialog = await abrirCadastro();
    fireEvent.change(within(dialog).getByLabelText(/Código do Projeto/), { target: { value: 'PRJ-X' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancelar' }));
    expect(await screen.findByText('Descartar alterações?')).toBeInTheDocument();
    expect(within(dialog).getByDisplayValue('PRJ-X')).toBeInTheDocument();
  });

  it('valida a Data de Início e o tamanho do código antes de enviar', async () => {
    const dialog = await abrirCadastro();
    fireEvent.change(within(dialog).getByLabelText(/Código do Projeto/), { target: { value: 'PRJNORTE001' } });
    fireEvent.change(within(dialog).getByLabelText(/Nome do Projeto/), { target: { value: 'Norte' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Criar projeto' }));
    expect((await within(dialog).findAllByText('O campo Data de Início é obrigatório.')).length).toBeGreaterThan(0);
    expect(within(dialog).getAllByText('O campo Código do Projeto permite no máximo 10 caracteres.').length).toBeGreaterThan(0);
    expect(projetosService.create).not.toHaveBeenCalled();
  });

  it('grava com o código em maiúsculas e o Segmento da lista', async () => {
    const dialog = await abrirCadastro();
    fireEvent.change(within(dialog).getByLabelText(/Código do Projeto/), { target: { value: 'prj01' } });
    fireEvent.change(within(dialog).getByLabelText(/Nome do Projeto/), { target: { value: 'Projeto Um' } });
    fireEvent.change(within(dialog).getByLabelText('Segmento'), { target: { value: 'Governo' } });
    fireEvent.change(within(dialog).getByLabelText(/Data de Início/), { target: { value: '2026-06-01' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Criar projeto' }));

    await waitFor(() => expect(projetosService.create).toHaveBeenCalledWith(expect.objectContaining({
      codigo_projeto: 'PRJ01', nome_projeto: 'Projeto Um', segmento: 'Governo', data_inicio: '2026-06-01', data_fim: null,
    })));
    const payload = vi.mocked(projetosService.create).mock.calls[0][0] as unknown as Record<string, unknown>;
    expect(payload).not.toHaveProperty('status');
    expect(payload).not.toHaveProperty('origem');
    expect(payload).not.toHaveProperty('clienteIds'); // AJ-PRJ-01
    expect(await screen.findByText('Projeto criado com sucesso.')).toBeInTheDocument();
  });

  it('o erro de unicidade da API aparece no campo', async () => {
    vi.mocked(projetosService.create).mockImplementationOnce(() => Promise.reject({
      response: { status: 400, data: { success: false, error: { code: 'VALIDATION_ERROR', message: 'Já existe projeto cadastrado com o nome informado.',
        details: [{ field: 'nome_projeto', message: 'Já existe projeto cadastrado com o nome informado.' }] } } },
    }) as never);
    const dialog = await abrirCadastro();
    fireEvent.change(within(dialog).getByLabelText(/Código do Projeto/), { target: { value: 'PRJ02' } });
    fireEvent.change(within(dialog).getByLabelText(/Nome do Projeto/), { target: { value: 'PROJETO NORTE' } });
    fireEvent.change(within(dialog).getByLabelText(/Data de Início/), { target: { value: '2026-06-01' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Criar projeto' }));
    expect((await within(dialog).findAllByText('Já existe projeto cadastrado com o nome informado.')).length).toBeGreaterThan(0);
    expect(within(dialog).getByLabelText(/Nome do Projeto/)).toHaveAttribute('aria-invalid', 'true');
  });
});

describe('Projetos — detalhe (PRJ-05)', () => {
  it('mostra os dados, a origem, os Contratos, as lojas e a indicação de exclusão', async () => {
    const dialog = await abrirDetalhe();
    expect(await within(dialog).findByText('Contratos do Projeto (2)')).toBeInTheDocument();
    expect(within(within(dialog).getByRole('list', { name: 'Contratos do projeto' })).getByText('CT-A')).toBeInTheDocument();
    expect(within(dialog).getByText('Interno')).toBeInTheDocument();
    expect(within(dialog).getByText('Sem registros vinculados: o projeto pode ser excluído.')).toBeInTheDocument();
  });

  // AJ-PRJ-01 (bloco B08): as três lojas pelos Vínculos de Cliente, com o Contrato, a vigência e a situação do vínculo.
  it('as lojas vêm dos Vínculos de Cliente, com o Código de Terceiros, o Contrato, a vigência e a situação', async () => {
    const dialog = await abrirDetalhe();
    expect(await within(dialog).findByText('Lojas do Projeto (3)')).toBeInTheDocument();
    const tabela = within(dialog).getByRole('table', { name: 'Lojas do projeto' });
    const linhas = within(tabela).getAllByRole('row').slice(1);
    expect(within(linhas[0]).getByText('000123/01')).toBeInTheDocument();
    expect(within(linhas[0]).getByText('Loja Centro')).toBeInTheDocument();
    expect(within(linhas[0]).getByText('Sem Contrato')).toBeInTheDocument();
    expect(within(linhas[0]).getByText('01/02/2026 a em aberto')).toBeInTheDocument();
    expect(within(linhas[1]).getByText('CT-A')).toBeInTheDocument();
    expect(within(linhas[1]).getByText('01/03/2026 a 30/06/2026')).toBeInTheDocument();
    expect(within(linhas[1]).getByText('Encerrado')).toBeInTheDocument();
    expect(within(linhas[2]).getByText('(antes do início)')).toBeInTheDocument();
  });

  it('"Ver em Vínculos de Clientes" abre a tela filtrada pelo Projeto', async () => {
    const dialog = await abrirDetalhe();
    fireEvent.click(await within(dialog).findByRole('button', { name: 'Ver em Vínculos de Clientes' }));
    expect(await screen.findByText('Tela de contratos ?projeto_id=1')).toBeInTheDocument();
  });

  it('sem consultar Vínculos de Clientes, as lojas não aparecem', async () => {
    vi.mocked(projetosService.getById).mockImplementation(() => ok({ ...DETALHE, lojas: [], lojas_visiveis: false }) as never);
    const dialog = await abrirDetalhe();
    expect(await within(dialog).findByText('Contratos do Projeto (2)')).toBeInTheDocument();
    expect(within(dialog).queryByText(/Lojas do Projeto/)).not.toBeInTheDocument();
    expect(within(dialog).queryByRole('button', { name: 'Ver em Vínculos de Clientes' })).not.toBeInTheDocument();
  });

  it('"Ver os contratos do projeto" abre a tela de Contratos filtrada pelo projeto', async () => {
    const dialog = await abrirDetalhe();
    fireEvent.click(await within(dialog).findByRole('button', { name: 'Ver os contratos do projeto' }));
    expect(await screen.findByText('Tela de contratos ?projeto_id=1')).toBeInTheDocument();
  });

  it('com outro Projeto ativo, o atalho fica desabilitado com o motivo (dado preparado no teste)', async () => {
    auth.value = { ...auth.value, activeProjectId: 99 };
    const dialog = await abrirDetalhe();
    const atalho = await within(dialog).findByRole('button', { name: 'Ver os contratos do projeto' });
    expect(atalho).toBeDisabled();
    expect(within(dialog).getByText('Os contratos deste projeto estão fora do Projeto ativo.')).toBeInTheDocument();
  });
});

describe('Projetos — exclusão (PRJ-04)', () => {
  it('com registros vinculados, "Excluir" aparece desabilitado com o motivo', async () => {
    vi.mocked(projetosService.getById).mockImplementation(() => ok({
      ...DETALHE, pode_excluir: false,
      motivo_exclusao_bloqueada: 'O projeto possui registros vinculados e não pode ser excluído. Use a inativação ou o encerramento.',
      relacionamentos: { contratos: 0, vinculos_clientes: 1, ciclos: 0, itens_importacao: 0 },
    }) as never);
    const dialog = await abrirDetalhe();
    const excluir = await within(dialog).findByRole('button', { name: 'Excluir' });
    expect(excluir).toBeDisabled();
    expect(within(dialog).getByText('O projeto possui registros vinculados e não pode ser excluído. Use a inativação ou o encerramento.')).toBeInTheDocument();
  });

  it('sem relacionamento, exclui depois da confirmação', async () => {
    const dialog = await abrirDetalhe();
    fireEvent.click(await within(dialog).findByRole('button', { name: 'Excluir' }));
    const confirm = await screen.findByRole('alertdialog', { name: 'Excluir projeto' });
    fireEvent.click(within(confirm).getByRole('button', { name: 'Excluir projeto' }));
    await waitFor(() => expect(projetosService.delete).toHaveBeenCalledWith(1));
    expect(await screen.findByText('Projeto excluído com sucesso.')).toBeInTheDocument();
  });

  it('falha ao excluir mostra o erro da API', async () => {
    const mensagem = 'O projeto possui registros vinculados e não pode ser excluído. Use a inativação ou o encerramento.';
    vi.mocked(projetosService.delete).mockImplementationOnce(() => Promise.reject({
      response: { status: 409, data: { success: false, error: { code: 'PROJETO_COM_VINCULOS', message: mensagem, details: [] } } },
    }) as never);
    const dialog = await abrirDetalhe();
    fireEvent.click(await within(dialog).findByRole('button', { name: 'Excluir' }));
    const confirm = await screen.findByRole('alertdialog', { name: 'Excluir projeto' });
    fireEvent.click(within(confirm).getByRole('button', { name: 'Excluir projeto' }));
    expect(await screen.findByText(mensagem)).toBeInTheDocument();
    expect(screen.getByRole('dialog', { name: 'Projeto PRJ01' })).toBeInTheDocument(); // o detalhe continua aberto
  });
});

describe('Projetos — situação (PRJ-03)', () => {
  it('no Ativo, "Reativar" não aparece e a justificativa é obrigatória', async () => {
    vi.mocked(projetosService.alterarSituacao).mockImplementation(() => ok({ ...DETALHE, status: 'INATIVO', acoes_situacao: ['REATIVAR', 'ENCERRAR', 'CANCELAR'] }) as never);
    const dialog = await abrirDetalhe();
    fireEvent.click(await within(dialog).findByRole('button', { name: 'Alterar situação' }));
    const modal = await screen.findByRole('dialog', { name: 'Alterar situação' });
    expect(within(modal).getByLabelText(/Inativar/)).toBeInTheDocument();
    expect(within(modal).getByLabelText(/Bloquear/)).toBeInTheDocument();
    expect(within(modal).getByLabelText(/Cancelar projeto/)).toBeInTheDocument();
    expect(within(modal).queryByLabelText(/Reativar/)).not.toBeInTheDocument();

    fireEvent.click(within(modal).getByRole('button', { name: 'Inativar' }));
    expect((await within(modal).findAllByText('Informe a justificativa.')).length).toBeGreaterThan(0);
    expect(projetosService.alterarSituacao).not.toHaveBeenCalled();

    fireEvent.change(within(modal).getByLabelText(/Justificativa/), { target: { value: 'Pausa do cliente' } });
    fireEvent.click(within(modal).getByRole('button', { name: 'Inativar' }));
    await waitFor(() => expect(projetosService.alterarSituacao).toHaveBeenCalledWith(1, 'INATIVAR', 'Pausa do cliente', 2));
  });

  it('o encerramento avisa que é irreversível e a recusa mostra os ciclos e os Contratos', async () => {
    vi.mocked(projetosService.alterarSituacao).mockImplementation(() => Promise.reject({
      response: { status: 409, data: { success: false, error: {
        code: 'PROJETO_COM_PENDENCIAS',
        message: 'O projeto tem Ciclos da Base Instalada não encerrados e não pode ser encerrado nem cancelado. O projeto tem Contratos Ativos e não pode ser encerrado nem cancelado.',
        details: [
          { code: 'CICLOS_NAO_ENCERRADOS', message: 'O projeto tem Ciclos da Base Instalada não encerrados e não pode ser encerrado nem cancelado.', quantidade: 1 },
          { code: 'CICLO_NAO_ENCERRADO', ciclo_id: 7, ciclo_codigo: 'BI-2026-000007', ativo_id: 3, ativo: 'SN-1', status: 'PENDENTE' },
          { code: 'CONTRATOS_ATIVOS', message: 'O projeto tem Contratos Ativos e não pode ser encerrado nem cancelado.', quantidade: 1 },
          { code: 'CONTRATO_ATIVO', contrato_id: 5, numero_contrato: 'CT-A' },
        ],
      } } },
    }) as never);
    const dialog = await abrirDetalhe();
    fireEvent.click(await within(dialog).findByRole('button', { name: 'Alterar situação' }));
    const modal = await screen.findByRole('dialog', { name: 'Alterar situação' });
    fireEvent.click(within(modal).getByLabelText(/Encerrar/));
    expect(await within(modal).findByText('O encerramento é irreversível: o projeto fica somente leitura.')).toBeInTheDocument();
    fireEvent.change(within(modal).getByLabelText(/Justificativa/), { target: { value: 'Fim' } });
    fireEvent.click(within(modal).getByRole('button', { name: 'Encerrar' }));

    const pendencias = await within(modal).findByTestId('projeto-pendencias');
    expect(within(pendencias).getByText('BI-2026-000007')).toBeInTheDocument();
    expect(within(pendencias).getByText(/Pendente/)).toBeInTheDocument();
    expect(within(pendencias).getByText('CT-A')).toBeInTheDocument();
    expect(within(modal).getByText(/O projeto tem Contratos Ativos e não pode ser encerrado nem cancelado/)).toBeInTheDocument();
  });
});

describe('Projetos — cancelamento pelo modal (PRJ-03)', () => {
  it('cancela o projeto com justificativa, avisa e atualiza o detalhe', async () => {
    const cancelado = { ...DETALHE, status: 'CANCELADO', somente_leitura: true, acoes_situacao: [] };
    vi.mocked(projetosService.alterarSituacao).mockImplementation(() => {
      // Depois do cancelamento, o detalhe recarregado já vem Cancelado.
      vi.mocked(projetosService.getById).mockImplementation(() => ok(cancelado) as never);
      return ok(cancelado) as never;
    });
    const dialog = await abrirDetalhe();
    fireEvent.click(await within(dialog).findByRole('button', { name: 'Alterar situação' }));
    const modal = await screen.findByRole('dialog', { name: 'Alterar situação' });
    fireEvent.click(within(modal).getByLabelText(/Cancelar projeto/));
    expect(await within(modal).findByText('O cancelamento é irreversível: o projeto fica somente leitura.')).toBeInTheDocument();
    fireEvent.change(within(modal).getByLabelText(/Justificativa/), { target: { value: 'Desistência do cliente' } });
    fireEvent.click(within(modal).getByRole('button', { name: 'Cancelar projeto' }));

    await waitFor(() => expect(projetosService.alterarSituacao).toHaveBeenCalledWith(1, 'CANCELAR', 'Desistência do cliente', 2));
    expect(await screen.findByText('Situação do projeto alterada com sucesso.')).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Alterar situação' })).not.toBeInTheDocument());
    expect(await within(dialog).findByText('Projeto Cancelado é somente leitura.')).toBeInTheDocument();
    expect(within(dialog).queryByRole('button', { name: 'Editar' })).not.toBeInTheDocument();
  });
});

describe('Projetos — edição (PRJ-02)', () => {
  it('abre com os dados do detalhe (sem a escolha de clientes — AJ-PRJ-01)', async () => {
    const dialog = await abrirDetalhe();
    fireEvent.click(await within(dialog).findByRole('button', { name: 'Editar' }));
    const form = await screen.findByRole('dialog', { name: 'Editar projeto PRJ01' });
    expect(within(form).getByLabelText(/Data de Início/)).toHaveValue('2026-01-01');
    expect(within(form).getByLabelText('Segmento')).toHaveValue('Corporativo');
    expect(within(form).queryAllByRole('checkbox')).toEqual([]);
  });

  it('a edição envia os dados com a versão e sem clienteIds (o formulário não altera vínculos — AJ-PRJ-01)', async () => {
    const dialog = await abrirDetalhe();
    fireEvent.click(await within(dialog).findByRole('button', { name: 'Editar' }));
    const form = await screen.findByRole('dialog', { name: 'Editar projeto PRJ01' });
    fireEvent.change(within(form).getByLabelText(/Nome do Projeto/), { target: { value: 'Rede 5G Fase 2' } });
    fireEvent.click(within(form).getByRole('button', { name: 'Salvar alterações' }));
    await waitFor(() => expect(projetosService.update).toHaveBeenCalledWith(1, expect.objectContaining({
      nome_projeto: 'Rede 5G Fase 2', codigo_projeto: 'PRJ01', data_inicio: '2026-01-01', data_fim: '2026-12-31', version: 2,
    })));
    expect(vi.mocked(projetosService.update).mock.calls[0][1]).not.toHaveProperty('clienteIds');
  });

  it('o código travado aparece bloqueado com o motivo e não vai no envio', async () => {
    vi.mocked(projetosService.getById).mockImplementation(() => ok({
      ...DETALHE, codigo_editavel: false, motivo_codigo_bloqueado: 'O projeto possui registros vinculados e o código não pode ser alterado.',
    }) as never);
    const dialog = await abrirDetalhe();
    fireEvent.click(await within(dialog).findByRole('button', { name: 'Editar' }));
    const form = await screen.findByRole('dialog', { name: 'Editar projeto PRJ01' });
    expect(within(form).getByLabelText(/Código do Projeto/)).toBeDisabled();
    expect(within(form).getByText('O projeto possui registros vinculados e o código não pode ser alterado.')).toBeInTheDocument();
    expect(within(form).queryByLabelText(/Situação/)).not.toBeInTheDocument();

    fireEvent.change(within(form).getByLabelText(/Descrição/), { target: { value: 'Nova descrição' } });
    fireEvent.click(within(form).getByRole('button', { name: 'Salvar alterações' }));
    await waitFor(() => expect(projetosService.update).toHaveBeenCalled());
    const [id, payload] = vi.mocked(projetosService.update).mock.calls[0] as unknown as [number, Record<string, unknown>];
    expect(id).toBe(1);
    expect(payload).not.toHaveProperty('codigo_projeto');
    expect(payload).toEqual(expect.objectContaining({ descricao: 'Nova descrição', version: 2, data_inicio: '2026-01-01' }));
  });

  it('o Segmento atual fora da lista aparece com o aviso e pode continuar até a correção', async () => {
    vi.mocked(projetosService.getById).mockImplementation(() => ok({ ...DETALHE, segmento: 'Varejo' }) as never);
    const dialog = await abrirDetalhe();
    fireEvent.click(await within(dialog).findByRole('button', { name: 'Editar' }));
    const form = await screen.findByRole('dialog', { name: 'Editar projeto PRJ01' });
    expect(within(form).getByLabelText('Segmento')).toHaveValue('Varejo');
    expect(within(form).getByText(/O Segmento atual "Varejo" está fora da lista/)).toBeInTheDocument();
  });

  it('Encerrado é somente leitura: sem "Editar", sem "Excluir" e sem ações', async () => {
    vi.mocked(projetosService.getById).mockImplementation(() => ok({ ...DETALHE, status: 'ENCERRADO', somente_leitura: true, acoes_situacao: [] }) as never);
    const dialog = await abrirDetalhe();
    expect(await within(dialog).findByText('Projeto Encerrado é somente leitura.')).toBeInTheDocument();
    expect(within(dialog).queryByRole('button', { name: 'Editar' })).not.toBeInTheDocument();
    expect(within(dialog).queryByRole('button', { name: 'Excluir' })).not.toBeInTheDocument();
    expect(within(dialog).queryByRole('button', { name: 'Alterar situação' })).not.toBeInTheDocument();
  });
});

describe('Projetos — permissões', () => {
  it('perfil só de consulta: sem "Novo projeto", "Editar", "Excluir" nem "Alterar situação"', async () => {
    auth.value = { activeBU: ACTIVE_BU, permissions: [{ module_name: 'projetos', can_read: true, can_create: false, can_update: false, can_delete: false }] };
    const dialog = await abrirDetalhe();
    await within(dialog).findByText('Contratos do Projeto (2)');
    expect(screen.queryByRole('button', { name: 'Novo projeto' })).not.toBeInTheDocument();
    for (const nome of ['Editar', 'Excluir', 'Alterar situação', 'Ver os contratos do projeto']) {
      expect(within(dialog).queryByRole('button', { name: nome })).not.toBeInTheDocument();
    }
  });

  it('com só "alterar", a situação oferece apenas "Reativar"', async () => {
    auth.value = { activeBU: ACTIVE_BU, permissions: [{ module_name: 'projetos', can_read: true, can_create: false, can_update: true, can_delete: false }] };
    vi.mocked(projetosService.getById).mockImplementation(() => ok({ ...DETALHE, status: 'BLOQUEADO', acoes_situacao: ['REATIVAR', 'ENCERRAR', 'CANCELAR'] }) as never);
    const dialog = await abrirDetalhe();
    fireEvent.click(await within(dialog).findByRole('button', { name: 'Alterar situação' }));
    const modal = await screen.findByRole('dialog', { name: 'Alterar situação' });
    expect(within(modal).getByLabelText(/Reativar/)).toBeInTheDocument();
    expect(within(modal).queryByLabelText(/Encerrar/)).not.toBeInTheDocument();
  });
});
