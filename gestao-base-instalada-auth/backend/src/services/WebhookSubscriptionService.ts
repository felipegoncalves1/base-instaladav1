import db from '../config/db';
import { WebhookSecretCryptoService } from './WebhookSecretCryptoService';
import { assertSafeTargetUrl } from '../utils/ssrfGuard';
import { fieldError } from '../api/errors/AppError';
import { toStoredJson } from '../utils/storedJson';
import type {
  CreateSubscriptionParams,
  UpdateSubscriptionParams,
  ListSubscriptionsParams,
  WebhookSubscriptionPublic,
  WebhookSubscriptionRow,
} from '../types/webhook.types';

function toPublic(row: WebhookSubscriptionRow): WebhookSubscriptionPublic {
  const { secret_encrypted, ...rest } = row;
  return { ...rest, secret_masked: '****' };
}

export class WebhookSubscriptionService {
  // ── Create ───────────────────────────────────────────────────────────────────

  static async create(params: CreateSubscriptionParams): Promise<WebhookSubscriptionPublic> {
    await assertSafeTargetUrl(params.targetUrl);

    if (!params.secret || params.secret.trim() === '') {
      throw fieldError('secret', 'secret é obrigatório para criar uma webhook subscription');
    }

    const secretEncrypted = WebhookSecretCryptoService.encrypt(params.secret);

    const [id] = await db('webhook_subscriptions').insert({
      business_unit_id:     params.businessUnitId,
      name:                 params.name,
      description:          params.description ?? null,
      event_type:           params.eventType,
      status_filter:        params.statusFilter ?? null,
      filter_json:          toStoredJson(params.filterJson, 'filterJson'),
      target_url:           params.targetUrl,
      http_method:          params.httpMethod ?? 'POST',
      headers_json:         toStoredJson(params.headersJson, 'headersJson'),
      secret_encrypted:     secretEncrypted,
      signature_algorithm:  params.signatureAlgorithm ?? 'HMAC-SHA256',
      is_active:            params.isActive ?? true,
      timeout_ms:           params.timeoutMs ?? 10000,
      max_retries:          params.maxRetries ?? 5,
      retry_strategy_json:  toStoredJson(params.retryStrategyJson, 'retryStrategyJson'),
      created_by:           params.createdBy ?? null,
      updated_by:           params.createdBy ?? null,
    });

    const row = await db('webhook_subscriptions').where({ id }).first();
    return toPublic(row);
  }

  // ── List (paginated, no secret) ──────────────────────────────────────────────

  static async list(
    businessUnitId: number,
    params: ListSubscriptionsParams,
  ): Promise<{ data: WebhookSubscriptionPublic[]; total: number; page: number; pageSize: number }> {
    const page     = params.page     && params.page     > 0 ? params.page     : 1;
    const pageSize = params.pageSize && params.pageSize > 0 ? Math.min(params.pageSize, 100) : 20;
    const offset   = (page - 1) * pageSize;

    let q = db('webhook_subscriptions')
      .where({ business_unit_id: businessUnitId })
      .whereNull('deleted_at');

    if (params.isActive !== undefined) q = q.where({ is_active: params.isActive });
    if (params.eventType)             q = q.where('event_type', 'like', `%${params.eventType}%`);

    const totalRes = await q.clone().count('id as cnt').first() as any;
    const total = Number(totalRes?.cnt ?? 0);

    const rows: WebhookSubscriptionRow[] = await q
      .select('*')
      .orderBy('created_at', 'desc')
      .limit(pageSize)
      .offset(offset);

    return { data: rows.map(toPublic), total, page, pageSize };
  }

  // ── Get by ID (enforces BU isolation) ────────────────────────────────────────

  static async getById(
    id: number,
    businessUnitId: number,
  ): Promise<WebhookSubscriptionPublic | null> {
    const row: WebhookSubscriptionRow | undefined = await db('webhook_subscriptions')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();
    return row ? toPublic(row) : null;
  }

  // ── Update ───────────────────────────────────────────────────────────────────

  static async update(
    id: number,
    businessUnitId: number,
    params: UpdateSubscriptionParams,
  ): Promise<WebhookSubscriptionPublic | null> {
    const existing: WebhookSubscriptionRow | undefined = await db('webhook_subscriptions')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();

    if (!existing) return null;

    // Campo enviado é conferido mesmo vazio: antes `targetUrl: ""` (ou null) era gravado sem
    // conferência e cada entrega falhava depois; `name: null` virava erro do banco (500).
    if (params.name !== undefined && (typeof params.name !== 'string' || params.name.trim() === '')) {
      throw fieldError('name', 'name é obrigatório.');
    }
    if (params.targetUrl !== undefined) {
      if (typeof params.targetUrl !== 'string' || params.targetUrl.trim() === '') {
        throw fieldError('targetUrl', 'targetUrl é obrigatório.');
      }
      await assertSafeTargetUrl(params.targetUrl);
    }

    const updates: Record<string, unknown> = {};

    if (params.name         !== undefined) updates.name         = params.name;
    if (params.description  !== undefined) updates.description  = params.description;
    if (params.statusFilter !== undefined) updates.status_filter = params.statusFilter;
    if (params.filterJson   !== undefined) updates.filter_json  = toStoredJson(params.filterJson, 'filterJson');
    if (params.targetUrl    !== undefined) updates.target_url   = params.targetUrl;
    if (params.httpMethod   !== undefined) updates.http_method  = params.httpMethod;
    if (params.headersJson  !== undefined) updates.headers_json = toStoredJson(params.headersJson, 'headersJson');
    if (params.isActive     !== undefined) updates.is_active    = params.isActive;
    if (params.timeoutMs    !== undefined) updates.timeout_ms   = params.timeoutMs;
    if (params.maxRetries   !== undefined) updates.max_retries  = params.maxRetries;
    if (params.retryStrategyJson !== undefined) {
      updates.retry_strategy_json = toStoredJson(params.retryStrategyJson, 'retryStrategyJson');
    }
    if (params.secret && params.secret.trim() !== '') {
      updates.secret_encrypted = WebhookSecretCryptoService.encrypt(params.secret);
    }
    updates.updated_by = params.updatedBy ?? null;

    if (Object.keys(updates).length > 0) {
      await db('webhook_subscriptions').where({ id }).update(updates);
    }

    const row: WebhookSubscriptionRow = await db('webhook_subscriptions').where({ id }).first();
    return toPublic(row);
  }

  // ── Toggle active ─────────────────────────────────────────────────────────────

  static async toggle(
    id: number,
    businessUnitId: number,
    updatedBy?: number,
  ): Promise<WebhookSubscriptionPublic | null> {
    const existing: WebhookSubscriptionRow | undefined = await db('webhook_subscriptions')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();

    if (!existing) return null;

    await db('webhook_subscriptions')
      .where({ id })
      .update({ is_active: !existing.is_active, updated_by: updatedBy ?? null });

    const row: WebhookSubscriptionRow = await db('webhook_subscriptions').where({ id }).first();
    return toPublic(row);
  }

  // ── Soft delete ───────────────────────────────────────────────────────────────

  static async softDelete(
    id: number,
    businessUnitId: number,
    updatedBy?: number,
  ): Promise<boolean> {
    const existing: WebhookSubscriptionRow | undefined = await db('webhook_subscriptions')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();

    if (!existing) return false;

    await db('webhook_subscriptions')
      .where({ id })
      .update({ deleted_at: new Date(), is_active: false, updated_by: updatedBy ?? null });

    return true;
  }

  // ── Internal: resolve active subscriptions for dispatcher worker ─────────────
  // Returns full rows including secret_encrypted. NEVER expose to API layer.
  //
  // eventData (the canonical envelope's `data` object) is optional so existing
  // callers/tests that only care about event_type+BU matching keep working;
  // when provided, subscriptions with a status_filter/filter_json that doesn't
  // match the event are excluded.

  static async resolveForDispatch(
    eventType: string,
    businessUnitId: number,
    eventData?: Record<string, unknown> | null,
  ): Promise<WebhookSubscriptionRow[]> {
    const rows: WebhookSubscriptionRow[] = await db('webhook_subscriptions')
      .where({ event_type: eventType, business_unit_id: businessUnitId, is_active: true })
      .whereNull('deleted_at')
      .select('*');

    if (!eventData) return rows;

    return rows.filter((sub) => matchesStatusFilter(sub, eventData) && matchesFilterJson(sub, eventData));
  }
}

// ── Subscription filter matching (status_filter / filter_json) ────────────────
// status_filter is permissive when it can't be evaluated (event has no
// statusNovo/status field): it exists to narrow down status-carrying event
// types, not to silently starve delivery for event types that never had a
// status to begin with. filter_json is the opposite — it's an explicit,
// deliberate condition set by whoever configured the subscription, so a
// referenced field that's absent from the event is treated as a non-match.

function matchesStatusFilter(sub: WebhookSubscriptionRow, data: Record<string, unknown>): boolean {
  if (!sub.status_filter || !sub.status_filter.trim()) return true;

  const candidate = data.statusNovo ?? data.status;
  if (candidate === undefined || candidate === null) return true;

  const allowed = sub.status_filter.split(',').map((s) => s.trim()).filter(Boolean);
  if (allowed.length === 0) return true;

  return allowed.some((value) => value.toLowerCase() === String(candidate).toLowerCase());
}

function isPlainObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

/**
 * Condições do `filter_json`, ou nulo = sem filtro. Só um objeto JSON filtra: `null` (o texto
 * "null" fazia o `Object.entries(null)` lançar e o evento travava na fila), lista, número etc.
 * valem "sem filtro", como o filtro mal formado. Texto JSON que contém um objeto (a tela manda o
 * filtro como texto e ele é gravado com mais uma camada de aspas) é lido como esse objeto.
 */
export function parseFilterConditions(filterJson: string | null | undefined): Record<string, unknown> | null {
  if (!filterJson || !String(filterJson).trim()) return null;

  let parsed: unknown;
  try {
    parsed = JSON.parse(filterJson);
    if (typeof parsed === 'string' && parsed.trim()) parsed = JSON.parse(parsed);
  } catch {
    return null; // malformed filter — don't silently block delivery
  }

  return isPlainObject(parsed) ? parsed : null;
}

function matchesFilterJson(sub: WebhookSubscriptionRow, data: Record<string, unknown>): boolean {
  const conditions = parseFilterConditions(sub.filter_json);
  if (!conditions) return true;

  return Object.entries(conditions).every(([key, expected]) => {
    const actual = data[key];
    if (Array.isArray(expected)) return expected.some((v) => String(v) === String(actual));
    return String(actual) === String(expected);
  });
}
