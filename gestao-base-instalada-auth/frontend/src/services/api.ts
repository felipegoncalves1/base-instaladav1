import axios, { AxiosError } from 'axios';
import type { AxiosResponse, InternalAxiosRequestConfig } from 'axios';
import { setSessionExpiredMessage } from '../hooks/useSessionTimeout';
import { emitContextNotice, type ContextNotice } from './contextNotice';

// Uses whatever host the page was loaded from, so the same build works when
// accessed via localhost or via the machine's network IP (backend and
// frontend are expected to run on the same host during development).
const API_BASE_URL = `http://${window.location.hostname}:3000/api`;

const api = axios.create({
  baseURL: API_BASE_URL,
  timeout: 10000,
});

const refreshClient = axios.create({
  baseURL: API_BASE_URL,
  timeout: 10000,
});

const REFRESH_ENDPOINTS = ['/v1/auth/refresh', '/auth/refresh'];
const NO_REFRESH_ENDPOINTS = [
  '/auth/login',
  '/auth/register',
  '/auth/forgot-password',
  '/auth/reset-password',
  '/approval/',
  '/auth/refresh',
  '/v1/auth/refresh',
];

const isNoRefreshEndpoint = (url?: string): boolean => {
  const target = String(url || '');
  return NO_REFRESH_ENDPOINTS.some((path) => target.includes(path));
};

const clearLocalSession = () => {
  localStorage.removeItem('token');
  localStorage.removeItem('refresh_token');
  localStorage.removeItem('user');
  localStorage.removeItem('permissions');
  localStorage.removeItem('active_bu_id');
};

// Contexto da sessão (bloco B04, CTX-02): a empresa e o Projeto ativos ficam na sessão do servidor — a tela não envia mais a empresa (o
// cabeçalho x-business-unit-id saiu). Os avisos do servidor viram o evento de contextNotice.ts.
export { CONTEXT_NOTICE_EVENT, type ContextNotice } from './contextNotice';

const readNoticeHeader = (headers: any): ContextNotice | null => {
  const raw = typeof headers?.get === 'function' ? headers.get('x-context-notice') : headers?.['x-context-notice'];
  if (!raw) return null;
  const codeRaw = String((typeof headers?.get === 'function' ? headers.get('x-context-notice-code') : headers?.['x-context-notice-code']) || '');
  const [code, target] = codeRaw.split(':');
  let message = String(raw);
  try { message = decodeURIComponent(message); } catch { /* mensagem já legível */ }
  return { code: code || 'context_notice', target: target || 'empresa', message };
};

/** CTX-01: o usuário perdeu a última empresa disponível — a sessão foi encerrada pelo servidor. */
export const NO_COMPANY_AVAILABLE = 'NO_COMPANY_AVAILABLE';

const redirectToLogin = () => {
  if (window.location.pathname !== '/login') {
    window.location.href = '/login';
  }
};

const buildCorrelationId = () => {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return `corr_${crypto.randomUUID().replace(/-/g, '')}`;
  }

  return `corr_${Date.now()}_${Math.random().toString(16).slice(2)}`;
};

const normalizeErrorPayload = (payload: any) => {
  if (!payload || typeof payload !== 'object') {
    return payload;
  }

  if (payload.error && typeof payload.error === 'object') {
    payload.errorCode = payload.error.code;
    payload.errorDetails = Array.isArray(payload.error.details) ? payload.error.details : [];
    payload.requestId = payload.metadata?.requestId ?? null;
    payload.correlationId = payload.metadata?.correlationId ?? null;
    payload.error = payload.error.message || 'Erro inesperado.';
    payload.message = payload.message || payload.error;
  }

  return payload;
};

let isRefreshing = false;
let refreshQueue: Array<(token: string | null) => void> = [];

const flushRefreshQueue = (token: string | null) => {
  refreshQueue.forEach((cb) => cb(token));
  refreshQueue = [];
};

const attemptRefresh = async (refreshToken: string) => {
  let lastError: any = null;

  for (const endpoint of REFRESH_ENDPOINTS) {
    try {
      const res = await refreshClient.post(endpoint, { refreshToken });
      const payload = res.data?.data || res.data || {};
      if (payload?.accessToken && payload?.refreshToken) {
        return {
          accessToken: String(payload.accessToken),
          refreshToken: String(payload.refreshToken),
        };
      }
    } catch (err: any) {
      lastError = err;
      const status = err?.response?.status;
      if (status !== 404) {
        throw err;
      }
    }
  }

  throw lastError || new Error('Falha ao renovar sessão.');
};

api.interceptors.request.use(
  (config: InternalAxiosRequestConfig) => {
    (config.headers as any) = config.headers || {};
    (config.headers as any)['x-correlation-id'] = (config.headers as any)['x-correlation-id'] || buildCorrelationId();

    const token = localStorage.getItem('token');
    if (token) {
      (config.headers as any).Authorization = `Bearer ${token}`;
    }

    return config;
  },
  (error) => Promise.reject(error),
);

api.interceptors.response.use(
  (response: AxiosResponse) => {
    const notice = readNoticeHeader(response?.headers);
    if (notice) emitContextNotice(notice);
    return response;
  },
  async (error: AxiosError) => {
    const originalRequest = (error.config || {}) as InternalAxiosRequestConfig & { _retry?: boolean };
    const status = error.response?.status;
    const payload: any = normalizeErrorPayload(error.response?.data);

    if (status === 409 && payload?.errorCode === 'context_invalidated') {
      const target = Array.isArray(payload.errorDetails) ? payload.errorDetails.find((d: any) => d?.target)?.target : undefined;
      emitContextNotice({ code: 'context_invalidated', message: String(payload.error || ''), target: target || 'empresa' });
      return Promise.reject(error);
    }

    if (status === 401 && payload?.errorCode === NO_COMPANY_AVAILABLE) {
      setSessionExpiredMessage(String(payload.error || 'Não há empresa disponível para você. Entre em contato com o administrador.'));
      clearLocalSession();
      redirectToLogin();
      return Promise.reject(error);
    }

    if (status !== 401) {
      const notice = readNoticeHeader(error.response?.headers);
      if (notice) emitContextNotice(notice);
      return Promise.reject(error);
    }

    if (!originalRequest || originalRequest._retry || isNoRefreshEndpoint(originalRequest.url)) {
      clearLocalSession();
      redirectToLogin();
      return Promise.reject(error);
    }

    const refreshToken = localStorage.getItem('refresh_token');
    if (!refreshToken) {
      clearLocalSession();
      redirectToLogin();
      return Promise.reject(error);
    }

    if (isRefreshing) {
      return new Promise((resolve, reject) => {
        refreshQueue.push((nextToken) => {
          if (!nextToken) {
            reject(error);
            return;
          }

          (originalRequest.headers as any) = originalRequest.headers || {};
          (originalRequest.headers as any).Authorization = `Bearer ${nextToken}`;
          resolve(api(originalRequest));
        });
      });
    }

    originalRequest._retry = true;
    isRefreshing = true;

    try {
      const renewed = await attemptRefresh(refreshToken);
      localStorage.setItem('token', renewed.accessToken);
      localStorage.setItem('refresh_token', renewed.refreshToken);
      flushRefreshQueue(renewed.accessToken);

      (originalRequest.headers as any) = originalRequest.headers || {};
      (originalRequest.headers as any).Authorization = `Bearer ${renewed.accessToken}`;
      return api(originalRequest);
    } catch (refreshError) {
      flushRefreshQueue(null);
      clearLocalSession();
      redirectToLogin();
      return Promise.reject(refreshError);
    } finally {
      isRefreshing = false;
    }
  },
);

export { clearLocalSession, normalizeErrorPayload };
export default api;
