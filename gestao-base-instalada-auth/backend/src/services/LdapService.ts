import ldap from 'ldapjs';
import tls from 'tls';
import db from '../config/db';
import { env } from '../config/env';

/**
 * URL LDAP que o ldapjs recusa ("… is an invalid LDAP url"). Antes o `createClient` ficava fora do
 * `try` e o texto da biblioteca subia até a resposta (check-ad, login AD, teste e gravação do LDAP).
 */
export const LDAP_URL_INVALID_MESSAGE = 'URL do servidor LDAP inválida. Use ldap://servidor:389 ou ldaps://servidor:636.';

/** Erro de regra do check-ad com URL LDAP inválida na configuração. */
export class LdapUrlError extends Error {
  status = 400;
  code = 'LDAP_URL_INVALID';
  constructor() {
    super(LDAP_URL_INVALID_MESSAGE);
    this.name = 'LdapUrlError';
  }
}

export type LdapAuthStage = 'connect' | 'service_bind' | 'search' | 'status_check' | 'user_bind';

export type LdapAuthCode =
  | 'LDAP_CONNECTION_ERROR'
  | 'LDAP_SERVICE_BIND_FAILED'
  | 'LDAP_USER_NOT_FOUND'
  | 'LDAP_USER_DISABLED'
  | 'LDAP_USER_LOCKED'
  | 'LDAP_USER_RESTRICTED'
  | 'LDAP_INVALID_CREDENTIALS'
  | 'LDAP_OPERATION_ERROR';

export interface DirectoryUser {
  dn: string;
  name: string;
  email: string;
  login: string;
  userPrincipalName?: string | null;
  enabled?: boolean | null;
  locked?: boolean | null;
  expired?: boolean | null;
  restricted?: boolean | null;
  department?: string | null;
  title?: string | null;
  manager?: string | null;
  lastLogonDate?: string | null;
}

export interface LdapAuthenticationSuccess {
  success: true;
  stage: 'user_bind';
  message: string;
  user: DirectoryUser;
}

export interface LdapAuthenticationFailure {
  success: false;
  stage: LdapAuthStage;
  code: LdapAuthCode;
  message: string;
}

export type LdapAuthenticationResult = LdapAuthenticationSuccess | LdapAuthenticationFailure;

interface LdapRuntimeConfig {
  url: string;
  baseDn: string;
  bindDn: string;
  bindPassword: string;
  authUsername: string;
  authPassword: string;
  timeoutMs: number;
  tlsRejectUnauthorized: boolean;
  tlsUseSystemCa: boolean;
  tlsCaPem: string;
  tlsServerName: string;
  tlsSkipHostnameCheck: boolean;
  enforcePrecheck: boolean;
  attrDisplayName: string;
  attrSamAccountName: string;
  attrMail: string;
  attrEnabled: string;
  attrDepartment: string;
  attrTitle: string;
  attrManager: string;
  attrLastLogonDate: string;
}

interface LdapConnectionTestInput {
  url: string;
  authUsername: string;
  authPassword: string;
  timeoutMs?: number;
  tlsRejectUnauthorized?: boolean;
  tlsUseSystemCa?: boolean;
  tlsCaPem?: string;
  tlsServerName?: string;
  tlsSkipHostnameCheck?: boolean;
}

export class LdapService {
  private static parseBoolean(value: any, defaultValue: boolean): boolean {
    if (value === undefined || value === null || value === '') return defaultValue;
    const normalized = String(value).trim().toLowerCase();
    if (normalized === 'true' || normalized === '1' || normalized === 'yes') return true;
    if (normalized === 'false' || normalized === '0' || normalized === 'no') return false;
    return defaultValue;
  }

  private static parseNumber(value: any, defaultValue: number, min = 1000, max = 120000): number {
    const parsed = Number(value);
    if (Number.isNaN(parsed)) return defaultValue;
    return Math.min(max, Math.max(min, Math.floor(parsed)));
  }

  private static sanitizeAttrName(attr: string, fallback: string): string {
    const safe = String(attr || '').trim();
    return /^[a-zA-Z0-9_-]+$/.test(safe) ? safe : fallback;
  }

  private static normalizePem(pem: string): string {
    return String(pem || '').replace(/\\n/g, '\n').trim();
  }

  /** `ldap.createClient` sem lançar: URL inválida = nulo (quem chama devolve o erro de regra). */
  private static tryCreateClient(options: ldap.ClientOptions): ldap.Client | null {
    try {
      return ldap.createClient(options);
    } catch (err: any) {
      console.warn('[LDAP] URL do servidor recusada pelo ldapjs:', err?.message);
      return null;
    }
  }

  private static sanitizeServerName(serverName?: string): string {
    return String(serverName || '').trim();
  }

  private static getHostFromUrl(rawUrl: string): string {
    try {
      return new URL(rawUrl).hostname;
    } catch (_err) {
      return '';
    }
  }

  private static getDomainFromBaseDn(baseDn: string): string {
    const parts = String(baseDn || '')
      .split(',')
      .map((p) => p.trim())
      .filter((p) => /^DC=/i.test(p))
      .map((p) => p.replace(/^DC=/i, '').trim())
      .filter(Boolean);
    return parts.join('.');
  }

  private static mapTlsError(rawMessage: string): string | null {
    const lowered = String(rawMessage || '').toLowerCase();
    if (
      lowered.includes('unable to verify the first certificate') ||
      lowered.includes('unable to get issuer certificate') ||
      lowered.includes('unable to get local issuer certificate') ||
      lowered.includes('self signed certificate')
    ) {
      return 'Falha TLS no LDAP: certificado não confiável. Configure a CA pela tela (campo CA PEM), habilite uso das CAs do sistema, ou desative temporariamente a validação de certificado.';
    }

    if (
      lowered.includes('hostname/ip does not match certificate') ||
      lowered.includes('err_tls_cert_altname_invalid') ||
      lowered.includes("is not in the cert's list")
    ) {
      return 'Falha TLS no LDAP: o nome no certificado não corresponde ao host da URL. Use um hostname válido na URL LDAP, preencha o campo "Server Name TLS (SNI)", ou desative temporariamente a validação de nome do host.';
    }

    if (
      lowered.includes('econnrefused') ||
      lowered.includes('etimedout') ||
      lowered.includes('enotfound') ||
      lowered.includes('socket hang up') ||
      lowered.includes('connection reset')
    ) {
      return 'Não foi possível conectar ao servidor LDAP.';
    }

    return null;
  }

  private static buildTlsOptions(params: {
    url: string;
    rejectUnauthorized: boolean;
    useSystemCa?: boolean;
    caPem?: string;
    serverName?: string;
    skipHostnameCheck?: boolean;
  }): tls.ConnectionOptions {
    const caList: string[] = [];

    const normalizedPem = this.normalizePem(params.caPem || '');
    if (normalizedPem) {
      caList.push(normalizedPem);
    }

    if (params.useSystemCa) {
      const getCAs = (tls as any).getCACertificates;
      if (typeof getCAs === 'function') {
        try {
          const systemCas = getCAs('system');
          if (Array.isArray(systemCas) && systemCas.length > 0) {
            caList.push(...systemCas);
          }
        } catch (_err) {
          // Node runtime may not support this API depending on version/build.
        }
      }
    }

    const tlsOptions: tls.ConnectionOptions = {
      rejectUnauthorized: params.rejectUnauthorized
    };

    const resolvedServerName = this.sanitizeServerName(params.serverName) || this.getHostFromUrl(params.url);
    if (resolvedServerName) {
      tlsOptions.servername = resolvedServerName;
    }

    if (params.skipHostnameCheck === true) {
      tlsOptions.checkServerIdentity = () => undefined;
    }

    if (caList.length > 0) {
      tlsOptions.ca = caList;
    }

    return tlsOptions;
  }

  private static escapeFilterValue(value: string): string {
    return String(value || '')
      .replace(/\\/g, '\\5c')
      .replace(/\*/g, '\\2a')
      .replace(/\(/g, '\\28')
      .replace(/\)/g, '\\29')
      .replace(/\u0000/g, '\\00');
  }

  private static parseEnabled(value: any): boolean | null {
    if (value === undefined || value === null || value === '') return null;

    const normalized = String(value).toLowerCase();
    if (normalized === 'true' || normalized === '1' || normalized === 'yes') return true;
    if (normalized === 'false' || normalized === '0' || normalized === 'no') return false;

    const asNumber = Number(value);
    if (!Number.isNaN(asNumber)) {
      // AD userAccountControl bit 2 indicates disabled account.
      return (asNumber & 2) === 0;
    }

    return null;
  }

  private static parseAsBigInt(value: any): bigint | null {
    if (value === undefined || value === null || value === '') return null;
    const str = String(value).trim();
    if (!/^\d+$/.test(str)) return null;
    try {
      return BigInt(str);
    } catch {
      return null;
    }
  }

  private static parseLastLogonDate(value: any): string | null {
    if (value === undefined || value === null || value === '') return null;

    const ticks = this.parseAsBigInt(value);
    if (ticks !== null) {
      try {
        if (ticks === 0n) return null;
        const unixMs = Number((ticks - 116444736000000000n) / 10000n);
        if (!Number.isNaN(unixMs) && unixMs > 0) {
          return new Date(unixMs).toISOString();
        }
      } catch (_err) {
        // fallback below
      }
    }

    const parsed = new Date(value);
    if (!Number.isNaN(parsed.getTime())) return parsed.toISOString();

    return String(value);
  }

  private static isAccountExpired(accountExpiresValue: any): boolean {
    const ticks = this.parseAsBigInt(accountExpiresValue);
    if (ticks === null) return false;

    // AD semantics: 0 or max int64 means never expires.
    if (ticks === 0n || ticks === 9223372036854775807n) {
      return false;
    }

    const nowTicks = BigInt(Date.now()) * 10000n + 116444736000000000n;
    return ticks <= nowTicks;
  }

  private static normalizeIdentity(value: any): string {
    return String(value || '').trim().toLowerCase();
  }

  private static firstNonEmptyString(...values: any[]): string {
    for (const value of values) {
      const normalized = this.toFlatString(value);
      if (normalized) return normalized;
    }
    return '';
  }

  private static parseBooleanLike(value: any): boolean | null {
    if (value === undefined || value === null || value === '') return null;
    const normalized = String(value).trim().toLowerCase();
    if (normalized === 'true' || normalized === '1' || normalized === 'yes') return true;
    if (normalized === 'false' || normalized === '0' || normalized === 'no') return false;
    return null;
  }

  private static readAttr(obj: Record<string, any>, attrName: string): any {
    if (!obj || !attrName) return undefined;
    if (Object.prototype.hasOwnProperty.call(obj, attrName)) {
      return obj[attrName];
    }

    const wanted = attrName.toLowerCase();
    for (const [key, value] of Object.entries(obj)) {
      if (key.toLowerCase() === wanted) {
        return value;
      }
    }

    return undefined;
  }

  private static buildEntryObject(entry: any): Record<string, any> {
    const obj: Record<string, any> = {
      ...(entry.object || {}),
      ...(entry.pojo?.object || {})
    };

    const mergeAttributes = (attributes: any[] | undefined) => {
      if (!Array.isArray(attributes)) return;

      for (const attr of attributes) {
        const key = attr.type || attr.name || attr.attributeType;
        if (!key) continue;

        const rawValues = attr.values || attr.vals || attr._vals || attr.buffers || attr._buffers;
        if (Array.isArray(rawValues)) {
          obj[key] = rawValues.map((value) => Buffer.isBuffer(value) ? value.toString('utf8') : value);
        } else if (rawValues !== undefined) {
          obj[key] = Buffer.isBuffer(rawValues) ? rawValues.toString('utf8') : rawValues;
        } else if (attr.value !== undefined) {
          obj[key] = Buffer.isBuffer(attr.value) ? attr.value.toString('utf8') : attr.value;
        }
      }
    };

    mergeAttributes(entry.attributes);
    mergeAttributes(entry.pojo?.attributes);
    return obj;
  }

  private static toFlatString(value: any): string {
    if (Array.isArray(value)) {
      if (value.length === 0) return '';
      return this.toFlatString(value[0]);
    }
    if (value === undefined || value === null) return '';
    if (typeof value === 'object') {
      if (typeof value.value === 'string') return value.value;
      if (typeof value.toString === 'function') return value.toString();
      return '';
    }
    return String(value).trim();
  }

  private static chooseBestLogin(loginInput: string, sam: string, upn: string, mail: string): string {
    const target = this.normalizeIdentity(loginInput);
    const samN = this.normalizeIdentity(sam);
    const upnN = this.normalizeIdentity(upn);
    const mailN = this.normalizeIdentity(mail);

    if (samN && (samN === target || target.endsWith(`\\${samN}`) || target.split('@')[0] === samN)) return sam;
    if (upnN && upnN === target) return upn;
    if (mailN && mailN === target) return sam || upn || mail;
    if (sam) return sam;
    if (upn && upn.includes('@')) return upn.split('@')[0];
    return upn || loginInput;
  }

  private static pickBestEntry(entries: DirectoryUser[], loginInput: string): DirectoryUser | null {
    if (entries.length === 0) return null;
    if (entries.length === 1) return entries[0];

    const target = this.normalizeIdentity(loginInput);
    const scored = entries
      .map((entry) => {
        let score = 0;
        const login = this.normalizeIdentity(entry.login);
        const upn = this.normalizeIdentity(entry.userPrincipalName || '');
        const mail = this.normalizeIdentity(entry.email || '');

        if (login && login === target) score += 50;
        if (upn && upn === target) score += 40;
        if (mail && mail === target) score += 30;

        if (target.includes('\\')) {
          const userPart = target.split('\\').pop() || '';
          if (login && login === userPart) score += 20;
        }

        if (target.includes('@')) {
          const localPart = target.split('@')[0];
          if (login && login === localPart) score += 10;
        }

        return { entry, score };
      })
      .sort((a, b) => b.score - a.score);

    return scored[0].entry;
  }

  private static buildLoginSearchValues(loginInput: string): string[] {
    const values = new Set<string>();
    const raw = String(loginInput || '').trim();
    if (!raw) return [];

    values.add(raw);

    if (raw.includes('\\')) {
      const userPart = raw.split('\\').pop();
      if (userPart) values.add(userPart);
    }

    if (raw.includes('@')) {
      const localPart = raw.split('@')[0];
      if (localPart) values.add(localPart);
    }

    return Array.from(values);
  }

  private static safeUnbind(client: ldap.Client): void {
    try {
      client.unbind();
    } catch (_err) {
      // Ignore unbind errors.
    }
  }

  private static buildSearchFilter(config: LdapRuntimeConfig, loginInput: string): string {
    const values = this.buildLoginSearchValues(loginInput);
    const clauses: string[] = [];

    for (const value of values) {
      const escaped = this.escapeFilterValue(value);
      clauses.push(`(${config.attrSamAccountName}=${escaped})`);
      clauses.push(`(userPrincipalName=${escaped})`);
      clauses.push(`(mail=${escaped})`);
    }

    if (clauses.length === 0) {
      clauses.push(`(${config.attrSamAccountName}=__invalid__)`);
    }

    return `(&(objectClass=user)(|${clauses.join('')}))`;
  }

  private static toLdapFailure(stage: LdapAuthStage, code: LdapAuthCode, message: string): LdapAuthenticationFailure {
    return { success: false, stage, code, message };
  }

  private static mapStatusFailure(user: DirectoryUser): LdapAuthenticationFailure | null {
    if (user.enabled === false) {
      return this.toLdapFailure('status_check', 'LDAP_USER_DISABLED', 'Usuário localizado no Active Directory, porém está desabilitado.');
    }
    if (user.locked === true) {
      return this.toLdapFailure('status_check', 'LDAP_USER_LOCKED', 'Usuário localizado no Active Directory, porém está bloqueado.');
    }
    if (user.expired === true || user.restricted === true) {
      return this.toLdapFailure('status_check', 'LDAP_USER_RESTRICTED', 'Usuário localizado no Active Directory, porém não está apto para autenticação.');
    }
    return null;
  }

  private static async bindClient(client: ldap.Client, bindDn: string, password: string): Promise<void> {
    await new Promise<void>((resolve, reject) => {
      client.bind(bindDn, password, (err) => {
        if (err) {
          reject(err);
          return;
        }
        resolve();
      });
    });
  }

  private static async searchUsers(client: ldap.Client, config: LdapRuntimeConfig, loginInput: string): Promise<DirectoryUser[]> {
    const filter = this.buildSearchFilter(config, loginInput);

    const attrs = [
      'dn',
      'Name',
      'DisplayName',
      'SamAccountName',
      'EmailAddress',
      'Department',
      'Title',
      'Enabled',
      'LockedOut',
      'LastLogonDate',
      'distinguishedName',
      'cn',
      'name',
      'displayName',
      'userPrincipalName',
      'sAMAccountName',
      'samAccountName',
      'mail',
      'department',
      'title',
      'description',
      'accountExpires',
      'lockoutTime',
      'userAccountControl',
      'msDS-User-Account-Control-Computed',
      config.attrDisplayName,
      config.attrSamAccountName,
      config.attrMail,
      config.attrEnabled,
      config.attrDepartment,
      config.attrTitle,
      config.attrManager,
      config.attrLastLogonDate
    ];

    const searchOptions: ldap.SearchOptions = {
      scope: 'sub',
      filter,
      attributes: Array.from(new Set(attrs)),
      sizeLimit: 5,
      timeLimit: Math.max(1, Math.ceil(config.timeoutMs / 1000))
    };

    return new Promise<DirectoryUser[]>((resolve, reject) => {
      const entries: DirectoryUser[] = [];

      client.search(config.baseDn, searchOptions, (searchErr, res) => {
        if (searchErr) {
          reject(searchErr);
          return;
        }

        res.on('searchEntry', (entry: any) => {
          const obj = this.buildEntryObject(entry);
          const dn = this.firstNonEmptyString(
            this.readAttr(obj, 'DistinguishedName'),
            this.readAttr(obj, 'distinguishedName'),
            this.readAttr(obj, 'dn'),
            entry.dn?.toString(),
            entry.pojo?.objectName
          );

          if (!dn) return;

          const sam = this.firstNonEmptyString(
            this.readAttr(obj, config.attrSamAccountName),
            this.readAttr(obj, 'SamAccountName'),
            this.readAttr(obj, 'sAMAccountName'),
            this.readAttr(obj, 'samAccountName')
          );

          const upn = this.firstNonEmptyString(
            this.readAttr(obj, 'UserPrincipalName'),
            this.readAttr(obj, 'userPrincipalName')
          );

          const mail = this.firstNonEmptyString(
            this.readAttr(obj, config.attrMail),
            this.readAttr(obj, 'mail'),
            this.readAttr(obj, 'Mail'),
            this.readAttr(obj, 'EmailAddress'),
            this.readAttr(obj, 'email')
          );

          const displayName = this.firstNonEmptyString(
            this.readAttr(obj, config.attrDisplayName),
            this.readAttr(obj, 'DisplayName'),
            this.readAttr(obj, 'displayName'),
            this.readAttr(obj, 'Name'),
            this.readAttr(obj, 'name'),
            this.readAttr(obj, 'CN'),
            this.readAttr(obj, 'cn'),
            sam,
            upn,
            loginInput
          );
          const chosenLogin = this.chooseBestLogin(loginInput, sam, upn, mail);

          const userAccountControlRaw =
            this.readAttr(obj, config.attrEnabled) ??
            this.readAttr(obj, 'userAccountControl') ??
            this.readAttr(obj, 'UserAccountControl');

          const enabledFromAttr = this.parseBooleanLike(
            this.readAttr(obj, 'Enabled') ?? this.readAttr(obj, 'enabled')
          );
          const enabled = this.parseEnabled(userAccountControlRaw);
          const finalEnabled = enabledFromAttr === null ? enabled : enabledFromAttr;

          const computed = Number(
            this.readAttr(obj, 'msDS-User-Account-Control-Computed') ??
            this.readAttr(obj, 'msds-user-account-control-computed') ??
            0
          ) || 0;

          const lockoutTime = this.parseAsBigInt(
            this.readAttr(obj, 'lockoutTime') ?? this.readAttr(obj, 'LockoutTime')
          );
          const lockedFromAttr = this.parseBooleanLike(
            this.readAttr(obj, 'LockedOut') ?? this.readAttr(obj, 'lockedOut')
          );
          const lockedComputed = (computed & 0x10) === 0x10 || (lockoutTime !== null && lockoutTime > 0n);
          const locked = lockedFromAttr === null ? lockedComputed : lockedFromAttr;

          const expired = this.isAccountExpired(
            this.readAttr(obj, 'accountExpires') ?? this.readAttr(obj, 'AccountExpires')
          );
          const passwordExpired = (computed & 0x800000) === 0x800000;

          const department = this.firstNonEmptyString(
            this.readAttr(obj, config.attrDepartment),
            this.readAttr(obj, 'Department'),
            this.readAttr(obj, 'department'),
            this.readAttr(obj, 'Description'),
            this.readAttr(obj, 'description')
          );

          const title = this.firstNonEmptyString(
            this.readAttr(obj, config.attrTitle),
            this.readAttr(obj, 'Title'),
            this.readAttr(obj, 'title'),
            this.readAttr(obj, 'Description'),
            this.readAttr(obj, 'description')
          );

          entries.push({
            dn,
            name: displayName,
            email: mail,
            login: chosenLogin,
            userPrincipalName: upn || null,
            enabled: finalEnabled,
            locked,
            expired,
            restricted: passwordExpired,
            department: department || null,
            title: title || null,
            manager: this.firstNonEmptyString(
              this.readAttr(obj, config.attrManager),
              this.readAttr(obj, 'manager'),
              this.readAttr(obj, 'Manager')
            ) || null,
            lastLogonDate: this.parseLastLogonDate(this.readAttr(obj, config.attrLastLogonDate) || obj.lastLogonTimestamp || obj.lastLogonDate)
          });
        });

        // Explicitly ignore referrals in this first integration phase.
        res.on('searchReference', () => {
          // no-op
        });

        res.on('error', (err: any) => {
          reject(err);
        });

        res.on('end', () => {
          resolve(entries);
        });
      });
    });
  }

  private static async getLdapConfig(): Promise<LdapRuntimeConfig> {
    try {
      const configs = await db('system_configs')
        .whereIn('config_key', [
          'LDAP_URL',
          'LDAP_BASE_DN',
          'LDAP_BIND_DN',
          'LDAP_BIND_PASSWORD',
          'LDAP_AUTH_USERNAME',
          'LDAP_AUTH_PASSWORD',
          'LDAP_TIMEOUT_MS',
          'LDAP_TLS_REJECT_UNAUTHORIZED',
          'LDAP_TLS_USE_SYSTEM_CA',
          'LDAP_TLS_CA_PEM',
          'LDAP_TLS_SERVER_NAME',
          'LDAP_TLS_SKIP_HOSTNAME_CHECK',
          'LDAP_ENFORCE_PRECHECK',
          'LDAP_ATTR_DISPLAY_NAME',
          'LDAP_ATTR_SAM_ACCOUNT_NAME',
          'LDAP_ATTR_MAIL',
          'LDAP_ATTR_ENABLED',
          'LDAP_ATTR_DEPARTMENT',
          'LDAP_ATTR_TITLE',
          'LDAP_ATTR_MANAGER',
          'LDAP_ATTR_LAST_LOGON_DATE'
        ]);

      const map: Record<string, string> = {};
      for (const row of configs) {
        map[row.config_key] = row.config_value;
      }

      return {
        url: map['LDAP_URL'] || env.ldap.url,
        baseDn: map['LDAP_BASE_DN'] || env.ldap.baseDn,
        bindDn: map['LDAP_BIND_DN'] || env.ldap.bindDn,
        bindPassword: map['LDAP_BIND_PASSWORD'] || env.ldap.bindPassword,
        // Conta de consulta: banco (LDAP_AUTH_* ou LDAP_BIND_*) e, sem nada no banco, o ambiente
        // (env.ldap.authUsername/authPassword = LDAP_AUTH_* com reserva em LDAP_BIND_*, como o
        // env.ts valida). Antes o ambiente só oferecia LDAP_BIND_DN/LDAP_BIND_PASSWORD.
        authUsername: map['LDAP_AUTH_USERNAME'] || map['LDAP_BIND_DN'] || env.ldap.authUsername,
        authPassword: map['LDAP_AUTH_PASSWORD'] || map['LDAP_BIND_PASSWORD'] || env.ldap.authPassword,
        timeoutMs: this.parseNumber(map['LDAP_TIMEOUT_MS'], env.ldap.timeoutMs, 1000, 120000),
        tlsRejectUnauthorized: this.parseBoolean(map['LDAP_TLS_REJECT_UNAUTHORIZED'], env.ldap.tlsRejectUnauthorized),
        tlsUseSystemCa: this.parseBoolean(map['LDAP_TLS_USE_SYSTEM_CA'], env.ldap.tlsUseSystemCa),
        tlsCaPem: map['LDAP_TLS_CA_PEM'] || env.ldap.tlsCaPem,
        tlsServerName: map['LDAP_TLS_SERVER_NAME'] || env.ldap.tlsServerName,
        tlsSkipHostnameCheck: this.parseBoolean(map['LDAP_TLS_SKIP_HOSTNAME_CHECK'], env.ldap.tlsSkipHostnameCheck),
        enforcePrecheck: this.parseBoolean(map['LDAP_ENFORCE_PRECHECK'], true),
        attrDisplayName: this.sanitizeAttrName(map['LDAP_ATTR_DISPLAY_NAME'] || 'displayName', 'displayName'),
        attrSamAccountName: this.sanitizeAttrName(map['LDAP_ATTR_SAM_ACCOUNT_NAME'] || 'sAMAccountName', 'sAMAccountName'),
        attrMail: this.sanitizeAttrName(map['LDAP_ATTR_MAIL'] || 'mail', 'mail'),
        attrEnabled: this.sanitizeAttrName(map['LDAP_ATTR_ENABLED'] || 'userAccountControl', 'userAccountControl'),
        attrDepartment: this.sanitizeAttrName(map['LDAP_ATTR_DEPARTMENT'] || 'department', 'department'),
        attrTitle: this.sanitizeAttrName(map['LDAP_ATTR_TITLE'] || 'title', 'title'),
        attrManager: this.sanitizeAttrName(map['LDAP_ATTR_MANAGER'] || 'manager', 'manager'),
        attrLastLogonDate: this.sanitizeAttrName(map['LDAP_ATTR_LAST_LOGON_DATE'] || 'lastLogonTimestamp', 'lastLogonTimestamp')
      };
    } catch (err) {
      console.error('[LDAP Config Error] Failed to read settings from DB, falling back to ENV:', err);
      return {
        url: env.ldap.url,
        baseDn: env.ldap.baseDn,
        bindDn: env.ldap.bindDn,
        bindPassword: env.ldap.bindPassword,
        authUsername: env.ldap.authUsername,
        authPassword: env.ldap.authPassword,
        timeoutMs: env.ldap.timeoutMs,
        tlsRejectUnauthorized: env.ldap.tlsRejectUnauthorized,
        tlsUseSystemCa: env.ldap.tlsUseSystemCa,
        tlsCaPem: env.ldap.tlsCaPem,
        tlsServerName: env.ldap.tlsServerName,
        tlsSkipHostnameCheck: env.ldap.tlsSkipHostnameCheck,
        enforcePrecheck: true,
        attrDisplayName: 'displayName',
        attrSamAccountName: 'sAMAccountName',
        attrMail: 'mail',
        attrEnabled: 'userAccountControl',
        attrDepartment: 'department',
        attrTitle: 'title',
        attrManager: 'manager',
        attrLastLogonDate: 'lastLogonTimestamp'
      };
    }
  }

  public static async isPrecheckEnabled(): Promise<boolean> {
    const config = await this.getLdapConfig();
    return config.enforcePrecheck;
  }

  public static async testConnection(input: LdapConnectionTestInput): Promise<{ success: boolean; error?: string }> {
    const timeoutMs = this.parseNumber(input.timeoutMs, env.ldap.timeoutMs, 1000, 120000);

    if (!input.url || !input.authUsername || !input.authPassword) {
      return { success: false, error: 'URL, usuário e senha LDAP são obrigatórios para teste.' };
    }

    const client = this.tryCreateClient({
      url: String(input.url),
      timeout: timeoutMs,
      connectTimeout: timeoutMs,
      tlsOptions: this.buildTlsOptions({
        url: String(input.url),
        rejectUnauthorized: input.tlsRejectUnauthorized !== false,
        useSystemCa: input.tlsUseSystemCa,
        caPem: input.tlsCaPem,
        serverName: input.tlsServerName,
        skipHostnameCheck: input.tlsSkipHostnameCheck
      })
    });
    if (!client) {
      return { success: false, error: LDAP_URL_INVALID_MESSAGE };
    }

    try {
      await this.bindClient(client, String(input.authUsername), String(input.authPassword));
      return { success: true };
    } catch (err: any) {
      const tlsMapped = this.mapTlsError(err?.message || '');
      if (tlsMapped) {
        return { success: false, error: tlsMapped };
      }
      return { success: false, error: `Falha de autenticação/comunicação LDAP: ${err?.message || 'erro desconhecido'}` };
    } finally {
      this.safeUnbind(client);
    }
  }

  public static async authenticateAdUser(loginInput: string, password: string): Promise<LdapAuthenticationResult> {
    const config = await this.getLdapConfig();

    if (!config.url) {
      return this.toLdapFailure('connect', 'LDAP_CONNECTION_ERROR', 'Não foi possível conectar ao servidor LDAP.');
    }

    if (!config.baseDn || !config.authUsername || !config.authPassword) {
      return this.toLdapFailure('service_bind', 'LDAP_SERVICE_BIND_FAILED', 'Falha na autenticação da conta de consulta LDAP.');
    }

    const client = this.tryCreateClient({
      url: config.url,
      timeout: config.timeoutMs,
      connectTimeout: config.timeoutMs,
      tlsOptions: this.buildTlsOptions({
        url: config.url,
        rejectUnauthorized: config.tlsRejectUnauthorized,
        useSystemCa: config.tlsUseSystemCa,
        caPem: config.tlsCaPem,
        serverName: config.tlsServerName,
        skipHostnameCheck: config.tlsSkipHostnameCheck
      })
    });
    if (!client) {
      return this.toLdapFailure('connect', 'LDAP_CONNECTION_ERROR', LDAP_URL_INVALID_MESSAGE);
    }

    try {
      // Stage 1: service bind for search permissions.
      try {
        await this.bindClient(client, config.authUsername, config.authPassword);
      } catch (bindErr: any) {
        const tlsMapped = this.mapTlsError(bindErr?.message || '');
        if (tlsMapped) {
          return this.toLdapFailure('connect', 'LDAP_CONNECTION_ERROR', tlsMapped);
        }
        return this.toLdapFailure('service_bind', 'LDAP_SERVICE_BIND_FAILED', 'Falha na autenticação da conta de consulta LDAP.');
      }

      // Stage 2: search user entry using subtree and multiple identifiers.
      let entries: DirectoryUser[] = [];
      try {
        entries = await this.searchUsers(client, config, loginInput);
      } catch (searchErr: any) {
        const tlsMapped = this.mapTlsError(searchErr?.message || '');
        if (tlsMapped) {
          return this.toLdapFailure('connect', 'LDAP_CONNECTION_ERROR', tlsMapped);
        }
        return this.toLdapFailure('search', 'LDAP_OPERATION_ERROR', 'Falha ao pesquisar usuário no Active Directory.');
      }

      const targetUser = this.pickBestEntry(entries, loginInput);
      if (!targetUser) {
        return this.toLdapFailure('search', 'LDAP_USER_NOT_FOUND', 'Usuário não encontrado no Active Directory.');
      }

      // Stage 3: status checks.
      const statusFailure = this.mapStatusFailure(targetUser);
      if (statusFailure) {
        return statusFailure;
      }

      // Stage 4: user bind with real DN from AD.
      try {
        await this.bindClient(client, targetUser.dn, password);
      } catch (userBindErr: any) {
        const tlsMapped = this.mapTlsError(userBindErr?.message || '');
        if (tlsMapped) {
          return this.toLdapFailure('connect', 'LDAP_CONNECTION_ERROR', tlsMapped);
        }

        const errName = String(userBindErr?.name || '').toLowerCase();
        const errMsg = String(userBindErr?.message || '').toLowerCase();
        const errCode = Number(userBindErr?.code);
        const invalidCred = errName.includes('invalidcredential') || errCode === 49 || errMsg.includes('data 52e') || errMsg.includes('invalid credentials');

        if (invalidCred) {
          return this.toLdapFailure('user_bind', 'LDAP_INVALID_CREDENTIALS', 'Usuário ou senha inválidos.');
        }

        return this.toLdapFailure('user_bind', 'LDAP_OPERATION_ERROR', 'Falha ao validar credenciais do usuário no Active Directory.');
      }

      return {
        success: true,
        stage: 'user_bind',
        message: 'Autenticação realizada com sucesso.',
        user: targetUser
      };
    } catch (err: any) {
      const tlsMapped = this.mapTlsError(err?.message || '');
      if (tlsMapped) {
        return this.toLdapFailure('connect', 'LDAP_CONNECTION_ERROR', tlsMapped);
      }
      return this.toLdapFailure('connect', 'LDAP_CONNECTION_ERROR', 'Não foi possível conectar ao servidor LDAP.');
    } finally {
      this.safeUnbind(client);
    }
  }

  public static async authenticate(login: string, password: string): Promise<boolean> {
    const result = await this.authenticateAdUser(login, password);
    if (!result.success) return false;
    return true;
  }

  public static async findUser(login: string): Promise<DirectoryUser | null> {
    const config = await this.getLdapConfig();

    if (!config.url || !config.baseDn || !config.authUsername || !config.authPassword) {
      return null;
    }

    const client = this.tryCreateClient({
      url: config.url,
      timeout: config.timeoutMs,
      connectTimeout: config.timeoutMs,
      tlsOptions: this.buildTlsOptions({
        url: config.url,
        rejectUnauthorized: config.tlsRejectUnauthorized,
        useSystemCa: config.tlsUseSystemCa,
        caPem: config.tlsCaPem,
        serverName: config.tlsServerName,
        skipHostnameCheck: config.tlsSkipHostnameCheck
      })
    });
    if (!client) {
      // Não é "usuário não encontrado": a configuração do AD está errada.
      throw new LdapUrlError();
    }

    try {
      await this.bindClient(client, config.authUsername, config.authPassword);
      const entries = await this.searchUsers(client, config, login);
      return this.pickBestEntry(entries, login);
    } catch (err) {
      return null;
    } finally {
      this.safeUnbind(client);
    }
  }
}
