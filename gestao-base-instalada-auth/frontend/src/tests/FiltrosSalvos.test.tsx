/** Filtros salvos na conta: aplicar, salvar, padrão da tela e excluir. */
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { SavedFiltersControl } from '../components/SavedFiltersControl';
import { RETURN_STATE } from '../navigation/backNavigation';

const service = vi.hoisted(() => ({
  listSavedFilters: vi.fn(),
  createSavedFilter: vi.fn(),
  updateSavedFilter: vi.fn(),
  deleteSavedFilter: vi.fn(),
}));
vi.mock('../services/listPreferencesService', () => ({ listPreferencesService: service }));

const PENDENTES = { id: 1, screenKey: 'tela', name: 'Pendentes', query: 'status=PENDENTE', isDefault: false };
const PADRAO = { id: 2, screenKey: 'tela', name: 'Meu padrão', query: 'situacao=ATIVO', isDefault: true };

function renderControl(currentQuery = '', onApply = vi.fn(), state?: unknown) {
  render(
    <MemoryRouter initialEntries={[{ pathname: '/tela', state }]}>
      <SavedFiltersControl screenKey="tela" currentQuery={currentQuery} onApply={onApply} />
    </MemoryRouter>,
  );
  return onApply;
}

const openMenu = async () => {
  fireEvent.keyDown(await screen.findByRole('button', { name: /Filtros salvos|Filtro:/ }), { key: 'ArrowDown' });
  return screen.findByRole('menu');
};

beforeEach(() => {
  vi.clearAllMocks();
  service.listSavedFilters.mockResolvedValue({ data: { data: [PENDENTES] } });
  service.createSavedFilter.mockResolvedValue({ data: { data: {} } });
  service.updateSavedFilter.mockResolvedValue({ data: { data: {} } });
  service.deleteSavedFilter.mockResolvedValue({ data: { success: true } });
});

describe('SavedFiltersControl', () => {
  it('aplica um filtro salvo', async () => {
    const onApply = renderControl();
    const menu = await openMenu();
    fireEvent.click(await within(menu).findByRole('menuitem', { name: /Pendentes/ }));
    expect(onApply).toHaveBeenCalledWith('status=PENDENTE');
  });

  it('o botão mostra o nome do filtro quando ele é o aplicado', async () => {
    renderControl('status=PENDENTE');
    expect(await screen.findByRole('button', { name: 'Filtro: Pendentes' })).toBeInTheDocument();
  });

  it('sem filtros aplicados, "Salvar filtro atual" fica indisponível', async () => {
    renderControl('');
    const menu = await openMenu();
    expect(within(menu).getByRole('menuitem', { name: /Salvar filtro atual/ })).toHaveAttribute('aria-disabled', 'true');
  });

  it('salva o filtro atual com nome e "padrão da tela"', async () => {
    renderControl('status=ATIVO&cliente=7');
    const menu = await openMenu();
    fireEvent.click(within(menu).getByRole('menuitem', { name: /Salvar filtro atual/ }));
    const dialog = await screen.findByRole('dialog', { name: 'Salvar filtro' });
    fireEvent.change(within(dialog).getByLabelText(/Nome do filtro/), { target: { value: 'Ativos do cliente' } });
    fireEvent.click(within(dialog).getByLabelText(/Usar como padrão/));
    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar filtro' }));
    await waitFor(() => expect(service.createSavedFilter).toHaveBeenCalledWith({
      screen: 'tela', name: 'Ativos do cliente', query: 'status=ATIVO&cliente=7', isDefault: true,
    }));
  });

  it('nome repetido: a mensagem da API aparece no campo', async () => {
    service.createSavedFilter.mockRejectedValue({ response: { status: 409, data: { error: 'Já existe.', errorDetails: [{ field: 'name', message: 'Já existe um filtro com este nome nesta tela.' }] } } });
    renderControl('status=ATIVO');
    const menu = await openMenu();
    fireEvent.click(within(menu).getByRole('menuitem', { name: /Salvar filtro atual/ }));
    const dialog = await screen.findByRole('dialog', { name: 'Salvar filtro' });
    fireEvent.change(within(dialog).getByLabelText(/Nome do filtro/), { target: { value: 'Pendentes' } });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Salvar filtro' }));
    expect(await within(dialog).findByText('Já existe um filtro com este nome nesta tela.')).toBeInTheDocument();
  });

  it('abre a tela sem filtros: aplica o padrão', async () => {
    service.listSavedFilters.mockResolvedValue({ data: { data: [PENDENTES, PADRAO] } });
    const onApply = renderControl('');
    await waitFor(() => expect(onApply).toHaveBeenCalledWith('situacao=ATIVO'));
  });

  it('com filtro no endereço ou ao voltar: o padrão NÃO é aplicado', async () => {
    service.listSavedFilters.mockResolvedValue({ data: { data: [PADRAO] } });
    const comFiltro = renderControl('status=PENDENTE');
    await waitFor(() => expect(service.listSavedFilters).toHaveBeenCalled());
    expect(comFiltro).not.toHaveBeenCalled();
  });

  it('ao voltar ("Voltar" do cabeçalho), o padrão não substitui o que estava', async () => {
    service.listSavedFilters.mockResolvedValue({ data: { data: [PADRAO] } });
    const onApply = renderControl('', vi.fn(), RETURN_STATE);
    await waitFor(() => expect(service.listSavedFilters).toHaveBeenCalled());
    expect(onApply).not.toHaveBeenCalled();
  });

  it('gerenciar: excluir pede confirmação e apaga', async () => {
    renderControl();
    const menu = await openMenu();
    fireEvent.click(await within(menu).findByRole('menuitem', { name: /Gerenciar filtros/ }));
    const dialog = await screen.findByRole('dialog', { name: 'Gerenciar filtros' });
    fireEvent.click(within(dialog).getByRole('button', { name: 'Excluir Pendentes' }));
    const confirm = await screen.findByRole('alertdialog');
    fireEvent.click(within(confirm).getByRole('button', { name: 'Excluir filtro' }));
    await waitFor(() => expect(service.deleteSavedFilter).toHaveBeenCalledWith(1));
  });
});
