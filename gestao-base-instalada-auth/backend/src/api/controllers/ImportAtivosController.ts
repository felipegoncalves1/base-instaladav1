import { Response, NextFunction } from 'express';
import multer from 'multer';
import { sendError, sendServiceError, sendSuccess } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { IMPORT_MAX_BYTES, ImportAtivosService, ImportError } from '../../services/ImportAtivosService';

type UploadRequest = AuthenticatedRequest & { file?: Express.Multer.File };

const upload = multer({
  storage: multer.memoryStorage(),
  limits: { fileSize: IMPORT_MAX_BYTES, files: 1 },
  fileFilter: (_req, file, cb) => {
    if (/\.(xlsx|csv)$/i.test(file.originalname)) cb(null, true);
    else cb(new ImportError('Envie uma planilha .xlsx ou .csv.'));
  },
});

/** Recebe o arquivo (campo "file"), com mensagens claras para tamanho e tipo. */
export function importUpload(req: UploadRequest, res: Response, next: NextFunction): void {
  upload.single('file')(req as any, res as any, (err: unknown) => {
    if (!err) return next();
    const message = (err as any)?.code === 'LIMIT_FILE_SIZE'
      ? `Arquivo grande demais: o limite é ${IMPORT_MAX_BYTES / (1024 * 1024)} MB.`
      : (err as Error)?.message || 'Não foi possível receber o arquivo.';
    sendError(res, message, [{ field: 'file', message }], 400, 'VALIDATION_ERROR');
  });
}

function requireFile(req: UploadRequest): Express.Multer.File {
  if (!req.file) throw new ImportError('Escolha a planilha para importar.');
  // O multer lê o nome em latin1: "Importação.xlsx" chegava como "ImportaÃ§Ã£o.xlsx".
  req.file.originalname = Buffer.from(req.file.originalname, 'latin1').toString('utf8');
  return req.file;
}

function fail(res: Response, err: unknown, fallback: string): void {
  if (err instanceof ImportError) {
    sendError(res, err.message, [], err.status, 'VALIDATION_ERROR');
    return;
  }
  sendServiceError(res, err, fallback);
}

export class ImportAtivosController {
  /** POST /v1/ativos/importar/previa (multipart: file) */
  static async previa(req: UploadRequest, res: Response): Promise<void> {
    try {
      const file = requireFile(req);
      sendSuccess(res, await ImportAtivosService.previa(req.activeBusinessUnitId!, file.buffer, file.originalname));
    } catch (err) {
      fail(res, err, 'Não foi possível ler a planilha.');
    }
  }

  /** POST /v1/ativos/importar (multipart: file, justificativa?) — grava só as linhas válidas. */
  static async importar(req: UploadRequest, res: Response): Promise<void> {
    try {
      const file = requireFile(req);
      const justificativa = typeof req.body?.justificativa === 'string' ? req.body.justificativa : undefined;
      const result = await ImportAtivosService.importar(
        req.activeBusinessUnitId!, file.buffer, file.originalname, req.user!.id, justificativa, req.ip, req.get('user-agent'),
      );
      sendSuccess(res, result, 'Importação concluída.');
    } catch (err) {
      fail(res, err, 'Não foi possível importar a planilha.');
    }
  }
}
