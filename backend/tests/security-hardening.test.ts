import type { Server } from 'http';
import type { AddressInfo } from 'net';

const baseEnv: NodeJS.ProcessEnv = {
  DB_HOST: 'localhost',
  DB_PORT: '3306',
  DB_USER: 'root',
  DB_PASSWORD: '',
  DB_NAME: 'base_instalada_auth',
  JWT_SECRET: '12345678901234567890123456789012',
  JWT_EXPIRES_IN: '15m',
  REFRESH_TOKEN_SECRET: 'abcdefghijklmnopqrstuvwxyz123456',
  REFRESH_TOKEN_EXPIRES_IN: '7d',
  APP_PORT: '3000',
  APP_ENV: 'local',
  CORS_ORIGINS: 'http://localhost:5173,https://baseinstalada.techub.com.br',
  MAX_JSON_PAYLOAD_MB: '5',
  RATE_LIMIT_ENABLED: 'true',
  RATE_LIMIT_MAX: '300',
  RATE_LIMIT_WINDOW_MS: '60000',
  WEBHOOK_WORKER_ENABLED: 'false',
};

async function startTestServer(envOverrides: NodeJS.ProcessEnv = {}) {
  const originalEnv = process.env;
  process.env = {
    ...originalEnv,
    ...baseEnv,
    ...envOverrides,
  };

  jest.resetModules();

  const { validateEnv } = await import('../src/config/env');
  validateEnv(process.env);
  const { createApp } = await import('../src/app');

  const app = createApp({
    beforeNotFound(expressApp) {
      expressApp.get('/api/v1/__security-test/rate', (_req, res) => {
        res.status(200).json({ success: true });
      });

      expressApp.post('/api/v1/__security-test/json', (req, res) => {
        res.status(200).json({ success: true, echoed: req.body });
      });

      expressApp.get('/api/v1/__security-test/error', () => {
        throw new Error('boom');
      });
    },
  });

  const server: Server = await new Promise((resolve) => {
    const nextServer = app.listen(0, () => resolve(nextServer));
  });

  const port = (server.address() as AddressInfo).port;

  return {
    baseUrl: `http://127.0.0.1:${port}`,
    async close() {
      await new Promise<void>((resolve, reject) => {
        server.close((err) => (err ? reject(err) : resolve()));
      });
      process.env = originalEnv;
      jest.resetModules();
    },
  };
}

describe('Security hardening middleware', () => {
  it('accepts configured CORS origin', async () => {
    const ctx = await startTestServer();

    try {
      const response = await fetch(`${ctx.baseUrl}/api/v1/health`, {
        method: 'OPTIONS',
        headers: {
          Origin: 'http://localhost:5173',
          'Access-Control-Request-Method': 'GET',
        },
      });

      expect(response.status).toBe(204);
      expect(response.headers.get('access-control-allow-origin')).toBe('http://localhost:5173');
    } finally {
      await ctx.close();
    }
  });

  it('rejects non-configured origin in production', async () => {
    const ctx = await startTestServer({
      NODE_ENV: 'production',
      APP_ENV: 'production',
      CORS_ORIGINS: 'https://baseinstalada.techub.com.br',
    });

    try {
      const response = await fetch(`${ctx.baseUrl}/api/v1/health`, {
        method: 'OPTIONS',
        headers: {
          Origin: 'https://evil.example.com',
          'Access-Control-Request-Method': 'GET',
        },
      });
      const body = await response.json();

      expect(response.status).toBe(403);
      expect(body.error.code).toBe('CORS_ORIGIN_DENIED');
      expect(body.metadata.requestId).toMatch(/^req_/);
    } finally {
      await ctx.close();
    }
  });

  it('returns 413 for payload above the limit', async () => {
    const ctx = await startTestServer({
      MAX_JSON_PAYLOAD_MB: '0.001',
    });

    try {
      const response = await fetch(`${ctx.baseUrl}/api/v1/__security-test/json`, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
        },
        body: JSON.stringify({ content: 'x'.repeat(5000) }),
      });
      const body = await response.json();

      expect(response.status).toBe(413);
      expect(body.error.code).toBe('PAYLOAD_TOO_LARGE');
    } finally {
      await ctx.close();
    }
  });

  it('returns 415 for invalid content-type on JSON routes', async () => {
    const ctx = await startTestServer();

    try {
      const response = await fetch(`${ctx.baseUrl}/api/v1/__security-test/json`, {
        method: 'POST',
        headers: {
          'Content-Type': 'text/plain',
        },
        body: 'plain-text-body',
      });
      const body = await response.json();

      expect(response.status).toBe(415);
      expect(body.error.code).toBe('UNSUPPORTED_MEDIA_TYPE');
    } finally {
      await ctx.close();
    }
  });

  it('returns 429 when rate limit is exceeded', async () => {
    const ctx = await startTestServer({
      RATE_LIMIT_MAX: '1',
      RATE_LIMIT_WINDOW_MS: '60000',
    });

    try {
      const first = await fetch(`${ctx.baseUrl}/api/v1/__security-test/rate`);
      const second = await fetch(`${ctx.baseUrl}/api/v1/__security-test/rate`);
      const body = await second.json();

      expect(first.status).toBe(200);
      expect(second.status).toBe(429);
      expect(body.error.code).toBe('RATE_LIMIT_EXCEEDED');
    } finally {
      await ctx.close();
    }
  });

  it('does not expose stack trace in production errors and returns request metadata', async () => {
    const ctx = await startTestServer({
      NODE_ENV: 'production',
      APP_ENV: 'production',
    });

    try {
      const response = await fetch(`${ctx.baseUrl}/api/v1/__security-test/error`, {
        headers: {
          'x-correlation-id': 'corr_test_support',
        },
      });
      const body = await response.json();

      expect(response.status).toBe(500);
      expect(body.error.code).toBe('INTERNAL_ERROR');
      expect(body.error.message).toBe('Erro interno no servidor. Tente novamente.');
      expect(body.error.details).toEqual([]);
      expect(body.metadata.requestId).toMatch(/^req_/);
      expect(body.metadata.correlationId).toBe('corr_test_support');
      expect(body.stack).toBeUndefined();
    } finally {
      await ctx.close();
    }
  });
});
