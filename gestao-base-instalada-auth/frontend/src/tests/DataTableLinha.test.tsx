/** Clique e Enter na linha abrem o detalhe, com as exceções de quem está copiando ou clicando num controle. */
import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen } from '@testing-library/react';
import { DataTable, type DataTableColumn } from '../components/ui';
import { setupUser } from './userEvent';

interface Row { id: number; nome: string }
const rows: Row[] = [{ id: 1, nome: 'Switch Nokia' }];
const columns: DataTableColumn<Row>[] = [
  { id: 'nome', header: 'Nome', accessor: r => r.nome },
  { id: 'acoes', header: 'Ações', actions: true, cell: () => <button type="button">Excluir</button> },
];

function renderTable(onRowClick = vi.fn()) {
  render(<DataTable caption="Lista" data={rows} columns={columns} getRowId={r => String(r.id)} onRowClick={onRowClick} rowLabel={r => `Abrir ${r.nome}`} />);
  return { onRowClick, row: screen.getByRole('row', { name: 'Abrir Switch Nokia' }) };
}

afterEach(() => { window.getSelection()?.removeAllRanges(); });

describe('DataTable — abrir pela linha', () => {
  it('clique simples abre', () => {
    const { onRowClick } = renderTable();
    fireEvent.click(screen.getByText('Switch Nokia'));
    expect(onRowClick).toHaveBeenCalledWith(rows[0]);
  });

  it('a linha recebe foco pelo Tab e Enter abre (teclado real)', async () => {
    const user = setupUser();
    const { onRowClick, row } = renderTable();
    await user.tab();
    expect(row).toHaveFocus();
    await user.keyboard('{Enter}');
    expect(onRowClick).toHaveBeenCalledTimes(1);
  });

  it('Tab segue para o botão da linha e Enter nele não abre a linha', async () => {
    const user = setupUser();
    const { onRowClick } = renderTable();
    await user.tab();
    await user.tab();
    expect(screen.getByRole('button', { name: 'Excluir' })).toHaveFocus();
    await user.keyboard('{Enter}');
    expect(onRowClick).not.toHaveBeenCalled();
  });

  it('com Ctrl, Shift ou ⌘ não abre (a pessoa quer outra coisa)', () => {
    const { onRowClick } = renderTable();
    const cell = screen.getByText('Switch Nokia');
    fireEvent.click(cell, { ctrlKey: true });
    fireEvent.click(cell, { shiftKey: true });
    fireEvent.click(cell, { metaKey: true });
    expect(onRowClick).not.toHaveBeenCalled();
  });

  it('clique num botão da linha não abre', () => {
    const { onRowClick } = renderTable();
    fireEvent.click(screen.getByRole('button', { name: 'Excluir' }));
    expect(onRowClick).not.toHaveBeenCalled();
  });

  it('clique que termina com texto selecionado não abre (está copiando)', () => {
    const { onRowClick } = renderTable();
    const cell = screen.getByText('Switch Nokia');
    const range = document.createRange();
    range.selectNodeContents(cell);
    window.getSelection()?.addRange(range);
    fireEvent.click(cell);
    expect(onRowClick).not.toHaveBeenCalled();
  });

  it('Enter num controle da linha não abre a linha', () => {
    const { onRowClick } = renderTable();
    fireEvent.keyDown(screen.getByRole('button', { name: 'Excluir' }), { key: 'Enter' });
    expect(onRowClick).not.toHaveBeenCalled();
  });
});
