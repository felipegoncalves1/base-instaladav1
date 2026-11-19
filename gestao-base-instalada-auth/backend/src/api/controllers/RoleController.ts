import { Response } from 'express';
import db from '../../config/db';
import { sendSuccess, sendError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { AuditService } from '../../services/AuditService';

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
      const roles = await db('roles').where({ deleted_at: null }).select('id', 'name', 'description');
      sendSuccess(res, roles, 'Perfis carregados.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao carregar perfis.');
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
      const [id] = await db('roles').insert({ name, description });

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
      sendError(res, err.message || 'Erro ao criar perfil.');
    }
  }

  public static async listPermissions(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const roleId = req.query.role_id ? parseInt(req.query.role_id as string, 10) : null;
      const perms = await db('permissions as p')
        .leftJoin('role_permissions as rp', function () {
          this.on('rp.permission_id', '=', 'p.id');
          if (roleId) {
            this.andOn('rp.role_id', '=', db.raw('?', [roleId]));
          }
        })
        .where('p.deleted_at', null)
        .select(
          'p.id',
          'p.module_name',
          'p.description',
          'rp.can_create',
          'rp.can_read',
          'rp.can_update',
          'rp.can_delete'
        );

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
      sendError(res, err.message || 'Erro ao carregar permissoes.');
    }
  }

  public static async updatePermissions(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { id } = req.params;
    const permissionsList = req.body;

    if (!Array.isArray(permissionsList)) {
      sendError(res, 'Lista de permissoes deve ser um array.', null, 400);
      return;
    }

    const actorId = req.user ? req.user.id : 1;

    try {
      await db.transaction(async (trx) => {
        await trx('role_permissions').where({ role_id: id }).del();

        const insertList = permissionsList.map((p) => ({
          role_id: id,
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
        recordId: parseInt(id, 10),
        result: 'SUCCESS',
        ipAddress: req.ip,
        userAgent: req.get('user-agent'),
        newValues: { permissionsList }
      });

      sendSuccess(res, null, 'Matriz de permissoes atualizada com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao atualizar permissoes.');
    }
  }

  public static async delete(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { id } = req.params;
    const actorId = req.user ? req.user.id : 1;

    try {
      const roleIdInt = parseInt(id, 10);
      
      // 1. Impedir exclusão do Administrador default (ID 1)
      if (roleIdInt === 1) {
        sendError(res, 'O perfil Administrador padrão é blindado e não pode ser excluído.', null, 400);
        return;
      }

      const role = await db('roles').where({ id: roleIdInt, deleted_at: null }).first();
      if (!role) {
        sendError(res, 'Perfil funcional não encontrado.', null, 404);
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
      sendError(res, err.message || 'Erro ao excluir perfil.');
    }
  }

  public static async listUsersByRole(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { id } = req.params;
    try {
      const roleIdInt = parseInt(id, 10);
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
        );
      sendSuccess(res, users, 'Usuários do perfil carregados.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao carregar usuários do perfil.');
    }
  }
}

