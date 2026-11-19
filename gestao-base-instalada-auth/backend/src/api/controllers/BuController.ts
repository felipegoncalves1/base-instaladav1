import { Response } from 'express';
import db from '../../config/db';
import { sendSuccess, sendError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { AuditService } from '../../services/AuditService';

export class BuController {
  public static async list(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const bus = await db('business_units')
        .where({ deleted_at: null })
        .select('id', 'name', 'code');
      sendSuccess(res, bus, 'Business Units carregadas.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao carregar Business Units.');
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
      sendError(res, err.message || 'Erro ao criar Business Unit.');
    }
  }
}
