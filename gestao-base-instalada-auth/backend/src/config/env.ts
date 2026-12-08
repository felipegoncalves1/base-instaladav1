import dotenv from 'dotenv';
import path from 'path';
import { z } from 'zod';
import {
  isWebhookWorkerEnabled,
  parseAllowedTargetNetworks,
  resolveWebhookWorkerSettings,
  WEBHOOK_ALLOWED_TARGET_NETWORKS,
} from './webhookSettings';

dotenv.config({ path: path.join(__dirname, '../../.env') });

const DEFAULT_SECRET_VALUES = new Set([
  'default_jwt_secret',
  'default_refresh_secret',
  'changeme',
  'secret',
  'password',
  '123456',
]);

const BOOLEAN_TRUE_VALUES = new Set(['true', '1', 'yes', 'y', 'on']);

type RuntimeEnvironment = 'development' | 'homologation' | 'production' | 'test';

export interface EnvConfig {
  db: {
    host: string;
    port: number;
    user: string;
    password: string;
    database: string;
  };
  jwt: {
    secret: string;
    expiresIn: string;
    refreshSecret: string;
    refreshExpiresIn: string;
  };
  app: {
    port: number;
    env: RuntimeEnvironment;
    isProduction: boolean;
    isDevelopmentLike: boolean;
  };
  http: {
    corsOrigins: string[];
    maxJsonPayloadMb: number;
    rateLimitEnabled: boolean;
    rateLimitMax: number;
    rateLimitWindowMs: number;
    /** Limite mais estrito das rotas públicas de autenticação (login, cadastro, senha, check-ad, /approval). */
    authRateLimitMax: number;
    authRateLimitWindowMs: number;
    /**
     * `trust proxy` do Express (TRUST_PROXY): false (padrão), true, nº de saltos ou lista de
     * redes ("loopback, 10.0.0.0/8"). Atrás de proxy reverso, sem isto todos os usuários têm o
     * IP do proxy e dividem o mesmo limite de requisições.
     */
    trustProxy: boolean | number | string;
  };
  security: {
    exposePasswordResetToken: boolean;
    exposeApprovalToken: boolean;
    domainEventsStrictMode: boolean;
  };
  app_frontend: {
    url: string;
  };
  smtp: {
    host: string;
    port: number;
    user: string;
    password: string;
    fromEmail: string;
    fromName: string;
    /** Validar o certificado do servidor SMTP (SMTP_TLS_REJECT_UNAUTHORIZED; padrão true). */
    tlsRejectUnauthorized: boolean;
  };
  ldap: {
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
  };
  storage: {
    uploadDir: string;
  };
  webhook: {
    encryptionKey: string;
    workerEnabled: boolean;
    workerIntervalMs: number;
    workerBatchSize: number;
    /** Entrega IN_FLIGHT há mais que isso volta para RETRY_SCHEDULED (WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS). */
    workerInFlightTimeoutMs: number;
    /** WEBHOOK_ALLOW_PRIVATE_TARGETS: libera loopback/redes privadas/CGNAT como destino (dev/homologação). */
    allowPrivateTargets: boolean;
    /** WEBHOOK_ALLOWED_TARGET_NETWORKS: redes internas liberadas (CIDR ou IP). */
    allowedTargetNetworks: string[];
  };
}

export class EnvValidationError extends Error {
  issues: string[];

  constructor(issues: string[]) {
    super(`Erro de configuracao: ${issues.join(' | ')}`);
    this.name = 'EnvValidationError';
    this.issues = issues;
  }
}

function requiredString(name: string) {
  return z.string({
    required_error: `${name} e obrigatorio.`,
    invalid_type_error: `${name} e obrigatorio.`,
  }).min(1, `${name} e obrigatorio.`);
}

const envSchema = z.object({
  DB_HOST: requiredString('DB_HOST'),
  DB_PORT: z.coerce.number().int().positive('DB_PORT deve ser um inteiro positivo.'),
  DB_USER: requiredString('DB_USER'),
  DB_PASSWORD: z.string().optional().default(''),
  DB_NAME: requiredString('DB_NAME'),
  JWT_SECRET: requiredString('JWT_SECRET'),
  JWT_EXPIRES_IN: requiredString('JWT_EXPIRES_IN'),
  REFRESH_TOKEN_SECRET: requiredString('REFRESH_TOKEN_SECRET'),
  REFRESH_TOKEN_EXPIRES_IN: requiredString('REFRESH_TOKEN_EXPIRES_IN'),
  APP_PORT: z.coerce.number().int().positive().default(3000),
  NODE_ENV: z.string().optional(),
  APP_ENV: z.string().optional(),
  CORS_ORIGINS: z.string().optional().default(''),
  MAX_JSON_PAYLOAD_MB: z.coerce.number().positive().max(50).default(5),
  RATE_LIMIT_ENABLED: z.string().optional().default('true'),
  RATE_LIMIT_MAX: z.coerce.number().int().positive().default(300),
  RATE_LIMIT_WINDOW_MS: z.coerce.number().int().positive().default(60000),
  AUTH_RATE_LIMIT_MAX: z.coerce.number().int().positive().default(20),
  AUTH_RATE_LIMIT_WINDOW_MS: z.coerce.number().int().positive().default(60000),
  TRUST_PROXY: z.string().optional().default('false'),
  EXPOSE_PASSWORD_RESET_TOKEN: z.string().optional().default('false'),
  EXPOSE_APPROVAL_TOKEN: z.string().optional().default('false'),
  DOMAIN_EVENTS_STRICT_MODE: z.string().optional().default('false'),
  FRONTEND_URL: z.string().optional().default('http://localhost:5173'),
  SMTP_HOST: z.string().optional().default(''),
  SMTP_PORT: z.string().optional().default('587'),
  SMTP_USER: z.string().optional().default(''),
  SMTP_PASSWORD: z.string().optional().default(''),
  SMTP_FROM_EMAIL: z.string().optional().default('no-reply@tecnoset.com.br'),
  SMTP_FROM_NAME: z.string().optional().default('Gestao Base Instalada'),
  SMTP_TLS_REJECT_UNAUTHORIZED: z.string().optional().default('true'),
  LDAP_URL: z.string().optional().default(''),
  LDAP_BASE_DN: z.string().optional().default(''),
  LDAP_BIND_DN: z.string().optional().default(''),
  LDAP_BIND_PASSWORD: z.string().optional().default(''),
  LDAP_AUTH_USERNAME: z.string().optional().default(''),
  LDAP_AUTH_PASSWORD: z.string().optional().default(''),
  LDAP_TIMEOUT_MS: z.string().optional().default('5000'),
  LDAP_TLS_REJECT_UNAUTHORIZED: z.string().optional().default('true'),
  LDAP_TLS_USE_SYSTEM_CA: z.string().optional().default('false'),
  LDAP_TLS_CA_PEM: z.string().optional().default(''),
  LDAP_TLS_SERVER_NAME: z.string().optional().default(''),
  LDAP_TLS_SKIP_HOSTNAME_CHECK: z.string().optional().default('false'),
  UPLOAD_DIR: z.string().optional().default('./uploads'),
  WEBHOOK_ENCRYPTION_KEY: z.string().optional().default(''),
  WEBHOOK_WORKER_ENABLED: z.string().optional().default('false'),
  // Inválido/fora da faixa = padrão/limite (webhookSettings.parseBoundedInt), como o .NET; antes
  // o despachante lia com parseInt e NaN virava intervalo de 1 ms e lote sem limite.
  WEBHOOK_WORKER_INTERVAL_MS: z.string().optional().default(''),
  WEBHOOK_WORKER_BATCH_SIZE: z.string().optional().default(''),
  WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS: z.string().optional().default(''),
  WEBHOOK_ALLOW_PRIVATE_TARGETS: z.string().optional().default('false'),
  WEBHOOK_ALLOWED_TARGET_NETWORKS: z.string().optional().default(''),
});

let cachedEnv: EnvConfig | null = null;

function parseBoolean(value: string | undefined, defaultValue = false): boolean {
  if (value === undefined || value === null || value === '') {
    return defaultValue;
  }

  return BOOLEAN_TRUE_VALUES.has(String(value).trim().toLowerCase());
}

/** TRUST_PROXY → valor aceito pelo `app.set('trust proxy', …)` do Express. */
export function parseTrustProxy(value: string | undefined): boolean | number | string {
  const text = String(value ?? '').trim();
  if (!text || /^(false|0|no|off)$/i.test(text)) return false;
  if (/^(true|yes|on)$/i.test(text)) return true;
  if (/^\d+$/.test(text)) return Number(text); // nº de proxies à frente
  return text; // lista de redes/IPs confiáveis
}

function normalizeRuntimeEnvironment(source: NodeJS.ProcessEnv): RuntimeEnvironment {
  const raw = String(source.NODE_ENV || source.APP_ENV || 'development').trim().toLowerCase();

  if (raw === 'production') return 'production';
  if (raw === 'homologation') return 'homologation';
  if (raw === 'test') return 'test';

  return 'development';
}

function maskEnvIssue(message: string): string {
  return message.replace(/\s+/g, ' ').trim();
}

function isDefaultSecretValue(value: string): boolean {
  const normalized = value.trim().toLowerCase();
  return DEFAULT_SECRET_VALUES.has(normalized)
    || /^default([_-]|$)/.test(normalized)
    || /^changeme([_-]|$)/.test(normalized)
    || /^replace([_-]?me)?([_-]|$)/.test(normalized);
}

function validateSecretsProduction(
  issues: string[],
  envName: RuntimeEnvironment,
  secretName: string,
  value: string,
): void {
  if (envName !== 'production') {
    return;
  }

  if (isDefaultSecretValue(value)) {
    issues.push(`${secretName} nao pode usar valor default em producao.`);
    return;
  }

  if (value.length < 32) {
    issues.push(`${secretName} e obrigatorio em producao e deve possuir no minimo 32 caracteres.`);
  }
}

function validateWebhookKey(issues: string[], encryptionKey: string, workerEnabled: boolean): void {
  if (!workerEnabled && !encryptionKey) {
    return;
  }

  if (!encryptionKey) {
    issues.push('WEBHOOK_ENCRYPTION_KEY e obrigatorio quando o worker de webhook esta habilitado.');
    return;
  }

  const isHex = /^[a-f0-9]{64}$/i.test(encryptionKey);
  const isBase64 = /^[A-Za-z0-9+/=]{43,44}$/.test(encryptionKey);
  if (!isHex && !isBase64) {
    issues.push('WEBHOOK_ENCRYPTION_KEY deve possuir 64 caracteres hexadecimais ou 44 caracteres base64.');
  }
}

function buildEnvConfig(source: NodeJS.ProcessEnv = process.env): EnvConfig {
  const parsed = envSchema.safeParse(source);

  if (!parsed.success) {
    throw new EnvValidationError(
      parsed.error.issues.map((issue) => maskEnvIssue(issue.message)),
    );
  }

  const values = parsed.data;
  const appEnv = normalizeRuntimeEnvironment(source);
  const corsOrigins = values.CORS_ORIGINS
    .split(',')
    .map((origin) => origin.trim())
    .filter(Boolean);

  const issues: string[] = [];
  validateSecretsProduction(issues, appEnv, 'JWT_SECRET', values.JWT_SECRET);
  validateSecretsProduction(issues, appEnv, 'REFRESH_TOKEN_SECRET', values.REFRESH_TOKEN_SECRET);

  if (appEnv === 'production' && corsOrigins.length === 0) {
    issues.push('CORS_ORIGINS e obrigatorio em producao e deve conter ao menos uma origin permitida.');
  }

  const ldapEnabled = Boolean(
    values.LDAP_URL
      || values.LDAP_BASE_DN
      || values.LDAP_BIND_DN
      || values.LDAP_AUTH_USERNAME,
  );

  if (ldapEnabled) {
    if (!values.LDAP_URL) issues.push('LDAP_URL e obrigatorio quando AD/LDAP estiver habilitado.');
    if (!values.LDAP_BASE_DN) issues.push('LDAP_BASE_DN e obrigatorio quando AD/LDAP estiver habilitado.');
    if (!(values.LDAP_AUTH_USERNAME || values.LDAP_BIND_DN)) {
      issues.push('LDAP_AUTH_USERNAME ou LDAP_BIND_DN e obrigatorio quando AD/LDAP estiver habilitado.');
    }
    if (!(values.LDAP_AUTH_PASSWORD || values.LDAP_BIND_PASSWORD)) {
      issues.push('LDAP_AUTH_PASSWORD ou LDAP_BIND_PASSWORD e obrigatorio quando AD/LDAP estiver habilitado.');
    }
  }

  validateWebhookKey(
    issues,
    values.WEBHOOK_ENCRYPTION_KEY,
    isWebhookWorkerEnabled(values.WEBHOOK_WORKER_ENABLED),
  );

  const targetNetworks = parseAllowedTargetNetworks(values.WEBHOOK_ALLOWED_TARGET_NETWORKS);
  for (const item of targetNetworks.invalid) {
    issues.push(`${WEBHOOK_ALLOWED_TARGET_NETWORKS}: "${item}" nao e IP nem rede (CIDR).`);
  }

  if (issues.length > 0) {
    throw new EnvValidationError(issues);
  }

  const webhookWorker = resolveWebhookWorkerSettings(values as unknown as NodeJS.ProcessEnv);
  const smtpPort = Number.parseInt(values.SMTP_PORT || '587', 10);
  const ldapTimeoutMs = Number.parseInt(values.LDAP_TIMEOUT_MS || '5000', 10);

  return {
    db: {
      host: values.DB_HOST,
      port: values.DB_PORT,
      user: values.DB_USER,
      password: values.DB_PASSWORD || '',
      database: values.DB_NAME,
    },
    jwt: {
      secret: values.JWT_SECRET,
      expiresIn: values.JWT_EXPIRES_IN,
      refreshSecret: values.REFRESH_TOKEN_SECRET,
      refreshExpiresIn: values.REFRESH_TOKEN_EXPIRES_IN,
    },
    app: {
      port: values.APP_PORT,
      env: appEnv,
      isProduction: appEnv === 'production',
      isDevelopmentLike: appEnv === 'development' || appEnv === 'test',
    },
    http: {
      corsOrigins,
      maxJsonPayloadMb: values.MAX_JSON_PAYLOAD_MB,
      rateLimitEnabled: parseBoolean(values.RATE_LIMIT_ENABLED, true),
      rateLimitMax: values.RATE_LIMIT_MAX,
      rateLimitWindowMs: values.RATE_LIMIT_WINDOW_MS,
      authRateLimitMax: values.AUTH_RATE_LIMIT_MAX,
      authRateLimitWindowMs: values.AUTH_RATE_LIMIT_WINDOW_MS,
      trustProxy: parseTrustProxy(values.TRUST_PROXY),
    },
    security: {
      exposePasswordResetToken: parseBoolean(values.EXPOSE_PASSWORD_RESET_TOKEN),
      exposeApprovalToken: parseBoolean(values.EXPOSE_APPROVAL_TOKEN),
      domainEventsStrictMode: parseBoolean(values.DOMAIN_EVENTS_STRICT_MODE),
    },
    app_frontend: {
      url: values.FRONTEND_URL,
    },
    smtp: {
      host: values.SMTP_HOST || '',
      port: Number.isNaN(smtpPort) ? 587 : smtpPort,
      user: values.SMTP_USER || '',
      password: values.SMTP_PASSWORD || '',
      fromEmail: values.SMTP_FROM_EMAIL,
      fromName: values.SMTP_FROM_NAME,
      // false volta ao comportamento antigo (aceitar certificado próprio/autoassinado). Mesmo nome do .NET.
      tlsRejectUnauthorized: parseBoolean(values.SMTP_TLS_REJECT_UNAUTHORIZED, true),
    },
    ldap: {
      url: values.LDAP_URL || '',
      baseDn: values.LDAP_BASE_DN || '',
      bindDn: values.LDAP_BIND_DN || '',
      bindPassword: values.LDAP_BIND_PASSWORD || '',
      authUsername: values.LDAP_AUTH_USERNAME || values.LDAP_BIND_DN || '',
      authPassword: values.LDAP_AUTH_PASSWORD || values.LDAP_BIND_PASSWORD || '',
      timeoutMs: Number.isNaN(ldapTimeoutMs) ? 5000 : ldapTimeoutMs,
      tlsRejectUnauthorized: parseBoolean(values.LDAP_TLS_REJECT_UNAUTHORIZED, true),
      tlsUseSystemCa: parseBoolean(values.LDAP_TLS_USE_SYSTEM_CA, false),
      tlsCaPem: values.LDAP_TLS_CA_PEM || '',
      tlsServerName: values.LDAP_TLS_SERVER_NAME || '',
      tlsSkipHostnameCheck: parseBoolean(values.LDAP_TLS_SKIP_HOSTNAME_CHECK, false),
    },
    storage: {
      uploadDir: values.UPLOAD_DIR,
    },
    webhook: {
      encryptionKey: values.WEBHOOK_ENCRYPTION_KEY || '',
      workerEnabled: isWebhookWorkerEnabled(values.WEBHOOK_WORKER_ENABLED),
      workerIntervalMs: webhookWorker.intervalMs,
      workerBatchSize: webhookWorker.batchSize,
      workerInFlightTimeoutMs: webhookWorker.inFlightTimeoutMs,
      allowPrivateTargets: parseBoolean(values.WEBHOOK_ALLOW_PRIVATE_TARGETS, false),
      allowedTargetNetworks: targetNetworks.networks.map((n) => `${n.address}/${n.prefix}`),
    },
  };
}

export function validateEnv(source: NodeJS.ProcessEnv = process.env): EnvConfig {
  const nextEnv = buildEnvConfig(source);
  cachedEnv = nextEnv;
  return nextEnv;
}

export function getEnv(): EnvConfig {
  if (!cachedEnv) {
    cachedEnv = buildEnvConfig(process.env);
  }

  return cachedEnv;
}

export const env: EnvConfig = new Proxy({} as EnvConfig, {
  get(_target, prop) {
    return getEnv()[prop as keyof EnvConfig];
  },
});
