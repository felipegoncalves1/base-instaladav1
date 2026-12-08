export interface AppErrorOptions {
  code: string;
  status: number;
  details?: unknown[];
  cause?: unknown;
  expose?: boolean;
}

export class AppError extends Error {
  code: string;
  status: number;
  details: unknown[];
  expose: boolean;
  cause?: unknown;

  constructor(message: string, options: AppErrorOptions) {
    super(message);
    this.name = 'AppError';
    this.code = options.code;
    this.status = options.status;
    this.details = Array.isArray(options.details) ? options.details : [];
    this.expose = options.expose ?? options.status < 500;
    this.cause = options.cause;
  }
}

/** Erro de validação ligado a um campo do formulário (o front mostra a mensagem no campo). */
export function fieldError(field: string, message: string, status = 400, code = 'VALIDATION_ERROR'): AppError {
  return new AppError(message, { code, status, details: [{ field, message }] });
}

export function isAppError(error: unknown): error is AppError {
  return error instanceof AppError;
}
