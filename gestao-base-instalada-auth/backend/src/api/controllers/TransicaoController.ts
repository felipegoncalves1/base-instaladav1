import { Response } from 'express';
import { CICLO_STATUS_LABELS } from '../../types/CicloStatus';
import { CicloStateMachine } from '../../services/CicloStateMachine';
import { OperationalScopeService } from '../../services/OperationalScopeService';
import { BaseInstaladaService } from '../../services/BaseInstaladaService';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import db from '../../config/db';

// ─── Controller ───────────────────────────────────────────────────────────────

export class TransicaoController {

  /**
   * POST /v1/base-instalada/:id/transicionar-status
   * Thin HTTP wrapper around BaseInstaladaService.transicionarStatusCiclo.
   */
  static async transicionarStatus(req: AuthenticatedRequest, res: Response): Promise<void> {
    const id      = Number(req.params.id);
    const buId    = req.activeBusinessUnitId!;
    const actorId = req.user!.id;

    if (!id || isNaN(id)) {
      res.status(400).json({ success: false, message: 'ID inválido.' });
      return;
    }

    const {
      status: targetStatus, motivo, justificativa, data_evento,
      nf_devolucao_numero, nf_devolucao_serie, nf_devolucao_data_emissao,
      nf_devolucao_chave_acesso, nf_devolucao_xml,
      nf_devolucao_filial_entrada_id, nf_devolucao_observacao,
    } = req.body as {
      status?: string;
      motivo?: string;
      justificativa?: string;
      data_evento?: string;
      nf_devolucao_numero?: string;
      nf_devolucao_serie?: string;
      nf_devolucao_data_emissao?: string;
      nf_devolucao_chave_acesso?: string;
      nf_devolucao_xml?: string;
      nf_devolucao_filial_entrada_id?: number;
      nf_devolucao_observacao?: string;
    };

    if (!targetStatus) {
      res.status(400).json({ success: false, message: 'O campo "status" é obrigatório.' });
      return;
    }

    try {
      const scope = await OperationalScopeService.getUserOperationalScope(actorId, buId);

      const result = await BaseInstaladaService.transicionarStatusCiclo(
        id, buId,
        {
          status: targetStatus, motivo, justificativa, data_evento,
          nf_devolucao_numero, nf_devolucao_serie, nf_devolucao_data_emissao,
          nf_devolucao_chave_acesso, nf_devolucao_xml,
          nf_devolucao_filial_entrada_id, nf_devolucao_observacao,
        },
        scope, actorId
      );

      res.json({
        success: true,
        data: {
          id,
          status:              result.status,
          status_label:        CICLO_STATUS_LABELS[result.status] ?? result.status,
          situacao:            result.situacao,
          proximas_transicoes: result.proximas_transicoes,
        },
      });
    } catch (err: any) {
      if (err.status) {
        res.status(err.status).json({ success: false, message: err.message });
        return;
      }
      console.error('[TransicaoController] Erro ao transicionar status:', err);
      res.status(500).json({ success: false, message: 'Erro ao processar a transição de status.' });
    }
  }

  /**
   * GET /v1/base-instalada/:id/proximas-transicoes
   * Returns the list of allowed next transitions with requirements.
   */
  static async getProximasTransicoes(req: AuthenticatedRequest, res: Response): Promise<void> {
    const id      = Number(req.params.id);
    const buId    = req.activeBusinessUnitId!;
    const actorId = req.user!.id;

    if (!id || isNaN(id)) {
      res.status(400).json({ success: false, message: 'ID inválido.' });
      return;
    }

    try {
      const scope = await OperationalScopeService.getUserOperationalScope(actorId, buId);

      const row = await db('base_instalada_ciclos')
        .where({ id, business_unit_id: buId })
        .whereNull('deleted_at')
        .first();

      if (!row) {
        res.status(404).json({ success: false, message: 'Ciclo não encontrado.' });
        return;
      }

      if (scope.accessMode === 'PROJECT_RESTRICTED' && row.projeto_id !== null) {
        if (!scope.allowedProjectIds.includes(Number(row.projeto_id))) {
          res.status(403).json({ success: false, message: 'Acesso não autorizado a este ciclo.' });
          return;
        }
      }

      const proximasTransicoes = CicloStateMachine.getNextTransitions(row.status, row);

      res.json({
        success: true,
        data: {
          id,
          status:              row.status,
          status_label:        CICLO_STATUS_LABELS[row.status] ?? row.status,
          proximas_transicoes: proximasTransicoes,
        },
      });
    } catch (err: any) {
      console.error('[TransicaoController] Erro ao buscar próximas transições:', err);
      res.status(500).json({ success: false, message: 'Erro ao buscar próximas transições.' });
    }
  }

  /**
   * GET /v1/base-instalada/:id/status-history
   * Returns the ciclo_status_history for the given ciclo.
   */
  static async getStatusHistory(req: AuthenticatedRequest, res: Response): Promise<void> {
    const id      = Number(req.params.id);
    const buId    = req.activeBusinessUnitId!;
    const actorId = req.user!.id;

    if (!id || isNaN(id)) {
      res.status(400).json({ success: false, message: 'ID inválido.' });
      return;
    }

    try {
      const scope = await OperationalScopeService.getUserOperationalScope(actorId, buId);

      const ciclo = await db('base_instalada_ciclos')
        .where({ id, business_unit_id: buId })
        .whereNull('deleted_at')
        .first('id', 'projeto_id', 'status');

      if (!ciclo) {
        res.status(404).json({ success: false, message: 'Ciclo não encontrado.' });
        return;
      }

      if (scope.accessMode === 'PROJECT_RESTRICTED' && ciclo.projeto_id !== null) {
        if (!scope.allowedProjectIds.includes(Number(ciclo.projeto_id))) {
          res.status(403).json({ success: false, message: 'Acesso não autorizado a este ciclo.' });
          return;
        }
      }

      const history = await db('ciclo_status_history as csh')
        .leftJoin('users as u', 'u.id', 'csh.changed_by')
        .where('csh.ciclo_id', id)
        .where('csh.business_unit_id', buId)
        .orderBy('csh.changed_at', 'asc')
        .select(
          'csh.id',
          'csh.status_anterior',
          'csh.status_novo',
          'csh.motivo',
          'csh.justificativa',
          'csh.changed_at',
          db.raw(`CONCAT(IFNULL(u.nome, ''), ' (', IFNULL(u.username, ''), ')') as changed_by_name`),
          db.raw(`JSON_EXTRACT(csh.metadata_json, '$.cicloCodigo') as ciclo_codigo`)
        );

      const enriched = history.map((h: any) => ({
        ...h,
        status_anterior_label: h.status_anterior ? (CICLO_STATUS_LABELS[h.status_anterior] ?? h.status_anterior) : null,
        status_novo_label:     CICLO_STATUS_LABELS[h.status_novo] ?? h.status_novo,
      }));

      res.json({ success: true, data: enriched });
    } catch (err: any) {
      console.error('[TransicaoController] Erro ao buscar histórico de status:', err);
      res.status(500).json({ success: false, message: 'Erro ao buscar histórico de status.' });
    }
  }
}
