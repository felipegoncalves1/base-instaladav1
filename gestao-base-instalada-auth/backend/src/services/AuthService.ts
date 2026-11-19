import bcrypt from 'bcrypt';
import jwt from 'jsonwebtoken';
import crypto from 'crypto';
import db from '../config/db';
import { env } from '../config/env';
import { AuditService } from './AuditService';
import { DirectoryUser, LdapAuthenticationFailure, LdapService } from './LdapService';

interface SessionUser {
  id: number;
  name: string;
  email: string;
  login: string;
  auth_type: string;
}

type RefreshErrorCode =
  | 'REFRESH_TOKEN_MISSING'
  | 'REFRESH_TOKEN_INVALID'
  | 'REFRESH_TOKEN_EXPIRED'
  | 'REFRESH_TOKEN_REVOKED'
  | 'REFRESH_USER_NOT_ACTIVE';

type LogoutErrorCode =
  | 'LOGOUT_TOKEN_MISSING'
  | 'LOGOUT_TOKEN_INVALID'
  | 'LOGOUT_TOKEN_NOT_FOUND';

class AuthFlowError extends Error {
  public readonly code: string;

  constructor(code: string, message: string) {
    super(message);
    this.code = code;
  }
}

export class AuthService {
  private static readonly DEFAULT_AD_DOMAIN = 'techub.local';
  private static readonly DEFAULT_ACCESS_TOKEN_MINUTES = 15;
  private static readonly MAX_ACCESS_TOKEN_MINUTES = 24 * 60;
  private static accessTokenMinutesCache: { value: number; expiresAtMs: number } | null = null;

  private static parseDurationToMinutes(raw: string): number | null {
    const value = String(raw || '').trim();
    if (!value) return null;

    const plain = Number(value);
    if (Number.isFinite(plain) && plain > 0) {
      // jwt accepts numeric values in seconds; convert to minutes.
      return Math.max(1, Math.ceil(plain / 60));
    }

    const match = value.match(/^(\d+)\s*([smhd])$/i);
    if (!match) return null;

    const amount = Number(match[1]);
    const unit = match[2].toLowerCase();
    if (!Number.isFinite(amount) || amount <= 0) return null;

    if (unit === 's') return Math.max(1, Math.ceil(amount / 60));
    if (unit === 'm') return amount;
    if (unit === 'h') return amount * 60;
    if (unit === 'd') return amount * 24 * 60;
    return null;
  }

  private static normalizeAccessTokenMinutes(value: number | null | undefined): number {
    if (!value || !Number.isFinite(value)) return this.DEFAULT_ACCESS_TOKEN_MINUTES;
    return Math.min(this.MAX_ACCESS_TOKEN_MINUTES, Math.max(1, Math.floor(value)));
  }

  private static async getAccessTokenMinutes(): Promise<number> {
    const now = Date.now();
    if (this.accessTokenMinutesCache && this.accessTokenMinutesCache.expiresAtMs > now) {
      return this.accessTokenMinutesCache.value;
    }

    const envMinutes = this.normalizeAccessTokenMinutes(this.parseDurationToMinutes(env.jwt.expiresIn));
    let minutes = envMinutes;

    try {
      const config = await db('system_configs')
        .where({ config_key: 'JWT_EXPIRATION_MINUTES' })
        .first();

      if (config) {
        const parsed = Number(config.config_value);
        if (Number.isFinite(parsed) && parsed > 0) {
          minutes = this.normalizeAccessTokenMinutes(parsed);
        }
      }
    } catch (_err) {
      minutes = envMinutes;
    }

    this.accessTokenMinutesCache = {
      value: minutes,
      expiresAtMs: now + 30_000
    };

    return minutes;
  }

  private static async buildAccessToken(user: { id: number; login: string }) {
    const minutes = await this.getAccessTokenMinutes();
    const expiresIn = `${minutes}m`;
    const accessToken = jwt.sign(
      { userId: user.id, login: user.login },
      env.jwt.secret,
      { expiresIn: expiresIn as any }
    );

    return {
      accessToken,
      expiresInSeconds: minutes * 60
    };
  }

  private static buildRefreshToken(user: { id: number }) {
    return jwt.sign(
      { userId: user.id, tokenId: crypto.randomUUID() },
      env.jwt.refreshSecret,
      { expiresIn: env.jwt.refreshExpiresIn as any }
    );
  }

  private static async storeRefreshToken(
    userId: number,
    refreshToken: string,
    ip?: string,
    userAgent?: string,
    trx?: any
  ) {
    const query = trx || db;
    const salt = await bcrypt.genSalt(10);
    const tokenHash = await bcrypt.hash(refreshToken, salt);
    const decodedRefresh = jwt.decode(refreshToken) as { exp: number } | null;
    const expiresAt = decodedRefresh?.exp ? new Date(decodedRefresh.exp * 1000) : null;

    if (!expiresAt) {
      throw new Error('Falha ao calcular expiracao do refresh token.');
    }

    const inserted = await query('refresh_tokens').insert({
      user_id: userId,
      token_hash: tokenHash,
      expires_at: expiresAt,
      ip_address: ip || null,
      user_agent: userAgent || null
    });

    const insertedId = Array.isArray(inserted) ? inserted[0] : inserted;
    return {
      id: insertedId,
      expiresAt
    };
  }

  private static async findRefreshTokenRecordForUser(userId: number, refreshToken: string, trx?: any) {
    const query = trx || db;
    const records = await query('refresh_tokens')
      .where({ user_id: userId })
      .orderBy('created_at', 'desc');

    for (const record of records) {
      const matched = await bcrypt.compare(refreshToken, record.token_hash);
      if (matched) {
        return record;
      }
    }

    return null;
  }

  private static async issueSession(user: any, ip?: string, userAgent?: string) {
    const { accessToken, expiresInSeconds } = await this.buildAccessToken(user);
    const refreshToken = this.buildRefreshToken(user);
    await this.storeRefreshToken(user.id, refreshToken, ip, userAgent);

    await AuditService.log({
      actorUserId: user.id,
      action: 'login_sucesso',
      entity: 'users',
      recordId: user.id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent
    });

    return {
      accessToken,
      refreshToken,
      expiresIn: expiresInSeconds,
      user: {
        id: user.id,
        name: user.name,
        email: user.email,
        login: user.login,
        auth_type: user.auth_type
      } as SessionUser
    };
  }

  private static normalizeLoginInput(loginInput: string): string {
    const raw = String(loginInput || '').trim();
    if (!raw) return '';
    if (raw.includes('\\') || raw.includes('@')) return raw;
    return `${raw}@${this.DEFAULT_AD_DOMAIN}`;
  }

  private static buildIdentityCandidates(loginInput: string): string[] {
    const raw = String(loginInput || '').trim();
    if (!raw) return [];

    const set = new Set<string>();
    set.add(raw);

    if (!raw.includes('\\') && !raw.includes('@')) {
      set.add(`${raw}@${this.DEFAULT_AD_DOMAIN}`);
    }

    if (raw.includes('\\')) {
      const userPart = raw.split('\\').pop();
      if (userPart) {
        set.add(userPart);
        set.add(`${userPart}@${this.DEFAULT_AD_DOMAIN}`);
      }
    }

    if (raw.includes('@')) {
      const localPart = raw.split('@')[0];
      if (localPart) {
        set.add(localPart);
      }
    }

    return Array.from(set).map((v) => v.trim()).filter(Boolean);
  }

  private static async findLocalUserByLoginInput(loginInput: string): Promise<any | null> {
    const candidates = this.buildIdentityCandidates(loginInput);
    if (candidates.length === 0) return null;

    return db('users')
      .where({ deleted_at: null })
      .andWhere((builder) => {
        for (const candidate of candidates) {
          builder.orWhere('login', candidate).orWhere('email', candidate);
        }
      })
      .first();
  }

  private static async upsertAdUser(adUser: DirectoryUser, loginInput: string, ip?: string, userAgent?: string): Promise<any> {
    const adLogin = String(adUser.login || loginInput || '').trim();
    const adName = String(adUser.name || adLogin).trim();
    const adEmailRaw = String(adUser.email || '').trim();
    const fallbackDomain = this.DEFAULT_AD_DOMAIN;
    let adEmail = adEmailRaw;
    const adDepartment = adUser.department ? String(adUser.department).trim() : null;
    const adTitle = adUser.title ? String(adUser.title).trim() : null;

    const localUser = await db.transaction(async (trx) => {
      let existing = await trx('users')
        .where({ deleted_at: null, login: adLogin })
        .first();

      if (!existing && adEmail) {
        existing = await trx('users')
          .where({ deleted_at: null, email: adEmail })
          .first();
      }

      if (!existing) {
        if (!adEmail) {
          adEmail = `${adLogin}.${Date.now()}@${fallbackDomain}`;
        } else {
          const emailConflict = await trx('users')
            .where({ deleted_at: null, email: adEmail })
            .first();
          if (emailConflict) {
            adEmail = `${adLogin}.${Date.now()}@${fallbackDomain}`;
          }
        }

        const [newUserId] = await trx('users').insert({
          name: adName,
          email: adEmail,
          login: adLogin,
          password_hash: null,
          auth_type: 'ad',
          status: 'PENDENTE',
          position: adTitle,
          department: adDepartment
        });

        await AuditService.log({
          actorUserId: null,
          targetUserId: newUserId,
          action: 'criacao_usuario_ad_auto',
          entity: 'users',
          recordId: newUserId,
          result: 'SUCCESS',
          ipAddress: ip,
          userAgent,
          newValues: {
            name: adName,
            email: adEmail,
            login: adLogin,
            auth_type: 'ad',
            status: 'PENDENTE',
            position: adTitle,
            department: adDepartment
          }
        });

        return trx('users').where({ id: newUserId }).first();
      }

      const updatePayload: Record<string, any> = {
        name: adName,
        auth_type: 'ad',
        position: adTitle,
        department: adDepartment
      };

      if (adEmail) {
        const emailConflict = await trx('users')
          .where({ deleted_at: null, email: adEmail })
          .andWhereNot({ id: existing.id })
          .first();

        if (!emailConflict) {
          updatePayload.email = adEmail;
        }
      }

      if (adLogin && adLogin !== existing.login) {
        const loginConflict = await trx('users')
          .where({ deleted_at: null, login: adLogin })
          .andWhereNot({ id: existing.id })
          .first();

        if (!loginConflict) {
          updatePayload.login = adLogin;
        }
      }

      await trx('users').where({ id: existing.id }).update(updatePayload);

      await AuditService.log({
        actorUserId: existing.id,
        targetUserId: existing.id,
        action: 'atualizacao_usuario_ad_sync',
        entity: 'users',
        recordId: existing.id,
        result: 'SUCCESS',
        ipAddress: ip,
        userAgent,
        newValues: {
          name: adName,
          email: adEmail,
          login: adLogin,
          auth_type: 'ad',
          position: adTitle,
          department: adDepartment
        }
      });

      return trx('users').where({ id: existing.id }).first();
    });

    return localUser;
  }

  private static async loginLocalUser(localUser: any, password: string, ip?: string, userAgent?: string) {
    const valid = await bcrypt.compare(password, localUser.password_hash || '');
    if (!valid) {
      await AuditService.log({
        actorUserId: localUser.id,
        action: 'falha_login',
        entity: 'users',
        result: 'ERROR',
        ipAddress: ip,
        userAgent,
        oldValues: { attemptedLogin: localUser.login, reason: 'Senha incorreta.' }
      });
      throw new Error('Credenciais inválidas.');
    }

    return this.issueSession(localUser, ip, userAgent);
  }

  public static async login(loginInput: string, password: string, ip?: string, userAgent?: string) {
    const normalizedInput = this.normalizeLoginInput(loginInput);
    const localUser = await this.findLocalUserByLoginInput(normalizedInput || loginInput);

    if (!localUser) {
      throw new Error('USER_LOGIN_NOT_FOUND');
    }

    if (localUser.status !== 'ATIVO') {
      await AuditService.log({
        actorUserId: localUser.id,
        action: 'falha_login',
        entity: 'users',
        result: 'ERROR',
        ipAddress: ip,
        userAgent,
        oldValues: { attemptedLogin: localUser.login, reason: `Status invalido: ${localUser.status}` }
      });
      throw new Error(`Acesso negado. Usuário com status: ${localUser.status}`);
    }

    if (localUser.auth_type === 'local') {
      return this.loginLocalUser(localUser, password, ip, userAgent);
    }

    if (localUser.auth_type === 'ad') {
      const identityForAd = normalizedInput || localUser.login;
      const adResult = await LdapService.authenticateAdUser(identityForAd, password);
      if (!adResult.success) {
        const typedError = adResult as LdapAuthenticationFailure;
        const err = new Error(typedError.message) as Error & {
          isLdapFlowError: boolean;
          stage: string;
          code: string;
        };
        err.isLdapFlowError = true;
        err.stage = typedError.stage;
        err.code = typedError.code;

        await AuditService.log({
          actorUserId: localUser.id,
          action: 'falha_login_ad',
          entity: 'users',
          result: 'ERROR',
          ipAddress: ip,
          userAgent,
          oldValues: {
            attemptedLogin: loginInput,
            stage: typedError.stage,
            code: typedError.code,
            reason: typedError.message
          }
        });

        throw err;
      }

      const syncedUser = await this.upsertAdUser(adResult.user, localUser.login || loginInput, ip, userAgent);
      if (!syncedUser) {
        throw new Error('Falha ao sincronizar usuário autenticado com o cadastro local.');
      }

      if (syncedUser.status !== 'ATIVO') {
        throw new Error(`Acesso negado. Usuário com status: ${syncedUser.status}`);
      }

      return this.issueSession(syncedUser, ip, userAgent);
    }

    throw new Error('Tipo de autenticação inválido.');
  }

  public static async logout(refreshToken: string, ip?: string, userAgent?: string): Promise<void> {
    if (!refreshToken) {
      await AuditService.log({
        actorUserId: null,
        action: 'logout_token_invalido',
        entity: 'refresh_tokens',
        result: 'ERROR',
        ipAddress: ip,
        userAgent,
        oldValues: { reason: 'Refresh token ausente.' }
      });
      throw new AuthFlowError('LOGOUT_TOKEN_MISSING', 'Refresh token não informado.');
    }

    const decodedUntrusted = jwt.decode(refreshToken) as { userId?: number } | null;
    if (!decodedUntrusted?.userId) {
      await AuditService.log({
        actorUserId: null,
        action: 'logout_token_invalido',
        entity: 'refresh_tokens',
        result: 'ERROR',
        ipAddress: ip,
        userAgent,
        oldValues: { reason: 'Refresh token inválido.' }
      });
      throw new AuthFlowError('LOGOUT_TOKEN_INVALID', 'Refresh token inválido.');
    }

    const userId = decodedUntrusted.userId;
    const tokenRecord = await this.findRefreshTokenRecordForUser(userId, refreshToken);

    if (!tokenRecord) {
      await AuditService.log({
        actorUserId: userId,
        action: 'logout_token_invalido',
        entity: 'refresh_tokens',
        result: 'ERROR',
        ipAddress: ip,
        userAgent,
        oldValues: { reason: 'Refresh token nao localizado ou ja revogado.' }
      });
      throw new AuthFlowError('LOGOUT_TOKEN_NOT_FOUND', 'Refresh token inválido ou já revogado.');
    }

    await db('refresh_tokens').where({ id: tokenRecord.id }).del();

    await AuditService.log({
      actorUserId: userId,
      action: 'logout',
      entity: 'users',
      recordId: userId,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent
    });
  }

  public static async refresh(refreshToken: string, ip?: string, userAgent?: string): Promise<{ accessToken: string; refreshToken: string; expiresIn: number }> {
    if (!refreshToken) {
      throw new AuthFlowError('REFRESH_TOKEN_MISSING', 'Refresh token não informado.');
    }

    let decoded: { userId: number };
    try {
      decoded = jwt.verify(refreshToken, env.jwt.refreshSecret) as { userId: number };
    } catch (err: any) {
      const decodedUntrusted = jwt.decode(refreshToken) as { userId?: number } | null;
      const actorUserId = decodedUntrusted?.userId || null;
      const isExpired = err?.name === 'TokenExpiredError';

      await AuditService.log({
        actorUserId,
        action: isExpired ? 'refresh_token_expirado' : 'refresh_token_invalido',
        entity: 'refresh_tokens',
        result: 'ERROR',
        ipAddress: ip,
        userAgent,
        oldValues: { reason: isExpired ? 'Refresh token expirado.' : 'Refresh token inválido.' }
      });

      throw new AuthFlowError(
        isExpired ? 'REFRESH_TOKEN_EXPIRED' : 'REFRESH_TOKEN_INVALID',
        isExpired ? 'Refresh token expirado.' : 'Refresh token inválido.'
      );
    }

    const user = await db('users').where({ id: decoded.userId, deleted_at: null }).first();
    if (!user || user.status !== 'ATIVO') {
      await AuditService.log({
        actorUserId: decoded.userId,
        action: 'refresh_token_usuario_inativo',
        entity: 'users',
        recordId: decoded.userId,
        result: 'ERROR',
        ipAddress: ip,
        userAgent,
        oldValues: { reason: 'Usuario inexistente, removido ou nao ativo.' }
      });
      throw new AuthFlowError('REFRESH_USER_NOT_ACTIVE', 'Usuário da sessão não está ativo.');
    }

    const currentRecord = await this.findRefreshTokenRecordForUser(user.id, refreshToken);
    if (!currentRecord) {
      await AuditService.log({
        actorUserId: user.id,
        action: 'refresh_token_revogado',
        entity: 'refresh_tokens',
        result: 'ERROR',
        ipAddress: ip,
        userAgent,
        oldValues: { reason: 'Refresh token nao encontrado (revogado/rotacionado).' }
      });
      throw new AuthFlowError('REFRESH_TOKEN_REVOKED', 'Refresh token revogado ou já utilizado.');
    }

    if (new Date(currentRecord.expires_at).getTime() <= Date.now()) {
      await db('refresh_tokens').where({ id: currentRecord.id }).del();
      await AuditService.log({
        actorUserId: user.id,
        action: 'refresh_token_expirado',
        entity: 'refresh_tokens',
        result: 'ERROR',
        ipAddress: ip,
        userAgent,
        oldValues: { reason: 'Refresh token expirado no banco.' }
      });
      throw new AuthFlowError('REFRESH_TOKEN_EXPIRED', 'Refresh token expirado.');
    }

    const nextRefreshToken = this.buildRefreshToken(user);
    const { accessToken, expiresInSeconds } = await this.buildAccessToken(user);

    await db.transaction(async (trx) => {
      await trx('refresh_tokens').where({ id: currentRecord.id }).del();
      await this.storeRefreshToken(user.id, nextRefreshToken, ip, userAgent, trx);
    });

    await AuditService.log({
      actorUserId: user.id,
      action: 'refresh_token_sucesso',
      entity: 'refresh_tokens',
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent
    });

    return {
      accessToken,
      refreshToken: nextRefreshToken,
      expiresIn: expiresInSeconds
    };
  }

  public static isRefreshErrorCode(code: string): code is RefreshErrorCode {
    return [
      'REFRESH_TOKEN_MISSING',
      'REFRESH_TOKEN_INVALID',
      'REFRESH_TOKEN_EXPIRED',
      'REFRESH_TOKEN_REVOKED',
      'REFRESH_USER_NOT_ACTIVE'
    ].includes(code);
  }

  public static isLogoutErrorCode(code: string): code is LogoutErrorCode {
    return [
      'LOGOUT_TOKEN_MISSING',
      'LOGOUT_TOKEN_INVALID',
      'LOGOUT_TOKEN_NOT_FOUND'
    ].includes(code);
  }

  public static extractAuthFlowError(err: any): { code: string; message: string } | null {
    if (!err || typeof err !== 'object') return null;
    if (!(err instanceof AuthFlowError)) return null;
    return {
      code: err.code,
      message: err.message
    };
  }

  public static getRefreshErrorStatus(code: RefreshErrorCode): number {
    if (code === 'REFRESH_TOKEN_MISSING') return 400;
    if (code === 'REFRESH_TOKEN_INVALID') return 401;
    if (code === 'REFRESH_TOKEN_EXPIRED') return 401;
    if (code === 'REFRESH_TOKEN_REVOKED') return 401;
    if (code === 'REFRESH_USER_NOT_ACTIVE') return 403;
    return 400;
  }

  public static getLogoutErrorStatus(code: LogoutErrorCode): number {
    if (code === 'LOGOUT_TOKEN_MISSING') return 400;
    if (code === 'LOGOUT_TOKEN_INVALID') return 401;
    if (code === 'LOGOUT_TOKEN_NOT_FOUND') return 401;
    return 400;
  }

  public static getRefreshErrorMessage(code: RefreshErrorCode): string {
    if (code === 'REFRESH_TOKEN_MISSING') return 'Refresh token não informado.';
    if (code === 'REFRESH_TOKEN_INVALID') return 'Refresh token inválido.';
    if (code === 'REFRESH_TOKEN_EXPIRED') return 'Refresh token expirado.';
    if (code === 'REFRESH_TOKEN_REVOKED') return 'Refresh token revogado ou já utilizado.';
    if (code === 'REFRESH_USER_NOT_ACTIVE') return 'Usuário da sessão não está ativo.';
    return 'Falha ao renovar sessão.';
  }

  public static getLogoutErrorMessage(code: LogoutErrorCode): string {
    if (code === 'LOGOUT_TOKEN_MISSING') return 'Refresh token não informado.';
    if (code === 'LOGOUT_TOKEN_INVALID') return 'Refresh token inválido.';
    if (code === 'LOGOUT_TOKEN_NOT_FOUND') return 'Refresh token inválido ou já revogado.';
    return 'Falha ao encerrar sessão.';
  }

  public static async getAccessTokenExpiresInSeconds(): Promise<number> {
    const minutes = await this.getAccessTokenMinutes();
    return minutes * 60;
  }
}

