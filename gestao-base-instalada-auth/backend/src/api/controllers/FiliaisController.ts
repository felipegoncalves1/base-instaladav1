import { Response } from 'express';
import { FiliaisService } from '../../services/FiliaisService';
import { sendSuccess, sendServiceError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';

export class FiliaisController {

  static async list(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const { page, pageSize, search, status, cidade, estado, sort } = req.query as any;

      const result = await FiliaisService.list(buId, {
        page:     page     ? Number(page)     : undefined,
        pageSize: pageSize ? Number(pageSize) : undefined,
        search,
        status,
        cidade,
        estado,
        sort,
      });

      sendSuccess(res, result, 'Filiais listadas com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao listar filiais.');
    }
  }

  static async getById(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId  = req.activeBusinessUnitId!;
      const filial = await FiliaisService.getById(Number(req.params.id), buId);
      sendSuccess(res, filial, 'Filial carregada.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao carregar filial.');
    }
  }

  static async create(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId    = req.activeBusinessUnitId!;
      const actorId = req.user!.id;
      const result  = await FiliaisService.create(buId, actorId, req.body);
      sendSuccess(res, result, 'Filial criada com sucesso.', 201);
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao criar filial.');
    }
  }

  static async update(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId    = req.activeBusinessUnitId!;
      const actorId = req.user!.id;
      const result  = await FiliaisService.update(Number(req.params.id), buId, actorId, req.body);
      sendSuccess(res, result, 'Filial atualizada com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao atualizar filial.');
    }
  }

  static async remove(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId    = req.activeBusinessUnitId!;
      const actorId = req.user!.id;
      await FiliaisService.remove(Number(req.params.id), buId, actorId);
      sendSuccess(res, null, 'Filial removida com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao remover filial.');
    }
  }
}
