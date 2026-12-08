import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { ConversaoLocalidades } from '../pages/ConversaoLocalidades';
import { AppToaster } from '../components/ui/Toast';

// Administração Global › Conversão das Localidades (bloco B08 — CLI-07): relatório de todas as empresas (impedimentos e pendências, com o resumo
// do que será feito) e a execução só sem impedimento.

const authState = vi.hoisted(() => ({ value: { isGlobalAdmin: true } as any }));
vi.mock('../context/AuthContext', () => ({ useAuth: () => authState.value }));

vi.mock('../services/clientesService', () => ({
  localidadeConversaoService: { relatorio: vi.fn(), converter: vi.fn() },
}));

import { localidadeConversaoService } from '../services/clientesService';

const IMPEDIMENTO = {
  origem: 'localidade', id: 7, business_unit_id: 2, empresa_codigo: 'BU2', descricao: 'Loja Centro', codigo_localidade: 'C1',
  codigo_terceiros: '45/2', loja: null, projeto: null, contrato: null, motivo: 'CODIGO_REPETIDO',
  descricao_motivo: 'Código de Terceiros 000045/02 repetido na empresa depois de completado com zeros',
};
const PENDENCIA = {
  origem: 'cliente_projetos', id: 12, business_unit_id: 2, empresa_codigo: 'BU2', descricao: 'Rede X', codigo_localidade: null,
  codigo_terceiros: null, loja: 'Loja Sul (Localidade 8)', projeto: 'PRJ-1', contrato: null, motivo: 'SEM_DATA_CONFIAVEL',
  descricao_motivo: 'Loja sem data confiável para a Vigência Inicial',
};
const RESUMO = { clientes_a_criar: 3, clientes_pai_a_inativar: 1, codigos_a_completar: 2, ciclos_a_repontar: 5, vinculos_a_criar: 4, vinculos_juntados: 0 };

const relatorio = (over: Record<string, unknown> = {}) => ({
  data: { success: true, data: { conversao_executada: false, conversao_executada_em: null, resumo: RESUMO, impedimentos: [], pendencias: [], ...over } },
});

function renderPage() {
  return render(<MemoryRouter><AppToaster /><ConversaoLocalidades /></MemoryRouter>);
}

beforeEach(() => {
  vi.clearAllMocks();
  authState.value = { isGlobalAdmin: true };
});

describe('Conversão das Localidades (CLI-07)', () => {
  it('é só do administrador global', () => {
    authState.value = { isGlobalAdmin: false };
    renderPage();
    expect(screen.getByText('Acesso restrito ao administrador global.')).toBeInTheDocument();
    expect(localidadeConversaoService.relatorio).not.toHaveBeenCalled();
  });

  it('com impedimento: lista impedimentos e pendências por empresa e não oferece a execução', async () => {
    vi.mocked(localidadeConversaoService.relatorio).mockResolvedValueOnce(relatorio({ impedimentos: [IMPEDIMENTO], pendencias: [PENDENCIA] }) as any);
    renderPage();
    const impedimentos = await screen.findByRole('table', { name: 'Impedimentos da conversão das Localidades' });
    expect(within(impedimentos).getByText('BU2')).toBeInTheDocument();
    expect(within(impedimentos).getByText('Localidade #7')).toBeInTheDocument();
    expect(within(impedimentos).getByText(/000045\/02 repetido/)).toBeInTheDocument();
    const pendencias = screen.getByRole('table', { name: 'Pendências da conversão das Localidades' });
    expect(within(pendencias).getByText('Ligação com Projeto #12')).toBeInTheDocument();
    expect(within(pendencias).getByText('Loja: Loja Sul (Localidade 8)')).toBeInTheDocument();
    expect(within(pendencias).getByText('Projeto PRJ-1')).toBeInTheDocument();
    expect(screen.getByText(/A conversão não roda enquanto houver impedimento/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Executar conversão' })).not.toBeInTheDocument();
  });

  it('sem impedimento: mostra o resumo, executa com confirmação e recarrega o relatório', async () => {
    vi.mocked(localidadeConversaoService.relatorio)
      .mockResolvedValueOnce(relatorio({ pendencias: [PENDENCIA] }) as any)
      .mockResolvedValueOnce(relatorio({ conversao_executada: true, conversao_executada_em: '2026-12-01T10:00:00' }) as any);
    vi.mocked(localidadeConversaoService.converter).mockResolvedValueOnce({
      data: { success: true, data: { clientes_criados: 3, clientes_pai_inativados: 1, codigos_completados: 2, ciclos_repontados: 5, vinculos_criados: 4,
        vinculos_juntados: 0, executada_em: '2026-12-01T10:00:00' } },
    } as any);
    renderPage();
    const resumo = await screen.findByRole('list', { name: 'O que a conversão fará' });
    expect(within(resumo).getByText(/3 Localidades viram lojas/)).toBeInTheDocument();
    expect(within(resumo).getByText(/1 cliente pai fica Inativo/)).toBeInTheDocument();
    expect(within(resumo).getByText(/5 ciclos passam à loja/)).toBeInTheDocument();
    expect(within(resumo).getByText('4 Vínculos de Cliente criados')).toBeInTheDocument();
    expect(screen.getByText(/As pendências não impedem a conversão/)).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Executar conversão' }));
    const dialogo = await screen.findByRole('alertdialog');
    expect(within(dialogo).getByText(/a tela e as rotas de Localidades deixam de existir/)).toBeInTheDocument();
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Executar conversão' }));

    await waitFor(() => expect(localidadeConversaoService.converter).toHaveBeenCalled());
    expect(await screen.findByText('Conversão das Localidades executada: 3 lojas criadas, 5 ciclos repontados e 4 Vínculos de Cliente criados.')).toBeInTheDocument();
    expect(await screen.findByText(/Conversão executada em 01\/12\/2026 10:00/)).toBeInTheDocument();
    expect(screen.queryByRole('table', { name: /Impedimentos/ })).not.toBeInTheDocument();
  });

  it('erro na execução mostra a mensagem do servidor e recarrega o relatório', async () => {
    vi.mocked(localidadeConversaoService.relatorio).mockResolvedValue(relatorio() as any);
    vi.mocked(localidadeConversaoService.converter).mockRejectedValueOnce({
      response: { status: 409, data: { error: { code: 'CONVERSION_BLOCKED_BY_REPORT', message: 'A conversão das Localidades não roda: há impedimentos no relatório de verificação. Corrija a origem e execute de novo.' } } },
    });
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Executar conversão' }));
    fireEvent.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Executar conversão' }));
    expect(await screen.findByText(/há impedimentos no relatório de verificação/)).toBeInTheDocument();
    await waitFor(() => expect(localidadeConversaoService.relatorio).toHaveBeenCalledTimes(2));
  });

  it('erro ao carregar o relatório mostra "Tentar novamente"', async () => {
    vi.mocked(localidadeConversaoService.relatorio).mockRejectedValueOnce({ response: { status: 403, data: { error: { message: 'Sem acesso.' } } } });
    renderPage();
    expect(await screen.findByText('Não foi possível carregar o relatório.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Tentar novamente/ })).toBeInTheDocument();
  });
});
