import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';

// ─── Bloco B03 — PRJ-01 e PRJ-03: conversão dos projetos atuais (Administração Global) ──

const auth = vi.hoisted(() => ({ isGlobalAdmin: true }));
vi.mock('../context/AuthContext', () => ({ useAuth: () => auth }));

const svc = vi.hoisted(() => ({
  relatorioSegmento: vi.fn(),
  converterSegmento: vi.fn(),
  relatorioSituacoes: vi.fn(),
  converterSituacoes: vi.fn(),
}));
vi.mock('../services/projetosService', async importOriginal => {
  const original = await importOriginal<typeof import('../services/projetosService')>();
  return { ...original, projetosService: svc };
});

const notify = vi.hoisted(() => ({ success: vi.fn(), error: vi.fn(), info: vi.fn(), warning: vi.fn(), dismiss: vi.fn() }));
vi.mock('../components/ui/Toast', async importOriginal => {
  const actual = await importOriginal<typeof import('../components/ui/Toast')>();
  return { ...actual, notify };
});

import { ConversaoProjetos } from '../pages/ConversaoProjetos';

const renderPage = () => render(<MemoryRouter><ConversaoProjetos /></MemoryRouter>);
const ok = (data: unknown) => Promise.resolve({ data: { success: true, data } });

const item = (over: Record<string, unknown>) => ({
  id: 1, business_unit_id: 1, empresa_codigo: 'ALMAQ', codigo_projeto: 'PRJ01', nome_projeto: 'Projeto', segmento: null, status: 'ATIVO',
  excluido: false, motivos: [], descricao_motivos: [], ...over,
});

describe('Conversão dos projetos', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    auth.isGlobalAdmin = true;
    svc.relatorioSegmento.mockImplementation(() => ok({ conversao_executada: false, conversao_executada_em: null, a_converter: 2, pendencias: [] }));
    svc.relatorioSituacoes.mockImplementation(() => ok({ conversao_executada: false, conversao_executada_em: null, casos: [], pendencias: [] }));
  });

  it('com pendências: lista os projetos com o motivo e não oferece as execuções', async () => {
    svc.relatorioSegmento.mockImplementation(() => ok({
      conversao_executada: false, conversao_executada_em: null, a_converter: 2,
      pendencias: [item({ id: 3, codigo_projeto: 'S3', segmento: 'Governo Estadual', descricao_motivos: ['Segmento diferente de Corporativo e de Governo'] })],
    }));
    svc.relatorioSituacoes.mockImplementation(() => ok({
      conversao_executada: false, conversao_executada_em: null,
      casos: [item({ id: 8, codigo_projeto: 'PAU1', status: 'PAUSADO', descricao_motivos: ['Pausado passa a Bloqueado'] })],
      pendencias: [
        item({ id: 4, codigo_projeto: 'N1', nome_projeto: 'Projeto Norte', descricao_motivos: ['Nome repetido na empresa, sem diferenciar maiúsculas'] }),
        item({ id: 5, codigo_projeto: 'PRJNORTE001', descricao_motivos: ['Código com mais de 10 caracteres'] }),
      ],
    }));
    renderPage();

    expect(await screen.findByText('Governo Estadual')).toBeInTheDocument();
    expect(screen.getByText('Segmento diferente de Corporativo e de Governo')).toBeInTheDocument();
    expect(screen.getByText('Nome repetido na empresa, sem diferenciar maiúsculas')).toBeInTheDocument();
    expect(screen.getByText('Código com mais de 10 caracteres')).toBeInTheDocument();
    expect(screen.getByText('Pausado passa a Bloqueado')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Executar conversão do Segmento' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Executar conversão das situações' })).not.toBeInTheDocument();
  });

  it('sem pendência: confirma e executa a conversão das situações', async () => {
    svc.converterSituacoes.mockImplementation(() => ok({ projetos_convertidos: 3, permaneceram_excluidos: 1, executada_em: '2026-11-30T18:00:00' }));
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Executar conversão das situações' }));
    const confirmar = await screen.findAllByRole('button', { name: 'Executar conversão' });
    fireEvent.click(confirmar[confirmar.length - 1]);
    await waitFor(() => expect(svc.converterSituacoes).toHaveBeenCalled());
    await waitFor(() => expect(notify.success).toHaveBeenCalledWith('Conversão das situações executada: 3 projetos convertidos.'));
  });

  it('já executadas: mostra as datas', async () => {
    svc.relatorioSegmento.mockImplementation(() => ok({ conversao_executada: true, conversao_executada_em: '2026-11-30T18:00:00', a_converter: 0, pendencias: [] }));
    svc.relatorioSituacoes.mockImplementation(() => ok({ conversao_executada: true, conversao_executada_em: '2026-11-30T18:05:00', casos: [], pendencias: [] }));
    renderPage();
    expect(await screen.findAllByText(/Conversão executada em 30\/11\/2026/)).toHaveLength(2);
  });

  it('só para o administrador global', () => {
    auth.isGlobalAdmin = false;
    renderPage();
    expect(screen.getByText('Acesso restrito ao administrador global.')).toBeInTheDocument();
    expect(svc.relatorioSegmento).not.toHaveBeenCalled();
  });
});
