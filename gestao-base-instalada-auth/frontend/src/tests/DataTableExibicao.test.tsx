/** Menu "Exibição" da tabela: colunas visíveis e densidade, guardados na conta. */
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { DataTable, TablePreferencesProvider, type DataTableColumn } from '../components/ui';
import { AppToaster } from '../components/ui/Toast';

const service = vi.hoisted(() => ({
  getTablePreferences: vi.fn(),
  saveTablePreference: vi.fn(),
}));
vi.mock('../services/listPreferencesService', () => ({ listPreferencesService: service }));

interface Row { id: number; nome: string; cnpj: string; cidade: string }
const rows: Row[] = [{ id: 1, nome: 'Acme', cnpj: '11.222.333/0001-81', cidade: 'Campinas' }];
const columns: DataTableColumn<Row>[] = [
  { id: 'nome', header: 'Nome', accessor: r => r.nome },
  { id: 'cnpj', header: 'CNPJ', accessor: r => r.cnpj },
  { id: 'cidade', header: 'Cidade', accessor: r => r.cidade },
  { id: 'acoes', header: 'Ações', actions: true, cell: () => <button type="button">Editar</button> },
];

const table = () => <DataTable caption="Lista" tableKey="clientes" data={rows} columns={columns} getRowId={r => String(r.id)} />;

async function openMenu() {
  fireEvent.keyDown(screen.getByRole('button', { name: 'Exibição' }), { key: 'ArrowDown' });
  return screen.findByRole('menu');
}

beforeEach(() => {
  vi.clearAllMocks();
  service.getTablePreferences.mockResolvedValue({ data: { data: {} } });
  service.saveTablePreference.mockResolvedValue({ data: { success: true } });
});

describe('DataTable — Exibição', () => {
  it('lista só as colunas que podem ser ocultadas (não a 1ª nem "Ações")', async () => {
    render(table());
    const menu = await openMenu();
    expect(within(menu).getAllByRole('menuitemcheckbox').map(i => i.textContent)).toEqual(['CNPJ', 'Cidade']);
  });

  it('desmarcar oculta a coluna; densidade compacta reduz as linhas', async () => {
    render(table());
    const menu = await openMenu();
    fireEvent.click(within(menu).getByRole('menuitemcheckbox', { name: 'CNPJ' }));
    expect(screen.queryByRole('columnheader', { name: 'CNPJ' })).not.toBeInTheDocument();
    fireEvent.click(within(menu).getByRole('menuitemradio', { name: 'Compacta' }));
    expect(screen.getByRole('cell', { name: 'Acme' }).className).toContain('py-1.5');
  });

  it('com a conta: aplica o que estava salvo e grava a mudança', async () => {
    service.getTablePreferences.mockResolvedValue({ data: { data: { clientes: { hiddenColumns: ['cidade'], density: 'comfortable' } } } });
    render(<TablePreferencesProvider>{table()}</TablePreferencesProvider>);
    await waitFor(() => expect(screen.queryByRole('columnheader', { name: 'Cidade' })).not.toBeInTheDocument());
    const menu = await openMenu();
    fireEvent.click(within(menu).getByRole('menuitemcheckbox', { name: 'CNPJ' }));
    expect(service.saveTablePreference).toHaveBeenCalledWith('clientes', { hiddenColumns: ['cidade', 'cnpj'], density: 'comfortable' });
  });

  it('coluna nova (não está entre as ocultas salvas) aparece', async () => {
    service.getTablePreferences.mockResolvedValue({ data: { data: { clientes: { hiddenColumns: ['coluna-antiga'], density: 'comfortable' } } } });
    render(<TablePreferencesProvider>{table()}</TablePreferencesProvider>);
    await waitFor(() => expect(service.getTablePreferences).toHaveBeenCalled());
    expect(screen.getByRole('columnheader', { name: 'Cidade' })).toBeInTheDocument();
  });

  it('se a gravação falhar, vale até sair e avisa uma vez', async () => {
    service.saveTablePreference.mockRejectedValue(new Error('503'));
    render(<><AppToaster /><TablePreferencesProvider>{table()}</TablePreferencesProvider></>);
    const menu = await openMenu();
    fireEvent.click(within(menu).getByRole('menuitemcheckbox', { name: 'CNPJ' }));
    expect(await screen.findByText(/vale até você sair/)).toBeInTheDocument();
    expect(screen.queryByRole('columnheader', { name: 'CNPJ' })).not.toBeInTheDocument();
  });
});
