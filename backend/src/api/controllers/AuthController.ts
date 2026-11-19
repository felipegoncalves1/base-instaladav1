import { Request, Response } from 'express';
import bcrypt from 'bcrypt';
import db from '../../config/db';
import { env } from '../../config/env';
import { AuthService } from '../../services/AuthService';
import { UserService } from '../../services/UserService';
import { ApprovalService } from '../../services/ApprovalService';
import { sendSuccess, sendError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { AuditService } from '../../services/AuditService';
import { LdapService } from '../../services/LdapService';
import { SmtpService } from '../../services/SmtpService';
import crypto from 'crypto';

export class AuthController {
  private static parseBusinessUnitId(rawValue: unknown): number | null {
    const source = Array.isArray(rawValue) ? rawValue[0] : rawValue;
    if (source === undefined || source === null || source === '') {
      return null;
    }

    const parsed = Number.parseInt(String(source), 10);
    return Number.isFinite(parsed) ? parsed : null;
  }

  public static async login(req: Request, res: Response): Promise<void> {
    const { login, password } = req.body;

    if (!login || !password) {
      sendError(res, 'Login e senha são obrigatórios.', null, 400);
      return;
    }

    try {
      const result: any = await AuthService.login(login, password, req.ip, req.get('user-agent'));

      if (result?.accessToken) {
        sendSuccess(res, {
          accessToken: result.accessToken,
          refreshToken: result.refreshToken,
          expiresIn: result.expiresIn,
          user: result.user
        }, 'Login efetuado com sucesso.');
        return;
      }

      if (result?.stage === 'user_bind' && result?.user) {
        res.status(200).json({
          success: true,
          stage: 'user_bind',
          message: result.message || 'Autenticação realizada com sucesso.',
          user: result.user
        });
        return;
      }

      sendError(res, 'Resposta de autenticação inválida.', null, 500);
    } catch (err: any) {
      if (err?.isLdapFlowError) {
        const code = err.code || 'LDAP_OPERATION_ERROR';
        const stage = err.stage || 'connect';
        const statusByCode: Record<string, number> = {
          LDAP_USER_NOT_FOUND: 404,
          LDAP_USER_DISABLED: 403,
          LDAP_USER_LOCKED: 403,
          LDAP_USER_RESTRICTED: 403,
          LDAP_INVALID_CREDENTIALS: 401,
          LDAP_CONNECTION_ERROR: 503,
          LDAP_SERVICE_BIND_FAILED: 503,
          LDAP_OPERATION_ERROR: 500
        };

        res.status(statusByCode[code] || 400).json({
          success: false,
          stage,
          code,
          message: err.message || 'Erro na autenticação LDAP.'
        });
        return;
      }

      if (err.message === 'USER_NOT_REGISTERED_AD' || err.message === 'USER_LOGIN_NOT_FOUND') {
        sendError(
          res,
          'Usuário não cadastrado. Corrija o login informado ou solicite criação de usuário em Solicitar Cadastro.',
          { userNotFound: true },
          404
        );
        return;
      }

      // Erros de infraestrutura/DB — nunca expor SQL ou stack ao cliente
      const DB_CODES = ['ECONNRESET', 'ETIMEDOUT', 'ECONNREFUSED', 'EPIPE', 'PROTOCOL_CONNECTION_LOST', 'ER_CON_COUNT_ERROR', 'ENOTFOUND'];
      const looksLikeSql = /^(select|insert|update|delete|create|drop|alter)\s/i.test(err.message || '');
      const isInfraError = (err?.code && DB_CODES.includes(err.code)) || looksLikeSql;

      if (isInfraError) {
        console.error('[AuthController.login] Infra/DB error during auth lookup:', err.message);
        sendError(res, 'Serviço temporariamente indisponível. Tente novamente em instantes.', null, 503);
        return;
      }

      // Rejeição de credenciais conhecida (AuthService local)
      const knownAuthMsg = err.message === 'Credenciais inválidas.' ? 'Credenciais inválidas.' : null;
      sendError(res, knownAuthMsg || 'Credenciais inválidas.', null, 401);
    }
  }

  public static async refresh(req: Request, res: Response): Promise<void> {
    const refreshToken = String(req.body?.refreshToken || req.body?.refresh_token || '').trim();

    try {
      const result = await AuthService.refresh(refreshToken, req.ip, req.get('user-agent'));
      sendSuccess(res, {
        accessToken: result.accessToken,
        refreshToken: result.refreshToken,
        expiresIn: result.expiresIn
      }, 'Sessão renovada com sucesso.');
    } catch (err: any) {
      const flowError = AuthService.extractAuthFlowError(err);
      if (flowError && AuthService.isRefreshErrorCode(flowError.code)) {
        sendError(
          res,
          AuthService.getRefreshErrorMessage(flowError.code),
          { code: flowError.code },
          AuthService.getRefreshErrorStatus(flowError.code)
        );
        return;
      }

      sendError(res, err.message || 'Erro ao renovar sessão.', null, 401);
    }
  }

  public static async logout(req: Request, res: Response): Promise<void> {
    const refreshToken = String(req.body?.refreshToken || req.body?.refresh_token || '').trim();

    try {
      await AuthService.logout(refreshToken, req.ip, req.get('user-agent'));
      sendSuccess(res, null, 'Sessão encerrada com sucesso.');
    } catch (err: any) {
      const flowError = AuthService.extractAuthFlowError(err);
      if (flowError && AuthService.isLogoutErrorCode(flowError.code)) {
        sendError(
          res,
          AuthService.getLogoutErrorMessage(flowError.code),
          { code: flowError.code },
          AuthService.getLogoutErrorStatus(flowError.code)
        );
        return;
      }

      sendError(res, err.message || 'Erro ao efetuar logout.');
    }
  }

  public static async me(req: AuthenticatedRequest, res: Response): Promise<void> {
    if (!req.user) {
      sendError(res, 'Não autenticado.', null, 401);
      return;
    }

    try {
      const preferredBusinessUnitId = AuthController.parseBusinessUnitId(req.headers['x-business-unit-id']);
      const details = await UserService.getUserDetails(req.user.id, preferredBusinessUnitId);

      if (!preferredBusinessUnitId && details.selectionMode === 'automatic' && details.activeBusinessUnit) {
        await AuditService.log({
          actorUserId: req.user.id,
          targetUserId: req.user.id,
          action: 'business_unit_ativa_definida_automaticamente',
          entity: 'business_units',
          recordId: details.activeBusinessUnit.business_unit_id,
          result: 'SUCCESS',
          ipAddress: req.ip,
          userAgent: req.get('user-agent'),
          newValues: {
            business_unit_id: details.activeBusinessUnit.business_unit_id,
            role_id: details.activeBusinessUnit.role_id
          }
        });
      }

      // Include session config for inactivity timeout (all authenticated users)
      let sessionInactivityMinutes = 30;
      try {
        const cfg = await db('system_configs').where({ config_key: 'SESSION_INACTIVITY_MINUTES' }).first();
        if (cfg) sessionInactivityMinutes = Math.max(5, Math.min(480, parseInt(cfg.config_value, 10) || 30));
      } catch {}

      sendSuccess(res, { ...details, sessionInactivityMinutes }, 'Perfil carregado com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao carregar perfil.');
    }
  }

  public static async selectActiveBusinessUnit(req: AuthenticatedRequest, res: Response): Promise<void> {
    if (!req.user) {
      sendError(res, 'Não autenticado.', null, 401);
      return;
    }

    const businessUnitId = AuthController.parseBusinessUnitId(req.body?.businessUnitId ?? req.body?.business_unit_id);

    if (!businessUnitId) {
      sendError(res, 'Business Unit é obrigatória.', null, 400);
      return;
    }

    try {
      const details = await UserService.selectActiveBusinessUnit(
        req.user.id,
        businessUnitId,
        req.user.id,
        req.ip,
        req.get('user-agent')
      );

      // Audit manual BU selection
      await AuditService.log({
        actorUserId: req.user.id,
        targetUserId: req.user.id,
        action: 'business_unit_selecionada_manualmente',
        entity: 'business_units',
        recordId: businessUnitId,
        result: 'SUCCESS',
        ipAddress: req.ip,
        userAgent: req.get('user-agent'),
        newValues: {
          business_unit_id: businessUnitId,
          role_id: details.activeBusinessUnit?.role_id,
        },
      });

      sendSuccess(res, details, 'Business Unit ativa definida com sucesso.');
    } catch (err: any) {
      if (err?.code === 'BUSINESS_UNIT_NOT_FOUND') {
        sendError(res, err.message, { code: err.code }, 404);
        return;
      }

      if (err?.code === 'BUSINESS_UNIT_NOT_AUTHORIZED') {
        sendError(res, err.message, { code: err.code }, 403);
        return;
      }

      sendError(res, err.message || 'Erro ao definir Business Unit ativa.');
    }
  }

  public static async register(req: Request, res: Response): Promise<void> {
    const { name, email, login, auth_type, password, position, department } = req.body;

    if (!name || !email || !login || !auth_type) {
      sendError(res, 'Campos obrigatórios ausentes.', null, 400);
      return;
    }

    try {
      const duplicate = await db('users')
        .where({ email })
        .orWhere({ login })
        .first();

      if (duplicate) {
        sendError(res, 'Login ou e-mail já cadastrado.', null, 400);
        return;
      }

      let passwordHash = null;
      if (auth_type === 'local') {
        if (!password || password.length < 8) {
          sendError(res, 'A senha local deve possuir pelo menos 8 caracteres.', null, 400);
          return;
        }
        const salt = await bcrypt.genSalt(12);
        passwordHash = await bcrypt.hash(password, salt);
      }

      const [userId] = await db('users').insert({
        name,
        email,
        login,
        password_hash: passwordHash,
        auth_type,
        status: 'PENDENTE',
        position: position || null,
        department: department || null
      });

      const approvalToken = await ApprovalService.createRequest(userId);

      await AuditService.log({
        actorUserId: null,
        targetUserId: userId,
        action: 'criacao_usuario',
        entity: 'users',
        recordId: userId,
        result: 'SUCCESS',
        ipAddress: req.ip,
        userAgent: req.get('user-agent'),
        oldValues: { endpoint: req.originalUrl, method: req.method },
        newValues: { name, email, login, auth_type, status: 'PENDENTE', position, department }
      });

      sendSuccess(res, {
        userId,
        approvalToken,
        message: 'Cadastro efetuado! Um link de ativação foi encaminhado para aprovação dos administradores.'
      }, 'Cadastro solicitado com sucesso.', 201);
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao solicitar cadastro.');
    }
  }

  public static async forgotPassword(req: Request, res: Response): Promise<void> {
    const { email } = req.body;

    if (!email) {
      sendError(res, 'E-mail é obrigatório.', null, 400);
      return;
    }

    const genericMessage = 'Se o e-mail estiver cadastrado, um link de redefinição será enviado.';

    try {
      const user = await db('users').where({ email, deleted_at: null }).first();

      if (!user) {
        await AuditService.log({
          actorUserId: null,
          action: 'recuperacao_senha_solicitada',
          entity: 'password_reset_tokens',
          result: 'SUCCESS',
          ipAddress: req.ip,
          userAgent: req.get('user-agent'),
          oldValues: {
            endpoint: req.originalUrl,
            method: req.method,
            reason: 'E-mail não localizado no cadastro.'
          }
        });

        sendSuccess(res, null, genericMessage);
        return;
      }

      if (user.auth_type === 'ad') {
        await AuditService.log({
          actorUserId: user.id,
          targetUserId: user.id,
          action: 'recuperacao_senha_solicitada',
          entity: 'password_reset_tokens',
          result: 'ERROR',
          ipAddress: req.ip,
          userAgent: req.get('user-agent'),
          oldValues: {
            endpoint: req.originalUrl,
            method: req.method,
            reason: 'Usuário AD deve alterar senha no ambiente corporativo.'
          }
        });

        sendError(res, 'Usuários de Active Directory devem gerenciar senhas no portal corporativo de TI da empresa.', null, 400);
        return;
      }

      const token = crypto.randomUUID();
      const expiresAt = new Date();
      expiresAt.setHours(expiresAt.getHours() + 1);

      await db('password_reset_tokens').insert({
        user_id: user.id,
        token,
        expires_at: expiresAt
      });

      // Attempt actual email delivery
      const frontendUrl = env.app_frontend.url.replace(/\/$/, '');
      const resetLink  = `${frontendUrl}/reset-password?token=${token}`;

      const emailResult = await SmtpService.sendPasswordResetEmail({
        userEmail: user.email,
        userName: user.name,
        resetLink,
      });

      await AuditService.log({
        actorUserId: null,
        targetUserId: user.id,
        action: 'recuperacao_senha_solicitada',
        entity: 'password_reset_tokens',
        result: emailResult.success ? 'SUCCESS' : 'ERROR',
        ipAddress: req.ip,
        userAgent: req.get('user-agent'),
        oldValues: { endpoint: req.originalUrl, method: req.method },
        newValues: {
          emailSent: emailResult.success,
          emailError: emailResult.error ?? null,
        }
      });

      if (env.security.exposePasswordResetToken) {
        sendSuccess(res, { dev_reset_token: token }, genericMessage);
        return;
      }

      sendSuccess(res, null, genericMessage);
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao processar redefinição.');
    }
  }

  public static async resetPassword(req: Request, res: Response): Promise<void> {
    const { token, new_password } = req.body;

    if (!token || !new_password) {
      sendError(res, 'Token e nova senha são obrigatórios.', null, 400);
      return;
    }

    try {
      const tokenRecord = await db('password_reset_tokens').where({ token }).first();

      if (!tokenRecord) {
        await AuditService.log({
          actorUserId: null,
          action: 'redefinicao_senha_tentativa_invalida',
          entity: 'password_reset_tokens',
          result: 'ERROR',
          ipAddress: req.ip,
          userAgent: req.get('user-agent'),
          oldValues: {
            endpoint: req.originalUrl,
            method: req.method,
            reason: 'Token não localizado.'
          }
        });
        sendError(res, 'Token inválido ou já utilizado.', null, 400);
        return;
      }

      if (tokenRecord.used_at !== null) {
        await AuditService.log({
          actorUserId: tokenRecord.user_id,
          targetUserId: tokenRecord.user_id,
          action: 'redefinicao_senha_tentativa_invalida',
          entity: 'password_reset_tokens',
          recordId: tokenRecord.id,
          result: 'ERROR',
          ipAddress: req.ip,
          userAgent: req.get('user-agent'),
          oldValues: {
            endpoint: req.originalUrl,
            method: req.method,
            reason: 'Token já utilizado.'
          }
        });
        sendError(res, 'Token inválido ou já utilizado.', null, 400);
        return;
      }

      if (new Date() > new Date(tokenRecord.expires_at)) {
        await AuditService.log({
          actorUserId: tokenRecord.user_id,
          targetUserId: tokenRecord.user_id,
          action: 'redefinicao_senha_tentativa_expirada',
          entity: 'password_reset_tokens',
          recordId: tokenRecord.id,
          result: 'ERROR',
          ipAddress: req.ip,
          userAgent: req.get('user-agent'),
          oldValues: {
            endpoint: req.originalUrl,
            method: req.method,
            reason: 'Token expirado.'
          }
        });
        sendError(res, 'Token expirado.', null, 400);
        return;
      }

      const salt = await bcrypt.genSalt(12);
      const newHash = await bcrypt.hash(new_password, salt);

      await db('users').where({ id: tokenRecord.user_id }).update({
        password_hash: newHash
      });

      await db('password_reset_tokens')
        .where({ id: tokenRecord.id })
        .update({ used_at: new Date() });

      await db('refresh_tokens').where({ user_id: tokenRecord.user_id }).del();

      await AuditService.log({
        actorUserId: tokenRecord.user_id,
        targetUserId: tokenRecord.user_id,
        action: 'redefinicao_senha',
        entity: 'users',
        recordId: tokenRecord.user_id,
        result: 'SUCCESS',
        ipAddress: req.ip,
        userAgent: req.get('user-agent'),
        oldValues: { endpoint: req.originalUrl, method: req.method }
      });

      sendSuccess(res, null, 'Senha redefinida com sucesso!');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao redefinir senha.');
    }
  }

  public static async checkAd(req: Request, res: Response): Promise<void> {
    const { login } = req.body;
    if (!login) {
      sendError(res, 'Login é obrigatório para consulta no Active Directory.', null, 400);
      return;
    }

    try {
      const raw = String(login).trim();
      const candidateSet = new Set<string>();
      candidateSet.add(raw);
      if (!raw.includes('@') && !raw.includes('\\')) {
        candidateSet.add(`${raw}@techub.local`);
      }
      if (raw.includes('@')) {
        const localPart = raw.split('@')[0];
        if (localPart) candidateSet.add(localPart);
      }
      if (raw.includes('\\')) {
        const userPart = raw.split('\\').pop();
        if (userPart) {
          candidateSet.add(userPart);
          candidateSet.add(`${userPart}@techub.local`);
        }
      }
      const candidates = Array.from(candidateSet);

      const existingUser = await db('users')
        .where({ deleted_at: null })
        .andWhere((builder) => {
          for (const candidate of candidates) {
            builder.orWhere('login', candidate).orWhere('email', candidate);
          }
        })
        .first();

      if (existingUser) {
        sendError(res, 'Usuário com este login já está cadastrado no sistema.', null, 400);
        return;
      }

      const adUser = await LdapService.findUser(raw);

      if (!adUser) {
        res.status(404).json({
          success: false,
          stage: 'search',
          code: 'LDAP_USER_NOT_FOUND',
          message: 'Usuário não encontrado no Active Directory.'
        });
        return;
      }

      if (adUser.enabled === false) {
        res.status(403).json({
          success: false,
          stage: 'status_check',
          code: 'LDAP_USER_DISABLED',
          message: 'Usuário localizado no Active Directory, porém está desabilitado.'
        });
        return;
      }

      if (adUser.locked === true) {
        res.status(403).json({
          success: false,
          stage: 'status_check',
          code: 'LDAP_USER_LOCKED',
          message: 'Usuário localizado no Active Directory, porém está bloqueado.'
        });
        return;
      }

      if (adUser.expired === true || adUser.restricted === true) {
        res.status(403).json({
          success: false,
          stage: 'status_check',
          code: 'LDAP_USER_RESTRICTED',
          message: 'Usuário localizado no Active Directory, porém não está apto para autenticação.'
        });
        return;
      }

      sendSuccess(res, {
        existsInAd: true,
        fullName: adUser.name || '',
        username: adUser.login || '',
        email: adUser.email || '',
        department: adUser.department || '',
        position: adUser.title || '',
        userPrincipalName: adUser.userPrincipalName || null,
        distinguishedName: adUser.dn || null,
        enabled: Boolean(adUser.enabled ?? true),
        locked: Boolean(adUser.locked),
        authType: 'ad',
        name: adUser.name || '',
        login: adUser.login || '',
        title: adUser.title || ''
      }, 'Usuário localizado no AD.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao consultar AD.');
    }
  }
}
