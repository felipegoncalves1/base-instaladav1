import { Response } from 'express';
import { UserService } from '../../services/UserService';
import { UserAccessService } from '../../services/UserAccessService';
import { sendSuccess, sendError, sendServiceError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { fieldError } from '../errors/AppError';
import {
  invalidIdError,
  MESSAGES,
  notFoundError,
  parseStrictId,
  pickProfileFields,
} from '../../services/UserAdminRules';

// Ids de rota estritos ("5abc" não vira 5). Nas rotas /users/:id o "não encontrado"
// sempre respondeu 400, então o id inválido também é 400 ("ID inválido.");
// nas rotas /v1/admin/users/:userId/access o "não encontrado" é 404.

export class UserController {
  public static async list(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { status, query, page, limit } = req.query;

    try {
      const result = await UserService.listUsers({
        status: status as string,
        query: query as string,
        page: parseStrictId(page) ?? undefined,
        limit: parseStrictId(limit) ?? undefined
      });
      sendSuccess(res, result, 'Usuários listados com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao listar usuários.', 400);
    }
  }

  public static async getById(req: AuthenticatedRequest, res: Response): Promise<void> {
    const userId = parseStrictId(req.params.id);

    try {
      if (userId === null) throw invalidIdError();
      const details = await UserService.getUserDetails(userId);
      sendSuccess(res, details, 'Detalhes do usuário carregados.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao carregar detalhes do usuário.', 400);
    }
  }

  public static async updateProfile(req: AuthenticatedRequest, res: Response): Promise<void> {
    const userId = parseStrictId(req.params.id);
    const actorId = req.user ? req.user.id : 1;

    try {
      if (userId === null) throw invalidIdError();
      // Só as chaves presentes no corpo: campo ausente não é exigido nem apagado.
      await UserService.updateProfile(
        userId,
        pickProfileFields(req.body),
        actorId,
        req.ip,
        req.get('user-agent')
      );
      sendSuccess(res, null, 'Perfil do usuário atualizado com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao atualizar perfil do usuário.', 400);
    }
  }

  public static async updateStatus(req: AuthenticatedRequest, res: Response): Promise<void> {
    const userId = parseStrictId(req.params.id);
    const { status } = req.body;

    if (!status) {
      sendError(res, 'Status é obrigatório.', null, 400);
      return;
    }

    const actorId = req.user ? req.user.id : 1;

    try {
      if (userId === null) throw invalidIdError();
      await UserService.updateStatus(userId, status, actorId, req.ip, req.get('user-agent'));
      sendSuccess(res, null, 'Status do usuário atualizado.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao atualizar status.', 400);
    }
  }

  public static async assignBU(req: AuthenticatedRequest, res: Response): Promise<void> {
    const userId = parseStrictId(req.params.id);
    const { business_unit_id, role_id } = req.body;

    if (!business_unit_id || !role_id) {
      sendError(res, 'Business Unit e Papel são obrigatórios.', null, 400);
      return;
    }

    const actorId = req.user ? req.user.id : 1;

    try {
      if (userId === null) throw invalidIdError();
      const businessUnitId = parseStrictId(business_unit_id);
      if (businessUnitId === null) throw fieldError('business_unit_id', MESSAGES.businessUnitInvalid);
      const roleId = parseStrictId(role_id);
      if (roleId === null) throw fieldError('role_id', MESSAGES.roleInvalid);

      await UserService.assignBusinessUnits(
        userId,
        businessUnitId,
        roleId,
        actorId,
        req.ip,
        req.get('user-agent')
      );
      sendSuccess(res, null, 'Associação de Business Unit efetuada com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao associar Business Unit.', 400);
    }
  }

  public static async getAccess(req: AuthenticatedRequest, res: Response): Promise<void> {
    const userId = parseStrictId(req.params.userId);
    try {
      if (userId === null) throw notFoundError(MESSAGES.userNotFound);
      const payload = await UserAccessService.getAccess(userId);
      sendSuccess(res, payload, 'Acesso do usuário carregado.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao carregar acesso do usuário.');
    }
  }

  public static async updateAccess(req: AuthenticatedRequest, res: Response): Promise<void> {
    const userId = parseStrictId(req.params.userId);
    const { businessUnits } = req.body;

    if (!Array.isArray(businessUnits)) {
      sendError(res, 'businessUnits deve ser um array.', null, 400);
      return;
    }

    const actorId = req.user ? req.user.id : 1;
    try {
      if (userId === null) throw notFoundError(MESSAGES.userNotFound);
      await UserAccessService.updateAccess(
        userId,
        businessUnits,
        actorId,
        req.ip,
        req.get('user-agent')
      );
      sendSuccess(res, null, 'Acesso do usuário atualizado com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao atualizar acesso do usuário.');
    }
  }

  public static async getProjectsByBu(req: AuthenticatedRequest, res: Response): Promise<void> {
    const buId = parseStrictId(req.params.buId);
    const { search } = req.query;
    try {
      if (buId === null) throw invalidIdError();
      const projects = await UserAccessService.getProjectsByBu(buId, search as string | undefined);
      sendSuccess(res, projects, 'Projetos listados.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao listar projetos da BU.');
    }
  }

  public static async delete(req: AuthenticatedRequest, res: Response): Promise<void> {
    const userId = parseStrictId(req.params.id);
    const actorId = req.user ? req.user.id : 1;

    try {
      if (userId === null) throw invalidIdError();
      await UserService.softDelete(userId, actorId, req.ip, req.get('user-agent'));
      sendSuccess(res, null, 'Usuário excluído com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao excluir usuário.', 400);
    }
  }

  public static async create(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { name, email, login, auth_type, password, position, department, businessUnits } = req.body;
    const actorId = req.user ? req.user.id : 1;

    if (!name || !email || !login || !auth_type) {
      sendError(res, 'Campos obrigatórios ausentes (nome, e-mail, login e tipo de autenticação).', null, 400);
      return;
    }

    try {
      const { userId, mustChangePassword } = await UserService.createUser(
        { name, email, login, auth_type, password, position, department, businessUnits },
        actorId,
        req.ip,
        req.get('user-agent')
      );
      sendSuccess(res, { userId, mustChangePassword }, 'Usuário criado com sucesso por administração direta.', 201);
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao criar usuário.', 400);
    }
  }
}
