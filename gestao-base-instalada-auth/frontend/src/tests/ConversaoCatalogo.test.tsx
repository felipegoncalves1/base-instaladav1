import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { ConversaoCatalogo } from '../pages/ConversaoCatalogo';
import { AppToaster } from '../components/ui/Toast';

// Administração Global › Conversão do catálogo (bloco B05 — CAT-05): relatório de todas as empresas e a execução só sem pendência.

const authState = vi.hoisted(() => ({ value: { isGlobalAdmin: true } as any }));
vi.mock('../context/AuthContext', () => ({ useAuth: () => authState.value }));

vi.mock('../services/cadastrosService', () => ({
  catalogoConversaoService: { relatorio: vi.fn(), converter: vi.fn() },
}));

import { catalogoConversaoService } from '../services/cadastrosService';

const PENDENCIA = {
  cadastro: 'modelos_ativo', id: 7, business_unit_id: 2, empresa_codigo: 'BU2', nome: 'Roteador X', part_number: 'RT-1', codigo_produto: null,
  status: 'ATIVO', excluido: false, motivos: ['CODIGO_PRODUTO_NAO_INFORMADO'], descricao_motivos: ['Código de Terceiros não informado'],
};

const relatorio = (over: Record<string, unknown> = {}) => ({
  data: { success: true, data: { conversao_executada: false, conversao_executada_em: null, a_converter: 2, permanecem_excluidos: 1, pendencias: [], casos: [], ...over } },
});

function renderPage() {
  return render(<MemoryRouter><AppToaster /><ConversaoCatalogo /></MemoryRouter>);
}

beforeEach(() => {
  vi.clearAllMocks();
  authState.value = { isGlobalAdmin: true };
});

describe('Conversão do catálogo (CAT-05)', () => {
  it('é só do administrador global', () => {
    authState.value = { isGlobalAdmin: false };
    renderPage();
    expect(screen.getByText('Acesso restrito ao administrador global.')).toBeInTheDocument();
    expect(catalogoConversaoService.relatorio).not.toHaveBeenCalled();
  });

  it('com pendência: lista as pendências por empresa e não oferece a execução', async () => {
    vi.mocked(catalogoConversaoService.relatorio).mockResolvedValueOnce(relatorio({ pendencias: [PENDENCIA] }) as any);
    renderPage();
    const tabela = await screen.findByRole('table', { name: /com pendência/i });
    expect(within(tabela).getByText('BU2')).toBeInTheDocument();
    expect(within(tabela).getByText('Modelo')).toBeInTheDocument();
    expect(within(tabela).getByText('Código de Terceiros não informado')).toBeInTheDocument();
    expect(screen.getByText(/A conversão não roda enquanto houver pendência/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Executar conversão' })).not.toBeInTheDocument();
  });

  it('sem pendência: executa com confirmação e recarrega o relatório', async () => {
    vi.mocked(catalogoConversaoService.relatorio)
      .mockResolvedValueOnce(relatorio() as any)
      .mockResolvedValueOnce(relatorio({ conversao_executada: true, conversao_executada_em: '2026-12-01T10:00:00', a_converter: 0 }) as any);
    vi.mocked(catalogoConversaoService.converter).mockResolvedValueOnce({
      data: { success: true, data: { cadastros_convertidos: 2, permaneceram_excluidos: 1, executada_em: '2026-12-01T10:00:00' } },
    } as any);
    renderPage();
    expect(await screen.findByText(/2 cadastros excluídos passam a Inativo/)).toBeInTheDocument();
    expect(screen.getByText(/1 cadastro excluído continua excluído/)).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Executar conversão' }));
    const dialogo = await screen.findByRole('alertdialog');
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Executar conversão' }));

    await waitFor(() => expect(catalogoConversaoService.converter).toHaveBeenCalled());
    expect(await screen.findByText('Conversão do catálogo executada: 2 cadastros convertidos.')).toBeInTheDocument();
    expect(await screen.findByText(/Conversão executada em/)).toBeInTheDocument();
  });

  it('erro ao carregar o relatório mostra "Tentar novamente"', async () => {
    vi.mocked(catalogoConversaoService.relatorio).mockRejectedValueOnce({ response: { status: 403, data: { error: { message: 'Sem acesso.' } } } });
    renderPage();
    expect(await screen.findByText('Não foi possível carregar o relatório.')).toBeInTheDocument();
  });
});
