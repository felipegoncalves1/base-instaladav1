import ExcelJS from 'exceljs';
import { buildWorkbook, collectAll, EXPORT_MAX_ROWS, ExportError, exportFileName, label } from '../services/ExportService';

describe('exportação — coleta das páginas', () => {
  it('junta todas as páginas da listagem', async () => {
    const all = Array.from({ length: 250 }, (_, i) => ({ id: i + 1 }));
    const fetchPage = jest.fn(async (page: number, size: number) => ({ data: all.slice((page - 1) * size, page * size), total: all.length }));
    const rows = await collectAll(fetchPage);
    expect(rows).toHaveLength(250);
    expect(fetchPage).toHaveBeenCalledTimes(3);
  });

  it('acima do limite: recusa com mensagem para refinar os filtros', async () => {
    await expect(collectAll(async () => ({ data: [], total: EXPORT_MAX_ROWS + 1 }))).rejects.toThrow(ExportError);
    await expect(collectAll(async () => ({ data: [], total: EXPORT_MAX_ROWS + 1 }))).rejects.toThrow(/Refine os filtros/);
  });

  it('para se a listagem devolver página vazia antes do total', async () => {
    const fetchPage = jest.fn(async (page: number) => (page === 1 ? { data: [{ id: 1 }], total: 5 } : { data: [], total: 5 }));
    expect(await collectAll(fetchPage)).toHaveLength(1);
  });
});

describe('exportação — planilha', () => {
  it('gera xlsx com cabeçalho, datas, valores e filtro automático', async () => {
    const buffer = await buildWorkbook('Ciclos', [
      { header: 'Ciclo', value: (r: any) => r.codigo },
      { header: 'Início', value: (r: any) => r.inicio, kind: 'date' },
      { header: 'Valor da parcela', value: (r: any) => r.valor, kind: 'money' },
    ], [{ codigo: 'BI-2026-000001', inicio: '2026-01-31', valor: '199.9' }]);
    const wb = new ExcelJS.Workbook();
    await wb.xlsx.load(buffer as any);
    const ws = wb.getWorksheet('Ciclos')!;
    expect(ws.getRow(1).values).toEqual([undefined, 'Ciclo', 'Início', 'Valor da parcela']);
    expect(ws.getCell('A2').value).toBe('BI-2026-000001');
    expect((ws.getCell('B2').value as Date).toISOString().slice(0, 10)).toBe('2026-01-31');
    expect(ws.getCell('C2').value).toBe(199.9);
    expect(ws.autoFilter).toBeTruthy();
  });

  it('data/hora sai no horário de São Paulo (não 3 h adiantada) e o filtro cobre os dados', async () => {
    const buffer = await buildWorkbook('Ativos', [
      { header: 'Cadastrado em', value: (r: any) => r.criado, kind: 'datetime' },
      { header: 'Início', value: (r: any) => r.inicio, kind: 'date' },
    ], [
      { criado: new Date('2026-11-26T13:30:00Z'), inicio: new Date('2026-01-31T03:00:00Z') }, // 10:30 e 00:00 em SP
      { criado: '2026-11-26 08:15:00', inicio: '2026-02-01' },
    ]);
    const wb = new ExcelJS.Workbook();
    await wb.xlsx.load(buffer as any);
    const ws = wb.getWorksheet('Ativos')!;
    expect((ws.getCell('A2').value as Date).toISOString()).toBe('2026-11-26T10:30:00.000Z');
    expect((ws.getCell('B2').value as Date).toISOString().slice(0, 10)).toBe('2026-01-31');
    expect((ws.getCell('A3').value as Date).toISOString()).toBe('2026-11-26T08:15:00.000Z');
    expect(ws.autoFilter).toBe('A1:B3'); // cabeçalho + 2 linhas de dados
  });

  it('rótulos legíveis dos códigos e nome do arquivo com a data', () => {
    expect(label('ciclo', 'EM_IMPLANTACAO')).toBe('Em implantação');
    expect(label('ciclo', 'NOVO_STATUS')).toBe('Novo status');
    expect(exportFileName('ativos', new Date(2026, 10, 26, 10))).toBe('ativos-2026-11-26.xlsx');
  });
});
