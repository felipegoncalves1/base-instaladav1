import { Response } from 'express';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { sendSuccess, sendError } from '../utils/response';
import { CadastrosAuxService } from '../../services/CadastrosAuxService';

function parseId(raw: string): number {
  const n = parseInt(raw, 10);
  if (isNaN(n) || n <= 0) throw Object.assign(new Error('ID inválido.'), { status: 400 });
  return n;
}

function parseOptionalInt(raw: unknown): number | undefined {
  if (raw === undefined || raw === null || raw === '') return undefined;
  const n = parseInt(String(raw), 10);
  return isNaN(n) ? undefined : n;
}

function actorId(req: AuthenticatedRequest): number {
  return req.user?.id ?? 1;
}

function buId(req: AuthenticatedRequest): number {
  return req.activeBusinessUnitId!;
}

function handleError(res: Response, err: any): void {
  const status = err?.status ?? 500;
  sendError(res, err.message || 'Erro interno.', null, status);
}

// ─── Fabricantes ─────────────────────────────────────────────────────────────

export class CadastrosAuxController {
  // FABRICANTES
  static async listFabricantes(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const result = await CadastrosAuxService.listFabricantes(buId(req), {
        page: parseOptionalInt(req.query.page),
        pageSize: parseOptionalInt(req.query.pageSize),
        search: req.query.search as string | undefined,
        status: req.query.status as string | undefined,
        sort: req.query.sort as string | undefined
      });
      sendSuccess(res, result, 'Fabricantes listados com sucesso.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async getFabricante(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const data = await CadastrosAuxService.getFabricanteById(parseId(req.params.id), buId(req));
      sendSuccess(res, data, 'Fabricante carregado.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async createFabricante(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const result = await CadastrosAuxService.createFabricante(
        buId(req), req.body.nome, req.body.codigo_terceiros, actorId(req), req.ip, req.get('user-agent')
      );
      sendSuccess(res, result, 'Fabricante criado com sucesso.', 201);
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async updateFabricante(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      await CadastrosAuxService.updateFabricante(
        parseId(req.params.id), buId(req),
        { nome: req.body.nome, status: req.body.status, codigo_terceiros: req.body.codigo_terceiros },
        actorId(req), req.ip, req.get('user-agent')
      );
      sendSuccess(res, null, 'Fabricante atualizado com sucesso.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async deleteFabricante(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      await CadastrosAuxService.deleteFabricante(
        parseId(req.params.id), buId(req), actorId(req), req.ip, req.get('user-agent')
      );
      sendSuccess(res, null, 'Fabricante inativado com sucesso.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  // TECNOLOGIAS
  static async listTecnologias(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const result = await CadastrosAuxService.listTecnologias(buId(req), {
        page: parseOptionalInt(req.query.page),
        pageSize: parseOptionalInt(req.query.pageSize),
        search: req.query.search as string | undefined,
        status: req.query.status as string | undefined,
        sort: req.query.sort as string | undefined
      });
      sendSuccess(res, result, 'Tecnologias listadas com sucesso.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async getTecnologia(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const data = await CadastrosAuxService.getTecnologiaById(parseId(req.params.id), buId(req));
      sendSuccess(res, data, 'Tecnologia carregada.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async createTecnologia(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const result = await CadastrosAuxService.createTecnologia(
        buId(req), req.body.nome, req.body.codigo_terceiros, actorId(req), req.ip, req.get('user-agent')
      );
      sendSuccess(res, result, 'Tecnologia criada com sucesso.', 201);
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async updateTecnologia(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      await CadastrosAuxService.updateTecnologia(
        parseId(req.params.id), buId(req),
        { nome: req.body.nome, status: req.body.status, codigo_terceiros: req.body.codigo_terceiros },
        actorId(req), req.ip, req.get('user-agent')
      );
      sendSuccess(res, null, 'Tecnologia atualizada com sucesso.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async deleteTecnologia(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      await CadastrosAuxService.deleteTecnologia(
        parseId(req.params.id), buId(req), actorId(req), req.ip, req.get('user-agent')
      );
      sendSuccess(res, null, 'Tecnologia inativada com sucesso.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  // TIPOS DE ATIVO
  static async listTiposAtivo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const result = await CadastrosAuxService.listTiposAtivo(buId(req), {
        page: parseOptionalInt(req.query.page),
        pageSize: parseOptionalInt(req.query.pageSize),
        search: req.query.search as string | undefined,
        status: req.query.status as string | undefined,
        sort: req.query.sort as string | undefined
      });
      sendSuccess(res, result, 'Tipos de ativo listados com sucesso.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async getTipoAtivo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const data = await CadastrosAuxService.getTipoAtivoById(parseId(req.params.id), buId(req));
      sendSuccess(res, data, 'Tipo de ativo carregado.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async createTipoAtivo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const result = await CadastrosAuxService.createTipoAtivo(
        buId(req), req.body.nome, req.body.codigo_terceiros, actorId(req), req.ip, req.get('user-agent')
      );
      sendSuccess(res, result, 'Tipo de ativo criado com sucesso.', 201);
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async updateTipoAtivo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      await CadastrosAuxService.updateTipoAtivo(
        parseId(req.params.id), buId(req),
        { nome: req.body.nome, status: req.body.status, codigo_terceiros: req.body.codigo_terceiros },
        actorId(req), req.ip, req.get('user-agent')
      );
      sendSuccess(res, null, 'Tipo de ativo atualizado com sucesso.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async deleteTipoAtivo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      await CadastrosAuxService.deleteTipoAtivo(
        parseId(req.params.id), buId(req), actorId(req), req.ip, req.get('user-agent')
      );
      sendSuccess(res, null, 'Tipo de ativo inativado com sucesso.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  // MODELOS DE ATIVO
  static async listModelosAtivo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const result = await CadastrosAuxService.listModelosAtivo(buId(req), {
        page: parseOptionalInt(req.query.page),
        pageSize: parseOptionalInt(req.query.pageSize),
        search: req.query.search as string | undefined,
        status: req.query.status as string | undefined,
        sort: req.query.sort as string | undefined,
        fabricante_id: parseOptionalInt(req.query.fabricante_id),
        tecnologia_id: parseOptionalInt(req.query.tecnologia_id),
        tipo_ativo_id: parseOptionalInt(req.query.tipo_ativo_id)
      });
      sendSuccess(res, result, 'Modelos de ativo listados com sucesso.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async getModeloAtivo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const data = await CadastrosAuxService.getModeloAtivoById(parseId(req.params.id), buId(req));
      sendSuccess(res, data, 'Modelo de ativo carregado.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async createModeloAtivo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const { fabricante_id, tecnologia_id, tipo_ativo_id, nome, part_number, codigo_terceiros, descricao } = req.body;
      const result = await CadastrosAuxService.createModeloAtivo(
        buId(req),
        {
          fabricante_id: parseInt(fabricante_id, 10),
          tecnologia_id: tecnologia_id ? parseInt(tecnologia_id, 10) : null,
          tipo_ativo_id: parseInt(tipo_ativo_id, 10),
          nome,
          part_number,
          codigo_terceiros,
          descricao
        },
        actorId(req), req.ip, req.get('user-agent')
      );
      sendSuccess(res, result, 'Modelo de ativo criado com sucesso.', 201);
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async updateModeloAtivo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const { fabricante_id, tecnologia_id, tipo_ativo_id, nome, part_number, codigo_terceiros, descricao, status } = req.body;
      await CadastrosAuxService.updateModeloAtivo(
        parseId(req.params.id), buId(req),
        {
          fabricante_id: fabricante_id !== undefined ? parseInt(fabricante_id, 10) : undefined,
          tecnologia_id: tecnologia_id !== undefined ? (tecnologia_id ? parseInt(tecnologia_id, 10) : null) : undefined,
          tipo_ativo_id: tipo_ativo_id !== undefined ? parseInt(tipo_ativo_id, 10) : undefined,
          nome,
          part_number,
          codigo_terceiros,
          descricao,
          status
        },
        actorId(req), req.ip, req.get('user-agent')
      );
      sendSuccess(res, null, 'Modelo de ativo atualizado com sucesso.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async deleteModeloAtivo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      await CadastrosAuxService.deleteModeloAtivo(
        parseId(req.params.id), buId(req), actorId(req), req.ip, req.get('user-agent')
      );
      sendSuccess(res, null, 'Modelo de ativo inativado com sucesso.');
    } catch (err: any) {
      handleError(res, err);
    }
  }
}
