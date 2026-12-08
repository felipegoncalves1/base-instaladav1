import bcrypt from 'bcrypt';
import jwt from 'jsonwebtoken';
import crypto from 'crypto';
import db from '../config/db';
import { env } from '../config/env';
import { AuditService } from './AuditService';
import { DirectoryUser, LdapAuthenticationFailure, LdapService } from './LdapService';
import { isFlagSet, PasswordChangeService, type PasswordChangeInput } from './PasswordChangeService';
import { AppError } from '../api/errors/AppError';

/**
 * Hash do refresh token INTEIRO: "sha256:" + hex(SHA-256(token em UTF-8)).
 * Antes era bcrypt, que só lê os 72 primeiros bytes — o JWT tem ~200, então o
 * hash cobria quase só o cabeçalho. O backend .NET usa exatamente este formato.
 */
export function hashRefreshToken(token: string): string {
  return `sha256:${crypto.createHash('sha256').update(token, 'utf8').digest('hex')}`;
}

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
    const tokenHash = hashRefreshToken(refreshToken);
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
    // Busca direta pelo hash do token inteiro. Registros antigos (bcrypt, "$2…")
    // nunca casam: a sessão antiga pede novo login uma vez.
    const record = await query('refresh_tokens')
      .where({ user_id: userId, token_hash: hashRefreshToken(refreshToken) })
      .first();
    return record ?? null;
  }

  /** Novo par access + refresh token para a conta (sem auditar login). */
  private static async issueTokens(user: any, ip?: string, userAgent?: string) {
    const { accessToken, expiresInSeconds } = await this.buildAccessToken(user);
    const refreshToken = this.buildRefreshToken(user);
    await this.storeRefreshToken(user.id, refreshToken, ip, userAgent);
    return { accessToken, refreshToken, expiresIn: expiresInSeconds };
  }

  private static async issueSession(user: any, ip?: string, userAgent?: string) {
    const { accessToken, refreshToken, expiresIn: expiresInSeconds } = await this.issueTokens(user, ip, userAgent);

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

  public static readonly AD_ACCOUNT_AMBIGUOUS_MESSAGE =
    'Há mais de um cadastro possível para este usuário do AD (o login e o e-mail do AD apontam para contas diferentes). Procure o administrador para corrigir o cadastro.';

  /**
   * Sincronização do login AD: cadastro local que recebe os dados do AD.
   *
   * Procura (só contas não excluídas, sem diferenciar maiúsculas) pelo login do AD e,
   * se não achar, pelo e-mail do AD. Com a conta que fez o login (`localUser`):
   *  - achou essa mesma conta → sincroniza;
   *  - não achou nada → sincroniza a própria `localUser` (sem trocar login nem e-mail,
   *    que são o que a pessoa digita para entrar) — nunca cria outra conta PENDENTE;
   *  - achou OUTRA conta → dois cadastros possíveis: recusa (não escolhe no escuro).
   * Antes procurava só pelo login/e-mail do AD e, quando o cadastro local tinha outro
   * login (ex.: "jsilva" × sAMAccountName "joao.silva"), criava uma conta PENDENTE nova.
   */
  public static resolveAdAccount(
    byLogin: Array<{ id: number }>,
    byEmail: Array<{ id: number }>,
    localUser: { id: number } | null,
  ): { kind: 'existing'; user: any; matchedBy: 'login' | 'email' | 'local' } | { kind: 'create' } | { kind: 'ambiguous'; userIds: number[] } {
    const uniqueIds = (rows: Array<{ id: number }>) => [...new Set(rows.map((row) => Number(row.id)))];

    let candidate: any = null;
    let matchedBy: 'login' | 'email' = 'login';
    if (byLogin.length > 0) {
      if (uniqueIds(byLogin).length > 1) return { kind: 'ambiguous', userIds: uniqueIds(byLogin) };
      candidate = byLogin[0];
    } else if (byEmail.length > 0) {
      if (uniqueIds(byEmail).length > 1) return { kind: 'ambiguous', userIds: uniqueIds(byEmail) };
      candidate = byEmail[0];
      matchedBy = 'email';
    }

    if (candidate && localUser && Number(candidate.id) !== Number(localUser.id)) {
      return { kind: 'ambiguous', userIds: [Number(localUser.id), Number(candidate.id)] };
    }
    if (candidate) return { kind: 'existing', user: candidate, matchedBy };
    if (localUser) return { kind: 'existing', user: localUser, matchedBy: 'local' };
    return { kind: 'create' };
  }

  private static async upsertAdUser(
    adUser: DirectoryUser,
    localUser: any | null,
    loginInput: string,
    ip?: string,
    userAgent?: string
  ): Promise<any> {
    const adLogin = String(adUser.login || localUser?.login || loginInput || '').trim();
    const adName = String(adUser.name || adLogin).trim();
    const adEmailRaw = String(adUser.email || '').trim();
    const fallbackDomain = this.DEFAULT_AD_DOMAIN;
    let adEmail = adEmailRaw;
    const adDepartment = adUser.department ? String(adUser.department).trim() : null;
    const adTitle = adUser.title ? String(adUser.title).trim() : null;

    // Conferência de login/e-mail livre: o índice único vale também para contas
    // excluídas — gravar um valor delas quebrava a sincronização (erro de banco).
    const takenByOther = async (trx: any, field: 'login' | 'email', value: string, exceptId?: number) => {
      const query = trx('users').where(field, value);
      if (exceptId) query.andWhereNot({ id: exceptId });
      return Boolean(await query.first('id'));
    };

    const outcome = await db.transaction(async (trx) => {
      const byLogin = adLogin
        ? await trx('users').whereNull('deleted_at').whereRaw('LOWER(login) = LOWER(?)', [adLogin]).select('*').limit(2)
        : [];
      const byEmail = (!Array.isArray(byLogin) || byLogin.length === 0) && adEmail
        ? await trx('users').whereNull('deleted_at').whereRaw('LOWER(email) = LOWER(?)', [adEmail]).select('*').limit(2)
        : [];

      const resolution = AuthService.resolveAdAccount(
        Array.isArray(byLogin) ? byLogin : [],
        Array.isArray(byEmail) ? byEmail : [],
        localUser ?? null,
      );

      if (resolution.kind === 'ambiguous') {
        return { ambiguous: resolution.userIds };
      }

      if (resolution.kind === 'create') {
        if (!adEmail || await takenByOther(trx, 'email', adEmail)) {
          adEmail = `${adLogin}.${Date.now()}@${fallbackDomain}`;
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

        await AuditService.logWith(trx, {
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

        return { user: await trx('users').where({ id: newUserId }).first() };
      }

      const existing = resolution.user;
      const updatePayload: Record<string, any> = {
        name: adName,
        auth_type: 'ad',
        position: adTitle,
        department: adDepartment
      };

      // Conta achada pelo login/e-mail do AD: alinha e-mail e login com o AD (se livres).
      // Conta achada só pelo que a pessoa digitou: mantém login e e-mail.
      if (resolution.matchedBy !== 'local') {
        if (adEmail && adEmail !== existing.email && !(await takenByOther(trx, 'email', adEmail, existing.id))) {
          updatePayload.email = adEmail;
        }
        if (adLogin && adLogin !== existing.login && !(await takenByOther(trx, 'login', adLogin, existing.id))) {
          updatePayload.login = adLogin;
        }
      }

      await trx('users').where({ id: existing.id }).update(updatePayload);

      await AuditService.logWith(trx, {
        actorUserId: existing.id,
        targetUserId: existing.id,
        action: 'atualizacao_usuario_ad_sync',
        entity: 'users',
        recordId: existing.id,
        result: 'SUCCESS',
        ipAddress: ip,
        userAgent,
        oldValues: {
          name: existing.name,
          email: existing.email,
          login: existing.login,
          position: existing.position ?? null,
          department: existing.department ?? null
        },
        newValues: { ...updatePayload, ad_login: adLogin, ad_email: adEmailRaw || null, matched_by: resolution.matchedBy }
      });

      return { user: await trx('users').where({ id: existing.id }).first() };
    });

    if (outcome.ambiguous) {
      await AuditService.log({
        actorUserId: localUser?.id ?? null,
        action: 'falha_login_ad',
        entity: 'users',
        result: 'ERROR',
        ipAddress: ip,
        userAgent,
        oldValues: {
          attemptedLogin: loginInput,
          code: 'AD_ACCOUNT_AMBIGUOUS',
          reason: 'Login e e-mail do AD apontam para cadastros diferentes.',
          adLogin,
          adEmail: adEmailRaw || null,
          candidateUserIds: outcome.ambiguous
        }
      });
      throw new AppError(AuthService.AD_ACCOUNT_AMBIGUOUS_MESSAGE, { code: 'AD_ACCOUNT_AMBIGUOUS', status: 409 });
    }

    return outcome.user;
  }

  /** O login AD foi recusado porque há dois cadastros possíveis para a conta do AD. */
  public static isAdAccountAmbiguous(err: unknown): err is AppError {
    return err instanceof AppError && err.code === 'AD_ACCOUNT_AMBIGUOUS';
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

    // Senha provisória (definida pelo administrador): não abre sessão até a pessoa
    // definir a própria senha em POST /auth/login/change-password.
    // Sem a coluna (migração pendente) o valor vem ausente = não exigida.
    if (isFlagSet(localUser.must_change_password)) {
      await AuditService.log({
        actorUserId: localUser.id,
        targetUserId: localUser.id,
        action: 'login_troca_senha_obrigatoria',
        entity: 'users',
        recordId: localUser.id,
        result: 'SUCCESS',
        ipAddress: ip,
        userAgent,
        newValues: { reason: 'Senha provisória: troca exigida antes de entrar.' }
      });
      throw new AuthFlowError('PASSWORD_CHANGE_REQUIRED', AuthService.PASSWORD_CHANGE_REQUIRED_MESSAGE);
    }

    return this.issueSession(localUser, ip, userAgent);
  }

  public static readonly PASSWORD_CHANGE_REQUIRED_MESSAGE =
    'Antes de entrar, defina uma nova senha. A senha atual é provisória.';

  /** O login foi recusado porque a conta precisa trocar a senha provisória. */
  public static isPasswordChangeRequired(err: unknown): boolean {
    return err instanceof AuthFlowError && err.code === 'PASSWORD_CHANGE_REQUIRED';
  }

  /**
   * Troca voluntária (PUT /auth/me/password). Revoga todas as sessões da conta e devolve
   * um par novo de tokens para quem trocou: as outras sessões abertas são encerradas.
   */
  public static async changeOwnPassword(
    userId: number,
    input: PasswordChangeInput,
    ip?: string,
    userAgent?: string
  ): Promise<{ accessToken: string; refreshToken: string; expiresIn: number; revokedSessions: number }> {
    const user = await db('users').where({ id: userId, deleted_at: null }).first();
    if (!user) {
      throw new AppError('Usuário não encontrado.', { code: 'USER_NOT_FOUND', status: 404 });
    }

    const { revokedSessions } = await PasswordChangeService.changePassword(user, input, {
      origin: 'voluntaria',
      ip,
      userAgent
    });

    const tokens = await this.issueTokens(user, ip, userAgent);
    return { ...tokens, revokedSessions };
  }

  /**
   * Troca obrigatória do primeiro acesso (POST /auth/login/change-password): confere login e
   * senha provisória como o login, grava a nova senha e já devolve a sessão (mesmo formato
   * do /auth/login). Só vale para conta local ativa marcada com must_change_password.
   */
  public static async completeRequiredPasswordChange(
    loginInput: unknown,
    input: PasswordChangeInput,
    ip?: string,
    userAgent?: string
  ) {
    const loginValue = typeof loginInput === 'string' ? loginInput.trim() : '';
    if (!loginValue) {
      throw new AppError('Informe o login.', {
        code: 'VALIDATION_ERROR',
        status: 400,
        details: [{ field: 'login', message: 'Informe o login.' }]
      });
    }

    const normalizedInput = this.normalizeLoginInput(loginValue);
    const user = await this.findLocalUserByLoginInput(normalizedInput || loginValue);
    if (!user) {
      throw new AppError('Credenciais inválidas.', { code: 'INVALID_CREDENTIALS', status: 400 });
    }

    if (user.status !== 'ATIVO') {
      throw new AppError(`Acesso negado. Usuário com status: ${user.status}`, { code: 'USER_INACTIVE', status: 403 });
    }

    if (user.auth_type === 'local' && !isFlagSet(user.must_change_password)) {
      // Confere a senha antes de dizer que a troca não é exigida (não revela o estado da conta).
      const valid = await bcrypt.compare(String(input.currentPassword ?? ''), user.password_hash || '');
      if (!valid) {
        throw new AppError('Credenciais inválidas.', { code: 'INVALID_CREDENTIALS', status: 400 });
      }
      throw new AppError('Esta conta não precisa trocar a senha agora. Entre com a sua senha.', {
        code: 'PASSWORD_CHANGE_NOT_REQUIRED',
        status: 409
      });
    }

    await PasswordChangeService.changePassword(user, input, { origin: 'primeiro_acesso', ip, userAgent });
    return this.issueSession({ ...user, must_change_password: false }, ip, userAgent);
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

      // Sincroniza a conta que fez o login (e não uma nova achada só pelo login do AD).
      const syncedUser = await this.upsertAdUser(adResult.user, localUser, loginInput, ip, userAgent);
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

