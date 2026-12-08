import { Request, Response } from 'express';
import db from '../../config/db';
import { sendSuccess, sendError, sendServiceError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { AuditService } from '../../services/AuditService';

export const PUBLIC_BU_LIST_ERROR = 'Erro ao carregar Business Units.';

export class BuController {
  /**
   * GET /auth/business-units (pública, sem token: tela de aprovação por link).
   * Devolve só o que a tela usa (id e nome) das BUs não excluídas, no formato
   * { success, data }. Em erro, mensagem fixa: nunca o texto do banco.
   */
  public static async listPublic(_req: Request, res: Response): Promise<void> {
    try {
      const list = await db('business_units')
        .whereNull('deleted_at')
        .select('id', 'name')
        .orderBy('id', 'asc');
      res.json({ success: true, data: list });
    } catch (err) {
      console.error('[auth/business-units] erro ao listar Business Units:', err);
      res.status(500).json({ success: false, error: PUBLIC_BU_LIST_ERROR });
    }
  }

  public static async list(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const bus = await db('business_units')
        .where({ deleted_at: null })
        .select('id', 'name', 'code')
        .orderBy('id', 'asc');
      sendSuccess(res, bus, 'Business Units carregadas.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao carregar Business Units.', 400);
    }
  }

  public static async create(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { name, code } = req.body;

    if (!name || !code) {
      sendError(res, 'Nome e código são obrigatórios.', null, 400);
      return;
    }

    const actorId = req.user ? req.user.id : 1;

    try {
      const duplicate = await db('business_units').where({ code }).first();
      if (duplicate) {
        sendError(res, 'Já existe uma Business Unit cadastrada com este código.', null, 400);
        return;
      }

      const [id] = await db('business_units').insert({ name, code });

      await AuditService.log({
        actorUserId: actorId,
        action: 'alteracao_business_unit_autorizada',
        entity: 'business_units',
        recordId: id,
        result: 'SUCCESS',
        ipAddress: req.ip,
        userAgent: req.get('user-agent'),
        newValues: { name, code }
      });

      sendSuccess(res, { id }, 'Business Unit criada com sucesso.', 201);
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao criar Business Unit.', 400);
    }
  }
}
