/**
 * Personalização da conta — foto do perfil (avatar).
 * Testes sem banco: o knex é substituído por uma cadeia simulada.
 */

const chain: any = {
  where: jest.fn().mockReturnThis(),
  first: jest.fn(),
  insert: jest.fn().mockReturnThis(),
  onConflict: jest.fn().mockReturnThis(),
  merge: jest.fn(),
  del: jest.fn(),
};

jest.mock('../config/db', () => {
  const fn = jest.fn(() => chain);
  (fn as any).fn = { now: jest.fn(() => 'NOW()') };
  return fn;
});

jest.mock('../services/AuditService', () => ({
  AuditService: { log: jest.fn().mockResolvedValue(undefined) },
}));

import {
  detectImageType,
  hasEmbeddedMetadata,
  parsePhotoDataUrl,
  photoVersion,
  PHOTO_MAX_BYTES,
  ProfilePhotoService,
} from '../services/ProfilePhotoService';
import { AuditService } from '../services/AuditService';

// ─── Imagens mínimas (só a estrutura de blocos) ──────────────────────────────

const u32le = (n: number) => { const b = Buffer.alloc(4); b.writeUInt32LE(n); return b; };
const u32be = (n: number) => { const b = Buffer.alloc(4); b.writeUInt32BE(n); return b; };
const u16be = (n: number) => { const b = Buffer.alloc(2); b.writeUInt16BE(n); return b; };

const riffChunk = (fourcc: string, data: Buffer) => Buffer.concat([Buffer.from(fourcc, 'ascii'), u32le(data.length), data, data.length % 2 ? Buffer.from([0]) : Buffer.alloc(0)]);
const webp = (...chunks: Buffer[]) => {
  const body = Buffer.concat([Buffer.from('WEBP'), ...chunks]);
  return Buffer.concat([Buffer.from('RIFF'), u32le(body.length), body]);
};
const WEBP = webp(riffChunk('VP8 ', Buffer.from([1, 2, 3, 4, 5])));
const WEBP_EXIF = webp(riffChunk('VP8X', Buffer.alloc(10)), riffChunk('VP8 ', Buffer.from([1, 2, 3])), riffChunk('EXIF', Buffer.from('dados')));
// "EXIF" solto dentro dos dados comprimidos não é metadado
const WEBP_EXIF_BYTES_IN_DATA = webp(riffChunk('VP8 ', Buffer.from('xxEXIFxxXMP xx')));

const jpegSegment = (marker: number, data: Buffer) => Buffer.concat([Buffer.from([0xff, marker]), u16be(data.length + 2), data]);
const JPEG = Buffer.concat([Buffer.from([0xff, 0xd8]), jpegSegment(0xe0, Buffer.from('JFIF\0\x01\x01\0\0\x01\0\x01\0\0', 'binary')), Buffer.from([0xff, 0xda, 0x00, 0x04, 0x45, 0x78]), Buffer.from([0xff, 0xd9])]);
const JPEG_EXIF = Buffer.concat([Buffer.from([0xff, 0xd8]), jpegSegment(0xe1, Buffer.from('Exif\0\0MM\0*', 'binary')), Buffer.from([0xff, 0xda, 0x00, 0x02]), Buffer.from([0xff, 0xd9])]);
const JPEG_XMP = Buffer.concat([Buffer.from([0xff, 0xd8]), jpegSegment(0xe1, Buffer.from('http://ns.adobe.com/xap/1.0/\0<x/>', 'binary')), Buffer.from([0xff, 0xd9])]);

const pngChunk = (type: string, data: Buffer) => Buffer.concat([u32be(data.length), Buffer.from(type, 'ascii'), data, Buffer.alloc(4)]);
const PNG_SIG = Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]);
const PNG = Buffer.concat([PNG_SIG, pngChunk('IHDR', Buffer.alloc(13)), pngChunk('IDAT', Buffer.from([1, 2, 3])), pngChunk('IEND', Buffer.alloc(0))]);
const PNG_EXIF = Buffer.concat([PNG_SIG, pngChunk('IHDR', Buffer.alloc(13)), pngChunk('eXIf', Buffer.from('MM')), pngChunk('IEND', Buffer.alloc(0))]);

const dataUrl = (mime: string, content: Buffer) => `data:${mime};base64,${content.toString('base64')}`;

beforeEach(() => {
  jest.clearAllMocks();
  chain.where.mockReturnThis();
  chain.insert.mockReturnThis();
  chain.onConflict.mockReturnThis();
});

describe('detectImageType', () => {
  it('reconhece WebP, JPEG e PNG pelo conteúdo', () => {
    expect(detectImageType(WEBP)).toBe('image/webp');
    expect(detectImageType(JPEG)).toBe('image/jpeg');
    expect(detectImageType(PNG)).toBe('image/png');
    expect(detectImageType(Buffer.from('GIF89a......'))).toBeNull();
  });
});

describe('hasEmbeddedMetadata', () => {
  it('encontra EXIF/XMP nos blocos de cada formato', () => {
    expect(hasEmbeddedMetadata(WEBP_EXIF, 'image/webp')).toBe(true);
    expect(hasEmbeddedMetadata(JPEG_EXIF, 'image/jpeg')).toBe(true);
    expect(hasEmbeddedMetadata(JPEG_XMP, 'image/jpeg')).toBe(true);
    expect(hasEmbeddedMetadata(PNG_EXIF, 'image/png')).toBe(true);
  });

  it('imagem limpa (como a gerada pelo recorte da tela) passa', () => {
    expect(hasEmbeddedMetadata(WEBP, 'image/webp')).toBe(false);
    expect(hasEmbeddedMetadata(JPEG, 'image/jpeg')).toBe(false);
    expect(hasEmbeddedMetadata(PNG, 'image/png')).toBe(false);
  });

  it('bytes "EXIF" soltos nos dados comprimidos não contam como metadado', () => {
    expect(hasEmbeddedMetadata(WEBP_EXIF_BYTES_IN_DATA, 'image/webp')).toBe(false);
  });
});

describe('parsePhotoDataUrl', () => {
  it('aceita WebP, JPEG e PNG válidos', () => {
    expect(parsePhotoDataUrl(dataUrl('image/webp', WEBP))).toEqual({ mimeType: 'image/webp', content: WEBP });
    expect(parsePhotoDataUrl(dataUrl('image/jpeg', JPEG)).mimeType).toBe('image/jpeg');
    expect(parsePhotoDataUrl(dataUrl('image/png', PNG)).mimeType).toBe('image/png');
  });

  it('recusa formato que não é data URL de imagem aceita', () => {
    expect(() => parsePhotoDataUrl(undefined)).toThrow('Envie a imagem da foto.');
    expect(() => parsePhotoDataUrl('https://exemplo.com/foto.png')).toThrow(/Formato não aceito/);
    expect(() => parsePhotoDataUrl(dataUrl('image/gif', Buffer.from('GIF89a')))).toThrow(/Formato não aceito/);
    expect(() => parsePhotoDataUrl(`data:image/svg+xml;base64,${Buffer.from('<svg/>').toString('base64')}`)).toThrow(/Formato não aceito/);
  });

  it('recusa conteúdo que não bate com o tipo declarado', () => {
    expect(() => parsePhotoDataUrl(dataUrl('image/png', JPEG))).toThrow(/não corresponde ao tipo/);
    expect(() => parsePhotoDataUrl(dataUrl('image/webp', Buffer.from('não é imagem')))).toThrow(/não é uma imagem/);
  });

  it('recusa acima de 200 KB', () => {
    const big = Buffer.concat([WEBP, Buffer.alloc(PHOTO_MAX_BYTES)]);
    expect(() => parsePhotoDataUrl(dataUrl('image/webp', big))).toThrow(/no máximo 200 KB/);
  });

  it('recusa imagem com metadados, com o erro no campo image (400)', () => {
    try {
      parsePhotoDataUrl(dataUrl('image/jpeg', JPEG_EXIF));
      throw new Error('deveria falhar');
    } catch (err: any) {
      expect(err.status).toBe(400);
      expect(err.message).toMatch(/metadados/);
      expect(err.details).toEqual([{ field: 'image', message: err.message }]);
    }
  });
});

describe('photoVersion', () => {
  it('muda com o conteúdo e com o momento do envio', () => {
    const a = photoVersion(WEBP, 1000);
    expect(a).toMatch(/^[0-9a-z]+-[0-9a-f]{10}$/);
    expect(photoVersion(JPEG, 1000)).not.toBe(a);
    expect(photoVersion(WEBP, 2000)).not.toBe(a);
  });
});

describe('ProfilePhotoService', () => {
  const missingTable = Object.assign(new Error('no table'), { code: 'ER_NO_SUCH_TABLE' });

  it('getMeta devolve só a versão; sem foto ou sem tabela, null', async () => {
    chain.first.mockResolvedValueOnce({ version: 'abc-123' });
    await expect(ProfilePhotoService.getMeta(3)).resolves.toEqual({ version: 'abc-123' });
    chain.first.mockResolvedValueOnce(undefined);
    await expect(ProfilePhotoService.getMeta(3)).resolves.toBeNull();
    chain.first.mockRejectedValueOnce(missingTable);
    await expect(ProfilePhotoService.getMeta(3)).resolves.toBeNull();
  });

  it('save grava a imagem e registra na auditoria sem o conteúdo', async () => {
    chain.first.mockResolvedValueOnce(undefined); // sem foto anterior
    chain.merge.mockResolvedValueOnce(undefined);

    const saved = await ProfilePhotoService.save(3, { mimeType: 'image/webp', content: WEBP });

    expect(saved.version).toMatch(/-/);
    expect(chain.insert).toHaveBeenCalledWith(expect.objectContaining({ user_id: 3, mime_type: 'image/webp', size_bytes: WEBP.length }));
    const audit = (AuditService.log as jest.Mock).mock.calls[0][0];
    expect(audit.action).toBe('foto_perfil_enviada');
    expect(JSON.stringify(audit)).not.toContain(WEBP.toString('base64'));
  });

  it('save sem a tabela: 503', async () => {
    chain.first.mockRejectedValueOnce(missingTable);
    chain.merge.mockRejectedValueOnce(missingTable);
    await expect(ProfilePhotoService.save(3, { mimeType: 'image/png', content: PNG })).rejects.toMatchObject({ status: 503 });
  });

  it('remove apaga e audita; sem foto, não audita', async () => {
    chain.del.mockResolvedValueOnce(1);
    await ProfilePhotoService.remove(3);
    expect(AuditService.log).toHaveBeenCalledWith(expect.objectContaining({ action: 'foto_perfil_removida' }));

    jest.clearAllMocks();
    chain.where.mockReturnThis();
    chain.del.mockResolvedValueOnce(0);
    await ProfilePhotoService.remove(3);
    expect(AuditService.log).not.toHaveBeenCalled();
  });
});
