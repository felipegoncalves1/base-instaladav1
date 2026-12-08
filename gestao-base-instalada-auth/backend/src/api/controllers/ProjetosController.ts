import { Response } from 'express';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { sendSuccess, sendServiceError } from '../utils/response';
import { ProjetosService } from '../../services/ProjetosService';
import db from '../../config/db';
import { attachVersion } from '../../utils/concurrency';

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

function parseClienteIds(raw: unknown): number[] | undefined {
  if (raw === undefined || raw === null) return undefined;
  if (!Array.isArray(raw)) return undefined;
  return raw.map(Number).filter(n => !isNaN(n) && n > 0);
}

function actorId(req: AuthenticatedRequest): number { return req.user?.id ?? 1; }
function buId(req: AuthenticatedRequest): number { return req.activeBusinessUnitId!; }

function handleError(res: Response, err: any): void {
  sendServiceError(res, err, 'Erro interno.');
}

export class ProjetosController {
  static async listProjetos(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const result = await ProjetosService.listProjetos(buId(req), {
        page: parseOptionalInt(req.query.page),
        pageSize: parseOptionalInt(req.query.pageSize),
        search: req.query.search as string | undefined,
        status: req.query.status as string | undefined,
        segmento: req.query.segmento as string | undefined,
        codigo_projeto: req.query.codigo_projeto as string | undefined,
        data_inicio: req.query.data_inicio as string | undefined,
        data_fim: req.query.data_fim as string | undefined,
        sort: req.query.sort as string | undefined
      });
      sendSuccess(res, result, 'Projetos listados com sucesso.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async getProjeto(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const data = await ProjetosService.getProjetoById(parseId(req.params.id), buId(req));
      await attachVersion(db, 'projetos', data as any); // versão para o conflito de edição
      sendSuccess(res, data, 'Projeto carregado.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async getProjetoClientes(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const data = await ProjetosService.getProjetoClientes(parseId(req.params.id), buId(req));
      sendSuccess(res, data, 'Clientes do projeto carregados.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async createProjeto(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const { codigo_projeto, nome_projeto, descricao, segmento, data_inicio, data_fim, status, clienteIds } = req.body;
      const result = await ProjetosService.createProjeto(
        buId(req),
        { codigo_projeto, nome_projeto, descricao, segmento, data_inicio, data_fim, status, clienteIds: parseClienteIds(clienteIds) },
        actorId(req),
        req.ip,
        req.get('user-agent')
      );
      sendSuccess(res, result, 'Projeto criado com sucesso.', 201);
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async updateProjeto(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const { codigo_projeto, nome_projeto, descricao, segmento, data_inicio, data_fim, status, clienteIds, version } = req.body;
      await ProjetosService.updateProjeto(
        parseId(req.params.id),
        buId(req),
        { codigo_projeto, nome_projeto, descricao, segmento, data_inicio, data_fim, status, clienteIds: parseClienteIds(clienteIds), version } as any, // version: conflito de edição
        actorId(req),
        req.ip,
        req.get('user-agent')
      );
      sendSuccess(res, null, 'Projeto atualizado com sucesso.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async deleteProjeto(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      await ProjetosService.deleteProjeto(
        parseId(req.params.id),
        buId(req),
        actorId(req),
        req.ip,
        req.get('user-agent')
      );
      sendSuccess(res, null, 'Projeto cancelado com sucesso.');
    } catch (err: any) {
      handleError(res, err);
    }
  }
}
