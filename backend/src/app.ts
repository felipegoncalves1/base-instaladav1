import express, { type Express } from 'express';
import router from './api/routes';
import { env } from './config/env';
import { errorHandler } from './api/middlewares/errorHandler';
import { contentTypeGuard, createCorsMiddleware, rateLimitMiddleware, securityHeadersMiddleware } from './api/middlewares/httpSecurity';
import { sendError, sendSuccess } from './api/utils/response';
import { requestContextMiddleware } from './utils/requestContext';

interface CreateAppOptions {
  beforeNotFound?: (app: Express) => void;
}

export function createApp(options: CreateAppOptions = {}): Express {
  const app = express();

  app.use(requestContextMiddleware);
  app.use(securityHeadersMiddleware);
  app.use(createCorsMiddleware());
  app.use(express.json({ limit: `${env.http.maxJsonPayloadMb}mb` }));
  app.use(contentTypeGuard);
  app.use(rateLimitMiddleware);

  app.get('/api/health', (_req, res) => {
    sendSuccess(res, { status: 'ok', environment: env.app.env }, 'Health check');
  });

  app.get('/api/v1/health', (_req, res) => {
    sendSuccess(res, { status: 'ok', environment: env.app.env }, 'Health check');
  });

  app.use('/api', router);

  options.beforeNotFound?.(app);

  app.use((req, res) => {
    sendError(res, 'Rota não encontrada.', [], 404, 'ROUTE_NOT_FOUND');
  });

  app.use(errorHandler);
  return app;
}
