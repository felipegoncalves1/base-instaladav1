import { Response } from 'express';
import { sendSuccess, sendError } from '../utils/response';
import { AuthenticatedRequest } from '../middlewares/authMiddleware';
import db from '../../config/db';
import type { OperationalScope } from '../../services/OperationalScopeService';

const MAX_PAGE_SIZE = 50;

function resolveSearch(raw?: string): string | undefined {
  return raw && raw.trim().length >= 1 ? raw.trim() : undefined;
}
function resolvePageSize(raw?: string): number {
  const n = parseInt(raw ?? '20', 10);
  return Math.min(isNaN(n) || n < 1 ? 20 : n, MAX_PAGE_SIZE);
}

/**
 * Lookups — endpoints leves para autocomplete.
 * Retornam: { id, label, meta: {} }
 */
export class LookupController {

  // GET /v1/lookups/ativos?search=&pageSize=20
  static async ativos(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const search = resolveSearch(req.query.search as string);
      const pageSize = resolvePageSize(req.query.pageSize as string);
      const status = (req.query.status as string) || 'ATIVO';

      const q = db('ativos as a')
        .where('a.business_unit_id', buId)
        .whereNull('a.deleted_at')
        .where('a.status', status)
        .leftJoin(db.raw('fabricantes as f ON a.fabricante_id = f.id AND f.deleted_at IS NULL'))
        .leftJoin(db.raw('modelos_ativo as m ON a.modelo_id = m.id AND m.deleted_at IS NULL'))
        .select('a.id', 'a.descricao', 'a.numero_serie', 'a.numero_serie_logico', 'a.patrimonio', 'a.codigo_terceiros', 'f.nome as fabricante', 'm.nome as modelo', 'm.part_number')
        .limit(pageSize);

      if (search) {
        q.andWhere(function () {
          this.where('a.descricao', 'like', `%${search}%`)
            .orWhere('a.numero_serie', 'like', `%${search}%`)
            .orWhere('a.numero_serie_logico', 'like', `%${search}%`)
            .orWhere('a.patrimonio', 'like', `%${search}%`)
            .orWhere('a.codigo_terceiros', 'like', `%${search}%`)
            .orWhere('m.part_number', 'like', `%${search}%`);
        });
      }

      const rows = await q.orderBy('a.descricao', 'asc');
      const data = rows.map((r: any) => ({
        id: r.id,
        label: `${r.descricao}${r.numero_serie ? ` — SN: ${r.numero_serie}` : ''}`,
        meta: { numero_serie: r.numero_serie, numero_serie_logico: r.numero_serie_logico, patrimonio: r.patrimonio, codigo_terceiros: r.codigo_terceiros, fabricante: r.fabricante, modelo: r.modelo, part_number: r.part_number },
      }));
      sendSuccess(res, data, 'Lookup ativos.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro no lookup de ativos.', null, 500);
    }
  }

  // GET /v1/lookups/clientes?search=&pageSize=20
  static async clientes(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const search = resolveSearch(req.query.search as string);
      const pageSize = resolvePageSize(req.query.pageSize as string);

      const q = db('clientes')
        .where('business_unit_id', buId)
        .whereNull('deleted_at')
        .where('status', 'ATIVO')
        .select('id', 'razao_social', 'nome_fantasia', 'cnpj', 'codigo_terceiros')
        .limit(pageSize);

      if (search) {
        q.andWhere(function () {
          this.where('razao_social', 'like', `%${search}%`)
            .orWhere('nome_fantasia', 'like', `%${search}%`)
            .orWhere('cnpj', 'like', `%${search}%`)
            .orWhere('codigo_terceiros', 'like', `%${search}%`);
        });
      }

      const rows = await q.orderBy('razao_social', 'asc');
      const data = rows.map((r: any) => ({
        id: r.id,
        label: r.razao_social,
        meta: { nome_fantasia: r.nome_fantasia, cnpj: r.cnpj, codigo_terceiros: r.codigo_terceiros },
      }));
      sendSuccess(res, data, 'Lookup clientes.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro no lookup de clientes.', null, 500);
    }
  }

  // GET /v1/lookups/projetos?search=&cliente_id=&pageSize=20
  static async projetos(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const scope = req.operationalScope as OperationalScope;
      const search = resolveSearch(req.query.search as string);
      const pageSize = resolvePageSize(req.query.pageSize as string);
      const clienteId = req.query.cliente_id ? Number(req.query.cliente_id) : undefined;

      let q = db('projetos as p')
        .where('p.business_unit_id', buId)
        .whereNull('p.deleted_at')
        .where('p.status', 'ATIVO')
        .select('p.id', 'p.codigo_projeto', 'p.nome_projeto', 'p.segmento')
        .limit(pageSize);

      // PROJECT_RESTRICTED: only allowed projects
      if (scope?.accessMode === 'PROJECT_RESTRICTED' && scope.allowedProjectIds?.length > 0) {
        q = q.whereIn('p.id', scope.allowedProjectIds);
      } else if (scope?.accessMode === 'PROJECT_RESTRICTED' && scope.allowedProjectIds?.length === 0) {
        sendSuccess(res, [], 'Lookup projetos — sem acesso.');
        return;
      }

      // Filter by cliente when specified
      if (clienteId) {
        q = q.whereIn('p.id', function () {
          this.select('projeto_id').from('cliente_projetos')
            .where('cliente_id', clienteId)
            .where('business_unit_id', buId)
            .whereNull('deleted_at');
        });
      }

      if (search) {
        q = q.andWhere(function () {
          this.where('p.codigo_projeto', 'like', `%${search}%`)
            .orWhere('p.nome_projeto', 'like', `%${search}%`)
            .orWhere('p.descricao', 'like', `%${search}%`);
        });
      }

      const rows = await q.orderBy('p.codigo_projeto', 'asc');
      const data = rows.map((r: any) => ({
        id: r.id,
        label: `${r.codigo_projeto} — ${r.nome_projeto}`,
        meta: { codigo_projeto: r.codigo_projeto, nome_projeto: r.nome_projeto, segmento: r.segmento },
      }));
      sendSuccess(res, data, 'Lookup projetos.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro no lookup de projetos.', null, 500);
    }
  }

  // GET /v1/lookups/contratos?search=&projeto_id=&cliente_id=&pageSize=20
  static async contratos(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const search = resolveSearch(req.query.search as string);
      const pageSize = resolvePageSize(req.query.pageSize as string);
      const projetoId = req.query.projeto_id ? Number(req.query.projeto_id) : undefined;
      const clienteId = req.query.cliente_id ? Number(req.query.cliente_id) : undefined;

      const q = db('contratos as c')
        .where('c.business_unit_id', buId)
        .whereNull('c.deleted_at')
        .where('c.status', 'ATIVO')
        .leftJoin('projetos as p', 'c.projeto_id', 'p.id')
        .select('c.id', 'c.numero_contrato', 'c.tipo', 'p.codigo_projeto', 'p.nome_projeto')
        .limit(pageSize);

      if (projetoId) q.where('c.projeto_id', projetoId);

      if (clienteId && !projetoId) {
        q.whereIn('c.id', function () {
          this.select('contrato_id').from('cliente_contratos')
            .where('cliente_id', clienteId)
            .where('business_unit_id', buId)
            .whereNull('deleted_at');
        });
      }

      if (search) {
        q.andWhere(function () {
          this.where('c.numero_contrato', 'like', `%${search}%`)
            .orWhere('p.codigo_projeto', 'like', `%${search}%`)
            .orWhere('p.nome_projeto', 'like', `%${search}%`);
        });
      }

      const rows = await q.orderBy('c.numero_contrato', 'asc');
      const data = rows.map((r: any) => ({
        id: r.id,
        label: `${r.numero_contrato} (${r.tipo})`,
        meta: { tipo: r.tipo, codigo_projeto: r.codigo_projeto, nome_projeto: r.nome_projeto },
      }));
      sendSuccess(res, data, 'Lookup contratos.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro no lookup de contratos.', null, 500);
    }
  }

  // GET /v1/lookups/modelos-ativo?search=&fabricante_id=&pageSize=20
  static async modelosAtivo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const search = resolveSearch(req.query.search as string);
      const pageSize = resolvePageSize(req.query.pageSize as string);
      const fabricanteId = req.query.fabricante_id ? Number(req.query.fabricante_id) : undefined;
      const tecnologiaId = req.query.tecnologia_id ? Number(req.query.tecnologia_id) : undefined;
      const tipoAtivoId  = req.query.tipo_ativo_id  ? Number(req.query.tipo_ativo_id)  : undefined;

      const q = db('modelos_ativo as m')
        .where('m.business_unit_id', buId)
        .whereNull('m.deleted_at')
        .where('m.status', 'ATIVO')
        .leftJoin(db.raw('fabricantes as f ON m.fabricante_id = f.id AND f.deleted_at IS NULL'))
        .leftJoin(db.raw('tecnologias as tec ON m.tecnologia_id = tec.id AND tec.deleted_at IS NULL'))
        .leftJoin(db.raw('tipos_ativo as ta ON m.tipo_ativo_id = ta.id AND ta.deleted_at IS NULL'))
        .select(
          'm.id', 'm.nome', 'm.part_number', 'm.codigo_terceiros',
          'f.nome as fabricante', 'f.codigo_terceiros as fabricante_codigo_terceiros',
          'tec.nome as tecnologia', 'tec.codigo_terceiros as tecnologia_codigo_terceiros',
          'ta.nome as tipo_ativo', 'ta.codigo_terceiros as tipo_ativo_codigo_terceiros',
          'm.fabricante_id', 'm.tecnologia_id', 'm.tipo_ativo_id'
        )
        .limit(pageSize);

      if (fabricanteId) q.where('m.fabricante_id', fabricanteId);
      if (tecnologiaId) q.where('m.tecnologia_id', tecnologiaId);
      if (tipoAtivoId)  q.where('m.tipo_ativo_id', tipoAtivoId);
      if (search) {
        q.andWhere(function () {
          this.where('m.nome', 'like', `%${search}%`)
            .orWhere('m.part_number', 'like', `%${search}%`)
            .orWhere('m.codigo_terceiros', 'like', `%${search}%`)
            .orWhere('f.nome', 'like', `%${search}%`);
        });
      }

      const rows = await q.orderBy('m.nome', 'asc');
      const data = rows.map((r: any) => ({
        id: r.id,
        label: `${r.nome}${r.part_number ? ` [${r.part_number}]` : ''}${r.fabricante ? ` (${r.fabricante})` : ''}`,
        meta: {
          fabricante: r.fabricante,
          fabricante_id: r.fabricante_id,
          fabricante_codigo_terceiros: r.fabricante_codigo_terceiros,
          tecnologia: r.tecnologia,
          tecnologia_id: r.tecnologia_id,
          tecnologia_codigo_terceiros: r.tecnologia_codigo_terceiros,
          tipo_ativo: r.tipo_ativo,
          tipo_ativo_id: r.tipo_ativo_id,
          tipo_ativo_codigo_terceiros: r.tipo_ativo_codigo_terceiros,
          part_number: r.part_number,
          codigo_terceiros: r.codigo_terceiros,
        },
      }));
      sendSuccess(res, data, 'Lookup modelos de ativo.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro no lookup de modelos.', null, 500);
    }
  }

  /** GET /v1/lookups/localidades?cliente_id=X&search=Y */
  static async localidades(req: AuthenticatedRequest, res: Response): Promise<void> {
    const buId      = req.activeBusinessUnitId!;
    const clienteId = req.query.cliente_id ? Number(req.query.cliente_id) : null;
    const search    = resolveSearch(req.query.search as string | undefined);

    if (!clienteId) {
      sendError(res, 'cliente_id é obrigatório para o lookup de localidades.', null, 400);
      return;
    }

    try {
      const { LocalidadesService } = await import('../../services/LocalidadesService');
      const rows = await LocalidadesService.lookupLocalidades(buId, clienteId, search);
      const data = rows.map((r: any) => ({
        id: r.id,
        label: r.codigo_localidade ? `${r.codigo_localidade} — ${r.nome}` : r.nome,
        meta: { cidade: r.cidade, estado: r.estado, tipo: r.tipo_localidade },
      }));
      sendSuccess(res, data, 'Lookup localidades.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro no lookup de localidades.', null, 500);
    }
  }

  // GET /v1/lookups/fabricantes?search=&pageSize=20
  static async fabricantes(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const search = resolveSearch(req.query.search as string);
      const pageSize = resolvePageSize(req.query.pageSize as string);

      const q = db('fabricantes')
        .where('business_unit_id', buId)
        .whereNull('deleted_at')
        .where('status', 'ATIVO')
        .select('id', 'nome', 'codigo_terceiros')
        .limit(pageSize);

      if (search) {
        q.andWhere(function () {
          this.where('nome', 'like', `%${search}%`)
            .orWhere('codigo_terceiros', 'like', `%${search}%`);
        });
      }

      const rows = await q.orderBy('nome', 'asc');
      const data = rows.map((r: any) => ({ id: r.id, label: r.nome, meta: { codigo_terceiros: r.codigo_terceiros } }));
      sendSuccess(res, data, 'Lookup fabricantes.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro no lookup de fabricantes.', null, 500);
    }
  }

  // GET /v1/lookups/tecnologias?search=&pageSize=20
  static async tecnologias(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const search = resolveSearch(req.query.search as string);
      const pageSize = resolvePageSize(req.query.pageSize as string);

      const q = db('tecnologias')
        .where('business_unit_id', buId)
        .whereNull('deleted_at')
        .where('status', 'ATIVO')
        .select('id', 'nome', 'codigo_terceiros')
        .limit(pageSize);

      if (search) {
        q.andWhere(function () {
          this.where('nome', 'like', `%${search}%`)
            .orWhere('codigo_terceiros', 'like', `%${search}%`);
        });
      }

      const rows = await q.orderBy('nome', 'asc');
      const data = rows.map((r: any) => ({ id: r.id, label: r.nome, meta: { codigo_terceiros: r.codigo_terceiros } }));
      sendSuccess(res, data, 'Lookup tecnologias.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro no lookup de tecnologias.', null, 500);
    }
  }

  // GET /v1/lookups/tipos-ativo?search=&pageSize=20
  static async tiposAtivo(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const search = resolveSearch(req.query.search as string);
      const pageSize = resolvePageSize(req.query.pageSize as string);

      const q = db('tipos_ativo')
        .where('business_unit_id', buId)
        .whereNull('deleted_at')
        .where('status', 'ATIVO')
        .select('id', 'nome', 'codigo_terceiros')
        .limit(pageSize);

      if (search) {
        q.andWhere(function () {
          this.where('nome', 'like', `%${search}%`)
            .orWhere('codigo_terceiros', 'like', `%${search}%`);
        });
      }

      const rows = await q.orderBy('nome', 'asc');
      const data = rows.map((r: any) => ({ id: r.id, label: r.nome, meta: { codigo_terceiros: r.codigo_terceiros } }));
      sendSuccess(res, data, 'Lookup tipos de ativo.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro no lookup de tipos de ativo.', null, 500);
    }
  }

  // GET /v1/lookups/areas — lista estática controlada
  static async areas(_req: AuthenticatedRequest, res: Response): Promise<void> {
    const AREAS = [
      'Operações', 'Gestão de Ativos', 'Comercial', 'Pré-vendas', 'Backoffice',
      'TI', 'Administração', 'Diretoria', 'Financeiro', 'Compras', 'RH', 'Auditoria', 'Outro',
    ];
    const data = AREAS.map((nome, i) => ({ id: i + 1, label: nome, meta: {} }));
    sendSuccess(res, data, 'Lookup áreas.');
  }

  // GET /v1/lookups/cargos — lista estática controlada
  static async cargos(_req: AuthenticatedRequest, res: Response): Promise<void> {
    const CARGOS = [
      'Estagiário', 'Assistente', 'Analista', 'Especialista', 'Coordenador',
      'Supervisor', 'Gestor', 'Gerente', 'Diretor', 'Administrador', 'Outro',
    ];
    const data = CARGOS.map((nome, i) => ({ id: i + 1, label: nome, meta: {} }));
    sendSuccess(res, data, 'Lookup cargos.');
  }

  // GET /v1/lookups/departamentos — lista estática controlada
  static async departamentos(_req: AuthenticatedRequest, res: Response): Promise<void> {
    const DEPARTAMENTOS = [
      'Operações', 'Comercial', 'TI', 'Backoffice', 'Financeiro',
      'Compras', 'RH', 'Administração', 'Auditoria', 'Outro',
    ];
    const data = DEPARTAMENTOS.map((nome, i) => ({ id: i + 1, label: nome, meta: {} }));
    sendSuccess(res, data, 'Lookup departamentos.');
  }

  // GET /v1/lookups/filiais?search=&pageSize=20
  static async filiais(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId = req.activeBusinessUnitId!;
      const search = resolveSearch(req.query.search as string);
      const pageSize = resolvePageSize(req.query.pageSize as string);

      const { FiliaisService } = await import('../../services/FiliaisService');
      const rows = await FiliaisService.lookup(buId, search, pageSize);

      const data = rows.map((r: any) => ({
        id: r.id,
        label: `${r.codigo} — ${r.nome}${r.cidade ? ` (${r.cidade}/${r.estado ?? ''})` : ''}`,
        meta: { codigo: r.codigo, nome: r.nome, codigo_terceiros: r.codigo_terceiros, cidade: r.cidade, estado: r.estado },
      }));
      sendSuccess(res, data, 'Lookup filiais.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro no lookup de filiais.', null, 500);
    }
  }

  /** GET /v1/lookups/ciclos-substituiveis?search=&projeto_id=&cliente_id=&ativo_id=&pageSize=20 */
  static async ciclosSubstituiveis(req: AuthenticatedRequest, res: Response): Promise<void> {
    try {
      const buId      = req.activeBusinessUnitId!;
      const scope     = req.operationalScope as OperationalScope;
      const search    = resolveSearch(req.query.search as string);
      const pageSize  = resolvePageSize(req.query.pageSize as string);
      const projetoId = req.query.projeto_id ? Number(req.query.projeto_id) : undefined;
      const clienteId = req.query.cliente_id ? Number(req.query.cliente_id) : undefined;
      const ativoId   = req.query.ativo_id   ? Number(req.query.ativo_id)   : undefined;

      if (scope?.accessMode === 'PROJECT_RESTRICTED' && scope.allowedProjectIds?.length === 0) {
        sendSuccess(res, [], 'Lookup ciclos substituíveis — sem acesso.');
        return;
      }

      let q = db('base_instalada_ciclos as bic')
        .where('bic.business_unit_id', buId)
        .whereNull('bic.deleted_at')
        .whereNotIn('bic.status', ['DEVOLVIDO', 'INATIVO', 'CANCELADO'])
        .where('bic.situacao', 'ATIVO')
        .leftJoin('ativos as a', 'bic.ativo_id', 'a.id')
        .leftJoin('clientes as cli', 'bic.cliente_id', 'cli.id')
        .leftJoin('projetos as p', 'bic.projeto_id', 'p.id')
        .leftJoin('contratos as c', 'bic.contrato_id', 'c.id')
        .leftJoin('localidades as loc', 'bic.localidade_id', 'loc.id')
        .select(
          'bic.id', 'bic.ciclo_codigo', 'bic.status', 'bic.situacao',
          'a.descricao as ativo_descricao', 'a.numero_serie', 'a.patrimonio',
          'cli.razao_social as cliente_nome',
          'p.codigo_projeto', 'p.nome_projeto',
          'c.numero_contrato',
          'loc.nome as localidade_nome'
        )
        .limit(pageSize);

      if (scope?.accessMode === 'PROJECT_RESTRICTED' && scope.allowedProjectIds?.length > 0) {
        q = q.where(function (this: any) {
          this.whereIn('bic.projeto_id', scope.allowedProjectIds).orWhereNull('bic.projeto_id');
        });
      }

      if (projetoId) q = q.where('bic.projeto_id', projetoId);
      if (clienteId) q = q.where('bic.cliente_id', clienteId);
      if (ativoId)   q = q.where('bic.ativo_id',   ativoId);

      if (search) {
        q = q.andWhere(function (this: any) {
          this.where('bic.ciclo_codigo', 'like', `%${search}%`)
            .orWhere('a.numero_serie', 'like', `%${search}%`)
            .orWhere('a.patrimonio', 'like', `%${search}%`)
            .orWhere('a.descricao', 'like', `%${search}%`)
            .orWhere('cli.razao_social', 'like', `%${search}%`)
            .orWhere('p.codigo_projeto', 'like', `%${search}%`);
        });
      }

      const rows = await q.orderBy('bic.ciclo_codigo', 'desc');
      const data = rows.map((r: any) => ({
        id: r.id,
        label: [r.ciclo_codigo, r.ativo_descricao, r.numero_serie ? `SN: ${r.numero_serie}` : null, r.cliente_nome]
          .filter(Boolean).join(' — '),
        meta: {
          ciclo_codigo:    r.ciclo_codigo,
          ativo_descricao: r.ativo_descricao,
          numero_serie:    r.numero_serie,
          patrimonio:      r.patrimonio,
          cliente_nome:    r.cliente_nome,
          codigo_projeto:  r.codigo_projeto,
          nome_projeto:    r.nome_projeto,
          numero_contrato: r.numero_contrato,
          localidade_nome: r.localidade_nome,
          status:          r.status,
          situacao:        r.situacao,
        },
      }));
      sendSuccess(res, data, 'Lookup ciclos substituíveis.');
    } catch (err: any) {
      sendError(res, err.message || 'Erro no lookup de ciclos substituíveis.', null, 500);
    }
  }
}
