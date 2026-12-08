import { Request, Response } from 'express';
import bcrypt from 'bcrypt';
import db from '../../config/db';
import { env } from '../../config/env';
import { AuthService } from '../../services/AuthService';
import { UserService } from '../../services/UserService';
import { ApprovalService } from '../../services/ApprovalService';
import { sendSuccess, sendError, sendServiceError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { AuditService } from '../../services/AuditService';
import { LdapService } from '../../services/LdapService';
import { SmtpService, buildPasswordResetLink } from '../../services/SmtpService';
import { PasswordChangeService, checkPasswordPolicy } from '../../services/PasswordChangeService';
import { fieldError } from '../errors/AppError';
import {
  PASSWORD_RESET_TOKEN_TTL_HOURS,
  expiresInHours,
  generateOneTimeToken,
  oneTimeTokenLookupValues,
} from '../../utils/oneTimeToken';

/** Erro interno: o token de redefinição foi gasto por outra requisição entre a conferência e a gravação. */
const RESET_TOKEN_ALREADY_USED = 'RESET_TOKEN_ALREADY_USED';

/**
 * Resposta do check-ad: só o que as telas de cadastro (pública e do administrador) usam para
 * preencher o formulário. Antes ia também UPN, DN, enabled/locked e aliases — dados do AD
 * expostos a qualquer um (a rota é pública).
 */
export function buildCheckAdResponse(adUser: {
  name?: string | null;
  login?: string | null;
  email?: string | null;
  department?: string | null;
  title?: string | null;
}): { existsInAd: true; fullName: string; username: string; email: string; department: string; position: string } {
  return {
    existsInAd: true,
    fullName: adUser.name || '',
    username: adUser.login || '',
    email: adUser.email || '',
    department: adUser.department || '',
    position: adUser.title || '',
  };
}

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
      // Senha provisória: login e senha conferem, mas a sessão só abre depois da troca
      // (POST /auth/login/change-password). 409 sem tokens; a política vai nos detalhes.
      if (AuthService.isPasswordChangeRequired(err)) {
        const passwordPolicy = await PasswordChangeService.getPolicy();
        sendError(
          res,
          err.message,
          [{ code: 'PASSWORD_CHANGE_REQUIRED', passwordPolicy }],
          409,
          'PASSWORD_CHANGE_REQUIRED'
        );
        return;
      }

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

      // Login AD com dois cadastros possíveis: recusa com a mensagem clara (sem escolher conta).
      if (AuthService.isAdAccountAmbiguous(err)) {
        sendError(res, err.message, [], err.status, err.code);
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

      sendServiceError(res, err, 'Erro ao efetuar logout.', 400);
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

      // Regras de senha para a janela "Alterar senha" (só contas locais têm senha aqui).
      const passwordPolicy = details.isLocalAccount ? await PasswordChangeService.getPolicy() : null;

      sendSuccess(res, { ...details, sessionInactivityMinutes, passwordPolicy }, 'Perfil carregado com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao carregar perfil.', 400);
    }
  }

  /**
   * PUT /auth/me/password — troca voluntária da senha da conta local logada.
   * Corpo { currentPassword, newPassword }. Sucesso: { accessToken, refreshToken, expiresIn }
   * (as outras sessões da conta são encerradas; quem trocou continua com o par novo).
   * Erros por campo em error.details: [{ field: 'currentPassword' | 'newPassword', message }].
   * Senha atual errada responde 400 (não 401, para não derrubar a sessão no navegador).
   */
  public static async changeOwnPassword(req: AuthenticatedRequest, res: Response): Promise<void> {
    if (!req.user) {
      sendError(res, 'Não autenticado.', null, 401, 'UNAUTHORIZED');
      return;
    }

    try {
      const result = await AuthService.changeOwnPassword(
        req.user.id,
        { currentPassword: req.body?.currentPassword, newPassword: req.body?.newPassword },
        req.ip,
        req.get('user-agent')
      );
      sendSuccess(res, {
        accessToken: result.accessToken,
        refreshToken: result.refreshToken,
        expiresIn: result.expiresIn
      }, 'Senha alterada com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Não foi possível alterar a senha.', 500);
    }
  }

  /**
   * POST /auth/login/change-password — troca obrigatória do primeiro acesso (pública).
   * Corpo { login, currentPassword, newPassword }: confere login e senha provisória como o
   * /auth/login e, se a conta estiver marcada, grava a nova senha e devolve a sessão no
   * mesmo formato do /auth/login.
   */
  public static async completeRequiredPasswordChange(req: Request, res: Response): Promise<void> {
    try {
      const result = await AuthService.completeRequiredPasswordChange(
        req.body?.login,
        { currentPassword: req.body?.currentPassword, newPassword: req.body?.newPassword },
        req.ip,
        req.get('user-agent')
      );
      sendSuccess(res, {
        accessToken: result.accessToken,
        refreshToken: result.refreshToken,
        expiresIn: result.expiresIn,
        user: result.user
      }, 'Nova senha definida. Login efetuado com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Não foi possível definir a nova senha.', 500);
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

      sendServiceError(res, err, 'Erro ao definir Business Unit ativa.', 400);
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

      // Usuário, solicitação de aprovação + token e trilha numa transação: antes o usuário era
      // gravado antes da solicitação e uma falha no meio deixava conta PENDENTE sem solicitação
      // (sem link para aprovar) — e o login/e-mail ficava ocupado.
      const { userId, approvalToken, requestId } = await db.transaction(async (trx) => {
        const [newUserId] = await trx('users').insert({
          name,
          email,
          login,
          password_hash: passwordHash,
          auth_type,
          status: 'PENDENTE',
          position: position || null,
          department: department || null
        });

        const request = await ApprovalService.createRequestWith(trx, newUserId);

        await AuditService.logWith(trx, {
          actorUserId: null,
          targetUserId: newUserId,
          action: 'criacao_usuario',
          entity: 'users',
          recordId: newUserId,
          result: 'SUCCESS',
          ipAddress: req.ip,
          userAgent: req.get('user-agent'),
          oldValues: { endpoint: req.originalUrl, method: req.method },
          newValues: { name, email, login, auth_type, status: 'PENDENTE', position, department }
        });

        return { userId: newUserId, approvalToken: request.token, requestId: request.requestId };
      });

      // E-mail aos aprovadores só depois do commit (falha no envio não desfaz o cadastro).
      await ApprovalService.notifyApprovers(userId, approvalToken, requestId);

      // SEGURANÇA: o token de aprovação só volta com EXPOSE_APPROVAL_TOKEN ligado (testes).
      // Antes ia sempre: qualquer um se cadastrava e se aprovava (POST /approval/approve/:token
      // é pública) com o perfil que quisesse, inclusive Administrador.
      sendSuccess(res, {
        userId,
        ...(env.security.exposeApprovalToken ? { approvalToken } : {}),
        message: 'Cadastro efetuado! Um link de ativação foi encaminhado para aprovação dos administradores.'
      }, 'Cadastro solicitado com sucesso.', 201);
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao solicitar cadastro.', 400);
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

        // Mesma resposta do e-mail inexistente: não revelar que a conta é de rede (AD).
        // Antes respondia 400 "Usuários de Active Directory devem..." só nesse caso.
        sendSuccess(res, null, genericMessage);
        return;
      }

      // O link leva o token; o banco guarda só o SHA-256 dele (uso único, 1 hora).
      const { token, tokenHash } = generateOneTimeToken();
      const expiresAt = expiresInHours(PASSWORD_RESET_TOKEN_TTL_HOURS);

      await db('password_reset_tokens').insert({
        user_id: user.id,
        token: tokenHash,
        expires_at: expiresAt
      });

      // Link só a partir de FRONTEND_URL + token codificado.
      const resetLink = buildPasswordResetLink(token);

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
      sendServiceError(res, err, 'Erro ao processar redefinição.', 400);
    }
  }

  /**
   * POST /auth/reset-password — { token, new_password }.
   * Token procurado pelo SHA-256 (linha antiga em texto puro vale até expirar); a nova senha
   * segue a política da troca de senha (erro no campo `password`). Numa transação: gasta o
   * token de forma atômica (UPDATE ... WHERE used_at IS NULL + linhas afetadas), grava a
   * senha, zera must_change_password e encerra as sessões (refresh tokens) da conta.
   */
  public static async resetPassword(req: Request, res: Response): Promise<void> {
    const { token, new_password } = req.body ?? {};
    const tokenValue = typeof token === 'string' ? token.trim() : '';
    const newPassword = typeof new_password === 'string' ? new_password : '';

    if (!tokenValue || !newPassword) {
      sendError(res, 'Token e nova senha são obrigatórios.', null, 400);
      return;
    }

    const auditAttempt = (action: string, reason: string, tokenRecord?: { id: number; user_id: number }) =>
      AuditService.log({
        actorUserId: tokenRecord?.user_id ?? null,
        targetUserId: tokenRecord?.user_id ?? null,
        action,
        entity: 'password_reset_tokens',
        recordId: tokenRecord?.id ?? null,
        result: 'ERROR',
        ipAddress: req.ip,
        userAgent: req.get('user-agent'),
        oldValues: {
          endpoint: req.originalUrl,
          method: req.method,
          reason
        }
      });

    try {
      const tokenRecord = await db('password_reset_tokens')
        .whereIn('token', oneTimeTokenLookupValues(tokenValue))
        .first();

      if (!tokenRecord) {
        await auditAttempt('redefinicao_senha_tentativa_invalida', 'Token não localizado.');
        sendError(res, 'Token inválido ou já utilizado.', null, 400);
        return;
      }

      if (tokenRecord.used_at !== null) {
        await auditAttempt('redefinicao_senha_tentativa_invalida', 'Token já utilizado.', tokenRecord);
        sendError(res, 'Token inválido ou já utilizado.', null, 400);
        return;
      }

      if (new Date() > new Date(tokenRecord.expires_at)) {
        await auditAttempt('redefinicao_senha_tentativa_expirada', 'Token expirado.', tokenRecord);
        sendError(res, 'Token expirado.', null, 400);
        return;
      }

      // Mesma política da troca de senha (Configurações → Segurança). Antes aceitava até "1".
      const policyMessage = checkPasswordPolicy(newPassword, await PasswordChangeService.getPolicy());
      if (policyMessage) {
        sendServiceError(res, fieldError('password', policyMessage, 400, 'PASSWORD_POLICY'), 'Erro ao redefinir senha.', 400);
        return;
      }

      const newHash = await PasswordChangeService.hashPassword(newPassword);

      let revokedSessions: number;
      try {
        revokedSessions = await db.transaction(async (trx: any) => {
          const consumed = await trx('password_reset_tokens')
            .where({ id: tokenRecord.id })
            .whereNull('used_at')
            .update({ used_at: new Date() });
          if (Number(consumed) !== 1) {
            throw Object.assign(new Error(RESET_TOKEN_ALREADY_USED), { code: RESET_TOKEN_ALREADY_USED });
          }
          return PasswordChangeService.storeNewPassword(trx, tokenRecord.user_id, newHash);
        });
      } catch (err: any) {
        if (err?.code !== RESET_TOKEN_ALREADY_USED) throw err;
        // Outra requisição com o mesmo token chegou antes: nada foi gravado aqui.
        await auditAttempt('redefinicao_senha_tentativa_invalida', 'Token já utilizado.', tokenRecord);
        sendError(res, 'Token inválido ou já utilizado.', null, 400);
        return;
      }

      await AuditService.log({
        actorUserId: tokenRecord.user_id,
        targetUserId: tokenRecord.user_id,
        action: 'redefinicao_senha',
        entity: 'users',
        recordId: tokenRecord.user_id,
        result: 'SUCCESS',
        ipAddress: req.ip,
        userAgent: req.get('user-agent'),
        oldValues: { endpoint: req.originalUrl, method: req.method },
        newValues: { must_change_password: false, sessoes_encerradas: revokedSessions }
      });

      sendSuccess(res, null, 'Senha redefinida com sucesso!');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao redefinir senha.', 400);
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

      // Só o que o formulário de cadastro usa (rota pública).
      sendSuccess(res, buildCheckAdResponse(adUser), 'Usuário localizado no AD.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao consultar AD.', 400);
    }
  }
}
