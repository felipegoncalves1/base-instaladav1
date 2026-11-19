import { Response } from 'express';
import { LocalidadesService } from '../../services/LocalidadesService';
import { sendSuccess, sendError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';

export class LocalidadesController {

  static async list(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId  = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const { page, pageSize, search, cliente_id, status, cidade, estado, codigo_localidade, sort } = req.query as any;

      const result = await LocalidadesService.listLocalidades(buId, scope, {
        page:               page      ? Number(page) : undefined,
        pageSize:           pageSize  ? Number(pageSize) : undefined,
        search,
        cliente_id:         cliente_id         ? Number(cliente_id) : undefined,
        status,
        cidade,
        estado,
        codigo_localidade,
        sort,
      });

      sendSuccess(res, result, 'Localidades listadas com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao listar localidades.', null, err.status || 500);
    }
  }

  static async getById(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId  = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const loc   = await LocalidadesService.getLocalidadeById(Number(req.params.id), buId, scope);
      sendSuccess(res, loc, 'Localidade carregada.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao carregar localidade.', null, err.status || 500);
    }
  }

  static async create(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const result = await LocalidadesService.createLocalidade(
        buId, req.body, req.user!.id, req.ip, req.get('user-agent')
      );
      sendSuccess(res, result, 'Localidade criada com sucesso.', 201);
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao criar localidade.', null, err.status || 500);
    }
  }

  static async update(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      await LocalidadesService.updateLocalidade(
        Number(req.params.id), buId, req.body, req.user!.id, req.ip, req.get('user-agent')
      );
      sendSuccess(res, null, 'Localidade atualizada com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao atualizar localidade.', null, err.status || 500);
    }
  }

  static async remove(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      await LocalidadesService.deleteLocalidade(
        Number(req.params.id), buId, req.user!.id, req.ip, req.get('user-agent')
      );
      sendSuccess(res, null, 'Localidade excluída com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao excluir localidade.', null, err.status || 500);
    }
  }
}
