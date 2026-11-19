import { NextFunction, Response } from 'express';
import { sendError } from '../utils/response';
import { AuditService } from '../../services/AuditService';
import {
  OperationalScopeError,
  OperationalScopeService,
  type OperationalScope
} from '../../services/OperationalScopeService';
import { AuthenticatedRequest } from './authMiddleware';
import { updateRequestContext } from '../../utils/requestContext';

function parseBusinessUnitId(rawValue: unknown): number | null {
  const source = Array.isArray(rawValue) ? rawValue[0] : rawValue;
  if (source === undefined || source === null || source === '') {
    return null;
  }

  const parsed = Number.parseInt(String(source), 10);
  return Number.isFinite(parsed) ? parsed : null;
}

async function logDeniedAccess(
  req: AuthenticatedRequest,
  businessUnitId: number | null,
  reason: string,
  entity = 'business_units'
): Promise<void> {
  if (!req.user) {
    return;
  }

  await AuditService.log({
    actorUserId:    req.user.id,
    targetUserId:   req.user.id,
    businessUnitId: businessUnitId ?? null,
    action:         'acesso_negado_operacional',
    entity,
    recordId:       businessUnitId,
    result:         'ERROR',
    ipAddress:      req.ip,
    userAgent:      req.get('user-agent'),
    oldValues: {
      endpoint: req.originalUrl,
      method:   req.method,
      reason,
    },
  });
}

async function getOrLoadOperationalScope(req: AuthenticatedRequest): Promise<OperationalScope> {
  if (!req.user) {
    throw new OperationalScopeError('UNAUTHENTICATED', 'Não autenticado.', 401);
  }

  const businessUnitId = req.activeBusinessUnitId || parseBusinessUnitId(req.headers['x-business-unit-id']);
  if (!businessUnitId) {
    throw new OperationalScopeError(
      'ACTIVE_BUSINESS_UNIT_REQUIRED',
      'Business Unit ativa não informada no cabeçalho x-business-unit-id.',
      400
    );
  }

  if (req.operationalScope && req.operationalScope.businessUnitId === businessUnitId) {
    req.activeBusinessUnitId = businessUnitId;
    return req.operationalScope;
  }

  const scope = await OperationalScopeService.getUserOperationalScope(req.user.id, businessUnitId);
  req.activeBusinessUnitId = businessUnitId;
  req.operationalScope = scope;
  updateRequestContext({ businessUnitId });
  return scope;
}

export async function requireActiveBusinessUnit(
  req: AuthenticatedRequest,
  res: Response,
  next: NextFunction
): Promise<void> {
  if (!req.user) {
    sendError(res, 'Não autenticado.', null, 401);
    return;
  }

  try {
    await getOrLoadOperationalScope(req);
    next();
  } catch (err) {
    const businessUnitId = parseBusinessUnitId(req.headers['x-business-unit-id']);
    const reason = err instanceof Error ? err.message : 'Falha ao validar Business Unit ativa.';
    await logDeniedAccess(req, businessUnitId, reason);

    if (err instanceof OperationalScopeError) {
      sendError(res, err.message, { code: err.code }, err.status);
      return;
    }

    sendError(res, reason, null, 400);
  }
}

export function requireOperationalPermission(moduleName: string, action: 'create' | 'read' | 'update' | 'delete') {
  return async (req: AuthenticatedRequest, res: Response, next: NextFunction): Promise<void> => {
    if (!req.user) {
      sendError(res, 'Não autenticado.', null, 401);
      return;
    }

    if (req.user.login === 'master') {
      next();
      return;
    }

    try {
      const scope = await getOrLoadOperationalScope(req);
      const modulePermission = scope.permissions.find((permission) => permission.module_name === moduleName);
      const isAllowed = Boolean(modulePermission && modulePermission[`can_${action}` as const]);

      if (!isAllowed) {
        await logDeniedAccess(
          req,
          scope.businessUnitId,
          `Permissão ${action} negada para o módulo ${moduleName}.`,
          moduleName
        );

        sendError(
          res,
          'Você não possui permissão para executar esta ação neste módulo.',
          { code: 'OPERATIONAL_PERMISSION_DENIED', moduleName, action },
          403
        );
        return;
      }

      next();
    } catch (err) {
      const businessUnitId = parseBusinessUnitId(req.headers['x-business-unit-id']);
      const reason = err instanceof Error ? err.message : 'Falha ao validar permissão operacional.';
      await logDeniedAccess(req, businessUnitId, reason, moduleName);

      if (err instanceof OperationalScopeError) {
        sendError(res, err.message, { code: err.code }, err.status);
        return;
      }

      sendError(res, reason, null, 403);
    }
  };
}
