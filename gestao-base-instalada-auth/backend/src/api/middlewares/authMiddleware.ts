import { Request, Response, NextFunction } from 'express';
import jwt from 'jsonwebtoken';
import { env } from '../../config/env';
import db from '../../config/db';
import { sendError } from '../utils/response';
import { AuditService } from '../../services/AuditService';
import type { OperationalScope } from '../../services/OperationalScopeService';
import { updateRequestContext } from '../../utils/requestContext';

export interface AuthenticatedRequest extends Request {
  user?: {
    id: number;
    name: string;
    email: string;
    login: string;
    status: string;
    auth_type: string;
  };
  activeBusinessUnitId?: number | null;
  operationalScope?: OperationalScope;
  requestId?: string;
  correlationId?: string;
}

export async function authenticateToken(
  req: AuthenticatedRequest,
  res: Response,
  next: NextFunction,
): Promise<void> {
  const authHeader = req.headers.authorization;
  const token = authHeader && authHeader.split(' ')[1];

  if (!token) {
    sendError(res, 'Token de acesso não fornecido.', [], 401, 'ACCESS_TOKEN_MISSING');
    return;
  }

  try {
    const decoded = jwt.verify(token, env.jwt.secret) as { userId: number };
    const user = await db('users').where({ id: decoded.userId }).first();

    if (!user || user.deleted_at !== null) {
      sendError(res, 'Usuário não cadastrado ou removido.', [], 401, 'USER_NOT_FOUND');
      return;
    }

    if (user.status !== 'ATIVO') {
      sendError(
        res,
        `Acesso negado. Usuário com status: ${user.status}`,
        [],
        403,
        'USER_INACTIVE',
      );
      return;
    }

    req.user = {
      id: user.id,
      name: user.name,
      email: user.email,
      login: user.login,
      status: user.status,
      auth_type: user.auth_type,
    };

    updateRequestContext({ userId: user.id });
    next();
  } catch (error) {
    sendError(res, 'Sessão inválida ou token expirado.', [], 401, 'INVALID_SESSION');
  }
}

export function authorizePermission(moduleName: string, action: 'create' | 'read' | 'update' | 'delete') {
  return async (req: AuthenticatedRequest, res: Response, next: NextFunction): Promise<void> => {
    if (!req.user) {
      sendError(res, 'Não autenticado.', [], 401, 'NOT_AUTHENTICATED');
      return;
    }

    if (req.user.login === 'master') {
      next();
      return;
    }

    const businessUnitIdHeader = req.headers['x-business-unit-id'];
    if (!businessUnitIdHeader) {
      // Só vínculo, perfil e BU não excluídos autorizam: antes, um administrador
      // removido de todas as BUs continuava passando como "Administrador global".
      const adminRole = await db('roles').where({ name: 'Administrador' }).whereNull('deleted_at').first();
      const hasGlobalAdmin = adminRole
        ? await db('user_business_units as ub')
          .join('business_units as bu', 'bu.id', 'ub.business_unit_id')
          .where({ 'ub.user_id': req.user.id, 'ub.role_id': adminRole.id })
          .whereNull('ub.deleted_at')
          .whereNull('bu.deleted_at')
          .first('ub.id')
        : null;

      if (hasGlobalAdmin) {
        next();
        return;
      }

      sendError(
        res,
        'Business Unit não informada no cabeçalho x-business-unit-id.',
        [],
        400,
        'BUSINESS_UNIT_HEADER_MISSING',
      );
      return;
    }

    const businessUnitId = Number.parseInt(String(businessUnitIdHeader), 10);

    try {
      const assignment = await db('user_business_units as ub')
        .join('business_units as bu', 'bu.id', 'ub.business_unit_id')
        .join('roles as r', 'r.id', 'ub.role_id')
        .where({ 'ub.user_id': req.user.id, 'ub.business_unit_id': businessUnitId })
        .whereNull('ub.deleted_at')
        .whereNull('bu.deleted_at')
        .whereNull('r.deleted_at')
        .first('ub.role_id');

      if (!assignment) {
        await AuditService.log({
          actorUserId: req.user.id,
          action: 'acesso_negado',
          entity: 'business_units',
          recordId: businessUnitId,
          result: 'ERROR',
          ipAddress: req.ip,
          userAgent: req.get('user-agent'),
          oldValues: { error: 'Sem vínculo com esta Business Unit.' },
        });
        sendError(res, 'Acesso não autorizado para esta Business Unit.', [], 403, 'BUSINESS_UNIT_ACCESS_DENIED');
        return;
      }

      updateRequestContext({ businessUnitId });

      const permission = await db('permissions').where({ module_name: moduleName }).whereNull('deleted_at').first();
      if (!permission) {
        sendError(res, 'Módulo de permissão não mapeado.', [], 500, 'PERMISSION_MODULE_NOT_FOUND');
        return;
      }

      const rolePermission = await db('role_permissions')
        .where({ role_id: assignment.role_id, permission_id: permission.id })
        .whereNull('deleted_at')
        .first();

      if (!rolePermission) {
        sendError(res, 'Permissão não configurada para este perfil.', [], 403, 'ROLE_PERMISSION_NOT_FOUND');
        return;
      }

      let hasPermission = false;
      if (action === 'create') hasPermission = !!rolePermission.can_create;
      if (action === 'read') hasPermission = !!rolePermission.can_read;
      if (action === 'update') hasPermission = !!rolePermission.can_update;
      if (action === 'delete') hasPermission = !!rolePermission.can_delete;

      if (!hasPermission) {
        await AuditService.log({
          actorUserId: req.user.id,
          action: 'acesso_negado',
          entity: moduleName,
          recordId: permission.id,
          result: 'ERROR',
          ipAddress: req.ip,
          userAgent: req.get('user-agent'),
          oldValues: { roleId: assignment.role_id, requiredAction: action },
        });
        sendError(
          res,
          'Você não possui permissão para executar esta ação neste módulo.',
          [],
          403,
          'PERMISSION_DENIED',
        );
        return;
      }

      next();
    } catch (error) {
      sendError(res, 'Erro de autorização.', [], 500, 'AUTHORIZATION_ERROR');
    }
  };
}
