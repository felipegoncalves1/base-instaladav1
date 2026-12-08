/**
 * attachments.test.ts
 * Tests for AttachmentsService — upload validations, list, BU isolation, remove
 * FileStorageService is mocked to avoid filesystem writes.
 */
import db from '../src/config/db';

// Mock FileStorageService before importing AttachmentsService
jest.mock('../src/services/FileStorageService', () => ({
  FileStorageService: {
    save: jest.fn().mockResolvedValue({
      storagePath: 'ciclo/1/test-uuid.pdf',
      fileName: 'test-uuid.pdf',
      sizeBytes: 1024,
      checksum: 'abc123',
    }),
    readStream: jest.fn().mockReturnValue({ pipe: jest.fn() }),
    delete: jest.fn().mockResolvedValue(undefined),
  },
}));

import { AttachmentsService } from '../src/services/AttachmentsService';
import { FileStorageService } from '../src/services/FileStorageService';

jest.setTimeout(30000);

let actorId: number;

// ─── Fixture ──────────────────────────────────────────────────────────────────

let buId: number, buOtherId: number, cicloId: number;
let fabricanteId: number, modeloId: number, tipoId: number, tecnologiaId: number, ativoId: number, ativo2Id: number;

beforeAll(async () => {
  const actor = await db('users').whereNull('deleted_at').where('status', 'ATIVO').first();
  actorId = actor?.id ?? 1;

  for (const code of ['ATT_BU1', 'ATT_BU2']) {
    const stale = await db('business_units').where({ code }).select('id');
    if (stale.length) {
      const ids = stale.map((r: any) => r.id);
      await db('attachments').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('base_instalada_ciclos').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('ativos').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('modelos_ativo').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('tipos_ativo').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('tecnologias').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('fabricantes').whereIn('business_unit_id', ids).del().catch(() => {});
      await db('business_units').whereIn('id', ids).del().catch(() => {});
    }
  }

  [buId]      = await db('business_units').insert({ name: 'Att BU 1', code: 'ATT_BU1' });
  [buOtherId] = await db('business_units').insert({ name: 'Att BU 2', code: 'ATT_BU2' });

  [fabricanteId] = await db('fabricantes').insert({ business_unit_id: buId, nome: 'Fab Att', status: 'ATIVO' });
  [tecnologiaId] = await db('tecnologias').insert({ business_unit_id: buId, nome: 'Tec Att', status: 'ATIVO' });
  [tipoId]       = await db('tipos_ativo').insert({ business_unit_id: buId, nome: 'Tipo Att', status: 'ATIVO' });
  [modeloId]     = await db('modelos_ativo').insert({
    business_unit_id: buId, fabricante_id: fabricanteId, tecnologia_id: tecnologiaId,
    tipo_ativo_id: tipoId, nome: 'Modelo Att', status: 'ATIVO',
  });
  [ativoId] = await db('ativos').insert({
    business_unit_id: buId, descricao: 'Ativo Att', numero_serie: 'SN-ATT-001',
    fabricante_id: fabricanteId, tecnologia_id: tecnologiaId, modelo_id: modeloId,
    tipo_ativo_id: tipoId, status: 'ATIVO',
  });
  [ativo2Id] = await db('ativos').insert({
    business_unit_id: buId, descricao: 'Ativo Att 2', numero_serie: 'SN-ATT-002',
    fabricante_id: fabricanteId, tecnologia_id: tecnologiaId, modelo_id: modeloId,
    tipo_ativo_id: tipoId, status: 'ATIVO',
  });
  [cicloId] = await db('base_instalada_ciclos').insert({
    business_unit_id: buId, ativo_id: ativoId,
    ciclo_codigo: 'ATT-CICLO', status: 'ATIVO', situacao: 'ATIVO',
    monitoramento: false, troca_tecnica: false, data_inicio: new Date(),
  });
});

afterAll(async () => {
  await db('attachments').whereIn('business_unit_id', [buId, buOtherId]).del().catch(() => {});
  await db('base_instalada_ciclos').where({ business_unit_id: buId }).del().catch(() => {});
  await db('ativos').whereIn('business_unit_id', [buId, buOtherId]).del().catch(() => {});
  await db('modelos_ativo').where({ business_unit_id: buId }).del().catch(() => {});
  await db('tipos_ativo').where({ business_unit_id: buId }).del().catch(() => {});
  await db('tecnologias').where({ business_unit_id: buId }).del().catch(() => {});
  await db('fabricantes').where({ business_unit_id: buId }).del().catch(() => {});
  await db('business_units').whereIn('id', [buId, buOtherId]).del().catch(() => {});
  await db.destroy();
});

const pdfBuf = Buffer.from('%PDF-1.4 fake pdf content');
const xmlBuf = Buffer.from('<?xml version="1.0" ?><nfe/>', 'utf-8');

// ─── upload — validations ─────────────────────────────────────────────────────

describe('AttachmentsService.upload — validations', () => {
  afterEach(() => db('attachments').where({ business_unit_id: buId }).del().catch(() => {}));

  test('faz upload de PDF na categoria NF_PDF', async () => {
    const result = await AttachmentsService.upload({
      entityType: 'CICLO', entityId: cicloId, category: 'NF_PDF',
      originalFileName: 'nota.pdf', mimeType: 'application/pdf',
      buffer: pdfBuf, buId, actorId,
    });
    expect(result.id).toBeGreaterThan(0);
    expect(result.category).toBe('NF_PDF');
    expect(FileStorageService.save).toHaveBeenCalled();
  });

  test('faz upload de XML na categoria NF_XML', async () => {
    const result = await AttachmentsService.upload({
      entityType: 'CICLO', entityId: cicloId, category: 'NF_XML',
      originalFileName: 'nota.xml', mimeType: 'application/xml',
      buffer: xmlBuf, buId, actorId,
    });
    expect(result.category).toBe('NF_XML');
  });

  test('rejeita categoria inválida', async () => {
    await expect(AttachmentsService.upload({
      entityType: 'CICLO', entityId: cicloId, category: 'INVALIDA' as any,
      originalFileName: 'x.pdf', mimeType: 'application/pdf',
      buffer: pdfBuf, buId, actorId,
    })).rejects.toMatchObject({ status: 400 });
  });

  test('rejeita MIME não permitido para categoria', async () => {
    await expect(AttachmentsService.upload({
      entityType: 'CICLO', entityId: cicloId, category: 'NF_XML',
      originalFileName: 'nota.pdf', mimeType: 'application/pdf', // PDF not allowed for NF_XML
      buffer: pdfBuf, buId, actorId,
    })).rejects.toMatchObject({ status: 400 });
  });

  test('rejeita arquivo maior que 10 MB', async () => {
    const bigBuffer = Buffer.alloc(11 * 1024 * 1024, 0);
    await expect(AttachmentsService.upload({
      entityType: 'CICLO', entityId: cicloId, category: 'NF_PDF',
      originalFileName: 'big.pdf', mimeType: 'application/pdf',
      buffer: bigBuffer, buId, actorId,
    })).rejects.toMatchObject({ status: 400 });
  });

  test('rejeita ciclo de outra BU', async () => {
    await expect(AttachmentsService.upload({
      entityType: 'CICLO', entityId: cicloId, category: 'NF_PDF',
      originalFileName: 'nota.pdf', mimeType: 'application/pdf',
      buffer: pdfBuf, buId: buOtherId, actorId,
    })).rejects.toMatchObject({ status: 404 });
  });

  test('rejeita cicloId inexistente', async () => {
    await expect(AttachmentsService.upload({
      entityType: 'CICLO', entityId: 999999, category: 'NF_PDF',
      originalFileName: 'nota.pdf', mimeType: 'application/pdf',
      buffer: pdfBuf, buId, actorId,
    })).rejects.toMatchObject({ status: 404 });
  });
});

// ─── list ─────────────────────────────────────────────────────────────────────

describe('AttachmentsService.list', () => {
  let attId1: number, attId2: number;

  beforeAll(async () => {
    const a1 = await AttachmentsService.upload({
      entityType: 'CICLO', entityId: cicloId, category: 'NF_PDF',
      originalFileName: 'nf.pdf', mimeType: 'application/pdf',
      buffer: pdfBuf, buId, actorId,
    });
    const a2 = await AttachmentsService.upload({
      entityType: 'CICLO', entityId: cicloId, category: 'NF_XML',
      originalFileName: 'nf.xml', mimeType: 'application/xml',
      buffer: xmlBuf, buId, actorId,
    });
    attId1 = a1.id;
    attId2 = a2.id;
  });

  afterAll(() => db('attachments').where({ business_unit_id: buId }).del().catch(() => {}));

  test('lista todos os anexos do ciclo', async () => {
    const result = await AttachmentsService.list({ entityType: 'CICLO', entityId: cicloId, buId });
    expect(result.length).toBeGreaterThanOrEqual(2);
  });

  test('filtra por categoria', async () => {
    const result = await AttachmentsService.list({ entityType: 'CICLO', entityId: cicloId, buId, category: 'NF_PDF' });
    expect(result.every((r: any) => r.category === 'NF_PDF')).toBe(true);
  });

  test('não retorna anexos de outra BU (ciclo de outra BU → 404)', async () => {
    await expect(AttachmentsService.list({ entityType: 'CICLO', entityId: cicloId, buId: buOtherId }))
      .rejects.toMatchObject({ status: 404 });
  });
});

// ─── remove ───────────────────────────────────────────────────────────────────

describe('AttachmentsService.remove', () => {
  afterEach(() => db('attachments').where({ business_unit_id: buId }).del().catch(() => {}));

  test('remove anexo (soft delete)', async () => {
    const att = await AttachmentsService.upload({
      entityType: 'CICLO', entityId: cicloId, category: 'NF_PDF',
      originalFileName: 'del.pdf', mimeType: 'application/pdf',
      buffer: pdfBuf, buId, actorId,
    });
    await AttachmentsService.remove(att.id, cicloId, buId, actorId);
    await expect(AttachmentsService.getById(att.id, buId)).rejects.toMatchObject({ status: 404 });
  });

  test('rejeita remoção de outra BU', async () => {
    const att = await AttachmentsService.upload({
      entityType: 'CICLO', entityId: cicloId, category: 'NF_PDF',
      originalFileName: 'sec.pdf', mimeType: 'application/pdf',
      buffer: pdfBuf, buId, actorId,
    });
    await expect(AttachmentsService.remove(att.id, cicloId, buOtherId, actorId)).rejects.toMatchObject({ status: 404 });
  });
});

// ─── countByEntity ────────────────────────────────────────────────────────────

describe('AttachmentsService.countByEntity', () => {
  afterEach(() => db('attachments').where({ business_unit_id: buId }).del().catch(() => {}));

  test('conta anexos por entidade', async () => {
    await AttachmentsService.upload({
      entityType: 'CICLO', entityId: cicloId, category: 'NF_PDF',
      originalFileName: 'c1.pdf', mimeType: 'application/pdf',
      buffer: pdfBuf, buId, actorId,
    });
    await AttachmentsService.upload({
      entityType: 'CICLO', entityId: cicloId, category: 'NF_XML',
      originalFileName: 'c2.xml', mimeType: 'application/xml',
      buffer: xmlBuf, buId, actorId,
    });

    const counts = await AttachmentsService.countByEntity('CICLO', [cicloId], buId);
    expect(counts[cicloId]).toBe(2);
  });

  test('retorna 0 para entidade sem anexos', async () => {
    const [fakeId] = await db('base_instalada_ciclos').insert({
      business_unit_id: buId, ativo_id: ativo2Id,
      ciclo_codigo: 'NOANEX-001', status: 'ATIVO', situacao: 'ATIVO',
      monitoramento: false, troca_tecnica: false, data_inicio: new Date(),
    });
    const counts = await AttachmentsService.countByEntity('CICLO', [fakeId], buId);
    expect(counts[fakeId] ?? 0).toBe(0);
    await db('base_instalada_ciclos').where({ id: fakeId }).del().catch(() => {});
  });

  test('retorna objeto vazio para lista vazia de IDs', async () => {
    const counts = await AttachmentsService.countByEntity('CICLO', [], buId);
    expect(counts).toEqual({});
  });
});
