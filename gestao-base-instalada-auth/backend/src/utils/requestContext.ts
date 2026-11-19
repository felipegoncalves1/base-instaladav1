import { AsyncLocalStorage } from 'async_hooks';
import { randomUUID } from 'crypto';
import type { NextFunction, Request, Response } from 'express';

export interface RequestContext {
  requestId: string;
  correlationId: string;
  method: string;
  path: string;
  ipAddress: string;
  userAgent: string | null;
  userId?: number | null;
  businessUnitId?: number | null;
}

const storage = new AsyncLocalStorage<RequestContext>();

function buildId(prefix: 'req' | 'corr'): string {
  return `${prefix}_${randomUUID().replace(/-/g, '')}`;
}

export function getRequestContext(): RequestContext | undefined {
  return storage.getStore();
}

export function updateRequestContext(patch: Partial<RequestContext>): void {
  const store = storage.getStore();
  if (!store) {
    return;
  }

  Object.assign(store, patch);
}

export function requestContextMiddleware(req: Request, res: Response, next: NextFunction): void {
  const requestId = String(req.headers['x-request-id'] || '').trim() || buildId('req');
  const correlationId =
    String(req.headers['x-correlation-id'] || '').trim() ||
    requestId ||
    buildId('corr');

  const context: RequestContext = {
    requestId,
    correlationId,
    method: req.method,
    path: req.originalUrl || req.path,
    ipAddress: req.ip || req.socket.remoteAddress || '127.0.0.1',
    userAgent: req.get('user-agent') || null,
  };

  (req as Request & { requestId?: string; correlationId?: string }).requestId = requestId;
  (req as Request & { requestId?: string; correlationId?: string }).correlationId = correlationId;
  res.locals.requestContext = context;
  res.setHeader('x-request-id', requestId);
  res.setHeader('x-correlation-id', correlationId);

  storage.run(context, () => {
    next();
  });
}
