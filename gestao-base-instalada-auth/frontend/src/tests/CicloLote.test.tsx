/** Encerramento de ciclos em lote, com resumo do impacto antes de confirmar. */
import React from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { LoteToolbar, resumoPrevia, useSelection, type PreviaLote } from '../components/baseInstalada/CicloLote';
import { AppToaster, notify } from '../components/ui/Toast';

const service = vi.hoisted(() => ({ encerrarLotePrevia: vi.fn(), encerrarLote: vi.fn() }));
vi.mock('../services/baseInstaladaService', () => ({ baseInstaladaService: service }));

const GRUPOS: any[] = [
  { ativo_id: 1, descricao: 'Switch A', total_ciclos: 1, ciclos: [{ id: 101, situacao: 'ATIVO', status: 'ATIVO' }] },
  { ativo_id: 2, descricao: 'Switch B', total_ciclos: 1, ciclos: [{ id: 102, situacao: 'ENCERRADO', status: 'DEVOLVIDO' }] },
];

const PREVIA: PreviaLote = {
  total: 2,
  contagem: { sera_encerrado: 1, ja_encerrado: 1, status_nao_permite: 0, sem_acesso: 0, nao_encontrado: 0 },
  itens: [
    { id: 101, ciclo_codigo: 'BI-1', ativo_descricao: 'Switch A', resultado: 'sera_encerrado', motivo: null },
    { id: 102, ciclo_codigo: 'BI-2', ativo_descricao: 'Switch B', resultado: 'ja_encerrado', motivo: 'Já está encerrado.' },
  ],
};

function Harness({ onDone = vi.fn() }: { onDone?: () => void }) {
  const selection = useSelection();
  const [selecting, setSelecting] = React.useState(false);
  return (
    <>
      <AppToaster />
      <LoteToolbar grupos={GRUPOS} selecting={selecting} onSelectingChange={setSelecting} selection={selection} onDone={onDone} />
      {selecting && <output aria-label="selecionados">{[...selection.selected].join(',')}</output>}
    </>
  );
}

beforeEach(() => {
  vi.clearAllMocks();
  service.encerrarLotePrevia.mockResolvedValue({ data: { data: PREVIA } });
  service.encerrarLote.mockResolvedValue({ data: { data: { encerrados: 1, falhas: [], ignorados: 1 } } });
  act(() => { notify.dismiss(); });
});

describe('resumoPrevia', () => {
  it('diz o que vai acontecer com o lote', () => {
    expect(resumoPrevia(PREVIA)).toBe('2 ciclos: 1 será encerrado; 1 já está encerrado.');
  });
});

describe('LoteToolbar', () => {
  async function abrirDialogo() {
    fireEvent.click(screen.getByRole('button', { name: 'Selecionar' }));
    fireEvent.click(screen.getByLabelText('Todos da página'));
    expect(screen.getByLabelText('selecionados')).toHaveTextContent('101,102');
    fireEvent.click(screen.getByRole('button', { name: 'Encerrar ciclos (2)' }));
    return screen.findByRole('alertdialog', { name: 'Encerrar ciclos em lote' });
  }

  it('mostra o resumo do impacto e o que fica de fora, ligado ao diálogo', async () => {
    render(<Harness />);
    const dialog = await abrirDialogo();
    expect(await within(dialog).findByText('2 ciclos: 1 será encerrado; 1 já está encerrado.')).toBeInTheDocument();
    expect(dialog).toHaveAccessibleDescription(/1 será encerrado/);
    expect(within(dialog).getByText('Ficam de fora')).toBeInTheDocument();
    expect(within(dialog).getByText('Já está encerrado.')).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Encerrar 1 ciclo' })).toBeInTheDocument();
    expect(service.encerrarLotePrevia).toHaveBeenCalledWith([101, 102]);
  });

  // Bloco B11 (ABI-07): o lote passa cada ciclo para Encerrado — sem escolha de status final nem NF de devolução; só o motivo é exigido.
  it('exige o motivo; não há status final nem NF de devolução', async () => {
    render(<Harness />);
    const dialog = await abrirDialogo();
    expect(within(dialog).getByText('Encerrado')).toBeInTheDocument();
    expect(within(dialog).queryByLabelText('Status final')).not.toBeInTheDocument();
    expect(within(dialog).queryByLabelText(/NF de devolução/)).not.toBeInTheDocument();
    fireEvent.click(await within(dialog).findByRole('button', { name: 'Encerrar 1 ciclo' }));
    expect(await within(dialog).findByText('Motivo de encerramento é obrigatório.')).toBeInTheDocument();
    expect(service.encerrarLote).not.toHaveBeenCalled();
  });

  it('encerra o lote e avisa o resultado', async () => {
    const onDone = vi.fn();
    render(<Harness onDone={onDone} />);
    const dialog = await abrirDialogo();
    fireEvent.change(within(dialog).getByLabelText(/Motivo do encerramento/), { target: { value: 'Fim do contrato' } });
    fireEvent.click(await within(dialog).findByRole('button', { name: 'Encerrar 1 ciclo' }));
    await waitFor(() => expect(service.encerrarLote).toHaveBeenCalledWith({
      ids: [101, 102], motivoEncerramento: 'Fim do contrato', observacao: undefined,
    }));
    expect(await screen.findByText('1 ciclo encerrado.')).toBeInTheDocument();
    expect(onDone).toHaveBeenCalled();
  });

  it('falhas individuais aparecem no aviso (o resto do lote segue)', async () => {
    service.encerrarLote.mockResolvedValue({ data: { data: { encerrados: 0, falhas: [{ ciclo_codigo: 'BI-1', motivo: 'Ciclo já está encerrado.' }], ignorados: 1 } } });
    render(<Harness />);
    const dialog = await abrirDialogo();
    fireEvent.change(within(dialog).getByLabelText(/Motivo do encerramento/), { target: { value: 'Fim' } });
    fireEvent.change(within(dialog).getByLabelText(/Observação/), { target: { value: 'Equipamento recolhido' } });
    fireEvent.click(await within(dialog).findByRole('button', { name: 'Encerrar 1 ciclo' }));
    expect(await screen.findByText(/1 falhou/)).toBeInTheDocument();
    expect(screen.getByText(/BI-1: Ciclo já está encerrado\./)).toBeInTheDocument();
  });
});
