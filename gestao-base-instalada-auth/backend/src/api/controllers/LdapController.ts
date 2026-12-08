import { Response } from 'express';
import db from '../../config/db';
import { sendSuccess, sendError, sendServiceError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { AuditService } from '../../services/AuditService';
import { LdapService } from '../../services/LdapService';
import { env } from '../../config/env';
import { isUsableSubmittedSecret } from '../../utils/sensitiveData';

const LDAP_CONFIG_KEYS = [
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
];

const LDAP_DEFAULTS: { [key: string]: any } = {
  ldap_url: '',
  ldap_base_dn: '',
  ldap_bind_dn: '',
  ldap_bind_password: '********',
  ldap_auth_username: '',
  ldap_auth_password: '********',
  ldap_timeout_ms: 5000,
  ldap_tls_reject_unauthorized: true,
  ldap_tls_use_system_ca: false,
  ldap_tls_ca_pem: '',
  ldap_tls_server_name: '',
  ldap_tls_skip_hostname_check: false,
  ldap_enforce_precheck: true,
  ldap_attr_display_name: 'displayName',
  ldap_attr_sam_account_name: 'sAMAccountName',
  ldap_attr_mail: 'mail',
  ldap_attr_enabled: 'userAccountControl',
  ldap_attr_department: 'department',
  ldap_attr_title: 'title',
  ldap_attr_manager: 'manager',
  ldap_attr_last_logon_date: 'lastLogonTimestamp'
};

const FALSE_CONFIG_VALUES = new Set(['0', 'false', 'no', 'off', '']);

/**
 * Booleano gravado em system_configs para a tela: "0", "false", "no", "off" e vazio valem
 * falso (sem diferenciar maiúsculas). Antes só "false" valia falso — "0" aparecia ligado na
 * tela enquanto o LdapService o lia como desligado.
 */
export function readConfigBoolean(value: unknown): boolean {
  return !FALSE_CONFIG_VALUES.has(String(value ?? '').trim().toLowerCase());
}

export class LdapController {
  private static async readConfigsMap() {
    const rows = await db('system_configs').whereIn('config_key', LDAP_CONFIG_KEYS);
    const map: Record<string, string> = {};
    for (const row of rows) {
      map[row.config_key] = row.config_value;
    }
    return map;
  }

  public static async get(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const map = await LdapController.readConfigsMap();

      const result: { [key: string]: any } = { ...LDAP_DEFAULTS };
      for (const [key, value] of Object.entries(map)) {
        const lowered = key.toLowerCase();
        if (
          lowered === 'ldap_enforce_precheck' ||
          lowered === 'ldap_tls_reject_unauthorized' ||
          lowered === 'ldap_tls_use_system_ca' ||
          lowered === 'ldap_tls_skip_hostname_check'
        ) {
          result[lowered] = readConfigBoolean(value);
        } else if (lowered === 'ldap_timeout_ms') {
          result[lowered] = Number(value) || 5000;
        } else if (lowered !== 'ldap_bind_password' && lowered !== 'ldap_auth_password') {
          result[lowered] = value;
        }
      }

      result.ldap_bind_password = '********';
      result.ldap_auth_password = '********';

      sendSuccess(res, result, 'Configuracoes de AD/LDAP carregadas.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao carregar configuracoes de AD/LDAP.', 400);
    }
  }

  public static async test(req: AuthenticatedRequest, res: Response): Promise<void> {
    const {
      ldap_url,
      ldap_auth_username,
      ldap_auth_password,
      ldap_timeout_ms,
      ldap_tls_reject_unauthorized,
      ldap_tls_use_system_ca,
      ldap_tls_ca_pem,
      ldap_tls_server_name,
      ldap_tls_skip_hostname_check
    } = req.body;

    if (!ldap_url || !ldap_auth_username) {
      sendError(res, 'URL, usuario e senha LDAP sao obrigatorios para o teste.', null, 400);
      return;
    }

    try {
      // A tela recebe a senha mascarada ("********"): mascarada ou vazia = testar com a senha
      // gravada no banco (LDAP_AUTH_PASSWORD ou LDAP_BIND_PASSWORD) e, sem nada no banco, a do
      // ambiente — a mesma ordem do LdapService. Antes testava com o texto "********" literal.
      let authPassword = isUsableSubmittedSecret(ldap_auth_password) ? ldap_auth_password : '';
      if (!authPassword) {
        const currentMap = await LdapController.readConfigsMap();
        authPassword = currentMap['LDAP_AUTH_PASSWORD'] || currentMap['LDAP_BIND_PASSWORD'] || env.ldap?.authPassword || '';
      }

      if (!authPassword) {
        sendError(res, 'URL, usuario e senha LDAP sao obrigatorios para o teste.', null, 400);
        return;
      }

      const result = await LdapService.testConnection({
        url: String(ldap_url),
        authUsername: String(ldap_auth_username),
        authPassword,
        timeoutMs: Number(ldap_timeout_ms) || 5000,
        tlsRejectUnauthorized: ldap_tls_reject_unauthorized !== false,
        tlsUseSystemCa: ldap_tls_use_system_ca === true,
        tlsCaPem: String(ldap_tls_ca_pem || ''),
        tlsServerName: String(ldap_tls_server_name || ''),
        tlsSkipHostnameCheck: ldap_tls_skip_hostname_check === true
      });

      if (!result.success) {
        sendError(res, result.error || 'Falha no teste LDAP.', null, 400);
        return;
      }

      sendSuccess(res, { success: true }, 'Teste de autenticacao/comunicacao LDAP executado com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao testar autenticacao LDAP.', 400);
    }
  }

  public static async update(req: AuthenticatedRequest, res: Response): Promise<void> {
    const {
      ldap_url,
      ldap_base_dn,
      ldap_bind_dn,
      ldap_bind_password,
      ldap_auth_username,
      ldap_auth_password,
      ldap_timeout_ms,
      ldap_tls_reject_unauthorized,
      ldap_tls_use_system_ca,
      ldap_tls_ca_pem,
      ldap_tls_server_name,
      ldap_tls_skip_hostname_check,
      ldap_enforce_precheck,
      ldap_attr_display_name,
      ldap_attr_sam_account_name,
      ldap_attr_mail,
      ldap_attr_enabled,
      ldap_attr_department,
      ldap_attr_title,
      ldap_attr_manager,
      ldap_attr_last_logon_date
    } = req.body;

    if (!ldap_url || !ldap_base_dn) {
      sendError(res, 'Campos obrigatorios ausentes.', null, 400);
      return;
    }

    const actorId = req.user ? req.user.id : 1;

    try {
      const currentMap = await LdapController.readConfigsMap();

      const resolvedAuthUsername = String(
        ldap_auth_username ||
        currentMap['LDAP_AUTH_USERNAME'] ||
        ldap_bind_dn ||
        currentMap['LDAP_BIND_DN'] ||
        ''
      );

      const incomingAuthPassword = ldap_auth_password ? String(ldap_auth_password) : '';
      const resolvedAuthPassword = incomingAuthPassword && incomingAuthPassword !== '********'
        ? incomingAuthPassword
        : (currentMap['LDAP_AUTH_PASSWORD'] || currentMap['LDAP_BIND_PASSWORD'] || '');

      if (!resolvedAuthUsername || !resolvedAuthPassword) {
        sendError(res, 'Usuario e senha LDAP sao obrigatorios para salvar a configuracao.', null, 400);
        return;
      }

      const connectionTest = await LdapService.testConnection({
        url: String(ldap_url),
        authUsername: resolvedAuthUsername,
        authPassword: resolvedAuthPassword,
        timeoutMs: Number(ldap_timeout_ms || currentMap['LDAP_TIMEOUT_MS'] || 5000),
        tlsRejectUnauthorized: ldap_tls_reject_unauthorized !== false,
        tlsUseSystemCa: ldap_tls_use_system_ca === true,
        tlsCaPem: String(ldap_tls_ca_pem || currentMap['LDAP_TLS_CA_PEM'] || ''),
        tlsServerName: String(ldap_tls_server_name || currentMap['LDAP_TLS_SERVER_NAME'] || ''),
        tlsSkipHostnameCheck: ldap_tls_skip_hostname_check === true
      });

      if (!connectionTest.success) {
        sendError(
          res,
          `Nao foi possivel salvar. O teste LDAP falhou: ${connectionTest.error || 'erro desconhecido'}`,
          null,
          400
        );
        return;
      }

      const updates: Array<{ config_key: string; config_value: string }> = [
        { config_key: 'LDAP_URL', config_value: String(ldap_url) },
        { config_key: 'LDAP_BASE_DN', config_value: String(ldap_base_dn) },
        { config_key: 'LDAP_BIND_DN', config_value: String(ldap_bind_dn || '') },
        { config_key: 'LDAP_AUTH_USERNAME', config_value: resolvedAuthUsername },
        { config_key: 'LDAP_TIMEOUT_MS', config_value: String(Number(ldap_timeout_ms) || 5000) },
        { config_key: 'LDAP_TLS_REJECT_UNAUTHORIZED', config_value: ldap_tls_reject_unauthorized === false ? 'false' : 'true' },
        { config_key: 'LDAP_TLS_USE_SYSTEM_CA', config_value: ldap_tls_use_system_ca === true ? 'true' : 'false' },
        { config_key: 'LDAP_TLS_CA_PEM', config_value: String(ldap_tls_ca_pem || '') },
        { config_key: 'LDAP_TLS_SERVER_NAME', config_value: String(ldap_tls_server_name || '') },
        { config_key: 'LDAP_TLS_SKIP_HOSTNAME_CHECK', config_value: ldap_tls_skip_hostname_check === true ? 'true' : 'false' },
        { config_key: 'LDAP_ENFORCE_PRECHECK', config_value: ldap_enforce_precheck === false ? 'false' : 'true' },
        { config_key: 'LDAP_ATTR_DISPLAY_NAME', config_value: String(ldap_attr_display_name || 'displayName') },
        { config_key: 'LDAP_ATTR_SAM_ACCOUNT_NAME', config_value: String(ldap_attr_sam_account_name || 'sAMAccountName') },
        { config_key: 'LDAP_ATTR_MAIL', config_value: String(ldap_attr_mail || 'mail') },
        { config_key: 'LDAP_ATTR_ENABLED', config_value: String(ldap_attr_enabled || 'userAccountControl') },
        { config_key: 'LDAP_ATTR_DEPARTMENT', config_value: String(ldap_attr_department || 'department') },
        { config_key: 'LDAP_ATTR_TITLE', config_value: String(ldap_attr_title || 'title') },
        { config_key: 'LDAP_ATTR_MANAGER', config_value: String(ldap_attr_manager || 'manager') },
        { config_key: 'LDAP_ATTR_LAST_LOGON_DATE', config_value: String(ldap_attr_last_logon_date || 'lastLogonTimestamp') }
      ];

      if (ldap_bind_password && ldap_bind_password !== '********') {
        updates.push({ config_key: 'LDAP_BIND_PASSWORD', config_value: String(ldap_bind_password) });
      }

      if (incomingAuthPassword && incomingAuthPassword !== '********') {
        updates.push({ config_key: 'LDAP_AUTH_PASSWORD', config_value: incomingAuthPassword });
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
        action: 'alteracao_configuracao_ldap',
        entity: 'system_configs',
        result: 'SUCCESS',
        ipAddress: req.ip,
        userAgent: req.get('user-agent'),
        newValues: {
          ldap_url,
          ldap_base_dn,
          ldap_bind_dn,
          ldap_auth_username: resolvedAuthUsername,
          ldap_timeout_ms: Number(ldap_timeout_ms) || 5000,
          ldap_tls_reject_unauthorized: ldap_tls_reject_unauthorized === false ? false : true,
          ldap_tls_use_system_ca: ldap_tls_use_system_ca === true,
          ldap_tls_ca_pem: ldap_tls_ca_pem ? '[INFORMADO]' : '[VAZIO]',
          ldap_tls_server_name: ldap_tls_server_name || '[VAZIO]',
          ldap_tls_skip_hostname_check: ldap_tls_skip_hostname_check === true,
          ldap_enforce_precheck: ldap_enforce_precheck === false ? false : true,
          ldap_attr_display_name,
          ldap_attr_sam_account_name,
          ldap_attr_mail,
          ldap_attr_enabled,
          ldap_attr_department,
          ldap_attr_title,
          ldap_attr_manager,
          ldap_attr_last_logon_date
        }
      });

      sendSuccess(res, null, 'Configuracoes de AD/LDAP atualizadas com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao atualizar configuracoes de AD/LDAP.', 400);
    }
  }
}
