import path from 'path';
import { v4 as uuidv4 } from 'uuid';
import db from '../config/db';
import { AuditService } from './AuditService';
import { FileStorageService } from './FileStorageService';

// ─── Constants ────────────────────────────────────────────────────────────────

export const ATTACHMENT_CATEGORIES = ['NF_XML', 'NF_PDF', 'CARTA', 'COMPROVANTE', 'OUTRO'] as const;
export type AttachmentCategory = typeof ATTACHMENT_CATEGORIES[number];

// MIME types allowed per category
const ALLOWED_MIMES: Record<string, string[]> = {
  NF_XML:      ['application/xml', 'text/xml'],
  NF_PDF:      ['application/pdf'],
  CARTA:       ['application/pdf', 'image/jpeg', 'image/png'],
  COMPROVANTE: ['application/pdf', 'image/jpeg', 'image/png'],
  OUTRO:       ['application/pdf', 'application/xml', 'text/xml', 'image/jpeg', 'image/png'],
};

const MAX_SIZE_BYTES = 10 * 1024 * 1024; // 10 MB

// ─── Interfaces ───────────────────────────────────────────────────────────────

export interface UploadAttachmentPayload {
  entityType: string;   // 'CICLO'
  entityId: number;
  category: AttachmentCategory;
  originalFileName: string;
  mimeType: string;
  buffer: Buffer;
  buId: number;
  actorId: number;
}

export interface ListAttachmentsParams {
  entityType: string;
  entityId: number;
  buId: number;
  category?: AttachmentCategory;
}

// ─── Service ──────────────────────────────────────────────────────────────────

export class AttachmentsService {

  // ── Upload ────────────────────────────────────────────────────────────────

  public static async upload(payload: UploadAttachmentPayload) {
    const { entityType, entityId, category, originalFileName, mimeType, buffer, buId, actorId } = payload;

    // Validate category
    if (!ATTACHMENT_CATEGORIES.includes(category as any)) {
      throw Object.assign(new Error(`Categoria inválida. Válidas: ${ATTACHMENT_CATEGORIES.join(', ')}.`), { status: 400 });
    }

    // Validate MIME
    const allowedMimes = ALLOWED_MIMES[category] ?? [];
    if (!allowedMimes.includes(mimeType)) {
      throw Object.assign(new Error(`Tipo de arquivo não permitido para categoria ${category}.`), { status: 400 });
    }

    // Validate size
    if (buffer.length > MAX_SIZE_BYTES) {
      throw Object.assign(new Error('Arquivo excede o tamanho máximo de 10 MB.'), { status: 400 });
    }

    // BU-entity ownership check (ciclos only for now)
    if (entityType === 'CICLO') {
      const ciclo = await db('base_instalada_ciclos')
        .where({ id: entityId, business_unit_id: buId })
        .whereNull('deleted_at')
        .first();
      if (!ciclo) throw Object.assign(new Error('Ciclo não encontrado ou sem acesso.'), { status: 404 });
    }

    // Build safe stored filename: <uuid>.<ext>
    const ext = path.extname(originalFileName).toLowerCase() || '';
    const fileName = `${uuidv4()}${ext}`;
    const subDir = `${entityType.toLowerCase()}/${entityId}`;

    const stored = await FileStorageService.save(subDir, fileName, buffer);

    const [id] = await db('attachments').insert({
      business_unit_id: buId,
      entity_type: entityType,
      entity_id: entityId,
      category,
      file_name: stored.fileName,
      original_file_name: originalFileName,
      mime_type: mimeType,
      size_bytes: stored.sizeBytes,
      storage_path: stored.storagePath,
      checksum: stored.checksum,
      uploaded_by: actorId,
      uploaded_at: db.fn.now(),
    });

    await AuditService.log({
      actorUserId: actorId,
      action: 'upload_anexo',
      entity: 'attachments',
      recordId: id,
      result: 'SUCCESS',
      newValues: { entityType, entityId, category, fileName, originalFileName, sizeBytes: stored.sizeBytes },
    });

    return this.getById(id, buId);
  }

  // ── List ─────────────────────────────────────────────────────────────────

  public static async list(params: ListAttachmentsParams) {
    const { entityType, entityId, buId, category } = params;

    let q = db('attachments as att')
      .where({
        'att.entity_type': entityType,
        'att.entity_id': entityId,
        'att.business_unit_id': buId,
      })
      .whereNull('att.deleted_at')
      .leftJoin('users as u', 'att.uploaded_by', 'u.id')
      .select(
        'att.id', 'att.category', 'att.original_file_name', 'att.mime_type',
        'att.size_bytes', 'att.uploaded_at', 'att.checksum',
        'u.name as uploaded_by_name',
      )
      .orderBy('att.uploaded_at', 'desc');

    if (category) q = q.where('att.category', category);

    return q;
  }

  // ── Get by ID (BU-scoped) ────────────────────────────────────────────────

  public static async getById(id: number, buId: number) {
    const row = await db('attachments')
      .where({ id, business_unit_id: buId })
      .whereNull('deleted_at')
      .first();
    if (!row) throw Object.assign(new Error('Anexo não encontrado.'), { status: 404 });
    return row;
  }

  // ── Download ─────────────────────────────────────────────────────────────

  public static async download(id: number, buId: number) {
    const att = await this.getById(id, buId);
    const stream = FileStorageService.readStream(att.storage_path);
    return { stream, att };
  }

  // ── Soft delete ───────────────────────────────────────────────────────────

  public static async remove(id: number, buId: number, actorId: number) {
    const att = await this.getById(id, buId);

    await db('attachments').where({ id, business_unit_id: buId }).update({ deleted_at: db.fn.now() });

    // Best-effort physical delete — don't let FS error fail the request
    await FileStorageService.delete(att.storage_path).catch(() => null);

    await AuditService.log({
      actorUserId: actorId,
      action: 'remocao_anexo',
      entity: 'attachments',
      recordId: id,
      result: 'SUCCESS',
      oldValues: { entityType: att.entity_type, entityId: att.entity_id, category: att.category, originalFileName: att.original_file_name },
    });
  }

  // ── Count per entity (for dossiê summaries) ────────────────────────────────

  public static async countByEntity(entityType: string, entityIds: number[], buId: number): Promise<Record<number, number>> {
    if (entityIds.length === 0) return {};

    const rows = await db('attachments')
      .where({ entity_type: entityType, business_unit_id: buId })
      .whereIn('entity_id', entityIds)
      .whereNull('deleted_at')
      .groupBy('entity_id')
      .select('entity_id', db.raw('COUNT(*) as total'));

    const map: Record<number, number> = {};
    for (const r of rows) map[Number(r.entity_id)] = Number(r.total);
    return map;
  }
}
