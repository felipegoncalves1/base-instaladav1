import db from '../config/db';
import { AuditService } from './AuditService';
import type { EffectivePermission } from './UserService';

export interface ProjectInfo {
  id: number;
  codigo_projeto: string;
  nome_projeto: string;
}

export interface BuAccessInfo {
  businessUnitId: number;
  businessUnitName: string;
  roleId: number;
  roleName: string;
  accessMode: 'GLOBAL_BU' | 'PROJECT_RESTRICTED';
  projectIds: number[];
  projects: ProjectInfo[];
  permissionsSummary: EffectivePermission[];
}

export interface UserAccessPayload {
  user: {
    id: number;
    name: string;
    email: string;
    login: string;
    status: string;
    auth_type: string;
  };
  businessUnits: BuAccessInfo[];
  availableRoles: Array<{ id: number; name: string }>;
  availableBusinessUnits: Array<{ id: number; name: string; code: string }>;
}

export interface UpdateBuAccessInput {
  businessUnitId: number;
  roleId: number;
  accessMode: 'GLOBAL_BU' | 'PROJECT_RESTRICTED';
  projectIds: number[];
}

export class UserAccessService {

  private static async getRolePermissions(roleId: number): Promise<EffectivePermission[]> {
    const rows = await db('permissions as p')
      .leftJoin('role_permissions as rp', function () {
        this.on('rp.permission_id', '=', 'p.id')
          .andOn('rp.role_id', '=', db.raw('?', [roleId]))
          .andOn(db.raw('rp.deleted_at IS NULL'));
      })
      .whereNull('p.deleted_at')
      .select('p.module_name', 'p.description', 'rp.can_create', 'rp.can_read', 'rp.can_update', 'rp.can_delete')
      .orderBy('p.module_name', 'asc');

    return rows.map(p => ({
      module_name: p.module_name,
      description: p.description || null,
      can_create: !!p.can_create,
      can_read: !!p.can_read,
      can_update: !!p.can_update,
      can_delete: !!p.can_delete,
    }));
  }

  private static async getBuAccessDetails(
    userId: number,
    buId: number
  ): Promise<{ accessMode: 'GLOBAL_BU' | 'PROJECT_RESTRICTED'; projectIds: number[]; projects: ProjectInfo[] }> {
    const globalEntry = await db('user_project_access')
      .where({ user_id: userId, business_unit_id: buId, access_type: 'GLOBAL_BU', ativo: true })
      .whereNull('deleted_at')
      .first();

    if (globalEntry) {
      return { accessMode: 'GLOBAL_BU', projectIds: [], projects: [] };
    }

    const restrictedRows = await db('user_project_access as upa')
      .join('projetos as p', 'upa.projeto_id', 'p.id')
      .where('upa.user_id', userId)
      .andWhere('upa.business_unit_id', buId)
      .andWhere('upa.access_type', 'PROJECT_RESTRICTED')
      .andWhere('upa.ativo', true)
      .whereNull('upa.deleted_at')
      .whereNull('p.deleted_at')
      .select('p.id', 'p.codigo_projeto', 'p.nome_projeto')
      .orderBy('p.nome_projeto', 'asc');

    if (restrictedRows.length > 0) {
      return {
        accessMode: 'PROJECT_RESTRICTED',
        projectIds: restrictedRows.map((r: any) => r.id),
        projects: restrictedRows.map((r: any) => ({
          id: r.id,
          codigo_projeto: r.codigo_projeto,
          nome_projeto: r.nome_projeto,
        })),
      };
    }

    // No entries: treat as GLOBAL_BU (compatibility fallback)
    return { accessMode: 'GLOBAL_BU', projectIds: [], projects: [] };
  }

  public static async getAccess(userId: number): Promise<UserAccessPayload> {
    const user = await db('users').where({ id: userId, deleted_at: null }).first();
    if (!user) {
      const err: any = new Error('Usuário não encontrado.');
      err.status = 404;
      throw err;
    }

    const assignments = await db('user_business_units as ubu')
      .join('business_units as bu', 'ubu.business_unit_id', 'bu.id')
      .join('roles as r', 'ubu.role_id', 'r.id')
      .where('ubu.user_id', userId)
      .whereNull('ubu.deleted_at')
      .whereNull('bu.deleted_at')
      .whereNull('r.deleted_at')
      .orderBy('bu.name', 'asc')
      .select('bu.id as bu_id', 'bu.name as bu_name', 'r.id as role_id', 'r.name as role_name');

    const businessUnits: BuAccessInfo[] = [];
    for (const asg of assignments) {
      const { accessMode, projectIds, projects } = await this.getBuAccessDetails(userId, asg.bu_id);
      const permissionsSummary = await this.getRolePermissions(asg.role_id);
      businessUnits.push({
        businessUnitId: asg.bu_id,
        businessUnitName: asg.bu_name,
        roleId: asg.role_id,
        roleName: asg.role_name,
        accessMode,
        projectIds,
        projects,
        permissionsSummary,
      });
    }

    const availableRoles = await db('roles').whereNull('deleted_at').orderBy('name', 'asc').select('id', 'name');
    const availableBusinessUnits = await db('business_units').whereNull('deleted_at').orderBy('name', 'asc').select('id', 'name', 'code');

    return {
      user: {
        id: user.id,
        name: user.name,
        email: user.email,
        login: user.login,
        status: user.status,
        auth_type: user.auth_type,
      },
      businessUnits,
      availableRoles,
      availableBusinessUnits,
    };
  }

  public static async updateAccess(
    userId: number,
    buConfigs: UpdateBuAccessInput[],
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const user = await db('users').where({ id: userId, deleted_at: null }).first();
    if (!user) {
      const err: any = new Error('Usuário não encontrado.');
      err.status = 404;
      throw err;
    }

    // Validate no duplicate BU IDs
    const payloadBuIds = buConfigs.map(c => c.businessUnitId);
    if (new Set(payloadBuIds).size !== payloadBuIds.length) {
      const err: any = new Error('Payload contém Business Units duplicadas.');
      err.status = 400;
      throw err;
    }

    // Validate all BUs, roles and projects upfront
    for (const config of buConfigs) {
      const bu = await db('business_units').where({ id: config.businessUnitId }).whereNull('deleted_at').first();
      if (!bu) {
        const err: any = new Error(`Business Unit ${config.businessUnitId} não encontrada ou inativa.`);
        err.status = 400;
        throw err;
      }

      const role = await db('roles').where({ id: config.roleId }).whereNull('deleted_at').first();
      if (!role) {
        const err: any = new Error(`Papel ${config.roleId} não encontrado.`);
        err.status = 400;
        throw err;
      }

      if (config.accessMode === 'PROJECT_RESTRICTED') {
        if (!config.projectIds || config.projectIds.length === 0) {
          const err: any = new Error(`Acesso restrito por projetos requer pelo menos um projeto para a BU "${bu.name}".`);
          err.status = 400;
          throw err;
        }

        for (const projectId of config.projectIds) {
          const project = await db('projetos').where({ id: projectId }).whereNull('deleted_at').first();
          if (!project) {
            const err: any = new Error(`Projeto ${projectId} não encontrado.`);
            err.status = 400;
            throw err;
          }
          if (project.business_unit_id !== config.businessUnitId) {
            const err: any = new Error(`Projeto ${projectId} não pertence à BU "${bu.name}". Operação cross-BU não permitida.`);
            err.status = 400;
            throw err;
          }
        }
      }
    }

    // Current bindings — used to detect removed BUs and for audit
    const currentAssignments = await db('user_business_units')
      .where({ user_id: userId })
      .whereNull('deleted_at')
      .select('id', 'business_unit_id', 'role_id');

    const now = new Date();
    const ipNorm = AuditService.normalizeIp(ip);

    await db.transaction(async (trx) => {
      // ── Process each BU in payload ─────────────────────────────────────────
      for (const config of buConfigs) {
        const existing = await trx('user_business_units')
          .where({ user_id: userId, business_unit_id: config.businessUnitId })
          .whereNull('deleted_at')
          .first();

        if (existing) {
          if (existing.role_id !== config.roleId) {
            await trx('user_business_units').where({ id: existing.id }).update({ role_id: config.roleId });
            await trx('audit_logs').insert({
              actor_user_id: actorId, target_user_id: userId,
              action: 'alteracao_papel_permissao', entity: 'user_business_units',
              record_id: existing.id, result: 'SUCCESS',
              ip_address: ipNorm, user_agent: ua || null,
              old_values: JSON.stringify({ business_unit_id: config.businessUnitId, role_id: existing.role_id }),
              new_values: JSON.stringify({ business_unit_id: config.businessUnitId, role_id: config.roleId }),
            });
          }
        } else {
          const [newId] = await trx('user_business_units').insert({
            user_id: userId,
            business_unit_id: config.businessUnitId,
            role_id: config.roleId,
          });
          await trx('audit_logs').insert({
            actor_user_id: actorId, target_user_id: userId,
            action: 'alteracao_business_unit_autorizada', entity: 'user_business_units',
            record_id: newId, result: 'SUCCESS',
            ip_address: ipNorm, user_agent: ua || null,
            new_values: JSON.stringify({ business_unit_id: config.businessUnitId, role_id: config.roleId }),
          });
        }

        // Determine old access mode for audit
        const oldGlobal = await trx('user_project_access')
          .where({ user_id: userId, business_unit_id: config.businessUnitId, access_type: 'GLOBAL_BU', ativo: true })
          .whereNull('deleted_at').first();
        const oldRestrCount = await trx('user_project_access')
          .where({ user_id: userId, business_unit_id: config.businessUnitId, access_type: 'PROJECT_RESTRICTED', ativo: true })
          .whereNull('deleted_at').count('id as cnt').first() as any;
        const oldMode = oldGlobal ? 'GLOBAL_BU' : Number(oldRestrCount?.cnt ?? 0) > 0 ? 'PROJECT_RESTRICTED' : null;

        // Soft-delete all current user_project_access for (userId, buId)
        await trx('user_project_access')
          .where({ user_id: userId, business_unit_id: config.businessUnitId, ativo: true })
          .whereNull('deleted_at')
          .update({ deleted_at: now, ativo: false });

        // Insert new entries
        if (config.accessMode === 'GLOBAL_BU') {
          await trx('user_project_access').insert({
            user_id: userId,
            business_unit_id: config.businessUnitId,
            projeto_id: null,
            access_type: 'GLOBAL_BU',
            ativo: true,
          });
        } else {
          const uniqueIds = [...new Set(config.projectIds)];
          for (const pid of uniqueIds) {
            await trx('user_project_access').insert({
              user_id: userId,
              business_unit_id: config.businessUnitId,
              projeto_id: pid,
              access_type: 'PROJECT_RESTRICTED',
              ativo: true,
            });
          }
        }

        // Audit scope change (only when it actually changed)
        if (oldMode !== null && oldMode !== config.accessMode) {
          await trx('audit_logs').insert({
            actor_user_id: actorId, target_user_id: userId,
            action: 'alteracao_escopo_projeto', entity: 'user_project_access',
            result: 'SUCCESS',
            ip_address: ipNorm, user_agent: ua || null,
            old_values: JSON.stringify({ business_unit_id: config.businessUnitId, access_mode: oldMode }),
            new_values: JSON.stringify({ business_unit_id: config.businessUnitId, access_mode: config.accessMode, project_ids: config.projectIds }),
          });
        } else if (oldMode === null) {
          // First-time explicit scope assignment
          await trx('audit_logs').insert({
            actor_user_id: actorId, target_user_id: userId,
            action: 'definicao_escopo_projeto', entity: 'user_project_access',
            result: 'SUCCESS',
            ip_address: ipNorm, user_agent: ua || null,
            new_values: JSON.stringify({ business_unit_id: config.businessUnitId, access_mode: config.accessMode, project_ids: config.projectIds }),
          });
        }
      }

      // ── Soft-delete removed BU bindings ────────────────────────────────────
      const keptBuIds = new Set(buConfigs.map(c => c.businessUnitId));
      for (const current of currentAssignments) {
        if (!keptBuIds.has(current.business_unit_id)) {
          await trx('user_business_units').where({ id: current.id }).update({ deleted_at: now });
          await trx('user_project_access')
            .where({ user_id: userId, business_unit_id: current.business_unit_id, ativo: true })
            .whereNull('deleted_at')
            .update({ deleted_at: now, ativo: false });
          await trx('audit_logs').insert({
            actor_user_id: actorId, target_user_id: userId,
            action: 'remocao_business_unit', entity: 'user_business_units',
            record_id: current.id, result: 'SUCCESS',
            ip_address: ipNorm, user_agent: ua || null,
            old_values: JSON.stringify({ business_unit_id: current.business_unit_id, role_id: current.role_id }),
          });
        }
      }
    });
  }

  public static async getProjectsByBu(buId: number, search?: string): Promise<ProjectInfo[]> {
    const q = db('projetos')
      .where({ business_unit_id: buId })
      .whereNull('deleted_at')
      .where('status', 'ATIVO')
      .orderBy('nome_projeto', 'asc')
      .select('id', 'codigo_projeto', 'nome_projeto')
      .limit(50);

    if (search && search.trim()) {
      const term = `%${search.trim()}%`;
      q.andWhere((b: any) => {
        b.where('nome_projeto', 'like', term).orWhere('codigo_projeto', 'like', term);
      });
    }

    return q;
  }
}
