import React, { useMemo, useState } from 'react';
import {
  createSortedRowModel,
  rowSortingFeature,
  sortFn_alphanumeric,
  sortFn_basic,
  sortFn_datetime,
  tableFeatures,
  useTable,
} from '@tanstack/react-table';
import { ArrowDown, ArrowUp, ArrowUpDown, SlidersHorizontal } from 'lucide-react';
import { cn } from '../../lib/utils';
import { Button } from './Button';
import {
  DropdownMenu, DropdownMenuCheckboxItem, DropdownMenuContent, DropdownMenuLabel, DropdownMenuRadioGroup,
  DropdownMenuRadioItem, DropdownMenuSeparator, DropdownMenuTrigger,
} from './DropdownMenu';
import { useTablePreference } from './tablePreferences';
import type { TableDensity } from '../../services/listPreferencesService';

// ─── Tabela de dados (TanStack Table v9) ─────────────────────────────────────
// Ordenação acessível (aria-sort), coluna "Ações" sempre alinhada à direita e
// com o MESMO cabeçalho/célula para todos os perfis (UX-034), estados de
// carregamento/vazio e aria-busy durante recarga (UX-031).

const features = tableFeatures({
  rowSortingFeature,
  sortedRowModel: createSortedRowModel(),
  sortFns: { alphanumeric: sortFn_alphanumeric, datetime: sortFn_datetime, basic: sortFn_basic },
});

export type SortValue = string | number | Date | null | undefined;

export interface DataTableColumn<T> {
  id: string;
  header: React.ReactNode;
  /** Valor usado para ordenar (e exibido quando não há `cell`). */
  accessor?: (row: T) => SortValue;
  /** Conteúdo da célula. */
  cell?: (row: T) => React.ReactNode;
  sortable?: boolean;
  /** Tipo de ordenação (padrão: texto/número). */
  sortType?: 'alphanumeric' | 'datetime' | 'basic';
  align?: 'left' | 'center' | 'right';
  /** Coluna de ações: alinhada à direita, sem ordenação. */
  actions?: boolean;
  /** Números, códigos e datas com algarismos tabulares. */
  numeric?: boolean;
  className?: string;
  headerClassName?: string;
  /** Largura CSS (ex.: '8rem'). */
  width?: string;
  /** Pode ser ocultada em "Exibição" (padrão: sim; a 1ª coluna e "Ações" nunca). */
  hideable?: boolean;
  /** Nome da coluna no menu "Exibição" quando o cabeçalho não é texto. */
  label?: string;
}

export interface SortingRule {
  id: string;
  desc: boolean;
}

export interface DataTableProps<T> {
  data: T[];
  columns: DataTableColumn<T>[];
  getRowId?: (row: T, index: number) => string;
  /** Legenda da tabela para leitor de tela (ex.: "Lista de ativos"). */
  caption: string;
  /** Primeira carga: mostra linhas-esqueleto. */
  loading?: boolean;
  /** Recarga: mantém as linhas atuais e marca aria-busy (sem piscar). */
  busy?: boolean;
  /** Conteúdo quando não há linhas (ex.: <EmptyState …/>). */
  emptyState?: React.ReactNode;
  /** Ordenação controlada (ex.: ordenação no servidor com manualSorting). */
  sorting?: SortingRule[];
  onSortingChange?: (sorting: SortingRule[]) => void;
  /** A API já devolve os dados ordenados: a tabela só controla o estado. */
  manualSorting?: boolean;
  /**
   * Abrir o detalhe pela linha: clique ou Enter (a linha recebe foco pelo Tab).
   * Não dispara em botões/links/campos da linha, com Ctrl/Shift/Alt/⌘, nem quando
   * a pessoa terminou o clique selecionando texto (está copiando).
   * Mantenha também um link/botão focável na linha.
   */
  onRowClick?: (row: T) => void;
  /** Nome acessível da linha clicável (ex.: row => `Abrir ${row.descricao}`). */
  rowLabel?: (row: T) => string;
  rowClassName?: (row: T) => string | undefined;
  className?: string;
  /**
   * Liga o menu "Exibição" (colunas visíveis e densidade), guardado na conta com
   * esta chave (ex.: "ativos"). Guarda só as colunas ocultas: coluna nova aparece.
   */
  tableKey?: string;
  /** Ações da barra da tabela, à esquerda de "Exibição" (ex.: <ExportButton/>). */
  toolbar?: React.ReactNode;
}

const isHideable = <T,>(col: DataTableColumn<T>, index: number) => index > 0 && !col.actions && col.hideable !== false;
const columnLabel = <T,>(col: DataTableColumn<T>) => col.label ?? (typeof col.header === 'string' ? col.header : col.id);

const DENSITY: Record<TableDensity, { th: string; td: string }> = {
  comfortable: { th: 'py-2.5', td: 'py-2.5' },
  compact: { th: 'py-1.5', td: 'py-1.5' },
};

const alignClass = { left: 'text-left', center: 'text-center', right: 'text-right' } as const;

const INTERACTIVE_SELECTOR = 'a, button, input, select, textarea, label, summary, [role="button"], [role="menuitem"], [role="checkbox"], [role="switch"], [contenteditable="true"]';

/** O evento começou num controle da própria linha (não é "abrir a linha"). */
function fromInteractive(event: React.SyntheticEvent, row: HTMLElement): boolean {
  const target = event.target as HTMLElement | null;
  const control = target?.closest?.(INTERACTIVE_SELECTOR);
  return Boolean(control && control !== row && row.contains(control));
}

function hasTextSelection(): boolean {
  const selection = typeof window !== 'undefined' ? window.getSelection?.() : null;
  return Boolean(selection && !selection.isCollapsed && selection.toString().trim());
}

/** Clique que deve abrir o detalhe (sem modificadores, fora de controles, sem seleção de texto). */
export function shouldOpenRowOnClick(event: React.MouseEvent<HTMLElement>): boolean {
  if (event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return false;
  if (fromInteractive(event, event.currentTarget)) return false;
  return !hasTextSelection();
}

export function DataTable<T>({
  data,
  columns: allColumns,
  getRowId,
  caption,
  loading = false,
  busy = false,
  emptyState,
  sorting: controlledSorting,
  onSortingChange,
  manualSorting = false,
  onRowClick,
  rowLabel,
  rowClassName,
  className,
  tableKey,
  toolbar,
}: DataTableProps<T>) {
  const [preference, setPreference] = useTablePreference(tableKey);
  const hidden = preference.hiddenColumns;
  const density = DENSITY[preference.density] ?? DENSITY.comfortable;
  const columns = useMemo(
    () => (tableKey ? allColumns.filter((col, i) => !isHideable(col, i) || !hidden.includes(col.id)) : allColumns),
    [allColumns, hidden, tableKey],
  );
  const toggleColumn = (id: string, visible: boolean) =>
    setPreference({ ...preference, hiddenColumns: visible ? hidden.filter(h => h !== id) : [...hidden, id] });

  const [internalSorting, setInternalSorting] = useState<SortingRule[]>([]);
  const sorting = controlledSorting ?? internalSorting;

  const tableColumns = useMemo(
    () =>
      columns.map(col => ({
        id: col.id,
        accessorFn: col.accessor ? (row: T) => col.accessor!(row) ?? '' : () => '',
        enableSorting: !!col.sortable && !col.actions && !!col.accessor,
        sortFn: col.sortType ?? 'alphanumeric',
        meta: col,
      })),
    [columns],
  );

  const table = useTable({
    features,
    columns: tableColumns as never,
    data,
    getRowId: getRowId as never,
    manualSorting,
    state: { sorting },
    onSortingChange: (updater: SortingRule[] | ((old: SortingRule[]) => SortingRule[])) => {
      const next = typeof updater === 'function' ? updater(sorting) : updater;
      if (onSortingChange) onSortingChange(next);
      if (!controlledSorting) setInternalSorting(next);
    },
  } as never) as any;

  const headerGroups = table.getHeaderGroups() as any[];
  const rows = table.getRowModel().rows as any[];
  const colCount = columns.length;

  const settings = tableKey || toolbar ? (
    <div className="mb-2 flex flex-wrap items-center justify-end gap-2">
      {toolbar}
      {tableKey && (
      <DropdownMenu modal={false}>
        <DropdownMenuTrigger asChild>
          <Button variant="ghost" size="sm" leftIcon={<SlidersHorizontal className="h-4 w-4" aria-hidden="true" />}>
            Exibição
          </Button>
        </DropdownMenuTrigger>
        <DropdownMenuContent align="end">
          <DropdownMenuLabel>Colunas visíveis</DropdownMenuLabel>
          {allColumns.map((col, i) => isHideable(col, i) && (
            <DropdownMenuCheckboxItem
              key={col.id}
              checked={!hidden.includes(col.id)}
              onCheckedChange={checked => toggleColumn(col.id, checked === true)}
              onSelect={e => e.preventDefault()}
            >
              {columnLabel(col)}
            </DropdownMenuCheckboxItem>
          ))}
          <DropdownMenuSeparator />
          <DropdownMenuLabel>Densidade</DropdownMenuLabel>
          <DropdownMenuRadioGroup
            value={preference.density}
            onValueChange={value => setPreference({ ...preference, density: value as TableDensity })}
          >
            <DropdownMenuRadioItem value="comfortable">Confortável</DropdownMenuRadioItem>
            <DropdownMenuRadioItem value="compact">Compacta</DropdownMenuRadioItem>
          </DropdownMenuRadioGroup>
        </DropdownMenuContent>
      </DropdownMenu>
      )}
    </div>
  ) : null;

  const table_ = (
    <div className={cn('relative overflow-x-auto rounded-xl border border-slate-200 bg-white', className)}>
      <table className="w-full border-collapse text-sm" aria-busy={busy || loading || undefined}>
        <caption className="sr-only">{caption}</caption>
        <thead className="bg-slate-50">
          {headerGroups.map(group => (
            <tr key={group.id}>
              {group.headers.map((header: any) => {
                const col: DataTableColumn<T> = header.column.columnDef.meta;
                const canSort = header.column.getCanSort();
                const sorted = header.column.getIsSorted() as false | 'asc' | 'desc';
                const align = col.actions ? 'right' : (col.align ?? (col.numeric ? 'right' : 'left'));
                return (
                  <th
                    key={header.id}
                    scope="col"
                    style={col.width ? { width: col.width } : undefined}
                    aria-sort={canSort ? (sorted === 'asc' ? 'ascending' : sorted === 'desc' ? 'descending' : 'none') : undefined}
                    className={cn(
                      'whitespace-nowrap border-b border-slate-200 px-4 text-xs font-semibold text-slate-700',
                      density.th,
                      alignClass[align],
                      col.headerClassName,
                    )}
                  >
                    {canSort ? (
                      <button
                        type="button"
                        onClick={header.column.getToggleSortingHandler()}
                        className={cn('inline-flex items-center gap-1 rounded hover:text-slate-900', align === 'right' && 'flex-row-reverse')}
                      >
                        {col.header}
                        {sorted === 'asc' ? <ArrowUp className="h-3.5 w-3.5" aria-hidden="true" />
                          : sorted === 'desc' ? <ArrowDown className="h-3.5 w-3.5" aria-hidden="true" />
                            : <ArrowUpDown className="h-3.5 w-3.5 text-slate-400" aria-hidden="true" />}
                      </button>
                    ) : (
                      col.header ?? (col.actions ? 'Ações' : null)
                    )}
                  </th>
                );
              })}
            </tr>
          ))}
        </thead>
        <tbody className={cn('divide-y divide-slate-100', busy && 'opacity-60 transition-opacity')}>
          {loading && data.length === 0 ? (
            Array.from({ length: 5 }).map((_, i) => (
              <tr key={`sk-${i}`} aria-hidden="true">
                {columns.map(col => (
                  <td key={col.id} className="px-4 py-3"><div className="skeleton-wave h-4 w-full rounded" /></td>
                ))}
              </tr>
            ))
          ) : rows.length === 0 ? (
            <tr>
              <td colSpan={colCount} className="p-0">{emptyState ?? <p className="px-4 py-8 text-center text-sm text-slate-600">Nenhum registro encontrado.</p>}</td>
            </tr>
          ) : (
            rows.map(row => {
              const original = row.original as T;
              return (
                <tr
                  key={row.id}
                  tabIndex={onRowClick ? 0 : undefined}
                  aria-label={onRowClick && rowLabel ? rowLabel(original) : undefined}
                  onClick={onRowClick ? e => { if (shouldOpenRowOnClick(e)) onRowClick(original); } : undefined}
                  onKeyDown={onRowClick ? e => {
                    if (e.key !== 'Enter' || e.target !== e.currentTarget) return;
                    e.preventDefault();
                    onRowClick(original);
                  } : undefined}
                  className={cn(
                    'hover:bg-slate-50',
                    onRowClick && 'cursor-pointer focus-visible:bg-slate-50 focus-visible:outline focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-primary',
                    rowClassName?.(original),
                  )}
                >
                  {columns.map(col => {
                    const align = col.actions ? 'right' : (col.align ?? (col.numeric ? 'right' : 'left'));
                    const content = col.cell ? col.cell(original) : formatCell(col.accessor?.(original));
                    return (
                      <td
                        key={col.id}
                        onClick={col.actions ? e => e.stopPropagation() : undefined}
                        className={cn(
                          'px-4 align-middle text-slate-800',
                          density.td,
                          alignClass[align],
                          col.numeric && 'tabular-nums',
                          col.actions && 'whitespace-nowrap',
                          col.className,
                        )}
                      >
                        {col.actions ? <div className="inline-flex items-center justify-end gap-1">{content}</div> : content}
                      </td>
                    );
                  })}
                </tr>
              );
            })
          )}
        </tbody>
      </table>
    </div>
  );

  if (!settings) return table_;
  return (
    <div>
      {settings}
      {table_}
    </div>
  );
}

function formatCell(value: SortValue): React.ReactNode {
  if (value === null || value === undefined || value === '') return '—';
  if (value instanceof Date) return value.toLocaleDateString('pt-BR');
  return String(value);
}
