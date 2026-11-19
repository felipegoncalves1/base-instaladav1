// ─── Primitive enums ──────────────────────────────────────────────────────────

export type ActorType   = 'USER' | 'SYSTEM' | 'INTEGRATION' | 'JOB';
export type EventSource = 'WEB_APP' | 'API' | 'SYSTEM_JOB' | 'IMPORT' | 'INTEGRATION';
export type EventStatus = 'RECORDED' | 'PROCESSED' | 'IGNORED' | 'ERROR';
export type Environment = 'development' | 'homologation' | 'production';
export type EventOrigin = 'api' | 'ui' | 'integration' | 'job';

// ─── Canonical envelope sub-types ─────────────────────────────────────────────

export interface DomainEventBusinessUnit {
  id: number;
  codigo: string | null;
  nome: string | null;
}

export interface DomainEventAggregate {
  type: string;
  id: number | null;
}

export interface DomainEventTriggeredBy {
  type: 'user' | 'system' | 'integration' | 'job';
  id: number | null;
  name: string | null;
}

export interface DomainEventMetadata {
  environment: Environment;
  origin: EventOrigin;
  requestId?: string;
  ip?: string;
  userAgent?: string;
  [key: string]: unknown;
}

// ─── Canonical event envelope ─────────────────────────────────────────────────
//
// This is the authoritative payload format persisted in payload_json and
// consumed by the Webhook Dispatcher and Middleware in future lots.
//
// Rules:
//   - Never store passwords, tokens, secrets or credentials inside data/metadata.
//   - Events are immutable after recording; do not update payload_json.
//   - schemaVersion must be bumped for incompatible changes.

export interface DomainEventEnvelope {
  eventId: string;           // UUID, globally unique
  eventType: string;         // e.g. "ciclo.status_alterado"
  schemaVersion: string;     // e.g. "1.0"
  occurredAt: string;        // ISO 8601 UTC
  sourceSystem: 'BASE_INSTALADA';
  businessUnit: DomainEventBusinessUnit | null;
  aggregate: DomainEventAggregate;
  correlationId: string | null;
  causationId: string | null;
  triggeredBy: DomainEventTriggeredBy;
  data: Record<string, unknown>;
  metadata: DomainEventMetadata;
}

// ─── Input params (passed by callers of DomainEventService.recordEvent) ───────

export interface RecordEventParams {
  eventType: string;
  schemaVersion?: string;
  aggregateType: string;
  aggregateId?: number | null;
  businessUnitId?: number | null;
  businessUnit?: DomainEventBusinessUnit | null;
  clienteId?: number | null;
  projetoId?: number | null;
  contratoId?: number | null;
  ativoId?: number | null;
  cicloId?: number | null;
  localidadeId?: number | null;
  actorUserId?: number | null;
  actorName?: string | null;
  actorType?: ActorType;
  source?: EventSource;
  correlationId?: string | null;
  causationId?: string | null;
  payload?: Record<string, any>;
  metadata?: Record<string, any>;
  occurredAt?: Date;
}

// ─── DB row (domain_events table) ─────────────────────────────────────────────

export interface DomainEvent {
  id: number;
  event_id: string;
  event_type: string;
  schema_version: string;
  aggregate_type: string;
  aggregate_id: number | null;
  business_unit_id: number | null;
  cliente_id: number | null;
  projeto_id: number | null;
  contrato_id: number | null;
  ativo_id: number | null;
  ciclo_id: number | null;
  localidade_id: number | null;
  actor_user_id: number | null;
  actor_type: ActorType;
  source: EventSource;
  correlation_id: string | null;
  causation_id: string | null;
  payload_json: string;
  metadata_json: string;
  occurred_at: Date;
  created_at: Date;
  processed_at: Date | null;
  status: EventStatus;
  error_message: string | null;
}

// ─── List/filter params ───────────────────────────────────────────────────────

export interface ListEventsParams {
  page?: number;
  pageSize?: number;
  eventType?: string;
  aggregateType?: string;
  aggregateId?: number;
  businessUnitId?: number;
  clienteId?: number;
  projetoId?: number;
  contratoId?: number;
  ativoId?: number;
  cicloId?: number;
  localidadeId?: number;
  actorUserId?: number;
  source?: string;
  status?: string;
  occurredAtFrom?: string;
  occurredAtTo?: string;
}

// ─── Catalog entry ────────────────────────────────────────────────────────────

export interface DomainEventCatalogEntry {
  eventType: string;
  description: string;
  aggregateType: string;
  schemaVersion: string;
  requiresBusinessUnit: boolean;
  origins: EventOrigin[];
  dataExample: Record<string, unknown>;
}
