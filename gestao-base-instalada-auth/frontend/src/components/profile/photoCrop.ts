/**
 * Recorte e redução da foto do perfil no navegador, sem biblioteca: a área
 * quadrada escolhida (zoom e posição) é desenhada num <canvas> de 256 × 256 e
 * reencodada por canvas.toBlob em WebP (ou JPEG, se o navegador não gerar
 * WebP), baixando a qualidade até caber no limite da API. O reencode descarta
 * os metadados do arquivo original (EXIF, XMP, localização), que a API recusa.
 */

/** Lado da imagem enviada, em pixels. */
export const OUTPUT_SIZE = 256;
/** Limite da API para a imagem enviada. */
export const MAX_UPLOAD_BYTES = 200 * 1024;
/** Limite do arquivo escolhido no navegador (antes da redução). */
export const MAX_SOURCE_BYTES = 10 * 1024 * 1024;
export const MIN_ZOOM = 1;
export const MAX_ZOOM = 4;
/** Deslocamento de uma seta do teclado, em pixels da área de recorte. */
export const KEY_STEP = 10;

export const ACCEPTED_TYPES = ['image/jpeg', 'image/png', 'image/webp'] as const;
export const ACCEPTED_EXTENSIONS = ['.jpg', '.jpeg', '.png', '.webp'] as const;
const QUALITIES = [0.85, 0.75, 0.6, 0.45, 0.3];

/** Posição do recorte: o zoom e o centro do quadrado na imagem original (pixels da imagem). */
export interface CropState {
  zoom: number;
  centerX: number;
  centerY: number;
}

/** Quadrado recortado na imagem original. */
export interface CropRect {
  sx: number;
  sy: number;
  size: number;
}

/** Arquivo aceito pelo tipo informado ou, sem ele, pela extensão (a API confere de novo pelo conteúdo). */
export function isAcceptedFile(file: { name: string; type: string }): boolean {
  if (file.type) return (ACCEPTED_TYPES as readonly string[]).includes(file.type);
  const name = file.name.toLowerCase();
  return ACCEPTED_EXTENSIONS.some((extension) => name.endsWith(extension));
}

/** Recorte inicial: o maior quadrado central, sem zoom. */
export function initialCrop(width: number, height: number): CropState {
  return { zoom: MIN_ZOOM, centerX: width / 2, centerY: height / 2 };
}

const clamp = (value: number, min: number, max: number) => Math.min(Math.max(value, min), max);

/** Lado do quadrado recortado na imagem original. */
export function cropSize(width: number, height: number, zoom: number): number {
  return Math.min(width, height) / clamp(zoom, MIN_ZOOM, MAX_ZOOM);
}

/** Mantém o zoom nos limites e o quadrado inteiro dentro da imagem. */
export function clampCrop(width: number, height: number, state: CropState): CropState {
  const zoom = clamp(state.zoom, MIN_ZOOM, MAX_ZOOM);
  const half = cropSize(width, height, zoom) / 2;
  return { zoom, centerX: clamp(state.centerX, half, width - half), centerY: clamp(state.centerY, half, height - half) };
}

/** Quadrado recortado (origem e lado) na imagem original. */
export function cropRect(width: number, height: number, state: CropState): CropRect {
  const { zoom, centerX, centerY } = clampCrop(width, height, state);
  const size = cropSize(width, height, zoom);
  return { sx: centerX - size / 2, sy: centerY - size / 2, size };
}

/** Arrasto (ou seta) de dx/dy pixels numa área de `viewport` pixels: a imagem acompanha o ponteiro. */
export function moveCrop(width: number, height: number, state: CropState, dx: number, dy: number, viewport: number): CropState {
  const ratio = cropSize(width, height, state.zoom) / viewport;
  return clampCrop(width, height, { ...state, centerX: state.centerX - dx * ratio, centerY: state.centerY - dy * ratio });
}

/** Novo zoom, mantendo o centro (ajustado para o quadrado continuar dentro da imagem). */
export function zoomCrop(width: number, height: number, state: CropState, zoom: number): CropState {
  return clampCrop(width, height, { ...state, zoom });
}

/** Estilo da imagem numa área quadrada de `viewport` pixels para mostrar só o recorte. */
export function displayStyle(width: number, height: number, state: CropState, viewport: number) {
  const { sx, sy, size } = cropRect(width, height, state);
  const scale = viewport / size;
  return { width: width * scale, height: height * scale, left: -sx * scale, top: -sy * scale };
}

/** Canvas usado no desenho; trocado nos testes (o jsdom não desenha). */
export type CanvasFactory = () => HTMLCanvasElement;

const defaultCanvas: CanvasFactory = () => document.createElement('canvas');

function toBlob(canvas: HTMLCanvasElement, type: string, quality: number): Promise<Blob | null> {
  return new Promise((resolve) => canvas.toBlob((blob) => resolve(blob), type, quality));
}

/**
 * Desenha o recorte em 256 × 256 (fundo branco, para a área transparente do
 * PNG) e gera a imagem: WebP; se o navegador não gerar WebP, JPEG; a
 * qualidade baixa até caber em 200 KB. Falha (sem canvas ou sem imagem
 * dentro do limite): erro.
 */
export async function renderCroppedPhoto(
  image: CanvasImageSource,
  width: number,
  height: number,
  state: CropState,
  createCanvas: CanvasFactory = defaultCanvas,
): Promise<Blob> {
  const canvas = createCanvas();
  canvas.width = OUTPUT_SIZE;
  canvas.height = OUTPUT_SIZE;
  const context = canvas.getContext('2d');
  if (!context) throw new Error('canvas');
  const { sx, sy, size } = cropRect(width, height, state);
  context.fillStyle = '#ffffff';
  context.fillRect(0, 0, OUTPUT_SIZE, OUTPUT_SIZE);
  context.imageSmoothingEnabled = true;
  context.imageSmoothingQuality = 'high';
  context.drawImage(image, sx, sy, size, size, 0, 0, OUTPUT_SIZE, OUTPUT_SIZE);

  let type = 'image/webp';
  for (const quality of QUALITIES) {
    const blob = await toBlob(canvas, type, quality);
    if (blob && blob.type !== type) type = 'image/jpeg'; // o navegador não gera WebP (cai no PNG): JPEG
    const result = blob?.type === type ? blob : await toBlob(canvas, type, quality);
    if (result && result.size <= MAX_UPLOAD_BYTES) return result;
  }
  throw new Error('size');
}

/** Blob → data URL (base64), o formato aceito por PUT /auth/me/photo. */
export function blobToDataUrl(blob: Blob): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result));
    reader.onerror = () => reject(reader.error ?? new Error('leitura'));
    reader.readAsDataURL(blob);
  });
}
