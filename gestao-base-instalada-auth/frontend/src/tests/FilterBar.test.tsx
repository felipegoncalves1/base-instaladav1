/**
 * Cabeçalho de filtros das listas (padrão global): busca única, 1 filtro exposto, "Mais filtros" que abre e recolhe o painel na página,
 * contador de filtros aplicados no botão, "Limpar todos os filtros", filtro salvo e restauração ao voltar.
 */
import { useState } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter, Route, Routes, useNavigate } from 'react-router-dom';
import { Field, FilterBar, Input, Select } from '../components/ui';
import { SavedFiltersControl } from '../components/SavedFiltersControl';
import { useRestorableState } from '../hooks/useRestorableState';
import { RETURN_STATE } from '../navigation/backNavigation';

const service = vi.hoisted(() => ({
  listSavedFilters: vi.fn(),
  createSavedFilter: vi.fn(),
  updateSavedFilter: vi.fn(),
  deleteSavedFilter: vi.fn(),
}));
vi.mock('../services/listPreferencesService', () => ({ listPreferencesService: service }));

const STATUS = [{ value: 'ATIVO', label: 'Ativo' }, { value: 'INATIVO', label: 'Inativo' }];

/** Uma lista de exemplo com o estado no retrato (useRestorableState), como as telas. */
function Lista({ withSaved = false }: { withSaved?: boolean }) {
  const [search, setSearch] = useRestorableState('lista-teste', 'search', '');
  const [status, setStatus] = useRestorableState('lista-teste', 'status', '');
  const [cidade, setCidade] = useRestorableState('lista-teste', 'cidade', '');
  const [uf, setUf] = useRestorableState('lista-teste', 'uf', '');
  const navigate = useNavigate();
  const moreCount = [cidade, uf].filter(Boolean).length;
  const query = new URLSearchParams(Object.entries({ search, status, cidade, uf }).filter(([, v]) => v)).toString();
  const applySaved = (q: string) => {
    const p = new URLSearchParams(q);
    setSearch(p.get('search') ?? ''); setStatus(p.get('status') ?? ''); setCidade(p.get('cidade') ?? ''); setUf(p.get('uf') ?? '');
  };
  return (
    <>
      <FilterBar
        restoreKey="lista-teste"
        search={{ label: 'Buscar registros', value: search, onChange: setSearch, placeholder: 'Nome, código...' }}
        primary={<Field label="Status"><Select placeholder="Todos os status" options={STATUS} value={status} onChange={e => setStatus(e.target.value)} /></Field>}
        moreCount={moreCount}
        hasFilters={!!(search || status || moreCount)}
        onClear={() => { setSearch(''); setStatus(''); setCidade(''); setUf(''); }}
        actions={withSaved && <SavedFiltersControl screenKey="lista-teste" currentQuery={query} onApply={applySaved} />}
      >
        <Field label="Cidade">{p => <Input {...p} value={cidade} onChange={e => setCidade(e.target.value)} />}</Field>
        <Field label="UF">{p => <Input {...p} value={uf} onChange={e => setUf(e.target.value)} />}</Field>
      </FilterBar>
      <output aria-label="consulta">{query}</output>
      <button type="button" onClick={() => navigate('/detalhe')}>Abrir detalhe</button>
    </>
  );
}

function Detalhe() {
  const navigate = useNavigate();
  return (
    <>
      <button type="button" onClick={() => navigate('/lista', { state: RETURN_STATE })}>Voltar</button>
      <button type="button" onClick={() => navigate('/lista')}>Menu</button>
    </>
  );
}

const app = (withSaved = false) => render(
  <MemoryRouter initialEntries={['/lista']}>
    <Routes>
      <Route path="/lista" element={<Lista withSaved={withSaved} />} />
      <Route path="/detalhe" element={<Detalhe />} />
    </Routes>
  </MemoryRouter>,
);

const maisFiltros = () => screen.getByRole('button', { name: /^Mais filtros/ });

beforeEach(() => {
  vi.clearAllMocks();
  sessionStorage.clear();
  localStorage.setItem('active_bu_id', '1');
  service.listSavedFilters.mockResolvedValue({ data: { data: [] } });
});

describe('FilterBar', () => {
  it('mostra a busca e o filtro exposto; os demais ficam no painel recolhido', () => {
    app();
    expect(screen.getByRole('searchbox', { name: 'Buscar registros' })).toHaveAttribute('placeholder', 'Nome, código...');
    expect(screen.getByRole('combobox', { name: 'Status' })).toBeInTheDocument();
    expect(maisFiltros()).toHaveAttribute('aria-expanded', 'false');
    expect(screen.queryByLabelText('Cidade')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Limpar todos os filtros' })).not.toBeInTheDocument();
  });

  it('"Mais filtros" abre o painel na página e recolhe pelo mesmo botão', () => {
    app();
    fireEvent.click(maisFiltros());
    expect(maisFiltros()).toHaveAttribute('aria-expanded', 'true');
    const painel = screen.getByRole('group', { name: 'Mais filtros' });
    expect(maisFiltros()).toHaveAttribute('aria-controls', painel.id);
    expect(within(painel).getByLabelText('Cidade')).toBeInTheDocument();
    expect(within(painel).getByLabelText('UF')).toBeInTheDocument();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument(); // painel na página, não modal

    fireEvent.click(maisFiltros());
    expect(maisFiltros()).toHaveAttribute('aria-expanded', 'false');
    expect(screen.queryByLabelText('Cidade')).not.toBeInTheDocument();
  });

  it('o botão mostra quantos filtros do painel estão aplicados, também recolhido', () => {
    app();
    fireEvent.click(maisFiltros());
    fireEvent.change(screen.getByLabelText('Cidade'), { target: { value: 'Campinas' } });
    expect(maisFiltros()).toHaveAccessibleName('Mais filtros, 1 filtro aplicado');
    fireEvent.change(screen.getByLabelText('UF'), { target: { value: 'SP' } });
    expect(maisFiltros()).toHaveAccessibleName('Mais filtros, 2 filtros aplicados');

    fireEvent.click(maisFiltros()); // recolhe
    expect(maisFiltros()).toHaveAttribute('aria-expanded', 'false');
    expect(maisFiltros()).toHaveAccessibleName('Mais filtros, 2 filtros aplicados');
    expect(within(maisFiltros()).getByText('2')).toBeInTheDocument();
  });

  it('busca e filtro exposto não contam no botão, mas habilitam "Limpar todos os filtros"', () => {
    app();
    fireEvent.change(screen.getByRole('searchbox', { name: 'Buscar registros' }), { target: { value: 'abc' } });
    expect(maisFiltros()).toHaveAccessibleName('Mais filtros');
    expect(screen.getByRole('button', { name: 'Limpar todos os filtros' })).toBeInTheDocument();
  });

  it('"Limpar todos os filtros" limpa a busca, o filtro exposto e o painel de uma vez e some', () => {
    app();
    fireEvent.change(screen.getByRole('searchbox', { name: 'Buscar registros' }), { target: { value: 'abc' } });
    fireEvent.change(screen.getByRole('combobox', { name: 'Status' }), { target: { value: 'ATIVO' } });
    fireEvent.click(maisFiltros());
    fireEvent.change(screen.getByLabelText('UF'), { target: { value: 'SP' } });
    expect(screen.getByLabelText('consulta')).toHaveTextContent('search=abc&status=ATIVO&uf=SP');

    fireEvent.click(screen.getByRole('button', { name: 'Limpar todos os filtros' }));
    expect(screen.getByLabelText('consulta')).toHaveTextContent(/^$/);
    expect(screen.getByRole('searchbox', { name: 'Buscar registros' })).toHaveValue('');
    expect(maisFiltros()).toHaveAccessibleName('Mais filtros');
    expect(screen.queryByRole('button', { name: 'Limpar todos os filtros' })).not.toBeInTheDocument();
  });

  it('aplicar um filtro salvo atualiza o indicador do botão', async () => {
    service.listSavedFilters.mockResolvedValue({
      data: { data: [{ id: 1, screenKey: 'lista-teste', name: 'Paulistas', query: 'status=ATIVO&cidade=Campinas&uf=SP', isDefault: false }] },
    });
    app(true);
    fireEvent.keyDown(await screen.findByRole('button', { name: /Filtros salvos/ }), { key: 'ArrowDown' });
    fireEvent.click(await screen.findByRole('menuitem', { name: 'Paulistas' }));
    await waitFor(() => expect(maisFiltros()).toHaveAccessibleName('Mais filtros, 2 filtros aplicados'));
    expect(screen.getByRole('combobox', { name: 'Status' })).toHaveValue('ATIVO');
    expect(screen.getByRole('button', { name: 'Limpar todos os filtros' })).toBeInTheDocument();
  });

  it('ao voltar para a tela, os filtros e o painel aberto voltam como estavam; pelo menu, começa limpa e recolhida', () => {
    app();
    fireEvent.click(maisFiltros());
    fireEvent.change(screen.getByLabelText('Cidade'), { target: { value: 'Campinas' } });
    fireEvent.click(screen.getByRole('button', { name: 'Abrir detalhe' }));
    fireEvent.click(screen.getByRole('button', { name: 'Voltar' }));
    expect(maisFiltros()).toHaveAttribute('aria-expanded', 'true');
    expect(screen.getByLabelText('Cidade')).toHaveValue('Campinas');
    expect(maisFiltros()).toHaveAccessibleName('Mais filtros, 1 filtro aplicado');

    fireEvent.click(screen.getByRole('button', { name: 'Abrir detalhe' }));
    fireEvent.click(screen.getByRole('button', { name: 'Menu' }));
    expect(maisFiltros()).toHaveAttribute('aria-expanded', 'false');
    expect(maisFiltros()).toHaveAccessibleName('Mais filtros');
  });

  it('Enter na busca aplica na hora (onSubmit) sem recarregar a página', () => {
    const onSubmit = vi.fn();
    function Simples() {
      const [v, setV] = useState('x');
      return <FilterBar search={{ label: 'Buscar', value: v, onChange: setV, onSubmit }} hasFilters={!!v} onClear={() => setV('')} />;
    }
    render(<MemoryRouter><Simples /></MemoryRouter>);
    fireEvent.submit(screen.getByRole('search'));
    expect(onSubmit).toHaveBeenCalledTimes(1);
    // Sem painel, não há "Mais filtros".
    expect(screen.queryByRole('button', { name: /Mais filtros/ })).not.toBeInTheDocument();
  });
});
