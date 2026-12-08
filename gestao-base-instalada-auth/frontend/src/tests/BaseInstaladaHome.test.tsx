import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { BaseInstaladaHome } from '../pages/BaseInstaladaHome';

/** Projeto ativo da sessão (AJ-BI-02, bloco B09): null = "Todos os Projetos". */
const sessao = vi.hoisted(() => ({ activeProject: null as null | { id: number; codigo: string; nome: string; label: string } }));

vi.mock('../context/AuthContext', () => ({
  useAuth: () => ({
    activeProject: sessao.activeProject,
    activeBU: { business_unit_id: 1, business_unit_name: 'BU Teste' },
    permissions: [{ module_name: 'base_instalada', can_read: true, can_create: true, can_update: true, can_delete: true }],
  }),
}));

vi.mock('../services/api', () => ({ default: { get: vi.fn() } }));

import api from '../services/api';

const PROJETOS = [
  {
    id: 515, codigo_projeto: '000030002', nome_projeto: 'ATACADÃO', projeto_status: 'ATIVO',
    cnpjs: ['12345678000190'], clientes_nomes: 'Atacadão S.A.',
    contagem: { pendente: 2, em_implantacao: 0, ativo: 5, em_processo_devolucao: 0, total: 7 },
  },
  {
    id: 516, codigo_projeto: '000040001', nome_projeto: 'Rede Varejo Sul', projeto_status: 'ATIVO',
    cnpjs: ['99888777000166'], clientes_nomes: 'Varejo Sul Ltda',
    contagem: { pendente: 0, em_implantacao: 1, ativo: 0, em_processo_devolucao: 0, total: 1 },
  },
];

function renderPage() {
  return render(<MemoryRouter><BaseInstaladaHome /></MemoryRouter>);
}

beforeEach(() => {
  vi.clearAllMocks();
  sessao.activeProject = null;
  vi.mocked(api.get).mockResolvedValue({ data: { data: PROJETOS } });
});

describe('BaseInstaladaHome — grade de projetos', () => {
  it('tem h1 único e atalho direto para a visão geral (UX-041)', async () => {
    renderPage();
    expect(screen.getByRole('heading', { level: 1, name: 'Base Instalada' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Ver toda a base' })).toHaveAttribute('href', '/base-instalada/geral');
    await waitFor(() => expect(screen.getByText('ATACADÃO')).toBeInTheDocument());
  });

  it('cartão do projeto é um link para a visão do projeto e mostra contagens por status com rótulo', async () => {
    renderPage();
    const titulo = await screen.findByText('ATACADÃO');
    expect(titulo.closest('a')).toHaveAttribute('href', '/base-instalada/projeto/515');
    expect(screen.getByText('5 ativo')).toBeInTheDocument();
    expect(screen.getByText('2 pendente')).toBeInTheDocument();
    expect(screen.getByText('1 em implantação')).toBeInTheDocument();
  });

  it('busca ignora acentos (UX-031)', async () => {
    renderPage();
    await screen.findByText('ATACADÃO');
    fireEvent.change(screen.getByLabelText('Buscar projetos'), { target: { value: 'atacadao' } });
    await waitFor(() => expect(screen.queryByText('Rede Varejo Sul')).not.toBeInTheDocument());
    expect(screen.getByText('ATACADÃO')).toBeInTheDocument();
  });

  it('busca por CNPJ com máscara', async () => {
    renderPage();
    await screen.findByText('ATACADÃO');
    fireEvent.change(screen.getByLabelText('Buscar projetos'), { target: { value: '99.888.777' } });
    await waitFor(() => expect(screen.queryByText('ATACADÃO')).not.toBeInTheDocument());
    expect(screen.getByText('Rede Varejo Sul')).toBeInTheDocument();
  });

  it('busca sem resultado oferece "Limpar busca"', async () => {
    renderPage();
    await screen.findByText('ATACADÃO');
    fireEvent.change(screen.getByLabelText('Buscar projetos'), { target: { value: 'inexistente' } });
    expect(await screen.findByText('Nenhum projeto encontrado para essa busca.')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Limpar busca' }));
    expect(await screen.findByText('ATACADÃO')).toBeInTheDocument();
  });

  it('erro ao carregar mostra "Tentar novamente"', async () => {
    vi.mocked(api.get).mockRejectedValueOnce(new Error('falha'));
    renderPage();
    expect(await screen.findByText('Não foi possível carregar os projetos.')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Tentar novamente' }));
    expect(await screen.findByText('ATACADÃO')).toBeInTheDocument();
  });
});

describe('BaseInstaladaHome — Projeto ativo (AJ-BI-02)', () => {
  it('com Projeto ativo, abre direto na Base Instalada dele, sem a escolha do Projeto', async () => {
    sessao.activeProject = { id: 515, codigo: '000030002', nome: 'ATACADÃO', label: '000030002 - ATACADÃO' };
    render(
      <MemoryRouter initialEntries={['/base-instalada']}>
        <Routes>
          <Route path="/base-instalada" element={<BaseInstaladaHome />} />
          <Route path="/base-instalada/projeto/:projectId" element={<p>Visão do projeto aberta</p>} />
        </Routes>
      </MemoryRouter>,
    );
    expect(await screen.findByText('Visão do projeto aberta')).toBeInTheDocument();
    expect(screen.queryByText(/Selecione um projeto/)).not.toBeInTheDocument();
    expect(api.get).not.toHaveBeenCalled();
  });

  it('com "Todos os Projetos", pede o Projeto entre os da abrangência', async () => {
    renderPage();
    expect(screen.getByText('Selecione um projeto da sua abrangência para ver os equipamentos instalados e seus ciclos, ou consulte toda a base.')).toBeInTheDocument();
    expect(await screen.findByText('ATACADÃO')).toBeInTheDocument();
  });
});
