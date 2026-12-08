import db from '../config/db';
import { AuditService } from './AuditService';
import type { EffectivePermission } from './UserService';

export interface FavoritePayload {
  type: 'MENU' | 'ACTION' | 'FILTER';
  key: string;
  label: string;
  route: string;
  moduleName: string | null;
  icon?: string | null;
  sortOrder?: number;
}

export interface UserFavorite {
  id: number;
  type: string;
  key: string;
  label: string;
  route: string;
  icon: string | null;
  module_name: string | null;
  sort_order: number;
}

const FAVORITE_TYPES = ['MENU', 'ACTION', 'FILTER'] as const;
const FAVORITE_MAX_LENGTH: Array<[keyof FavoritePayload, string, number]> = [
  ['key', 'key', 100], ['label', 'label', 200], ['route', 'route', 500],
  ['icon', 'icon', 100], ['moduleName', 'moduleName', 100],
];

/**
 * Tipo fora da lista ou texto acima do tamanho da coluna caía no erro do banco (500).
 * Agora responde 400 no campo.
 */
export function validateFavoritePayload(payload: FavoritePayload): void {
  if (!FAVORITE_TYPES.includes(payload.type as any)) {
    throw Object.assign(new Error(`Tipo de favorito inválido. Use: ${FAVORITE_TYPES.join(', ')}.`), { status: 400, field: 'type' });
  }
  for (const [prop, field, max] of FAVORITE_MAX_LENGTH) {
    const value = payload[prop];
    if (value !== null && value !== undefined && typeof value !== 'string') {
      throw Object.assign(new Error(`${field} deve ser texto.`), { status: 400, field });
    }
    if (typeof value === 'string' && value.length > max) {
      throw Object.assign(new Error(`${field} deve ter no máximo ${max} caracteres.`), { status: 400, field });
    }
  }
  if (payload.sortOrder !== undefined && !Number.isInteger(payload.sortOrder)) {
    throw Object.assign(new Error('sortOrder deve ser um número inteiro.'), { status: 400, field: 'sortOrder' });
  }
}

export class FavoritesService {

  // Check if user has can_read for the given module in their current permissions
  private static hasReadPermission(permissions: EffectivePermission[], moduleName: string | null): boolean {
    if (!moduleName) return true; // no module restriction
    return permissions.some(p => p.module_name === moduleName && p.can_read);
  }

  public static async list(userId: number, permissions: EffectivePermission[]): Promise<UserFavorite[]> {
    const rows = await db('user_favorites')
      .where({ user_id: userId, is_active: true })
      .whereNull('deleted_at')
      .orderBy('sort_order', 'asc')
      .orderBy('created_at', 'asc')
      .select('id', 'type', 'key', 'label', 'route', 'icon', 'module_name', 'sort_order');

    // Filter out favorites where user no longer has read permission
    return rows.filter((r: any) => this.hasReadPermission(permissions, r.module_name));
  }

  public static async toggle(
    userId: number,
    payload: FavoritePayload,
    permissions: EffectivePermission[],
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<{ added: boolean; favorite: UserFavorite | null }> {
    validateFavoritePayload(payload);

    // Validate permission before adding
    if (!this.hasReadPermission(permissions, payload.moduleName)) {
      const err: any = new Error(`Permissão negada para favoritar o módulo "${payload.moduleName}".`);
      err.status = 403;
      throw err;
    }

    // Check if already active
    const existing = await db('user_favorites')
      .where({ user_id: userId, type: payload.type, key: payload.key, is_active: true })
      .whereNull('deleted_at')
      .first();

    if (existing) {
      // Remove (soft delete)
      const now = new Date();
      await db('user_favorites').where({ id: existing.id }).update({ deleted_at: now, is_active: false });

      await AuditService.log({
        actorUserId: actorId,
        action: 'favorito_removido',
        entity: 'user_favorites',
        recordId: existing.id,
        result: 'SUCCESS',
        ipAddress: ip,
        userAgent: ua,
        oldValues: { type: payload.type, key: payload.key, label: existing.label },
      });

      return { added: false, favorite: null };
    }

    // Add new favorite
    const [id] = await db('user_favorites').insert({
      user_id: userId,
      type: payload.type,
      key: payload.key,
      label: payload.label,
      route: payload.route,
      icon: payload.icon ?? null,
      module_name: payload.moduleName,
      sort_order: payload.sortOrder ?? 0,
      is_active: true,
    });

    await AuditService.log({
      actorUserId: actorId,
      action: 'favorito_adicionado',
      entity: 'user_favorites',
      recordId: id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      newValues: { type: payload.type, key: payload.key, label: payload.label, route: payload.route },
    });

    const created = await db('user_favorites').where({ id }).select('id', 'type', 'key', 'label', 'route', 'icon', 'module_name', 'sort_order').first();
    return { added: true, favorite: created };
  }

  public static async remove(
    userId: number,
    favoriteId: number,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const row = await db('user_favorites').where({ id: favoriteId, user_id: userId, is_active: true }).whereNull('deleted_at').first();
    if (!row) {
      const err: any = new Error('Favorito não encontrado.');
      err.status = 404;
      throw err;
    }

    await db('user_favorites').where({ id: favoriteId }).update({ deleted_at: new Date(), is_active: false });

    await AuditService.log({
      actorUserId: actorId,
      action: 'favorito_removido',
      entity: 'user_favorites',
      recordId: favoriteId,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      oldValues: { key: row.key, label: row.label },
    });
  }
}
