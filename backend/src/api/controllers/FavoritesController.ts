import { Response } from 'express';
import { sendSuccess, sendError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { OperationalScopeService } from '../../services/OperationalScopeService';
import { FavoritesService } from '../../services/FavoritesService';

export class FavoritesController {

  public static async list(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const userId = req.user!.id;
      const buId   = req.activeBusinessUnitId!;

      const scope = await OperationalScopeService.getUserOperationalScope(userId, buId);
      const favorites = await FavoritesService.list(userId, scope.permissions);

      sendSuccess(res, favorites, 'Favoritos listados.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao listar favoritos.', null, err.status || 500);
    }
  }

  public static async toggle(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { type, key, label, route, moduleName, icon, sortOrder } = req.body;

    if (!key || !label || !route) {
      sendError(res, 'key, label e route são obrigatórios.', null, 400);
      return;
    }

    const userId  = req.user!.id;
    const buId    = req.activeBusinessUnitId!;
    const actorId = userId;

    try {
      const scope = await OperationalScopeService.getUserOperationalScope(userId, buId);
      const result = await FavoritesService.toggle(
        userId,
        { type: type ?? 'MENU', key, label, route, moduleName: moduleName ?? null, icon: icon ?? null, sortOrder: sortOrder ?? 0 },
        scope.permissions,
        actorId,
        req.ip,
        req.get('user-agent')
      );

      sendSuccess(res, result, result.added ? 'Favorito adicionado.' : 'Favorito removido.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao alternar favorito.', null, err.status || 500);
    }
  }

  public static async remove(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { id } = req.params;
    const userId = req.user!.id;

    try {
      await FavoritesService.remove(userId, Number(id), userId, req.ip, req.get('user-agent'));
      sendSuccess(res, null, 'Favorito removido.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao remover favorito.', null, err.status || 500);
    }
  }
}
