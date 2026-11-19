import { Response } from 'express';
import { DomainEventService } from '../../services/DomainEventService';
import { sendSuccess, sendError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { sanitizePayload } from '../../utils/sensitiveData';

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
      sendError(res, err.message || 'Erro ao listar eventos.', [], err.status || 500, err.code || 'DOMAIN_EVENTS_LIST_ERROR');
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
      sendError(res, err.message || 'Erro ao carregar evento.', [], 500, err.code || 'DOMAIN_EVENT_DETAIL_ERROR');
    }
  }

  static async getByAggregate(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const { aggregateType, aggregateId } = req.params;
      const events = await DomainEventService.findEventsByAggregate(aggregateType, Number(aggregateId), buId);
      sendSuccess(res, events, 'Eventos da entidade carregados.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao buscar eventos.', [], 500, err.code || 'DOMAIN_EVENTS_AGGREGATE_ERROR');
    }
  }
}
