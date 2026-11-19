import multer from 'multer';
import { Response } from 'express';
import { AttachmentsService, AttachmentCategory } from '../../services/AttachmentsService';
import { sendSuccess, sendError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';

// Extend AuthenticatedRequest to include multer's file property
type MulterRequest = AuthenticatedRequest & { file?: Express.Multer.File };

// ─── Multer — memory storage (validate before writing to disk) ────────────────

const upload = multer({
  storage: multer.memoryStorage(),
  limits: { fileSize: 10 * 1024 * 1024 }, // 10 MB hard limit
});

export const uploadMiddleware = upload.single('file');

// ─── Controller ───────────────────────────────────────────────────────────────

export class AttachmentsController {

  // POST /v1/ciclos/:cicloId/attachments
  static async upload(req: MulterRequest, res: Response): Promise<void> {
    try {
      const buId    = req.activeBusinessUnitId!;
      const actorId = req.user!.id;
      const cicloId = Number(req.params.cicloId);
      const category = req.body?.category as AttachmentCategory;

      if (!req.file) {
        sendError(res, 'Nenhum arquivo enviado.', null, 400);
        return;
      }

      const result = await AttachmentsService.upload({
        entityType: 'CICLO',
        entityId: cicloId,
        category,
        originalFileName: req.file.originalname,
        mimeType: req.file.mimetype,
        buffer: req.file.buffer,
        buId,
        actorId,
      });

      sendSuccess(res, result, 'Anexo enviado com sucesso.', 201);
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao enviar anexo.', null, err.status || 500);
    }
  }

  // GET /v1/ciclos/:cicloId/attachments
  static async list(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId    = req.activeBusinessUnitId!;
      const cicloId = Number(req.params.cicloId);
      const category = req.query.category as AttachmentCategory | undefined;

      const rows = await AttachmentsService.list({
        entityType: 'CICLO',
        entityId: cicloId,
        buId,
        category,
      });

      sendSuccess(res, rows, 'Anexos carregados.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao listar anexos.', null, err.status || 500);
    }
  }

  // GET /v1/ciclos/:cicloId/attachments/:id/download
  static async download(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const id   = Number(req.params.id);

      const { stream, att } = await AttachmentsService.download(id, buId);

      res.setHeader('Content-Type', att.mime_type);
      res.setHeader('Content-Disposition', `attachment; filename="${encodeURIComponent(att.original_file_name)}"`);
      res.setHeader('Content-Length', att.size_bytes);

      stream.pipe(res);
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao baixar anexo.', null, err.status || 500);
    }
  }

  // DELETE /v1/ciclos/:cicloId/attachments/:id
  static async remove(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId    = req.activeBusinessUnitId!;
      const actorId = req.user!.id;
      const id      = Number(req.params.id);

      await AttachmentsService.remove(id, buId, actorId);
      sendSuccess(res, null, 'Anexo removido com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao remover anexo.', null, err.status || 500);
    }
  }
}
