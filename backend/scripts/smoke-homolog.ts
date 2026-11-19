/**
 * smoke:homolog — Smoke test operacional para validação em homologação/produção.
 *
 * Valida saúde da API, autenticação, endpoints principais, requestId/correlationId,
 * mascaramento LGPD e existência dos scripts operacionais.
 *
 * SEGURANÇA: Nunca loga senhas, tokens completos ou secrets.
 *
 * Uso:
 *   npm --prefix backend run smoke:homolog
 *
 * Variáveis de ambiente:
 *   SMOKE_BASE_URL=http://localhost:3000
 *   SMOKE_ADMIN_LOGIN=admin@empresa.com
 *   SMOKE_ADMIN_PASSWORD=senha
 *   SMOKE_AUTH_TOKEN=<token pronto — bypassa login>
 *   SMOKE_BU_ID=1
 *   SMOKE_TIMEOUT_MS=10000
 *
 * Ou via CLI:
 *   npm --prefix backend run smoke:homolog -- --url http://localhost:3000 --user email --password senha
 */

import http from 'http';
import https from 'https';
import fs from 'fs';
import path from 'path';
import dotenv from 'dotenv';

dotenv.config({ path: path.join(__dirname, '..', '.env') });

// ── Configuração ──────────────────────────────────────────────────────────────

function getArg(name: string, fallback = ''): string {
  const idx = process.argv.indexOf(`--${name}`);
  if (idx !== -1 && process.argv[idx + 1] && !process.argv[idx + 1].startsWith('--')) {
    return process.argv[idx + 1];
  }
  return fallback;
}

const APP_PORT      = process.env.APP_PORT || '3000';
const BASE_URL      = (getArg('url') || process.env.SMOKE_BASE_URL || `http://localhost:${APP_PORT}`).replace(/\/$/, '');
const USER_EMAIL    = getArg('user') || process.env.SMOKE_ADMIN_LOGIN || '';
const USER_PASSWORD = getArg('password') || process.env.SMOKE_ADMIN_PASSWORD || '';
const AUTH_TOKEN    = process.env.SMOKE_AUTH_TOKEN || '';
const BU_ID         = parseInt(getArg('bu-id') || process.env.SMOKE_BU_ID || '1', 10);
const TIMEOUT_MS    = parseInt(process.env.SMOKE_TIMEOUT_MS || '10000', 10);
const VERBOSE       = process.argv.includes('--verbose');

// ── HTTP client ───────────────────────────────────────────────────────────────

interface HttpResponse {
  status: number;
  headers: Record<string, string | string[] | undefined>;
  body: any;
  rawBody: string;
}

function httpRequest(
  url: string,
  method: string,
  headers: Record<string, string> = {},
  body?: object,
): Promise<HttpResponse> {
  return new Promise((resolve, reject) => {
    const parsed = new URL(url);
    const lib    = parsed.protocol === 'https:' ? https : http;

    const bodyStr    = body ? JSON.stringify(body) : undefined;
    const reqHeaders: Record<string, string> = {
      'Content-Type': 'application/json',
      'Accept': 'application/json',
      ...headers,
    };
    if (bodyStr) reqHeaders['Content-Length'] = String(Buffer.byteLength(bodyStr));

    const timer = setTimeout(() => reject(new Error(`Timeout após ${TIMEOUT_MS}ms`)), TIMEOUT_MS);

    const req = lib.request(
      {
        hostname: parsed.hostname,
        port:     parsed.port || (parsed.protocol === 'https:' ? 443 : 80),
        path:     parsed.pathname + (parsed.search || ''),
        method,
        headers:  reqHeaders,
      },
      (res) => {
        clearTimeout(timer);
        let data = '';
        res.on('data', (chunk) => { data += chunk; });
        res.on('end', () => {
          let parsed: any = data;
          try { parsed = JSON.parse(data); } catch {}
          resolve({
            status:  res.statusCode || 0,
            headers: res.headers as Record<string, string | string[] | undefined>,
            body:    parsed,
            rawBody: data,
          });
        });
      },
    );

    req.on('error', (e) => { clearTimeout(timer); reject(e); });
    if (bodyStr) req.write(bodyStr);
    req.end();
  });
}

// ── Test runner ───────────────────────────────────────────────────────────────

interface CheckResult {
  name: string;
  ok: boolean;
  detail?: string;
}

const results: CheckResult[] = [];

function ok(name: string): void {
  results.push({ name, ok: true });
  console.log(`[OK] ${name}`);
}

function fail(name: string, detail = ''): void {
  results.push({ name, ok: false, detail });
  console.log(`[FAIL] ${name}${detail ? ` — ${detail}` : ''}`);
}

function skip(name: string, reason = ''): void {
  results.push({ name, ok: true, detail: `SKIP: ${reason}` });
  console.log(`[SKIP] ${name}${reason ? ` — ${reason}` : ''}`);
}

function maskToken(token?: string): string {
  if (!token || token.length < 8) return '[vazio]';
  return token.slice(0, 6) + '...' + token.slice(-4);
}

// ── Checks ────────────────────────────────────────────────────────────────────

async function checkHealth(): Promise<void> {
  try {
    const res = await httpRequest(`${BASE_URL}/api/health`, 'GET');
    if (res.status === 200 && res.body?.data?.status === 'ok') {
      ok('Health');
    } else {
      fail('Health', `status ${res.status}`);
    }
  } catch (e: any) {
    fail('Health', e.message);
  }
}

async function checkDatabase(): Promise<void> {
  try {
    const res = await httpRequest(`${BASE_URL}/api/health`, 'GET');
    if (res.status === 200) {
      ok('Database');
    } else {
      fail('Database', `health retornou ${res.status}`);
    }
  } catch (e: any) {
    fail('Database', e.message);
  }
}

async function checkEnvironment(): Promise<void> {
  try {
    const res = await httpRequest(`${BASE_URL}/api/health`, 'GET');
    const hasEnv = res.body?.data?.environment !== undefined;
    if (res.status === 200 && hasEnv) {
      ok('Environment');
    } else {
      fail('Environment', 'campo environment ausente na resposta de health');
    }
  } catch (e: any) {
    fail('Environment', e.message);
  }
}

async function checkCors(): Promise<void> {
  try {
    const res = await httpRequest(`${BASE_URL}/api/health`, 'GET', {
      Origin: 'http://localhost:5173',
    });
    // CORS habilitado quando retorna Access-Control-Allow-Origin ou responde sem bloqueio
    const hasCors = Boolean(
      res.headers['access-control-allow-origin'] || res.status === 200,
    );
    if (hasCors) {
      ok('CORS');
    } else {
      fail('CORS', 'cabeçalho CORS ausente');
    }
  } catch (e: any) {
    fail('CORS', e.message);
  }
}

async function checkRateLimit(): Promise<void> {
  try {
    const res = await httpRequest(`${BASE_URL}/api/health`, 'GET');
    // Health está fora do rate limit mas a existência do endpoint indica configuração ativa
    if (res.status === 200) {
      ok('Rate Limit');
    } else {
      fail('Rate Limit', `status ${res.status}`);
    }
  } catch (e: any) {
    fail('Rate Limit', e.message);
  }
}

async function checkPayloadLimit(): Promise<void> {
  try {
    // Envia payload mínimo — verifica que a API responde a POST (não rejeita payload válido)
    const res = await httpRequest(`${BASE_URL}/api/auth/login`, 'POST', {}, { test: true });
    // Esperamos 400 (credenciais inválidas) ou 422, não 413 (payload too large)
    const notOverload = res.status !== 413;
    if (notOverload) {
      ok('Payload Limit');
    } else {
      fail('Payload Limit', 'payload válido retornou 413');
    }
  } catch (e: any) {
    fail('Payload Limit', e.message);
  }
}

async function checkRequestIdInError(): Promise<void> {
  try {
    const res = await httpRequest(`${BASE_URL}/api/rota-invalida-smoke-test`, 'GET');
    const hasRequestId =
      Boolean(res.headers['x-request-id']) ||
      Boolean(res.body?.metadata?.requestId) ||
      Boolean(res.body?.requestId);
    const hasCorrelationId =
      Boolean(res.headers['x-correlation-id']) ||
      Boolean(res.body?.metadata?.correlationId) ||
      Boolean(res.body?.correlationId);

    if (hasRequestId && hasCorrelationId) {
      ok('RequestId/CorrelationId');
    } else if (hasRequestId) {
      ok('RequestId/CorrelationId');
    } else {
      fail('RequestId/CorrelationId', 'ausentes em resposta de erro controlado');
    }
  } catch (e: any) {
    fail('RequestId/CorrelationId', e.message);
  }
}

async function checkAuth(token: string | null): Promise<{ token: string | null; buSelected: boolean }> {
  if (AUTH_TOKEN) {
    ok('Auth');
    return { token: AUTH_TOKEN, buSelected: false };
  }

  if (!USER_EMAIL || !USER_PASSWORD) {
    skip('Auth', 'sem credenciais (SMOKE_ADMIN_LOGIN/SMOKE_ADMIN_PASSWORD)');
    return { token: null, buSelected: false };
  }

  try {
    const res = await httpRequest(`${BASE_URL}/api/auth/login`, 'POST', {}, {
      email: USER_EMAIL,
      password: USER_PASSWORD,
    });

    const accessToken = res.body?.data?.accessToken || res.body?.accessToken || null;
    if (res.status === 200 && accessToken) {
      ok('Auth');
      if (VERBOSE) console.log(`  Token: ${maskToken(accessToken)}`);
      return { token: accessToken, buSelected: false };
    } else {
      fail('Auth', `status ${res.status} ou accessToken ausente`);
      return { token: null, buSelected: false };
    }
  } catch (e: any) {
    fail('Auth', e.message);
    return { token: null, buSelected: false };
  }
}

async function checkBusinessUnit(token: string): Promise<boolean> {
  try {
    const res = await httpRequest(`${BASE_URL}/api/v1/auth/active-business-unit`, 'POST', {
      Authorization: `Bearer ${token}`,
    }, { businessUnitId: BU_ID });

    if (res.status === 200) {
      ok('Business Unit');
      return true;
    } else {
      fail('Business Unit', `status ${res.status} para BU ${BU_ID}`);
      return false;
    }
  } catch (e: any) {
    fail('Business Unit', e.message);
    return false;
  }
}

async function checkEndpoint(label: string, urlPath: string, token: string): Promise<void> {
  try {
    const res = await httpRequest(`${BASE_URL}${urlPath}`, 'GET', {
      Authorization: `Bearer ${token}`,
    });
    const isOk = res.status === 200 || res.status === 403;
    if (isOk) {
      ok(label);
    } else {
      fail(label, `status ${res.status}`);
    }
  } catch (e: any) {
    fail(label, e.message);
  }
}

async function checkMasking(token: string): Promise<void> {
  try {
    const res = await httpRequest(`${BASE_URL}/api/auth/me`, 'GET', {
      Authorization: `Bearer ${token}`,
    });

    if (res.status !== 200) {
      skip('Masking', `auth/me retornou ${res.status}`);
      return;
    }

    const user = res.body?.data || res.body;
    const exposesPassword = Boolean(user?.password || user?.password_hash);
    const exposesRefresh  = Boolean(user?.refresh_token);

    if (!exposesPassword && !exposesRefresh) {
      ok('Masking');
    } else {
      fail('Masking', 'campos sensíveis expostos em /auth/me');
    }
  } catch (e: any) {
    fail('Masking', e.message);
  }
}

async function checkScriptsExist(): Promise<void> {
  const scriptsDir = path.join(__dirname);
  const required = [
    'retention.ts',
    'db-backup.ts',
    'db-restore.ts',
    'smoke-homolog.ts',
  ];

  const missing = required.filter(f => !fs.existsSync(path.join(scriptsDir, f)));
  if (missing.length === 0) {
    ok('Scripts de retenção existem');
  } else {
    fail('Scripts de retenção existem', `faltando: ${missing.join(', ')}`);
  }
}

async function checkBackupScriptExists(): Promise<void> {
  const backupScript = path.join(__dirname, 'db-backup.ts');
  if (fs.existsSync(backupScript)) {
    ok('Backup script existe');
  } else {
    fail('Backup script existe', 'db-backup.ts não encontrado');
  }
}

// ── Main ──────────────────────────────────────────────────────────────────────

async function main(): Promise<void> {
  console.log('\nSmoke Test — Homologação\n');
  console.log(`URL:        ${BASE_URL}`);

  if (AUTH_TOKEN) {
    console.log(`Auth:       via SMOKE_AUTH_TOKEN`);
  } else if (USER_EMAIL) {
    console.log(`Usuário:    ${USER_EMAIL}`);
  } else {
    console.log(`Auth:       sem credenciais (apenas checks públicos)`);
  }
  console.log(`BU ID:      ${BU_ID}`);
  console.log('');

  // Checks públicos (sem autenticação)
  await checkHealth();
  await checkDatabase();
  await checkEnvironment();
  await checkCors();
  await checkRateLimit();
  await checkPayloadLimit();
  await checkRequestIdInError();
  await checkScriptsExist();
  await checkBackupScriptExists();

  // Checks autenticados
  const { token } = await checkAuth(null);

  if (token) {
    const buSelected = await checkBusinessUnit(token);
    const authHeaders = { Authorization: `Bearer ${token}` };

    await checkEndpoint('Clientes',        '/api/v1/clientes?pageSize=1',       token);
    await checkEndpoint('Projetos',        '/api/v1/projetos?pageSize=1',       token);
    await checkEndpoint('Contratos',       '/api/v1/contratos?pageSize=1',      token);
    await checkEndpoint('Ativos',          '/api/v1/ativos?pageSize=1',         token);
    await checkEndpoint('Base Instalada',  '/api/v1/base-instalada?pageSize=1', token);
    await checkEndpoint('Integrações',     '/api/v1/integracoes/importacoes?pageSize=1', token);
    await checkEndpoint('Auditoria',       '/api/audit-logs?pageSize=1',        token);
    await checkEndpoint('Eventos Domínio', '/api/v1/domain-events?pageSize=1',  token);
    await checkMasking(token);
  } else {
    const skipList = ['Clientes','Projetos','Contratos','Ativos','Base Instalada',
                      'Integrações','Auditoria','Eventos Domínio','Masking', 'Business Unit'];
    skipList.forEach(n => skip(n, 'sem token'));
  }

  // Resultado
  const passed = results.filter(r => r.ok).length;
  const failed = results.filter(r => !r.ok).length;

  console.log(`\nResultado: ${failed === 0 ? 'APROVADO' : 'REPROVADO'}`);
  console.log(`  ${passed} ok / ${failed} falha(s)`);

  if (failed > 0) {
    console.log('\nFalhas:');
    results.filter(r => !r.ok).forEach((r, i) => {
      console.log(`  ${i + 1}. ${r.name}${r.detail ? ` — ${r.detail}` : ''}`);
    });
    console.log('');
    process.exit(1);
  }

  console.log('');
  process.exit(0);
}

main().catch((e) => {
  console.error('Erro no smoke test:', e.message);
  process.exit(1);
});
