import { Response } from 'express';
import { UserService } from '../../services/UserService';
import { UserAccessService } from '../../services/UserAccessService';
import { sendSuccess, sendError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import db from '../../config/db';
import bcrypt from 'bcrypt';
import { AuditService } from '../../services/AuditService';

export class UserController {
  public static async list(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { status, query, page, limit } = req.query;

    try {
      const result = await UserService.listUsers({
        status: status as string,
        query: query as string,
        page: page ? parseInt(page as string, 10) : undefined,
        limit: limit ? parseInt(limit as string, 10) : undefined
      });
      sendSuccess(res, result, 'Usuários listados com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao listar usuários.');
    }
  }

  public static async getById(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { id } = req.params;

    try {
      const details = await UserService.getUserDetails(parseInt(id, 10));
      sendSuccess(res, details, 'Detalhes do usuário carregados.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao carregar detalhes do usuário.');
    }
  }

  public static async updateProfile(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { id } = req.params;
    const { name, email, login, department, position } = req.body;

    const actorId = req.user ? req.user.id : 1;

    try {
      await UserService.updateProfile(
        parseInt(id, 10),
        { name, email, login, department, position },
        actorId,
        req.ip,
        req.get('user-agent')
      );
      sendSuccess(res, null, 'Perfil do usuário atualizado com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao atualizar perfil do usuário.');
    }
  }

  public static async updateStatus(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { id } = req.params;
    const { status } = req.body;

    if (!status) {
      sendError(res, 'Status é obrigatório.', null, 400);
      return;
    }

    const actorId = req.user ? req.user.id : 1;

    try {
      await UserService.updateStatus(parseInt(id, 10), status, actorId, req.ip, req.get('user-agent'));
      sendSuccess(res, null, 'Status do usuário atualizado.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao atualizar status.');
    }
  }

  public static async assignBU(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { id } = req.params;
    const { business_unit_id, role_id } = req.body;

    if (!business_unit_id || !role_id) {
      sendError(res, 'Business Unit e Papel são obrigatórios.', null, 400);
      return;
    }

    const actorId = req.user ? req.user.id : 1;

    try {
      await UserService.assignBusinessUnits(
        parseInt(id, 10),
        parseInt(business_unit_id, 10),
        parseInt(role_id, 10),
        actorId,
        req.ip,
        req.get('user-agent')
      );
      sendSuccess(res, null, 'Associação de Business Unit efetuada com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao associar Business Unit.');
    }
  }

  public static async getAccess(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { userId } = req.params;
    try {
      const payload = await UserAccessService.getAccess(parseInt(userId, 10));
      sendSuccess(res, payload, 'Acesso do usuário carregado.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao carregar acesso do usuário.', null, err.status || 500);
    }
  }

  public static async updateAccess(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { userId } = req.params;
    const { businessUnits } = req.body;

    if (!Array.isArray(businessUnits)) {
      sendError(res, 'businessUnits deve ser um array.', null, 400);
      return;
    }

    const actorId = req.user ? req.user.id : 1;
    try {
      await UserAccessService.updateAccess(
        parseInt(userId, 10),
        businessUnits,
        actorId,
        req.ip,
        req.get('user-agent')
      );
      sendSuccess(res, null, 'Acesso do usuário atualizado com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao atualizar acesso do usuário.', null, err.status || 500);
    }
  }

  public static async getProjectsByBu(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { buId } = req.params;
    const { search } = req.query;
    try {
      const projects = await UserAccessService.getProjectsByBu(parseInt(buId, 10), search as string | undefined);
      sendSuccess(res, projects, 'Projetos listados.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao listar projetos da BU.', null, err.status || 500);
    }
  }

  public static async delete(req: AuthenticatedRequest, res: Response): Promise<void> {
    const { id } = req.params;
    const actorId = req.user ? req.user.id : 1;

    try {
      await UserService.softDelete(parseInt(id, 10), actorId, req.ip, req.get('user-agent'));
      sendSuccess(res, null, 'Usuário excluído com sucesso.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao excluir usuário.');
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
      // 1. Verificar duplicidade de login ou e-mail
      const duplicate = await db('users')
        .where({ deleted_at: null })
        .andWhere((builder) => {
          builder.where({ email }).orWhere({ login });
        })
        .first();

      if (duplicate) {
        sendError(res, 'Login ou e-mail já cadastrado.', null, 400);
        return;
      }

      let passwordHash = null;
      if (auth_type === 'local') {
        if (!password) {
          sendError(res, 'A senha é obrigatória para cadastro manual local.', null, 400);
          return;
        }

        // Validar senha forte com base nas system_configs
        const strongPassConfig = await db('system_configs').where({ config_key: 'ENFORCE_STRONG_PASSWORD' }).first();
        const enforceStrong = strongPassConfig ? strongPassConfig.config_value === 'true' : true;

        if (enforceStrong) {
          // Pelo menos 8 caracteres, 1 maiúscula, 1 minúscula, 1 número, 1 caractere especial
          const regex = /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[@$!%*?&#])[A-Za-z\d@$!%*?&#]{8,}$/;
          if (!regex.test(password)) {
            sendError(res, 'A senha deve possuir pelo menos 8 caracteres, contendo pelo menos uma letra maiúscula, uma letra minúscula, um número e um caractere especial.', null, 400);
            return;
          }
        } else if (password.length < 8) {
          sendError(res, 'A senha deve possuir pelo menos 8 caracteres.', null, 400);
          return;
        }

        const salt = await bcrypt.genSalt(12);
        passwordHash = await bcrypt.hash(password, salt);
      }

      // 2. Inserir usuário diretamente como ATIVO
      const [userId] = await db('users').insert({
        name,
        email,
        login,
        password_hash: passwordHash,
        auth_type,
        status: 'ATIVO',
        position: position || null,
        department: department || null
      });

      // 3. Associar Business Units se fornecidas
      if (Array.isArray(businessUnits) && businessUnits.length > 0) {
        const mappings = businessUnits.map((bu: any) => ({
          user_id: userId,
          business_unit_id: parseInt(bu.business_unit_id, 10),
          role_id: parseInt(bu.role_id, 10)
        }));
        await db('user_business_units').insert(mappings);
      }

      // 4. Registrar auditoria
      await AuditService.log({
        actorUserId: actorId,
        targetUserId: userId,
        action: 'criacao_usuario',
        entity: 'users',
        recordId: userId,
        result: 'SUCCESS',
        ipAddress: req.ip,
        userAgent: req.get('user-agent'),
        newValues: { name, email, login, auth_type, status: 'ATIVO', position, department, businessUnits }
      });

      sendSuccess(res, { userId }, 'Usuário criado com sucesso por administração direta.', 201);
    } catch (err: any) {
      sendError(res, err.message || 'Erro ao criar usuário.');
    }
  }
}
