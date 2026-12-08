import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within, act } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { VinculosClientes } from '../pages/VinculosClientes';
import { AppToaster, notify } from '../components/ui/Toast';
import { vinculosClientesService } from '../services/vinculosClientesService';

// Vínculos de Clientes (bloco B07 — CLI-04, CLI-05): lista com filtros (cliente por texto ou escolhido, Projeto, Contrato, situação e vigência
// que cruza o período), a etiqueta do cliente pelo atalho do detalhe do Cliente, cadastro, edição (só Contrato e vigências), detalhe com histórico,
// encerramento com data e justificativa, a recusa "ciclo sem vínculo" com a lista dos ciclos e as permissões.

const ACTIVE_BU = { business_unit_id: 1, business_unit_name: 'Empresa Teste', business_unit_code: 'TST', role_id: 1, role_name: 'Administrador' };
const PERMISSOES = [{ module_name: 'vinculos_clientes', can_read: true, can_create: true, can_update: true, can_delete: false }];

const auth = vi.hoisted(() => ({ value: {} as { activeBU: unknown; permissions: unknown[]; activeProject?: unknown } }));

vi.mock('../context/AuthContext', () => ({ useAuth: () => auth.value }));
vi.mock('../services/historyService', () => ({ historyService: { get: vi.fn().mockResolvedValue({ data: { data: [] } }) } }));
vi.mock('../services/vinculosClientesService', () => ({
  vinculosClientesService: {
    list: vi.fn(),
    getById: vi.fn(),
    create: vi.fn(),
    update: vi.fn(),
    encerrar: vi.fn(),
    opcoesClientes: vi.fn(),
    opcoesProjetos: vi.fn(),
    opcoesContratos: vi.fn(),
  },
}));

const VINCULO = {
  id: 1,
  cliente_id: 7,
  cliente_razao_social: 'Mercado Alfa',
  cliente_nome_fantasia: 'Filial Centro',
  cliente_codigo_terceiros: '000244/04',
  cliente_endereco: 'Rua das Flores, 100 — Centro — Campinas/SP',
  cliente_status: 'ATIVO',
  projeto_id: 10,
  codigo_projeto: 'P1',
  nome_projeto: 'Projeto Um',
  contrato_id: null,
  numero_contrato: null,
  vigencia_inicial: '2027-01-01',
  vigencia_final: null,
  status: 'ATIVO',
  encerrado_antes_do_inicio: false,
  vigente_hoje: true,
};

const DETALHE = {
  ...VINCULO, business_unit_id: 1, projeto_status: 'ATIVO', justificativa: null, somente_leitura: false, created_at: '2027-01-02T12:00:00Z',
  updated_at: '2027-01-02T12:00:00Z', version: 2,
};

const CLIENTE_OPCAO = {
  id: 7, label: 'Mercado Alfa (Filial Centro) — Rua das Flores, 100 — Centro — Campinas/SP', razao_social: 'Mercado Alfa', nome_fantasia: 'Filial Centro',
  cnpj: '12345678000195', codigo_terceiros: '000244/04', endereco: 'Rua das Flores, 100 — Centro — Campinas/SP', status: 'ATIVO',
};

const ok = (data: unknown) => ({ data: { success: true, data } }) as never;
const lista = (items: unknown[]) => ok({ data: items, total: items.length, page: 1, pageSize: 10 });

function erroApi(status: number, code: string, message: string, details: unknown[] = []) {
  return { isAxiosError: true, response: { status, data: { success: false, message, error: { code, message, details } } } };
}

function renderPage(url = '/vinculos-clientes') {
  return render(
    <MemoryRouter initialEntries={[url]}>
      <AppToaster />
      <VinculosClientes />
    </MemoryRouter>,
  );
}

const lastListParams = () => vi.mocked(vinculosClientesService.list).mock.calls.at(-1)?.[0];

beforeEach(() => {
  vi.clearAllMocks();
  sessionStorage.clear();
  localStorage.clear();
  auth.value = { activeBU: ACTIVE_BU, permissions: PERMISSOES };
  vi.mocked(vinculosClientesService.list).mockResolvedValue(lista([VINCULO]));
  vi.mocked(vinculosClientesService.getById).mockResolvedValue(ok(DETALHE));
  vi.mocked(vinculosClientesService.create).mockResolvedValue(ok({ id: 5 }));
  vi.mocked(vinculosClientesService.update).mockResolvedValue(ok(DETALHE));
  vi.mocked(vinculosClientesService.encerrar).mockResolvedValue(ok({ ...DETALHE, status: 'ENCERRADO' }));
  vi.mocked(vinculosClientesService.opcoesClientes).mockResolvedValue(ok([CLIENTE_OPCAO]));
  vi.mocked(vinculosClientesService.opcoesProjetos).mockResolvedValue(ok([{ id: 10, label: 'P1 — Projeto Um', codigo_projeto: 'P1', nome_projeto: 'Projeto Um' }]));
  vi.mocked(vinculosClientesService.opcoesContratos).mockResolvedValue(ok([{ id: 20, label: 'CT-A', numero_contrato: 'CT-A' }, { id: 21, label: 'CT-B', numero_contrato: 'CT-B' }]));
});

afterEach(() => {
  act(() => { notify.dismiss(); });
});

describe('Vínculos de Clientes - Lista e filtros (CLI-04)', () => {
  it('título único e a lista com Cliente, Projeto, Contrato, vigências, situação e "vigente hoje"', async () => {
    vi.mocked(vinculosClientesService.list).mockResolvedValue(lista([
      VINCULO,
      { ...VINCULO, id: 2, contrato_id: 20, numero_contrato: 'CT-A', vigencia_inicial: '2027-09-01', vigencia_final: '2027-09-01', status: 'ENCERRADO',
        encerrado_antes_do_inicio: true, vigente_hoje: false },
    ]));
    renderPage();
    expect(screen.getByRole('heading', { level: 1, name: 'Vínculos de Clientes' })).toBeInTheDocument();
    const table = await screen.findByRole('table', { name: 'Lista de vínculos de clientes' });
    const [primeira, segunda] = within(table).getAllByRole('row').slice(1);
    expect(within(primeira).getByText('Mercado Alfa (Filial Centro)')).toBeInTheDocument();
    expect(within(primeira).getByText('Rua das Flores, 100 — Centro — Campinas/SP')).toBeInTheDocument();
    expect(within(primeira).getByText('Todos os Contratos do Projeto')).toBeInTheDocument();
    expect(within(primeira).getByText('01/01/2027')).toBeInTheDocument();
    expect(within(primeira).getByText('Indeterminada')).toBeInTheDocument();
    expect(within(primeira).getByText('Sim')).toBeInTheDocument();
    expect(within(segunda).getByText('CT-A')).toBeInTheDocument();
    expect(within(segunda).getByText('Encerrado antes do início')).toBeInTheDocument();
    expect(within(segunda).getByText('Não')).toBeInTheDocument();
    expect(lastListParams()).toMatchObject({ sort: 'vigencia_inicial', order: 'asc', page: 1 });
  });

  it('pelo atalho do cliente (?cliente_id=) filtra e mostra a etiqueta removível do cliente', async () => {
    renderPage('/vinculos-clientes?cliente_id=7');
    expect(await screen.findByText('Mercado Alfa (Filial Centro) — Rua das Flores, 100 — Centro — Campinas/SP', { selector: 'span' })).toBeInTheDocument();
    await waitFor(() => expect(lastListParams()).toMatchObject({ cliente_id: 7 }));
    expect(vinculosClientesService.opcoesClientes).toHaveBeenCalledWith({ id: 7, todos: true });

    fireEvent.click(screen.getByRole('button', { name: /Remover filtro Cliente: Mercado Alfa/ }));
    await waitFor(() => expect(lastListParams()?.cliente_id).toBeUndefined());
  });

  // AJ-PRJ-01 (bloco B08): o atalho "Ver em Vínculos de Clientes" do detalhe do Projeto abre a lista filtrada pelo Projeto.
  it('pelo atalho do Projeto (?projeto_id=) filtra pelo Projeto', async () => {
    renderPage('/vinculos-clientes?projeto_id=10');
    await waitFor(() => expect(lastListParams()).toMatchObject({ projeto_id: 10 }));
    // O Projeto fica em "Mais filtros": o botão sinaliza o filtro aplicado.
    const mais = screen.getByRole('button', { name: /^Mais filtros/ });
    expect(mais).toHaveAccessibleName('Mais filtros, 1 filtro aplicado');
    fireEvent.click(mais);
    expect(await screen.findByRole('button', { name: /^Projeto P1 — Projeto Um/ })).toBeInTheDocument();
  });

  it('busca única (cliente, Projeto e Contrato), situação e vigência que cruza o período vão à API; o resto fica em "Mais filtros"', async () => {
    renderPage();
    await screen.findByRole('table', { name: 'Lista de vínculos de clientes' });
    expect(screen.queryByLabelText('Buscar cliente')).not.toBeInTheDocument();
    fireEvent.change(screen.getByRole('searchbox', { name: 'Buscar vínculos' }), { target: { value: 'centro P1' } });
    await waitFor(() => expect(lastListParams()).toMatchObject({ busca: 'centro P1' }));
    expect(lastListParams()?.cliente).toBeUndefined();
    fireEvent.change(screen.getByLabelText('Status'), { target: { value: 'ENCERRADO' } });
    await waitFor(() => expect(lastListParams()).toMatchObject({ status: 'ENCERRADO' }));
    const mais = screen.getByRole('button', { name: /^Mais filtros/ });
    fireEvent.click(mais);
    const painel = screen.getByRole('group', { name: 'Mais filtros' });
    expect(within(painel).getByText('Escolher cliente')).toBeInTheDocument();
    expect(within(painel).getByRole('button', { name: /^Projeto/ })).toBeInTheDocument();
    expect(within(painel).getByRole('button', { name: /^Contrato/ })).toBeDisabled();
    fireEvent.change(screen.getByLabelText('De'), { target: { value: '2027-01-01' } });
    fireEvent.change(screen.getByLabelText('Até'), { target: { value: '2027-12-31' } });
    await waitFor(() => expect(lastListParams()).toMatchObject({ periodo_inicio: '2027-01-01', periodo_fim: '2027-12-31' }));
    expect(mais).toHaveAccessibleName('Mais filtros, 1 filtro aplicado');
    expect(vinculosClientesService.opcoesProjetos).toHaveBeenCalledWith(undefined, true); // o filtro oferece todos os Projetos permitidos

    fireEvent.click(screen.getByRole('button', { name: 'Limpar todos os filtros' }));
    await waitFor(() => expect(lastListParams()).toMatchObject({ busca: undefined, status: undefined, periodo_inicio: undefined, periodo_fim: undefined }));
    expect(screen.getByRole('searchbox', { name: 'Buscar vínculos' })).toHaveValue('');
    expect(mais).toHaveAccessibleName('Mais filtros');
  });

  it('vazio com filtro oferece "Limpar filtros"; sem empresa ativa, a mensagem', async () => {
    vi.mocked(vinculosClientesService.list).mockResolvedValue(lista([]));
    renderPage();
    fireEvent.change(await screen.findByLabelText('Status'), { target: { value: 'ATIVO' } });
    expect(await screen.findByText('Nenhum vínculo encontrado para os filtros aplicados.')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Limpar filtros' }));
    expect(screen.getByLabelText('Status')).toHaveValue('');
  });

  it('sem empresa ativa não consulta', () => {
    auth.value = { activeBU: null, permissions: PERMISSOES };
    renderPage();
    expect(screen.getByText('Nenhuma empresa ativa')).toBeInTheDocument();
    expect(vinculosClientesService.list).not.toHaveBeenCalled();
  });
});

describe('Vínculos de Clientes - Cadastro (CLI-04)', () => {
  it('mostra todos os erros de uma vez e a Vigência Final anterior à Inicial no campo', async () => {
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Novo vínculo' }));
    const dialog = await screen.findByRole('dialog', { name: 'Novo vínculo' });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar' }));
    expect((await within(dialog).findAllByText('O campo Cliente é obrigatório.')).length).toBeGreaterThan(0);
    expect(within(dialog).getAllByText('O campo Projeto é obrigatório.').length).toBeGreaterThan(0);
    expect(within(dialog).getAllByText('O campo Vigência Inicial é obrigatório.').length).toBeGreaterThan(0);
    expect(within(dialog).getByRole('alert')).toHaveTextContent('3 campos precisam de atenção');

    fireEvent.change(within(dialog).getByLabelText('Vigência Inicial'), { target: { value: '2027-03-01' } });
    fireEvent.change(within(dialog).getByLabelText(/^Vigência Final/), { target: { value: '2027-02-28' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar' }));
    expect((await within(dialog).findAllByText('A Vigência Final deve ser igual ou posterior à Vigência Inicial.')).length).toBeGreaterThan(0);
    expect(vinculosClientesService.create).not.toHaveBeenCalled();
  });

  it('pelo atalho do cliente o formulário já vem com ele; o Contrato aparece depois do Projeto; grava como Ativo e avisa', async () => {
    renderPage('/vinculos-clientes?cliente_id=7&action=new');
    const dialog = await screen.findByRole('dialog', { name: 'Novo vínculo' });
    await within(dialog).findByText(CLIENTE_OPCAO.label);
    expect(vinculosClientesService.opcoesClientes).toHaveBeenCalledWith({ id: 7 }); // só os Ativos aparecem para escolha

    fireEvent.click(within(dialog).getByRole('button', { name: /^Projeto/ }));
    fireEvent.click(await screen.findByRole('option', { name: 'P1 — Projeto Um' }));
    await waitFor(() => expect(vinculosClientesService.opcoesContratos).toHaveBeenCalledWith(10));
    fireEvent.click(within(dialog).getByRole('button', { name: /^Contrato/ }));
    fireEvent.click(await screen.findByRole('option', { name: 'CT-B' }));
    fireEvent.change(within(dialog).getByLabelText('Vigência Inicial'), { target: { value: '2027-01-01' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar' }));

    await waitFor(() => expect(vinculosClientesService.create).toHaveBeenCalledWith({
      cliente_id: 7, projeto_id: 10, contrato_id: 21, vigencia_inicial: '2027-01-01', vigencia_final: null, justificativa: null,
    }));
    expect(await screen.findByText('Vínculo de Cliente criado com sucesso.')).toBeInTheDocument();
  });

  it('a duplicidade e os erros de campo do servidor aparecem no formulário', async () => {
    vi.mocked(vinculosClientesService.create).mockRejectedValue(erroApi(409, 'VINCULO_CLIENTE_DUPLICADO',
      'Já existe vínculo deste Cliente com o mesmo Projeto e Contrato na vigência informada.'));
    renderPage('/vinculos-clientes?cliente_id=7&action=new');
    const dialog = await screen.findByRole('dialog', { name: 'Novo vínculo' });
    await within(dialog).findByText(CLIENTE_OPCAO.label);
    fireEvent.click(within(dialog).getByRole('button', { name: /^Projeto/ }));
    fireEvent.click(await screen.findByRole('option', { name: 'P1 — Projeto Um' }));
    fireEvent.change(within(dialog).getByLabelText('Vigência Inicial'), { target: { value: '2027-06-01' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar' }));
    expect(await within(dialog).findByText('Já existe vínculo deste Cliente com o mesmo Projeto e Contrato na vigência informada.')).toBeInTheDocument();
  });

  it('sem a ação incluir, "Novo vínculo" não aparece', async () => {
    auth.value = { activeBU: ACTIVE_BU, permissions: [{ ...PERMISSOES[0], can_create: false }] };
    renderPage('/vinculos-clientes?action=new');
    await screen.findByRole('table', { name: 'Lista de vínculos de clientes' });
    expect(screen.queryByRole('button', { name: 'Novo vínculo' })).not.toBeInTheDocument();
    expect(screen.queryByRole('dialog', { name: 'Novo vínculo' })).not.toBeInTheDocument();
  });
});

describe('Vínculos de Clientes - Detalhe e edição (CLI-04)', () => {
  it('a linha abre o detalhe com os campos e o histórico; o Encerrado é somente leitura', async () => {
    renderPage();
    fireEvent.click(await screen.findByRole('row', { name: 'Abrir vínculo de Mercado Alfa com o Projeto P1' }));
    const drawer = await screen.findByRole('dialog', { name: 'Mercado Alfa (Filial Centro)' });
    expect(await within(drawer).findByText('000244/04')).toBeInTheDocument();
    expect(within(drawer).getByText('Indeterminada')).toBeInTheDocument();
    expect(within(drawer).getByText(/Histórico de alterações/i)).toBeInTheDocument();
    expect(within(drawer).getByRole('button', { name: 'Editar' })).toBeInTheDocument();
    expect(within(drawer).getByRole('button', { name: 'Encerrar' })).toBeInTheDocument();
  });

  it('vínculo Encerrado: aviso de somente leitura, sem Editar nem Encerrar', async () => {
    vi.mocked(vinculosClientesService.getById).mockResolvedValue(ok({ ...DETALHE, status: 'ENCERRADO', somente_leitura: true, vigencia_final: '2027-06-30',
      justificativa: 'Fim do atendimento' }));
    renderPage();
    fireEvent.click(await screen.findByRole('row', { name: 'Abrir vínculo de Mercado Alfa com o Projeto P1' }));
    const drawer = await screen.findByRole('dialog', { name: 'Mercado Alfa (Filial Centro)' });
    expect(await within(drawer).findByText('Vínculo encerrado é somente leitura.')).toBeInTheDocument();
    expect(within(drawer).getByText('Fim do atendimento')).toBeInTheDocument();
    expect(within(drawer).queryByRole('button', { name: 'Editar' })).not.toBeInTheDocument();
    expect(within(drawer).queryByRole('button', { name: 'Encerrar' })).not.toBeInTheDocument();
  });

  it('a edição não troca Cliente nem Projeto, manda a versão e a recusa "ciclo sem vínculo" lista os ciclos', async () => {
    vi.mocked(vinculosClientesService.update).mockRejectedValueOnce(erroApi(409, 'VINCULO_CLIENTE_SEM_COBERTURA',
      'O vínculo não pode ser alterado: os ciclos BI-2027-000001 ficariam sem vínculo. Encerre os ciclos ou crie outro vínculo antes.',
      [{ code: 'CICLO_SEM_VINCULO', ciclo_id: 1, ciclo_codigo: 'BI-2027-000001', status: 'ATIVO', projeto_id: 10, contrato_id: 20 }]));
    renderPage();
    fireEvent.click(await screen.findByRole('row', { name: 'Abrir vínculo de Mercado Alfa com o Projeto P1' }));
    const drawer = await screen.findByRole('dialog', { name: 'Mercado Alfa (Filial Centro)' });
    fireEvent.click(await within(drawer).findByRole('button', { name: 'Editar' }));
    const dialog = await screen.findByRole('dialog', { name: 'Editar vínculo' });
    expect(within(dialog).queryByRole('button', { name: /^Cliente/ })).not.toBeInTheDocument(); // Cliente e Projeto só para leitura
    expect(within(dialog).queryByRole('button', { name: /^Projeto/ })).not.toBeInTheDocument();
    expect(within(dialog).getByText('Projeto Um')).toBeInTheDocument();
    await waitFor(() => expect(vinculosClientesService.opcoesContratos).toHaveBeenCalledWith(10));

    fireEvent.click(within(dialog).getByRole('button', { name: /^Contrato/ }));
    fireEvent.click(await screen.findByRole('option', { name: 'CT-B' }));
    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar' }));
    await waitFor(() => expect(vinculosClientesService.update).toHaveBeenCalledWith(1, {
      contrato_id: 21, vigencia_inicial: '2027-01-01', vigencia_final: null, version: 2,
    }));
    expect(await within(dialog).findByText(/O vínculo não pode ser alterado: os ciclos BI-2027-000001 ficariam sem vínculo/)).toBeInTheDocument();
    expect(within(await within(dialog).findByTestId('vinculo-ciclos-sem-cobertura')).getByText('BI-2027-000001')).toBeInTheDocument();
  });
});

describe('Vínculos de Clientes - Encerramento (CLI-05)', () => {
  async function abrirEncerramento() {
    renderPage();
    fireEvent.click(await screen.findByRole('row', { name: 'Abrir vínculo de Mercado Alfa com o Projeto P1' }));
    const drawer = await screen.findByRole('dialog', { name: 'Mercado Alfa (Filial Centro)' });
    fireEvent.click(await within(drawer).findByRole('button', { name: 'Encerrar' }));
    return screen.findByRole('dialog', { name: 'Encerrar vínculo' });
  }

  it('pede a data e a justificativa, confirma chamando a API e avisa', async () => {
    const dialog = await abrirEncerramento();
    expect(within(dialog).getByText(/Não há exclusão/)).toBeInTheDocument();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Encerrar vínculo' }));
    expect(await within(dialog).findByText('Informe a data de encerramento.')).toBeInTheDocument();
    expect(within(dialog).getByText('Informe a justificativa.')).toBeInTheDocument();
    expect(vinculosClientesService.encerrar).not.toHaveBeenCalled();

    fireEvent.change(within(dialog).getByLabelText('Data de encerramento'), { target: { value: '2027-06-30' } });
    fireEvent.change(within(dialog).getByLabelText('Justificativa'), { target: { value: 'Fim do atendimento' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Encerrar vínculo' }));
    await waitFor(() => expect(vinculosClientesService.encerrar).toHaveBeenCalledWith(1, {
      data_encerramento: '2027-06-30', justificativa: 'Fim do atendimento', version: 2,
    }));
    expect(await screen.findByText('Vínculo de Cliente encerrado com sucesso.')).toBeInTheDocument();
  });

  it('a recusa por ciclo sem vínculo mostra a mensagem e lista os ciclos; a data fora da vigência vai ao campo', async () => {
    vi.mocked(vinculosClientesService.encerrar)
      .mockRejectedValueOnce(erroApi(400, 'VALIDATION_ERROR', 'A data de encerramento deve ser igual ou posterior à Vigência Inicial (01/01/2027).',
        [{ field: 'data_encerramento', message: 'A data de encerramento deve ser igual ou posterior à Vigência Inicial (01/01/2027).' }]))
      .mockRejectedValueOnce(erroApi(409, 'VINCULO_CLIENTE_SEM_COBERTURA',
        'O vínculo não pode ser encerrado: os ciclos BI-2027-000001 ficariam sem vínculo. Encerre os ciclos ou crie outro vínculo antes.',
        [{ code: 'CICLO_SEM_VINCULO', ciclo_id: 1, ciclo_codigo: 'BI-2027-000001', status: 'PENDENTE', projeto_id: 10, contrato_id: null }]));
    const dialog = await abrirEncerramento();
    fireEvent.change(within(dialog).getByLabelText('Data de encerramento'), { target: { value: '2026-12-31' } });
    fireEvent.change(within(dialog).getByLabelText('Justificativa'), { target: { value: 'Fim' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Encerrar vínculo' }));
    expect((await within(dialog).findAllByText('A data de encerramento deve ser igual ou posterior à Vigência Inicial (01/01/2027).')).length)
      .toBeGreaterThan(0);
    expect(within(dialog).getByLabelText('Data de encerramento')).toHaveAttribute('aria-invalid', 'true');

    fireEvent.change(within(dialog).getByLabelText('Data de encerramento'), { target: { value: '2027-06-30' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Encerrar vínculo' }));
    expect(await within(dialog).findByText(/O vínculo não pode ser encerrado: os ciclos BI-2027-000001 ficariam sem vínculo/)).toBeInTheDocument();
    expect(within(await within(dialog).findByTestId('vinculo-ciclos-sem-cobertura')).getByText('BI-2027-000001')).toBeInTheDocument();
  });

  it('sem a ação alterar, o detalhe não oferece Editar nem Encerrar', async () => {
    auth.value = { activeBU: ACTIVE_BU, permissions: [{ ...PERMISSOES[0], can_update: false }] };
    renderPage();
    fireEvent.click(await screen.findByRole('row', { name: 'Abrir vínculo de Mercado Alfa com o Projeto P1' }));
    const drawer = await screen.findByRole('dialog', { name: 'Mercado Alfa (Filial Centro)' });
    await within(drawer).findByText('000244/04');
    expect(within(drawer).queryByRole('button', { name: 'Editar' })).not.toBeInTheDocument();
    expect(within(drawer).queryByRole('button', { name: 'Encerrar' })).not.toBeInTheDocument();
  });
});

describe('Vínculos de Clientes - Projeto ativo (AJ-CLI-01)', () => {
  it('com Projeto ativo, o vínculo novo nasce nele (o campo fica fixo) e grava com ele', async () => {
    auth.value = { ...auth.value, activeProject: { id: 10, codigo: 'P1', nome: 'Projeto Um', label: 'P1 - Projeto Um' } };
    renderPage('/vinculos-clientes?cliente_id=7&action=new');
    const dialog = await screen.findByRole('dialog', { name: 'Novo vínculo' });
    await within(dialog).findByText(CLIENTE_OPCAO.label);
    const projeto = within(dialog).getByRole('button', { name: /^Projeto/ });
    expect(projeto).toBeDisabled();
    await waitFor(() => expect(projeto).toHaveTextContent('P1 — Projeto Um'));
    await waitFor(() => expect(vinculosClientesService.opcoesContratos).toHaveBeenCalledWith(10)); // o Contrato já vem do Projeto ativo
    fireEvent.change(within(dialog).getByLabelText('Vigência Inicial'), { target: { value: '2027-01-01' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar' }));
    await waitFor(() => expect(vinculosClientesService.create).toHaveBeenCalledWith(expect.objectContaining({ cliente_id: 7, projeto_id: 10 })));
  });
});
