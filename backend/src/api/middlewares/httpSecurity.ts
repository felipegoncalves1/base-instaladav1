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

export function rateLimitMiddleware(req: Request, res: Response, next: NextFunction): void {
  if (!env.http.rateLimitEnabled) {
    next();
    return;
  }

  if (!req.path.startsWith('/api/v1') || req.path === '/api/v1/health') {
    next();
    return;
  }

  const now = Date.now();
  pruneRateLimitStore(now);

  const ip = req.ip || req.socket.remoteAddress || 'unknown';
  const key = `${ip}:${req.path}`;
  const current = rateLimitStore.get(key);

  if (!current || current.resetAt <= now) {
    rateLimitStore.set(key, {
      count: 1,
      resetAt: now + env.http.rateLimitWindowMs,
    });
    next();
    return;
  }

  if (current.count >= env.http.rateLimitMax) {
    const retryAfterSeconds = Math.max(Math.ceil((current.resetAt - now) / 1000), 1);
    res.setHeader('Retry-After', String(retryAfterSeconds));
    console.warn('[Security] rate_limit_exceeded', {
      ip,
      path: req.path,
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
    return;
  }

  current.count += 1;
  rateLimitStore.set(key, current);
  next();
}
