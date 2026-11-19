import db from '../config/db';
import { AuditService } from './AuditService';
import { OperationalScopeService, type OperationalAccessMode } from './OperationalScopeService';

export interface UserBusinessUnitAssignment {
  business_unit_id: number;
  business_unit_name: string;
  business_unit_code: string;
  role_id: number;
  role_name: string;
}

export interface EffectivePermission {
  module_name: string;
  description: string | null;
  can_create: boolean;
  can_read: boolean;
  can_update: boolean;
  can_delete: boolean;
}

export interface UserDetailsContext {
  id: number;
  name: string;
  email: string;
  login: string;
  auth_type: string;
  status: string;
  department: string | null;
  position: string | null;
  created_at: Date;
  updated_at: Date;
  businessUnits: UserBusinessUnitAssignment[];
  activeBusinessUnit: UserBusinessUnitAssignment | null;
  activeBusinessUnitId: number | null;
  role: { id: number; name: string } | null;
  permissions: EffectivePermission[];
  projects: any[];
  accessMode: OperationalAccessMode | null;
  allowedProjectIds: number[];
  requiresBusinessUnitSelection: boolean;
  selectionMode: 'automatic' | 'manual' | null;
}

export class UserService {
  // AD is used only for authentication; name/email/login come from AD and are immutable.
  // department and position are user-managed and can be edited regardless of auth_type.
  private static readonly IMMUTABLE_AD_FIELDS = ['name', 'email', 'login'];

  private static sanitizeText(value: any): string | null {
    if (value === undefined || value === null) return null;
    const normalized = String(value).trim();
    return normalized.length > 0 ? normalized : null;
  }

  private static async getActiveUserById(userId: number) {
    return db('users').where({ id: userId, deleted_at: null }).first();
  }

  private static async getUserAssignments(userId: number): Promise<UserBusinessUnitAssignment[]> {
    return db('user_business_units as ubu')
      .join('business_units as bu', 'ubu.business_unit_id', 'bu.id')
      .join('roles as r', 'ubu.role_id', 'r.id')
      .where('ubu.user_id', userId)
      .andWhere('ubu.deleted_at', null)
      .andWhere('bu.deleted_at', null)
      .andWhere('r.deleted_at', null)
      .orderBy('bu.name', 'asc')
      .select(
        'bu.id as business_unit_id',
        'bu.name as business_unit_name',
        'bu.code as business_unit_code',
        'r.id as role_id',
        'r.name as role_name'
      );
  }

  private static async getRolePermissions(roleId: number): Promise<EffectivePermission[]> {
    const permissions = await db('permissions as p')
      .leftJoin('role_permissions as rp', function () {
        this.on('rp.permission_id', '=', 'p.id').andOn('rp.role_id', '=', db.raw('?', [roleId]));
      })
      .where('p.deleted_at', null)
      .select(
        'p.module_name',
        'p.description',
        'rp.can_create',
        'rp.can_read',
        'rp.can_update',
        'rp.can_delete'
      )
      .orderBy('p.module_name', 'asc');

    return permissions.map((permission) => ({
      module_name: permission.module_name,
      description: permission.description || null,
      can_create: !!permission.can_create,
      can_read: !!permission.can_read,
      can_update: !!permission.can_update,
      can_delete: !!permission.can_delete
    }));
  }

  private static resolveActiveBusinessUnit(
    assignments: UserBusinessUnitAssignment[],
    preferredBusinessUnitId?: number | null
  ): { activeBusinessUnit: UserBusinessUnitAssignment | null; selectionMode: 'automatic' | 'manual' | null } {
    if (assignments.length === 0) {
      return { activeBusinessUnit: null, selectionMode: null };
    }

    if (preferredBusinessUnitId) {
      const selected = assignments.find((assignment) => assignment.business_unit_id === preferredBusinessUnitId) || null;
      return {
        activeBusinessUnit: selected,
        selectionMode: selected ? 'manual' : null
      };
    }

    if (assignments.length === 1) {
      return {
        activeBusinessUnit: assignments[0],
        selectionMode: 'automatic'
      };
    }

    return { activeBusinessUnit: null, selectionMode: null };
  }

  public static async getUserDetails(userId: number, preferredBusinessUnitId?: number | null): Promise<UserDetailsContext> {
    const user = await this.getActiveUserById(userId);

    if (!user) {
      throw new Error('Usuário não encontrado.');
    }

    const assignments = await this.getUserAssignments(userId);
    const { activeBusinessUnit, selectionMode } = this.resolveActiveBusinessUnit(assignments, preferredBusinessUnitId);
    const operationalScope = activeBusinessUnit
      ? await OperationalScopeService.getUserOperationalScope(userId, activeBusinessUnit.business_unit_id)
      : null;
    const permissions = operationalScope
      ? operationalScope.permissions
      : activeBusinessUnit
        ? await this.getRolePermissions(activeBusinessUnit.role_id)
        : [];

    return {
      id: user.id,
      name: user.name,
      email: user.email,
      login: user.login,
      auth_type: user.auth_type,
      status: user.status,
      department: user.department || null,
      position: user.position || null,
      created_at: user.created_at,
      updated_at: user.updated_at,
      businessUnits: assignments,
      activeBusinessUnit,
      activeBusinessUnitId: activeBusinessUnit ? activeBusinessUnit.business_unit_id : null,
      role: activeBusinessUnit
        ? {
            id: activeBusinessUnit.role_id,
            name: activeBusinessUnit.role_name
          }
        : null,
      permissions,
      projects: [],
      accessMode: operationalScope ? operationalScope.accessMode : null,
      allowedProjectIds: operationalScope ? operationalScope.allowedProjectIds : [],
      requiresBusinessUnitSelection: assignments.length > 1 && !activeBusinessUnit,
      selectionMode
    };
  }

  public static async selectActiveBusinessUnit(
    userId: number,
    businessUnitId: number,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<UserDetailsContext> {
    const user = await this.getActiveUserById(userId);
    if (!user) {
      throw new Error('Usuário não encontrado.');
    }

    const businessUnit = await db('business_units').where({ id: businessUnitId, deleted_at: null }).first();

    if (!businessUnit) {
      await AuditService.log({
        actorUserId: actorId,
        targetUserId: userId,
        action: 'business_unit_ativa_selecao_negada',
        entity: 'business_units',
        recordId: businessUnitId,
        result: 'ERROR',
        ipAddress: ip,
        userAgent: ua,
        oldValues: { reason: 'Business Unit não encontrada ou inativa.' }
      });

      const error: any = new Error('Business Unit não encontrada ou inativa.');
      error.code = 'BUSINESS_UNIT_NOT_FOUND';
      throw error;
    }

    const assignments = await this.getUserAssignments(userId);
    const selectedAssignment = assignments.find((assignment) => assignment.business_unit_id === businessUnitId);

    if (!selectedAssignment) {
      await AuditService.log({
        actorUserId: actorId,
        targetUserId: userId,
        action: 'business_unit_ativa_selecao_negada',
        entity: 'business_units',
        recordId: businessUnitId,
        result: 'ERROR',
        ipAddress: ip,
        userAgent: ua,
        oldValues: { reason: 'Usuário sem vínculo ativo com a Business Unit.' }
      });

      const error: any = new Error('Acesso não autorizado para esta Business Unit.');
      error.code = 'BUSINESS_UNIT_NOT_AUTHORIZED';
      throw error;
    }

    await AuditService.log({
      actorUserId: actorId,
      targetUserId: userId,
      action: 'business_unit_ativa_selecionada',
      entity: 'business_units',
      recordId: businessUnitId,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      newValues: {
        business_unit_id: selectedAssignment.business_unit_id,
        role_id: selectedAssignment.role_id
      }
    });

    return this.getUserDetails(userId, businessUnitId);
  }

  public static async listUsers(filters: { status?: string; query?: string; page?: number; limit?: number }) {
    const page = filters.page || 1;
    const limit = filters.limit || 10;
    const offset = (page - 1) * limit;

    const query = db('users').where({ deleted_at: null });

    if (filters.status) {
      query.where('status', filters.status);
    }

    if (filters.query) {
      query.andWhere((builder) => {
        builder.where('name', 'like', `%${filters.query}%`)
          .orWhere('email', 'like', `%${filters.query}%`)
          .orWhere('login', 'like', `%${filters.query}%`);
      });
    }

    const totalRes = await query.clone().count('* as count').first();
    const total = totalRes ? Number(totalRes.count) : 0;

    const users = await query
      .select('id', 'name', 'email', 'login', 'auth_type', 'status', 'department', 'position', 'created_at')
      .limit(limit)
      .offset(offset);

    return {
      data: users,
      total,
      page,
      limit
    };
  }

  public static async updateProfile(
    userId: number,
    payload: {
      name?: string;
      email?: string;
      login?: string;
      department?: string | null;
      position?: string | null;
    },
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const user = await this.getActiveUserById(userId);
    if (!user) {
      throw new Error('Usuário não encontrado.');
    }

    if (user.auth_type === 'ad') {
      const forbidden = UserService.IMMUTABLE_AD_FIELDS.filter((field) => Object.prototype.hasOwnProperty.call(payload, field));
      if (forbidden.length > 0) {
        throw new Error('Usuários AD permitem apenas alterações de vínculos e permissões.');
      }
      return;
    }

    const updatePayload: Record<string, any> = {};

    if (Object.prototype.hasOwnProperty.call(payload, 'name')) {
      const value = this.sanitizeText(payload.name);
      if (!value) {
        throw new Error('Nome é obrigatório para usuários manuais.');
      }
      updatePayload.name = value;
    }

    if (Object.prototype.hasOwnProperty.call(payload, 'email')) {
      const value = this.sanitizeText(payload.email);
      if (!value) {
        throw new Error('E-mail é obrigatório para usuários manuais.');
      }
      const conflict = await db('users')
        .where({ deleted_at: null, email: value })
        .andWhereNot({ id: userId })
        .first();
      if (conflict) {
        throw new Error('E-mail já está em uso por outro usuário.');
      }
      updatePayload.email = value;
    }

    if (Object.prototype.hasOwnProperty.call(payload, 'login')) {
      const value = this.sanitizeText(payload.login);
      if (!value) {
        throw new Error('Login é obrigatório para usuários manuais.');
      }
      const conflict = await db('users')
        .where({ deleted_at: null, login: value })
        .andWhereNot({ id: userId })
        .first();
      if (conflict) {
        throw new Error('Login já está em uso por outro usuário.');
      }
      updatePayload.login = value;
    }

    if (Object.prototype.hasOwnProperty.call(payload, 'department')) {
      updatePayload.department = this.sanitizeText(payload.department);
    }

    if (Object.prototype.hasOwnProperty.call(payload, 'position')) {
      updatePayload.position = this.sanitizeText(payload.position);
    }

    if (Object.keys(updatePayload).length === 0) {
      return;
    }

    await db('users').where({ id: userId }).update(updatePayload);

    await db('audit_logs').insert({
      actor_user_id: actorId,
      target_user_id: userId,
      action: 'edicao_usuario_manual',
      entity: 'users',
      record_id: userId,
      result: 'SUCCESS',
      ip_address: AuditService.normalizeIp(ip),
      user_agent: ua || null,
      old_values: JSON.stringify({
        name: user.name,
        email: user.email,
        login: user.login,
        department: user.department || null,
        position: user.position || null
      }),
      new_values: JSON.stringify(updatePayload)
    });
  }

  public static async updateStatus(userId: number, newStatus: string, actorId: number, ip?: string, ua?: string): Promise<void> {
    const user = await this.getActiveUserById(userId);
    if (!user) {
      throw new Error('Usuário não encontrado.');
    }

    const oldStatus = user.status;
    await db('users').where({ id: userId }).update({ status: newStatus });

    if (newStatus === 'BLOQUEADO' || newStatus === 'INATIVO') {
      await db('refresh_tokens').where({ user_id: userId }).del();
    }

    await db('audit_logs').insert({
      actor_user_id: actorId,
      target_user_id: userId,
      action: 'bloqueio_inativacao',
      entity: 'users',
      record_id: userId,
      result: 'SUCCESS',
      ip_address: AuditService.normalizeIp(ip),
      user_agent: ua || null,
      old_values: JSON.stringify({ status: oldStatus }),
      new_values: JSON.stringify({ status: newStatus })
    });
  }

  public static async assignBusinessUnits(
    userId: number,
    buId: number,
    roleId: number,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const user = await this.getActiveUserById(userId);
    if (!user) {
      throw new Error('Usuário não encontrado.');
    }

    await db.transaction(async (trx) => {
      const existing = await trx('user_business_units')
        .where({ user_id: userId, business_unit_id: buId, deleted_at: null })
        .first();

      if (existing) {
        const oldRoleId = existing.role_id;
        await trx('user_business_units')
          .where({ id: existing.id })
          .update({ role_id: roleId });

        await trx('audit_logs').insert({
          actor_user_id: actorId,
          target_user_id: userId,
          action: 'alteracao_papel_permissao',
          entity: 'user_business_units',
          record_id: existing.id,
          result: 'SUCCESS',
          ip_address: AuditService.normalizeIp(ip),
          user_agent: ua || null,
          old_values: JSON.stringify({ role_id: oldRoleId }),
          new_values: JSON.stringify({ role_id: roleId })
        });
      } else {
        const [id] = await trx('user_business_units').insert({
          user_id: userId,
          business_unit_id: buId,
          role_id: roleId
        });

        await trx('audit_logs').insert({
          actor_user_id: actorId,
          target_user_id: userId,
          action: 'alteracao_business_unit_autorizada',
          entity: 'user_business_units',
          record_id: id,
          result: 'SUCCESS',
          ip_address: AuditService.normalizeIp(ip),
          user_agent: ua || null,
          new_values: JSON.stringify({ business_unit_id: buId, role_id: roleId })
        });
      }

      // Any BU/role access change goes back to pending for approval workflow.
      if (user.status !== 'PENDENTE') {
        await trx('users').where({ id: userId }).update({ status: 'PENDENTE' });
        await trx('refresh_tokens').where({ user_id: userId }).del();

        await trx('audit_logs').insert({
          actor_user_id: actorId,
          target_user_id: userId,
          action: 'usuario_retorno_pendente_pos_vinculo',
          entity: 'users',
          record_id: userId,
          result: 'SUCCESS',
          ip_address: AuditService.normalizeIp(ip),
          user_agent: ua || null,
          old_values: JSON.stringify({ status: user.status }),
          new_values: JSON.stringify({ status: 'PENDENTE' })
        });
      }
    });
  }

  public static async softDelete(userId: number, actorId: number, ip?: string, ua?: string): Promise<void> {
    const user = await this.getActiveUserById(userId);
    if (!user) {
      throw new Error('Usuário não encontrado.');
    }

    if (user.login === 'master' || user.id === actorId) {
      throw new Error('Este usuário não pode ser excluído.');
    }

    const now = new Date();
    await db.transaction(async (trx) => {
      await trx('users').where({ id: userId }).update({
        status: 'INATIVO',
        deleted_at: now
      });

      await trx('user_business_units')
        .where({ user_id: userId, deleted_at: null })
        .update({ deleted_at: now });

      await trx('refresh_tokens').where({ user_id: userId }).del();

      await trx('audit_logs').insert({
        actor_user_id: actorId,
        target_user_id: userId,
        action: 'exclusao_usuario',
        entity: 'users',
        record_id: userId,
        result: 'SUCCESS',
        ip_address: AuditService.normalizeIp(ip),
        user_agent: ua || null,
        old_values: JSON.stringify({
          name: user.name,
          email: user.email,
          login: user.login,
          auth_type: user.auth_type,
          status: user.status
        }),
        new_values: JSON.stringify({ deleted_at: now.toISOString(), status: 'INATIVO' })
      });
    });
  }
}
