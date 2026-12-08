import { Request, Response, NextFunction } from 'express';
import { env } from '../../config/env';
import { AppError, isAppError } from '../errors/AppError';
import { sanitizeForLog } from '../../utils/sensitiveData';
import { sendError } from '../utils/response';

const DB_CODES = ['ECONNRESET', 'ETIMEDOUT', 'ECONNREFUSED', 'EPIPE', 'PROTOCOL_CONNECTION_LOST', 'ER_CON_COUNT_ERROR', 'ENOTFOUND'];

function sanitizeMessage(err: any): string {
  const raw = err.message || '';
  // Nunca expor SQL ou erros de infra ao cliente
  const isDbCode = err?.code && DB_CODES.includes(err.code);
  const looksLikeSql = /^(select|insert|update|delete|create|drop|alter)\s/i.test(raw);
  if (isDbCode || looksLikeSql) return 'Erro interno no servidor. Tente novamente.';
  return raw || 'Erro interno no servidor.';
}

export function errorHandler(err: any, req: Request, res: Response, next: NextFunction): void {
  // Resposta já enviada (erro depois do send): o handler padrão do Express encerra a conexão.
  if (res.headersSent) {
    next(err);
    return;
  }

  const requestId = res.locals.requestContext?.requestId ?? null;
  const correlationId = res.locals.requestContext?.correlationId ?? null;

  const invalidJsonPayload = err instanceof SyntaxError && 'body' in err;
  if (invalidJsonPayload) {
    sendError(res, 'Payload JSON inválido.', [], 400, 'INVALID_JSON');
    return;
  }

  if (err?.type === 'entity.too.large') {
    sendError(
      res,
      'Payload acima do limite permitido para esta operação.',
      [],
      413,
      'PAYLOAD_TOO_LARGE',
    );
    return;
  }

  const appError = isAppError(err)
    ? err
    : new AppError(sanitizeMessage(err), {
      code: 'INTERNAL_ERROR',
      status: err?.status || 500,
      expose: false,
      cause: err,
    });

  console.error('[Error Handler]', sanitizeForLog({
    requestId,
    correlationId,
    method: req.method,
    path: req.originalUrl,
    code: appError.code,
    status: appError.status,
    message: appError.message,
    stack: env.app.isDevelopmentLike ? err?.stack : undefined,
  }));

  sendError(
    res,
    appError.expose ? appError.message : 'Erro interno no servidor. Tente novamente.',
    appError.details,
    appError.status,
    appError.code,
  );
}
