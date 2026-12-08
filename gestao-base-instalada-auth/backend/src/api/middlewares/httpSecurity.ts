import type { NextFunction, Request, Response } from 'express';
import cors, { type CorsOptionsDelegate } from 'cors';
import { env } from '../../config/env';
import { AppError } from '../errors/AppError';
import { sendError } from '../utils/response';

interface RateLimitEntry {
  count: number;
  resetAt: number;
}

const JSON_METHODS = new Set(['POST', 'PUT', 'PATCH']);
const MULTIPART_PATH_PATTERNS = [/^\/api\/v1\/base-instalada\/\d+\/attachments$/];
const rateLimitStore = new Map<string, RateLimitEntry>();

function isAllowedDevelopmentOrigin(origin: string): boolean {
  return /^https?:\/\/(localhost|127\.0\.0\.1)(:\d+)?$/i.test(origin);
}

function isMultipartPath(path: string): boolean {
  return MULTIPART_PATH_PATTERNS.some((pattern) => pattern.test(path));
}

function hasRequestBody(req: Request): boolean {
  const contentLength = Number.parseInt(String(req.headers['content-length'] || '0'), 10);
  return contentLength > 0 || Boolean(req.headers['transfer-encoding']);
}

function pruneRateLimitStore(now: number, maxEntries = 5000): void {
  if (rateLimitStore.size < maxEntries) {
    return;
  }

  for (const [key, entry] of rateLimitStore.entries()) {
    if (entry.resetAt <= now) {
      rateLimitStore.delete(key);
    }
  }
}

export function securityHeadersMiddleware(_req: Request, res: Response, next: NextFunction): void {
  res.setHeader('X-Content-Type-Options', 'nosniff');
  res.setHeader('X-Frame-Options', 'DENY');
  res.setHeader('Referrer-Policy', 'no-referrer');
  res.setHeader('X-DNS-Prefetch-Control', 'off');
  res.setHeader('Permissions-Policy', 'camera=(), geolocation=(), microphone=()');
  res.setHeader('Cross-Origin-Resource-Policy', 'same-origin');
  res.setHeader('Cross-Origin-Opener-Policy', 'same-origin');
  res.setHeader('Content-Security-Policy', "default-src 'none'; frame-ancestors 'none'; base-uri 'none'");
  next();
}

export function createCorsMiddleware() {
  const corsDelegate: CorsOptionsDelegate<Request> = (req, callback) => {
    const origin = req.header('origin');

    if (!origin) {
      callback(null, { origin: true });
      return;
    }

    const allowedOrigins = env.http.corsOrigins;
    const allowed = allowedOrigins.includes(origin)
      || (env.app.isDevelopmentLike && isAllowedDevelopmentOrigin(origin));

    if (allowed) {
      callback(null, {
        origin: true,
        credentials: true,
        methods: ['GET', 'POST', 'PUT', 'PATCH', 'DELETE', 'OPTIONS'],
        allowedHeaders: [
          'Content-Type',
          'Authorization',
          'x-business-unit-id',
          'x-correlation-id',
          'x-request-id',
          'idempotency-key',
        ],
      });
      return;
    }

    callback(new AppError('Origin não autorizada para esta API.', {
      code: 'CORS_ORIGIN_DENIED',
      status: 403,
    }));
  };

  return cors(corsDelegate);
}

export function contentTypeGuard(req: Request, res: Response, next: NextFunction): void {
  if (!JSON_METHODS.has(req.method)) {
    next();
    return;
  }

  if (!hasRequestBody(req) || isMultipartPath(req.path)) {
    next();
    return;
  }

  const contentType = String(req.headers['content-type'] || '').toLowerCase();
  const isJson = req.is(['application/json', 'application/*+json']);

  if (isJson || contentType.startsWith('multipart/form-data')) {
    next();
    return;
  }

  sendError(
    res,
    'Content-Type inválido. Utilize application/json nesta operação.',
    [],
    415,
    'UNSUPPORTED_MEDIA_TYPE',
  );
}

/**
 * Rotas públicas de autenticação, com limite mais estrito (AUTH_RATE_LIMIT_MAX por
 * AUTH_RATE_LIMIT_WINDOW_MS, por IP e por rota): login, renovação de sessão, cadastro,
 * esqueci/redefinir senha, check-ad, troca obrigatória de senha e as rotas públicas do link
 * de aprovação. Antes só /api/v1 tinha limite e estas ficavam livres (força bruta de senha,
 * de token e varredura do AD). O token do link não entra na chave: um token novo por
 * tentativa não abre um balde novo.
 */
const PUBLIC_AUTH_ROUTES: Array<{ pattern: RegExp; key: string }> = [
  { pattern: /^\/api\/auth\/login$/, key: 'auth-login' },
  { pattern: /^\/api\/auth\/login\/change-password$/, key: 'auth-login-change-password' },
  // A renovação de sessão (/auth/refresh) NÃO entra: o refresh token é aleatório e longo
  // (força bruta inviável) e, atrás de NAT/proxy, todos os usuários dividem o mesmo IP —
  // 20/min derrubaria as sessões. /api/v1/auth/refresh segue no limite geral de /api/v1.
  { pattern: /^\/api\/auth\/register$/, key: 'auth-register' },
  { pattern: /^\/api\/auth\/forgot-password$/, key: 'auth-forgot-password' },
  { pattern: /^\/api\/auth\/reset-password$/, key: 'auth-reset-password' },
  { pattern: /^\/api\/auth\/check-ad$/, key: 'auth-check-ad' },
  { pattern: /^\/api\/approval\/validate\/[^/]+$/, key: 'approval-validate' },
  { pattern: /^\/api\/approval\/approve\/[^/]+$/, key: 'approval-approve' },
  { pattern: /^\/api\/approval\/reject\/[^/]+$/, key: 'approval-reject' },
];

/**
 * Chave do limite estrito para a rota pública de autenticação, ou null se a rota não é uma
 * delas. Como o roteamento do Express, ignora maiúsculas e barras no fim do caminho.
 */
export function publicAuthRateLimitKey(path: string): string | null {
  const normalized = String(path || '').toLowerCase().replace(/\/+$/, '');
  const route = PUBLIC_AUTH_ROUTES.find((item) => item.pattern.test(normalized));
  return route ? route.key : null;
}

/**
 * Rota do limite geral de /api/v1 (chave do balde), ou null se o caminho fica fora dele
 * (fora de /api/v1 ou o health). Como o roteamento do Express, ignora maiúsculas e barras
 * no fim; segmentos numéricos viram ":id" — `/api/v1/ativos/123` e `/api/v1/ativos/124`
 * contam no mesmo balde. Antes a chave era o caminho cru: cada id abria um balde novo
 * (varredura de ids sem limite) e `/API/V1/...` passava livre.
 */
export function generalRateLimitRoute(path: string): string | null {
  const normalized = String(path || '')
    .toLowerCase()
    .replace(/\/+$/, '')
    .split('/')
    .map((segment) => (/^\d+$/.test(segment) ? ':id' : segment))
    .join('/');
  if (!normalized.startsWith('/api/v1') || normalized === '/api/v1/health') return null;
  return normalized;
}

/** Conta a requisição no balde da chave; devolve os segundos até liberar se o limite estourou. */
function consumeRateLimit(key: string, max: number, windowMs: number, now: number): number | null {
  const current = rateLimitStore.get(key);

  if (!current || current.resetAt <= now) {
    rateLimitStore.set(key, { count: 1, resetAt: now + windowMs });
    return null;
  }

  if (current.count >= max) {
    return Math.max(Math.ceil((current.resetAt - now) / 1000), 1);
  }

  current.count += 1;
  rateLimitStore.set(key, current);
  return null;
}

export function rateLimitMiddleware(req: Request, res: Response, next: NextFunction): void {
  if (!env.http.rateLimitEnabled) {
    next();
    return;
  }

  const authKey = publicAuthRateLimitKey(req.path);
  const generalRoute = authKey ? null : generalRateLimitRoute(req.path);
  if (!authKey && !generalRoute) {
    next();
    return;
  }

  const now = Date.now();
  pruneRateLimitStore(now);

  const ip = req.ip || req.socket.remoteAddress || 'unknown';
  const retryAfterSeconds = authKey
    ? consumeRateLimit(`auth:${ip}:${authKey}`, env.http.authRateLimitMax, env.http.authRateLimitWindowMs, now)
    : consumeRateLimit(`${ip}:${generalRoute}`, env.http.rateLimitMax, env.http.rateLimitWindowMs, now);

  if (retryAfterSeconds === null) {
    next();
    return;
  }

  res.setHeader('Retry-After', String(retryAfterSeconds));
  console.warn('[Security] rate_limit_exceeded', {
    ip,
    path: authKey ?? generalRoute ?? req.path,
    method: req.method,
    requestId: res.locals.requestContext?.requestId,
    correlationId: res.locals.requestContext?.correlationId,
  });
  sendError(
    res,
    'Limite de requisições excedido. Tente novamente em instantes.',
    [],
    429,
    'RATE_LIMIT_EXCEEDED',
  );
}
