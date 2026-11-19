import { Response } from 'express';
import { sendSuccess, sendError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { OperationalScopeService } from '../../services/OperationalScopeService';
import { HomeService } from '../../services/HomeService';

export class HomeController {
  public static async get(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const userId = req.user!.id;
      const buId   = req.activeBusinessUnitId!;

      const scope = await OperationalScopeService.getUserOperationalScope(userId, buId);
      const data  = await HomeService.getHomeData(userId, buId, scope, req.user!);

      sendSuccess(res, data, 'Dados da tela Início carregados.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao carregar dados da Home.', null, err.status || 500);
    }
  }
}
