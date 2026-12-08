/** Exportação .xlsx: mesmos filtros, nome do arquivo da API, trava de clique duplo e mensagem de limite. */
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { ExportButton } from '../components/ExportButton';
import { AppToaster } from '../components/ui/Toast';
import { fileNameFromDisposition } from '../services/fileDownload';

const api = vi.hoisted(() => ({ get: vi.fn() }));
vi.mock('../services/api', () => ({ default: api }));

const originalCreate = URL.createObjectURL;
const originalRevoke = URL.revokeObjectURL;

beforeEach(() => {
  vi.clearAllMocks();
  URL.createObjectURL = vi.fn(() => 'blob:x');
  URL.revokeObjectURL = vi.fn();
});
afterEach(() => {
  URL.createObjectURL = originalCreate;
  URL.revokeObjectURL = originalRevoke;
});

describe('fileNameFromDisposition', () => {
  it('lê o nome UTF-8, o simples, ou usa o padrão', () => {
    expect(fileNameFromDisposition(`attachment; filename="a.xlsx"; filename*=UTF-8''base-instalada-2026-11-26.xlsx`, 'x.xlsx')).toBe('base-instalada-2026-11-26.xlsx');
    expect(fileNameFromDisposition('attachment; filename="ativos.xlsx"', 'x.xlsx')).toBe('ativos.xlsx');
    expect(fileNameFromDisposition(undefined, 'x.xlsx')).toBe('x.xlsx');
  });
});

describe('ExportButton', () => {
  it('pede o arquivo com os filtros aplicados (sem vazios) e baixa', async () => {
    api.get.mockResolvedValue({ data: new Blob(['x']), headers: { 'content-disposition': 'attachment; filename="ativos-2026-11-26.xlsx"' } });
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => undefined);
    render(<ExportButton url="/v1/ativos/export" fileName="ativos.xlsx" params={{ status: 'ATIVO', search: undefined, modelo_id: '' }} />);
    fireEvent.click(screen.getByRole('button', { name: 'Exportar' }));
    await waitFor(() => expect(click).toHaveBeenCalled());
    expect(api.get).toHaveBeenCalledWith('/v1/ativos/export', expect.objectContaining({ params: { status: 'ATIVO' }, responseType: 'blob' }));
    click.mockRestore();
  });

  it('clique duplo gera uma exportação só', async () => {
    let resolve!: (v: unknown) => void;
    api.get.mockReturnValue(new Promise(r => { resolve = r; }));
    render(<ExportButton url="/v1/clientes/export" fileName="clientes.xlsx" params={{}} />);
    const button = screen.getByRole('button', { name: 'Exportar' });
    fireEvent.click(button);
    fireEvent.click(button);
    expect(api.get).toHaveBeenCalledTimes(1);
    expect(await screen.findByText('Gerando...')).toBeInTheDocument();
    await act(async () => { resolve({ data: new Blob(['x']), headers: {} }); });
  });

  it('acima do limite: mostra a mensagem da API (corpo de erro em Blob)', async () => {
    const body = JSON.stringify({ success: false, error: { code: 'EXPORT_TOO_LARGE', message: 'A exportação tem 12.000 linhas; o limite é 10.000. Refine os filtros e exporte de novo.', details: [] } });
    api.get.mockRejectedValue({ response: { status: 400, data: new Blob([body], { type: 'application/json' }) } });
    render(<><AppToaster /><ExportButton url="/v1/base-instalada/export" fileName="base.xlsx" params={{}} /></>);
    fireEvent.click(screen.getByRole('button', { name: 'Exportar' }));
    expect(await screen.findByText(/Refine os filtros/)).toBeInTheDocument();
  });
});
