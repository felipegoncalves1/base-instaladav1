import { Response } from 'express';
import db from '../../config/db';
import { DanfeService } from '../../services/DanfeService';
import { OperationalScopeService } from '../../services/OperationalScopeService';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';

export class DanfeController {

  /**
   * GET /v1/base-instalada/:id/danfe
   * Gera e retorna o PDF DANFE a partir do XML armazenado no ciclo.
   */
  static async getDanfe(req: AuthenticatedRequest, res: Response): Promise<void> {
    const id = Number(req.params.id);
    const buId = req.activeBusinessUnitId!;
    const userId = req.user!.id;

    if (!id || isNaN(id)) {
      res.status(400).json({ success: false, message: 'ID do ciclo inválido.' });
      return;
    }

    try {
      const scope = await OperationalScopeService.getUserOperationalScope(userId, buId);

      const row = await db('base_instalada_ciclos as bic')
        .where('bic.id', id)
        .where('bic.business_unit_id', buId)
        .whereNull('bic.deleted_at')
        .select('bic.id', 'bic.ciclo_codigo', 'bic.xml_nf', 'bic.projeto_id')
        .first();

      if (!row) {
        res.status(404).json({ success: false, message: 'Ciclo não encontrado.' });
        return;
      }

      // Check PROJECT_RESTRICTED access
      if (scope.accessMode === 'PROJECT_RESTRICTED' && row.projeto_id !== null) {
        if (!scope.allowedProjectIds.includes(Number(row.projeto_id))) {
          res.status(403).json({ success: false, message: 'Acesso não autorizado a este ciclo.' });
          return;
        }
      }

      if (!row.xml_nf) {
        res.status(404).json({ success: false, message: 'Este ciclo não possui XML da NF-e armazenado.' });
        return;
      }

      const pdf = await DanfeService.generateDanfePdf(row.xml_nf);

      const filename = `DANFE-${row.ciclo_codigo ?? id}.pdf`;
      res.setHeader('Content-Type', 'application/pdf');
      res.setHeader('Content-Disposition', `inline; filename="${filename}"`);
      res.setHeader('Content-Length', pdf.length);
      res.send(pdf);
    } catch (err: any) {
      if (err.status === 400) {
        res.status(400).json({ success: false, message: err.message });
        return;
      }
      console.error('[DanfeController] Erro ao gerar DANFE:', err);
      res.status(500).json({ success: false, message: 'Erro ao gerar o DANFE.' });
    }
  }

  /**
   * POST /v1/danfe/preview
   * Gera DANFE a partir de XML enviado no body (sem salvar).
   * Útil para preview antes de associar ao ciclo.
   */
  static async previewDanfe(req: Request, res: Response): Promise<void> {
    const { xml } = req.body as { xml?: string };

    // typeof: com {"xml": 5} o .trim() lançava fora do try e derrubava o processo
    if (typeof xml !== 'string' || !xml.trim()) {
      res.status(400).json({ success: false, message: 'XML da NF-e é obrigatório.' });
      return;
    }

    try {
      const pdf = await DanfeService.generateDanfePdf(xml);

      res.setHeader('Content-Type', 'application/pdf');
      res.setHeader('Content-Disposition', 'inline; filename="DANFE-preview.pdf"');
      res.setHeader('Content-Length', pdf.length);
      res.send(pdf);
    } catch (err: any) {
      if (err.status === 400) {
        res.status(400).json({ success: false, message: err.message });
        return;
      }
      res.status(500).json({ success: false, message: 'Erro ao gerar o DANFE.' });
    }
  }

  /**
   * POST /v1/danfe/parse
   * Extrai campos do XML da NF-e sem gerar PDF. Usado pelo frontend para auto-preencher formulário.
   */
  static async parseNfe(req: Request, res: Response): Promise<void> {
    const { xml } = req.body as { xml?: string };

    // typeof: com {"xml": 5} o .trim() lançava fora do try e derrubava o processo
    if (typeof xml !== 'string' || !xml.trim()) {
      res.status(400).json({ success: false, message: 'XML da NF-e é obrigatório.' });
      return;
    }

    try {
      const data = DanfeService.parseNfeXml(xml);
      res.json({ success: true, data });
    } catch (err: any) {
      if (err.status === 400) {
        res.status(400).json({ success: false, message: err.message });
        return;
      }
      res.status(500).json({ success: false, message: 'Erro ao processar o XML.' });
    }
  }
}
