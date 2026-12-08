import { beforeEach, describe, expect, it, vi } from 'vitest';

const setupApiModule = async (refreshBehaviour: (endpoint: string, payload: any) => Promise<any>) => {
  vi.resetModules();

  const mainInstance: any = Object.assign(
    vi.fn().mockResolvedValue({ data: { success: true } }),
    {
      defaults: { baseURL: 'http://localhost:3000/api' },
      interceptors: {
        request: {
          use: vi.fn((ok: any) => {
            mainInstance.__request = ok;
          }),
        },
        response: {
          use: vi.fn((ok: any, err: any) => {
            mainInstance.__responseOk = ok;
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
    responseOkHandler: mainInstance.__responseOk as (response: any) => any,
    requestHandler: mainInstance.__request as (config: any) => any,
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

  it('não envia mais a empresa no cabeçalho: o contexto vem da sessão do servidor (CTX-02)', async () => {
    localStorage.setItem('token', 'access');
    localStorage.setItem('active_bu_id', '7');
    const { requestHandler } = await setupApiModule(async () => ({ data: {} }));
    const config = requestHandler({ headers: {} });
    expect(config.headers.Authorization).toBe('Bearer access');
    expect(config.headers['x-business-unit-id']).toBeUndefined();
  });

  it('409 context_invalidated e o cabeçalho x-context-notice viram o aviso do contexto, sem renovar a sessão', async () => {
    const { responseErrorHandler, responseOkHandler, refreshInstance } = await setupApiModule(async () => ({ data: {} }));
    const avisos: any[] = [];
    const ouvir = (e: Event) => avisos.push((e as CustomEvent).detail);
    window.addEventListener('techub:context-notice', ouvir);
    try {
      const erro: any = {
        response: {
          status: 409,
          data: {
            success: false,
            error: { code: 'context_invalidated', message: 'O Projeto selecionado deixou de estar disponível para você. O contexto passou para todos os Projetos.', details: [{ code: 'context_invalidated', target: 'projeto' }] },
          },
        },
        config: { url: '/v1/contratos', headers: {} },
      };
      await expect(responseErrorHandler(erro)).rejects.toBe(erro);
      responseOkHandler({ status: 200, headers: { 'x-context-notice': encodeURIComponent('A empresa passou a Inativa: somente consulta.'), 'x-context-notice-code': 'context_read_only:empresa' } });
    } finally {
      window.removeEventListener('techub:context-notice', ouvir);
    }
    expect(avisos).toEqual([
      { code: 'context_invalidated', target: 'projeto', message: 'O Projeto selecionado deixou de estar disponível para você. O contexto passou para todos os Projetos.' },
      { code: 'context_read_only', target: 'empresa', message: 'A empresa passou a Inativa: somente consulta.' },
    ]);
    expect(refreshInstance.post).not.toHaveBeenCalled();
  });

  it('401 NO_COMPANY_AVAILABLE encerra a sessão sem tentar renovar e leva a mensagem ao login (CTX-01)', async () => {
    localStorage.setItem('token', 'access-old');
    localStorage.setItem('refresh_token', 'refresh-old');
    const { responseErrorHandler, refreshInstance } = await setupApiModule(async () => ({ data: {} }));
    const erro: any = {
      response: { status: 401, data: { success: false, error: { code: 'NO_COMPANY_AVAILABLE', message: 'Não há empresa disponível para você. Entre em contato com o administrador.', details: [] } } },
      config: { url: '/auth/me', headers: {} },
    };
    await expect(responseErrorHandler(erro)).rejects.toBe(erro);
    expect(refreshInstance.post).not.toHaveBeenCalled();
    expect(localStorage.getItem('token')).toBeNull();
    expect(sessionStorage.getItem('session_expired_reason')).toBe('Não há empresa disponível para você. Entre em contato com o administrador.');
  });
});
