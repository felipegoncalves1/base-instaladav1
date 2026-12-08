import { Response } from 'express';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { IntegracaoEscopoService, EscopoContratadoPayload, httpStatusForImportStatus } from '../../services/IntegracaoEscopoService';
import { AuditService } from '../../services/AuditService';
import { sendSuccess, sendError, sendServiceError } from '../utils/response';

const MAX_ITEMS = 500;

export const INTEGRATION_SCOPE_ERROR_MESSAGE = 'Erro interno ao processar escopo contratado.';
export const INTEGRATION_SCOPE_ERROR_CODE = 'INTEGRATION_SCOPE_ERROR';

/** Erro do mysql2/driver (mesma regra do `sendServiceError`). */
function isDriverError(err: any): boolean {
  return Boolean(err?.sqlMessage || err?.sqlState || (typeof err?.code === 'string' && /^(ER_|ECONN|ETIMEDOUT|PROTOCOL_)/.test(err.code)));
}

/**
 * Resposta de erro do recebimento. Erro de regra (status 4xx) mantém a mensagem e o
 * código; erro inesperado (sem status, 5xx ou do driver) responde 500 com a mensagem
 * padrão da rota e INTEGRATION_SCOPE_ERROR — o detalhe técnico fica no log do
 * servidor. Antes o 500 devolvia o texto e o código do driver (ex.: ER_NO_SUCH_TABLE).
 */
export function integrationFailureResponse(err: any): { status: number; message: string; code: string } {
  const rawStatus = Number(err?.status ?? err?.statusCode);
  const status = Number.isInteger(rawStatus) && rawStatus >= 400 && rawStatus < 600 ? rawStatus : 500;
  const driver = isDriverError(err);
  if (status < 500 && !driver && typeof err?.message === 'string' && err.message.trim()) {
    const code = typeof err?.code === 'string' && /^[A-Z][A-Z0-9_]+$/.test(err.code) ? err.code : INTEGRATION_SCOPE_ERROR_CODE;
    return { status, message: err.message, code };
  }
  console.error('[IntegracoesController] erro não tratado no recebimento:', err);
  return { status: 500, message: INTEGRATION_SCOPE_ERROR_MESSAGE, code: INTEGRATION_SCOPE_ERROR_CODE };
}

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

      // Mesmo status que o service grava em integration_logs.http_status.
      const httpStatus = httpStatusForImportStatus(result.status);

      // Item 85 (portabilidade): o 422 (todos os itens com erro) segue com o envelope
      // de sucesso — contrato já consumido pelo cliente da integração.
      sendSuccess(res, result, 'Escopo contratado processado com sucesso.', httpStatus);
    } catch (err: any) {
      const failure = integrationFailureResponse(err);
      await IntegracaoEscopoService.writeLog({
        businessUnitId,
        sourceSystem: body.sourceSystem,
        correlationId,
        idempotencyKey,
        httpStatus: failure.status,
        status: 'ERRO',
        requestSummary: `itens=${body.itens?.length ?? 0} externalId=${body.externalId ?? '-'}`,
        // Log técnico interno (mascarado): guarda o detalhe que a resposta não mostra.
        errorMessage: err?.message ?? 'Erro interno',
        startedAt,
      });
      sendError(res, failure.message, [], failure.status, failure.code);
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
      }, req.operationalScope);

      sendSuccess(res, result);
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao listar importações.');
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
      const record = await IntegracaoEscopoService.getImport(businessUnitId, importId, req.operationalScope);
      sendSuccess(res, record);
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao buscar importação.');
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
      const result = await IntegracaoEscopoService.getDiagnostico(businessUnitId, importId, req.operationalScope);
      sendSuccess(res, result);
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao gerar diagnóstico.');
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
      const result = await IntegracaoEscopoService.repararImportacao(businessUnitId, importId, actorId, ip, ua as string, req.operationalScope);
      sendSuccess(res, result);
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao reparar importação.');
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
      }, req.operationalScope);

      sendSuccess(res, result);
    } catch (err: any) {
      sendServiceError(res, err, 'Erro ao listar itens do escopo contratado.');
    }
  }
}
