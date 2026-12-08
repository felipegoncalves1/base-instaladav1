import { Response } from 'express';

export function sendSuccess(res: Response, data: any, message = 'Success', status = 200): Response {
  const requestContext = (res as Response & { locals?: { requestContext?: { requestId?: string | null; correlationId?: string | null } } }).locals?.requestContext;
  return res.status(status).json({
    success: true,
    message,
    data,
    metadata: {
      requestId: requestContext?.requestId ?? null,
      correlationId: requestContext?.correlationId ?? null,
    },
  });
}

const DEFAULT_CODES: Record<number, string> = {
  400: 'VALIDATION_ERROR',
  401: 'UNAUTHORIZED',
  403: 'FORBIDDEN',
  404: 'NOT_FOUND',
  409: 'CONFLICT',
  422: 'VALIDATION_ERROR',
  503: 'SERVICE_UNAVAILABLE',
};

/** Erro de banco (mysql2) ou de driver: nunca mostrar o texto técnico ao usuário. */
function isDriverError(err: any): boolean {
  return Boolean(err?.sqlMessage || err?.sqlState || (typeof err?.code === 'string' && /^(ER_|ECONN|ETIMEDOUT|PROTOCOL_)/.test(err.code)));
}

/**
 * Resposta de erro a partir do que o service lançou. Repassa status, código e o
 * campo do formulário (`err.field` ou `err.details`), para o front pôr a mensagem
 * no campo certo. Erros técnicos do banco viram a mensagem padrão (`fallback`).
 * `defaultStatus`: status quando o erro não traz um (rotas antigas respondiam 400).
 */
export function sendServiceError(res: Response, err: any, fallback: string, defaultStatus = 500): Response {
  const rawStatus = Number(err?.status ?? err?.statusCode);
  const status = Number.isInteger(rawStatus) && rawStatus >= 400 && rawStatus < 600 ? rawStatus : defaultStatus;
  const driver = isDriverError(err);
  const message = !driver && typeof err?.message === 'string' && err.message.trim() ? err.message : fallback;
  const code = typeof err?.code === 'string' && !driver && /^[A-Z][A-Z0-9_]+$/.test(err.code)
    ? err.code
    : DEFAULT_CODES[status] ?? (status >= 500 ? 'INTERNAL_ERROR' : 'BAD_REQUEST');
  const details = Array.isArray(err?.details) && err.details.length > 0
    ? err.details
    : typeof err?.field === 'string' && err.field
      ? [{ field: err.field, message }]
      : [];
  if (status >= 500) console.error('[api] erro não tratado:', err);
  return sendError(res, message, details, status, code);
}

export function sendError(
  res: Response,
  message: string,
  details: any = [],
  status = 400,
  code = 'BAD_REQUEST',
): Response {
  const requestContext = (res as Response & { locals?: { requestContext?: { requestId?: string | null; correlationId?: string | null } } }).locals?.requestContext;
  const normalizedDetails = Array.isArray(details)
    ? details
    : details
      ? [details]
      : [];

  return res.status(status).json({
    success: false,
    error: {
      code,
      message,
      details: normalizedDetails,
    },
    message,
    metadata: {
      requestId: requestContext?.requestId ?? null,
      correlationId: requestContext?.correlationId ?? null,
    },
  });
}
