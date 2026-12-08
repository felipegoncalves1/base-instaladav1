/**
 * Personalização da conta: janelas "Preferências" e "Foto do perfil".
 */
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { PreferencesDialog } from '../components/profile/PreferencesDialog';
import { ProfilePhotoDialog } from '../components/profile/ProfilePhotoDialog';
import type { InterfacePreferences } from '../theme/appearance';

const api = vi.hoisted(() => ({ get: vi.fn(), put: vi.fn(), delete: vi.fn() }));
vi.mock('../services/api', () => ({ default: api }));

const CURRENT: InterfacePreferences = { menuLayout: 'side', theme: 'light', menuColor: 'verde' };

describe('PreferencesDialog', () => {
  const renderDialog = (onSave = vi.fn().mockResolvedValue(undefined), onClose = vi.fn()) => {
    render(<PreferencesDialog open preferences={CURRENT} onClose={onClose} onSave={onSave} />);
    return { onSave, onClose };
  };

  it('mostra as três escolhas com a atual marcada', () => {
    renderDialog();
    const dialog = screen.getByRole('dialog', { name: 'Preferências' });
    expect(within(dialog).getByRole('group', { name: 'Posição do menu' })).toBeInTheDocument();
    expect(within(dialog).getByRole('group', { name: 'Tema' })).toBeInTheDocument();
    expect(within(dialog).getByRole('group', { name: 'Cor do menu' })).toBeInTheDocument();
    expect(screen.getByLabelText(/Menu lateral/)).toBeChecked();
    expect(screen.getByLabelText(/^Claro/)).toBeChecked();
    expect(screen.getByLabelText(/Verde \(padrão\)/)).toBeChecked();
  });

  it('salva só o que mudou e fecha', async () => {
    const { onSave, onClose } = renderDialog();
    fireEvent.click(screen.getByLabelText(/Menu no topo/));
    fireEvent.click(screen.getByLabelText(/^Escuro/));
    fireEvent.click(screen.getByRole('button', { name: 'Salvar' }));
    await waitFor(() => expect(onSave).toHaveBeenCalledWith({ menuLayout: 'top', theme: 'dark' }));
    await waitFor(() => expect(onClose).toHaveBeenCalled());
  });

  it('sem mudança, Salvar só fecha (não grava)', () => {
    const { onSave, onClose } = renderDialog();
    fireEvent.click(screen.getByRole('button', { name: 'Salvar' }));
    expect(onSave).not.toHaveBeenCalled();
    expect(onClose).toHaveBeenCalled();
  });

  it('recusa da API: mostra a mensagem e mantém a janela', async () => {
    const onSave = vi.fn().mockRejectedValue({ response: { data: { error: 'A atualização do banco de dados está pendente.' } } });
    const { onClose } = renderDialog(onSave);
    fireEvent.click(screen.getByLabelText(/Grafite/));
    fireEvent.click(screen.getByRole('button', { name: 'Salvar' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('A atualização do banco de dados está pendente.');
    expect(onClose).not.toHaveBeenCalled();
    expect(screen.getByRole('dialog', { name: 'Preferências' })).toBeInTheDocument();
  });
});

describe('ProfilePhotoDialog', () => {
  const originalCreate = URL.createObjectURL;
  const originalRevoke = URL.revokeObjectURL;

  beforeEach(() => {
    vi.clearAllMocks();
    URL.createObjectURL = vi.fn(() => 'blob:local-1');
    URL.revokeObjectURL = vi.fn();
  });

  afterEach(() => {
    URL.createObjectURL = originalCreate;
    URL.revokeObjectURL = originalRevoke;
  });

  const fileInput = () => document.querySelector('input[type="file"]') as HTMLInputElement;

  it('sem foto: avisa que o avatar mostra a inicial e não oferece remover', () => {
    render(<ProfilePhotoDialog open name="Ana Souza" photo={null} onClose={vi.fn()} onChanged={vi.fn()} />);
    expect(screen.getByText(/o avatar mostra a inicial/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Remover foto' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Salvar foto' })).toBeDisabled();
  });

  it('recusa tipo de arquivo não aceito', () => {
    render(<ProfilePhotoDialog open name="Ana" photo={null} onClose={vi.fn()} onChanged={vi.fn()} />);
    fireEvent.change(fileInput(), { target: { files: [new File(['x'], 'foto.gif', { type: 'image/gif' })] } });
    expect(screen.getByRole('alert')).toHaveTextContent('Escolha uma imagem JPG, PNG ou WebP.');
  });

  it('recusa arquivo acima de 10 MB', () => {
    render(<ProfilePhotoDialog open name="Ana" photo={null} onClose={vi.fn()} onChanged={vi.fn()} />);
    const big = new File(['x'], 'foto.png', { type: 'image/png' });
    Object.defineProperty(big, 'size', { value: 11 * 1024 * 1024 });
    fireEvent.change(fileInput(), { target: { files: [big] } });
    expect(screen.getByRole('alert')).toHaveTextContent('no máximo 10 MB');
  });

  it('recorta, envia a imagem como data URL e devolve a nova versão', async () => {
    api.put.mockResolvedValue({ data: { data: { version: 'v2' } } });
    const onChanged = vi.fn();
    const onClose = vi.fn();
    const canvas = {
      width: 0,
      height: 0,
      getContext: () => ({ fillRect: vi.fn(), drawImage: vi.fn() }),
      toBlob: (cb: (b: Blob | null) => void, type: string) => cb(new Blob(['webp'], { type })),
    } as unknown as HTMLCanvasElement;

    render(<ProfilePhotoDialog open name="Ana" photo={null} onClose={onClose} onChanged={onChanged} createCanvas={() => canvas} />);
    fireEvent.change(fileInput(), { target: { files: [new File(['png'], 'foto.png', { type: 'image/png' })] } });

    const area = await screen.findByRole('group', { name: /Área da foto/ });
    const img = area.querySelector('img') as HTMLImageElement;
    Object.defineProperty(img, 'naturalWidth', { value: 800 });
    Object.defineProperty(img, 'naturalHeight', { value: 600 });
    fireEvent.load(img);

    // Teclado move o recorte; o zoom fica ativo
    fireEvent.keyDown(area, { key: 'ArrowLeft' });
    expect(screen.getByRole('slider')).not.toBeDisabled();

    fireEvent.click(screen.getByRole('button', { name: 'Salvar foto' }));
    await waitFor(() => expect(api.put).toHaveBeenCalled());
    const [url, body] = api.put.mock.calls[0];
    expect(url).toBe('/auth/me/photo');
    expect(body.image).toMatch(/^data:image\/webp;base64,/);
    await waitFor(() => expect(onChanged).toHaveBeenCalledWith({ version: 'v2' }));
    expect(onClose).toHaveBeenCalled();
  });

  it('remover pede confirmação, apaga na API e volta para a inicial', async () => {
    api.delete.mockResolvedValue({ data: { success: true } });
    api.get.mockResolvedValue({ data: new Blob(['x'], { type: 'image/webp' }) });
    const onChanged = vi.fn();
    render(<ProfilePhotoDialog open name="Ana" photo={{ version: 'v1' }} onClose={vi.fn()} onChanged={onChanged} />);

    fireEvent.click(screen.getByRole('button', { name: 'Remover foto' }));
    const confirm = await screen.findByRole('alertdialog');
    fireEvent.click(within(confirm).getByRole('button', { name: 'Remover foto' }));

    await waitFor(() => expect(api.delete).toHaveBeenCalledWith('/auth/me/photo'));
    await waitFor(() => expect(onChanged).toHaveBeenCalledWith(null));
  });
});
