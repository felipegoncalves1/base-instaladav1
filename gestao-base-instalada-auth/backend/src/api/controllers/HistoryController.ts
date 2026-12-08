import { Response } from 'express';
import { sendError, sendServiceError, sendSuccess } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { HistoryError, HistoryService, type HistoryResource } from '../../services/HistoryService';

/** GET /v1/<recurso>/:id/alteracoes — handler por recurso (a permissão de leitura vem na rota). */
export function historyHandler(resource: HistoryResource) {
  return async (req: AuthenticatedRequest, res: Response): Promise<void> => {
    try {
      const id = Number(req.params.id);
      if (!Number.isInteger(id) || id <= 0) {
        sendError(res, 'Registro não encontrado.', null, 404, 'NOT_FOUND');
        return;
      }
      const entries = await HistoryService.get(resource, id, req.activeBusinessUnitId!);
      sendSuccess(res, entries);
    } catch (err) {
      if (err instanceof HistoryError) {
        sendError(res, err.message, null, err.status, err.status === 404 ? 'NOT_FOUND' : 'BAD_REQUEST');
        return;
      }
      sendServiceError(res, err, 'Não foi possível carregar o histórico.');
    }
  };
}
