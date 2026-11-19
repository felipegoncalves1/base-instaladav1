import { Response } from 'express';
import { sendSuccess, sendError } from '../utils/response';
import { DashboardService } from '../../services/DashboardService';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';

export class DashboardController {
  static async getDashboard(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const { data_inicio, data_fim, cliente_id, projeto_id, contrato_id, ativo_id, status_ciclo, situacao, status_operacional, tipo_ativo_id, fabricante_id, modelo_id } = req.query as any;
      const result = await DashboardService.getDashboard(buId, scope, {
        data_inicio: data_inicio || undefined,
        data_fim: data_fim || undefined,
        cliente_id: cliente_id ? Number(cliente_id) : undefined,
        projeto_id: projeto_id ? Number(projeto_id) : undefined,
        contrato_id: contrato_id ? Number(contrato_id) : undefined,
        ativo_id: ativo_id ? Number(ativo_id) : undefined,
        status_ciclo: status_ciclo || undefined,
        situacao: situacao || undefined,
        status_operacional: status_operacional || undefined,
        tipo_ativo_id: tipo_ativo_id ? Number(tipo_ativo_id) : undefined,
        fabricante_id: fabricante_id ? Number(fabricante_id) : undefined,
        modelo_id: modelo_id ? Number(modelo_id) : undefined,
      });
      sendSuccess(res, result, 'Dashboard carregado com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao carregar dashboard.', null, err.status || 500);
    }
  }
}
