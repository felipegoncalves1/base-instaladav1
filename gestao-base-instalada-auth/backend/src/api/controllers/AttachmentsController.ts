import multer from 'multer';
import { Response, NextFunction } from 'express';
import { AttachmentsService, AttachmentCategory } from '../../services/AttachmentsService';
import { sendSuccess, sendError, sendServiceError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';

// Extend AuthenticatedRequest to include multer's file property
type MulterRequest = AuthenticatedRequest & { file?: Express.Multer.File };

// ─── Multer — memory storage (validate before writing to disk) ────────────────

const MAX_MB = 10;

const upload = multer({
  storage: multer.memoryStorage(),
  limits: { fileSize: MAX_MB * 1024 * 1024, files: 1 }, // 10 MB hard limit
});

/**
 * Recebe o arquivo (campo "file"). Os erros do multer (arquivo grande, campo
 * errado, dois arquivos) antes viravam 500 "Erro interno"; agora respondem 400.
 */
export function uploadMiddleware(req: MulterRequest, res: Response, next: NextFunction): void {
  upload.single('file')(req as any, res as any, (err: unknown) => {
    if (!err) return next();
    const code = (err as any)?.code;
    const message = code === 'LIMIT_FILE_SIZE'
      ? `Arquivo excede o tamanho máximo de ${MAX_MB} MB.`
      : code === 'LIMIT_UNEXPECTED_FILE' || code === 'LIMIT_FILE_COUNT'
        ? 'Envie um único arquivo no campo "file".'
        : 'Não foi possível receber o arquivo.';
    sendError(res, message, [{ field: 'file', message }], 400, 'VALIDATION_ERROR');
  });
}

/**
 * O multer lê o nome em latin1: "Relatório.pdf" chegava como "RelatÃ³rio.pdf".
 * Quando o nome já veio decodificado em UTF-8 (ex.: `filename*=UTF-8''…`, que o busboy
 * decodifica), converter de novo o estragava ("Relat�rio.pdf"): nesse caso fica como
 * veio — caractere acima de U+00FF (não é latin1) ou conversão que gera U+FFFD.
 */
export function originalNameUtf8(name: string): string {
  if (/[^\u0000-ÿ]/.test(name)) return name;
  const converted = Buffer.from(name, 'latin1').toString('utf8');
  return converted.includes('�') ? name : converted;
}

/**
 * `filename*` (RFC 6266/5987) leva o nome real com acentos; `filename` é a reserva
 * ASCII. Antes ia só `filename="Relat%C3%B3rio.pdf"`, e o navegador salvava assim.
 */
export function contentDisposition(name: string): string {
  const ascii = name.normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/[^\x20-\x7E]/g, '_').replace(/["\\]/g, '_');
  return `attachment; filename="${ascii}"; filename*=UTF-8''${encodeURIComponent(name)}`;
}

// ─── Controller ───────────────────────────────────────────────────────────────

export class AttachmentsController {

  // POST /v1/base-instalada/:cicloId/attachments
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
        originalFileName: originalNameUtf8(req.file.originalname),
        mimeType: req.file.mimetype,
        buffer: req.file.buffer,
        buId,
        actorId,
        scope: req.operationalScope,
      });

      sendSuccess(res, result, 'Anexo enviado com sucesso.', 201);
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao enviar anexo.');
    }
  }

  // GET /v1/base-instalada/:cicloId/attachments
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
        scope: req.operationalScope,
      });

      sendSuccess(res, rows, 'Anexos carregados.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao listar anexos.');
    }
  }

  // GET /v1/base-instalada/:cicloId/attachments/:id/download
  static async download(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId    = req.activeBusinessUnitId!;
      const cicloId = Number(req.params.cicloId);
      const id      = Number(req.params.id);

      const { stream, att } = await AttachmentsService.download(id, cicloId, buId, req.operationalScope);

      res.setHeader('Content-Type', att.mime_type);
      res.setHeader('Content-Disposition', contentDisposition(att.original_file_name));
      res.setHeader('Content-Length', att.size_bytes);

      stream.pipe(res);
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao baixar anexo.');
    }
  }

  // DELETE /v1/base-instalada/:cicloId/attachments/:id
  static async remove(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId    = req.activeBusinessUnitId!;
      const actorId = req.user!.id;
      const cicloId = Number(req.params.cicloId);
      const id      = Number(req.params.id);

      await AttachmentsService.remove(id, cicloId, buId, actorId, req.operationalScope);
      sendSuccess(res, null, 'Anexo removido com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao remover anexo.');
    }
  }
}
