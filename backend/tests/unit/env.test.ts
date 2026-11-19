import { EnvValidationError, validateEnv } from '../../src/config/env';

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
  CORS_ORIGINS: 'http://localhost:5173',
  MAX_JSON_PAYLOAD_MB: '5',
  RATE_LIMIT_ENABLED: 'true',
  RATE_LIMIT_MAX: '300',
  RATE_LIMIT_WINDOW_MS: '60000',
};

describe('Env configuration validator', () => {
  const originalEnv = process.env;

  beforeEach(() => {
    process.env = { ...originalEnv, ...baseEnv };
  });

  afterAll(() => {
    process.env = originalEnv;
  });

  it('throws when required variables are missing', () => {
    delete process.env.DB_HOST;

    expect(() => validateEnv(process.env)).toThrow(EnvValidationError);
  });

  it('fails in production without JWT_SECRET', () => {
    process.env.NODE_ENV = 'production';
    delete process.env.JWT_SECRET;

    expect(() => validateEnv(process.env)).toThrow(/JWT_SECRET/i);
  });

  it('fails in production with default secret', () => {
    process.env.NODE_ENV = 'production';
    process.env.JWT_SECRET = 'default_jwt_secret';

    expect(() => validateEnv(process.env)).toThrow(/default/i);
  });
});
