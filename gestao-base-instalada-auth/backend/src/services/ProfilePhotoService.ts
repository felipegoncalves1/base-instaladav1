import crypto from 'crypto';
import db from '../config/db';
import { AuditService } from './AuditService';
import { isMissingTableError, PENDING_MIGRATION_MESSAGE, PreferencesError } from './UserPreferencesService';

// ─── Foto do perfil (avatar) ─────────────────────────────────────────────────
// O navegador recorta a imagem em 256 × 256 e reencoda (WebP ou JPEG), o que
// descarta os metadados do arquivo original. Aqui a imagem é conferida de novo
// pelo CONTEÚDO (assinatura do formato), pelo tamanho e pela ausência de
// metadados (EXIF/XMP podem trazer a localização de quem tirou a foto).

export const PHOTO_MAX_BYTES = 200 * 1024;
export const PHOTO_MIME_TYPES = ['image/webp', 'image/jpeg', 'image/png'] as const;
export type PhotoMimeType = (typeof PHOTO_MIME_TYPES)[number];

export interface ParsedPhoto {
  mimeType: PhotoMimeType;
  content: Buffer;
}

export interface StoredPhoto extends ParsedPhoto {
  version: string;
}

export interface PhotoMeta {
  version: string;
}

const DATA_URL = /^data:(image\/(?:webp|jpeg|png));base64,([A-Za-z0-9+/]+={0,2})$/;

/** Assinatura do formato pelos primeiros bytes. */
export function detectImageType(content: Buffer): PhotoMimeType | null {
  if (content.length >= 12 && content.toString('ascii', 0, 4) === 'RIFF' && content.toString('ascii', 8, 12) === 'WEBP') return 'image/webp';
  if (content.length >= 3 && content[0] === 0xff && content[1] === 0xd8 && content[2] === 0xff) return 'image/jpeg';
  if (content.length >= 8 && content.subarray(0, 8).equals(Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]))) return 'image/png';
  return null;
}

/**
 * Há metadados de câmera/localização (EXIF ou XMP) na imagem? Lê a estrutura de
 * blocos de cada formato (não procura bytes soltos, que podem aparecer por acaso
 * no conteúdo comprimido).
 */
export function hasEmbeddedMetadata(content: Buffer, mimeType: PhotoMimeType): boolean {
  if (mimeType === 'image/jpeg') {
    // Segmentos até o início da imagem (SOS 0xFFDA); APP1 (0xFFE1) com Exif ou XMP.
    let offset = 2;
    while (offset + 4 <= content.length && content[offset] === 0xff) {
      const marker = content[offset + 1];
      if (marker === 0xda || marker === 0xd9) break;
      const length = content.readUInt16BE(offset + 2);
      if (marker === 0xe1) {
        const head = content.subarray(offset + 4, offset + 4 + 29).toString('binary');
        if (head.startsWith('Exif\0\0') || head.startsWith('http://ns.adobe.com/xap/1.0/')) return true;
      }
      offset += 2 + length;
    }
    return false;
  }
  if (mimeType === 'image/webp') {
    // Contêiner RIFF: blocos 'EXIF' e 'XMP ' (tamanho em little-endian, com preenchimento par).
    let offset = 12;
    while (offset + 8 <= content.length) {
      const fourcc = content.toString('ascii', offset, offset + 4);
      if (fourcc === 'EXIF' || fourcc === 'XMP ') return true;
      const size = content.readUInt32LE(offset + 4);
      offset += 8 + size + (size % 2);
    }
    return false;
  }
  // PNG: blocos eXIf e iTXt/tEXt com XMP (tamanho em big-endian + tipo + dados + CRC).
  let offset = 8;
  while (offset + 8 <= content.length) {
    const length = content.readUInt32BE(offset);
    const type = content.toString('ascii', offset + 4, offset + 8);
    if (type === 'eXIf') return true;
    if ((type === 'iTXt' || type === 'tEXt') && content.toString('latin1', offset + 8, offset + 8 + 17) === 'XML:com.adobe.xmp') return true;
    if (type === 'IEND') break;
    offset += 12 + length;
  }
  return false;
}

/** Valida a imagem enviada como data URL (base64). Erro → PreferencesError 400 com o campo `image`. */
export function parsePhotoDataUrl(input: unknown): ParsedPhoto {
  const fail = (message: string): never => {
    throw new PreferencesError(message, 400, [{ field: 'image', message }]);
  };
  if (typeof input !== 'string' || input.length === 0) fail('Envie a imagem da foto.');
  const match = DATA_URL.exec(input as string);
  if (!match) fail('Formato não aceito. Envie uma imagem JPG, PNG ou WebP.');
  const declared = match![1] as PhotoMimeType;
  const content = Buffer.from(match![2], 'base64');
  if (content.length === 0) fail('A imagem está vazia.');
  if (content.length > PHOTO_MAX_BYTES) fail('A imagem deve ter no máximo 200 KB depois do recorte.');
  const detected = detectImageType(content);
  if (!detected) fail('O arquivo não é uma imagem JPG, PNG ou WebP válida.');
  if (detected !== declared) fail('O conteúdo da imagem não corresponde ao tipo informado.');
  if (hasEmbeddedMetadata(content, detected!)) fail('A imagem contém metadados (ex.: localização). Envie a imagem recortada pela tela.');
  return { mimeType: detected!, content };
}

/** Versão nova a cada envio (tempo + resumo do conteúdo). */
export function photoVersion(content: Buffer, now: number = Date.now()): string {
  return `${now.toString(36)}-${crypto.createHash('sha256').update(content).digest('hex').slice(0, 10)}`;
}

interface RequestMeta {
  ip?: string;
  userAgent?: string;
}

export class ProfilePhotoService {
  /** Só a versão (vai no /auth/me). Sem foto ou sem a tabela: null. */
  public static async getMeta(userId: number): Promise<PhotoMeta | null> {
    try {
      const row = await db('user_profile_photos').where({ user_id: userId }).first('version');
      return row ? { version: String(row.version) } : null;
    } catch (err) {
      if (isMissingTableError(err)) return null;
      throw err;
    }
  }

  public static async get(userId: number): Promise<StoredPhoto | null> {
    try {
      const row = await db('user_profile_photos').where({ user_id: userId }).first('mime_type', 'content', 'version');
      if (!row) return null;
      return { mimeType: row.mime_type as PhotoMimeType, content: Buffer.from(row.content), version: String(row.version) };
    } catch (err) {
      if (isMissingTableError(err)) return null;
      throw err;
    }
  }

  public static async save(userId: number, photo: ParsedPhoto, meta: RequestMeta = {}): Promise<PhotoMeta> {
    const version = photoVersion(photo.content);
    const replaced = await this.getMeta(userId);
    try {
      await db('user_profile_photos')
        .insert({ user_id: userId, mime_type: photo.mimeType, content: photo.content, size_bytes: photo.content.length, version })
        .onConflict('user_id')
        .merge({ mime_type: photo.mimeType, content: photo.content, size_bytes: photo.content.length, version, updated_at: db.fn.now() });
    } catch (err) {
      if (isMissingTableError(err)) throw new PreferencesError(PENDING_MIGRATION_MESSAGE, 503);
      throw err;
    }

    await AuditService.log({
      actorUserId: userId,
      targetUserId: userId,
      action: replaced ? 'foto_perfil_substituida' : 'foto_perfil_enviada',
      entity: 'user_profile_photos',
      recordId: userId,
      result: 'SUCCESS',
      ipAddress: meta.ip,
      userAgent: meta.userAgent,
      // A imagem em si não vai para a trilha.
      newValues: { mime_type: photo.mimeType, size_bytes: photo.content.length, version },
    });

    return { version };
  }

  /** Remove a foto (sem foto: nada a fazer, sem erro). */
  public static async remove(userId: number, meta: RequestMeta = {}): Promise<void> {
    let removed = 0;
    try {
      removed = await db('user_profile_photos').where({ user_id: userId }).del();
    } catch (err) {
      if (isMissingTableError(err)) return;
      throw err;
    }
    if (!removed) return;

    await AuditService.log({
      actorUserId: userId,
      targetUserId: userId,
      action: 'foto_perfil_removida',
      entity: 'user_profile_photos',
      recordId: userId,
      result: 'SUCCESS',
      ipAddress: meta.ip,
      userAgent: meta.userAgent,
    });
  }
}
