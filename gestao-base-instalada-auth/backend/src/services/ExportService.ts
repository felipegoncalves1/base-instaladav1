import ExcelJS from 'exceljs';
import { formatCnpj } from '../utils/cnpj';
import { todaySaoPaulo } from '../utils/saoPauloTime';

// ─── Exportação para Excel (.xlsx) com os MESMOS filtros da tela ──────────────
// Reaproveita a listagem de cada service, página a página (mesmos filtros,
// escopo de BU e permissões), até o limite de linhas. Acima do limite: recusa
// com mensagem, para a pessoa refinar os filtros.

export const EXPORT_MAX_ROWS = 10000;
const PAGE = 100;

export class ExportError extends Error {
  constructor(message: string, public readonly status = 400, public readonly code = 'EXPORT_TOO_LARGE') {
    super(message);
  }
}

export type CellKind = 'text' | 'date' | 'datetime' | 'money' | 'integer';

export interface ExportColumn<T> {
  header: string;
  value: (row: T) => unknown;
  kind?: CellKind;
  width?: number;
}

/** Lê todas as páginas de uma listagem paginada ({ data, total }) respeitando o limite. */
export async function collectAll<T>(
  fetchPage: (page: number, pageSize: number) => Promise<{ data?: T[]; total?: number } | null | undefined>,
  max = EXPORT_MAX_ROWS,
): Promise<T[]> {
  const first = await fetchPage(1, PAGE);
  const total = Number(first?.total ?? first?.data?.length ?? 0);
  if (total > max) {
    throw new ExportError(`A exportação tem ${total.toLocaleString('pt-BR')} linhas; o limite é ${max.toLocaleString('pt-BR')}. Refine os filtros e exporte de novo.`);
  }
  const rows = [...(first?.data ?? [])];
  for (let page = 2; rows.length < total; page++) {
    const next = await fetchPage(page, PAGE);
    const data = next?.data ?? [];
    if (data.length === 0) break;
    rows.push(...data);
  }
  return rows;
}

const LABELS: Record<string, Record<string, string>> = {
  ciclo: {
    PENDENTE: 'Pendente', EM_IMPLANTACAO: 'Em implantação', ATIVO: 'Ativo', EM_PROCESSO_DEVOLUCAO: 'Em processo de devolução',
    DEVOLVIDO: 'Devolvido', CANCELADO: 'Cancelado', ENCERRADO: 'Encerrado', INATIVO: 'Inativo',
  },
  situacao: { ATIVO: 'Ativo', ENCERRADO: 'Encerrado' },
  statusOperacional: { ALOCADO: 'Alocado', BACKUP: 'Backup', EM_MANUTENCAO: 'Em manutenção' },
  ativo: { ATIVO: 'Ativo', EM_MANUTENCAO: 'Em manutenção', INATIVO: 'Inativo', BAIXADO: 'Baixado', DESCARTADO: 'Descartado' },
  contrato: { ATIVO: 'Ativo', INATIVO: 'Inativo', ENCERRADO: 'Encerrado', CANCELADO: 'Cancelado' },
  projeto: { ATIVO: 'Ativo', INATIVO: 'Inativo', CONCLUIDO: 'Concluído', CANCELADO: 'Cancelado' },
  cadastro: { ATIVO: 'Ativo', INATIVO: 'Inativo' },
  simNao: { SIM: 'Sim', NAO: 'Não' },
};

/** Rótulo de um código ("EM_IMPLANTACAO" → "Em implantação"); desconhecido → legível. */
export function label(domain: keyof typeof LABELS, value: unknown): string {
  if (value === null || value === undefined || value === '') return '';
  const code = String(value);
  if (LABELS[domain]?.[code]) return LABELS[domain][code];
  const text = code.toLowerCase().replace(/_/g, ' ');
  return text.charAt(0).toUpperCase() + text.slice(1);
}

export const cnpjText = (value: unknown) => (value ? formatCnpj(String(value)) ?? String(value) : '');

const SP_PARTS = new Intl.DateTimeFormat('en-CA', {
  timeZone: 'America/Sao_Paulo', year: 'numeric', month: '2-digit', day: '2-digit',
  hour: '2-digit', minute: '2-digit', second: '2-digit', hourCycle: 'h23',
});

/**
 * Data/hora para a célula. O Excel não tem fuso e o exceljs grava os componentes
 * UTC do Date — então a célula recebe o horário de parede de São Paulo (antes a
 * hora saía 3 h adiantada).
 */
export function toExcelLocal(d: Date, dateOnly: boolean): Date {
  const p = Object.fromEntries(SP_PARTS.formatToParts(d).map(x => [x.type, x.value]));
  const [y, mo, da] = [Number(p.year), Number(p.month) - 1, Number(p.day)];
  return dateOnly ? new Date(Date.UTC(y, mo, da)) : new Date(Date.UTC(y, mo, da, Number(p.hour), Number(p.minute), Number(p.second)));
}

function toCell(value: unknown, kind: CellKind | undefined): ExcelJS.CellValue {
  if (value === null || value === undefined || value === '') return null;
  if (kind === 'date' || kind === 'datetime') {
    if (value instanceof Date) return Number.isNaN(value.getTime()) ? null : toExcelLocal(value, kind === 'date');
    const text = String(value);
    // Texto sem fuso ("2026-11-26" ou "2026-11-26 10:30:00"): já é o horário de parede.
    const wall = /^(\d{4})-(\d{2})-(\d{2})(?:[ T](\d{2}):(\d{2})(?::(\d{2}))?)?$/.exec(text);
    if (wall) {
      const [y, mo, da, h, mi, s] = wall.slice(1).map(v => Number(v ?? 0));
      return kind === 'date' ? new Date(Date.UTC(y, mo - 1, da)) : new Date(Date.UTC(y, mo - 1, da, h, mi, s));
    }
    const d = new Date(text); // com fuso (ISO "…Z" ou "-03:00")
    return Number.isNaN(d.getTime()) ? text : toExcelLocal(d, kind === 'date');
  }
  if (kind === 'money' || kind === 'integer') {
    const n = Number(value);
    return Number.isFinite(n) ? n : String(value);
  }
  return typeof value === 'object' ? JSON.stringify(value) : String(value);
}

const NUM_FMT: Partial<Record<CellKind, string>> = {
  date: 'dd/mm/yyyy', datetime: 'dd/mm/yyyy hh:mm', money: '"R$" #,##0.00', integer: '0',
};

/** Planilha com cabeçalho fixo, filtro automático e formatos pt-BR. */
export async function buildWorkbook<T>(sheetName: string, columns: ExportColumn<T>[], rows: T[]): Promise<Buffer> {
  const wb = new ExcelJS.Workbook();
  wb.creator = 'Gestão Base Instalada';
  wb.created = new Date();
  const ws = wb.addWorksheet(sheetName.slice(0, 31), { views: [{ state: 'frozen', ySplit: 1 }] });
  ws.columns = columns.map((c, i) => ({ header: c.header, key: `c${i}`, width: c.width ?? Math.max(12, Math.min(48, c.header.length + 4)) }));
  for (const row of rows) {
    ws.addRow(Object.fromEntries(columns.map((c, i) => [`c${i}`, toCell(c.value(row), c.kind)])));
  }
  columns.forEach((c, i) => {
    const fmt = c.kind ? NUM_FMT[c.kind] : undefined;
    if (fmt) ws.getColumn(i + 1).numFmt = fmt;
  });
  const header = ws.getRow(1);
  header.font = { bold: true };
  header.fill = { type: 'pattern', pattern: 'solid', fgColor: { argb: 'FFE2E8F0' } };
  // Filtro automático sobre cabeçalho + dados (só o cabeçalho deixava o Excel sem as linhas).
  ws.autoFilter = { from: { row: 1, column: 1 }, to: { row: Math.max(1, rows.length + 1), column: columns.length } };
  const out = await wb.xlsx.writeBuffer();
  return Buffer.from(out as ArrayBuffer);
}

/** "ativos-2026-11-26.xlsx" */
export function exportFileName(base: string, now = new Date()): string {
  return `${base}-${todaySaoPaulo(now)}.xlsx`; // dia de São Paulo, qualquer que seja o fuso do servidor
}
