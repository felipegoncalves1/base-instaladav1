import { Response } from 'express';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { sendSuccess, sendError, sendServiceError } from '../utils/response';
import { WebhookSubscriptionService } from '../../services/WebhookSubscriptionService';
import { WebhookDeliveryService } from '../../services/WebhookDeliveryService';
import { WebhookDispatcherWorker } from '../../services/WebhookDispatcherWorker';
import { DOMAIN_EVENT_CATALOG } from '../../services/DomainEventCatalog';
import { isWebhookWorkerEnabled } from '../../config/webhookSettings';

/**
 * Erro inesperado (inclusive do banco): mensagem genérica, sem o texto técnico — a mesma do .NET.
 * Erros conhecidos dos services trazem status/campo (ex.: destino bloqueado = 400 no campo
 * targetUrl) e saem pelo sendServiceError com a própria mensagem.
 */
export const WEBHOOK_INTERNAL_ERROR = 'Erro interno no servidor. Tente novamente.';

/** Erro de regra (status 4xx/campo) ou de configuração da chave de cifra: a mensagem é para o usuário. */
function isKnownWebhookError(err: any): boolean {
  const status = Number(err?.status ?? err?.statusCode);
  if (Number.isInteger(status) && status >= 400 && status < 500) return true;
  return typeof err?.message === 'string' && err.message.startsWith('[WebhookSecretCrypto]');
}

/**
 * Antes: `sendError(res, err.message, null, 500)` (texto do banco/driver na resposta) e o status
 * decidido pelo texto ("inválid"/"http" = 400) — o bloqueio de link-local respondia 500.
 */
function sendWebhookError(res: Response, err: any): void {
  if (isKnownWebhookError(err)) {
    sendServiceError(res, err, WEBHOOK_INTERNAL_ERROR);
    return;
  }
  console.error('[WebhookController] erro não tratado:', err);
  sendError(res, WEBHOOK_INTERNAL_ERROR, [], 500, 'INTERNAL_ERROR');
}

function parseBuId(req: AuthenticatedRequest): number {
  return parseInt(req.headers['x-business-unit-id'] as string, 10);
}

export class WebhookController {

  // ── GET /v1/webhooks/subscriptions ──────────────────────────────────────────

  static async listSubscriptions(req: AuthenticatedRequest, res: Response): Promise<void> {
    const businessUnitId = parseBuId(req);
    const page     = parseInt(req.query.page     as string) || 1;
    const pageSize = parseInt(req.query.pageSize as string) || 20;
    const isActive = req.query.isActive !== undefined
      ? req.query.isActive === 'true'
      : undefined;
    const eventType = req.query.eventType as string | undefined;

    try {
      const result = await WebhookSubscriptionService.list(businessUnitId, {
        page, pageSize, isActive, eventType,
      });
      sendSuccess(res, result);
    } catch (err: any) {
      sendWebhookError(res, err);
    }
  }

  // ── POST /v1/webhooks/subscriptions ─────────────────────────────────────────

  static async createSubscription(req: AuthenticatedRequest, res: Response): Promise<void> {
    const businessUnitId = parseBuId(req);
    const body = req.body;

    if (!body.name || typeof body.name !== 'string' || body.name.trim() === '') {
      sendError(res, 'name é obrigatório.', null, 400);
      return;
    }
    if (!body.eventType || typeof body.eventType !== 'string') {
      sendError(res, 'eventType é obrigatório.', null, 400);
      return;
    }
    if (!body.targetUrl || typeof body.targetUrl !== 'string') {
      sendError(res, 'targetUrl é obrigatório.', null, 400);
      return;
    }
    if (!body.secret || typeof body.secret !== 'string' || body.secret.trim() === '') {
      sendError(res, 'secret é obrigatório.', null, 400);
      return;
    }

    try {
      const sub = await WebhookSubscriptionService.create({
        businessUnitId,
        name:               body.name,
        description:        body.description ?? null,
        eventType:          body.eventType,
        statusFilter:       body.statusFilter ?? null,
        filterJson:         body.filterJson ?? null,
        targetUrl:          body.targetUrl,
        httpMethod:         body.httpMethod,
        headersJson:        body.headersJson ?? null,
        secret:             body.secret,
        signatureAlgorithm: body.signatureAlgorithm,
        isActive:           body.isActive,
        timeoutMs:          body.timeoutMs,
        maxRetries:         body.maxRetries,
        retryStrategyJson:  body.retryStrategyJson ?? null,
        createdBy:          req.user?.id ?? null,
      });
      res.status(201).json({ success: true, data: sub });
    } catch (err: any) {
      sendWebhookError(res, err);
    }
  }

  // ── GET /v1/webhooks/subscriptions/:id ──────────────────────────────────────

  static async getSubscription(req: AuthenticatedRequest, res: Response): Promise<void> {
    const businessUnitId = parseBuId(req);
    const id = parseInt(req.params.id, 10);

    if (isNaN(id)) {
      sendError(res, 'ID inválido.', null, 400);
      return;
    }

    try {
      const sub = await WebhookSubscriptionService.getById(id, businessUnitId);
      if (!sub) {
        sendError(res, 'Subscription não encontrada.', null, 404);
        return;
      }
      sendSuccess(res, sub);
    } catch (err: any) {
      sendWebhookError(res, err);
    }
  }

  // ── PUT /v1/webhooks/subscriptions/:id ──────────────────────────────────────

  static async updateSubscription(req: AuthenticatedRequest, res: Response): Promise<void> {
    const businessUnitId = parseBuId(req);
    const id = parseInt(req.params.id, 10);

    if (isNaN(id)) {
      sendError(res, 'ID inválido.', null, 400);
      return;
    }

    const body = req.body;

    try {
      const sub = await WebhookSubscriptionService.update(id, businessUnitId, {
        name:              body.name,
        description:       body.description,
        statusFilter:      body.statusFilter,
        filterJson:        body.filterJson,
        targetUrl:         body.targetUrl,
        httpMethod:        body.httpMethod,
        headersJson:       body.headersJson,
        secret:            body.secret,
        isActive:          body.isActive,
        timeoutMs:         body.timeoutMs,
        maxRetries:        body.maxRetries,
        retryStrategyJson: body.retryStrategyJson,
        updatedBy:         req.user?.id ?? null,
      });

      if (!sub) {
        sendError(res, 'Subscription não encontrada.', null, 404);
        return;
      }
      sendSuccess(res, sub);
    } catch (err: any) {
      sendWebhookError(res, err);
    }
  }

  // ── PATCH /v1/webhooks/subscriptions/:id/toggle ──────────────────────────────

  static async toggleSubscription(req: AuthenticatedRequest, res: Response): Promise<void> {
    const businessUnitId = parseBuId(req);
    const id = parseInt(req.params.id, 10);

    if (isNaN(id)) {
      sendError(res, 'ID inválido.', null, 400);
      return;
    }

    try {
      const sub = await WebhookSubscriptionService.toggle(id, businessUnitId, req.user?.id);
      if (!sub) {
        sendError(res, 'Subscription não encontrada.', null, 404);
        return;
      }
      sendSuccess(res, sub);
    } catch (err: any) {
      sendWebhookError(res, err);
    }
  }

  // ── DELETE /v1/webhooks/subscriptions/:id ────────────────────────────────────

  static async deleteSubscription(req: AuthenticatedRequest, res: Response): Promise<void> {
    const businessUnitId = parseBuId(req);
    const id = parseInt(req.params.id, 10);

    if (isNaN(id)) {
      sendError(res, 'ID inválido.', null, 400);
      return;
    }

    try {
      const deleted = await WebhookSubscriptionService.softDelete(id, businessUnitId, req.user?.id);
      if (!deleted) {
        sendError(res, 'Subscription não encontrada.', null, 404);
        return;
      }
      sendSuccess(res, { deleted: true });
    } catch (err: any) {
      sendWebhookError(res, err);
    }
  }

  // ── GET /v1/webhooks/deliveries ──────────────────────────────────────────────

  static async listDeliveries(req: AuthenticatedRequest, res: Response): Promise<void> {
    const businessUnitId = parseBuId(req);
    const page           = parseInt(req.query.page     as string) || 1;
    const pageSize       = parseInt(req.query.pageSize as string) || 20;
    const subscriptionId = req.query.subscriptionId
      ? parseInt(req.query.subscriptionId as string, 10)
      : undefined;
    const createdAtFrom  = req.query.createdAtFrom
      ? new Date(req.query.createdAtFrom as string)
      : undefined;
    const createdAtTo    = req.query.createdAtTo
      ? new Date(req.query.createdAtTo as string)
      : undefined;

    try {
      const result = await WebhookDeliveryService.list(businessUnitId, {
        page,
        pageSize,
        status:        req.query.status as any,
        eventType:     req.query.eventType as string | undefined,
        subscriptionId,
        correlationId: req.query.correlationId as string | undefined,
        createdAtFrom,
        createdAtTo,
      });
      sendSuccess(res, result);
    } catch (err: any) {
      sendWebhookError(res, err);
    }
  }

  // ── GET /v1/webhooks/deliveries/:id ─────────────────────────────────────────

  static async getDelivery(req: AuthenticatedRequest, res: Response): Promise<void> {
    const businessUnitId = parseBuId(req);
    const id = parseInt(req.params.id, 10);

    if (isNaN(id)) {
      sendError(res, 'ID inválido.', null, 400);
      return;
    }

    try {
      const delivery = await WebhookDeliveryService.getById(id, businessUnitId);
      if (!delivery) {
        sendError(res, 'Delivery não encontrada.', null, 404);
        return;
      }
      sendSuccess(res, delivery);
    } catch (err: any) {
      sendWebhookError(res, err);
    }
  }

  // ── POST /v1/webhooks/deliveries/:id/retry ───────────────────────────────────

  static async retryDelivery(req: AuthenticatedRequest, res: Response): Promise<void> {
    const businessUnitId = parseBuId(req);
    const id = parseInt(req.params.id, 10);

    if (isNaN(id)) {
      sendError(res, 'ID inválido.', null, 400);
      return;
    }

    try {
      const ok = await WebhookDeliveryService.reprocess(id, businessUnitId);
      if (!ok) {
        sendError(
          res,
          'Delivery não encontrada ou não está em status FAILED/DEAD_LETTER.',
          null,
          404,
        );
        return;
      }
      sendSuccess(res, { queued: true });
    } catch (err: any) {
      sendWebhookError(res, err);
    }
  }

  // ── POST /v1/webhooks/deliveries/:id/cancel ──────────────────────────────────

  static async cancelDelivery(req: AuthenticatedRequest, res: Response): Promise<void> {
    const businessUnitId = parseBuId(req);
    const id = parseInt(req.params.id, 10);

    if (isNaN(id)) {
      sendError(res, 'ID inválido.', null, 400);
      return;
    }

    try {
      const ok = await WebhookDeliveryService.cancel(id, businessUnitId);
      if (!ok) {
        sendError(
          res,
          'Delivery não encontrada ou não está em status PENDING/RETRY_SCHEDULED.',
          null,
          404,
        );
        return;
      }
      sendSuccess(res, { canceled: true });
    } catch (err: any) {
      sendWebhookError(res, err);
    }
  }

  // ── GET /v1/webhooks/health ──────────────────────────────────────────────────

  static async getHealth(req: AuthenticatedRequest, res: Response): Promise<void> {
    const businessUnitId = parseBuId(req);

    try {
      const counts = await WebhookDeliveryService.countByStatus(businessUnitId);
      sendSuccess(res, {
        worker_enabled: isWebhookWorkerEnabled(process.env.WEBHOOK_WORKER_ENABLED),
        worker_running: WebhookDispatcherWorker.isRunning(),
        deliveries:     counts,
      });
    } catch (err: any) {
      sendWebhookError(res, err);
    }
  }

  // ── GET /v1/webhooks/event-catalog ───────────────────────────────────────────
  // Authoritative list of event types the dispatcher can actually subscribe to
  // (drives the "Tipo de Evento" picker on the subscription form — replaces a
  // hand-maintained, drifting list on the frontend).

  static async getEventCatalog(req: AuthenticatedRequest, res: Response): Promise<void> {
    const catalog = DOMAIN_EVENT_CATALOG
      .map((entry) => ({
        eventType:     entry.eventType,
        description:   entry.description,
        aggregateType: entry.aggregateType,
      }))
      .sort((a, b) => a.eventType.localeCompare(b.eventType));

    sendSuccess(res, catalog);
  }
}
