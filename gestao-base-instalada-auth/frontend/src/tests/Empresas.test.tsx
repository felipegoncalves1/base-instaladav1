/**
 * Bloco B01 — tela "Empresas" (Administração Global): só do administrador global; lista com filtros (EMP-04), cadastro com as validações e a
 * recarga da lista de empresas do contexto (EMP-01), edição com o código e o CNPJ travados (EMP-02), situação com justificativa e só as ações
 * possíveis (EMP-03) e a conversão das Business Units (EMP-05).
 */
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { Empresas } from '../pages/Empresas';

const refreshProfile = vi.fn().mockResolvedValue(undefined);
let mockAuth: Record<string, unknown> = { isGlobalAdmin: true, refreshProfile, permissions: [] };
vi.mock('../context/AuthContext', () => ({ useAuth: () => mockAuth }));

const ATIVA = {
  id: 1, code: 'EMP01', name: 'Empresa Um', razao_social: 'Empresa Um Ltda', cnpj: '11222333000181',
  data_inicio_vigencia: '2026-06-01T03:00:00.000Z', data_fim_vigencia: null, status: 'ATIVA',
};
const BLOQUEADA = { ...ATIVA, id: 2, code: 'EMP02', name: 'Empresa Dois', cnpj: null, razao_social: null, status: 'BLOQUEADA' };
const DETALHE = {
  ...ATIVA, descricao: null, administrador_user_id: null, administrador_nome: null, created_at: '2026-06-01T12:00:00.000Z',
  updated_at: '2026-06-01T12:00:00.000Z', version: 0, codigo_editavel: false, cnpj_editavel: false, acoes_situacao: ['BLOQUEAR', 'INATIVAR', 'ENCERRAR'],
};

vi.mock('../services/empresasService', async importOriginal => {
  const original = await importOriginal<typeof import('../services/empresasService')>();
  return {
    ...original,
    empresasService: {
      list: vi.fn(),
      getById: vi.fn(),
      create: vi.fn(),
      update: vi.fn(),
      alterarSituacao: vi.fn(),
      relatorioCodigo: vi.fn(),
      relatorioPendencias: vi.fn(),
      converter: vi.fn(),
      buscarUsuarios: vi.fn().mockResolvedValue([]),
    },
  };
});
vi.mock('../services/historyService', () => ({ historyService: { get: vi.fn().mockResolvedValue({ data: { data: [] } }) } }));

import { empresasService } from '../services/empresasService';

const ok = (data: unknown) => Promise.resolve({ data: { success: true, data } });

function renderPage() {
  return render(<MemoryRouter><Empresas /></MemoryRouter>);
}

beforeEach(() => {
  vi.clearAllMocks();
  mockAuth = { isGlobalAdmin: true, refreshProfile, permissions: [] };
  vi.mocked(empresasService.list).mockImplementation(() => ok({ data: [ATIVA, BLOQUEADA], total: 2, page: 1, pageSize: 15 }) as never);
  vi.mocked(empresasService.getById).mockImplementation(() => ok(DETALHE) as never);
  vi.mocked(empresasService.relatorioCodigo).mockImplementation(() => ok({ conversao_executada: false, conversao_executada_em: null, itens: [] }) as never);
  vi.mocked(empresasService.relatorioPendencias).mockImplementation(() => ok([]) as never);
});

describe('Empresas — acesso', () => {
  it('quem não é administrador global vê o aviso e a lista não é consultada', () => {
    mockAuth = { isGlobalAdmin: false, refreshProfile, permissions: [] };
    renderPage();
    expect(screen.getByText('Acesso restrito ao administrador global.')).toBeInTheDocument();
    expect(empresasService.list).not.toHaveBeenCalled();
  });
});

describe('Empresas — lista (EMP-04)', () => {
  it('mostra código, nome, CNPJ com máscara e a situação', async () => {
    renderPage();
    expect(screen.getByRole('heading', { level: 1, name: 'Empresas' })).toBeInTheDocument();
    const table = await screen.findByRole('table', { name: 'Lista de empresas' });
    await waitFor(() => expect(within(table).getByText('EMP01')).toBeInTheDocument());
    expect(within(table).getByText('11.222.333/0001-81')).toBeInTheDocument();
    expect(within(table).getByText('Bloqueada')).toBeInTheDocument();
    expect(within(table).getAllByText('01/06/2026 – indeterminada')).toHaveLength(2);
  });

  it('as colunas ordenáveis ordenam no servidor (campo e direção) e marcam o aria-sort', async () => {
    renderPage();
    const table = await screen.findByRole('table', { name: 'Lista de empresas' });
    await within(table).findByText('EMP01');
    const nome = within(table).getByRole('columnheader', { name: /Nome/ });
    expect(nome).toHaveAttribute('aria-sort', 'ascending'); // padrão: nome crescente

    fireEvent.click(within(nome).getByRole('button', { name: 'Nome' }));
    await waitFor(() => expect(empresasService.list).toHaveBeenLastCalledWith(expect.objectContaining({ sort: 'name', order: 'desc', page: 1 })));
    expect(within(table).getByRole('columnheader', { name: /Nome/ })).toHaveAttribute('aria-sort', 'descending');

    fireEvent.click(within(within(table).getByRole('columnheader', { name: /Código/ })).getByRole('button', { name: 'Código' }));
    await waitFor(() => expect(empresasService.list).toHaveBeenLastCalledWith(expect.objectContaining({ sort: 'code', order: 'asc' })));
    for (const coluna of ['Razão Social', 'CNPJ', 'Vigência', 'Situação']) {
      expect(within(table).getByRole('columnheader', { name: new RegExp(coluna) })).toHaveAttribute('aria-sort');
    }
  });

  it('a busca por código ou nome vai para a API', async () => {
    renderPage();
    await screen.findByText('EMP01');
    fireEvent.change(screen.getByLabelText('Buscar por código ou nome'), { target: { value: 'emp' } });
    await waitFor(() => expect(empresasService.list).toHaveBeenLastCalledWith(expect.objectContaining({ search: 'emp', page: 1 })));
  });
});

describe('Empresas — cadastro (EMP-01)', () => {
  it('valida os obrigatórios e cadastra com o código em maiúsculas, o CNPJ sem máscara e recarrega o contexto', async () => {
    vi.mocked(empresasService.create).mockImplementation(() => ok({ ...DETALHE, id: 7, code: 'EMP07' }) as never);
    renderPage();
    fireEvent.click(screen.getByRole('button', { name: 'Nova empresa' }));
    const drawer = await screen.findByRole('dialog', { name: 'Nova empresa' });
    fireEvent.click(within(drawer).getByRole('button', { name: 'Cadastrar empresa' }));
    expect((await within(drawer).findAllByText('O campo Código da Empresa é obrigatório.')).length).toBeGreaterThan(0);
    expect(within(drawer).getAllByText('O campo CNPJ é obrigatório.').length).toBeGreaterThan(0);
    expect(empresasService.create).not.toHaveBeenCalled();

    fireEvent.change(within(drawer).getByLabelText(/Código da Empresa/), { target: { value: 'emp07' } });
    fireEvent.change(within(drawer).getByLabelText(/Nome da Empresa/), { target: { value: 'Empresa Sete' } });
    fireEvent.change(within(drawer).getByLabelText(/Razão Social/), { target: { value: 'Empresa Sete Ltda' } });
    fireEvent.change(within(drawer).getByLabelText(/^CNPJ/), { target: { value: '12abc34501de35' } });
    fireEvent.change(within(drawer).getByLabelText(/Data de Início de Vigência/), { target: { value: '2026-07-01' } });
    fireEvent.click(within(drawer).getByRole('button', { name: 'Cadastrar empresa' }));

    await waitFor(() => expect(empresasService.create).toHaveBeenCalledWith(expect.objectContaining({
      code: 'EMP07', name: 'Empresa Sete', razao_social: 'Empresa Sete Ltda', cnpj: '12ABC34501DE35', data_inicio_vigencia: '2026-07-01',
      data_fim_vigencia: null, administrador_user_id: null,
    })));
    await waitFor(() => expect(refreshProfile).toHaveBeenCalled());
  });

  it('fim da vigência antes do início é recusado na tela', async () => {
    renderPage();
    fireEvent.click(screen.getByRole('button', { name: 'Nova empresa' }));
    const drawer = await screen.findByRole('dialog', { name: 'Nova empresa' });
    fireEvent.change(within(drawer).getByLabelText(/Data de Início de Vigência/), { target: { value: '2026-07-01' } });
    fireEvent.change(within(drawer).getByLabelText(/Data de Fim de Vigência/), { target: { value: '2026-06-30' } });
    fireEvent.click(within(drawer).getByRole('button', { name: 'Cadastrar empresa' }));
    expect((await within(drawer).findAllByText('A data de fim de vigência deve ser maior ou igual à data de início.')).length).toBeGreaterThan(0);
  });
});

describe('Empresas — detalhe, edição e situação (EMP-02, EMP-03)', () => {
  it('na edição, o código com registros vinculados e o CNPJ gravado ficam bloqueados', async () => {
    renderPage();
    fireEvent.click((await screen.findAllByRole('button', { name: 'Abrir empresa Empresa Um' }))[0]);
    const detalhe = await screen.findByRole('dialog', { name: 'Empresa EMP01' });
    fireEvent.click(await within(detalhe).findByRole('button', { name: 'Editar' }));
    const form = await screen.findByRole('dialog', { name: 'Editar empresa EMP01' });
    expect(within(form).getByLabelText(/Código da Empresa/)).toBeDisabled();
    expect(within(form).getByText('O código não pode ser alterado: já existem registros vinculados.')).toBeInTheDocument();
    expect(within(form).getByLabelText(/^CNPJ/)).toBeDisabled();
  });

  it('"Alterar situação" mostra só as ações possíveis e exige a justificativa', async () => {
    vi.mocked(empresasService.alterarSituacao).mockImplementation(() => ok({ ...DETALHE, status: 'BLOQUEADA', acoes_situacao: ['INATIVAR', 'REATIVAR', 'ENCERRAR'] }) as never);
    renderPage();
    fireEvent.click((await screen.findAllByRole('button', { name: 'Abrir empresa Empresa Um' }))[0]);
    const detalhe = await screen.findByRole('dialog', { name: 'Empresa EMP01' });
    fireEvent.click(await within(detalhe).findByRole('button', { name: 'Alterar situação' }));
    const modal = await screen.findByRole('dialog', { name: 'Alterar situação' });
    expect(within(modal).getByLabelText(/Bloquear/)).toBeInTheDocument();
    expect(within(modal).queryByLabelText(/Reativar/)).not.toBeInTheDocument();

    fireEvent.click(within(modal).getByRole('button', { name: 'Bloquear' }));
    expect((await within(modal).findAllByText('Informe a justificativa.')).length).toBeGreaterThan(0);
    expect(empresasService.alterarSituacao).not.toHaveBeenCalled();

    fireEvent.change(within(modal).getByLabelText(/Justificativa/), { target: { value: 'Inadimplência' } });
    fireEvent.click(within(modal).getByRole('button', { name: 'Bloquear' }));
    await waitFor(() => expect(empresasService.alterarSituacao).toHaveBeenCalledWith(1, 'BLOQUEAR', 'Inadimplência'));
  });

  it('o encerramento avisa que é irreversível', async () => {
    renderPage();
    fireEvent.click((await screen.findAllByRole('button', { name: 'Abrir empresa Empresa Um' }))[0]);
    const detalhe = await screen.findByRole('dialog', { name: 'Empresa EMP01' });
    fireEvent.click(await within(detalhe).findByRole('button', { name: 'Alterar situação' }));
    const modal = await screen.findByRole('dialog', { name: 'Alterar situação' });
    fireEvent.click(within(modal).getByLabelText(/Encerrar/));
    expect(await within(modal).findByText('O encerramento é irreversível: a empresa fica somente leitura.')).toBeInTheDocument();
  });
});

describe('Empresas — conversão das Business Units (EMP-05)', () => {
  it('com código no relatório, a conversão não é oferecida e o código aparece com o motivo', async () => {
    vi.mocked(empresasService.relatorioCodigo).mockImplementation(() => ok({
      conversao_executada: false, conversao_executada_em: null,
      itens: [{ id: 9, code: 'EMP-03', name: 'Três', motivos: ['FORMATO'], descricao_motivos: ['Código com caractere não alfanumérico'] }],
    }) as never);
    vi.mocked(empresasService.relatorioPendencias).mockImplementation(() => ok([{ id: 9, code: 'EMP-03', name: 'Três', status: 'ATIVA', pendencias: ['CNPJ não informado'] }]) as never);
    renderPage();
    fireEvent.mouseDown(screen.getByRole('tab', { name: 'Conversão das Business Units' }));
    fireEvent.click(screen.getByRole('tab', { name: 'Conversão das Business Units' }));
    expect(await screen.findByText('Código com caractere não alfanumérico')).toBeInTheDocument();
    expect(screen.getByText('CNPJ não informado')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Executar conversão' })).not.toBeInTheDocument();
  });

  it('com o relatório vazio, executa a conversão depois da confirmação', async () => {
    vi.mocked(empresasService.converter).mockImplementation(() => ok({ empresas_convertidas: 3, executada_em: '2026-11-30T10:00:00' }) as never);
    renderPage();
    fireEvent.mouseDown(screen.getByRole('tab', { name: 'Conversão das Business Units' }));
    fireEvent.click(screen.getByRole('tab', { name: 'Conversão das Business Units' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Executar conversão' }));
    const confirm = await screen.findByRole('alertdialog');
    fireEvent.click(within(confirm).getByRole('button', { name: 'Executar conversão' }));
    await waitFor(() => expect(empresasService.converter).toHaveBeenCalled());
  });
});
