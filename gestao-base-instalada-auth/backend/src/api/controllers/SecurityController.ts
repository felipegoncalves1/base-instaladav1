import { Response } from 'express';
import db from '../../config/db';
import { sendSuccess, sendError, sendServiceError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { AuditService } from '../../services/AuditService';

export class SecurityController {
  public static async get(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const configs = await db('system_configs')
        .whereIn('config_key', ['JWT_EXPIRATION_MINUTES', 'SESSION_INACTIVITY_MINUTES', 'ENFORCE_STRONG_PASSWORD']);

      const result: { [key: string]: string } = {
        jwt_expiration_minutes: '15',
        session_inactivity_minutes: '30',
        enforce_strong_password: 'true'
      };

      for (const row of configs) {
        result[row.config_key.toLowerCase()] = row.config_value;
      }

      sendSuccess(res, {
        jwt_expiration_minutes: parseInt(result.jwt_expiration_minutes, 10),
        session_inactivity_minutes: parseInt(result.session_inactivity_minutes, 10),
        // Mesma leitura da troca de senha (PasswordChangeService.getPolicy): só "false" desliga.
        // Antes `=== 'true'`: "1"/"TRUE" mostravam desligada uma política que estava valendo.
        enforce_strong_password: String(result.enforce_strong_password) !== 'false'
      }, 'Parâmetros de segurança carregados.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao carregar parâmetros de segurança.', 400);
    }
  }

  public static async update(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { jwt_expiration_minutes, session_inactivity_minutes, enforce_strong_password } = req.body;

    if (jwt_expiration_minutes === undefined || session_inactivity_minutes === undefined) {
      sendError(res, 'Campos obrigatórios ausentes.', null, 400);
      return;
    }

    const jwtMin = Number(jwt_expiration_minutes);
    const sessMin = Number(session_inactivity_minutes);

    if (isNaN(jwtMin) || jwtMin < 1 || jwtMin > 1440) {
      sendError(res, 'JWT_EXPIRATION_MINUTES deve ser entre 1 e 1440 minutos.', null, 400);
      return;
    }
    if (isNaN(sessMin) || sessMin < 5 || sessMin > 480) {
      sendError(res, 'SESSION_INACTIVITY_MINUTES deve ser entre 5 e 480 minutos.', null, 400);
      return;
    }

    const actorId = req.user ? req.user.id : 1;

    try {
      const updates = [
        { config_key: 'JWT_EXPIRATION_MINUTES', config_value: jwt_expiration_minutes.toString() },
        { config_key: 'SESSION_INACTIVITY_MINUTES', config_value: session_inactivity_minutes.toString() },
        { config_key: 'ENFORCE_STRONG_PASSWORD', config_value: enforce_strong_password ? 'true' : 'false' }
      ];

      await db.transaction(async (trx) => {
        for (const up of updates) {
          const exists = await trx('system_configs').where({ config_key: up.config_key }).first();
          if (exists) {
            await trx('system_configs').where({ id: exists.id }).update({ config_value: up.config_value });
          } else {
            await trx('system_configs').insert(up);
          }
        }
      });

      await AuditService.log({
        actorUserId: actorId,
        // Mesmo padrão das outras configurações (alteracao_configuracao_smtp/_ldap).
        // Antes gravava 'alteracao_papel_permissao', o nome da troca de perfil.
        action: 'alteracao_configuracao_seguranca',
        entity: 'system_configs',
        result: 'SUCCESS',
        ipAddress: req.ip,
        userAgent: req.get('user-agent'),
        newValues: { jwt_expiration_minutes, session_inactivity_minutes, enforce_strong_password }
      });

      sendSuccess(res, null, 'Parâmetros de segurança atualizados com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao atualizar segurança.', 400);
    }
  }
}
