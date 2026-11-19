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
