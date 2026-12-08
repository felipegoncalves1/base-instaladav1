import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, waitFor, fireEvent } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { IntegracoesEscopo } from '../pages/IntegracoesEscopo';

vi.mock('../context/AuthContext', () => ({ useAuth: vi.fn() }));
vi.mock('../services/integracoesService', () => ({
  integracoesService: {
    listImports: vi.fn(),
    listEscopoItens: vi.fn(),
    getImport: vi.fn(),
    reparar: vi.fn(),
  },
}));

import { useAuth } from '../context/AuthContext';
import { integracoesService } from '../services/integracoesService';

const WITH_PERM = [{ module_name: 'integracoes', can_read: true, can_create: true, can_update: true, can_delete: false }];
const NO_PERM: any[] = [];

function renderPage() {
  return render(<MemoryRouter><IntegracoesEscopo /></MemoryRouter>);
}

describe('IntegracoesEscopo — segurança operacional', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(useAuth).mockReturnValue({
      user: { name: 'Admin', login: 'admin' },
      permissions: WITH_PERM,
      logout: vi.fn(),
      selectBU: vi.fn(),
      requiresBusinessUnitSelection: false,
      token: 'tok',
      loading: false,
      sessionInactivityMinutes: 30,
    } as any);

    vi.mocked(integracoesService.listImports).mockResolvedValue({
      data: {
        data: {
          data: [{
            id: 1,
            flow_type: 'ESCOPO_CONTRATADO',
            source_system: 'ERP',
            external_id: 'EXT-1',
            correlation_id: 'corr-1',
            status: 'PROCESSADO',
            description: 'authorization=Bearer abc123 token=tok-123',
            total_items: 1,
            processed_items: 1,
            failed_items: 0,
            requested_by: 1,
            received_at: '2026-01-01T10:00:00Z',
            processed_at: '2026-01-01T10:05:00Z',
            created_at: '2026-01-01T10:00:00Z',
            total_ativos_criados: 1,
            total_ciclos_criados: 1,
          }],
          total: 1,
        },
      },
    } as any);

    vi.mocked(integracoesService.listEscopoItens).mockResolvedValue({
      data: {
        data: {
          data: [],
          total: 0,
        },
      },
    } as any);
  });

  it('bloqueia acesso sem permissão de leitura', async () => {
    vi.mocked(useAuth).mockReturnValue({
      user: { name: 'Viewer', login: 'viewer' },
      permissions: NO_PERM,
      logout: vi.fn(),
      selectBU: vi.fn(),
      requiresBusinessUnitSelection: false,
      token: 'tok',
      loading: false,
      sessionInactivityMinutes: 30,
    } as any);

    renderPage();
    await waitFor(() => expect(screen.getByText(/Sem permissão para visualizar integrações/i)).toBeInTheDocument());
  });

  it('não exibe authorization/token em detalhe técnico', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('ERP')).toBeInTheDocument());

    fireEvent.click(screen.getByText('ERP'));
    // Abas acessíveis (Radix): a troca acontece no mousedown/teclado
    fireEvent.mouseDown(await screen.findByRole('tab', { name: /informações/i }));

    await waitFor(() => expect(screen.getByText(/authorization=\*\*\*MASKED\*\*\*/i)).toBeInTheDocument());
    expect(screen.queryByText(/Bearer abc123/i)).not.toBeInTheDocument();
    expect(screen.queryByText(/tok-123/i)).not.toBeInTheDocument();
  });

  it('detalhe do lote abre pelo teclado (botão na linha) e as abas expõem aria-selected', async () => {
    renderPage();
    const botao = await screen.findByRole('button', { name: 'Ver detalhes do lote #1' });
    fireEvent.click(botao);

    const abaItens = await screen.findByRole('tab', { name: /Itens/ });
    expect(abaItens).toHaveAttribute('aria-selected', 'true');
    expect(screen.getByRole('tab', { name: /informações/i })).toHaveAttribute('aria-selected', 'false');
    expect(integracoesService.listEscopoItens).toHaveBeenCalledWith({ import_id: 1, page: 1, pageSize: 20 });
    expect(await screen.findByText('Nenhum item registrado.')).toBeInTheDocument();
  });

  // AJ-API-01 (bloco B08): o item mostra a loja (Cliente) — Código de Terceiros, Nome Fantasia, cidade/UF — no lugar da Localidade.
  it('os itens do lote mostram a loja, sem a coluna Localidade', async () => {
    vi.mocked(integracoesService.listEscopoItens).mockResolvedValue({ data: { data: { data: [{
      id: 5, integration_import_id: 1, external_item_id: 'IT-1', cliente_id: 7, projeto_id: 3, contrato_id: null, modelo_ativo_id: null,
      fabricante_id: null, tipo_ativo_id: null, tecnologia_id: null, part_number: null, codigo_terceiros_modelo: null, quantidade_contratada: 2,
      quantidade_implantada: 0, quantidade_pendente: 2, status: 'PENDENTE', observacao: null, error_message: null, created_at: '2026-01-01T10:00:00Z',
      loja_codigo_terceiros: '000244/04', loja_nome_fantasia: 'Loja Centro', cidade: 'Recife', uf: 'PE',
    }], total: 1 } } } as any);
    renderPage();
    fireEvent.click(await screen.findByRole('button', { name: 'Ver detalhes do lote #1' }));
    expect(await screen.findByText('000244/04 — Loja Centro')).toBeInTheDocument();
    expect(screen.getByText('Recife / PE')).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Loja' })).toBeInTheDocument();
    expect(screen.queryByRole('columnheader', { name: 'Localidade' })).not.toBeInTheDocument();
  });

  it('filtros têm rótulos e termos em pt-BR (sem "External ID"/"Source system")', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('ERP')).toBeInTheDocument());
    // Busca única (ID externo, sistema de origem, correlação, descrição) + Status; o período fica em "Mais filtros".
    expect(screen.getByRole('searchbox', { name: 'Buscar importações' }))
      .toHaveAttribute('placeholder', 'ID externo, sistema de origem, ID de correlação ou descrição...');
    expect(screen.queryByLabelText('Sistema de origem')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Recebido em (de)')).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /^Mais filtros/ }));
    expect(screen.getByLabelText('Recebido em (de)')).toBeInTheDocument();
    expect(screen.queryByPlaceholderText(/External ID/)).not.toBeInTheDocument();
    expect(screen.queryByText(/Source system/i)).not.toBeInTheDocument();
    // status com rótulo do registro
    expect(screen.getAllByText('Processado').length).toBeGreaterThan(0);
  });

  it('busca única usa debounce e envia "search" à API', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('ERP')).toBeInTheDocument());
    fireEvent.change(screen.getByRole('searchbox', { name: 'Buscar importações' }), { target: { value: 'EXT-9' } });
    await waitFor(() => expect(integracoesService.listImports).toHaveBeenLastCalledWith(expect.objectContaining({ search: 'EXT-9', page: 1 })));
    const ultima = vi.mocked(integracoesService.listImports).mock.calls.at(-1)?.[0];
    expect(ultima?.external_id).toBeUndefined();
    expect(ultima?.source_system).toBeUndefined();
  });

  it('padrão de filtros: o período conta no botão "Mais filtros" e "Limpar todos os filtros" limpa a busca, o Status e o período', async () => {
    renderPage();
    await waitFor(() => expect(screen.getByText('ERP')).toBeInTheDocument());
    const mais = screen.getByRole('button', { name: /^Mais filtros/ });
    fireEvent.click(mais);
    fireEvent.change(screen.getByLabelText('Recebido em (de)'), { target: { value: '2026-01-01' } });
    await waitFor(() => expect(integracoesService.listImports).toHaveBeenLastCalledWith(expect.objectContaining({ data_inicio: '2026-01-01' })));
    expect(mais).toHaveAccessibleName('Mais filtros, 1 filtro aplicado');
    fireEvent.change(screen.getByLabelText('Status'), { target: { value: 'PROCESSADO' } });
    fireEvent.click(screen.getByRole('button', { name: 'Limpar todos os filtros' }));
    await waitFor(() => expect(integracoesService.listImports).toHaveBeenLastCalledWith(
      expect.objectContaining({ data_inicio: undefined, status: undefined, search: undefined })));
    expect(mais).toHaveAccessibleName('Mais filtros');
  });

  it('erro de carregamento oferece "Tentar novamente"', async () => {
    vi.mocked(integracoesService.listImports).mockRejectedValueOnce(new Error('falha'));
    renderPage();
    expect(await screen.findByText('Não foi possível carregar as importações.')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Tentar novamente' }));
    await waitFor(() => expect(screen.getByText('ERP')).toBeInTheDocument());
  });

  it('bloco B15 (ABI-16): aberta pela pendência (?importacao=), a importação com erro abre no detalhe com "Reparar", que chama o reparo', async () => {
    const comErro = {
      id: 7, flow_type: 'ESCOPO_CONTRATADO', source_system: 'PROTHEUS', external_id: 'LOTE-7', correlation_id: null, status: 'PROCESSADO_COM_ERROS',
      description: null, total_items: 2, processed_items: 1, failed_items: 1, requested_by: 1, received_at: null, processed_at: null,
      created_at: '2026-12-01T10:00:00Z',
    };
    vi.mocked(integracoesService.getImport).mockResolvedValue({ data: { data: comErro } } as any);
    vi.mocked(integracoesService.reparar).mockResolvedValue({ data: { success: true } } as any);
    render(<MemoryRouter initialEntries={['/integracoes/escopo-contratado?importacao=7']}><IntegracoesEscopo /></MemoryRouter>);
    expect(await screen.findByRole('heading', { name: 'PROTHEUS' })).toBeInTheDocument();
    expect(integracoesService.getImport).toHaveBeenCalledWith(7);
    await waitFor(() => expect(integracoesService.listEscopoItens).toHaveBeenCalledWith(expect.objectContaining({ import_id: 7 })));
    fireEvent.click(screen.getByRole('button', { name: 'Reparar' }));
    await waitFor(() => expect(integracoesService.reparar).toHaveBeenCalledWith(7));
  });
});
