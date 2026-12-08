import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { Ativos } from '../pages/Ativos';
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
    { module_name: 'ativos', can_read: true, can_create: true, can_update: true, can_delete: true }
  ]
};

const ativoBase = {
  id: 1,
  business_unit_id: 1,
  descricao: 'Switch Core Principal',
  numero_serie: 'SN-001',
  numero_serie_logico: null,
  patrimonio: 'PAT-001',
  codigo_terceiros: null,
  fabricante_id: 1,
  tecnologia_id: 1,
  modelo_id: 1,
  tipo_ativo_id: 1,
  status: 'ATIVO',
  fabricante_nome: 'Nokia',
  tecnologia_nome: '5G',
  modelo_nome: 'ModeloX',
  tipo_ativo_nome: 'Switch',
  loja_atual: '000100/01 — Loja Centro',
  created_at: '2026-01-01T00:00:00Z',
  updated_at: '2026-01-01T00:00:00Z'
};

const listResponse = (data: unknown[]) => ({
  data: { success: true, data: { data, total: data.length, page: 1, pageSize: 10 } }
});

vi.mock('../services/ativosService', () => ({
  ativosService: {
    list: vi.fn(),
    create: vi.fn().mockResolvedValue({ data: { success: true, data: { id: 2 } } }),
    update: vi.fn().mockResolvedValue({ data: { success: true } }),
    delete: vi.fn().mockResolvedValue({ data: { success: true } }),
    getById: vi.fn().mockResolvedValue({ data: { success: true, data: { version: 3 } } }),
    reverterBaixa: vi.fn().mockResolvedValue({ data: { success: true, data: { id: 1, status: 'ATIVO' } } })
  }
}));

vi.mock('../services/cadastrosService', () => ({
  fabricantesService: {
    list: vi.fn().mockResolvedValue({
      data: { success: true, data: { data: [{ id: 1, nome: 'Nokia', status: 'ATIVO' }], total: 1, page: 1, pageSize: 200 } }
    })
  },
  tecnologiasService: {
    list: vi.fn().mockResolvedValue({
      data: { success: true, data: { data: [{ id: 1, nome: '5G', status: 'ATIVO' }], total: 1, page: 1, pageSize: 200 } }
    })
  },
  tiposAtivoService: {
    list: vi.fn().mockResolvedValue({
      data: { success: true, data: { data: [{ id: 1, nome: 'Switch', status: 'ATIVO' }], total: 1, page: 1, pageSize: 200 } }
    })
  },
  modelosAtivoService: {
    list: vi.fn().mockResolvedValue({
      data: { success: true, data: { data: [{ id: 1, nome: 'ModeloX', fabricante_id: 1, tecnologia_id: 1, tipo_ativo_id: 1, status: 'ATIVO' }], total: 1, page: 1, pageSize: 200 } }
    })
  }
}));

import { ativosService } from '../services/ativosService';

// ─── helpers ──────────────────────────────────────────────────────────────────

function renderPage() {
  return render(
    <MemoryRouter initialEntries={['/ativos']}>
      <AppToaster />
      <Routes>
        <Route path="/ativos" element={<Ativos />} />
        <Route path="/ativos/:id/dossie" element={<p>Dossiê do ativo aberto</p>} />
      </Routes>
    </MemoryRouter>
  );
}

async function openCreateDrawer() {
  renderPage();
  fireEvent.click(await screen.findByRole('button', { name: /novo ativo/i }));
  return screen.findByRole('dialog', { name: 'Novo ativo' });
}

beforeEach(() => {
  vi.clearAllMocks();
  authState.value = defaultAuth;
  vi.mocked(ativosService.list).mockResolvedValue(listResponse([ativoBase]) as any);
});

// ─── tests ────────────────────────────────────────────────────────────────────

describe('Ativos - Renderização', () => {
  it('renderiza o título Ativos como único h1', () => {
    renderPage();
    expect(screen.getByRole('heading', { level: 1, name: 'Ativos' })).toBeInTheDocument();
    expect(screen.getAllByRole('heading', { level: 1 })).toHaveLength(1);
  });

  it('carrega e exibe lista de ativos', async () => {
    renderPage();
    expect(await screen.findByText('Switch Core Principal')).toBeInTheDocument();
  });

  it('exibe fabricante_nome e modelo_nome na listagem', async () => {
    renderPage();
    await waitFor(() => {
      // Nokia e ModeloX aparecem nos filtros e nas células da tabela
      expect(screen.getAllByText('Nokia').length).toBeGreaterThan(0);
      expect(screen.getAllByText('ModeloX').length).toBeGreaterThan(0);
    });
  });

  it('exibe número de série e patrimônio na listagem', async () => {
    renderPage();
    await waitFor(() => {
      expect(screen.getByText('SN-001')).toBeInTheDocument();
      expect(screen.getByText('PAT-001')).toBeInTheDocument();
    });
  });

  it('exibe o status com rótulo pt-BR (sem código cru)', async () => {
    vi.mocked(ativosService.list).mockResolvedValue(listResponse([{ ...ativoBase, status: 'BAIXADO' }]) as any);
    renderPage();
    await screen.findByText('Switch Core Principal');
    const table = screen.getByRole('table', { name: 'Lista de ativos' });
    expect(within(table).getByText('Baixado')).toBeInTheDocument();
    expect(within(table).queryByText('BAIXADO')).not.toBeInTheDocument();
  });
});

describe('Ativos - Permissões', () => {
  it('botão Novo ativo aparece quando can_create é true', async () => {
    renderPage();
    expect(await screen.findByRole('button', { name: 'Novo ativo' })).toBeInTheDocument();
  });

  it('botão Editar aparece quando can_update é true', async () => {
    renderPage();
    expect(await screen.findByRole('button', { name: 'Editar ativo Switch Core Principal' })).toBeInTheDocument();
  });

  it('botão Baixar aparece quando can_delete é true e não usa o verbo "Inativar" nem "Excluir" (ABI-12: a baixa é por situação)', async () => {
    renderPage();
    expect(await screen.findByRole('button', { name: 'Baixar ativo Switch Core Principal' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /inativar/i })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /excluir ativo/i })).not.toBeInTheDocument();
  });
});

describe('Ativos - Filtros e busca', () => {
  it('filtro de status mostra rótulos pt-BR (só Ativo e Baixado — ABI-12) e envia o código para a API', async () => {
    renderPage();
    await screen.findByText('Switch Core Principal');
    const statusFilter = screen.getByLabelText('Status');
    expect(within(statusFilter).getByRole('option', { name: 'Baixado' })).toBeInTheDocument();
    expect(within(statusFilter).queryByRole('option', { name: 'Em manutenção' })).not.toBeInTheDocument();
    fireEvent.change(statusFilter, { target: { value: 'BAIXADO' } });
    await waitFor(() => {
      expect(ativosService.list).toHaveBeenLastCalledWith(expect.objectContaining({ status: 'BAIXADO' }));
    });
  });

  it('busca com espera: digitação rápida gera uma única consulta com o texto final', async () => {
    renderPage();
    await screen.findByText('Switch Core Principal');
    const input = screen.getByRole('searchbox', { name: 'Buscar ativos' });
    fireEvent.change(input, { target: { value: 's' } });
    fireEvent.change(input, { target: { value: 'sw' } });
    fireEvent.change(input, { target: { value: 'swi' } });
    await waitFor(() => {
      expect(ativosService.list).toHaveBeenLastCalledWith(expect.objectContaining({ search: 'swi' }));
    });
    const searches = vi.mocked(ativosService.list).mock.calls.map(([p]) => (p as { search?: string }).search);
    expect(searches).not.toContain('s');
    expect(searches).not.toContain('sw');
  });

  it('padrão de filtros: busca e Status à vista; Fabricante, Tecnologia, Tipo e Modelo em "Mais filtros", com contador e "Limpar todos os filtros"', async () => {
    renderPage();
    await screen.findByText('Switch Core Principal');
    expect(screen.queryByRole('button', { name: /^Fabricante/ })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Limpar todos os filtros' })).not.toBeInTheDocument();

    const mais = screen.getByRole('button', { name: /^Mais filtros/ });
    expect(mais).toHaveAttribute('aria-expanded', 'false');
    fireEvent.click(mais);
    expect(mais).toHaveAttribute('aria-expanded', 'true');
    const painel = screen.getByRole('group', { name: 'Mais filtros' });
    for (const nome of [/^Fabricante/, /^Tecnologia/, /^Tipo de ativo/, /^Modelo/]) {
      expect(within(painel).getByRole('button', { name: nome })).toBeInTheDocument();
    }

    fireEvent.click(within(painel).getByRole('button', { name: /^Fabricante/ }));
    fireEvent.click(await screen.findByRole('option', { name: 'Nokia' }));
    await waitFor(() => expect(ativosService.list).toHaveBeenLastCalledWith(expect.objectContaining({ fabricante_id: 1 })));
    expect(mais).toHaveAccessibleName('Mais filtros, 1 filtro aplicado');

    fireEvent.click(mais); // recolhe: o contador continua
    expect(screen.queryByRole('group', { name: 'Mais filtros' })).not.toBeInTheDocument();
    expect(mais).toHaveAccessibleName('Mais filtros, 1 filtro aplicado');

    fireEvent.change(screen.getByRole('searchbox', { name: 'Buscar ativos' }), { target: { value: 'nokia' } });
    fireEvent.click(screen.getByRole('button', { name: 'Limpar todos os filtros' }));
    await waitFor(() => expect(ativosService.list).toHaveBeenLastCalledWith(
      expect.objectContaining({ fabricante_id: undefined, search: undefined, status: undefined }),
    ));
    expect(screen.getByRole('searchbox', { name: 'Buscar ativos' })).toHaveValue('');
    expect(mais).toHaveAccessibleName('Mais filtros');
  });

  it('lista vazia com filtro oferece "Limpar filtros", que volta ao padrão', async () => {
    renderPage();
    await screen.findByText('Switch Core Principal');
    vi.mocked(ativosService.list).mockResolvedValue(listResponse([]) as any);
    fireEvent.change(screen.getByLabelText('Status'), { target: { value: 'BAIXADO' } }); // ABI-12: só Ativo e Baixado
    expect(await screen.findByText('Nenhum ativo encontrado para os filtros aplicados.')).toBeInTheDocument();

    vi.mocked(ativosService.list).mockResolvedValue(listResponse([ativoBase]) as any);
    fireEvent.click(screen.getByRole('button', { name: 'Limpar filtros' }));
    await waitFor(() => {
      expect(ativosService.list).toHaveBeenLastCalledWith(expect.objectContaining({ status: undefined }));
    });
    expect(await screen.findByText('Switch Core Principal')).toBeInTheDocument();
    expect((screen.getByLabelText('Status') as HTMLSelectElement).value).toBe('');
  });

  it('erro de carregamento mostra "Tentar novamente", que refaz a consulta com os mesmos filtros', async () => {
    vi.mocked(ativosService.list).mockRejectedValue(new Error('falha'));
    renderPage();
    const alert = await screen.findByRole('alert');
    expect(within(alert).getByText('Não foi possível carregar ativos.')).toBeInTheDocument();

    vi.mocked(ativosService.list).mockResolvedValue(listResponse([ativoBase]) as any);
    const callsBefore = vi.mocked(ativosService.list).mock.calls.length;
    fireEvent.click(within(alert).getByRole('button', { name: 'Tentar novamente' }));
    expect(await screen.findByText('Switch Core Principal')).toBeInTheDocument();
    expect(vi.mocked(ativosService.list).mock.calls.length).toBe(callsBefore + 1);
    expect(ativosService.list).toHaveBeenLastCalledWith(expect.objectContaining({ page: 1, pageSize: 10 }));
  });
});

describe('Ativos - Linha abre o dossiê (UX-045)', () => {
  it('a descrição é um link real para o dossiê, com nome acessível igual à descrição', async () => {
    renderPage();
    const link = await screen.findByRole('link', { name: 'Switch Core Principal' });
    expect(link).toHaveAttribute('href', '/ativos/1/dossie');
  });

  it('clicar na descrição abre o dossiê', async () => {
    renderPage();
    fireEvent.click(await screen.findByRole('link', { name: 'Switch Core Principal' }));
    expect(await screen.findByText('Dossiê do ativo aberto')).toBeInTheDocument();
  });

  it('clicar em outra célula da linha também abre o dossiê', async () => {
    renderPage();
    fireEvent.click(await screen.findByText('PAT-001'));
    expect(await screen.findByText('Dossiê do ativo aberto')).toBeInTheDocument();
  });

  it('acionar "Editar" abre o drawer e não abre o dossiê', async () => {
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Editar ativo Switch Core Principal' }));
    expect(await screen.findByRole('dialog', { name: 'Editar ativo' })).toBeInTheDocument();
    expect(screen.queryByText('Dossiê do ativo aberto')).not.toBeInTheDocument();
  });

  it('o ícone "Ver dossiê" continua disponível', async () => {
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Ver dossiê do ativo Switch Core Principal' }));
    expect(await screen.findByText('Dossiê do ativo aberto')).toBeInTheDocument();
  });
});

describe('Ativos - Formulário de criação', () => {
  it('abre formulário ao clicar em Novo ativo', async () => {
    const dialog = await openCreateDrawer();
    expect(dialog).toBeInTheDocument();
  });

  it('formulário contém os campos obrigatórios rotulados', async () => {
    const dialog = await openCreateDrawer();
    const descricao = within(dialog).getByLabelText('Descrição');
    expect(descricao).toHaveAttribute('placeholder', 'Descrição do ativo');
    expect(descricao).toHaveAttribute('aria-required', 'true');
    const modelo = within(dialog).getByRole('button', { name: /^Modelo Selecione o modelo/ });
    expect(modelo).toHaveAttribute('aria-required', 'true');
  });

  it('valida todos os campos obrigatórios de uma vez, junto de cada campo', async () => {
    const dialog = await openCreateDrawer();
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));

    const summary = await within(dialog).findByText('2 campos precisam de atenção');
    expect(summary.closest('[role="alert"]')).not.toBeNull();
    expect(within(dialog).getAllByText('Descrição é obrigatória.').length).toBeGreaterThan(0);
    expect(within(dialog).getAllByText('Modelo é obrigatório.').length).toBeGreaterThan(0);

    const descricao = within(dialog).getByLabelText('Descrição');
    const modelo = within(dialog).getByRole('button', { name: /^Modelo Selecione o modelo/ });
    expect(descricao).toHaveAttribute('aria-invalid', 'true');
    expect(modelo).toHaveAttribute('aria-invalid', 'true');
    expect(descricao.getAttribute('aria-describedby')).toMatch(/erro/);
    await waitFor(() => expect(descricao).toHaveFocus());
    expect(ativosService.create).not.toHaveBeenCalled();
  });

  it('combo de modelo é carregado no formulário', async () => {
    const dialog = await openCreateDrawer();
    fireEvent.click(within(dialog).getByRole('button', { name: /selecione o modelo/i }));
    expect(await screen.findByRole('option', { name: /ModeloX/i })).toBeInTheDocument();
  });

  it('salva ativo chamando API de criação e avisa o sucesso', async () => {
    const dialog = await openCreateDrawer();

    fireEvent.change(within(dialog).getByLabelText('Descrição'), {
      target: { value: 'Switch Teste' }
    });

    fireEvent.click(within(dialog).getByRole('button', { name: /selecione o modelo/i }));
    fireEvent.click(await screen.findByRole('option', { name: /ModeloX/i }));

    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));

    await waitFor(() => {
      expect(ativosService.create).toHaveBeenCalledWith(
        expect.objectContaining({ descricao: 'Switch Teste', modelo_id: 1 })
      );
    });
    expect(await screen.findByText('Ativo criado com sucesso.')).toBeInTheDocument();
  });

  it('erro da API aparece no topo do formulário como alerta', async () => {
    vi.mocked(ativosService.create).mockRejectedValueOnce({ response: { data: { error: 'Número de série já cadastrado.' } } });
    const dialog = await openCreateDrawer();
    fireEvent.change(within(dialog).getByLabelText('Descrição'), { target: { value: 'Switch Teste' } });
    fireEvent.click(within(dialog).getByRole('button', { name: /selecione o modelo/i }));
    fireEvent.click(await screen.findByRole('option', { name: /ModeloX/i }));
    fireEvent.click(within(dialog).getByRole('button', { name: /salvar/i }));

    const message = await within(dialog).findByText('Número de série já cadastrado.');
    expect(message.closest('[role="alert"]')).not.toBeNull();
  });

  it('fechar com alterações pede confirmação de descarte', async () => {
    const dialog = await openCreateDrawer();
    fireEvent.change(within(dialog).getByLabelText('Descrição'), { target: { value: 'Rascunho' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Cancelar' }));
    expect(await screen.findByText('Descartar alterações?')).toBeInTheDocument();
  });
});

describe('Ativos - Baixa (ABI-12: por situação, o ativo continua na lista)', () => {
  it('confirma com título e botão específicos, saída "Voltar" e a consequência da baixa', async () => {
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Baixar ativo Switch Core Principal' }));

    const dialog = await screen.findByRole('alertdialog');
    expect(within(dialog).getByRole('heading', { name: 'Baixar ativo' })).toBeInTheDocument();
    expect(within(dialog).getByText(/Switch Core Principal/)).toBeInTheDocument();
    expect(within(dialog).getByText(/continua na lista/i)).toBeInTheDocument();
    expect(within(dialog).getByText(/recusada se o ativo tiver ciclo não encerrado/i)).toBeInTheDocument();
    expect(within(dialog).queryByText(/só o suporte conseguirá recuperá-lo/i)).not.toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Voltar' })).toBeInTheDocument();
    expect(within(dialog).queryByRole('button', { name: /^cancelar$/i })).not.toBeInTheDocument();
  });

  it('"Voltar" fecha sem chamar a API', async () => {
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Baixar ativo Switch Core Principal' }));
    const dialog = await screen.findByRole('alertdialog');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Voltar' }));
    await waitFor(() => expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument());
    expect(ativosService.delete).not.toHaveBeenCalled();
  });

  it('confirmar chama a API uma única vez e avisa com o mesmo verbo', async () => {
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Baixar ativo Switch Core Principal' }));
    const dialog = await screen.findByRole('alertdialog');
    const confirm = within(dialog).getByRole('button', { name: 'Baixar ativo' });
    fireEvent.click(confirm);
    fireEvent.click(confirm);

    expect(await screen.findByText('Ativo baixado.')).toBeInTheDocument();
    expect(ativosService.delete).toHaveBeenCalledTimes(1);
    expect(ativosService.delete).toHaveBeenCalledWith(1);
  });

  it('a recusa com ciclo não encerrado mostra a mensagem do servidor com o ciclo', async () => {
    vi.mocked(ativosService.delete).mockRejectedValueOnce({
      isAxiosError: true,
      response: { status: 409, data: { success: false, message: 'O Ativo SN-001 tem o ciclo BI-2026-000010 não encerrado.',
        error: { code: 'ATIVO_COM_CICLO_NAO_ENCERRADO', message: 'O Ativo SN-001 tem o ciclo BI-2026-000010 não encerrado.', details: [] } } },
    });
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Baixar ativo Switch Core Principal' }));
    fireEvent.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Baixar ativo' }));
    expect(await screen.findByText('O Ativo SN-001 tem o ciclo BI-2026-000010 não encerrado.')).toBeInTheDocument();
  });

  it('o Ativo Baixado não tem "Baixar"', async () => {
    vi.mocked(ativosService.list).mockResolvedValue(listResponse([{ ...ativoBase, status: 'BAIXADO' }]) as any);
    renderPage();
    await screen.findByText('Switch Core Principal');
    expect(screen.queryByRole('button', { name: 'Baixar ativo Switch Core Principal' })).not.toBeInTheDocument();
  });
});

// Bloco B10 (ABI-12): o formulário mostra só Ativo e Baixado; no Baixado a situação fica só leitura; o número de série vai até 100.
describe('Ativos - Situação e número de série (ABI-12)', () => {
  it('o campo Status da edição mostra só Ativo e Baixado', async () => {
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Editar ativo Switch Core Principal' }));
    const drawer = await screen.findByRole('dialog', { name: 'Editar ativo' });
    const status = within(drawer).getByLabelText('Status');
    expect(within(status).getAllByRole('option').map(o => o.textContent)).toEqual(['Ativo', 'Baixado']);
    expect(status).not.toBeDisabled();
  });

  it('no Ativo Baixado o campo Status fica só leitura, com a explicação', async () => {
    vi.mocked(ativosService.list).mockResolvedValue(listResponse([{ ...ativoBase, status: 'BAIXADO' }]) as any);
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Editar ativo Switch Core Principal' }));
    const drawer = await screen.findByRole('dialog', { name: 'Editar ativo' });
    expect(within(drawer).getByLabelText('Status')).toBeDisabled();
    expect(within(drawer).getByText('O Ativo Baixado só volta a Ativo pela operação Reverter baixa.')).toBeInTheDocument();
  });

  it('número de série acima de 100 caracteres (na forma gravada) é recusado no campo', async () => {
    const drawer = await openCreateDrawer();
    fireEvent.change(within(drawer).getByLabelText(/^Número de série/), { target: { value: 'A'.repeat(101) } });
    fireEvent.change(within(drawer).getByLabelText(/^Descrição/), { target: { value: 'Novo' } });
    fireEvent.click(screen.getByRole('button', { name: 'Salvar' }));
    expect((await screen.findAllByText('Número de série permite no máximo 100 caracteres.')).length).toBeGreaterThan(0);
    expect(ativosService.create).not.toHaveBeenCalled();
  });
});

describe('Ativos - Reverter baixa (ABI-12)', () => {
  const comReversao = {
    ...defaultAuth,
    permissions: [...defaultAuth.permissions, { module_name: 'ativos_reversao_baixa', can_read: false, can_create: false, can_update: true, can_delete: false }],
  };

  it('só aparece no Ativo Baixado e com a permissão ativos_reversao_baixa alterar', async () => {
    vi.mocked(ativosService.list).mockResolvedValue(listResponse([{ ...ativoBase, status: 'BAIXADO' }]) as any);
    renderPage();
    await screen.findByText('Switch Core Principal');
    expect(screen.queryByRole('button', { name: 'Reverter baixa do ativo Switch Core Principal' })).not.toBeInTheDocument();
  });

  it('exige a justificativa e reverte, recarregando a lista', async () => {
    authState.value = comReversao;
    vi.mocked(ativosService.list).mockResolvedValue(listResponse([{ ...ativoBase, status: 'BAIXADO' }]) as any);
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Reverter baixa do ativo Switch Core Principal' }));
    const modal = await screen.findByRole('dialog', { name: 'Reverter baixa' });
    fireEvent.click(within(modal).getByRole('button', { name: 'Reverter baixa' }));
    expect((await within(modal).findAllByText('Informe a justificativa.')).length).toBeGreaterThan(0);
    expect(ativosService.reverterBaixa).not.toHaveBeenCalled();

    fireEvent.change(within(modal).getByLabelText(/Justificativa/), { target: { value: ' Baixa indevida ' } });
    fireEvent.click(within(modal).getByRole('button', { name: 'Reverter baixa' }));
    expect(await screen.findByText('Baixa do ativo revertida.')).toBeInTheDocument();
    expect(ativosService.reverterBaixa).toHaveBeenCalledWith(1, 'Baixa indevida');
    await waitFor(() => expect(ativosService.list).toHaveBeenCalledTimes(2));
  });

  it('a recusa do servidor aparece no modal', async () => {
    authState.value = comReversao;
    vi.mocked(ativosService.list).mockResolvedValue(listResponse([{ ...ativoBase, status: 'BAIXADO' }]) as any);
    vi.mocked(ativosService.reverterBaixa).mockRejectedValueOnce({
      isAxiosError: true,
      response: { status: 409, data: { success: false, message: 'O número de série SN-001 já pertence ao Ativo 9.',
        error: { code: 'ATIVO_NUMERO_SERIE_EM_USO', message: 'O número de série SN-001 já pertence ao Ativo 9.', details: [] } } },
    });
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Reverter baixa do ativo Switch Core Principal' }));
    const modal = await screen.findByRole('dialog', { name: 'Reverter baixa' });
    fireEvent.change(within(modal).getByLabelText(/Justificativa/), { target: { value: 'x' } });
    fireEvent.click(within(modal).getByRole('button', { name: 'Reverter baixa' }));
    expect(await within(modal).findByText('O número de série SN-001 já pertence ao Ativo 9.')).toBeInTheDocument();
  });
});

describe('Ativos - Sem BU ativa', () => {
  it('mostra mensagem quando não há BU ativa', () => {
    authState.value = { activeBU: null, permissions: [] };
    renderPage();
    expect(screen.getByText('Nenhuma empresa ativa')).toBeInTheDocument();
    expect(ativosService.list).not.toHaveBeenCalled();
  });
});

// AJ-BI-01 (bloco B08): a localização atual mostra a loja (Cliente) do ciclo ATIVO, no lugar da Localidade.
describe('Ativos - Loja atual (derivada do ciclo)', () => {
  it('exibe cabeçalho "Loja atual" na tabela', async () => {
    renderPage();
    expect(await screen.findByRole('columnheader', { name: 'Loja atual' })).toBeInTheDocument();
    expect(screen.queryByRole('columnheader', { name: 'Localidade atual' })).not.toBeInTheDocument();
  });

  it('exibe a loja derivada do ciclo ativo', async () => {
    renderPage();
    expect(await screen.findByText('000100/01 — Loja Centro')).toBeInTheDocument();
  });

  it('exibe "—" quando loja_atual é null', async () => {
    vi.mocked(ativosService.list).mockResolvedValueOnce(listResponse([{
      ...ativoBase,
      id: 2,
      descricao: 'Roteador Sem Ciclo',
      numero_serie: 'SN-002',
      patrimonio: null,
      loja_atual: null,
    }]) as any);

    renderPage();
    const link = await screen.findByRole('link', { name: 'Roteador Sem Ciclo' });
    const row = link.closest('tr')!;
    expect(within(row).getAllByText('—').length).toBeGreaterThan(0);
  });
});

describe('Ativos - Formulário sem campos legados', () => {
  it('formulário de criação NÃO mostra campo Endereço', async () => {
    const dialog = await openCreateDrawer();
    // Ativo não tem campo de endereço operacional
    expect(within(dialog).queryByText(/endere[çc]o/i)).not.toBeInTheDocument();
  });

  it('formulário de criação NÃO mostra select fixo de Localidade', async () => {
    const dialog = await openCreateDrawer();
    // Localidade é derivada do ciclo — não aparece no formulário de Ativo
    expect(within(dialog).queryByText(/localidade/i)).not.toBeInTheDocument();
    expect(within(dialog).queryByLabelText(/localidade/i)).not.toBeInTheDocument();
  });
});
