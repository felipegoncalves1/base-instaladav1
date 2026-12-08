import type { Knex } from 'knex';
import db from '../config/db';
import { getRequestContext } from '../utils/requestContext';
import { sanitizePayload } from '../utils/sensitiveData';

export interface AuditData {
  actorUserId?: number | null;
  targetUserId?: number | null;
  businessUnitId?: number | null;
  action: string;
  entity: string;
  recordId?: number | null;
  result: 'SUCCESS' | 'ERROR';
  ipAddress?: string | null;
  userAgent?: string | null;
  oldValues?: unknown;
  newValues?: unknown;
}

export class AuditService {
  public static normalizeIp(ip: string | null | undefined): string {
    if (!ip) return '127.0.0.1';
    let clean = ip.trim();
    if (clean.startsWith('::ffff:')) {
      clean = clean.substring(7);
    }
    const lower = clean.toLowerCase();
    if (lower === '::1' || lower === '1' || lower === 'localhost' || lower === 'na' || lower === '') {
      return '127.0.0.1';
    }
    return clean;
  }

  /**
   * Linha de audit_logs: valores com a máscara de dados sensíveis (sanitizePayload),
   * BU e request_id/correlation_id do contexto da requisição.
   */
  public static buildRow(data: AuditData): Record<string, unknown> {
    const requestContext = getRequestContext();
    const maskedOld = sanitizePayload(data.oldValues);
    const maskedNew = sanitizePayload(data.newValues);

    return {
      actor_user_id: data.actorUserId || null,
      target_user_id: data.targetUserId || null,
      business_unit_id: data.businessUnitId ?? requestContext?.businessUnitId ?? null,
      action: data.action,
      entity: data.entity,
      record_id: data.recordId || null,
      result: data.result,
      ip_address: AuditService.normalizeIp(data.ipAddress || requestContext?.ipAddress),
      user_agent: data.userAgent ?? requestContext?.userAgent ?? null,
      request_id: requestContext?.requestId ?? null,
      correlation_id: requestContext?.correlationId ?? null,
      old_values: maskedOld ? JSON.stringify(maskedOld) : null,
      new_values: maskedNew ? JSON.stringify(maskedNew) : null,
    };
  }

  /** Grava a trilha; falha só vai para o log do servidor (não interrompe a operação). */
  public static async log(data: AuditData): Promise<void> {
    try {
      await db('audit_logs').insert(AuditService.buildRow(data));
    } catch (err) {
      console.error('[AuditService Error] Failed to write audit log:', err);
    }
  }

  /**
   * Grava a trilha com a transação informada (mesma linha do `log`) e repassa a
   * falha: dentro da transação, falhar a trilha desfaz a operação, como faziam
   * as gravações diretas em audit_logs que este método substitui.
   */
  public static async logWith(query: Knex | Knex.Transaction, data: AuditData): Promise<void> {
    await query('audit_logs').insert(AuditService.buildRow(data));
  }
}
