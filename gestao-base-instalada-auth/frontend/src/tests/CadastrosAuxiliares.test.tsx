import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { MemoryRouter, Routes, Route } from 'react-router-dom';
import { CadastrosAuxiliares } from '../pages/CadastrosAuxiliares';
import { AppToaster } from '../components/ui/Toast';

// Catálogo de Equipamentos (bloco B05 — CAT-01 a CAT-05): lista, inclusão com "Replicar também para", edição com "Empresas com este
// cadastro" e histórico, inativação/reativação com justificativa (sem exclusão), réplica, Modelo com as travas e o relatório de verificação.

// ─── mocks ────────────────────────────────────────────────────────────────────

const FULL_PERMS = [
  { module_name: 'fabricantes', can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'tecnologias', can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'tipos_ativo', can_read: true, can_create: true, can_update: true, can_delete: true },
  { module_name: 'modelos_ativo', can_read: true, can_create: true, can_update: true, can_delete: true },
];
const TEST_BU = { business_unit_id: 1, business_unit_name: 'Empresa Teste', business_unit_code: 'TST', role_id: 1, role_name: 'Administrador' };
const authState = vi.hoisted(() => ({ value: null as any }));

vi.mock('../context/AuthContext', () => ({
  useAuth: () => authState.value,
}));

vi.mock('../services/historyService', () => ({
  historyService: { get: vi.fn().mockResolvedValue({ data: { data: [] } }) },
}));

const { NOKIA, ANTIGA, simpleMock } = vi.hoisted(() => {
  const NOKIA = { id: 1, business_unit_id: 1, nome: 'Nokia', status: 'ATIVO', created_at: '2026-01-01T00:00:00Z', updated_at: '2026-01-01T00:00:00Z' };
  const ANTIGA = { id: 2, business_unit_id: 1, nome: 'Antiga', status: 'INATIVO', created_at: '2026-01-01T00:00:00Z', updated_at: '2026-01-01T00:00:00Z' };
  const simpleMock = () => ({
    list: vi.fn().mockResolvedValue({ data: { success: true, data: { data: [], total: 0, page: 1, pageSize: 10 } } }),
    getById: vi.fn(),
    create: vi.fn().mockResolvedValue({ data: { success: true, data: { id: 9 } } }),
    update: vi.fn().mockResolvedValue({ data: { success: true, data: NOKIA } }),
    inativar: vi.fn().mockResolvedValue({ data: { success: true, data: { ...NOKIA, status: 'INATIVO' } } }),
    reativar: vi.fn().mockResolvedValue({ data: { success: true, data: { ...ANTIGA, status: 'ATIVO' } } }),
    empresas: vi.fn().mockResolvedValue({ data: { success: true, data: [] } }),
    destinos: vi.fn().mockResolvedValue({ data: { success: true, data: [] } }),
    destinosPorNome: vi.fn().mockResolvedValue({ data: { success: true, data: [] } }),
    replicar: vi.fn().mockResolvedValue({ data: { success: true, data: [] } }),
  });
  return { NOKIA, ANTIGA, simpleMock };
});

vi.mock('../services/cadastrosService', () => ({
  fabricantesService: simpleMock(),
  tecnologiasService: simpleMock(),
  tiposAtivoService: simpleMock(),
  modelosAtivoService: {
    list: vi.fn().mockResolvedValue({ data: { success: true, data: { data: [], total: 0, page: 1, pageSize: 10 } } }),
    getById: vi.fn(),
    create: vi.fn().mockResolvedValue({ data: { success: true, data: { id: 10 } } }),
    update: vi.fn().mockResolvedValue({ data: { success: true } }),
    inativar: vi.fn(),
    reativar: vi.fn(),
    previaReplica: vi.fn().mockResolvedValue({ data: { success: true, data: [] } }),
    replicar: vi.fn().mockResolvedValue({ data: { success: true, data: [] } }),
    relatorioConversao: vi.fn(),
  },
}));

import { fabricantesService, modelosAtivoService } from '../services/cadastrosService';

// ─── helpers ─────────────────────────────────────────────────────────────────

function renderPage(tab = 'fabricantes') {
  return render(
    <MemoryRouter initialEntries={[`/cadastros/${tab}`]}>
      <AppToaster />
      <Routes>
        <Route path="/cadastros/:tab" element={<CadastrosAuxiliares />} />
      </Routes>
    </MemoryRouter>
  );
}

const listResult = (data: unknown[]) => ({ data: { success: true, data: { data, total: data.length, page: 1, pageSize: 10 } } });

beforeEach(() => {
  vi.clearAllMocks();
  authState.value = { activeBU: TEST_BU, permissions: FULL_PERMS };
  vi.mocked(fabricantesService.list).mockResolvedValue(listResult([NOKIA, ANTIGA]) as any);
});

// ─── Fabricantes (CAT-01) ─────────────────────────────────────────────────────

describe('Catálogo de Equipamentos - Fabricantes', () => {
  it('renderiza a aba Fabricantes e lista registros', async () => {
    renderPage('fabricantes');

    expect(screen.getByRole('heading', { level: 1, name: 'Catálogo de Equipamentos' })).toBeInTheDocument();
    expect(screen.getByRole('tab', { name: 'Fabricantes' })).toHaveAttribute('aria-selected', 'true');
    expect(await screen.findByText('Nokia')).toBeInTheDocument();
  });

  it('botão Novo fabricante aparece quando can_create é true (único primário, com o objeto)', async () => {
    renderPage('fabricantes');
    expect(await screen.findByRole('button', { name: 'Novo fabricante' })).toBeInTheDocument();
  });

  it('perfil só leitura: sem Novo, Editar, Inativar e Reativar; a réplica continua (a permissão é conferida em cada destino); colunas alinhadas', async () => {
    authState.value = {
      activeBU: TEST_BU,
      permissions: [{ module_name: 'fabricantes', can_read: true, can_create: false, can_update: false, can_delete: false }],
    };
    renderPage('fabricantes');
    await screen.findByText('Nokia');
    expect(screen.queryByRole('button', { name: /novo fabricante/i })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /^Editar fabricante/ })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /^Inativar fabricante/ })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /^Reativar fabricante/ })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Replicar fabricante Nokia' })).toBeInTheDocument();
    const headerCells = screen.getAllByRole('columnheader').length;
    expect(within(screen.getAllByRole('row')[1]).getAllByRole('cell')).toHaveLength(headerCells);
    // Abas sem permissão de leitura não aparecem
    expect(screen.queryByRole('tab', { name: 'Tecnologias de Equipamento' })).not.toBeInTheDocument();
  });

  it('mostra mensagem quando não há empresa ativa', () => {
    authState.value = { activeBU: null, permissions: [] };
    renderPage('fabricantes');
    expect(screen.getByText('Nenhuma empresa ativa')).toBeInTheDocument();
    expect(fabricantesService.list).not.toHaveBeenCalled();
  });

  it('chama a API de criação ao submeter o formulário', async () => {
    renderPage('fabricantes');
    fireEvent.click(await screen.findByRole('button', { name: 'Novo fabricante' }));

    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByRole('heading', { name: 'Novo fabricante' })).toBeInTheDocument();
    fireEvent.change(within(dialog).getByPlaceholderText(/nome do fabricante/i), { target: { value: '  NovoFabricante ' } });
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));

    await waitFor(() => expect(fabricantesService.create).toHaveBeenCalledWith({ nome: 'NovoFabricante', codigo_terceiros: undefined }));
    expect(await screen.findByText('Fabricante criado com sucesso.')).toBeInTheDocument();
  });

  it('valida o nome junto ao campo (obrigatório e até 120), sem chamar a API', async () => {
    renderPage('fabricantes');
    fireEvent.click(await screen.findByRole('button', { name: 'Novo fabricante' }));
    const dialog = await screen.findByRole('dialog');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar' }));
    expect(await within(dialog).findByText('1 campo precisa de atenção')).toBeInTheDocument();
    await waitFor(() => expect(within(dialog).getByLabelText('Nome')).toHaveAttribute('aria-invalid', 'true'));
    expect(within(dialog).getAllByText('O campo Nome é obrigatório.').length).toBeGreaterThan(0);
    expect(fabricantesService.create).not.toHaveBeenCalled();
  });

  it('mostra o erro do servidor no campo (nome repetido pela forma normalizada)', async () => {
    vi.mocked(fabricantesService.create).mockRejectedValueOnce({
      response: { status: 400, data: { error: { code: 'VALIDATION_ERROR', message: 'Já existe fabricante cadastrado com este nome.',
        details: [{ field: 'nome', message: 'Já existe fabricante cadastrado com este nome.' }] } } },
    });
    renderPage('fabricantes');
    fireEvent.click(await screen.findByRole('button', { name: 'Novo fabricante' }));
    const dialog = await screen.findByRole('dialog');
    fireEvent.change(within(dialog).getByLabelText('Nome'), { target: { value: '  marca   x ' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar' }));
    expect((await within(dialog).findAllByText('Já existe fabricante cadastrado com este nome.')).length).toBeGreaterThan(0);
  });

  it('Inativar só no Ativo, com confirmação e justificativa obrigatória; sem exclusão', async () => {
    renderPage('fabricantes');
    await screen.findByText('Nokia');
    expect(screen.queryByRole('button', { name: /excluir/i })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Inativar fabricante Antiga' })).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Inativar fabricante Nokia' }));
    const dialog = await screen.findByRole('dialog', { name: 'Inativar fabricante' });
    expect(within(dialog).getByText(/sai das opções do Modelo e do Ativo/)).toBeInTheDocument();
    fireEvent.click(within(dialog).getByRole('button', { name: 'Inativar fabricante' }));
    expect((await within(dialog).findAllByText('Informe a justificativa.')).length).toBeGreaterThan(0);
    expect(fabricantesService.inativar).not.toHaveBeenCalled();

    fireEvent.change(within(dialog).getByLabelText('Justificativa'), { target: { value: ' Fora de linha ' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Inativar fabricante' }));
    await waitFor(() => expect(fabricantesService.inativar).toHaveBeenCalledWith(1, 'Fora de linha'));
    expect(await screen.findByText('Fabricante inativado com sucesso.')).toBeInTheDocument();
  });

  it('Reativar só no Inativo (permissão alterar) e a recusa do servidor aparece no formulário', async () => {
    vi.mocked(fabricantesService.reativar).mockRejectedValueOnce({
      response: { status: 400, data: { error: { code: 'VALIDATION_ERROR', message: 'Transição de situação não permitida para o fabricante.', details: [] } } },
    });
    renderPage('fabricantes');
    await screen.findByText('Antiga');
    expect(screen.queryByRole('button', { name: 'Reativar fabricante Nokia' })).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Reativar fabricante Antiga' }));
    const dialog = await screen.findByRole('dialog', { name: 'Reativar fabricante' });
    fireEvent.change(within(dialog).getByLabelText('Justificativa'), { target: { value: 'Voltou' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Reativar fabricante' }));
    expect(await within(dialog).findByText('Transição de situação não permitida para o fabricante.')).toBeInTheDocument();
  });

  it('exibe botão de editar quando can_update é true', async () => {
    renderPage('fabricantes');
    expect(await screen.findByRole('button', { name: 'Editar fabricante Nokia' })).toBeInTheDocument();
  });

  it('edição sem o campo Situação, com "Empresas com este cadastro" e o histórico', async () => {
    vi.mocked(fabricantesService.empresas).mockResolvedValueOnce({ data: { success: true, data: [{ business_unit_id: 2, codigo: 'BU2', nome: 'Empresa Beta' }] } } as any);
    renderPage('fabricantes');
    fireEvent.click(await screen.findByRole('button', { name: 'Editar fabricante Nokia' }));
    const dialog = await screen.findByRole('dialog', { name: 'Editar fabricante' });
    expect(within(dialog).getByText('Situação: Ativo')).toBeInTheDocument();
    expect(within(dialog).queryByLabelText('Situação')).not.toBeInTheDocument();
    expect(await within(dialog).findByText('BU2 - Empresa Beta')).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: /histórico de alterações/i })).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Inativar fabricante' })).toBeInTheDocument();

    fireEvent.change(within(dialog).getByLabelText('Nome'), { target: { value: 'Nokia Corp' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar' }));
    await waitFor(() => expect(fabricantesService.update).toHaveBeenCalledWith(1, { nome: 'Nokia Corp', codigo_terceiros: null }));
  });

  it('"Empresas com este cadastro" sem nenhuma outra empresa', async () => {
    renderPage('fabricantes');
    fireEvent.click(await screen.findByRole('button', { name: 'Editar fabricante Nokia' }));
    const dialog = await screen.findByRole('dialog', { name: 'Editar fabricante' });
    expect(await within(dialog).findByText('Nenhuma outra empresa tem este cadastro.')).toBeInTheDocument();
  });

  it('"Replicar também para" no cadastro: desabilitadas com o motivo, a escolhida vai junto e o resultado mostra a desmarcada', async () => {
    vi.mocked(fabricantesService.destinosPorNome).mockResolvedValue({
      data: { success: true, data: [
        { business_unit_id: 2, codigo: 'BU2', nome: 'Empresa Beta', habilitada: true, motivo: null },
        { business_unit_id: 3, codigo: 'BU3', nome: 'Empresa Gama', habilitada: false, motivo: '(já possui fabricante com este nome)' },
        { business_unit_id: 4, codigo: 'BU4', nome: 'Empresa Delta', habilitada: true, motivo: null },
      ] },
    } as any);
    vi.mocked(fabricantesService.create).mockResolvedValueOnce({
      data: { success: true, data: { id: 9, replica: [{ business_unit_id: 2, codigo: 'BU2', nome: 'Empresa Beta', resultado: 'criado', motivo: null, id: 50, criados: [] }] } },
    } as any);
    renderPage('fabricantes');
    fireEvent.click(await screen.findByRole('button', { name: 'Novo fabricante' }));
    const dialog = await screen.findByRole('dialog');
    fireEvent.change(within(dialog).getByLabelText('Nome'), { target: { value: 'Marca X' } });

    const grupo = await within(dialog).findByRole('group', { name: 'Replicar também para' });
    expect(within(grupo).getByLabelText('BU3 - Empresa Gama')).toBeDisabled();
    expect(within(grupo).getByText('(já possui fabricante com este nome)')).toBeInTheDocument();
    fireEvent.click(within(grupo).getByLabelText('BU2 - Empresa Beta'));
    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar' }));

    await waitFor(() => expect(fabricantesService.create).toHaveBeenCalledWith({ nome: 'Marca X', codigo_terceiros: undefined, replicar_para: [2] }));
    expect(fabricantesService.destinosPorNome).toHaveBeenCalledWith('Marca X');
    const resultado = await screen.findByRole('dialog', { name: 'Resultado da réplica' });
    expect(within(resultado).getByText('Criado')).toBeInTheDocument();
    expect(within(resultado).getByText('Não executado: desmarcado')).toBeInTheDocument();
    expect(within(resultado).getByText('BU4 - Empresa Delta')).toBeInTheDocument();
  });

  it('"Replicar" na lista: destinos com as desabilitadas, confirmação e o resultado por empresa', async () => {
    vi.mocked(fabricantesService.destinos).mockResolvedValueOnce({
      data: { success: true, data: [
        { business_unit_id: 2, codigo: 'BU2', nome: 'Empresa Beta', habilitada: true, motivo: null },
        { business_unit_id: 3, codigo: 'BU3', nome: 'Empresa Gama', habilitada: false, motivo: 'Empresa fora da sua administração.' },
      ] },
    } as any);
    vi.mocked(fabricantesService.replicar).mockResolvedValueOnce({
      data: { success: true, data: [{ business_unit_id: 2, codigo: 'BU2', nome: 'Empresa Beta', resultado: 'falha', motivo: 'Não foi possível gravar nesta empresa.', id: null, criados: [] }] },
    } as any);
    renderPage('fabricantes');
    fireEvent.click(await screen.findByRole('button', { name: 'Replicar fabricante Nokia' }));
    const dialog = await screen.findByRole('dialog', { name: 'Replicar fabricante' });
    expect(await within(dialog).findByLabelText('BU3 - Empresa Gama')).toBeDisabled();
    expect(within(dialog).getByText('Empresa fora da sua administração.')).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Replicar fabricante' })).toBeDisabled();
    fireEvent.click(within(dialog).getByLabelText('BU2 - Empresa Beta'));
    fireEvent.click(within(dialog).getByRole('button', { name: 'Replicar fabricante' }));

    await waitFor(() => expect(fabricantesService.replicar).toHaveBeenCalledWith(1, [2]));
    expect(await within(dialog).findByText('Falha: Não foi possível gravar nesta empresa.')).toBeInTheDocument();
    expect(fabricantesService.destinos).toHaveBeenCalledWith(1);
    expect(screen.queryByRole('button', { name: 'Replicar fabricante Antiga' })).not.toBeInTheDocument(); // só o Ativo é replicado
  });

  it('mostra a situação com rótulo e a data em dd/mm/aaaa', async () => {
    renderPage('fabricantes');
    await screen.findByText('Nokia');
    const table = screen.getByRole('table');
    expect(within(table).getByText('Ativo')).toBeInTheDocument();
    expect(within(table).getByText('Inativo')).toBeInTheDocument();
    expect(within(table).getAllByText('01/01/2026').length).toBeGreaterThan(0);
  });

  it('erro de carregamento mostra "Tentar novamente"', async () => {
    vi.mocked(fabricantesService.list).mockRejectedValueOnce({ response: { data: { error: 'Falha ao consultar' } } });
    renderPage('fabricantes');
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Não foi possível carregar fabricantes.');
    fireEvent.click(within(alert).getByRole('button', { name: 'Tentar novamente' }));
    expect(await screen.findByText('Nokia')).toBeInTheDocument();
  });
});

// ─── Modelos (CAT-02, CAT-04, CAT-05) ─────────────────────────────────────────

const MODELO = {
  id: 7, business_unit_id: 1, nome: 'Roteador X',
  fabricante_id: 2, fabricante_nome: 'Antiga', fabricante_codigo_terceiros: null, fabricante_status: 'INATIVO',
  tecnologia_id: 3, tecnologia_nome: '5G', tecnologia_codigo_terceiros: null, tecnologia_status: 'ATIVO',
  tipo_ativo_id: 4, tipo_ativo_nome: 'Switch', tipo_ativo_codigo_terceiros: null, tipo_ativo_status: 'ATIVO',
  part_number: 'RT-100', codigo_produto: 'PRD-10', descricao: null, status: 'ATIVO',
  created_at: '2026-01-01T00:00:00Z', updated_at: '2026-01-01T00:00:00Z',
};

describe('Catálogo de Equipamentos - Modelos', () => {
  it('renderiza a aba Modelos', async () => {
    renderPage('modelos-ativo');
    expect(screen.getByRole('tab', { name: 'Modelos' })).toHaveAttribute('aria-selected', 'true');
    expect(await screen.findByText('Nenhum registro encontrado.')).toBeInTheDocument();
  });

  it('padrão de filtros: busca e Situação à vista; Fabricante, Tecnologia e Tipo em "Mais filtros", com contador e "Limpar todos os filtros"', async () => {
    renderPage('modelos-ativo');
    await screen.findByText('Nenhum registro encontrado.');
    expect(screen.getByRole('searchbox', { name: 'Buscar modelos de ativo' })).toBeInTheDocument();
    expect(screen.getByRole('combobox', { name: 'Situação' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /^Fabricante/ })).not.toBeInTheDocument();

    const mais = screen.getByRole('button', { name: /^Mais filtros/ });
    fireEvent.click(mais);
    const painel = screen.getByRole('group', { name: 'Mais filtros' });
    for (const nome of [/^Fabricante/, /^Tecnologia/, /^Tipo de ativo/]) expect(within(painel).getByRole('button', { name: nome })).toBeInTheDocument();
    fireEvent.click(within(painel).getByRole('button', { name: /^Fabricante/ }));
    fireEvent.click(await screen.findByRole('option', { name: 'Nokia' }));
    await waitFor(() => expect(modelosAtivoService.list).toHaveBeenLastCalledWith(expect.objectContaining({ fabricante_id: 1 })));
    expect(mais).toHaveAccessibleName('Mais filtros, 1 filtro aplicado');

    fireEvent.change(screen.getByRole('searchbox', { name: 'Buscar modelos de ativo' }), { target: { value: 'roteador' } });
    await waitFor(() => expect(modelosAtivoService.list).toHaveBeenLastCalledWith(expect.objectContaining({ search: 'roteador', fabricante_id: 1 })));
    fireEvent.click(screen.getByRole('button', { name: 'Limpar todos os filtros' }));
    await waitFor(() => expect(modelosAtivoService.list).toHaveBeenLastCalledWith(expect.objectContaining({ search: undefined, fabricante_id: undefined })));
    expect(mais).toHaveAccessibleName('Mais filtros');
  });

  it('formulário exige Fabricante, Tecnologia de Equipamento e Tipo de Ativo', async () => {
    renderPage('modelos-ativo');
    fireEvent.click(await screen.findByRole('button', { name: 'Novo modelo de ativo' }));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByRole('heading', { name: 'Novo modelo de ativo' })).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: /^Fabricante/ })).toHaveAttribute('aria-required', 'true');
    expect(within(dialog).getByRole('button', { name: /^Tecnologia de Equipamento/ })).toHaveAttribute('aria-required', 'true');
    expect(within(dialog).getByRole('button', { name: /^Tipo de Ativo/ })).toHaveAttribute('aria-required', 'true');
  });

  it('salvar vazio mostra todos os erros de uma vez, com Part Number e Código do Produto', async () => {
    renderPage('modelos-ativo');
    fireEvent.click(await screen.findByRole('button', { name: 'Novo modelo de ativo' }));
    const dialog = await screen.findByRole('dialog');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar' }));
    expect(await within(dialog).findByText('6 campos precisam de atenção')).toBeInTheDocument();
    for (const msg of ['O campo Nome é obrigatório.', 'O campo Fabricante é obrigatório.', 'O campo Tecnologia de Equipamento é obrigatório.',
      'O campo Tipo de Ativo é obrigatório.', 'O campo Part Number é obrigatório.', 'O campo Código do Produto é obrigatório.']) {
      expect(within(dialog).getAllByText(msg).length).toBeGreaterThan(0);
    }
    expect(modelosAtivoService.create).not.toHaveBeenCalled();
  });

  it('edição do Modelo em uso: Part Number e Código do Produto travados com o motivo e o Fabricante inativo gravado com "(inativo)"', async () => {
    vi.mocked(modelosAtivoService.list).mockResolvedValue(listResult([MODELO]) as any);
    vi.mocked(modelosAtivoService.getById).mockResolvedValueOnce({
      data: { success: true, data: { ...MODELO, em_uso: true, travas: {
        part_number: 'O Part Number não pode ser alterado.',
        codigo_produto: 'O modelo está em uso e não pode trocar o Código do Produto.',
        relacoes: 'O modelo está em uso e não pode trocar Fabricante, Tecnologia nem Tipo de Ativo.',
      } } },
    } as any);
    renderPage('modelos-ativo');
    expect(await screen.findByText('Antiga (inativo)')).toBeInTheDocument(); // coluna Fabricante
    fireEvent.click(screen.getByRole('button', { name: 'Editar modelo de ativo Roteador X' }));
    const dialog = await screen.findByRole('dialog', { name: 'Editar modelo de ativo' });
    expect(within(dialog).getByText(/em uso \(tem Ativo\)/)).toBeInTheDocument();
    expect(within(dialog).getByLabelText('Part Number')).toBeDisabled();
    expect(within(dialog).getByText('O Part Number não pode ser alterado.')).toBeInTheDocument();
    expect(within(dialog).getByLabelText('Código do Produto')).toBeDisabled();
    expect(within(dialog).getByRole('button', { name: /^Fabricante/ })).toBeDisabled();
    expect(within(dialog).getByRole('button', { name: /^Fabricante/ })).toHaveTextContent('Antiga (inativo)');

    fireEvent.change(within(dialog).getByLabelText('Descrição'), { target: { value: 'Atualizada' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar' }));
    await waitFor(() => expect(modelosAtivoService.update).toHaveBeenCalledWith(7, expect.objectContaining({
      fabricante_id: 2, part_number: 'RT-100', codigo_produto: 'PRD-10', descricao: 'Atualizada',
    })));
  });

  it('"Replicar" do Modelo: prévia por empresa, a confirmação das dependências e o resultado', async () => {
    vi.mocked(modelosAtivoService.list).mockResolvedValue(listResult([MODELO]) as any);
    vi.mocked(modelosAtivoService.previaReplica).mockResolvedValueOnce({
      data: { success: true, data: [
        { business_unit_id: 2, codigo: 'BU2', nome: 'Empresa Beta', disponivel: false, impedimentos: ['Part Number já existe, porém inativo'], cria: [] },
        { business_unit_id: 3, codigo: 'BU3', nome: 'Empresa Gama', disponivel: true, impedimentos: [], cria: ['cria Fabricante Antiga'] },
      ] },
    } as any);
    vi.mocked(modelosAtivoService.replicar).mockResolvedValueOnce({
      data: { success: true, data: [{ business_unit_id: 3, codigo: 'BU3', nome: 'Empresa Gama', resultado: 'criado', motivo: null, id: 70, criados: ['Fabricante Antiga'] }] },
    } as any);
    renderPage('modelos-ativo');
    fireEvent.click(await screen.findByRole('button', { name: 'Replicar modelo de ativo Roteador X' }));
    const dialog = await screen.findByRole('dialog', { name: 'Replicar modelo' });
    expect(await within(dialog).findByLabelText('BU2 - Empresa Beta')).toBeDisabled();
    expect(within(dialog).getByText('Impedida: Part Number já existe, porém inativo')).toBeInTheDocument();
    expect(within(dialog).getByText('Disponível (cria Fabricante Antiga)')).toBeInTheDocument();

    fireEvent.click(within(dialog).getByLabelText('BU3 - Empresa Gama'));
    const botao = within(dialog).getByRole('button', { name: 'Replicar modelo' });
    expect(botao).toBeDisabled(); // falta confirmar a criação das dependências
    fireEvent.click(within(dialog).getByLabelText(/Confirmo a criação/));
    fireEvent.click(botao);

    await waitFor(() => expect(modelosAtivoService.replicar).toHaveBeenCalledWith(7, [3], true));
    expect(await within(dialog).findByText('Criado (criou também: Fabricante Antiga)')).toBeInTheDocument();
  });

  it('relatório de verificação da empresa com as pendências e "Corrigir" abrindo a edição do Modelo', async () => {
    vi.mocked(modelosAtivoService.relatorioConversao).mockResolvedValueOnce({
      data: { success: true, data: {
        conversao_executada: false, conversao_executada_em: null, a_converter: 0, permanecem_excluidos: 0, casos: [],
        pendencias: [
          { cadastro: 'modelos_ativo', id: 7, business_unit_id: 1, empresa_codigo: 'TST', nome: 'Roteador X', part_number: null, codigo_produto: 'PRD-10',
            status: 'ATIVO', excluido: false, motivos: ['PART_NUMBER_NAO_INFORMADO'], descricao_motivos: ['Part Number não informado'] },
          { cadastro: 'fabricantes', id: 5, business_unit_id: 1, empresa_codigo: 'TST', nome: 'MARCA X', part_number: null, codigo_produto: null,
            status: 'INATIVO', excluido: true, motivos: ['NOME_REPETIDO'], descricao_motivos: ['Nome repetido na empresa pela forma normalizada'] },
        ],
      } },
    } as any);
    vi.mocked(modelosAtivoService.getById).mockResolvedValueOnce({
      data: { success: true, data: { ...MODELO, part_number: null, em_uso: false, travas: { part_number: null, codigo_produto: null, relacoes: null } } },
    } as any);
    renderPage('modelos-ativo');
    fireEvent.click(await screen.findByRole('button', { name: 'Relatório de verificação' }));
    const painel = await screen.findByRole('dialog', { name: 'Relatório de verificação do catálogo' });
    expect(await within(painel).findByText('Part Number não informado')).toBeInTheDocument();
    expect(within(painel).getByText('(excluído, com uso)')).toBeInTheDocument();
    expect(within(painel).getAllByRole('button', { name: 'Corrigir' })).toHaveLength(1); // o excluído não se corrige na tela

    fireEvent.click(within(painel).getByRole('button', { name: 'Corrigir' }));
    await waitFor(() => expect(modelosAtivoService.getById).toHaveBeenCalledWith(7));
    const dialog = await screen.findByRole('dialog', { name: 'Editar modelo de ativo' });
    expect(within(dialog).getByLabelText('Part Number')).not.toBeDisabled();
  });
});

describe('Catálogo de Equipamentos - abas', () => {
  it('abas de navegação estão presentes', () => {
    renderPage('fabricantes');
    expect(screen.getByRole('tablist', { name: 'Cadastros do catálogo de equipamentos' })).toBeInTheDocument();
    for (const nome of ['Fabricantes', 'Tecnologias de Equipamento', 'Tipos de Ativo', 'Modelos'])
      expect(screen.getByRole('tab', { name: nome })).toBeInTheDocument();
  });

  it('trocar de aba muda a lista e a aba selecionada', async () => {
    renderPage('fabricantes');
    await screen.findByText('Nokia');
    fireEvent.mouseDown(screen.getByRole('tab', { name: 'Tecnologias de Equipamento' }));
    await waitFor(() => expect(screen.getByRole('tab', { name: 'Tecnologias de Equipamento' })).toHaveAttribute('aria-selected', 'true'));
    expect(screen.getByRole('tab', { name: 'Fabricantes' })).toHaveAttribute('aria-selected', 'false');
    expect(await screen.findByRole('button', { name: 'Nova tecnologia' })).toBeInTheDocument();
    expect(screen.queryByText('Nokia')).not.toBeInTheDocument();
  });

  it('aba inexistente mostra "Página não encontrada"', () => {
    renderPage('inexistente');
    expect(screen.getByRole('heading', { level: 1, name: 'Página não encontrada' })).toBeInTheDocument();
  });
});
