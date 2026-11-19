import { Request, Response } from 'express';
import { ApprovalService } from '../../services/ApprovalService';
import { sendSuccess, sendError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';

export class ApprovalController {
  public static async validate(req: Request, res: Response): Promise<void> {
    const { token } = req.params;

    if (!token) {
      sendError(res, 'Token não informado.', null, 400);
      return;
    }

    try {
      const result = await ApprovalService.validateToken(token);
      sendSuccess(res, {
        request: {
          id: result.requestRecord.id,
          status: result.requestRecord.status,
          requested_at: result.requestRecord.requested_at
        },
        user: {
          id: result.user.id,
          name: result.user.name,
          email: result.user.email,
          login: result.user.login,
          auth_type: result.user.auth_type,
          position: result.user.position,
          department: result.user.department
        }
      }, 'Token válido.');
    } catch (err: any) {
      sendError(res, err.message || 'Token inválido.');
    }
  }

  public static async approve(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { token } = req.params;
    const { role_id, business_unit_id } = req.body;

    if (!token || !role_id || !business_unit_id) {
      sendError(res, 'Parâmetros obrigatórios ausentes.', null, 400);
      return;
    }

    const actorId = req.user ? req.user.id : 1; // default to first seeded admin if not authenticated (link approval bypass)

    try {
      await ApprovalService.approve(
        token,
        parseInt(role_id, 10),
        parseInt(business_unit_id, 10),
        actorId,
        req.ip,
        req.get('user-agent')
      );
      sendSuccess(res, null, 'Usuário aprovado e ativado com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao aprovar usuário.');
    }
  }

  public static async reject(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { token } = req.params;
    const { rejection_reason } = req.body;

    if (!token || !rejection_reason) {
      sendError(res, 'Parâmetros obrigatórios ausentes.', null, 400);
      return;
    }

    const actorId = req.user ? req.user.id : 1;

    try {
      await ApprovalService.reject(
        token,
        rejection_reason,
        actorId,
        req.ip,
        req.get('user-agent')
      );
      sendSuccess(res, null, 'Solicitação de usuário rejeitada.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao rejeitar usuário.');
    }
  }

  // ── Admin (authenticated) endpoints ──────────────────────────────────────────

  public static async listPending(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const data = await ApprovalService.listPending();
      sendSuccess(res, data, 'Aprovações pendentes listadas.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao listar pendentes.', null, 500);
    }
  }

  public static async adminApprove(req: AuthenticatedRequest, res: Response): Promise<void> {
    const userId = Number(req.params.userId);
    const { role_id, business_unit_id } = req.body;
    if (!userId || !role_id || !business_unit_id) {
      sendError(res, 'userId, role_id e business_unit_id são obrigatórios.', null, 400);
      return;
    }
    try {
      await ApprovalService.adminApprove(
        userId, parseInt(role_id, 10), parseInt(business_unit_id, 10),
        req.user!.id, req.ip, req.get('user-agent')
      );
      sendSuccess(res, null, 'Usuário aprovado com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao aprovar usuário.', null, err.status || 500);
    }
  }

  public static async adminReject(req: AuthenticatedRequest, res: Response): Promise<void> {
    const userId = Number(req.params.userId);
    const { rejection_reason } = req.body;
    if (!userId || !rejection_reason) {
      sendError(res, 'userId e rejection_reason são obrigatórios.', null, 400);
      return;
    }
    try {
      await ApprovalService.adminReject(
        userId, rejection_reason,
        req.user!.id, req.ip, req.get('user-agent')
      );
      sendSuccess(res, null, 'Usuário rejeitado com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao rejeitar usuário.', null, err.status || 500);
    }
  }

  /** GET /v1/admin/approval/pending/:userId — full detail for dedicated approval page */
  public static async getPendingDetail(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { userId } = req.params;
    try {
      const detail = await ApprovalService.getPendingDetail(Number(userId));
      sendSuccess(res, detail, 'Detalhe do cadastro pendente.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao carregar detalhe.', null, err.status || 500);
    }
  }

  /** POST /v1/admin/approval/:userId/approve-full — approve with full BU/role/project access */
  public static async approveWithFullAccess(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { userId } = req.params;
    const { businessUnits, observation } = req.body;
    const actorId = req.user!.id;

    if (!Array.isArray(businessUnits) || businessUnits.length === 0) {
      sendError(res, 'Pelo menos uma Business Unit é obrigatória para aprovar.', null, 400);
      return;
    }

    try {
      await ApprovalService.approveWithFullAccess(
        Number(userId),
        businessUnits,
        actorId,
        req.ip,
        req.get('user-agent')
      );
      sendSuccess(res, null, 'Usuário aprovado e acesso configurado com sucesso.');
      void observation; // observation is for audit log (could be added to ApprovalService later)
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao aprovar usuário.', null, err.status || 500);
    }
  }
}
