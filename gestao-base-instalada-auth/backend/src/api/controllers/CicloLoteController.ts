import { Response } from 'express';
import { sendError, sendServiceError, sendSuccess } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { CicloLoteService, LoteError, parseIds, validarDadosEncerramento } from '../../services/CicloLoteService';

function fail(res: Response, err: unknown, fallback: string): void {
  if (err instanceof LoteError) {
    sendError(res, err.message, err.field ? [{ field: err.field, message: err.message }] : [], err.status, 'VALIDATION_ERROR');
    return;
  }
  sendServiceError(res, err, fallback);
}

export class CicloLoteController {
  /** POST /v1/base-instalada/encerrar-lote/previa — { ids } → o que vai acontecer com cada ciclo. */
  static async previa(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const ids = parseIds(req.body?.ids);
      sendSuccess(res, await CicloLoteService.previa(ids, req.activeBusinessUnitId!, req.operationalScope!));
    } catch (err) {
      fail(res, err, 'Não foi possível calcular o resumo do lote.');
    }
  }

  /** POST /v1/base-instalada/encerrar-lote — { ids, statusFinal, motivoEncerramento, observacao?, nf_devolucao? } */
  static async executar(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const ids = parseIds(req.body?.ids);
      const dados = validarDadosEncerramento(req.body ?? {});
      const result = await CicloLoteService.executar(
        ids, req.activeBusinessUnitId!, dados, req.operationalScope!, req.user!.id, req.ip, req.get('user-agent'),
      );
      sendSuccess(res, result, `${result.encerrados} ciclo(s) encerrado(s).`);
    } catch (err) {
      fail(res, err, 'Não foi possível encerrar os ciclos.');
    }
  }
}
