/**
 * Configuração de desenvolvimento do backend .NET (B15 parte 2, ADR-043) — peças comuns aos scripts
 * migrar-config-para-dotnet.js (cópia única do antigo backend/.env para os user-secrets) e dev-backend-dotnet.js (subida).
 *
 * Nada aqui imprime valores: só nomes de chaves.
 */
const fs = require('fs');
const os = require('os');
const path = require('path');

const ROOT = path.resolve(__dirname, '..');
const DOTNET_DIR = path.join(ROOT, 'backend-dotnet');
const PROJECTS = {
  api: path.join(DOTNET_DIR, 'src', 'Techub.BaseInstalada.Api', 'Techub.BaseInstalada.Api.csproj'),
  worker: path.join(DOTNET_DIR, 'src', 'Techub.BaseInstalada.Worker', 'Techub.BaseInstalada.Worker.csproj'),
};
/** Pasta de anexos padrão do backend novo (ignorada no versionamento: backend-dotnet/.gitignore). */
const DEFAULT_UPLOAD_DIR = path.join(DOTNET_DIR, 'uploads');

const WEBHOOK_KEYS = [
  'WEBHOOK_ENCRYPTION_KEY',
  'WEBHOOK_WORKER_ENABLED',
  'WEBHOOK_WORKER_INTERVAL_MS',
  'WEBHOOK_WORKER_BATCH_SIZE',
  'WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS',
  'WEBHOOK_ALLOW_PRIVATE_TARGETS',
  'WEBHOOK_ALLOWED_TARGET_NETWORKS',
];

/** Chaves que a Api lê (backend-dotnet/README.md, "Configuração"). A connection string não vem do .env (é do SQL Server, não do MySQL do Node). */
const API_KEYS = [
  'JWT_SECRET', 'JWT_EXPIRES_IN', 'REFRESH_TOKEN_SECRET', 'REFRESH_TOKEN_EXPIRES_IN',
  'NODE_ENV', 'APP_ENV', 'CORS_ORIGINS', 'APP_PORT', 'MAX_JSON_PAYLOAD_MB', 'DOMAIN_EVENTS_STRICT_MODE', 'UPLOAD_DIR', 'FRONTEND_URL',
  'EXPOSE_PASSWORD_RESET_TOKEN', 'EXPOSE_APPROVAL_TOKEN',
  'SMTP_HOST', 'SMTP_PORT', 'SMTP_USER', 'SMTP_PASSWORD', 'SMTP_FROM_EMAIL', 'SMTP_FROM_NAME', 'SMTP_TLS_REJECT_UNAUTHORIZED',
  'LDAP_URL', 'LDAP_BASE_DN', 'LDAP_BIND_DN', 'LDAP_BIND_PASSWORD', 'LDAP_AUTH_USERNAME', 'LDAP_AUTH_PASSWORD', 'LDAP_TIMEOUT_MS',
  'LDAP_TLS_REJECT_UNAUTHORIZED', 'LDAP_TLS_USE_SYSTEM_CA', 'LDAP_TLS_CA_PEM', 'LDAP_TLS_SERVER_NAME', 'LDAP_TLS_SKIP_HOSTNAME_CHECK',
  ...WEBHOOK_KEYS,
  'RATE_LIMIT_ENABLED', 'RATE_LIMIT_MAX', 'RATE_LIMIT_WINDOW_MS', 'AUTH_RATE_LIMIT_MAX', 'AUTH_RATE_LIMIT_WINDOW_MS', 'TRUST_PROXY',
];

/** Chaves que o Worker lê (despachante de webhooks e a rotina do estado diário). */
const WORKER_KEYS = ['DOMAIN_EVENTS_STRICT_MODE', ...WEBHOOK_KEYS];

/** Sem estas a Api não sobe (JwtTokenService). */
const API_REQUIRED = ['JWT_SECRET', 'JWT_EXPIRES_IN', 'REFRESH_TOKEN_SECRET', 'REFRESH_TOKEN_EXPIRES_IN'];

/** UserSecretsId do .csproj (o mesmo que o `dotnet user-secrets --project` usa). */
function readUserSecretsId(csprojPath) {
  const text = fs.readFileSync(csprojPath, 'utf8');
  const match = /<UserSecretsId>\s*([^<\s]+)\s*<\/UserSecretsId>/.exec(text);
  if (!match) throw new Error(`UserSecretsId ausente em ${path.relative(ROOT, csprojPath)}`);
  return match[1];
}

/** Arquivo secrets.json do id, no mesmo lugar em que o .NET procura (Windows: %APPDATA%; demais: ~/.microsoft/usersecrets). */
function userSecretsPath(id) {
  const base = process.platform === 'win32'
    ? path.join(process.env.APPDATA || path.join(os.homedir(), 'AppData', 'Roaming'), 'Microsoft', 'UserSecrets')
    : path.join(os.homedir(), '.microsoft', 'usersecrets');
  return path.join(base, id, 'secrets.json');
}

/** Lê os user-secrets do id (objeto vazio se não houver). Os valores nunca são impressos por quem chama. */
function readUserSecrets(id) {
  const file = userSecretsPath(id);
  if (!fs.existsSync(file)) return {};
  try {
    const parsed = JSON.parse(fs.readFileSync(file, 'utf8').replace(/^﻿/, ''));
    return parsed && typeof parsed === 'object' ? parsed : {};
  } catch {
    return {};
  }
}

/**
 * Leitura de .env no estilo dotenv: KEY=VALUE, `export` opcional, comentários, aspas simples/duplas/crase (inclusive valor em várias
 * linhas entre aspas, como um PEM), `\n` expandido dentro de aspas duplas e comentário após " #" em valor sem aspas.
 */
function parseDotEnv(text) {
  const out = {};
  const lines = text.replace(/^﻿/, '').split(/\r?\n/);
  for (let i = 0; i < lines.length; i++) {
    const line = lines[i].trim();
    if (!line || line.startsWith('#')) continue;
    const match = /^(?:export\s+)?([A-Za-z_][A-Za-z0-9_.]*)\s*=\s*(.*)$/.exec(line);
    if (!match) continue;
    let value = match[2];
    const quote = value[0];
    if (quote === '"' || quote === "'" || quote === '`') {
      let rest = value.slice(1);
      let end = rest.indexOf(quote);
      while (end < 0 && i + 1 < lines.length) {
        rest += '\n' + lines[++i];
        end = rest.indexOf(quote);
      }
      value = end >= 0 ? rest.slice(0, end) : rest;
      if (quote === '"') value = value.replace(/\\n/g, '\n').replace(/\\r/g, '\r');
    } else {
      const hash = value.search(/\s#/);
      if (hash >= 0) value = value.slice(0, hash);
      value = value.trim();
    }
    out[match[1]] = value;
  }
  return out;
}

/**
 * UPLOAD_DIR para o backend novo: relativo → resolvido a partir de backend-dotnet/ (o Node resolvia a partir de backend/); absoluto dentro de
 * backend/ → o mesmo caminho dentro de backend-dotnet/; absoluto fora → mantido; ausente → backend-dotnet/uploads.
 * Devolve { value, kind } (kind: 'padrao' | 'relativo' | 'dentro-de-backend' | 'mantido').
 */
function convertUploadDir(raw, backendNodeDir = path.join(ROOT, 'backend')) {
  if (raw === undefined || String(raw).trim() === '') return { value: DEFAULT_UPLOAD_DIR, kind: 'padrao' };
  const value = String(raw).trim();
  if (!path.isAbsolute(value)) return { value: path.resolve(DOTNET_DIR, value), kind: 'relativo' };
  const relative = path.relative(backendNodeDir, value);
  if (relative === '' || (!relative.startsWith('..') && !path.isAbsolute(relative))) {
    return { value: path.join(DOTNET_DIR, relative || 'uploads'), kind: 'dentro-de-backend' };
  }
  return { value, kind: 'mantido' };
}

module.exports = {
  ROOT,
  DOTNET_DIR,
  PROJECTS,
  DEFAULT_UPLOAD_DIR,
  API_KEYS,
  WORKER_KEYS,
  API_REQUIRED,
  readUserSecretsId,
  userSecretsPath,
  readUserSecrets,
  parseDotEnv,
  convertUploadDir,
};
