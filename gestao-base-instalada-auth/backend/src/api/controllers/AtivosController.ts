import { Response } from 'express';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { sendSuccess, sendServiceError } from '../utils/response';
import { AtivosService } from '../../services/AtivosService';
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

function actorId(req: AuthenticatedRequest): number { return req.user?.id ?? 1; }
function buId(req: AuthenticatedRequest): number { return req.activeBusinessUnitId!; }

function handleError(res: Response, err: any): void {
  sendServiceError(res, err, 'Erro interno.');
}

export class AtivosController {
  static async listAtivos(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const result = await AtivosService.listAtivos(buId(req), {
        page: parseOptionalInt(req.query.page),
        pageSize: parseOptionalInt(req.query.pageSize),
        search: req.query.search as string | undefined,
        status: req.query.status as string | undefined,
        sort: req.query.sort as string | undefined,
        fabricante_id: parseOptionalInt(req.query.fabricante_id),
        tecnologia_id: parseOptionalInt(req.query.tecnologia_id),
        modelo_id: parseOptionalInt(req.query.modelo_id),
        tipo_ativo_id: parseOptionalInt(req.query.tipo_ativo_id),
        numero_serie: req.query.numero_serie as string | undefined,
        patrimonio: req.query.patrimonio as string | undefined,
        codigo_terceiros: req.query.codigo_terceiros as string | undefined
      });
      sendSuccess(res, result, 'Ativos listados com sucesso.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async getAtivo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const data = await AtivosService.getAtivoById(parseId(req.params.id), buId(req));
      await attachVersion(db, 'ativos', data as any); // versão para o conflito de edição
      sendSuccess(res, data, 'Ativo carregado.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async createAtivo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const { descricao, codigo_terceiros, numero_serie, numero_serie_logico, patrimonio, fabricante_id, tecnologia_id, modelo_id, tipo_ativo_id, status, version } = req.body;
      const result = await AtivosService.createAtivo(
        buId(req),
        {
          descricao,
          codigo_terceiros,
          numero_serie,
          numero_serie_logico,
          patrimonio,
          fabricante_id: fabricante_id !== undefined ? parseInt(String(fabricante_id), 10) : undefined as any,
          tecnologia_id: tecnologia_id !== undefined ? parseInt(String(tecnologia_id), 10) : undefined as any,
          modelo_id: modelo_id !== undefined ? parseInt(String(modelo_id), 10) : undefined as any,
          tipo_ativo_id: tipo_ativo_id !== undefined ? parseInt(String(tipo_ativo_id), 10) : undefined as any,
          status
        },
        actorId(req),
        req.ip,
        req.get('user-agent')
      );
      sendSuccess(res, result, 'Ativo criado com sucesso.', 201);
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async updateAtivo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const { descricao, codigo_terceiros, numero_serie, numero_serie_logico, patrimonio, fabricante_id, tecnologia_id, modelo_id, tipo_ativo_id, status, version } = req.body;
      await AtivosService.updateAtivo(
        parseId(req.params.id),
        buId(req),
        {
          descricao,
          codigo_terceiros,
          numero_serie,
          numero_serie_logico,
          patrimonio,
          fabricante_id: fabricante_id !== undefined ? parseInt(String(fabricante_id), 10) : undefined,
          tecnologia_id: tecnologia_id !== undefined ? parseInt(String(tecnologia_id), 10) : undefined,
          modelo_id: modelo_id !== undefined ? parseInt(String(modelo_id), 10) : undefined,
          tipo_ativo_id: tipo_ativo_id !== undefined ? parseInt(String(tipo_ativo_id), 10) : undefined,
          status,
          version, // conflito de edição
        } as any,
        actorId(req),
        req.ip,
        req.get('user-agent')
      );
      sendSuccess(res, null, 'Ativo atualizado com sucesso.');
    } catch (err: any) {
      handleError(res, err);
    }
  }

  static async deleteAtivo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      await AtivosService.deleteAtivo(
        parseId(req.params.id),
        buId(req),
        actorId(req),
        req.ip,
        req.get('user-agent')
      );
      sendSuccess(res, null, 'Ativo baixado com sucesso.');
    } catch (err: any) {
      handleError(res, err);
    }
  }
}
