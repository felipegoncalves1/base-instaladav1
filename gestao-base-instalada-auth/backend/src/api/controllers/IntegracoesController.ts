import { Response } from 'express';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { IntegracaoEscopoService, EscopoContratadoPayload } from '../../services/IntegracaoEscopoService';
import { AuditService } from '../../services/AuditService';
import { sendSuccess, sendError } from '../utils/response';

const MAX_ITEMS = 500;

export class IntegracoesController {

  // POST /api/v1/integracoes/escopo-contratado
  static async receberEscopoContratado(req: AuthenticatedRequest, res: Response): Promise<void> {
    const startedAt = new Date();
    const businessUnitId = parseInt(req.headers['x-business-unit-id'] as string, 10);
    const actorId = req.user!.id;
    const ip = AuditService.normalizeIp(req.ip ?? req.socket?.remoteAddress);
    const ua = req.headers['user-agent'] ?? null;

    const correlationId = req.correlationId || (req.headers['x-correlation-id'] as string) || undefined;
    const idempotencyKey = (req.headers['idempotency-key'] as string) || undefined;

    const body = req.body as EscopoContratadoPayload;

    // Structural validation
    if (!body || typeof body !== 'object') {
      sendError(res, 'Payload inválido.', null, 400);
      return;
    }
    if (!body.sourceSystem || typeof body.sourceSystem !== 'string') {
      sendError(res, 'sourceSystem é obrigatório.', null, 400);
      return;
    }
    if (!body.itens || !Array.isArray(body.itens) || body.itens.length === 0) {
      sendError(res, 'itens é obrigatório e não pode estar vazio.', null, 400);
      return;
    }
    if (body.itens.length > MAX_ITEMS) {
      sendError(res, `O lote excede o limite de ${MAX_ITEMS} itens por chamada.`, null, 400);
      return;
    }
    if (!body.cliente || typeof body.cliente !== 'object') {
      sendError(res, 'cliente é obrigatório.', null, 400);
      return;
    }
    if (!body.projeto || typeof body.projeto !== 'object') {
      sendError(res, 'projeto é obrigatório.', null, 400);
      return;
    }
    if (!body.projeto.codigoProjeto || !body.projeto.nomeProjeto) {
      sendError(res, 'projeto.codigoProjeto e projeto.nomeProjeto são obrigatórios.', null, 400);
      return;
    }

    try {
      const result = await IntegracaoEscopoService.processarEscopoContratado(
        businessUnitId,
        actorId,
        ip,
        ua as string,
        { correlationId, idempotencyKey },
        body,
      );

      const httpStatus = result.status === 'IGNORADO_POR_IDEMPOTENCIA' ? 200
        : result.status === 'ERRO' ? 422
        : result.status === 'PROCESSADO_COM_ERROS' ? 207
        : 201;

      sendSuccess(res, result, 'Escopo contratado processado com sucesso.', httpStatus);
    } catch (err: any) {
      await IntegracaoEscopoService.writeLog({
        businessUnitId,
        sourceSystem: body.sourceSystem,
        correlationId,
        idempotencyKey,
        httpStatus: err?.status ?? 500,
        status: 'ERRO',
        requestSummary: `itens=${body.itens?.length ?? 0} externalId=${body.externalId ?? '-'}`,
        errorMessage: err?.message ?? 'Erro interno',
        startedAt,
      });
      sendError(
        res,
        err?.message ?? 'Erro interno ao processar escopo contratado.',
        [],
        err?.status ?? 500,
        err?.code ?? 'INTEGRATION_SCOPE_ERROR',
      );
    }
  }

  // GET /api/v1/integracoes/importacoes
  static async listImports(req: AuthenticatedRequest, res: Response): Promise<void> {
    const businessUnitId = parseInt(req.headers['x-business-unit-id'] as string, 10);

    try {
      const result = await IntegracaoEscopoService.listImports(businessUnitId, {
        page: req.query.page ? Number(req.query.page) : undefined,
        pageSize: req.query.pageSize ? Number(req.query.pageSize) : undefined,
        flowType: req.query.flow_type as string,
        sourceSystem: req.query.source_system as string,
        externalId: req.query.external_id as string,
        status: req.query.status as string,
        dataInicio: req.query.data_inicio as string,
        dataFim: req.query.data_fim as string,
      });

      sendSuccess(res, result);
    } catch (err: any) {
      sendError(res, err?.message ?? 'Erro ao listar importações.', null, err?.status ?? 500);
    }
  }

  // GET /api/v1/integracoes/importacoes/:id
  static async getImport(req: AuthenticatedRequest, res: Response): Promise<void> {
    const businessUnitId = parseInt(req.headers['x-business-unit-id'] as string, 10);
    const importId = parseInt(req.params.id, 10);

    if (!importId) {
      sendError(res, 'ID inválido.', null, 400);
      return;
    }

    try {
      const record = await IntegracaoEscopoService.getImport(businessUnitId, importId);
      sendSuccess(res, record);
    } catch (err: any) {
      sendError(res, err?.message ?? 'Erro ao buscar importação.', null, err?.status ?? 500);
    }
  }

  // GET /api/v1/integracoes/importacoes/:id/diagnostico
  static async getDiagnostico(req: AuthenticatedRequest, res: Response): Promise<void> {
    const businessUnitId = parseInt(req.headers['x-business-unit-id'] as string, 10);
    const importId = parseInt(req.params.id, 10);

    if (!importId) {
      sendError(res, 'ID inválido.', null, 400);
      return;
    }

    try {
      const result = await IntegracaoEscopoService.getDiagnostico(businessUnitId, importId);
      sendSuccess(res, result);
    } catch (err: any) {
      sendError(res, err?.message ?? 'Erro ao gerar diagnóstico.', null, err?.status ?? 500);
    }
  }

  // POST /api/v1/integracoes/importacoes/:id/reparar
  static async repararImportacao(req: AuthenticatedRequest, res: Response): Promise<void> {
    const businessUnitId = parseInt(req.headers['x-business-unit-id'] as string, 10);
    const importId = parseInt(req.params.id, 10);
    const actorId = req.user!.id;
    const ip = AuditService.normalizeIp(req.ip ?? req.socket?.remoteAddress);
    const ua = req.headers['user-agent'] ?? '';

    if (!importId) {
      sendError(res, 'ID inválido.', null, 400);
      return;
    }

    try {
      const result = await IntegracaoEscopoService.repararImportacao(businessUnitId, importId, actorId, ip, ua as string);
      sendSuccess(res, result);
    } catch (err: any) {
      sendError(res, err?.message ?? 'Erro ao reparar importação.', null, err?.status ?? 500);
    }
  }

  // GET /api/v1/integracoes/escopo-contratado/itens
  static async listEscopoItens(req: AuthenticatedRequest, res: Response): Promise<void> {
    const businessUnitId = parseInt(req.headers['x-business-unit-id'] as string, 10);

    try {
      const result = await IntegracaoEscopoService.listEscopoItens(businessUnitId, {
        page: req.query.page ? Number(req.query.page) : undefined,
        pageSize: req.query.pageSize ? Number(req.query.pageSize) : undefined,
        importId: req.query.import_id ? Number(req.query.import_id) : undefined,
        clienteId: req.query.cliente_id ? Number(req.query.cliente_id) : undefined,
        projetoId: req.query.projeto_id ? Number(req.query.projeto_id) : undefined,
        contratoId: req.query.contrato_id ? Number(req.query.contrato_id) : undefined,
        localidadeId: req.query.localidade_id ? Number(req.query.localidade_id) : undefined,
        modeloAtivoId: req.query.modelo_ativo_id ? Number(req.query.modelo_ativo_id) : undefined,
        status: req.query.status as string,
        search: req.query.search as string,
      });

      sendSuccess(res, result);
    } catch (err: any) {
      sendError(res, err?.message ?? 'Erro ao listar itens do escopo contratado.', null, err?.status ?? 500);
    }
  }
}
