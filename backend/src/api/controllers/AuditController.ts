import { Response } from 'express';
import db from '../../config/db';
import { sendSuccess, sendError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { AuditService } from '../../services/AuditService';
import { sanitizePayload } from '../../utils/sensitiveData';

export class AuditController {
  public static async list(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { user_id, action, date_from, date_to, page, limit } = req.query;

    const p = page ? parseInt(page as string, 10) : 1;
    const l = limit ? parseInt(limit as string, 10) : 20;
    const offset = (p - 1) * l;

    try {
      const query = db('audit_logs');

      if (user_id) {
        query.where({ actor_user_id: user_id });
      }

      if (action) {
        query.where('action', 'like', `%${action}%`);
      }

      if (date_from) {
        query.where('created_at', '>=', date_from as string);
      }

      if (date_to) {
        query.where('created_at', '<=', date_to as string);
      }

      const totalRes = await query.clone().count('* as count').first();
      const total = totalRes ? (totalRes.count as number) : 0;

      const logs = await query
        .select(
          'id',
          'actor_user_id',
          'target_user_id',
          'action',
          'entity',
          'record_id',
          'result',
          'ip_address',
          'user_agent',
          'request_id',
          'correlation_id',
          'old_values',
          'new_values',
          'created_at'
        )
        .orderBy('created_at', 'desc')
        .limit(l)
        .offset(offset);

      // Join actor names
      const enhancedLogs = [];
      for (const log of logs) {
        let actorName = 'Sistema';
        if (log.actor_user_id) {
          const user = await db('users').where({ id: log.actor_user_id }).first();
          if (user) actorName = user.name;
        }
        
        let targetName = '';
        if (log.target_user_id) {
          const tUser = await db('users').where({ id: log.target_user_id }).first();
          if (tUser) targetName = tUser.name;
        }

        let oldValuesParsed = null;
        if (log.old_values) {
          if (typeof log.old_values === 'string') {
            try {
              oldValuesParsed = JSON.parse(log.old_values);
            } catch (e) {
              oldValuesParsed = log.old_values;
            }
          } else {
            oldValuesParsed = log.old_values;
          }
        }

        let newValuesParsed = null;
        if (log.new_values) {
          if (typeof log.new_values === 'string') {
            try {
              newValuesParsed = JSON.parse(log.new_values);
            } catch (e) {
              newValuesParsed = log.new_values;
            }
          } else {
            newValuesParsed = log.new_values;
          }
        }

        enhancedLogs.push({
          ...log,
          ip_address: AuditService.normalizeIp(log.ip_address),
          actor_name: actorName,
          target_name: targetName,
          old_values: sanitizePayload(oldValuesParsed),
          new_values: sanitizePayload(newValuesParsed)
        });
      }

      sendSuccess(res, {
        data: enhancedLogs,
        total,
        page: p,
        limit: l
      }, 'Logs de auditoria carregados com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao carregar logs de auditoria.');
    }
  }
}
