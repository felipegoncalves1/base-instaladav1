import { Response } from 'express';
import { sendSuccess, sendServiceError } from '../utils/response';
import { ContratosService } from '../../services/ContratosService';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import db from '../../config/db';
import { attachVersion } from '../../utils/concurrency';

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
      sendServiceError(res, err, 'Erro ao listar contratos.');
    }
  }

  static async getContrato(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const id = Number(req.params.id);

      const row = await ContratosService.getContratoById(id, buId, scope);
      await attachVersion(db, 'contratos', row as any); // versão para o conflito de edição
      sendSuccess(res, row, 'Contrato encontrado.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao buscar contrato.');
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
      sendServiceError(res, err, 'Erro ao criar contrato.');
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
      sendServiceError(res, err, 'Erro ao atualizar contrato.');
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
      sendServiceError(res, err, 'Erro ao cancelar contrato.');
    }
  }
}
