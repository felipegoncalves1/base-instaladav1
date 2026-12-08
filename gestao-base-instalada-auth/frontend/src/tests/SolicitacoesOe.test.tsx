import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';

// ─── Bloco B13 — ABI-01 (configuração da integração com o OE) e ABI-02 (fila) ──
// A fila "Solicitações do OE" (modos, contadores como filtros rápidos, filtro de
// Projeto que começa no Projeto ativo, colunas e indicadores, exportação CSV), o
// item de menu com o contador, o aviso na tela do ciclo, o cartão da página Início
// e a aba "Integração com o OE" (só do administrador global; chave e segredo
// mostrados uma vez).

const sessao = vi.hoisted(() => ({
  activeProject: null as null | { id: number; codigo: string; nome: string; label: string },
  podeLer: true,
  isGlobalAdmin: false,
}));

vi.mock('../context/AuthContext', () => ({
  useAuth: () => ({
    activeProject: sessao.activeProject,
    activeBU: { business_unit_id: 1, business_unit_name: 'BU Teste', business_unit_code: 'TST', role_id: 1, role_name: 'Administrador' },
    isGlobalAdmin: sessao.isGlobalAdmin,
    permissions: [{ module_name: 'solicitacoes_oe', can_read: sessao.podeLer, can_create: false, can_update: false, can_delete: false }],
  }),
}));

const svc = vi.hoisted(() => ({ list: vi.fn(), resumo: vi.fn(), doCiclo: vi.fn() }));
const cfg = vi.hoisted(() => ({ getConfiguracao: vi.fn(), gravarConfiguracao: vi.fn(), gerarCredenciais: vi.fn() }));
vi.mock('../services/solicitacoesOeService', async importOriginal => ({
  ...(await importOriginal<typeof import('../services/solicitacoesOeService')>()),
  solicitacoesOeService: svc,
  integracaoOeService: cfg,
}));

const projetosList = vi.hoisted(() => vi.fn());
vi.mock('../services/projetosService', () => ({ projetosService: { list: projetosList } }));

const prefs = vi.hoisted(() => ({
  getTablePreferences: vi.fn(), saveTablePreference: vi.fn(), listSavedFilters: vi.fn(), createSavedFilter: vi.fn(), updateSavedFilter: vi.fn(),
  deleteSavedFilter: vi.fn(),
}));
vi.mock('../services/listPreferencesService', () => ({ listPreferencesService: prefs }));

vi.mock('../services/api', () => ({
  default: { get: vi.fn().mockResolvedValue({ data: { data: [] } }), post: vi.fn(), put: vi.fn(), patch: vi.fn(), delete: vi.fn() },
}));

import { SolicitacoesOe } from '../pages/SolicitacoesOe';
import { IntegracaoOeTab } from '../pages/SettingsIntegracaoOe';
import { SolicitacaoOeAviso } from '../components/baseInstalada/SolicitacaoOeAviso';
import { SolicitacoesOeCard } from '../components/solicitacoesOe/SolicitacoesOeCard';
import { NAVIGATION, filterNavigation, flattenNavigation } from '../layouts/navigation';

const item = (over: Record<string, unknown> = {}) => ({
  id: 1, numero_solicitacao: '100', versao: 2, versao_decidida: null, tipo_operacao: 'ENCERRAMENTO', tipo_rotulo: 'Encerramento',
  situacao: 'AGUARDANDO_ANALISE', situacao_rotulo: 'Aguardando análise', ativo_id: 10, numero_serie: 'SN-1', ciclo_id: 5,
  ciclo_codigo: 'BI-2026-000005', id_ciclo_oe: 'OE-5', projeto_id: 30, projeto_codigo: 'PJ-001', projeto_nome: 'Rede SP', numero_contrato: 'CT-1',
  loja_codigo_terceiros: '000100/01', loja_nome: 'Loja ABC', aberta_em: '2026-11-20T13:00:00.000Z', idade_dias: 3, atrasada: true,
  responsavel_oe_nome: 'Fulano do OE', indicadores: [{ codigo: 'ATRASADA', rotulo: 'Atrasada' }, { codigo: 'BLOQUEADA_DEPENDENCIA', rotulo: 'Bloqueada por dependência' }],
  resposta_situacao: null, conflito_situacao: null, decidida_por_nome: null, decidida_em: null, motivo_reanalise: null, solicitacao_relacionada: null,
  ...over,
});

const CONTADORES = { aguardando_analise: 2, em_reanalise: 1, aguardando_correcao_oe: 0, conflito_versao: 0, atrasadas: 4, falha_entrega: 0 };

const fila = (modo: string, over: Record<string, unknown> = {}) => ({
  data: {
    success: true,
    data: {
      modo, contadores: CONTADORES, total: 3, page: 1, page_size: modo === 'todas' ? 20 : 500, limite_atingido: false,
      grupos: modo === 'todas' ? [] : [
        { chave: 'projeto:PJ-001', titulo: 'PJ-001 — Rede SP', subtitulo: null, nao_cadastrado: false, total: 2,
          contadores: { aguardando_analise: 2, em_reanalise: 0, atrasadas: 1 }, itens: [item(), item({ id: 2, numero_solicitacao: '101', atrasada: false, indicadores: [] })] },
        { chave: 'projeto:PRJ09', titulo: 'PRJ09 — não cadastrado na Base Instalada', subtitulo: null, nao_cadastrado: true, total: 1,
          contadores: { aguardando_analise: 0, em_reanalise: 1, atrasadas: 0 },
          itens: [item({ id: 3, numero_solicitacao: '102', situacao: 'EM_REANALISE', projeto_codigo: 'PRJ09', projeto_id: null, atrasada: false, indicadores: [] })] },
      ],
      itens: modo === 'todas' ? [item(), item({ id: 2, numero_solicitacao: '101', atrasada: false, indicadores: [] })] : [],
      ...over,
    },
  },
});

const renderFila = (rota = '/solicitacoes-oe') => render(<MemoryRouter initialEntries={[rota]}><SolicitacoesOe /></MemoryRouter>);

const ultimaConsulta = () => svc.list.mock.calls[svc.list.mock.calls.length - 1][0];

beforeEach(() => {
  vi.clearAllMocks();
  window.sessionStorage.clear();
  sessao.activeProject = null;
  sessao.podeLer = true;
  sessao.isGlobalAdmin = false;
  svc.list.mockImplementation((f: { modo: string }) => Promise.resolve(fila(f.modo)));
  svc.resumo.mockResolvedValue({ data: { success: true, data: { aguardando_analise: 2, em_reanalise: 1, atrasadas: 4 } } });
  svc.doCiclo.mockResolvedValue({ data: { success: true, data: [] } });
  projetosList.mockResolvedValue({ data: { data: { data: [
    { id: 30, codigo_projeto: 'PJ-001', nome_projeto: 'Rede SP', status: 'ATIVO' },
    { id: 31, codigo_projeto: 'PJ-002', nome_projeto: 'Rede RJ', status: 'ATIVO' },
  ] } } });
  prefs.listSavedFilters.mockResolvedValue({ data: { data: [] } });
  prefs.getTablePreferences.mockResolvedValue({ data: { data: {} } });
});

describe('ABI-02 — menu "Solicitações do OE"', () => {
  it('aparece só com solicitacoes_oe consultar, no grupo "Base Instalada" depois de "Ciclos", com o contador', () => {
    const com = flattenNavigation(filterNavigation(NAVIGATION, m => m === 'solicitacoes_oe' || m === 'base_instalada'));
    expect(com.slice(0, 3).map(x => x.item.key)).toEqual(['inicio', 'ciclos', 'solicitacoes-oe']);
    expect(com.find(x => x.item.key === 'solicitacoes-oe')!.group?.label).toBe('Base Instalada');
    const itemMenu = flattenNavigation(NAVIGATION).find(x => x.item.key === 'solicitacoes-oe')!.item;
    expect(itemMenu).toMatchObject({ label: 'Solicitações do OE', to: '/solicitacoes-oe', module: 'solicitacoes_oe', badge: 'solicitacoes_oe' });
    const sem = flattenNavigation(filterNavigation(NAVIGATION, m => m === 'base_instalada')).map(x => x.item.key);
    expect(sem).not.toContain('solicitacoes-oe');
  });

  it('"Integração com o OE" em Integrações para o administrador global e (bloco B15, o Estado diário) para quem tem integracoes consultar', () => {
    // Bloco B15 (ABI-15): a aba passou a mostrar o "Estado diário" a quem tem integracoes consultar; a configuração continua só do administrador global
    // (a tela mostra a restrição — ver os testes da aba abaixo). Reorganização do menu: o item saiu de Configurações para Integrações (a rota não mudou).
    const semIntegracoes = (m: string) => m !== 'integracoes';
    expect(flattenNavigation(filterNavigation(NAVIGATION, semIntegracoes, false)).map(x => x.item.key)).not.toContain('integracao-oe');
    expect(flattenNavigation(filterNavigation(NAVIGATION, m => m === 'integracoes', false)).map(x => x.item.key)).toContain('integracao-oe');
    const global = flattenNavigation(filterNavigation(NAVIGATION, () => false, true)).find(x => x.item.key === 'integracao-oe')!;
    expect(global.group?.label).toBe('Integrações');
    expect(global.item.to).toBe('/settings/integracao-oe');
  });
});

describe('ABI-02 — fila de Solicitações do OE', () => {
  it('abre no modo "Por Projeto", com os grupos e os contadores de cada um, e os contadores do topo', async () => {
    renderFila();
    expect(await screen.findByRole('button', { name: /PJ-001 — Rede SP/ })).toHaveAttribute('aria-expanded', 'true');
    expect(ultimaConsulta()).toMatchObject({ modo: 'projeto' });
    expect(ultimaConsulta().situacao).toBeUndefined(); // o padrão do servidor: as quatro situações em aberto
    expect(screen.getByRole('button', { name: /PRJ09 — não cadastrado na Base Instalada/ })).toBeInTheDocument();
    const grupo = screen.getByRole('button', { name: /PJ-001 — Rede SP/ });
    expect(within(grupo).getByText('Aguardando análise: 2')).toBeInTheDocument();
    expect(within(grupo).getByText('Atrasadas: 1')).toBeInTheDocument();
    const contadores = screen.getByRole('list', { name: 'Contadores das Solicitações do OE' });
    expect(within(contadores).getByRole('button', { name: /Atrasadas\s*4/ })).toBeInTheDocument();
    expect(within(contadores).getByRole('button', { name: /Aguardando análise\s*2/ })).toBeInTheDocument();

    // Os grupos abrem e fecham.
    fireEvent.click(grupo);
    expect(grupo).toHaveAttribute('aria-expanded', 'false');
    expect(screen.queryByRole('table', { name: 'Solicitações do grupo PJ-001 — Rede SP' })).not.toBeInTheDocument();
  });

  it('o contador é um filtro rápido: Atrasadas filtra só as atrasadas', async () => {
    renderFila();
    const contadores = await screen.findByRole('list', { name: 'Contadores das Solicitações do OE' });
    fireEvent.click(within(contadores).getByRole('button', { name: /Atrasadas/ }));
    await waitFor(() => expect(ultimaConsulta()).toMatchObject({ somente_atrasadas: true }));
    expect(within(contadores).getByRole('button', { name: /Atrasadas/ })).toHaveAttribute('aria-pressed', 'true');
    fireEvent.click(within(contadores).getByRole('button', { name: /Em reanálise/ }));
    await waitFor(() => expect(ultimaConsulta()).toMatchObject({ situacao: 'EM_REANALISE' }));
    expect(ultimaConsulta().somente_atrasadas).toBeUndefined();
  });

  it('com o Projeto ativo, o filtro de Projeto começa nele e, limpo, a fila mostra toda a abrangência', async () => {
    sessao.activeProject = { id: 30, codigo: 'PJ-001', nome: 'Rede SP', label: 'PJ-001 — Rede SP' };
    renderFila();
    await waitFor(() => expect(svc.list).toHaveBeenCalled());
    expect(ultimaConsulta()).toMatchObject({ projeto_id: '30' });
    expect(screen.getByText(/O filtro de Projeto começa no Projeto ativo/)).toBeInTheDocument();
    // O Projeto fica em "Mais filtros": o botão já mostra 1 filtro aplicado, mesmo recolhido.
    const mais = screen.getByRole('button', { name: /^Mais filtros/ });
    expect(mais).toHaveAccessibleName('Mais filtros, 1 filtro aplicado');
    fireEvent.click(mais);
    fireEvent.click(within(screen.getByRole('group', { name: 'Mais filtros' })).getByRole('button', { name: /^Projeto PJ-001 — Rede SP/ }));
    fireEvent.click(await screen.findByRole('option', { name: 'Todos os Projetos' }));
    await waitFor(() => expect(ultimaConsulta().projeto_id).toBeUndefined());
    expect(mais).toHaveAccessibleName('Mais filtros');
  });

  it('no modo "Todas", a lista sem agrupamento com as colunas, os indicadores e o link para o Dossiê do Ativo; a mesma consulta nos três modos', async () => {
    renderFila();
    await screen.findByRole('button', { name: /PJ-001 — Rede SP/ });
    fireEvent.click(screen.getByRole('button', { name: 'Todas' }));
    const tabela = await screen.findByRole('table', { name: 'Solicitações do OE' });
    expect(ultimaConsulta()).toMatchObject({ modo: 'todas', page: 1, pageSize: 20 });
    for (const coluna of ['Nº / versão', 'Tipo', 'Ativo', 'Ciclo', 'Projeto / Contrato', 'Loja', 'Aberta em', 'Idade', 'Responsável no OE', 'Situação', 'Decidida por / em'])
      expect(within(tabela).getByRole('columnheader', { name: coluna })).toBeInTheDocument();
    const linha = within(tabela).getAllByRole('row')[1];
    expect(within(linha).getByText('Aguardando análise')).toBeInTheDocument();
    expect(within(linha).getByText('Atrasada')).toBeInTheDocument();
    expect(within(linha).getByText('Bloqueada por dependência')).toBeInTheDocument();
    expect(within(linha).getByText('3 dias')).toBeInTheDocument();
    expect(within(linha).getByText('OE: OE-5')).toBeInTheDocument();
    expect(within(linha).getByText('000100/01 — Loja ABC')).toBeInTheDocument();
    expect(within(linha).getByRole('link', { name: 'SN-1' })).toHaveAttribute('href', '/ativos/10/dossie');
    // Bloco B14: o Nº abre a análise da solicitação (ABI-03).
    expect(within(linha).getByRole('link', { name: 'Analisar a solicitação nº 100' })).toHaveAttribute('href', '/solicitacoes-oe/1');
    expect(screen.queryByRole('button', { name: /PJ-001 — Rede SP/ })).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Por ciclo' }));
    await waitFor(() => expect(ultimaConsulta()).toMatchObject({ modo: 'ciclo' }));
    expect(ultimaConsulta().page).toBeUndefined();
  });

  it('a busca única (Nº, Contrato, loja, ciclo, série, Projeto) vai para a consulta como "busca", com espera; a exportação é CSV com os mesmos filtros', async () => {
    renderFila();
    await screen.findByRole('button', { name: /PJ-001 — Rede SP/ });
    // Os campos de texto separados saíram da tela.
    for (const antigo of ['Contrato', 'Loja', 'Ciclo', 'Número de série', 'Nº da solicitação'])
      expect(screen.queryByLabelText(antigo)).not.toBeInTheDocument();
    const busca = screen.getByRole('searchbox', { name: 'Buscar solicitações' });
    fireEvent.change(busca, { target: { value: 'A' } });
    fireEvent.change(busca, { target: { value: 'ABC 123' } });
    await waitFor(() => expect(ultimaConsulta()).toMatchObject({ busca: 'ABC 123' }), { timeout: 2000 });
    const buscas = svc.list.mock.calls.map(([f]) => (f as { busca?: string }).busca);
    expect(buscas).not.toContain('A');
    for (const antigo of ['contrato', 'loja', 'ciclo', 'numero_serie', 'numero']) expect(ultimaConsulta()[antigo]).toBeUndefined();
    expect(screen.getByRole('button', { name: 'Exportar CSV' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Filtros salvos/ })).toBeInTheDocument();
  });

  it('padrão de filtros: Situação à vista; Tipo, Indicador, Projeto, Período e Somente atrasadas em "Mais filtros", com contador e "Limpar todos os filtros"', async () => {
    renderFila();
    await screen.findByRole('button', { name: /PJ-001 — Rede SP/ });
    expect(screen.getByRole('combobox', { name: 'Situação' })).toBeInTheDocument();
    expect(screen.queryByRole('combobox', { name: 'Tipo' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Limpar todos os filtros' })).not.toBeInTheDocument();

    const mais = screen.getByRole('button', { name: /^Mais filtros/ });
    fireEvent.click(mais);
    expect(mais).toHaveAttribute('aria-expanded', 'true');
    const painel = screen.getByRole('group', { name: 'Mais filtros' });
    expect(within(painel).getByRole('combobox', { name: 'Tipo' })).toBeInTheDocument();
    expect(within(painel).getByRole('combobox', { name: 'Indicador' })).toBeInTheDocument();
    expect(within(painel).getByRole('button', { name: /^Projeto/ })).toBeInTheDocument();
    expect(within(painel).getByRole('group', { name: 'Período de abertura' })).toBeInTheDocument();

    fireEvent.change(within(painel).getByRole('combobox', { name: 'Tipo' }), { target: { value: 'ENCERRAMENTO' } });
    fireEvent.click(within(painel).getByRole('checkbox', { name: 'Somente atrasadas' }));
    await waitFor(() => expect(ultimaConsulta()).toMatchObject({ tipo: 'ENCERRAMENTO', somente_atrasadas: true }));
    expect(mais).toHaveAccessibleName('Mais filtros, 2 filtros aplicados');

    fireEvent.click(mais); // recolhe
    expect(screen.queryByRole('group', { name: 'Mais filtros' })).not.toBeInTheDocument();
    expect(mais).toHaveAccessibleName('Mais filtros, 2 filtros aplicados');

    fireEvent.change(screen.getByRole('searchbox', { name: 'Buscar solicitações' }), { target: { value: '100' } });
    fireEvent.change(screen.getByRole('combobox', { name: 'Situação' }), { target: { value: 'todas' } });
    fireEvent.click(screen.getByRole('button', { name: 'Limpar todos os filtros' }));
    await waitFor(() => {
      const c = ultimaConsulta();
      expect(c.tipo).toBeUndefined();
      expect(c.somente_atrasadas).toBeUndefined();
      expect(c.situacao).toBeUndefined();
      expect(c.busca).toBeUndefined();
    });
    expect(screen.getByRole('searchbox', { name: 'Buscar solicitações' })).toHaveValue('');
    expect(mais).toHaveAccessibleName('Mais filtros');
    expect(screen.queryByRole('button', { name: 'Limpar todos os filtros' })).not.toBeInTheDocument();
  });

  it('filtro salvo de antes da busca única (Número de série em campo separado) aplica o texto na busca e atualiza o contador', async () => {
    prefs.listSavedFilters.mockResolvedValue({ data: { data: [
      { id: 1, screenKey: 'solicitacoes-oe', name: 'Série antiga', query: 'numero_serie=SN-1&tipo=ENCERRAMENTO', isDefault: false },
    ] } });
    renderFila();
    await screen.findByRole('button', { name: /PJ-001 — Rede SP/ });
    fireEvent.keyDown(await screen.findByRole('button', { name: /Filtros salvos/ }), { key: 'ArrowDown' });
    fireEvent.click(await screen.findByRole('menuitem', { name: 'Série antiga' }));
    await waitFor(() => expect(ultimaConsulta()).toMatchObject({ busca: 'SN-1', tipo: 'ENCERRAMENTO' }), { timeout: 2000 });
    expect(screen.getByRole('searchbox', { name: 'Buscar solicitações' })).toHaveValue('SN-1');
    expect(screen.getByRole('button', { name: /^Mais filtros/ })).toHaveAccessibleName('Mais filtros, 1 filtro aplicado');
  });

  // B14: o aviso do ciclo passou a abrir a análise; a fila continua aceitando o Nº e o modo pela URL (link direto) — o Nº vai para a busca única.
  it('a fila abre filtrada pelo Nº no modo Todas quando o link traz o Nº e o modo', async () => {
    renderFila('/solicitacoes-oe?modo=todas&situacao=todas&numero=100');
    await waitFor(() => expect(ultimaConsulta()).toMatchObject({ modo: 'todas', situacao: 'todas', busca: '100' }));
    expect(screen.getByRole('searchbox', { name: 'Buscar solicitações' })).toHaveValue('100');
  });

  it('o link das pendências (?somente_atrasadas=1) abre a fila só com as atrasadas', async () => {
    renderFila('/solicitacoes-oe?somente_atrasadas=1');
    await waitFor(() => expect(ultimaConsulta()).toMatchObject({ somente_atrasadas: true }));
    expect(screen.getByRole('button', { name: /^Mais filtros/ })).toHaveAccessibleName('Mais filtros, 1 filtro aplicado');
  });

  it('sem solicitacoes_oe consultar, a tela diz "Sem acesso" e não consulta', async () => {
    sessao.podeLer = false;
    renderFila();
    expect(await screen.findByText('Sem acesso')).toBeInTheDocument();
    expect(svc.list).not.toHaveBeenCalled();
  });
});

describe('ABI-02 — aviso no ciclo e cartão da página Início', () => {
  it('o ciclo com solicitação em análise mostra o aviso com o Nº e o tipo e o link para a análise (B14)', async () => {
    svc.doCiclo.mockResolvedValue({ data: { success: true, data: [
      { id: 7, numero_solicitacao: '700', versao: 1, tipo_operacao: 'ENCERRAMENTO', tipo_rotulo: 'Encerramento', situacao: 'AGUARDANDO_ANALISE',
        situacao_rotulo: 'Aguardando análise', aviso: 'Há Solicitação do OE em análise para este ciclo: nº 700 (Encerramento)' },
    ] } });
    render(<MemoryRouter><SolicitacaoOeAviso cicloId={5} podeAbrirFila /></MemoryRouter>);
    expect(await screen.findByText('Há Solicitação do OE em análise para este ciclo: nº 700 (Encerramento)')).toBeInTheDocument();
    expect(svc.doCiclo).toHaveBeenCalledWith(5);
    expect(screen.getByRole('link', { name: 'Ver a solicitação nº 700' })).toHaveAttribute('href', '/solicitacoes-oe/7');
  });

  it('sem solicitação em análise, nada aparece; sem a permissão da fila, o aviso aparece sem o link', async () => {
    const { container, unmount } = render(<MemoryRouter><SolicitacaoOeAviso cicloId={5} podeAbrirFila /></MemoryRouter>);
    await waitFor(() => expect(svc.doCiclo).toHaveBeenCalled());
    expect(container).toBeEmptyDOMElement();
    unmount();
    svc.doCiclo.mockResolvedValue({ data: { success: true, data: [
      { id: 7, numero_solicitacao: '700', versao: 1, tipo_operacao: 'ENCERRAMENTO', tipo_rotulo: 'Encerramento', situacao: 'AGUARDANDO_ANALISE',
        situacao_rotulo: 'Aguardando análise', aviso: 'Há Solicitação do OE em análise para este ciclo: nº 700 (Encerramento)' },
    ] } });
    render(<MemoryRouter><SolicitacaoOeAviso cicloId={5} /></MemoryRouter>);
    expect(await screen.findByText(/nº 700/)).toBeInTheDocument();
    expect(screen.queryByRole('link')).not.toBeInTheDocument();
  });

  it('o cartão "Solicitações do OE" mostra Aguardando análise e Atrasadas só com solicitacoes_oe consultar', async () => {
    const { unmount } = render(<MemoryRouter><SolicitacoesOeCard /></MemoryRouter>);
    const cartao = await screen.findByRole('region', { name: 'Solicitações do OE' });
    expect(within(cartao).getByRole('link', { name: /2\s*Aguardando análise/ })).toBeInTheDocument();
    expect(within(cartao).getByRole('link', { name: /4\s*Atrasadas/ })).toBeInTheDocument();
    expect(within(cartao).queryByText('Próximas a analisar')).not.toBeInTheDocument();
    unmount();
    sessao.podeLer = false;
    svc.resumo.mockClear();
    const { container } = render(<MemoryRouter><SolicitacoesOeCard /></MemoryRouter>);
    expect(container).toBeEmptyDOMElement();
    expect(svc.resumo).not.toHaveBeenCalled();
  });

  it('B14: o cartão lista as próximas a analisar, com o link para a análise de cada uma', async () => {
    svc.resumo.mockResolvedValue({ data: { success: true, data: { aguardando_analise: 2, em_reanalise: 1, atrasadas: 1, proximas: [
      { id: 11, numero_solicitacao: '900', tipo_rotulo: 'Encerramento', situacao_rotulo: 'Aguardando análise', idade_dias: 4, atrasada: true },
      { id: 12, numero_solicitacao: '901', tipo_rotulo: 'Mudança de status', situacao_rotulo: 'Em reanálise', idade_dias: 1, atrasada: false },
    ] } } });
    render(<MemoryRouter><SolicitacoesOeCard /></MemoryRouter>);
    const cartao = await screen.findByRole('region', { name: 'Solicitações do OE' });
    expect(within(cartao).getByText('Próximas a analisar')).toBeInTheDocument();
    const primeira = within(cartao).getByRole('link', { name: /nº 900/ });
    expect(primeira).toHaveAttribute('href', '/solicitacoes-oe/11');
    expect(within(primeira).getByText('Atrasada')).toBeInTheDocument();
    const segunda = within(cartao).getByRole('link', { name: /nº 901/ });
    expect(segunda).toHaveAttribute('href', '/solicitacoes-oe/12');
    expect(within(segunda).getByText(/Em reanálise · 1 dia/)).toBeInTheDocument();
  });
});

describe('ABI-01 — Configurações › Integração com o OE', () => {
  const CONFIG = { habilitada: false, credenciais_geradas: false, credenciais_geradas_em: null, horario_estado_diario: '02:00' };

  it('quem não é administrador global vê a restrição e nada é consultado', async () => {
    render(<MemoryRouter><IntegracaoOeTab /></MemoryRouter>);
    expect(await screen.findByText('Acesso restrito ao administrador global.')).toBeInTheDocument();
    expect(cfg.getConfiguracao).not.toHaveBeenCalled();
  });

  it('o administrador global habilita: a chave e o segredo aparecem uma vez, com o botão de copiar', async () => {
    sessao.isGlobalAdmin = true;
    cfg.getConfiguracao.mockResolvedValue({ data: { success: true, data: CONFIG } });
    cfg.gravarConfiguracao.mockResolvedValue({ data: { success: true, message: 'Chave de acesso e segredo de assinatura gerados.', data: {
      configuracao: { ...CONFIG, habilitada: true, credenciais_geradas: true, credenciais_geradas_em: '2026-12-02T10:00:00' },
      credenciais: { chave_acesso: 'oe_abc', segredo_assinatura: 'f'.repeat(64) },
    } } });
    render(<MemoryRouter><IntegracaoOeTab /></MemoryRouter>);
    const habilitada = await screen.findByLabelText('Integração com o OE habilitada');
    expect(habilitada).not.toBeChecked();
    expect(screen.getByText(/ainda não foram gerados/)).toBeInTheDocument();
    fireEvent.click(habilitada);
    fireEvent.click(screen.getByRole('button', { name: 'Salvar configuração' }));
    await waitFor(() => expect(cfg.gravarConfiguracao).toHaveBeenCalledWith({ habilitada: true, horario_estado_diario: '02:00' }));
    const alerta = await screen.findByRole('alert');
    expect(within(alerta).getByText('oe_abc')).toBeInTheDocument();
    expect(within(alerta).getByText('f'.repeat(64))).toBeInTheDocument();
    expect(within(alerta).getByRole('button', { name: 'Copiar chave de acesso' })).toBeInTheDocument();
    expect(screen.getByText(/Chave de acesso e segredo de assinatura gerados em/)).toBeInTheDocument();
    fireEvent.click(within(alerta).getByRole('button', { name: 'Já copiei' }));
    expect(screen.queryByText('oe_abc')).not.toBeInTheDocument();
  });

  it('gerar de novo pede confirmação (a anterior deixa de valer); o horário inválido volta no campo', async () => {
    sessao.isGlobalAdmin = true;
    cfg.getConfiguracao.mockResolvedValue({ data: { success: true, data: { ...CONFIG, habilitada: true, credenciais_geradas: true } } });
    cfg.gerarCredenciais.mockResolvedValue({ data: { success: true, data: {
      configuracao: { ...CONFIG, habilitada: true, credenciais_geradas: true }, credenciais: { chave_acesso: 'oe_nova', segredo_assinatura: 'segredo-novo' },
    } } });
    render(<MemoryRouter><IntegracaoOeTab /></MemoryRouter>);
    fireEvent.click(await screen.findByRole('button', { name: 'Gerar nova chave e segredo' }));
    const dialogo = await screen.findByRole('alertdialog');
    expect(within(dialogo).getByText('A chave de acesso e o segredo de assinatura atuais deixam de valer.')).toBeInTheDocument();
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Gerar nova chave e segredo' }));
    expect(await screen.findByText('oe_nova')).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText(/Horário do estado diário/), { target: { value: '25:00' } });
    fireEvent.click(screen.getByRole('button', { name: 'Salvar configuração' }));
    expect(await screen.findAllByText('Informe o horário no formato HH:mm (00:00 a 23:59).')).not.toHaveLength(0);
    expect(cfg.gravarConfiguracao).not.toHaveBeenCalled();
  });
});
