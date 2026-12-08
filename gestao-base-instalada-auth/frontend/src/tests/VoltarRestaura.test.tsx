/**
 * "Voltar" que devolve a tela de origem como estava: pilha de navegação,
 * link do cabeçalho e retrato da lista (useRestorableState).
 */
import { beforeEach, describe, expect, it } from 'vitest';
import { fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes, useNavigate } from 'react-router-dom';
import { PageHeader } from '../components/ui';
import { clearNavigationHistory, previousVisit, recordVisit, RETURN_STATE } from '../navigation/backNavigation';
import { useRestorableState } from '../hooks/useRestorableState';

beforeEach(() => {
  clearNavigationHistory();
  sessionStorage.clear();
  localStorage.setItem('active_bu_id', '1');
});

describe('pilha de navegação', () => {
  it('a origem é a tela anterior; filtros na mesma tela só atualizam o endereço', () => {
    recordVisit('/ativos', '/ativos', false);
    recordVisit('/ativos', '/ativos?x=1', false);
    recordVisit('/ativos/5/dossie', '/ativos/5/dossie', false);
    expect(previousVisit('/ativos/5/dossie')).toEqual({ path: '/ativos', url: '/ativos?x=1' });
  });

  it('voltar não cria ciclo: A → B → C, volta para B, a origem de B continua A', () => {
    recordVisit('/a', '/a', false);
    recordVisit('/b', '/b', false);
    recordVisit('/c', '/c', false);
    recordVisit('/b', '/b', true);
    expect(previousVisit('/b')?.path).toBe('/a');
  });

  it('no 1º render da tela nova (antes de registrar), a origem é o topo', () => {
    recordVisit('/base-instalada/geral', '/base-instalada/geral?status=PENDENTE', false);
    expect(previousVisit('/ativos/1/dossie')?.url).toBe('/base-instalada/geral?status=PENDENTE');
  });
});

describe('PageHeader — Voltar', () => {
  const renderAt = (path: string) => render(
    <MemoryRouter initialEntries={[path]}>
      <PageHeader title="Dossiê do ativo" back={{ to: '/ativos', label: 'Voltar para Ativos' }} />
    </MemoryRouter>,
  );

  it('sem histórico: rota-mãe', () => {
    renderAt('/ativos/1/dossie');
    expect(screen.getByRole('link', { name: 'Voltar para Ativos' })).toHaveAttribute('href', '/ativos');
  });

  it('veio da própria lista: mesmo rótulo, endereço com os filtros', () => {
    recordVisit('/ativos', '/ativos?status=ATIVO', false);
    renderAt('/ativos/1/dossie');
    expect(screen.getByRole('link', { name: 'Voltar para Ativos' })).toHaveAttribute('href', '/ativos?status=ATIVO');
  });

  it('veio de outra tela: volta para ela, com o nome dela', () => {
    recordVisit('/base-instalada/geral', '/base-instalada/geral?status=PENDENTE&ativo=1', false);
    renderAt('/ativos/1/dossie');
    expect(screen.getByRole('link', { name: 'Voltar para Visão geral' }))
      .toHaveAttribute('href', '/base-instalada/geral?status=PENDENTE&ativo=1');
  });
});

describe('useRestorableState', () => {
  function Lista() {
    const [page, setPage] = useRestorableState('teste', 'page', 1);
    const navigate = useNavigate();
    return (
      <div>
        <output aria-label="página">{page}</output>
        <button type="button" onClick={() => setPage(3)}>Ir para 3</button>
        <button type="button" onClick={() => navigate('/detalhe')}>Abrir</button>
      </div>
    );
  }
  function Detalhe() {
    const navigate = useNavigate();
    return (
      <div>
        <button type="button" onClick={() => navigate('/lista', { state: RETURN_STATE })}>Voltar</button>
        <button type="button" onClick={() => navigate('/lista')}>Menu</button>
      </div>
    );
  }
  const app = () => render(
    <MemoryRouter initialEntries={['/lista']}>
      <Routes>
        <Route path="/lista" element={<Lista />} />
        <Route path="/detalhe" element={<Detalhe />} />
      </Routes>
    </MemoryRouter>,
  );

  it('ao voltar, a lista reabre como estava', () => {
    app();
    fireEvent.click(screen.getByRole('button', { name: 'Ir para 3' }));
    fireEvent.click(screen.getByRole('button', { name: 'Abrir' }));
    fireEvent.click(screen.getByRole('button', { name: 'Voltar' }));
    expect(screen.getByLabelText('página')).toHaveTextContent('3');
  });

  it('entrando pelo menu, começa limpa', () => {
    app();
    fireEvent.click(screen.getByRole('button', { name: 'Ir para 3' }));
    fireEvent.click(screen.getByRole('button', { name: 'Abrir' }));
    fireEvent.click(screen.getByRole('button', { name: 'Menu' }));
    expect(screen.getByLabelText('página')).toHaveTextContent('1');
  });
});
