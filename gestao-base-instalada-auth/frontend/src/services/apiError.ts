// ─── Erro da API, tipado e num lugar só ───────────────────────────────────────
// A resposta de erro é { error: { code, message, details: [{ field, message }] } };
// o interceptor (services/api.ts) achata para { error: string, errorCode,
// errorDetails }. Aqui ela vira um ApiError com o tipo, o código, a mensagem
// para o usuário e os erros por campo do formulário.

export type ApiErrorKind =
  | 'validation'     // 400/422: dados recusados (com ou sem campo)
  | 'conflict'       // 409: regra de negócio ou registro duplicado
  | 'concurrency'    // 409 CONCURRENCY_CONFLICT: outra pessoa alterou o registro
  | 'unauthorized'   // 401
  | 'forbidden'      // 403
  | 'not_found'      // 404
  | 'unavailable'    // 503
  | 'server'         // 5xx
  | 'network'        // sem resposta (rede, servidor fora, tempo esgotado)
  | 'unknown';

export interface ApiError {
  kind: ApiErrorKind;
  status: number | null;
  code: string | null;
  /** Mensagem para o usuário (nunca texto técnico). */
  message: string;
  /** Erros por campo (nome do campo da API = nome do campo do formulário). */
  fieldErrors: Record<string, string>;
  details: unknown[];
  requestId: string | null;
}

/** Mensagens únicas para falhas sem mensagem da API. */
export const API_MESSAGES = {
  network: 'Não foi possível falar com o servidor. Verifique sua conexão e tente novamente.',
  timeout: 'O servidor demorou para responder. Tente novamente.',
  server: 'O servidor encontrou um erro. Tente novamente em instantes.',
  forbidden: 'Você não tem permissão para esta ação.',
  not_found: 'Registro não encontrado. Ele pode ter sido removido.',
  unauthorized: 'Sua sessão expirou. Entre novamente.',
  unavailable: 'Serviço temporariamente indisponível. Tente novamente em instantes.',
  concurrency: 'Outra pessoa alterou este registro enquanto você editava.',
} as const;

const KIND_BY_STATUS: Record<number, ApiErrorKind> = {
  400: 'validation', 401: 'unauthorized', 403: 'forbidden', 404: 'not_found', 409: 'conflict', 422: 'validation', 503: 'unavailable',
};

function pickMessage(data: any): string | null {
  if (!data || typeof data !== 'object') return null;
  if (typeof data.error === 'string' && data.error) return data.error;
  if (typeof data.error?.message === 'string' && data.error.message) return data.error.message;
  if (typeof data.message === 'string' && data.message && data.message !== 'Success') return data.message;
  return null;
}

function pickDetails(data: any): unknown[] {
  if (Array.isArray(data?.errorDetails)) return data.errorDetails;
  if (Array.isArray(data?.error?.details)) return data.error.details;
  if (Array.isArray(data?.details)) return data.details;
  return [];
}

function toFieldErrors(details: unknown[]): Record<string, string> {
  const out: Record<string, string> = {};
  for (const item of details) {
    const field = (item as { field?: unknown })?.field;
    const message = (item as { message?: unknown })?.message;
    if (typeof field === 'string' && field && typeof message === 'string' && message && !out[field]) {
      out[field] = message;
    }
  }
  return out;
}

/** Converte qualquer erro (axios ou não) num ApiError. */
export function toApiError(err: unknown, fallback = 'Não foi possível concluir a operação.'): ApiError {
  const anyErr = err as { response?: { status?: number; data?: any }; request?: unknown; code?: string; message?: string };
  const response = anyErr?.response;

  if (!response) {
    const isAxios = Boolean(anyErr && (anyErr.request || anyErr.code));
    const timeout = anyErr?.code === 'ECONNABORTED' || anyErr?.code === 'ETIMEDOUT';
    return {
      kind: isAxios ? 'network' : 'unknown',
      status: null,
      code: anyErr?.code ?? null,
      message: isAxios ? (timeout ? API_MESSAGES.timeout : API_MESSAGES.network) : fallback,
      fieldErrors: {},
      details: [],
      requestId: null,
    };
  }

  const status = response.status ?? null;
  const data = response.data;
  const code: string | null = data?.errorCode ?? data?.error?.code ?? data?.code ?? null;
  const details = pickDetails(data);
  let kind: ApiErrorKind = status ? (KIND_BY_STATUS[status] ?? (status >= 500 ? 'server' : 'unknown')) : 'unknown';
  if (status === 409 && code === 'CONCURRENCY_CONFLICT') kind = 'concurrency';

  const apiMessage = pickMessage(data);
  const message = apiMessage
    ?? (kind === 'server' ? API_MESSAGES.server
      : kind === 'forbidden' ? API_MESSAGES.forbidden
        : kind === 'not_found' ? API_MESSAGES.not_found
          : kind === 'unauthorized' ? API_MESSAGES.unauthorized
            : kind === 'unavailable' ? API_MESSAGES.unavailable
              : kind === 'concurrency' ? API_MESSAGES.concurrency
                : fallback);

  return {
    kind,
    status,
    code,
    message,
    fieldErrors: toFieldErrors(details),
    details,
    requestId: data?.requestId ?? data?.metadata?.requestId ?? null,
  };
}

/** Atalho: só a mensagem para o usuário. */
export function apiErrorText(err: unknown, fallback: string): string {
  return toApiError(err, fallback).message;
}
