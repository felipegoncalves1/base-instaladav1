import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { ConversaoContratosAtivos } from '../pages/ConversaoContratosAtivos';
import { AppToaster } from '../components/ui/Toast';

// Administração Global › Conversão de Contratos e Ativos (bloco B10 — ABI-12): relatório de todas as empresas (empresa, cadastro, identificador, campo
// e valor) e a execução só com o relatório vazio.

const authState = vi.hoisted(() => ({ value: { isGlobalAdmin: true } as any }));
vi.mock('../context/AuthContext', () => ({ useAuth: () => authState.value }));

vi.mock('../services/ativosService', () => ({
  ativosService: { relatorioConversao: vi.fn(), converter: vi.fn() },
}));

import { ativosService } from '../services/ativosService';

const CONTRATO = {
  business_unit_id: 2, empresa: 'BU2', cadastro: 'Contrato', id: 7, campo: 'numero_contrato', valor: 'C'.repeat(60), tamanho: 60,
  motivos: ['NUMERO_CONTRATO_TAMANHO'], descricao_motivos: ['Número do Contrato acima de 50 caracteres.'],
};
const ATIVO = {
  business_unit_id: 2, empresa: 'BU2', cadastro: 'Ativo', id: 9, campo: 'numero_serie', valor: 'abc  123', tamanho: 7,
  motivos: ['NUMERO_SERIE_REPETIDO'], descricao_motivos: ['Número de série repetido na empresa depois da normalização (maiúsculas e espaços simples).'],
};

const relatorio = (over: Record<string, unknown> = {}) => ({
  data: {
    success: true,
    data: {
      conversao_executada: false, conversao_executada_em: null, contratos_a_normalizar: 1, ativos_a_normalizar: 2, ativos_a_baixar: 3,
      ativos_em_manutencao_a_ativar: 1, itens: [], ...over,
    },
  },
});

function renderPage() {
  return render(<MemoryRouter><AppToaster /><ConversaoContratosAtivos /></MemoryRouter>);
}

beforeEach(() => {
  vi.clearAllMocks();
  authState.value = { isGlobalAdmin: true };
});

describe('Conversão de Contratos e Ativos (ABI-12)', () => {
  it('é só do administrador global', () => {
    authState.value = { isGlobalAdmin: false };
    renderPage();
    expect(screen.getByText('Acesso restrito ao administrador global.')).toBeInTheDocument();
    expect(ativosService.relatorioConversao).not.toHaveBeenCalled();
  });

  it('com registro no relatório: lista empresa, cadastro, identificador, campo e valor e não oferece a execução', async () => {
    vi.mocked(ativosService.relatorioConversao).mockResolvedValueOnce(relatorio({ itens: [ATIVO, CONTRATO] }) as any);
    renderPage();
    const tabela = await screen.findByRole('table', { name: /fora das regras/i });
    expect(within(tabela).getAllByText('BU2')).toHaveLength(2);
    expect(within(tabela).getByText('Número do Contrato')).toBeInTheDocument();
    expect(within(tabela).getByText('Número de série')).toBeInTheDocument();
    expect(within(tabela).getByText('abc  123', { normalizer: s => s })).toBeInTheDocument(); // o valor como está gravado
    expect(within(tabela).getByText('Número do Contrato acima de 50 caracteres.')).toBeInTheDocument();
    expect(screen.getByText(/A conversão não roda enquanto houver registro no relatório/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Executar conversão' })).not.toBeInTheDocument();
  });

  it('com o relatório vazio: executa com confirmação e recarrega', async () => {
    vi.mocked(ativosService.relatorioConversao)
      .mockResolvedValueOnce(relatorio() as any)
      .mockResolvedValueOnce(relatorio({ conversao_executada: true, conversao_executada_em: '2026-12-01T10:00:00' }) as any);
    vi.mocked(ativosService.converter).mockResolvedValueOnce({
      data: { success: true, data: { contratos_normalizados: 1, ativos_normalizados: 2, ativos_baixados: 3, ativos_ativados: 1, ciclos_em_manutencao: 1, executada_em: '2026-12-01T10:00:00' } },
    } as any);
    renderPage();
    expect(await screen.findByText(/3 Ativos Inativos ou Descartados passam/)).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Executar conversão' }));
    const dialog = await screen.findByRole('alertdialog');
    fireEvent.click(within(dialog).getByRole('button', { name: 'Executar conversão' }));
    expect(await screen.findByText(/Conversão executada: 3 Ativos baixados/)).toBeInTheDocument();
    await waitFor(() => expect(ativosService.relatorioConversao).toHaveBeenCalledTimes(2));
    expect(await screen.findByText(/Conversão executada em/)).toBeInTheDocument();
  });
});
