import { Response } from 'express';
import { sendSuccess, sendServiceError } from '../utils/response';
import { ClientesService } from '../../services/ClientesService';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import db from '../../config/db';
import { attachVersion } from '../../utils/concurrency';

export class ClientesController {
  static async listClientes(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const { page, pageSize, search, status, cnpj, codigo_terceiros, projeto_id, contrato_id, sort } = req.query as any;

      const result = await ClientesService.listClientes(buId, scope, {
        page: page ? Number(page) : undefined,
        pageSize: pageSize ? Number(pageSize) : undefined,
        search,
        status,
        cnpj,
        codigo_terceiros,
        projeto_id: projeto_id ? Number(projeto_id) : undefined,
        contrato_id: contrato_id ? Number(contrato_id) : undefined,
        sort
      });

      sendSuccess(res, result, 'Clientes listados com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao listar clientes.');
    }
  }

  static async getCliente(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const id = Number(req.params.id);

      const row = await ClientesService.getClienteById(id, buId, scope);
      await attachVersion(db, 'clientes', row as any); // versão para o conflito de edição
      sendSuccess(res, row, 'Cliente encontrado.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao buscar cliente.');
    }
  }

  static async createCliente(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const actorId = req.user!.id;

      const result = await ClientesService.createCliente(buId, req.body, scope, actorId, req.ip, req.get('user-agent'));
      sendSuccess(res, result, 'Cliente criado com sucesso.', 201);
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao criar cliente.');
    }
  }

  static async updateCliente(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const id = Number(req.params.id);
      const actorId = req.user!.id;

      await ClientesService.updateCliente(id, buId, req.body, scope, actorId, req.ip, req.get('user-agent'));
      sendSuccess(res, null, 'Cliente atualizado com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao atualizar cliente.');
    }
  }

  static async deleteCliente(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const id = Number(req.params.id);
      const actorId = req.user!.id;

      await ClientesService.deleteCliente(id, buId, scope, actorId, req.ip, req.get('user-agent'));
      sendSuccess(res, null, 'Cliente inativado com sucesso.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao inativar cliente.');
    }
  }

  // ─── Vínculos Projetos ───────────────────────────────────────────────────────

  static async listClienteProjetos(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const clienteId = Number(req.params.id);

      const result = await ClientesService.listClienteProjetos(clienteId, buId, scope);
      sendSuccess(res, result, 'Projetos do cliente listados.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao listar projetos do cliente.');
    }
  }

  static async addClienteProjeto(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const clienteId = Number(req.params.id);
      const projetoId = Number(req.params.projetoId);
      const actorId = req.user!.id;

      await ClientesService.addClienteProjeto(clienteId, projetoId, buId, scope, actorId, req.ip, req.get('user-agent'));
      sendSuccess(res, null, 'Vínculo cliente-projeto criado.', 201);
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao vincular projeto.');
    }
  }

  static async removeClienteProjeto(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const clienteId = Number(req.params.id);
      const projetoId = Number(req.params.projetoId);
      const actorId = req.user!.id;

      await ClientesService.removeClienteProjeto(clienteId, projetoId, buId, scope, actorId, req.ip, req.get('user-agent'));
      sendSuccess(res, null, 'Vínculo cliente-projeto removido.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao remover vínculo de projeto.');
    }
  }

  // ─── Vínculos Contratos ──────────────────────────────────────────────────────

  static async listClienteContratos(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const clienteId = Number(req.params.id);
      const projetoId = req.query.projeto_id ? Number(req.query.projeto_id) : undefined;

      const result = await ClientesService.listClienteContratos(clienteId, buId, scope, projetoId);
      sendSuccess(res, result, 'Contratos do cliente listados.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao listar contratos do cliente.');
    }
  }

  static async addClienteContrato(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const clienteId = Number(req.params.id);
      const contratoId = Number(req.params.contratoId);
      const actorId = req.user!.id;

      await ClientesService.addClienteContrato(clienteId, contratoId, buId, scope, actorId, req.ip, req.get('user-agent'));
      sendSuccess(res, null, 'Vínculo cliente-contrato criado.', 201);
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao vincular contrato.');
    }
  }

  static async removeClienteContrato(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope!;
      const clienteId = Number(req.params.id);
      const contratoId = Number(req.params.contratoId);
      const actorId = req.user!.id;

      await ClientesService.removeClienteContrato(clienteId, contratoId, buId, scope, actorId, req.ip, req.get('user-agent'));
      sendSuccess(res, null, 'Vínculo cliente-contrato removido.');
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao remover vínculo de contrato.');
    }
  }
}
