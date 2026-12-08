import { Response } from 'express';
import db from '../../config/db';
import { sendSuccess, sendError, sendServiceError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { AuditService } from '../../services/AuditService';
import { SmtpService } from '../../services/SmtpService';
import { isUsableSubmittedSecret } from '../../utils/sensitiveData';

export class SmtpController {
  public static async get(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const configs = await db('system_configs')
        .whereIn('config_key', [
          'SMTP_HOST',
          'SMTP_PORT',
          'SMTP_USER',
          'SMTP_FROM_EMAIL',
          'SMTP_FROM_NAME'
        ]);

      const result: { [key: string]: string } = {};
      for (const row of configs) {
        result[row.config_key.toLowerCase()] = row.config_value;
      }
      
      result['smtp_password'] = '********'; // Mask SMTP password in returns

      sendSuccess(res, result, 'Configurações de SMTP carregadas.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao carregar SMTP.', 400);
    }
  }

  public static async update(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { smtp_host, smtp_port, smtp_user, smtp_password, smtp_from_email, smtp_from_name } = req.body;

    if (!smtp_host || !smtp_port || !smtp_user || !smtp_from_email) {
      sendError(res, 'Campos obrigatórios ausentes.', null, 400);
      return;
    }

    const actorId = req.user ? req.user.id : 1;

    try {
      const updates = [
        { config_key: 'SMTP_HOST', config_value: smtp_host },
        { config_key: 'SMTP_PORT', config_value: smtp_port.toString() },
        { config_key: 'SMTP_USER', config_value: smtp_user },
        { config_key: 'SMTP_FROM_EMAIL', config_value: smtp_from_email },
        { config_key: 'SMTP_FROM_NAME', config_value: smtp_from_name || 'Techub Gestão' }
      ];

      if (smtp_password && smtp_password !== '********') {
        updates.push({ config_key: 'SMTP_PASSWORD', config_value: smtp_password });
      }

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
        action: 'alteracao_configuracao_smtp',
        entity: 'system_configs',
        result: 'SUCCESS',
        ipAddress: req.ip,
        userAgent: req.get('user-agent'),
        newValues: { smtp_host, smtp_port, smtp_user, smtp_from_email }
      });

      sendSuccess(res, null, 'Configurações de SMTP atualizadas com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao atualizar SMTP.', 400);
    }
  }

  public static async test(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { smtp_host, smtp_port, smtp_user, smtp_password, smtp_from_email, target_email } = req.body;

    if (!smtp_host || !smtp_port || !smtp_from_email || !target_email) {
      sendError(res, 'Campos obrigatórios para teste ausentes (host, porta, fromEmail, destino).', null, 400);
      return;
    }

    try {
      // A tela recebe a senha mascarada ("********"): mascarada ou vazia = testar com a
      // senha gravada. Antes autenticava com senha vazia e o teste falhava com a configuração certa.
      const password = isUsableSubmittedSecret(smtp_password)
        ? smtp_password
        : await SmtpService.getStoredPassword();

      const result = await SmtpService.testConnection({
        host: smtp_host,
        port: parseInt(smtp_port, 10),
        user: smtp_user || '',
        password,
        fromEmail: smtp_from_email,
        targetEmail: target_email,
      });

      if (result.success) {
        sendSuccess(res, null, `Conexão SMTP estabelecida. E-mail de teste enviado com sucesso para ${target_email}.`);
      } else {
        sendError(res, result.error || 'Falha ao testar conexão SMTP.', null, 422);
      }
    } catch (err: any) {
      sendServiceError(res, err, 'Falha ao testar conexão SMTP.', 400);
    }
  }
}
