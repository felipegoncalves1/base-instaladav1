import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { Contratos } from '../pages/Contratos';
import { AppToaster } from '../components/ui';

// ─── mocks ────────────────────────────────────────────────────────────────────

const authState = vi.hoisted(() => ({ value: null as unknown }));

vi.mock('../context/AuthContext', () => ({
  useAuth: () => authState.value,
}));

const defaultAuth = {
  activeBU: {
    business_unit_id: 1,
    business_unit_name: 'BU Teste',
    business_unit_code: 'TST',
    role_id: 1,
    role_name: 'Administrador'
  },
  permissions: [
    { module_name: 'contratos', can_read: true, can_create: true, can_update: true, can_delete: true },
    { module_name: 'projetos', can_read: true, can_create: false, can_update: false, can_delete: false }
  ]
};

const contratoBase = {
  id: 1,
  business_unit_id: 1,
  projeto_id: 10,
  numero_contrato: 'CTR-2026-001',
  tipo: 'CONTRATO',
  descricao: 'Contrato principal',
  data_inicio: '2026-06-15',
  data_fim: '2026-12-31T00:00:00.000Z',
  status: 'ATIVO',
  projeto_codigo: 'PROJ-001',
  projeto_nome: 'Implantação de Rede 5G',
  created_at: '2026-01-01T00:00:00Z',
  updated_at: '2026-01-01T00:00:00Z'
};

const listResponse = (data: unknown[]) => ({
  data: { success: true, data: { data, total: data.length, page: 1, pageSize: 10 } }
});

vi.mock('../services/contratosService', () => ({
  contratosService: {
    list: vi.fn(),
    getById: vi.fn(),
    opcoesContratoPai: vi.fn(),
    create: vi.fn().mockResolvedValue({ data: { success: true, data: { id: 2 } } }),
    update: vi.fn().mockResolvedValue({ data: { success: true } }),
    delete: vi.fn().mockResolvedValue({ data: { success: true } })
  }
}));

vi.mock('../services/projetosService', () => ({
  projetosService: {
    list: vi.fn().mockResolvedValue({
      data: {
        success: true,
        data: {
          data: [
            { id: 10, codigo_projeto: 'PROJ-001', nome_projeto: 'Implantação de Rede 5G', status: 'ATIVO' }
          ],
          total: 1
        }
      }
    }),
    getById: vi.fn(),
    create: vi.fn(),
    update: vi.fn(),
    delete: vi.fn()
  }
}));

import { contratosService } from '../services/contratosService';
import { projetosService } from '../services/projetosService';

// ─── helpers ──────────────────────────────────────────────────────────────────

function renderPage() {
  return render(
    <MemoryRouter initialEntries={['/contratos']}>
      <AppToaster />
      <Routes>
        <Route path="/contratos" element={<Contratos />} />
        <Route path="/contratos/:id/dossie" element={<p>Dossiê do contrato aberto</p>} />
      </Routes>
    </MemoryRouter>
  );
}

async function openCreateDrawer() {
  renderPage();
  fireEvent.click(await screen.findByRole('button', { name: 'Novo contrato' }));
  return screen.findByRole('dialog', { name: 'Novo contrato ou aditivo' });
}

async function selectProjeto(dialog: HTMLElement) {
  fireEvent.click(within(dialog).getByRole('button', { name: /selecione um projeto/i }));
  fireEvent.click(await screen.findByRole('option', { name: /PROJ-001/i }));
}

beforeEach(() => {
  vi.clearAllMocks();
  authState.value = defaultAuth;
  vi.mocked(contratosService.list).mockResolvedValue(listResponse([contratoBase]) as any);
  vi.mocked(contratosService.getById).mockImplementation(async (id: number) => ({ data: { success: true, data: { ...contratoBase, id, version: 1 } } }) as any);
  vi.mocked(contratosService.opcoesContratoPai).mockResolvedValue({
    data: { success: true, data: [{ id: 1, numero_contrato: 'CTR-2026-001', status: 'ATIVO', descricao: null }] },
  } as any);
});

// ─── tests ────────────────────────────────────────────────────────────────────

/** Os filtros além da busca e do Status ficam em "Mais filtros" (padrão global de filtros). */
const abrirMaisFiltros = () => fireEvent.click(screen.getByRole('button', { name: /^Mais filtros/ }));

describe('Contratos - atalho do Projeto (PRJ-05)', () => {
  it('"Ver os contratos do projeto" abre a tela filtrada pelo projeto da URL', async () => {
    render(
      <MemoryRouter initialEntries={['/contratos?projeto_id=10']}>
        <Routes><Route path="/contratos" element={<Contratos />} /></Routes>
      </MemoryRouter>
    );
    await waitFor(() => expect(contratosService.list).toHaveBeenLastCalledWith(expect.objectContaining({ projeto_id: 10 })));
  });
});

describe('Contratos - Renderização', () => {
  it('renderiza o título Contratos e aditivos como único h1', () => {
    renderPage();
    expect(screen.getByRole('heading', { level: 1, name: 'Contratos e aditivos' })).toBeInTheDocument();
    expect(screen.getAllByRole('heading', { level: 1 })).toHaveLength(1);
  });

  it('carrega e exibe lista de contratos', async () => {
    renderPage();
    expect(await screen.findByText('CTR-2026-001')).toBeInTheDocument();
  });

  it('exibe tipo com rótulo pt-BR na listagem', async () => {
    renderPage();
    const table = await screen.findByRole('table', { name: 'Lista de contratos e aditivos' });
    await within(table).findByText('CTR-2026-001');
    expect(within(table).getByText('Contrato')).toBeInTheDocument();
    expect(within(table).queryByText('CONTRATO')).not.toBeInTheDocument();
  });

  it('exibe status com badge e rótulo pt-BR na listagem', async () => {
    renderPage();
    const table = await screen.findByRole('table', { name: 'Lista de contratos e aditivos' });
    await within(table).findByText('CTR-2026-001');
    expect(within(table).getByText('Ativo')).toBeInTheDocument();
    expect(within(table).queryByText('ATIVO')).not.toBeInTheDocument();
  });

  it('exibe nome do projeto na listagem', async () => {
    renderPage();
    expect(await screen.findByText('Implantação de Rede 5G')).toBeInTheDocument();
  });

  it('exibe as datas em dd/mm/aaaa, sem deslocar o dia', async () => {
    renderPage();
    const row = (await screen.findByText('CTR-2026-001')).closest('tr')!;
    expect(within(row).getByText('15/06/2026')).toBeInTheDocument();
    expect(within(row).getByText('31/12/2026')).toBeInTheDocument();
    expect(within(row).queryByText('2026-06-15')).not.toBeInTheDocument();
  });
});

describe('Contratos - Permissões', () => {
  it('botão Novo contrato aparece quando can_create é true', async () => {
    renderPage();
    expect(await screen.findByRole('button', { name: 'Novo contrato' })).toBeInTheDocument();
  });

  it('botão Editar aparece quando can_update é true', async () => {
    renderPage();
    expect(await screen.findByRole('button', { name: 'Editar contrato CTR-2026-001' })).toBeInTheDocument();
  });

  it('botão Cancelar contrato aparece quando can_delete é true', async () => {
    renderPage();
    expect(await screen.findByRole('button', { name: 'Cancelar contrato CTR-2026-001' })).toBeInTheDocument();
  });
});

describe('Contratos - Filtros', () => {
  it('filtros de período têm rótulos visíveis e enviam as datas para a API', async () => {
    renderPage();
    await screen.findByText('CTR-2026-001');
    abrirMaisFiltros();
    fireEvent.change(screen.getByLabelText('Data início (de)'), { target: { value: '2026-01-01' } });
    fireEvent.change(screen.getByLabelText('Data fim (até)'), { target: { value: '2026-03-31' } });
    await waitFor(() => {
      expect(contratosService.list).toHaveBeenLastCalledWith(
        expect.objectContaining({ data_inicio: '2026-01-01', data_fim: '2026-03-31' })
      );
    });
  });

  it('filtros de tipo e status mostram rótulos e enviam os códigos', async () => {
    renderPage();
    await screen.findByText('CTR-2026-001');
    abrirMaisFiltros();
    const tipo = screen.getByLabelText('Tipo');
    expect(within(tipo).getByRole('option', { name: 'Aditivo' })).toBeInTheDocument();
    fireEvent.change(tipo, { target: { value: 'ADITIVO' } });
    fireEvent.change(screen.getByLabelText('Status'), { target: { value: 'ENCERRADO' } });
    await waitFor(() => {
      expect(contratosService.list).toHaveBeenLastCalledWith(
        expect.objectContaining({ tipo: 'ADITIVO', status: 'ENCERRADO' })
      );
    });
  });

  it('padrão de filtros: busca e Status à vista; Tipo, Projeto e período em "Mais filtros", com contador e "Limpar todos os filtros"', async () => {
    renderPage();
    await screen.findByText('CTR-2026-001');
    expect(screen.getByRole('searchbox', { name: 'Buscar contratos' })).toBeInTheDocument();
    expect(screen.queryByLabelText('Tipo')).not.toBeInTheDocument();
    const mais = screen.getByRole('button', { name: /^Mais filtros/ });
    fireEvent.click(mais);
    const painel = screen.getByRole('group', { name: 'Mais filtros' });
    expect(within(painel).getByLabelText('Tipo')).toBeInTheDocument();
    expect(within(painel).getByRole('button', { name: /^Projeto/ })).toBeInTheDocument();
    expect(within(painel).getByLabelText('Data início (de)')).toBeInTheDocument();
    fireEvent.change(within(painel).getByLabelText('Tipo'), { target: { value: 'ADITIVO' } });
    fireEvent.change(within(painel).getByLabelText('Data início (de)'), { target: { value: '2026-01-01' } });
    expect(mais).toHaveAccessibleName('Mais filtros, 2 filtros aplicados');
    fireEvent.change(screen.getByRole('searchbox', { name: 'Buscar contratos' }), { target: { value: 'pai-1' } });
    await waitFor(() => expect(contratosService.list).toHaveBeenLastCalledWith(expect.objectContaining({ search: 'pai-1', tipo: 'ADITIVO' })));

    fireEvent.click(screen.getByRole('button', { name: 'Limpar todos os filtros' }));
    await waitFor(() => expect(contratosService.list).toHaveBeenLastCalledWith(
      expect.objectContaining({ search: undefined, tipo: undefined, data_inicio: undefined })));
    expect(mais).toHaveAccessibleName('Mais filtros');
  });

  it('lista vazia com filtro oferece "Limpar filtros"', async () => {
    renderPage();
    await screen.findByText('CTR-2026-001');
    vi.mocked(contratosService.list).mockResolvedValue(listResponse([]) as any);
    fireEvent.change(screen.getByLabelText('Status'), { target: { value: 'CANCELADO' } });
    expect(await screen.findByText('Nenhum contrato encontrado para os filtros aplicados.')).toBeInTheDocument();

    vi.mocked(contratosService.list).mockResolvedValue(listResponse([contratoBase]) as any);
    fireEvent.click(screen.getByRole('button', { name: 'Limpar filtros' }));
    expect(await screen.findByText('CTR-2026-001')).toBeInTheDocument();
    expect(contratosService.list).toHaveBeenLastCalledWith(expect.objectContaining({ status: undefined }));
  });

  it('erro de carregamento mostra "Tentar novamente", que refaz a consulta', async () => {
    vi.mocked(contratosService.list).mockRejectedValue(new Error('falha'));
    renderPage();
    const alert = await screen.findByRole('alert');
    expect(within(alert).getByText('Não foi possível carregar contratos.')).toBeInTheDocument();

    vi.mocked(contratosService.list).mockResolvedValue(listResponse([contratoBase]) as any);
    fireEvent.click(within(alert).getByRole('button', { name: 'Tentar novamente' }));
    expect(await screen.findByText('CTR-2026-001')).toBeInTheDocument();
  });
});

describe('Contratos - Linha abre o dossiê (UX-045)', () => {
  it('o número do contrato é um link real para o dossiê', async () => {
    renderPage();
    const link = await screen.findByRole('link', { name: 'CTR-2026-001' });
    expect(link).toHaveAttribute('href', '/contratos/1/dossie');
  });

  it('clicar no número abre o dossiê', async () => {
    renderPage();
    fireEvent.click(await screen.findByRole('link', { name: 'CTR-2026-001' }));
    expect(await screen.findByText('Dossiê do contrato aberto')).toBeInTheDocument();
  });

  it('clicar em outra célula da linha também abre o dossiê', async () => {
    renderPage();
    fireEvent.click(await screen.findByText('Implantação de Rede 5G'));
    expect(await screen.findByText('Dossiê do contrato aberto')).toBeInTheDocument();
  });

  it('acionar "Editar" abre o drawer e não abre o dossiê', async () => {
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Editar contrato CTR-2026-001' }));
    const dialog = await screen.findByRole('dialog', { name: 'Editar contrato' });
    expect(within(dialog).getByLabelText('Data de início')).toHaveValue('2026-06-15');
    expect(within(dialog).getByLabelText('Data de fim')).toHaveValue('2026-12-31');
    expect(screen.queryByText('Dossiê do contrato aberto')).not.toBeInTheDocument();
  });

  it('acionar "Cancelar contrato" não abre o dossiê', async () => {
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Cancelar contrato CTR-2026-001' }));
    expect(await screen.findByRole('alertdialog')).toBeInTheDocument();
    expect(screen.queryByText('Dossiê do contrato aberto')).not.toBeInTheDocument();
  });

  // AJ-CTR-01 (bloco B08): o cancelamento avisa que os Vínculos de Cliente Ativos com o contrato são encerrados junto.
  it('a confirmação do cancelamento avisa o encerramento dos Vínculos de Cliente do contrato', async () => {
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Cancelar contrato CTR-2026-001' }));
    const dialogo = await screen.findByRole('alertdialog');
    expect(within(dialogo).getByText(/Os Vínculos de Cliente Ativos com o contrato são encerrados na mesma operação/)).toBeInTheDocument();
  });
});

describe('Contratos - Formulário de criação', () => {
  it('abre formulário ao clicar em Novo contrato', async () => {
    const dialog = await openCreateDrawer();
    expect(dialog).toBeInTheDocument();
  });

  it('B14 (ABI-03): o link da prévia da Solicitação do OE abre a inclusão preenchida com os dados recebidos', async () => {
    render(
      <MemoryRouter initialEntries={['/contratos?action=new&numero_contrato=CT-NOVO&tipo=CONTRATO&projeto_id=10&data_inicio=2026-12-01&data_fim=2027-11-30']}>
        <Routes><Route path="/contratos" element={<Contratos />} /></Routes>
      </MemoryRouter>
    );
    const dialog = await screen.findByRole('dialog', { name: 'Novo contrato ou aditivo' });
    expect(within(dialog).getByLabelText('Número do contrato')).toHaveValue('CT-NOVO');
    expect(within(dialog).getByLabelText(/Data de início/i)).toHaveValue('2026-12-01');
    expect(within(dialog).getByLabelText(/Data de fim/i)).toHaveValue('2027-11-30');
    expect(await within(dialog).findByRole('button', { name: /^Projeto PROJ-001/ })).toBeInTheDocument();
  });

  it('formulário carrega combo de projetos', async () => {
    const dialog = await openCreateDrawer();
    fireEvent.click(within(dialog).getByRole('button', { name: /selecione um projeto/i }));
    expect(await screen.findByRole('option', { name: /PROJ-001/i })).toBeInTheDocument();
  });

  it('valida todos os obrigatórios de uma vez e foca o primeiro inválido', async () => {
    const dialog = await openCreateDrawer();
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));

    expect(await within(dialog).findByText('2 campos precisam de atenção')).toBeInTheDocument();
    expect(within(dialog).getAllByText('Projeto é obrigatório.').length).toBeGreaterThan(0);
    expect(within(dialog).getAllByText('Número do contrato é obrigatório.').length).toBeGreaterThan(0);

    const projeto = within(dialog).getByRole('button', { name: /^Projeto Selecione um projeto/ });
    expect(projeto).toHaveAttribute('aria-invalid', 'true');
    expect(within(dialog).getByLabelText('Número do contrato')).toHaveAttribute('aria-invalid', 'true');
    await waitFor(() => expect(projeto).toHaveFocus());
    expect(contratosService.create).not.toHaveBeenCalled();
  });

  it('valida número obrigatório', async () => {
    const dialog = await openCreateDrawer();
    await selectProjeto(dialog);
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));
    await waitFor(() => {
      expect(within(dialog).getAllByText('Número do contrato é obrigatório.').length).toBeGreaterThan(0);
    });
    expect(within(dialog).queryByText('Projeto é obrigatório.')).not.toBeInTheDocument();
  });

  it('número do Contrato acima de 50 caracteres é recusado no campo (bloco B10, ABI-12)', async () => {
    const dialog = await openCreateDrawer();
    await selectProjeto(dialog);
    fireEvent.change(within(dialog).getByLabelText('Número do contrato'), { target: { value: 'C'.repeat(51) } });
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));
    await waitFor(() => {
      expect(within(dialog).getAllByText('Número do Contrato permite no máximo 50 caracteres.').length).toBeGreaterThan(0);
    });
    expect(contratosService.create).not.toHaveBeenCalled();
  });

  it('valida data fim menor que data início junto do campo', async () => {
    const dialog = await openCreateDrawer();
    await selectProjeto(dialog);
    fireEvent.change(within(dialog).getByLabelText('Número do contrato'), { target: { value: 'CTR-TEST' } });
    fireEvent.change(within(dialog).getByLabelText('Data de início'), { target: { value: '2026-12-31' } });
    fireEvent.change(within(dialog).getByLabelText('Data de fim'), { target: { value: '2026-01-01' } });
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));
    await waitFor(() => {
      expect(within(dialog).getAllByText('Data de fim deve ser maior ou igual à data de início.').length).toBeGreaterThan(0);
    });
    expect(within(dialog).getByLabelText('Data de fim')).toHaveAttribute('aria-invalid', 'true');
    expect(contratosService.create).not.toHaveBeenCalled();
  });

  it('erro de datas aparece junto com os demais obrigatórios', async () => {
    const dialog = await openCreateDrawer();
    fireEvent.change(within(dialog).getByLabelText('Data de início'), { target: { value: '2026-12-31' } });
    fireEvent.change(within(dialog).getByLabelText('Data de fim'), { target: { value: '2026-01-01' } });
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));
    expect(await within(dialog).findByText('3 campos precisam de atenção')).toBeInTheDocument();
  });

  it('salva contrato chamando API de criação com o mesmo payload', async () => {
    const dialog = await openCreateDrawer();
    await selectProjeto(dialog);
    fireEvent.change(within(dialog).getByLabelText('Número do contrato'), {
      target: { value: 'CTR-NEW-001' }
    });
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));
    await waitFor(() => {
      expect(contratosService.create).toHaveBeenCalledWith({
        projeto_id: 10,
        numero_contrato: 'CTR-NEW-001',
        tipo: 'CONTRATO',
        contrato_pai_id: null,
        descricao: undefined,
        data_inicio: undefined,
        data_fim: undefined,
        status: 'ATIVO'
      });
    });
    expect(await screen.findByText('Contrato criado com sucesso.')).toBeInTheDocument();
  });
});

// ─── Bloco B11 (ABI-13): Aditivo com Contrato pai ─────────────────────────────

const aditivoComPai = {
  ...contratoBase, id: 2, numero_contrato: 'AD-01', tipo: 'ADITIVO', contrato_pai_id: 1, numero_contrato_pai: 'CTR-2026-001', aviso: null,
};
const aditivoSemPai = {
  ...contratoBase, id: 3, numero_contrato: 'AD-ANTIGO', tipo: 'ADITIVO', contrato_pai_id: null, numero_contrato_pai: null,
  aviso: 'Aditivo sem Contrato pai: informe o Contrato pai para o OE.',
};

describe('Contratos - Aditivo e Contrato pai (bloco B11, ABI-13)', () => {
  it('o Aditivo exige o Contrato pai, escolhido entre os Contratos do Projeto', async () => {
    const dialog = await openCreateDrawer();
    expect(within(dialog).queryByText('Contrato pai')).not.toBeInTheDocument();
    await selectProjeto(dialog);
    fireEvent.change(within(dialog).getByLabelText('Número do contrato'), { target: { value: 'AD-NOVO' } });
    fireEvent.change(within(dialog).getByLabelText('Tipo'), { target: { value: 'ADITIVO' } });
    await waitFor(() => expect(contratosService.opcoesContratoPai).toHaveBeenCalledWith(10, undefined));

    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));
    expect((await within(dialog).findAllByText('Contrato pai é obrigatório para o Aditivo.')).length).toBeGreaterThan(0);
    expect(contratosService.create).not.toHaveBeenCalled();

    fireEvent.click(within(dialog).getAllByRole('button', { name: /^Contrato pai/ }).find(b => b.getAttribute('aria-invalid') === 'true')!);
    fireEvent.click(await screen.findByRole('option', { name: 'CTR-2026-001' }));
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));
    await waitFor(() => expect(contratosService.create).toHaveBeenCalledWith(expect.objectContaining({
      tipo: 'ADITIVO', numero_contrato: 'AD-NOVO', contrato_pai_id: 1,
    })));
  });

  it('voltar o tipo para Contrato limpa o Contrato pai', async () => {
    const dialog = await openCreateDrawer();
    await selectProjeto(dialog);
    fireEvent.change(within(dialog).getByLabelText('Número do contrato'), { target: { value: 'CTR-X' } });
    fireEvent.change(within(dialog).getByLabelText('Tipo'), { target: { value: 'ADITIVO' } });
    fireEvent.click(await within(dialog).findByRole('button', { name: /^Contrato pai/ }));
    fireEvent.click(await screen.findByRole('option', { name: 'CTR-2026-001' }));
    fireEvent.change(within(dialog).getByLabelText('Tipo'), { target: { value: 'CONTRATO' } });
    expect(within(dialog).queryByRole('button', { name: /^Contrato pai/ })).not.toBeInTheDocument();
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));
    await waitFor(() => expect(contratosService.create).toHaveBeenCalledWith(expect.objectContaining({ tipo: 'CONTRATO', contrato_pai_id: null })));
  });

  it('a lista mostra o Contrato pai do Aditivo e marca o Aditivo antigo sem Contrato pai', async () => {
    vi.mocked(contratosService.list).mockResolvedValue(listResponse([contratoBase, aditivoComPai, aditivoSemPai]) as any);
    renderPage();
    expect(await screen.findByText('de CTR-2026-001')).toBeInTheDocument();
    expect(screen.getByText('Sem Contrato pai')).toBeInTheDocument();
  });

  it('o filtro "Aditivo sem Contrato pai" consulta só esses Aditivos', async () => {
    renderPage();
    await screen.findByText('CTR-2026-001');
    abrirMaisFiltros();
    fireEvent.change(screen.getByLabelText('Tipo'), { target: { value: 'ADITIVO_SEM_PAI' } });
    await waitFor(() => expect(contratosService.list).toHaveBeenLastCalledWith(
      expect.objectContaining({ tipo: 'ADITIVO', sem_contrato_pai: true }),
    ));
  });

  it('com ligações, o tipo e o Contrato pai ficam travados na edição', async () => {
    vi.mocked(contratosService.list).mockResolvedValue(listResponse([aditivoComPai]) as any);
    vi.mocked(contratosService.getById).mockResolvedValue({ data: { success: true, data: { ...aditivoComPai, tipo_bloqueado: true, version: 2 } } } as any);
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Editar contrato AD-01' }));
    const dialog = await screen.findByRole('dialog', { name: 'Editar contrato' });
    await waitFor(() => expect(within(dialog).getByLabelText('Tipo')).toBeDisabled());
    expect(within(dialog).getByRole('button', { name: /^Contrato pai/ })).toBeDisabled();
    expect(within(dialog).getAllByText(/Travado: há ciclo, Vínculo de Cliente ou Aditivo ligado/).length).toBeGreaterThan(0);
  });

  it('o Aditivo antigo sem Contrato pai recebe o primeiro preenchimento mesmo com ligações (os ciclos passam ao Contrato pai)', async () => {
    vi.mocked(contratosService.list).mockResolvedValue(listResponse([aditivoSemPai]) as any);
    vi.mocked(contratosService.getById).mockResolvedValue({ data: { success: true, data: { ...aditivoSemPai, tipo_bloqueado: true, version: 5 } } } as any);
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Editar contrato AD-ANTIGO' }));
    const dialog = await screen.findByRole('dialog', { name: 'Editar contrato' });
    await waitFor(() => expect(within(dialog).getByLabelText('Tipo')).toBeDisabled());
    const pai = within(dialog).getByRole('button', { name: /^Contrato pai/ });
    expect(pai).not.toBeDisabled();
    expect(within(dialog).getByText(/os ciclos que apontam para este Aditivo passam para o Contrato pai/)).toBeInTheDocument();
    fireEvent.click(pai);
    fireEvent.click(await screen.findByRole('option', { name: 'CTR-2026-001' }));
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));
    await waitFor(() => expect(contratosService.update).toHaveBeenCalledWith(3, expect.objectContaining({
      tipo: 'ADITIVO', contrato_pai_id: 1, version: 5,
    })));
  });
});

describe('Contratos - Cancelamento (UX-018)', () => {
  it('exibe diálogo com título e botão "Cancelar contrato" e saída "Voltar"', async () => {
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Cancelar contrato CTR-2026-001' }));
    const dialog = await screen.findByRole('alertdialog');
    expect(within(dialog).getByRole('heading', { name: 'Cancelar contrato' })).toBeInTheDocument();
    expect(within(dialog).getByText(/CTR-2026-001/)).toBeInTheDocument();
    expect(within(dialog).getByText(/definitiva e não pode ser desfeita/i)).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Voltar' })).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Cancelar contrato' })).toBeInTheDocument();
    // Nenhum botão "Cancelar" isolado (ambíguo com "cancelar contrato")
    expect(within(dialog).queryByRole('button', { name: /^cancelar$/i })).not.toBeInTheDocument();
  });

  it('cancela contrato ao confirmar e avisa com o mesmo verbo', async () => {
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Cancelar contrato CTR-2026-001' }));
    const dialog = await screen.findByRole('alertdialog');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancelar contrato' }));
    await waitFor(() => {
      expect(contratosService.delete).toHaveBeenCalledWith(1);
    });
    expect(await screen.findByText('Contrato cancelado.')).toBeInTheDocument();
  });

  it('"Voltar" fecha sem cancelar o contrato', async () => {
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Cancelar contrato CTR-2026-001' }));
    const dialog = await screen.findByRole('alertdialog');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Voltar' }));
    await waitFor(() => expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument());
    expect(contratosService.delete).not.toHaveBeenCalled();
  });
});

describe('Contratos - Sem BU ativa', () => {
  it('mostra mensagem quando não há BU ativa', () => {
    authState.value = { activeBU: null, permissions: [] };
    renderPage();
    expect(screen.getByText('Nenhuma empresa ativa')).toBeInTheDocument();
    expect(contratosService.list).not.toHaveBeenCalled();
  });
});

describe('Contratos - Projeto ativo (AJ-CTR-02)', () => {
  const comProjetoAtivo = {
    ...defaultAuth,
    activeProject: { id: 10, codigo: 'PROJ-001', nome: 'Implantação de Rede 5G', label: 'PROJ-001 - Implantação de Rede 5G' },
  };

  it('lista só os Contratos do Projeto ativo, com o filtro "Projeto" fixo nele e sem consultar os Projetos', async () => {
    authState.value = comProjetoAtivo;
    renderPage();
    await waitFor(() => expect(contratosService.list).toHaveBeenLastCalledWith(expect.objectContaining({ projeto_id: 10 })));
    expect(screen.getByText('Contratos e aditivos do Projeto ativo PROJ-001 — Implantação de Rede 5G.')).toBeInTheDocument();
    // O Projeto ativo não conta como filtro aplicado em "Mais filtros".
    expect(screen.getByRole('button', { name: /^Mais filtros/ })).toHaveAccessibleName('Mais filtros');
    abrirMaisFiltros();
    expect(screen.getByRole('button', { name: /^Projeto PROJ-001/ })).toBeDisabled();
    expect(projetosService.list).not.toHaveBeenCalled();
    // O Projeto ativo é o contexto da sessão, não um filtro a limpar.
    expect(screen.queryByRole('button', { name: 'Limpar filtros' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Limpar todos os filtros' })).not.toBeInTheDocument();
  });

  it('o cadastro vem com o Projeto ativo, que não muda, e grava nele', async () => {
    authState.value = comProjetoAtivo;
    const dialog = await openCreateDrawer();
    expect(within(dialog).getByRole('button', { name: /^Projeto PROJ-001/ })).toBeDisabled();
    expect(within(dialog).getByText('O Projeto ativo da sessão (não muda).')).toBeInTheDocument();
    fireEvent.change(within(dialog).getByLabelText('Número do contrato'), { target: { value: 'CTR-NOVO' } });
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));
    await waitFor(() => expect(contratosService.create).toHaveBeenCalledWith(expect.objectContaining({ projeto_id: 10, numero_contrato: 'CTR-NOVO' })));
  });

  it('com "Todos os Projetos", o filtro "Projeto" oferece os da abrangência e fica livre', async () => {
    renderPage();
    await waitFor(() => expect(projetosService.list).toHaveBeenCalled());
    abrirMaisFiltros();
    const filtro = screen.getByRole('button', { name: /^Projeto Todos os projetos/ });
    expect(filtro).toBeEnabled();
    fireEvent.click(filtro);
    expect(await screen.findByRole('option', { name: /PROJ-001/ })).toBeInTheDocument();
  });
});
