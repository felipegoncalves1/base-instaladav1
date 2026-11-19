import axios, { AxiosError } from 'axios';
import type { InternalAxiosRequestConfig } from 'axios';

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

    const activeBU = localStorage.getItem('active_bu_id');
    if (activeBU) {
      (config.headers as any)['x-business-unit-id'] = activeBU;
    }

    return config;
  },
  (error) => Promise.reject(error),
);

api.interceptors.response.use(
  (response) => response,
  async (error: AxiosError) => {
    const originalRequest = (error.config || {}) as InternalAxiosRequestConfig & { _retry?: boolean };
    const status = error.response?.status;
    normalizeErrorPayload(error.response?.data);

    if (status !== 401) {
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
