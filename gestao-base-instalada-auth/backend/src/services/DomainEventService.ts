import { randomUUID } from 'crypto';
import type { Knex } from 'knex';
import db from '../config/db';
import { env } from '../config/env';
import { getRequestContext } from '../utils/requestContext';
import { sanitizePayload } from '../utils/sensitiveData';
import { getDomainEventCatalogEntry } from './DomainEventCatalog';

export type {
  ActorType,
  EventSource,
  EventStatus,
  Environment,
  EventOrigin,
  DomainEventBusinessUnit,
  DomainEventAggregate,
  DomainEventTriggeredBy,
  DomainEventMetadata,
  DomainEventEnvelope,
  RecordEventParams,
  DomainEvent,
  ListEventsParams,
  DomainEventCatalogEntry,
} from '../types/domain-events.types';

import type {
  DomainEventEnvelope,
  DomainEventMetadata,
  DomainEventTriggeredBy,
  RecordEventParams,
  DomainEvent,
  ListEventsParams,
  DomainEventCatalogEntry,
  Environment,
  EventOrigin,
  EventSource,
  EventStatus,
} from '../types/domain-events.types';

const isStrictMode = (): boolean => String(process.env.DOMAIN_EVENTS_STRICT_MODE || '').toLowerCase() === 'true';

const SOURCE_TO_ORIGIN: Record<EventSource, EventOrigin> = {
  WEB_APP: 'ui',
  API: 'api',
  SYSTEM_JOB: 'job',
  IMPORT: 'integration',
  INTEGRATION: 'integration',
};

export class DomainEventService {
  static maskSensitiveData(obj: Record<string, unknown>): Record<string, unknown> {
    return sanitizePayload(obj);
  }

  static buildEventPayload(params: RecordEventParams, eventId: string): DomainEventEnvelope {
    const requestContext = getRequestContext();
    const environment: Environment =
      env.app.env === 'production' ? 'production' :
      env.app.env === 'homologation' ? 'homologation' : 'development';

    const actorTypeLower = (params.actorType ?? 'USER').toLowerCase() as DomainEventTriggeredBy['type'];
    const origin: EventOrigin = SOURCE_TO_ORIGIN[params.source ?? 'WEB_APP'] ?? 'ui';

    const extraMeta = params.metadata ?? {};
    const metadata: DomainEventMetadata = {
      environment,
      origin,
      requestId: (extraMeta.requestId as string | undefined) ?? requestContext?.requestId,
      ip: (extraMeta.ip as string | undefined) ?? requestContext?.ipAddress,
      userAgent: (extraMeta.userAgent as string | undefined) ?? requestContext?.userAgent ?? undefined,
      ...extraMeta,
    };

    return {
      eventId,
      eventType: params.eventType,
      schemaVersion: params.schemaVersion ?? '1.0',
      occurredAt: (params.occurredAt ?? new Date()).toISOString(),
      sourceSystem: 'BASE_INSTALADA',
      businessUnit: params.businessUnit
        ?? (params.businessUnitId ? { id: params.businessUnitId, codigo: null, nome: null } : null),
      aggregate: {
        type: params.aggregateType,
        id: params.aggregateId ?? null,
      },
      correlationId: params.correlationId ?? requestContext?.correlationId ?? null,
      causationId: params.causationId ?? null,
      triggeredBy: {
        type: actorTypeLower,
        id: params.actorUserId ?? null,
        name: params.actorName ?? null,
      },
      data: params.payload ?? {},
      metadata,
    };
  }

  static validateEvent(eventType: string): { known: boolean; entry: DomainEventCatalogEntry | null } {
    const entry = getDomainEventCatalogEntry(eventType);
    return { known: entry !== null, entry };
  }

  /**
   * Grava o evento (falha só vai para o log do servidor). `trx`: grava pela transação
   * informada — o evento só aparece para o despachante de webhooks se a operação for
   * confirmada; desfeita a transação, o evento some junto.
   */
  static async recordEvent(params: RecordEventParams, trx?: Knex | Knex.Transaction): Promise<string | null> {
    const eventId = randomUUID();
    const requestContext = getRequestContext();
    const query = trx ?? db;

    try {
      const strict = isStrictMode();
      const { known, entry } = DomainEventService.validateEvent(params.eventType);

      if (!known) {
        if (strict) {
          console.error('[DomainEventService] STRICT: refusing unknown eventType:', params.eventType);
          return null;
        }
        console.warn('[DomainEventService] Unknown eventType (not in catalog):', params.eventType);
      }

      if (entry?.requiresBusinessUnit && !params.businessUnitId && !params.businessUnit) {
        if (strict) {
          console.error('[DomainEventService] STRICT: businessUnitId required for:', params.eventType);
          return null;
        }
        console.warn('[DomainEventService] Missing businessUnitId for operational event:', params.eventType);
      }

      // Resolve businessUnit.codigo/nome and triggeredBy.name once here, so every
      // call site gets them for free instead of having to pass them by hand.
      let resolvedParams = params;
      if (!params.businessUnit && params.businessUnitId) {
        const bu = await query('business_units').where({ id: params.businessUnitId }).select('code', 'name').first();
        if (bu) {
          resolvedParams = { ...resolvedParams, businessUnit: { id: params.businessUnitId, codigo: bu.code, nome: bu.name } };
        }
      }
      if (!params.actorName && params.actorUserId) {
        const user = await query('users').where({ id: params.actorUserId }).select('name').first();
        if (user) {
          resolvedParams = { ...resolvedParams, actorName: user.name };
        }
      }

      const envelope = DomainEventService.buildEventPayload(resolvedParams, eventId);
      const maskedEnvelope: DomainEventEnvelope = {
        ...envelope,
        data: DomainEventService.maskSensitiveData(envelope.data as Record<string, unknown>),
        metadata: DomainEventService.maskSensitiveData(
          envelope.metadata as unknown as Record<string, unknown>,
        ) as typeof envelope.metadata,
      };

      const row = {
        event_id: eventId,
        event_type: params.eventType,
        schema_version: params.schemaVersion ?? '1.0',
        aggregate_type: params.aggregateType,
        aggregate_id: params.aggregateId ?? null,
        business_unit_id: params.businessUnitId ?? requestContext?.businessUnitId ?? null,
        cliente_id: params.clienteId ?? null,
        projeto_id: params.projetoId ?? null,
        contrato_id: params.contratoId ?? null,
        ativo_id: params.ativoId ?? null,
        ciclo_id: params.cicloId ?? null,
        localidade_id: params.localidadeId ?? null,
        actor_user_id: params.actorUserId ?? requestContext?.userId ?? null,
        actor_type: params.actorType ?? 'USER',
        source: params.source ?? 'WEB_APP',
        correlation_id: params.correlationId ?? requestContext?.correlationId ?? null,
        causation_id: params.causationId ?? null,
        payload_json: JSON.stringify(maskedEnvelope),
        metadata_json: JSON.stringify(maskedEnvelope.metadata),
        occurred_at: params.occurredAt ?? new Date(),
        status: 'RECORDED' as EventStatus,
      };

      await query('domain_events').insert(row);
      return eventId;
    } catch (err: any) {
      console.error('[DomainEventService] Failed to record event:', params.eventType, err?.message);
      return null;
    }
  }

  static async listEvents(allowedProjectIds: number[] | null, params: ListEventsParams) {
    const page = params.page && params.page > 0 ? params.page : 1;
    const pageSize = params.pageSize && params.pageSize > 0 ? Math.min(params.pageSize, 100) : 20;
    const offset = (page - 1) * pageSize;

    let q = db('domain_events as de');

    if (allowedProjectIds !== null && allowedProjectIds.length === 0) {
      return { data: [], total: 0, page, pageSize };
    }
    if (allowedProjectIds !== null && allowedProjectIds.length > 0) {
      q = q.where((builder: any) => {
        builder.whereIn('de.projeto_id', allowedProjectIds).orWhereNull('de.projeto_id');
      });
    }

    if (params.businessUnitId) q = q.where('de.business_unit_id', params.businessUnitId);
    if (params.eventType) q = q.where('de.event_type', 'like', `%${params.eventType}%`);
    if (params.aggregateType) q = q.where('de.aggregate_type', params.aggregateType);
    if (params.aggregateId) q = q.where('de.aggregate_id', params.aggregateId);
    if (params.clienteId) q = q.where('de.cliente_id', params.clienteId);
    if (params.projetoId) q = q.where('de.projeto_id', params.projetoId);
    if (params.contratoId) q = q.where('de.contrato_id', params.contratoId);
    if (params.ativoId) q = q.where('de.ativo_id', params.ativoId);
    if (params.cicloId) q = q.where('de.ciclo_id', params.cicloId);
    if (params.localidadeId) q = q.where('de.localidade_id', params.localidadeId);
    if (params.actorUserId) q = q.where('de.actor_user_id', params.actorUserId);
    if (params.source) q = q.where('de.source', params.source);
    if (params.status) q = q.where('de.status', params.status);
    if (params.occurredAtFrom) q = q.where('de.occurred_at', '>=', params.occurredAtFrom);
    if (params.occurredAtTo) q = q.where('de.occurred_at', '<=', params.occurredAtTo);

    const totalRes = await q.clone().count('de.id as cnt').first() as any;
    const total = Number(totalRes?.cnt ?? 0);

    const data = await q
      .select(
        'de.id',
        'de.event_id',
        'de.event_type',
        'de.schema_version',
        'de.aggregate_type',
        'de.aggregate_id',
        'de.business_unit_id',
        'de.cliente_id',
        'de.projeto_id',
        'de.contrato_id',
        'de.ativo_id',
        'de.ciclo_id',
        'de.localidade_id',
        'de.actor_user_id',
        'de.actor_type',
        'de.source',
        'de.occurred_at',
        'de.status',
      )
      .orderBy('de.occurred_at', 'desc')
      .limit(pageSize)
      .offset(offset);

    return { data, total, page, pageSize };
  }

  static async getEventById(id: number): Promise<DomainEvent | null> {
    const row = await db('domain_events').where({ id }).first();
    return row ?? null;
  }

  static async findEventsByAggregate(
    aggregateType: string,
    aggregateId: number,
    businessUnitId?: number,
    allowedProjectIds: number[] | null = null,
  ): Promise<DomainEvent[]> {
    // Mesmo escopo por projeto da listagem (antes, acesso restrito via eventos de outros projetos da BU).
    if (allowedProjectIds !== null && allowedProjectIds.length === 0) return [];
    let q = db('domain_events')
      .where({ aggregate_type: aggregateType, aggregate_id: aggregateId })
      .orderBy('occurred_at', 'desc')
      .limit(500);
    if (businessUnitId) q = q.where('business_unit_id', businessUnitId);
    if (allowedProjectIds !== null) {
      q = q.where((builder: any) => {
        builder.whereIn('projeto_id', allowedProjectIds).orWhereNull('projeto_id');
      });
    }
    return q;
  }

  static async markProcessed(eventId: string): Promise<void> {
    await db('domain_events')
      .where({ event_id: eventId })
      .update({ status: 'PROCESSED', processed_at: new Date() });
  }

  static async markError(eventId: string, errorMessage: string): Promise<void> {
    await db('domain_events')
      .where({ event_id: eventId })
      .update({ status: 'ERROR', error_message: errorMessage.substring(0, 1000) });
  }
}
