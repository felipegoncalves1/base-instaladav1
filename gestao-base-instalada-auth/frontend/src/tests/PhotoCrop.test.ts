import { describe, expect, it, vi } from 'vitest';
import {
  clampCrop,
  cropRect,
  displayStyle,
  initialCrop,
  isAcceptedFile,
  MAX_UPLOAD_BYTES,
  MAX_ZOOM,
  moveCrop,
  OUTPUT_SIZE,
  renderCroppedPhoto,
  zoomCrop,
} from '../components/profile/photoCrop';

describe('photoCrop — recorte da foto do perfil', () => {
  it('aceita JPG, PNG e WebP pelo tipo ou, sem tipo, pela extensão', () => {
    expect(isAcceptedFile({ name: 'a.png', type: 'image/png' })).toBe(true);
    expect(isAcceptedFile({ name: 'a.gif', type: 'image/gif' })).toBe(false);
    expect(isAcceptedFile({ name: 'FOTO.JPEG', type: '' })).toBe(true);
    expect(isAcceptedFile({ name: 'foto.svg', type: '' })).toBe(false);
  });

  it('começa no maior quadrado central', () => {
    expect(initialCrop(800, 600)).toEqual({ zoom: 1, centerX: 400, centerY: 300 });
    expect(cropRect(800, 600, initialCrop(800, 600))).toEqual({ sx: 100, sy: 0, size: 600 });
  });

  it('mantém o quadrado dentro da imagem e o zoom nos limites', () => {
    expect(clampCrop(800, 600, { zoom: 10, centerX: -50, centerY: 9999 })).toEqual({
      zoom: MAX_ZOOM, centerX: 75, centerY: 525,
    });
  });

  it('arrastar move a imagem junto com o ponteiro (o recorte vai para o lado oposto)', () => {
    const start = zoomCrop(800, 600, initialCrop(800, 600), 2); // quadrado de 300
    const moved = moveCrop(800, 600, start, 24, 0, 240); // 24 px na tela = 30 px na imagem
    expect(moved.centerX).toBe(370);
  });

  it('o estilo da imagem mostra só o recorte na área', () => {
    const style = displayStyle(800, 600, initialCrop(800, 600), 240);
    expect(style).toEqual({ width: 320, height: 240, left: -40, top: -0 });
  });

  it('gera WebP de 256 × 256; se o navegador não gerar WebP, JPEG', async () => {
    const drawImage = vi.fn();
    const canvas = {
      width: 0,
      height: 0,
      getContext: () => ({ fillRect: vi.fn(), drawImage, fillStyle: '', imageSmoothingEnabled: false, imageSmoothingQuality: 'low' }),
      // Navegador sem WebP: devolve PNG quando pedem WebP
      toBlob: (cb: (b: Blob | null) => void, type: string) => cb(new Blob(['x'], { type: type === 'image/webp' ? 'image/png' : type })),
    } as unknown as HTMLCanvasElement;

    const blob = await renderCroppedPhoto({} as CanvasImageSource, 800, 600, initialCrop(800, 600), () => canvas);
    expect(blob.type).toBe('image/jpeg');
    expect(canvas.width).toBe(OUTPUT_SIZE);
    expect(drawImage).toHaveBeenCalledWith(expect.anything(), 100, 0, 600, 600, 0, 0, OUTPUT_SIZE, OUTPUT_SIZE);
  });

  it('falha se nenhuma qualidade couber no limite da API', async () => {
    const canvas = {
      getContext: () => ({ fillRect: vi.fn(), drawImage: vi.fn() }),
      toBlob: (cb: (b: Blob | null) => void, type: string) => cb(new Blob([new Uint8Array(MAX_UPLOAD_BYTES + 1)], { type })),
    } as unknown as HTMLCanvasElement;
    await expect(renderCroppedPhoto({} as CanvasImageSource, 10, 10, initialCrop(10, 10), () => canvas)).rejects.toThrow('size');
  });
});
