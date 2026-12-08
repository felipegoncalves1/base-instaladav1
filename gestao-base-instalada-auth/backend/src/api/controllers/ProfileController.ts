import { Response } from 'express';
import { sendError, sendSuccess } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import { parsePreferencesChange, PreferencesError, UserPreferencesService } from '../../services/UserPreferencesService';
import { parsePhotoDataUrl, ProfilePhotoService } from '../../services/ProfilePhotoService';
import {
  ListPreferencesService, parseKey, parseSavedFilterInput, parseTablePreference,
} from '../../services/ListPreferencesService';

// ─── Personalização da própria conta (/auth/me/...) ──────────────────────────
// Só a pessoa logada altera a própria conta: o id vem do token, nunca do corpo.

const meta = (req: AuthenticatedRequest) => ({ ip: req.ip, userAgent: req.get('user-agent') });

const CODE_BY_STATUS: Record<number, string> = { 404: 'NOT_FOUND', 409: 'CONFLICT', 503: 'MIGRATION_PENDING' };

function fail(res: Response, err: unknown, fallback: string): void {
  if (err instanceof PreferencesError) {
    sendError(res, err.message, err.details, err.status, CODE_BY_STATUS[err.status] ?? 'VALIDATION_ERROR');
    return;
  }
  console.error(`[ProfileController] ${fallback}`, err);
  sendError(res, fallback, null, 500, 'INTERNAL_ERROR');
}

export class ProfileController {
  /** PUT /auth/me/preferences — grava só os campos informados. */
  public static async updatePreferences(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const change = parsePreferencesChange(req.body);
      const preferences = await UserPreferencesService.update(req.user!.id, change, meta(req));
      sendSuccess(res, preferences, 'Preferências salvas.');
    } catch (err) {
      fail(res, err, 'Erro ao salvar as preferências.');
    }
  }

  /** GET /auth/me/photo — a imagem (o endereço leva ?v=versão; pode ficar no cache do navegador). */
  public static async getPhoto(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const photo = await ProfilePhotoService.get(req.user!.id);
      if (!photo) {
        sendError(res, 'Sem foto do perfil.', null, 404, 'NOT_FOUND');
        return;
      }
      res.setHeader('Content-Type', photo.mimeType);
      res.setHeader('Content-Length', String(photo.content.length));
      res.setHeader('Cache-Control', 'private, max-age=31536000, immutable');
      res.setHeader('ETag', `"${photo.version}"`);
      res.setHeader('X-Content-Type-Options', 'nosniff');
      res.status(200).end(photo.content);
    } catch (err) {
      fail(res, err, 'Erro ao carregar a foto do perfil.');
    }
  }

  /** PUT /auth/me/photo — corpo { image: "data:image/webp;base64,..." }. */
  public static async uploadPhoto(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const photo = parsePhotoDataUrl(req.body?.image);
      const saved = await ProfilePhotoService.save(req.user!.id, photo, meta(req));
      sendSuccess(res, saved, 'Foto do perfil salva.');
    } catch (err) {
      fail(res, err, 'Erro ao salvar a foto do perfil.');
    }
  }

  // ── Preferências de tabela (colunas ocultas, densidade) ─────────────────────

  /** GET /auth/me/table-preferences — { [tableKey]: { hiddenColumns, density } } */
  public static async getTablePreferences(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      sendSuccess(res, await ListPreferencesService.getTablePreferences(req.user!.id));
    } catch (err) {
      fail(res, err, 'Erro ao carregar as preferências das tabelas.');
    }
  }

  /** PUT /auth/me/table-preferences/:tableKey — corpo { hiddenColumns: string[], density } */
  public static async saveTablePreference(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const key = parseKey(req.params.tableKey, 'tableKey');
      const pref = parseTablePreference(req.body);
      sendSuccess(res, await ListPreferencesService.saveTablePreference(req.user!.id, key, pref), 'Preferências da tabela salvas.');
    } catch (err) {
      fail(res, err, 'Erro ao salvar as preferências da tabela.');
    }
  }

  // ── Filtros salvos ───────────────────────────────────────────────────────────

  /** GET /auth/me/saved-filters?screen=chave */
  public static async listSavedFilters(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const screen = req.query.screen ? parseKey(req.query.screen, 'screen') : undefined;
      sendSuccess(res, await ListPreferencesService.listSavedFilters(req.user!.id, screen));
    } catch (err) {
      fail(res, err, 'Erro ao carregar os filtros salvos.');
    }
  }

  /** POST /auth/me/saved-filters — corpo { screen, name, query, isDefault? } */
  public static async createSavedFilter(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const screen = parseKey(req.body?.screen, 'screen');
      const input = parseSavedFilterInput(req.body) as { name: string; query: string; isDefault?: boolean };
      sendSuccess(res, await ListPreferencesService.createSavedFilter(req.user!.id, screen, input), 'Filtro salvo.', 201);
    } catch (err) {
      fail(res, err, 'Erro ao salvar o filtro.');
    }
  }

  /** PUT /auth/me/saved-filters/:id — renomear, trocar a consulta ou marcar como padrão. */
  public static async updateSavedFilter(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const id = Number(req.params.id);
      if (!Number.isInteger(id) || id <= 0) throw new PreferencesError('Filtro salvo não encontrado.', 404);
      const change = parseSavedFilterInput(req.body, true);
      sendSuccess(res, await ListPreferencesService.updateSavedFilter(req.user!.id, id, change), 'Filtro atualizado.');
    } catch (err) {
      fail(res, err, 'Erro ao atualizar o filtro.');
    }
  }

  /** DELETE /auth/me/saved-filters/:id */
  public static async deleteSavedFilter(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const id = Number(req.params.id);
      if (!Number.isInteger(id) || id <= 0) throw new PreferencesError('Filtro salvo não encontrado.', 404);
      await ListPreferencesService.deleteSavedFilter(req.user!.id, id);
      sendSuccess(res, null, 'Filtro excluído.');
    } catch (err) {
      fail(res, err, 'Erro ao excluir o filtro.');
    }
  }

  /** DELETE /auth/me/photo */
  public static async removePhoto(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      await ProfilePhotoService.remove(req.user!.id, meta(req));
      sendSuccess(res, null, 'Foto do perfil removida.');
    } catch (err) {
      fail(res, err, 'Erro ao remover a foto do perfil.');
    }
  }
}
