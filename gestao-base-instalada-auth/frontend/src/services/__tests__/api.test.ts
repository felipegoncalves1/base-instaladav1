import { beforeEach, describe, expect, it, vi } from 'vitest';

const setupApiModule = async (refreshBehaviour: (endpoint: string, payload: any) => Promise<any>) => {
  vi.resetModules();

  const mainInstance: any = Object.assign(
    vi.fn().mockResolvedValue({ data: { success: true } }),
    {
      defaults: { baseURL: 'http://localhost:3000/api' },
      interceptors: {
        request: { use: vi.fn() },
        response: {
          use: vi.fn((_ok: any, err: any) => {
            mainInstance.__responseError = err;
          }),
        },
      },
      post: vi.fn(),
      get: vi.fn(),
    },
  );

  const refreshInstance: any = {
    post: vi.fn(refreshBehaviour),
  };

  const createMock = vi.fn()
    .mockReturnValueOnce(mainInstance)
    .mockReturnValueOnce(refreshInstance);

  vi.doMock('axios', () => ({
    default: {
      create: createMock,
    },
  }));

  const mod = await import('../api');
  return {
    api: mod.default,
    mainInstance,
    refreshInstance,
    responseErrorHandler: mainInstance.__responseError as (error: any) => Promise<any>,
  };
};

describe('api service refresh interceptor', () => {
  beforeEach(() => {
    localStorage.clear();
    vi.resetModules();
    window.history.pushState({}, '', '/settings/users');
  });

  it('retries original request after successful refresh', async () => {
    localStorage.setItem('token', 'access-old');
    localStorage.setItem('refresh_token', 'refresh-old');

    const { responseErrorHandler, refreshInstance, mainInstance } = await setupApiModule(async () => ({
      data: {
        success: true,
        data: {
          accessToken: 'access-new',
          refreshToken: 'refresh-new',
        },
      },
    }));

    const originalRequest = { url: '/users', headers: {} };
    await responseErrorHandler({ response: { status: 401 }, config: originalRequest });

    expect(refreshInstance.post).toHaveBeenCalledWith('/v1/auth/refresh', { refreshToken: 'refresh-old' });
    expect(localStorage.getItem('token')).toBe('access-new');
    expect(localStorage.getItem('refresh_token')).toBe('refresh-new');
    expect(mainInstance).toHaveBeenCalledWith(expect.objectContaining({ url: '/users' }));
  });

  it('clears session when refresh fails', async () => {
    localStorage.setItem('token', 'access-old');
    localStorage.setItem('refresh_token', 'refresh-old');
    localStorage.setItem('active_bu_id', '1');

    const { responseErrorHandler } = await setupApiModule(async () => {
      throw {
        response: { status: 401 },
        message: 'refresh failed',
      };
    });

    const originalRequest = { url: '/users', headers: {} };
    await expect(responseErrorHandler({ response: { status: 401 }, config: originalRequest })).rejects.toBeDefined();

    expect(localStorage.getItem('token')).toBeNull();
    expect(localStorage.getItem('refresh_token')).toBeNull();
    expect(localStorage.getItem('active_bu_id')).toBeNull();
  });

  it('normalizes structured backend errors without breaking legacy consumers', async () => {
    const { responseErrorHandler } = await setupApiModule(async () => ({
      data: { success: true },
    }));

    const error: any = {
      response: {
        status: 400,
        data: {
          success: false,
          error: {
            code: 'VALIDATION_ERROR',
            message: 'Mensagem segura para o usuário.',
            details: [],
          },
          metadata: {
            requestId: 'req_123',
            correlationId: 'corr_456',
          },
        },
      },
      config: { url: '/users', headers: {} },
    };

    await expect(responseErrorHandler(error)).rejects.toBe(error);
    expect(error.response.data.error).toBe('Mensagem segura para o usuário.');
    expect(error.response.data.errorCode).toBe('VALIDATION_ERROR');
    expect(error.response.data.requestId).toBe('req_123');
    expect(error.response.data.correlationId).toBe('corr_456');
  });
});
