import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';

// ─── Bloco B02 — FIL-01: conversão das filiais atuais (Administração Global) ──

const auth = vi.hoisted(() => ({ isGlobalAdmin: true }));
vi.mock('../context/AuthContext', () => ({ useAuth: () => auth }));

const relatorioConversao = vi.hoisted(() => vi.fn());
const converter = vi.hoisted(() => vi.fn());
vi.mock('../services/filiaisService', () => ({
  filiaisService: { relatorioConversao, converter },
}));

const notify = vi.hoisted(() => ({ success: vi.fn(), error: vi.fn(), info: vi.fn(), warning: vi.fn(), dismiss: vi.fn() }));
vi.mock('../components/ui/Toast', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../components/ui/Toast')>();
  return { ...actual, notify };
});

import { ConversaoFiliais } from '../pages/ConversaoFiliais';

const renderPage = () => render(<MemoryRouter><ConversaoFiliais /></MemoryRouter>);

const relatorio = (over: Record<string, unknown> = {}) => ({
  data: { success: true, data: { conversao_executada: false, conversao_executada_em: null, a_converter: 2, permanecem_excluidas: 1, itens: [], ...over } },
});

describe('Conversão das filiais', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    auth.isGlobalAdmin = true;
  });

  it('com pendência: lista as filiais com o motivo e não oferece a execução', async () => {
    relatorioConversao.mockResolvedValue(relatorio({
      itens: [
        { id: 1, business_unit_id: 1, empresa_codigo: 'ALMAQ', codigo: 'SP01', nome: 'São Paulo', status: 'ATIVO', excluida: false,
          tamanho_codigo: 4, tamanho_descricao: 9, motivos: ['CODIGO_REPETIDO'], descricao_motivos: ['Código repetido na empresa sem diferenciar maiúsculas'] },
        { id: 2, business_unit_id: 1, empresa_codigo: 'ALMAQ', codigo: 'sp01', nome: 'Antiga', status: 'ATIVO', excluida: true,
          tamanho_codigo: 4, tamanho_descricao: 6, motivos: ['CODIGO_REPETIDO'], descricao_motivos: ['Código repetido na empresa sem diferenciar maiúsculas'] },
      ],
    }));
    renderPage();

    expect(await screen.findByText('Excluída (com uso)')).toBeInTheDocument();
    expect(screen.getAllByText('Código repetido na empresa sem diferenciar maiúsculas')).toHaveLength(2);
    expect(screen.getByText(/A conversão não roda enquanto houver pendência/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Executar conversão' })).not.toBeInTheDocument();
  });

  it('sem pendência: confirma e executa a conversão', async () => {
    relatorioConversao.mockResolvedValue(relatorio());
    converter.mockResolvedValue({ data: { success: true, data: { filiais_convertidas: 2, permaneceram_excluidas: 1, executada_em: '2026-11-30T18:00:00' } } });
    renderPage();

    expect(await screen.findByText(/2 filiais excluídas passam a Inativa/)).toBeInTheDocument();
    expect(screen.getByText(/1 filial excluída continua excluída/)).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Executar conversão' }));
    const confirmar = await screen.findAllByRole('button', { name: 'Executar conversão' });
    fireEvent.click(confirmar[confirmar.length - 1]);

    await waitFor(() => expect(converter).toHaveBeenCalled());
    await waitFor(() => expect(notify.success).toHaveBeenCalledWith('Conversão das filiais executada: 2 filiais convertidas.'));
  });

  it('já executada: mostra a data', async () => {
    relatorioConversao.mockResolvedValue(relatorio({ conversao_executada: true, conversao_executada_em: '2026-11-30T18:00:00', a_converter: 0 }));
    renderPage();
    expect(await screen.findByText(/Conversão executada em 30\/11\/2026/)).toBeInTheDocument();
  });

  it('só para o administrador global', async () => {
    auth.isGlobalAdmin = false;
    renderPage();
    expect(screen.getByText('Acesso restrito ao administrador global.')).toBeInTheDocument();
    expect(relatorioConversao).not.toHaveBeenCalled();
  });
});
