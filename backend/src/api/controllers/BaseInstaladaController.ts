import { Response } from 'express';
import { sendSuccess, sendError } from '../utils/response';
import { BaseInstaladaService } from '../../services/BaseInstaladaService';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';

export class BaseInstaladaController {
  static async getProjectOverview(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const projectId = Number(req.params.projectId);
      if (!projectId || isNaN(projectId)) {
        sendError(res, 'ID do projeto inválido.', null, 400);
        return;
      }
      const buId  = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const data  = await BaseInstaladaService.getProjectOverview(projectId, buId, scope);
      sendSuccess(res, data, 'Overview do projeto carregado.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao carregar overview do projeto.', null, err.status || 500);
    }
  }

  static async listProjetosComAtivos(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const result = await BaseInstaladaService.listProjetosComAtivos(
        buId,
        scope.isGlobalBuAccess,
        scope.allowedProjectIds
      );
      sendSuccess(res, result, 'Projetos com equipamentos ativos.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao listar projetos.', null, err.status || 500);
    }
  }

  static async listCiclos(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const {
        page, pageSize, search, status, situacao, status_operacional,
        ativo_id, cliente_id, projeto_id, contrato_id, localidade_id,
        numero_serie, patrimonio, ciclo_codigo, data_inicio, data_fim, sort
      } = req.query as any;

      const result = await BaseInstaladaService.listCiclos(buId, scope, {
        page: page ? Number(page) : undefined,
        pageSize: pageSize ? Number(pageSize) : undefined,
        search,
        status,
        situacao,
        status_operacional,
        ativo_id:     ativo_id     ? Number(ativo_id)     : undefined,
        cliente_id:   cliente_id   ? Number(cliente_id)   : undefined,
        projeto_id:   projeto_id   ? Number(projeto_id)   : undefined,
        contrato_id:  contrato_id  ? Number(contrato_id)  : undefined,
        localidade_id: localidade_id ? Number(localidade_id) : undefined,
        numero_serie,
        patrimonio,
        ciclo_codigo,
        data_inicio,
        data_fim,
        sort,
      });

      sendSuccess(res, result, 'Ciclos listados com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao listar ciclos.', null, err.status || 500);
    }
  }

  static async getCiclo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const id = Number(req.params.id);

      const row = await BaseInstaladaService.getCicloById(id, buId, scope);
      sendSuccess(res, row, 'Ciclo encontrado.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao buscar ciclo.', null, err.status || 500);
    }
  }

  static async createCiclo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const actorId = req.user!.id;

      const result = await BaseInstaladaService.createCiclo(
        buId, req.body, scope, actorId, req.ip, req.get('user-agent')
      );
      sendSuccess(res, result, 'Ciclo criado com sucesso.', 201);
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao criar ciclo.', null, err.status || 500);
    }
  }

  static async updateCiclo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const id = Number(req.params.id);
      const actorId = req.user!.id;

      await BaseInstaladaService.updateCiclo(
        id, buId, req.body, scope, actorId, req.ip, req.get('user-agent')
      );
      sendSuccess(res, null, 'Ciclo atualizado com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao atualizar ciclo.', null, err.status || 500);
    }
  }

  static async encerrarCiclo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const id = Number(req.params.id);
      const actorId = req.user!.id;

      await BaseInstaladaService.encerrarCiclo(
        id, buId, req.body, scope, actorId, req.ip, req.get('user-agent')
      );
      sendSuccess(res, null, 'Ciclo encerrado com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao encerrar ciclo.', null, err.status || 500);
    }
  }

  static async deleteCiclo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const id = Number(req.params.id);
      const actorId = req.user!.id;

      await BaseInstaladaService.deleteCiclo(
        id, buId, scope, actorId, req.ip, req.get('user-agent')
      );
      sendSuccess(res, null, 'Ciclo cancelado com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao cancelar ciclo.', null, err.status || 500);
    }
  }

  static async getHistorico(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId  = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const id    = Number(req.params.id);
      const { page, pageSize, sort } = req.query as any;
      const result = await BaseInstaladaService.getHistorico(id, buId, scope, {
        page:     page     ? Number(page)     : undefined,
        pageSize: pageSize ? Number(pageSize) : undefined,
        sort:     sort === 'asc' ? 'asc' : 'desc',
      });
      sendSuccess(res, result, 'Histórico do ciclo obtido com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao obter histórico.', null, err.status || 500);
    }
  }

  static async getTimeline(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const id = Number(req.params.id);
      const result = await BaseInstaladaService.getTimeline(id, buId, scope);
      sendSuccess(res, result, 'Timeline do ciclo obtida com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao obter timeline.', null, err.status || 500);
    }
  }

  static async listCiclosPorAtivo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const {
        page, pageSize, search, status, situacao, status_operacional,
        ativo_id, cliente_id, projeto_id, contrato_id, localidade_id,
        numero_serie, patrimonio, ciclo_codigo, data_inicio, data_fim,
      } = req.query as any;

      const result = await BaseInstaladaService.listCiclosPorAtivo(buId, scope, {
        page: page ? Number(page) : undefined,
        pageSize: pageSize ? Number(pageSize) : undefined,
        search,
        status,
        situacao,
        status_operacional,
        ativo_id:      ativo_id     ? Number(ativo_id)      : undefined,
        cliente_id:    cliente_id   ? Number(cliente_id)    : undefined,
        projeto_id:    projeto_id   ? Number(projeto_id)    : undefined,
        contrato_id:   contrato_id  ? Number(contrato_id)   : undefined,
        localidade_id: localidade_id ? Number(localidade_id) : undefined,
        numero_serie,
        patrimonio,
        ciclo_codigo,
        data_inicio,
        data_fim,
      });

      sendSuccess(res, result, 'Ativos com ciclos listados com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao listar ativos com ciclos.', null, err.status || 500);
    }
  }
}
