import { Response } from 'express';
import { sendSuccess, sendError } from '../utils/response';
import { ContratosService } from '../../services/ContratosService';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';

export class ContratosController {
  static async listContratos(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const { page, pageSize, search, status, tipo, projeto_id, numero_contrato, data_inicio, data_fim, sort } = req.query as any;

      const result = await ContratosService.listContratos(buId, scope, {
        page: page ? Number(page) : undefined,
        pageSize: pageSize ? Number(pageSize) : undefined,
        search,
        status,
        tipo,
        projeto_id: projeto_id ? Number(projeto_id) : undefined,
        numero_contrato,
        data_inicio,
        data_fim,
        sort
      });

      sendSuccess(res, result, 'Contratos listados com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao listar contratos.', null, err.status || 500);
    }
  }

  static async getContrato(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const id = Number(req.params.id);

      const row = await ContratosService.getContratoById(id, buId, scope);
      sendSuccess(res, row, 'Contrato encontrado.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao buscar contrato.', null, err.status || 500);
    }
  }

  static async createContrato(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const actorId = req.user!.id;

      const result = await ContratosService.createContrato(buId, req.body, scope, actorId, req.ip, req.get('user-agent'));
      sendSuccess(res, result, 'Contrato criado com sucesso.', 201);
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao criar contrato.', null, err.status || 500);
    }
  }

  static async updateContrato(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const id = Number(req.params.id);
      const actorId = req.user!.id;

      await ContratosService.updateContrato(id, buId, req.body, scope, actorId, req.ip, req.get('user-agent'));
      sendSuccess(res, null, 'Contrato atualizado com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao atualizar contrato.', null, err.status || 500);
    }
  }

  static async deleteContrato(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const id = Number(req.params.id);
      const actorId = req.user!.id;

      await ContratosService.deleteContrato(id, buId, scope, actorId, req.ip, req.get('user-agent'));
      sendSuccess(res, null, 'Contrato cancelado com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao cancelar contrato.', null, err.status || 500);
    }
  }
}
