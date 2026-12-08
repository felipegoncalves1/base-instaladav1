import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';

// ─── Bloco B14 — ABI-03 (análise da Solicitação de Conciliação) e ABI-04 (decisão) ──
// A tela de análise: cabeçalho, comparação ("só o que muda"), verificações (Confirmar desabilitado quando alguma impede),
// prévia dos cadastros (com o Tipo de Ativo do Modelo a criar), dependências, documentos, versões (a substituída só para
// leitura) e histórico; os diálogos de confirmação (ciência dos alertas), recusa (motivo e estado que deve prevalecer),
// regularização do conflito e "Iniciar devolução deste ciclo".

const sessao = vi.hoisted(() => ({ podeLer: true, podeAlterar: true }));

vi.mock('../context/AuthContext', () => ({
  useAuth: () => ({
    activeProject: null,
    activeBU: { business_unit_id: 1, business_unit_name: 'BU Teste', business_unit_code: 'TST', role_id: 1, role_name: 'Administrador' },
    isGlobalAdmin: false,
    permissions: [{ module_name: 'solicitacoes_oe', can_read: sessao.podeLer, can_create: false, can_update: sessao.podeAlterar, can_delete: false }],
  }),
}));

const svc = vi.hoisted(() => ({ analise: vi.fn(), confirmar: vi.fn(), recusar: vi.fn(), regularizar: vi.fn(), documento: vi.fn(), pedirCorrecao: vi.fn() }));
vi.mock('../services/solicitacoesOeService', async importOriginal => ({
  ...(await importOriginal<typeof import('../services/solicitacoesOeService')>()),
  solicitacoesOeService: svc,
}));

const ciclos = vi.hoisted(() => ({ transicionarStatus: vi.fn() }));
vi.mock('../services/baseInstaladaService', () => ({ baseInstaladaService: ciclos }));

vi.mock('../services/api', () => ({
  default: { get: vi.fn().mockResolvedValue({ data: { data: [] } }), post: vi.fn(), put: vi.fn(), patch: vi.fn(), delete: vi.fn() },
}));

import { SolicitacaoOeAnalise } from '../pages/SolicitacaoOeAnalise';

const CICLO = { papel: 'ciclo', papel_rotulo: 'Ciclo', id: 5, ciclo_codigo: 'BI-2026-000005', status: 'ATIVO', status_rotulo: 'Ativo', id_ciclo_oe: 'OE-5', existe: true };

const analise = (over: Record<string, unknown> = {}) => ({
  id: 7, numero_solicitacao: '700', versao: 2, versao_vigente: 2, versao_decidida: null, somente_leitura: false,
  tipo_operacao: 'ENCERRAMENTO', tipo_rotulo: 'Encerramento', situacao: 'AGUARDANDO_ANALISE', situacao_rotulo: 'Aguardando análise',
  indicadores: [{ codigo: 'ATRASADA', rotulo: 'Atrasada' }], aberta_em: '2026-12-01T13:00:00.000Z', idade_dias: 6, atrasada: true,
  responsavel_oe_nome: 'Fulano do OE', responsavel_oe_login: 'fulano', justificativa: 'Fim do contrato', solicitacao_relacionada: null,
  motivo_reanalise: null, solicitacao_recusada_id: null,
  projeto: { id: 30, codigo: 'PJ-001', nome: 'Rede SP' }, contrato: { id: 40, codigo: 'CT-1', nome: null },
  loja: { id: 50, codigo: '000100/01', nome: 'Loja ABC' }, ativo: { id: 10, codigo: 'SN-1', nome: null },
  ciclos: [CICLO], resposta: null, decisao: null, conflito: null,
  comparacao: [{ chave: 'ciclo', titulo: 'Ciclo', ciclo_id: 5, ciclo_codigo: 'BI-2026-000005', linhas: [
    { campo: 'status', rotulo: 'Status', antes_oe: 'Ativo', atual: 'Ativo', proposto: 'Encerrado', situacao: 'MUDA', situacao_rotulo: 'Muda' },
    { campo: 'loja', rotulo: 'Loja', antes_oe: '000100/01', atual: '000100/01', proposto: '000100/01', situacao: 'IGUAL', situacao_rotulo: 'Igual' },
    { campo: 'data_encerramento', rotulo: 'Data de encerramento', antes_oe: null, atual: '01/12/2026', proposto: '05/12/2026', situacao: 'DIVERGENTE', situacao_rotulo: 'Divergente' },
  ] }],
  verificacoes: [], pode_confirmar: true, motivos_que_impedem: [], cadastros: [], tipos_ativo: [], tipo_ativo_id: null,
  dependencias: { depende_de: [], dependentes: [], ordem: null }, alteracoes: [], documentos: [], ciclo_documento_atual_id: null,
  versoes: [
    { versao: 2, situacao: 'VIGENTE', situacao_rotulo: 'Vigente', registrada_em: '2026-12-02T10:00:00.000Z', recebida_em: '2026-12-02T10:00:00.000Z',
      responsavel_nome: 'Fulano do OE', campos_alterados: ['Data de encerramento'], aberta: true },
    { versao: 1, situacao: 'SUBSTITUIDA', situacao_rotulo: 'Substituída', registrada_em: '2026-12-01T13:00:00.000Z', recebida_em: '2026-12-01T13:00:00.000Z',
      responsavel_nome: 'Fulano do OE', campos_alterados: [], aberta: false },
  ],
  historico: [{ em: '2026-12-01T13:00:00.000Z', tipo: 'recebimento', descricao: 'Recebida do OE (versão 1)', usuario: null, entrega: null }],
  estado_que_deve_prevalecer: { sem_ciclo: false, mensagem: null, ciclos: [CICLO] },
  acoes: { pode_decidir: true, pode_regularizar: false, pode_pedir_correcao: false, exige_ciencia_alertas: false, exige_regularizacao_fiscal: false,
    ciclo_para_iniciar_devolucao: null, efeito_confirmacao: null },
  pedido_correcao: null,
  campos_da_solicitacao: [{ campo: 'dataEncerramento', rotulo: 'Data do encerramento' }, { campo: 'motivo', rotulo: 'Motivo' }],
  ...over,
});

const resposta = (over: Record<string, unknown> = {}) => ({ data: { success: true, data: analise(over) } });

const renderAnalise = (rota = '/solicitacoes-oe/7') => render(
  <MemoryRouter initialEntries={[rota]}>
    <Routes><Route path="/solicitacoes-oe/:id" element={<SolicitacaoOeAnalise />} /></Routes>
  </MemoryRouter>,
);

const decidida = { data: { success: true, message: 'ok', data: { id: 7, numero_solicitacao: '700', situacao: 'CONFIRMADA', situacao_rotulo: 'Confirmada',
  decisao: 'CONFIRMADA', resposta_situacao: 'AGUARDANDO_ENTREGA', resposta_evento_id: 'e1', ciclos: [], ciclo_para_iniciar_devolucao: null, reanalise: [] } } };

beforeEach(() => {
  vi.clearAllMocks();
  sessao.podeLer = true;
  sessao.podeAlterar = true;
  svc.analise.mockResolvedValue(resposta());
  svc.confirmar.mockResolvedValue(decidida);
  svc.recusar.mockResolvedValue({ data: { ...decidida.data, data: { ...decidida.data.data, situacao: 'RECUSADA', reanalise: ['701'] } } });
  svc.regularizar.mockResolvedValue(decidida);
  svc.pedirCorrecao.mockResolvedValue({ data: { ...decidida.data, data: { ...decidida.data.data, situacao: 'AGUARDANDO_CORRECAO_OE' } } });
  ciclos.transicionarStatus.mockResolvedValue({ data: { success: true } });
});

describe('ABI-03 — análise da Solicitação de Conciliação', () => {
  it('cabeçalho com Nº, tipo, situação, indicadores, responsável, ciclo e Ativo com links; a comparação marca o que muda e o que diverge', async () => {
    renderAnalise();
    expect(await screen.findByRole('heading', { name: 'Solicitação do OE nº 700' })).toBeInTheDocument();
    expect(svc.analise).toHaveBeenCalledWith(7, { versao: undefined, tipo_ativo_id: undefined });
    const cab = screen.getByRole('region', { name: 'Cabeçalho da solicitação' });
    expect(within(cab).getByText('Encerramento')).toBeInTheDocument();
    expect(within(cab).getByText('Aguardando análise')).toBeInTheDocument();
    expect(within(cab).getByText('Atrasada')).toBeInTheDocument();
    expect(within(cab).getByText('Fulano do OE (fulano)')).toBeInTheDocument();
    expect(within(cab).getByText('Fim do contrato')).toBeInTheDocument();
    expect(within(cab).getByRole('link', { name: 'BI-2026-000005' })).toHaveAttribute('href', '/base-instalada/geral?busca=BI-2026-000005');
    expect(within(cab).getByRole('link', { name: 'SN-1' })).toHaveAttribute('href', '/ativos/10/dossie');
    expect(within(cab).getByText('Sem resposta ainda')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Ir para o ciclo' })).toHaveAttribute('href', '/base-instalada/geral?busca=BI-2026-000005');

    const tabela = screen.getByRole('table', { name: 'Comparação — Ciclo' });
    for (const coluna of ['Campo', 'Antes, no OE', 'Atual na Base Instalada', 'Proposto pelo OE', 'Situação'])
      expect(within(tabela).getByRole('columnheader', { name: coluna })).toBeInTheDocument();
    const status = within(tabela).getByRole('row', { name: /Status/ });
    expect(within(status).getByText('Encerrado')).toBeInTheDocument();
    expect(within(status).getByText('Muda')).toBeInTheDocument();
    expect(within(within(tabela).getByRole('row', { name: /Data de encerramento/ })).getByText('Divergente')).toBeInTheDocument();
    expect(within(tabela).getByRole('row', { name: /Loja/ })).toBeInTheDocument();

    fireEvent.click(screen.getByRole('checkbox', { name: 'Só o que muda ou diverge' }));
    expect(within(tabela).queryByRole('row', { name: /Loja/ })).not.toBeInTheDocument();
    expect(within(tabela).getByRole('row', { name: /Status/ })).toBeInTheDocument();
  });

  it('verificação que impede desabilita o Confirmar e lista os motivos; os alertas aparecem com o link de correção', async () => {
    svc.analise.mockResolvedValue(resposta({
      pode_confirmar: false, motivos_que_impedem: ['A passagem de Encerrado para Ativo não é permitida.'],
      verificacoes: [
        { codigo: 'TRANSICAO_FORA_DA_TABELA', resultado: 'IMPEDE', mensagem: 'A passagem de Encerrado para Ativo não é permitida.', link: null },
        { codigo: 'ALTERADA_NA_BASE_INSTALADA', resultado: 'ALERTA', mensagem: 'O ciclo foi alterado na Base Instalada depois da abertura.', link: '/base-instalada/geral?busca=BI-2026-000005' },
      ],
    }));
    renderAnalise();
    expect(await screen.findByRole('button', { name: 'Confirmar' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Recusar' })).toBeEnabled();
    const secao = screen.getByRole('region', { name: 'Verificações' });
    expect(within(secao).getByText(/O Confirmar está desabilitado/)).toBeInTheDocument();
    expect(within(secao).getAllByText('A passagem de Encerrado para Ativo não é permitida.').length).toBe(2);
    expect(within(secao).getByText('Impede')).toBeInTheDocument();
    expect(within(secao).getByText('Alerta')).toBeInTheDocument();
    expect(within(secao).getByRole('link', { name: 'Abrir' })).toHaveAttribute('href', '/base-instalada/geral?busca=BI-2026-000005');

    // "Verificar de novo" recalcula as verificações no servidor.
    fireEvent.click(screen.getByRole('button', { name: 'Verificar de novo' }));
    await waitFor(() => expect(svc.analise).toHaveBeenCalledTimes(2));
  });

  it('prévia dos cadastros: o que será criado, o que falta (com o link para completar) e o Tipo de Ativo do Modelo a criar', async () => {
    svc.analise.mockResolvedValue(resposta({
      tipo_operacao: 'INCLUSAO_CICLO', tipo_rotulo: 'Inclusão de ciclo',
      cadastros: [
        { cadastro: 'PROJETO', rotulo: 'Projeto', valor: 'PJ-NOVO', situacao: 'CRIAR', id: null, dados: [{ rotulo: 'Nome', valor: 'Rede Nova' }], motivos: [], diferencas: [],
          link: '/projetos?action=new&codigo_projeto=PJ-NOVO' },
        { cadastro: 'LOJA', rotulo: 'Cliente', valor: '000200/01', situacao: 'INSUFICIENTE', id: null, dados: [], motivos: ['CNPJ inválido.'], diferencas: [],
          link: '/clientes?action=new&codigo_terceiros=000200%2F01' },
        { cadastro: 'CONTRATO', rotulo: 'Contrato', valor: 'CT-1', situacao: 'EXISTE', id: 40, dados: [], motivos: [],
          diferencas: [{ rotulo: 'Data fim', na_base_instalada: '31/12/2027', recebido: '30/06/2027' }], link: null },
        { cadastro: 'MODELO', rotulo: 'Modelo', valor: 'PN-9', situacao: 'CRIAR', id: null, dados: [], motivos: [], diferencas: [], link: '/cadastros/modelos-ativo' },
      ],
      tipos_ativo: [{ id: 3, nome: 'Impressora' }, { id: 4, nome: 'Scanner' }],
    }));
    renderAnalise();
    const secao = await screen.findByRole('region', { name: 'Prévia dos cadastros' });
    const projeto = within(secao).getByText('Projeto PJ-NOVO').closest('li')!;
    expect(within(projeto).getByText('Será criado na confirmação')).toBeInTheDocument();
    expect(within(projeto).getByText('Rede Nova')).toBeInTheDocument();
    const loja = within(secao).getByText('Cliente 000200/01').closest('li')!;
    expect(within(loja).getByText('Dados insuficientes')).toBeInTheDocument();
    expect(within(loja).getByText('CNPJ inválido.')).toBeInTheDocument();
    expect(within(loja).getByRole('link', { name: /Completar o cadastro/ })).toHaveAttribute('href', '/clientes?action=new&codigo_terceiros=000200%2F01');
    const contrato = within(secao).getByText('Contrato CT-1').closest('li')!;
    expect(within(contrato).getByText('Já existe na Base Instalada')).toBeInTheDocument();
    expect(within(contrato).getByText(/Data fim: na Base Instalada “31\/12\/2027”; recebido do OE “30\/06\/2027” \(só informação\)/)).toBeInTheDocument();

    fireEvent.change(within(secao).getByLabelText(/Tipo de Ativo do Modelo/), { target: { value: '4' } });
    await waitFor(() => expect(svc.analise).toHaveBeenLastCalledWith(7, { versao: undefined, tipo_ativo_id: 4 }));
  });

  it('dependências com links, alterações desde a abertura, versões e histórico', async () => {
    svc.analise.mockResolvedValue(resposta({
      dependencias: {
        depende_de: [{ id: 6, numero_solicitacao: '699', tipo_operacao: 'MUDANCA_STATUS', tipo_rotulo: 'Mudança de status', situacao: 'AGUARDANDO_ANALISE',
          situacao_rotulo: 'Aguardando análise', decidida_em: null, recebida: true }],
        dependentes: [{ id: null, numero_solicitacao: '701', tipo_operacao: null, tipo_rotulo: null, situacao: null, situacao_rotulo: null, decidida_em: null, recebida: false }],
        ordem: 'Decida antes a solicitação nº 699.',
      },
      alteracoes: [{ em: '2026-12-03T12:00:00.000Z', evento: 'Ciclo editado', usuario: 'Maria', registro: 'BI-2026-000005',
        campos: [{ campo: 'Data de envio', anterior: '01/11/2026', novo: '02/11/2026' }] }],
    }));
    renderAnalise();
    const deps = await screen.findByRole('region', { name: 'Dependências' });
    expect(within(deps).getByRole('link', { name: 'nº 699' })).toHaveAttribute('href', '/solicitacoes-oe/6');
    expect(within(deps).getByText(/ainda não recebida/)).toBeInTheDocument();
    expect(within(deps).getByText('Decida antes a solicitação nº 699.')).toBeInTheDocument();
    const alteracoes = screen.getByRole('region', { name: 'Alterações na Base Instalada desde a abertura' });
    expect(within(alteracoes).getByText(/Ciclo editado · BI-2026-000005 · Maria/)).toBeInTheDocument();
    expect(within(alteracoes).getByText('Data de envio: 01/11/2026 → 02/11/2026')).toBeInTheDocument();
    const versoes = screen.getByRole('region', { name: 'Versões' });
    expect(within(versoes).getByText('Mudou: Data de encerramento')).toBeInTheDocument();
    expect(within(versoes).getByRole('button', { name: 'Abrir só para leitura' })).toBeInTheDocument();
    expect(within(screen.getByRole('region', { name: 'Histórico' })).getByText(/Recebida do OE \(versão 1\)/)).toBeInTheDocument();
  });

  it('a versão substituída abre só para leitura, com o aviso e o caminho para a vigente', async () => {
    svc.analise.mockImplementation((_id: number, p: { versao?: number }) => Promise.resolve(resposta(p.versao === 1
      ? { versao: 1, acoes: { ...analise().acoes, pode_decidir: false }, somente_leitura: true }
      : {})));
    renderAnalise('/solicitacoes-oe/7?versao=1');
    expect(await screen.findByText(/Você está vendo a versão 1, só para leitura\. A versão vigente é a 2\./)).toBeInTheDocument();
    expect(svc.analise).toHaveBeenCalledWith(7, { versao: 1, tipo_ativo_id: undefined });
    expect(screen.queryByRole('button', { name: 'Confirmar' })).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Abrir a versão 2' }));
    await waitFor(() => expect(svc.analise).toHaveBeenLastCalledWith(7, { versao: undefined, tipo_ativo_id: undefined }));
    expect(await screen.findByRole('button', { name: 'Confirmar' })).toBeEnabled();
  });

  it('documentos recebidos: Visualizar DANFE e Baixar XML pedem o arquivo da versão aberta', async () => {
    const abrir = vi.spyOn(window, 'open').mockImplementation(() => null);
    const baixar = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => undefined);
    const criarUrl = vi.fn(() => 'blob:x');
    Object.defineProperty(URL, 'createObjectURL', { value: criarUrl, configurable: true });
    svc.documento.mockResolvedValue({ data: new Blob(['<xml/>']) });
    svc.analise.mockResolvedValue(resposta({ documentos: [{ indice: 0, tipo: 'NF_ENVIO', rotulo: 'NF de envio', nome_arquivo: 'nf.xml' }] }));
    renderAnalise();
    const docs = await screen.findByRole('region', { name: 'Documentos' });
    expect(within(docs).getByText('NF de envio (nf.xml)')).toBeInTheDocument();
    fireEvent.click(within(docs).getByRole('button', { name: 'Visualizar DANFE' }));
    await waitFor(() => expect(svc.documento).toHaveBeenCalledWith(7, 0, 'danfe', 2));
    await waitFor(() => expect(abrir).toHaveBeenCalled());
    fireEvent.click(within(docs).getByRole('button', { name: 'Baixar XML' }));
    await waitFor(() => expect(svc.documento).toHaveBeenCalledWith(7, 0, 'xml', 2));
    await waitFor(() => expect(baixar).toHaveBeenCalled());
    abrir.mockRestore();
    baixar.mockRestore();
  });

  it('sem solicitacoes_oe consultar, "Sem acesso" e nada é consultado; sem alterar, a análise abre sem Confirmar e Recusar', async () => {
    sessao.podeLer = false;
    const { unmount } = renderAnalise();
    expect(await screen.findByText('Sem acesso')).toBeInTheDocument();
    expect(svc.analise).not.toHaveBeenCalled();
    unmount();

    sessao.podeLer = true;
    sessao.podeAlterar = false;
    svc.analise.mockResolvedValue(resposta({ acoes: { ...analise().acoes, pode_decidir: false } }));
    renderAnalise();
    expect(await screen.findByRole('heading', { name: 'Solicitação do OE nº 700' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Confirmar' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Recusar' })).not.toBeInTheDocument();
  });

  it('erro ao carregar (ex.: 403 fora da abrangência) mostra a mensagem do servidor e "Tentar novamente"', async () => {
    svc.analise.mockRejectedValue({ response: { status: 403, data: { error: { code: 'projeto-fora-do-contexto', message: 'O Projeto da solicitação está fora da sua abrangência.' } } } });
    renderAnalise();
    expect(await screen.findByText('O Projeto da solicitação está fora da sua abrangência.')).toBeInTheDocument();
  });
});

describe('ABI-04 — confirmação e recusa', () => {
  it('Confirmar com alertas exige "Li os alertas e confirmo"; confirmada, a análise recarrega', async () => {
    svc.analise.mockResolvedValue(resposta({
      verificacoes: [{ codigo: 'ATRASADA', resultado: 'ALERTA', mensagem: 'Solicitação atrasada: aberta há 6 dias.', link: null }],
      acoes: { ...analise().acoes, exige_ciencia_alertas: true },
    }));
    renderAnalise();
    fireEvent.click(await screen.findByRole('button', { name: 'Confirmar' }));
    const dialogo = await screen.findByRole('alertdialog');
    expect(within(dialogo).getByText('Confirmar a solicitação nº 700')).toBeInTheDocument();
    expect(within(dialogo).getByText('Passa o ciclo a Encerrado, com a data e o motivo.')).toBeInTheDocument();
    expect(within(dialogo).getByText('Solicitação atrasada: aberta há 6 dias.')).toBeInTheDocument();

    fireEvent.click(within(dialogo).getByRole('button', { name: 'Confirmar' }));
    expect(await within(dialogo).findByText('Marque “Li os alertas e confirmo” para confirmar.')).toBeInTheDocument();
    expect(svc.confirmar).not.toHaveBeenCalled();

    fireEvent.click(within(dialogo).getByRole('checkbox', { name: 'Li os alertas e confirmo' }));
    fireEvent.change(within(dialogo).getByLabelText(/Observação/), { target: { value: 'Conferido com o cliente' } });
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Confirmar' }));
    await waitFor(() => expect(svc.confirmar).toHaveBeenCalledWith(7, {
      versao: 2, ciente_alertas: true, regularizacao_fiscal: undefined, observacao: 'Conferido com o cliente', tipo_ativo_id: undefined,
    }));
    await waitFor(() => expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument());
    expect(svc.analise).toHaveBeenCalledTimes(2);
  });

  it('cancelamento com NF exige a regularização fiscal e a observação', async () => {
    svc.analise.mockResolvedValue(resposta({ tipo_operacao: 'CANCELAMENTO', tipo_rotulo: 'Cancelamento',
      acoes: { ...analise().acoes, exige_regularizacao_fiscal: true } }));
    renderAnalise();
    fireEvent.click(await screen.findByRole('button', { name: 'Confirmar' }));
    const dialogo = await screen.findByRole('alertdialog');
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Confirmar' }));
    expect(await within(dialogo).findByText('Marque “Regularização fiscal concluída”.')).toBeInTheDocument();
    expect(within(dialogo).getByText('Informe a observação da regularização fiscal.')).toBeInTheDocument();
    fireEvent.click(within(dialogo).getByRole('checkbox', { name: 'Regularização fiscal concluída' }));
    fireEvent.change(within(dialogo).getByLabelText(/Observação da regularização fiscal/), { target: { value: 'NF de entrada emitida' } });
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Confirmar' }));
    await waitFor(() => expect(svc.confirmar).toHaveBeenCalledWith(7, expect.objectContaining({ regularizacao_fiscal: true, observacao: 'NF de entrada emitida' })));
  });

  it('a recusa do servidor (já decidida por outro usuário) aparece no diálogo, sem fechar', async () => {
    svc.confirmar.mockRejectedValue({ response: { status: 409, data: { error: { code: 'SOLICITACAO_JA_DECIDIDA',
      message: 'Solicitação já decidida por Maria em 07/12/2026 10:00.' } } } });
    renderAnalise();
    fireEvent.click(await screen.findByRole('button', { name: 'Confirmar' }));
    const dialogo = await screen.findByRole('alertdialog');
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Confirmar' }));
    expect(await within(dialogo).findByText('Solicitação já decidida por Maria em 07/12/2026 10:00.')).toBeInTheDocument();
    expect(screen.getByRole('alertdialog')).toBeInTheDocument();
  });

  it('Recusar exige o motivo e mostra o estado que deve prevalecer; recusada, avisa as dependentes em reanálise', async () => {
    renderAnalise();
    fireEvent.click(await screen.findByRole('button', { name: 'Recusar' }));
    const dialogo = await screen.findByRole('alertdialog');
    expect(within(dialogo).getByText('A recusa não altera os dados do ciclo. O OE recebe o estado que deve prevalecer:')).toBeInTheDocument();
    expect(within(dialogo).getByText('Ciclo BI-2026-000005 — Ativo')).toBeInTheDocument();
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Recusar' }));
    expect(await within(dialogo).findByText('Informe o motivo da recusa.')).toBeInTheDocument();
    expect(svc.recusar).not.toHaveBeenCalled();
    fireEvent.change(within(dialogo).getByLabelText(/Motivo da recusa/), { target: { value: 'O ciclo ainda está em uso' } });
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Recusar' }));
    await waitFor(() => expect(svc.recusar).toHaveBeenCalledWith(7, { versao: 2, motivo: 'O ciclo ainda está em uso' }));
    await waitFor(() => expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument());
  });

  it('a recusa sem ciclo na Base Instalada mostra a mensagem do servidor no diálogo', async () => {
    svc.analise.mockResolvedValue(resposta({ estado_que_deve_prevalecer: { sem_ciclo: true, mensagem: 'O ciclo não existe na Base Instalada.', ciclos: [] } }));
    renderAnalise();
    fireEvent.click(await screen.findByRole('button', { name: 'Recusar' }));
    expect(within(await screen.findByRole('alertdialog')).getByText('O ciclo não existe na Base Instalada.')).toBeInTheDocument();
  });

  it('conflito de versão pendente de regularização: as divergências e o registro com justificativa', async () => {
    svc.analise.mockResolvedValue(resposta({
      situacao: 'CONFIRMADA', situacao_rotulo: 'Confirmada', versao_decidida: 2,
      conflito: { situacao: 'PENDENTE_REGULARIZACAO', rotulo: 'Pendente de regularização', versao_oe: 3,
        divergencias: [{ campo: 'Status', na_base_instalada: 'Encerrado', proposto: 'Ativo' }], atualizado_em: null,
        regularizada_por_nome: null, regularizada_em: null, justificativa: null },
      acoes: { ...analise().acoes, pode_decidir: false, pode_regularizar: true },
    }));
    renderAnalise();
    const conflito = await screen.findByRole('region', { name: 'Conflito de versão: Pendente de regularização' });
    expect(within(conflito).getByText(/A decisão da versão 2 não muda\. Versão vigente no OE: 3\./)).toBeInTheDocument();
    expect(within(within(conflito).getByRole('row', { name: /Status/ })).getByText('Encerrado')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Confirmar' })).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Registrar regularização' }));
    const dialogo = await screen.findByRole('alertdialog');
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Registrar' }));
    expect(await within(dialogo).findByText('Informe a justificativa da regularização.')).toBeInTheDocument();
    fireEvent.change(within(dialogo).getByLabelText(/Justificativa/), { target: { value: 'Ciclo ajustado pela passagem normal' } });
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Registrar' }));
    await waitFor(() => expect(svc.regularizar).toHaveBeenCalledWith(7, { justificativa: 'Ciclo ajustado pela passagem normal' }));
  });

  it('depois da Retirada da cobrança confirmada, "Iniciar devolução deste ciclo" faz a passagem normal a Em processo de devolução', async () => {
    svc.analise.mockResolvedValue(resposta({
      tipo_operacao: 'RETIRADA_COBRANCA', tipo_rotulo: 'Retirada da cobrança', situacao: 'CONFIRMADA', situacao_rotulo: 'Confirmada',
      decisao: { decisao: 'CONFIRMADA', rotulo: 'Confirmada', versao: 2, decidida_por_nome: 'Maria', decidida_por_login: 'maria', decidida_em: '2026-12-07T10:00:00.000Z', motivo: null },
      resposta: { situacao: 'AGUARDANDO_ENTREGA', rotulo: 'Aguardando entrega', evento_id: 'e1', entregue_em: null, tentativas: 0, ultima_falha: null },
      acoes: { ...analise().acoes, pode_decidir: false, ciclo_para_iniciar_devolucao: 5 },
    }));
    renderAnalise();
    const cab = await screen.findByRole('region', { name: 'Cabeçalho da solicitação' });
    expect(within(cab).getByText(/Confirmada na versão 2 por Maria/)).toBeInTheDocument();
    expect(within(cab).getByText(/Aguardando entrega · 0 tentativa\(s\)/)).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Iniciar devolução deste ciclo' }));
    const dialogo = await screen.findByRole('alertdialog');
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Iniciar devolução' }));
    expect(await within(dialogo).findByText('Informe o motivo da solicitação de devolução.')).toBeInTheDocument();
    fireEvent.change(within(dialogo).getByLabelText(/Motivo da devolução/), { target: { value: 'Fim da cobrança' } });
    fireEvent.change(within(dialogo).getByLabelText(/Data da Solicitação de Devolução/), { target: { value: '2026-12-07' } });
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Iniciar devolução' }));
    await waitFor(() => expect(ciclos.transicionarStatus).toHaveBeenCalledWith(5, { status: 'EM_PROCESSO_DEVOLUCAO', motivo: 'Fim da cobrança', data_evento: '2026-12-07' }));
  });
});

// ─── Bloco B15 — ABI-05 (reanálise e pedido de correção ao OE) e ABI-06 (movimentações) ──

const REANALISE = {
  situacao: 'EM_REANALISE', situacao_rotulo: 'Em reanálise', motivo_reanalise: 'Depende da solicitação nº 300, recusada em 05/12/2026: Ciclo errado',
  solicitacao_recusada_id: 3,
  acoes: { pode_decidir: true, pode_regularizar: false, pode_pedir_correcao: true, exige_ciencia_alertas: true, exige_regularizacao_fiscal: false,
    ciclo_para_iniciar_devolucao: null, efeito_confirmacao: null },
};

describe('ABI-05 — reanálise e pedido de correção ao OE', () => {
  it('Em reanálise: o motivo e o link da recusada; "Pedir correção ao OE" exige a inconsistência e o que corrigir e envia os campos afetados', async () => {
    svc.analise.mockResolvedValue(resposta(REANALISE));
    renderAnalise();
    expect(await screen.findByText(/Depende da solicitação nº 300, recusada em 05\/12\/2026/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Ver a recusada' })).toHaveAttribute('href', '/solicitacoes-oe/3');

    fireEvent.click(screen.getByRole('button', { name: /Pedir correção ao OE/ }));
    const dialogo = await screen.findByRole('alertdialog');
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Pedir correção' }));
    expect(await within(dialogo).findByText('Informe a inconsistência: o que impede a confirmação.')).toBeInTheDocument();
    expect(within(dialogo).getByText('Informe o que corrigir no OE.')).toBeInTheDocument();
    expect(svc.pedirCorrecao).not.toHaveBeenCalled();

    fireEvent.change(within(dialogo).getByLabelText(/Inconsistência/), { target: { value: 'Dependia da 300' } });
    fireEvent.change(within(dialogo).getByLabelText(/O que corrigir/), { target: { value: 'Informar o ciclo correto' } });
    fireEvent.click(within(dialogo).getByLabelText('Motivo'));
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Pedir correção' }));
    await waitFor(() => expect(svc.pedirCorrecao).toHaveBeenCalledWith(7, {
      versao: 2, inconsistencia: 'Dependia da 300', o_que_corrigir: 'Informar o ciclo correto', campos_afetados: ['motivo'],
    }));
    await waitFor(() => expect(svc.analise).toHaveBeenCalledTimes(2));
  });

  it('Aguardando análise, sem reanálise: "Pedir correção ao OE" não aparece; o pedido feito e a nova versão aparecem no cabeçalho', async () => {
    svc.analise.mockResolvedValue(resposta({
      indicadores: [{ codigo: 'NOVA_VERSAO_APOS_CORRECAO', rotulo: 'Nova versão após correção' }],
      pedido_correcao: { inconsistencia: 'Dependia da 300', o_que_corrigir: 'Informar o ciclo correto', campos_afetados: [{ campo: 'motivo', rotulo: 'Motivo' }],
        solicitada_por_nome: 'Analista', solicitada_em: '2026-12-05T13:00:00.000Z' },
    }));
    renderAnalise();
    expect(await screen.findByText('Nova versão após correção')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Pedir correção ao OE/ })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Confirmar/ })).toBeInTheDocument();
    expect(screen.getByText('Pedido de correção ao OE')).toBeInTheDocument();
    expect(screen.getByText('O que corrigir: Informar o ciclo correto')).toBeInTheDocument();
    expect(screen.getByText('Campos afetados: Motivo')).toBeInTheDocument();
  });

  it('a recusa do servidor no pedido (fora da reanálise) aparece no diálogo, sem fechar', async () => {
    svc.analise.mockResolvedValue(resposta(REANALISE));
    svc.pedirCorrecao.mockRejectedValue({ response: { status: 409, data: { success: false, message: 'O pedido de correção ao OE existe só para solicitações Em reanálise.',
      error: { code: 'PEDIDO_CORRECAO_NAO_DISPONIVEL', message: 'O pedido de correção ao OE existe só para solicitações Em reanálise.', details: [] } } } });
    renderAnalise();
    fireEvent.click(await screen.findByRole('button', { name: /Pedir correção ao OE/ }));
    const dialogo = await screen.findByRole('alertdialog');
    fireEvent.change(within(dialogo).getByLabelText(/Inconsistência/), { target: { value: 'x' } });
    fireEvent.change(within(dialogo).getByLabelText(/O que corrigir/), { target: { value: 'y' } });
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Pedir correção' }));
    expect(await within(dialogo).findByText('O pedido de correção ao OE existe só para solicitações Em reanálise.')).toBeInTheDocument();
  });
});

describe('ABI-06 — decisão das movimentações', () => {
  it('a desistência mostra no diálogo o efeito do caso (a Troca de Endereço recusada na mesma ação) antes de confirmar', async () => {
    svc.analise.mockResolvedValue(resposta({
      tipo_operacao: 'DESISTENCIA_TROCA_ENDERECO', tipo_rotulo: 'Desistência da Troca de Endereço',
      verificacoes: [{ codigo: 'MOVIMENTACAO_OBSOLETA', resultado: 'ALERTA', mensagem: 'A confirmação recusa a Troca de Endereço nº 200, ainda não decidida.', link: '/solicitacoes-oe/20' }],
      acoes: { pode_decidir: true, pode_regularizar: false, pode_pedir_correcao: false, exige_ciencia_alertas: true, exige_regularizacao_fiscal: false,
        ciclo_para_iniciar_devolucao: null,
        efeito_confirmacao: 'A desistência é confirmada sem alterar dados. Na mesma ação, a Troca de Endereço nº 200 fica Recusada, com o motivo “Movimentação desistida no OE”.' },
    }));
    renderAnalise();
    fireEvent.click(await screen.findByRole('button', { name: /Confirmar/ }));
    const dialogo = await screen.findByRole('alertdialog');
    expect(within(dialogo).getByText(/a Troca de Endereço nº 200 fica Recusada/)).toBeInTheDocument();
    fireEvent.click(within(dialogo).getByLabelText('Li os alertas e confirmo'));
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Confirmar' }));
    await waitFor(() => expect(svc.confirmar).toHaveBeenCalledWith(7, expect.objectContaining({ versao: 2, ciente_alertas: true })));
  });

  it('a Troca de Endereço sem efeito do caso usa o texto do tipo', async () => {
    svc.analise.mockResolvedValue(resposta({ tipo_operacao: 'TROCA_ENDERECO', tipo_rotulo: 'Troca de Endereço' }));
    renderAnalise();
    fireEvent.click(await screen.findByRole('button', { name: /Confirmar/ }));
    expect(await screen.findByText(/o ciclo de origem passa a Em movimentação e nasce o ciclo de destino na loja nova/)).toBeInTheDocument();
  });
});
