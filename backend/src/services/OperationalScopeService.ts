import db from '../config/db';
import type { EffectivePermission } from './UserService';

export type OperationalAccessMode = 'GLOBAL_BU' | 'PROJECT_RESTRICTED';

export interface OperationalScope {
  userId: number;
  businessUnitId: number;
  roleId: number;
  isGlobalBuAccess: boolean;
  allowedProjectIds: number[];
  permissions: EffectivePermission[];
  accessMode: OperationalAccessMode;
}

export class OperationalScopeError extends Error {
  public readonly code: string;
  public readonly status: number;

  constructor(code: string, message: string, status = 400) {
    super(message);
    this.code = code;
    this.status = status;
  }
}

interface ActiveAssignment {
  role_id: number;
}

export class OperationalScopeService {
  private static async getActiveAssignment(userId: number, businessUnitId: number): Promise<ActiveAssignment | null> {
    const assignment = await db('user_business_units as ubu')
      .join('business_units as bu', 'ubu.business_unit_id', 'bu.id')
      .join('roles as r', 'ubu.role_id', 'r.id')
      .where('ubu.user_id', userId)
      .andWhere('ubu.business_unit_id', businessUnitId)
      .whereNull('ubu.deleted_at')
      .whereNull('bu.deleted_at')
      .whereNull('r.deleted_at')
      .select('ubu.role_id')
      .first();

    return assignment || null;
  }

  private static async getRolePermissions(roleId: number): Promise<EffectivePermission[]> {
    const permissions = await db('permissions as p')
      .leftJoin('role_permissions as rp', function joinRolePermissions() {
        this.on('rp.permission_id', '=', 'p.id')
          .andOn('rp.role_id', '=', db.raw('?', [roleId]))
          .andOn(db.raw('rp.deleted_at IS NULL'));
      })
      .whereNull('p.deleted_at')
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

  private static async getGlobalBuAccess(userId: number, businessUnitId: number): Promise<boolean> {
    const globalAccess = await db('user_project_access')
      .where({
        user_id: userId,
        business_unit_id: businessUnitId,
        access_type: 'GLOBAL_BU',
        ativo: true
      })
      .whereNull('deleted_at')
      .first();

    return !!globalAccess;
  }

  private static async getRestrictedProjectAccess(userId: number, businessUnitId: number): Promise<{
    hasRestrictedEntries: boolean;
    allowedProjectIds: number[];
  }> {
    const restrictedEntries = await db('user_project_access')
      .where({
        user_id: userId,
        business_unit_id: businessUnitId,
        access_type: 'PROJECT_RESTRICTED',
        ativo: true
      })
      .whereNull('deleted_at')
      .select('id');

    const allowedProjects = await db('user_project_access as upa')
      .join('projetos as p', 'upa.projeto_id', 'p.id')
      .where('upa.user_id', userId)
      .andWhere('upa.business_unit_id', businessUnitId)
      .andWhere('upa.access_type', 'PROJECT_RESTRICTED')
      .andWhere('upa.ativo', true)
      .whereNull('upa.deleted_at')
      .whereNull('p.deleted_at')
      .andWhere('p.business_unit_id', businessUnitId)
      .andWhere('p.status', 'ATIVO')
      .distinct('p.id as projeto_id')
      .orderBy('p.id', 'asc');

    return {
      hasRestrictedEntries: restrictedEntries.length > 0,
      allowedProjectIds: allowedProjects.map((project: { projeto_id: number }) => Number(project.projeto_id))
    };
  }

  public static async getUserOperationalScope(userId: number, activeBusinessUnitId: number): Promise<OperationalScope> {
    const assignment = await this.getActiveAssignment(userId, activeBusinessUnitId);

    if (!assignment) {
      throw new OperationalScopeError(
        'BUSINESS_UNIT_SCOPE_NOT_AUTHORIZED',
        'Acesso não autorizado para esta Business Unit.',
        403
      );
    }

    const permissions = await this.getRolePermissions(assignment.role_id);
    const hasGlobalBuAccess = await this.getGlobalBuAccess(userId, activeBusinessUnitId);

    if (hasGlobalBuAccess) {
      return {
        userId,
        businessUnitId: activeBusinessUnitId,
        roleId: assignment.role_id,
        isGlobalBuAccess: true,
        allowedProjectIds: [],
        permissions,
        accessMode: 'GLOBAL_BU'
      };
    }

    const restrictedAccess = await this.getRestrictedProjectAccess(userId, activeBusinessUnitId);

    if (restrictedAccess.hasRestrictedEntries) {
      return {
        userId,
        businessUnitId: activeBusinessUnitId,
        roleId: assignment.role_id,
        isGlobalBuAccess: false,
        allowedProjectIds: restrictedAccess.allowedProjectIds,
        permissions,
        accessMode: 'PROJECT_RESTRICTED'
      };
    }

    // Compatibility rule for the current system while project scoping is not yet enforced everywhere.
    return {
      userId,
      businessUnitId: activeBusinessUnitId,
      roleId: assignment.role_id,
      isGlobalBuAccess: true,
      allowedProjectIds: [],
      permissions,
      accessMode: 'GLOBAL_BU'
    };
  }
}
