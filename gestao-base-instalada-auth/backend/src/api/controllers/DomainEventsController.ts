import { Response } from 'express';
import { DomainEventService } from '../../services/DomainEventService';
import { sendSuccess, sendError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { sanitizePayload } from '../../utils/sensitiveData';

/**
 * Erro de regra (4xx) mantém a mensagem; o resto vira o texto padrão da rota
 * (antes o texto do driver do banco chegava ao usuário).
 */
function fail(res: Response, err: any, fallback: string, code: string): void {
  const raw = Number(err?.status);
  const status = Number.isInteger(raw) && raw >= 400 && raw < 500 ? raw : 500;
  if (status >= 500) console.error('[domain-events]', err);
  const message = status < 500 && typeof err?.message === 'string' && err.message ? err.message : fallback;
  sendError(res, message, [], status, status < 500 && typeof err?.code === 'string' ? err.code : code);
}

export class DomainEventsController {
  static async list(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const allowedProjectIds = scope.isGlobalBuAccess ? null : scope.allowedProjectIds;

      const {
        page, pageSize, eventType, aggregateType, aggregateId,
        clienteId, projetoId, contratoId, ativoId, cicloId, localidadeId,
        actorUserId, source, status, occurredAtFrom, occurredAtTo,
      } = req.query as any;

      const result = await DomainEventService.listEvents(allowedProjectIds, {
        page: page ? Number(page) : undefined,
        pageSize: pageSize ? Number(pageSize) : undefined,
        businessUnitId: buId,
        eventType,
        aggregateType,
        aggregateId: aggregateId ? Number(aggregateId) : undefined,
        clienteId: clienteId ? Number(clienteId) : undefined,
        projetoId: projetoId ? Number(projetoId) : undefined,
        contratoId: contratoId ? Number(contratoId) : undefined,
        ativoId: ativoId ? Number(ativoId) : undefined,
        cicloId: cicloId ? Number(cicloId) : undefined,
        localidadeId: localidadeId ? Number(localidadeId) : undefined,
        actorUserId: actorUserId ? Number(actorUserId) : undefined,
        source,
        status,
        occurredAtFrom,
        occurredAtTo,
      });

      sendSuccess(res, result, 'Eventos de domínio listados.');
    } catch (err: any) {
      fail(res, err, 'Erro ao listar eventos.', 'DOMAIN_EVENTS_LIST_ERROR');
    }
  }

  static async getById(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const event = await DomainEventService.getEventById(Number(req.params.id));

      if (!event) {
        sendError(res, 'Evento não encontrado.', [], 404, 'DOMAIN_EVENT_NOT_FOUND');
        return;
      }

      if (event.business_unit_id && event.business_unit_id !== buId) {
        sendError(res, 'Acesso não autorizado a este evento.', [], 403, 'DOMAIN_EVENT_ACCESS_DENIED');
        return;
      }

      if (!scope.isGlobalBuAccess && event.projeto_id && !scope.allowedProjectIds.includes(event.projeto_id)) {
        sendError(res, 'Acesso não autorizado a este evento.', [], 403, 'DOMAIN_EVENT_ACCESS_DENIED');
        return;
      }

      const safePayloadJson = event.payload_json
        ? JSON.stringify(sanitizePayload(JSON.parse(event.payload_json)))
        : event.payload_json;
      const safeMetadataJson = event.metadata_json
        ? JSON.stringify(sanitizePayload(JSON.parse(event.metadata_json)))
        : event.metadata_json;

      sendSuccess(
        res,
        { ...event, payload_json: safePayloadJson, metadata_json: safeMetadataJson },
        'Evento carregado.',
      );
    } catch (err: any) {
      fail(res, err, 'Erro ao carregar evento.', 'DOMAIN_EVENT_DETAIL_ERROR');
    }
  }

  static async getByAggregate(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const { aggregateType, aggregateId } = req.params;
      const id = Number(aggregateId);
      // Id que não é inteiro positivo não tem eventos (antes ia "= NaN" para o banco e dava 500).
      if (!Number.isInteger(id) || id <= 0) {
        sendSuccess(res, [], 'Eventos da entidade carregados.');
        return;
      }
      const allowedProjectIds = scope?.isGlobalBuAccess === false ? scope.allowedProjectIds : null;
      const events = await DomainEventService.findEventsByAggregate(aggregateType, id, buId, allowedProjectIds);
      sendSuccess(res, events, 'Eventos da entidade carregados.');
    } catch (err: any) {
      fail(res, err, 'Erro ao buscar eventos.', 'DOMAIN_EVENTS_AGGREGATE_ERROR');
    }
  }
}
