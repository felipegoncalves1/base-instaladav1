import { Response } from 'express';
import db from '../../config/db';
import { sendSuccess, sendError, sendServiceError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { AuditService } from '../../services/AuditService';
import { fieldError } from '../errors/AppError';
import {
  duplicateEntryError,
  MESSAGES,
  parseStrictId,
  ROLE_UNIQUE_INDEXES,
  roleNameConflictError,
} from '../../services/UserAdminRules';

const PERMISSION_CATALOG: Record<string, { parent_key: string; parent_label: string; display_name: string; sort_order: number }> = {
  usuarios: { parent_key: 'administracao', parent_label: 'Administracao', display_name: 'Usuarios', sort_order: 10 },
  business_units: { parent_key: 'administracao', parent_label: 'Administracao', display_name: 'Business Units', sort_order: 20 },
  papeis_permissoes: { parent_key: 'administracao', parent_label: 'Administracao', display_name: 'Papeis e Permissoes', sort_order: 30 },
  smtp: { parent_key: 'configuracoes', parent_label: 'Configuracoes', display_name: 'SMTP', sort_order: 40 },
  seguranca: { parent_key: 'configuracoes', parent_label: 'Configuracoes', display_name: 'Seguranca e Sessao', sort_order: 50 },
  configuracoes_ldap: { parent_key: 'configuracoes', parent_label: 'Configuracoes', display_name: 'Autenticacao LDAP/AD', sort_order: 60 },
  auditoria: { parent_key: 'governanca', parent_label: 'Governanca', display_name: 'Auditoria', sort_order: 70 }
};

export class RoleController {
  public static async list(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const roles = await db('roles').where({ deleted_at: null }).select('id', 'name', 'description').orderBy('id', 'asc');
      sendSuccess(res, roles, 'Perfis carregados.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao carregar perfis.', 400);
    }
  }

  public static async create(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { name, description } = req.body;

    if (!name) {
      sendError(res, 'Nome do perfil e obrigatorio.', null, 400);
      return;
    }

    const actorId = req.user ? req.user.id : 1;

    try {
      // roles_name_unique vale para a tabela inteira (a exclusão é lógica): confere
      // antes, para dizer no campo se o nome está em uso ou pertence a um perfil excluído.
      const existing = await db('roles').where({ name }).first('id', 'deleted_at');
      const conflict = roleNameConflictError(existing);
      if (conflict) throw conflict;

      let id: number;
      try {
        [id] = await db('roles').insert({ name, description });
      } catch (err) {
        throw duplicateEntryError(err, ROLE_UNIQUE_INDEXES) ?? err;
      }

      await AuditService.log({
        actorUserId: actorId,
        action: 'alteracao_papel_permissao',
        entity: 'roles',
        recordId: id,
        result: 'SUCCESS',
        ipAddress: req.ip,
        userAgent: req.get('user-agent'),
        newValues: { name, description }
      });

      sendSuccess(res, { id }, 'Perfil funcional criado com sucesso.', 201);
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao criar perfil.', 400);
    }
  }

  public static async listPermissions(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      // Sem role_id: o catálogo, um módulo por linha e sem marcações (antes o LEFT JOIN sem
      // filtro de perfil devolvia uma linha por perfil). role_id inválido: 400 no campo.
      const rawRoleId = req.query.role_id;
      let roleId: number | null = null;
      if (rawRoleId !== undefined && rawRoleId !== '') {
        roleId = parseStrictId(rawRoleId);
        if (roleId === null) throw fieldError('role_id', MESSAGES.roleInvalid);
      }

      const query = db('permissions as p').where('p.deleted_at', null);
      if (roleId !== null) {
        const selectedRoleId = roleId;
        query
          .leftJoin('role_permissions as rp', function () {
            this.on('rp.permission_id', '=', 'p.id')
              .andOn('rp.role_id', '=', db.raw('?', [selectedRoleId]))
              .andOnNull('rp.deleted_at');
          })
          .select('p.id', 'p.module_name', 'p.description', 'rp.can_create', 'rp.can_read', 'rp.can_update', 'rp.can_delete');
      } else {
        query.select('p.id', 'p.module_name', 'p.description');
      }
      const perms: any[] = await query.orderBy('p.module_name', 'asc').orderBy('p.id', 'asc');

      const result = perms
        .map((permission) => {
          const meta = PERMISSION_CATALOG[permission.module_name] || {
            parent_key: 'outros',
            parent_label: 'Outros',
            display_name: permission.module_name,
            sort_order: 999
          };

          return {
            ...permission,
            ...meta,
            can_create: !!permission.can_create,
            can_read: !!permission.can_read,
            can_update: !!permission.can_update,
            can_delete: !!permission.can_delete
          };
        })
        .sort((a, b) => a.sort_order - b.sort_order || a.display_name.localeCompare(b.display_name));

      sendSuccess(res, result, 'Permissoes do sistema carregadas.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao carregar permissoes.', 400);
    }
  }

  public static async updatePermissions(req: AuthenticatedRequest, res: Response): Promise<void> {
    const roleId = parseStrictId(req.params.id);
    const permissionsList = req.body;

    // Id estrito: antes "5abc" chegava ao WHERE como texto e o MySQL o lia como 5.
    if (roleId === null) {
      sendError(res, MESSAGES.roleNotFound, null, 404, 'NOT_FOUND');
      return;
    }

    if (!Array.isArray(permissionsList)) {
      sendError(res, 'Lista de permissoes deve ser um array.', null, 400);
      return;
    }

    const actorId = req.user ? req.user.id : 1;

    try {
      // Perfil inexistente ou excluído não tem a matriz alterada.
      const role = await db('roles').where({ id: roleId }).whereNull('deleted_at').first('id');
      if (!role) {
        sendError(res, MESSAGES.roleNotFound, null, 404, 'NOT_FOUND');
        return;
      }

      await db.transaction(async (trx) => {
        await trx('role_permissions').where({ role_id: roleId }).del();

        const insertList = permissionsList.map((p) => ({
          role_id: roleId,
          permission_id: p.permission_id,
          can_create: !!p.can_create,
          can_read: !!p.can_read,
          can_update: !!p.can_update,
          can_delete: !!p.can_delete
        }));

        if (insertList.length > 0) {
          await trx('role_permissions').insert(insertList);
        }
      });

      await AuditService.log({
        actorUserId: actorId,
        action: 'alteracao_papel_permissao',
        entity: 'role_permissions',
        recordId: roleId,
        result: 'SUCCESS',
        ipAddress: req.ip,
        userAgent: req.get('user-agent'),
        newValues: { permissionsList }
      });

      sendSuccess(res, null, 'Matriz de permissoes atualizada com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao atualizar permissoes.', 400);
    }
  }

  public static async delete(req: AuthenticatedRequest, res: Response): Promise<void> {
    const actorId = req.user ? req.user.id : 1;

    try {
      const roleIdInt = parseStrictId(req.params.id);
      if (roleIdInt === null) {
        sendError(res, MESSAGES.roleNotFound, null, 404, 'NOT_FOUND');
        return;
      }

      // 1. Impedir exclusão do Administrador default (ID 1)
      if (roleIdInt === 1) {
        sendError(res, 'O perfil Administrador padrão é blindado e não pode ser excluído.', null, 400);
        return;
      }

      const role = await db('roles').where({ id: roleIdInt, deleted_at: null }).first();
      if (!role) {
        sendError(res, MESSAGES.roleNotFound, null, 404, 'NOT_FOUND');
        return;
      }

      if (role.name.toLowerCase() === 'administrador') {
        sendError(res, 'O perfil Administrador é blindado e não pode ser excluído.', null, 400);
        return;
      }

      // 2. Verificar se existem usuários vinculados a esta role nas Business Units
      const association = await db('user_business_units')
        .where({ role_id: roleIdInt, deleted_at: null })
        .first();

      if (association) {
        sendError(res, 'Não é possível excluir o perfil porque existem usuários associados a ele.', null, 400);
        return;
      }

      // 3. Efetuar soft delete
      await db('roles').where({ id: roleIdInt }).update({ deleted_at: new Date() });

      // 4. Registrar auditoria
      await AuditService.log({
        actorUserId: actorId,
        action: 'exclusao_papel_permissao',
        entity: 'roles',
        recordId: roleIdInt,
        result: 'SUCCESS',
        ipAddress: req.ip,
        userAgent: req.get('user-agent'),
        oldValues: { id: roleIdInt, name: role.name }
      });

      sendSuccess(res, null, 'Perfil funcional excluído com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao excluir perfil.', 400);
    }
  }

  public static async listUsersByRole(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const roleIdInt = parseStrictId(req.params.id);
      if (roleIdInt === null) {
        sendError(res, MESSAGES.roleNotFound, null, 404, 'NOT_FOUND');
        return;
      }
      const users = await db('user_business_units as ubu')
        .join('users as u', 'ubu.user_id', 'u.id')
        .join('business_units as bu', 'ubu.business_unit_id', 'bu.id')
        .where('ubu.role_id', roleIdInt)
        .whereNull('ubu.deleted_at')
        .whereNull('u.deleted_at')
        .select(
          'u.id as user_id',
          'u.name as user_name',
          'u.email as user_email',
          'u.login as user_login',
          'bu.id as bu_id',
          'bu.name as bu_name',
          'bu.code as bu_code'
        )
        .orderBy('u.name', 'asc')
        .orderBy('ubu.id', 'asc');
      sendSuccess(res, users, 'Usuários do perfil carregados.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao carregar usuários do perfil.', 400);
    }
  }
}
