import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';

// ─── Bloco B15 — ABI-15 (Estado diário dos ciclos e carga inicial) ────────────
// Configurações › Integração com o OE › Estado diário: o histórico (integracoes consultar), "Executar agora" e a carga inicial com a verificação (a
// lista em CSV) e a confirmação (integracoes alterar). Quem não é administrador global continua sem a configuração.

const sessao = vi.hoisted(() => ({ ler: true, alterar: true }));

vi.mock('../context/AuthContext', () => ({
  useAuth: () => ({
    activeProject: null,
    activeBU: { business_unit_id: 1, business_unit_name: 'BU Teste', business_unit_code: 'TST', role_id: 1, role_name: 'Operador' },
    isGlobalAdmin: false,
    permissions: [{ module_name: 'integracoes', can_read: sessao.ler, can_create: false, can_update: sessao.alterar, can_delete: false }],
  }),
}));

const svc = vi.hoisted(() => ({ historico: vi.fn(), executar: vi.fn(), verificacao: vi.fn(), exportarVerificacao: vi.fn(), cargaInicial: vi.fn() }));
vi.mock('../services/estadoDiarioService', () => ({ estadoDiarioService: svc }));
vi.mock('../services/api', () => ({
  default: { get: vi.fn().mockResolvedValue({ data: { data: [] } }), post: vi.fn(), put: vi.fn(), patch: vi.fn(), delete: vi.fn() },
}));

import { IntegracaoOeTab } from '../pages/SettingsIntegracaoOe';

const EXECUCAO = {
  id: 3, tipo: 'DIARIA', tipo_rotulo: 'Diária', situacao: 'CONCLUIDA_COM_FALHAS', situacao_rotulo: 'Concluída com falhas', iniciada_em: '2026-12-07T05:00:00Z',
  concluida_em: '2026-12-07T05:02:00Z', base_em: null, encerrados_desde: null, ciclos_enviados: 1230, total_lotes: 3, lotes_com_falha: 1, usuario: null, mensagem: null,
};
const HISTORICO = { itens: [EXECUCAO], total: 1, page: 1, page_size: 20, habilitada: true, horario_estado_diario: '02:00', empresa_ativa: true };

const renderAba = () => render(<MemoryRouter><IntegracaoOeTab /></MemoryRouter>);

beforeEach(() => {
  vi.clearAllMocks();
  sessao.ler = true;
  sessao.alterar = true;
  svc.historico.mockResolvedValue({ data: { success: true, data: HISTORICO } });
  svc.executar.mockResolvedValue({ data: { success: true, message: 'ok', data: { ...EXECUCAO, id: 4, tipo: 'MANUAL', ciclos_enviados: 10, total_lotes: 1 } } });
  svc.verificacao.mockResolvedValue({ data: { success: true, data: {
    encerrados_desde: '2026-01-01', ciclos_a_enviar: 1250, lotes: 3, ciclos_com_pendencia: 50,
    verificacoes: [{ codigo: 'DATA_IMPLANTACAO_AUSENTE', verificacao: 'Data de Implantação ausente', ciclos: 50 }],
  } } });
  svc.exportarVerificacao.mockResolvedValue('carga.csv');
  svc.cargaInicial.mockResolvedValue({ data: { success: true, message: 'ok', data: { ...EXECUCAO, id: 5, tipo: 'CARGA_INICIAL', ciclos_enviados: 1250 } } });
});

describe('ABI-15 — Estado diário e carga inicial', () => {
  it('com integracoes consultar: a configuração continua só do administrador global e o histórico aparece', async () => {
    sessao.alterar = false;
    renderAba();
    expect(await screen.findByText('Acesso restrito ao administrador global.')).toBeInTheDocument();
    expect(await screen.findByText('Concluída com falhas')).toBeInTheDocument();
    expect(screen.getByText('1230')).toBeInTheDocument();
    expect(screen.getByText('3 (1)')).toBeInTheDocument();
    expect(screen.getByText('Rotina diária')).toBeInTheDocument();
    expect(screen.getByText(/todo dia às 02:00/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Executar agora/ })).not.toBeInTheDocument();
    expect(screen.queryByText('Carga inicial')).not.toBeInTheDocument();
  });

  it('"Executar agora" roda e recarrega o histórico; a execução em andamento volta com a mensagem', async () => {
    renderAba();
    fireEvent.click(await screen.findByRole('button', { name: /Executar agora/ }));
    await waitFor(() => expect(svc.executar).toHaveBeenCalled());
    await waitFor(() => expect(svc.historico).toHaveBeenCalledTimes(2));

    svc.executar.mockRejectedValue({ response: { status: 409, data: { success: false, message: 'Já há execução em andamento',
      error: { code: 'EXECUCAO_EM_ANDAMENTO', message: 'Já há execução em andamento', details: [] } } } });
    fireEvent.click(screen.getByRole('button', { name: /Executar agora/ }));
    expect(await screen.findByText('Já há execução em andamento')).toBeInTheDocument();
  });

  it('carga inicial: a data é obrigatória; a verificação mostra as pendências com a lista em CSV; confirmado, o envio acontece mesmo com pendências', async () => {
    renderAba();
    await screen.findByText('Carga inicial');
    fireEvent.click(screen.getByRole('button', { name: 'Verificar os dados' }));
    expect(await screen.findByText('Informe a data “Ciclos encerrados desde”.')).toBeInTheDocument();
    expect(svc.verificacao).not.toHaveBeenCalled();

    fireEvent.change(screen.getByLabelText(/Ciclos encerrados desde/), { target: { value: '2026-01-01' } });
    fireEvent.click(screen.getByRole('button', { name: 'Verificar os dados' }));
    expect(await screen.findByText('Data de Implantação ausente: 50')).toBeInTheDocument();
    expect(screen.getByText(/1250 ciclo\(s\) em 3 lote\(s\)\. 50 ciclo\(s\) com pendência/)).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /Baixar a lista \(CSV\)/ }));
    await waitFor(() => expect(svc.exportarVerificacao).toHaveBeenCalledWith('2026-01-01'));

    fireEvent.click(screen.getByRole('button', { name: /Confirmar o envio/ }));
    const dialogo = await screen.findByRole('alertdialog');
    expect(within(dialogo).getByText('Há 50 ciclo(s) com pendência. A carga é enviada mesmo assim.')).toBeInTheDocument();
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Enviar a carga inicial' }));
    await waitFor(() => expect(svc.cargaInicial).toHaveBeenCalledWith('2026-01-01'));
  });

  it('sem integracoes consultar (e sem ser administrador global), só a restrição e nada é consultado', async () => {
    sessao.ler = false;
    sessao.alterar = false;
    renderAba();
    expect(await screen.findByText('Acesso restrito ao administrador global.')).toBeInTheDocument();
    expect(svc.historico).not.toHaveBeenCalled();
  });
});
