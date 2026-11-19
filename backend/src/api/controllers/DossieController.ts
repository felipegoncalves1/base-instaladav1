import { Request, Response } from 'express';
import { DossieService } from '../../services/DossieService';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';

export class DossieController {

  static async getAtivoDossie(req: Request, res: Response) {
    try {
      const ativoId = Number(req.params.id);
      if (!ativoId || isNaN(ativoId)) return res.status(400).json({ error: 'ID de ativo inválido.' });

      const buId  = (req as AuthenticatedRequest).activeBusinessUnitId!;
      const scope = (req as AuthenticatedRequest).operationalScope!;

      const data = await DossieService.getAtivoDossie(ativoId, buId, scope);
      return res.json({ data });
    } catch (err: any) {
      if (err.status === 404) return res.status(404).json({ error: err.message });
      if (err.status === 403) return res.status(403).json({ error: err.message });
      console.error('[DossieController.getAtivoDossie]', err);
      return res.status(500).json({ error: 'Erro ao gerar dossiê do ativo.' });
    }
  }

  static async getContratoDossie(req: Request, res: Response) {
    try {
      const contratoId = Number(req.params.id);
      if (!contratoId || isNaN(contratoId)) return res.status(400).json({ error: 'ID de contrato inválido.' });

      const buId  = (req as AuthenticatedRequest).activeBusinessUnitId!;
      const scope = (req as AuthenticatedRequest).operationalScope!;

      const data = await DossieService.getContratoDossie(contratoId, buId, scope);
      return res.json({ data });
    } catch (err: any) {
      if (err.status === 404) return res.status(404).json({ error: err.message });
      if (err.status === 403) return res.status(403).json({ error: err.message });
      console.error('[DossieController.getContratoDossie]', err);
      return res.status(500).json({ error: 'Erro ao gerar dossiê do contrato.' });
    }
  }
}
