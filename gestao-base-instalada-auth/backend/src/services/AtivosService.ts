import db from '../config/db';
import { AuditService } from './AuditService';
import { computeFieldChanges } from '../utils/domainEventDiff';
import { EntitySnapshotService } from './EntitySnapshotService';
import { versionedUpdate } from '../utils/concurrency';

export interface ListAtivosParams {
  page?: number;
  pageSize?: number;
  search?: string;
  status?: string;
  sort?: string;
  fabricante_id?: number;
  tecnologia_id?: number;
  modelo_id?: number;
  tipo_ativo_id?: number;
  numero_serie?: string;
  numero_serie_logico?: string;
  patrimonio?: string;
  codigo_terceiros?: string;
}

export interface CreateAtivoPayload {
  descricao: string;
  codigo_terceiros?: string;
  numero_serie?: string;
  numero_serie_logico?: string;
  patrimonio?: string;
  modelo_id: number;
  status?: string;
  /** @deprecated Derived from modelo. Ignored if provided (backward compat). */
  fabricante_id?: number;
  /** @deprecated Derived from modelo. Ignored if provided (backward compat). */
  tecnologia_id?: number;
  /** @deprecated Derived from modelo. Ignored if provided (backward compat). */
  tipo_ativo_id?: number;
}

export interface UpdateAtivoPayload {
  descricao?: string;
  codigo_terceiros?: string;
  numero_serie?: string;
  numero_serie_logico?: string;
  patrimonio?: string;
  modelo_id?: number;
  status?: string;
  /** @deprecated Derived from modelo. Ignored if provided (backward compat). */
  fabricante_id?: number;
  /** @deprecated Derived from modelo. Ignored if provided (backward compat). */
  tecnologia_id?: number;
  /** @deprecated Derived from modelo. Ignored if provided (backward compat). */
  tipo_ativo_id?: number;
}

const VALID_STATUSES = ['ATIVO', 'BAIXADO', 'INATIVO', 'EM_MANUTENCAO', 'DESCARTADO'];
const ALLOWED_SORT = ['descricao', 'status', 'created_at', 'numero_serie', 'patrimonio', 'codigo_terceiros'];

function resolvePage(p?: number): number { return p && p > 0 ? p : 1; }
function resolvePageSize(ps?: number): number { return Math.min(ps && ps > 0 ? ps : 10, 100); }
function resolveSort(raw?: string): string { return raw && ALLOWED_SORT.includes(raw) ? raw : 'descricao'; }

const ATIVO_SELECT = [
  'a.id', 'a.business_unit_id', 'a.codigo_terceiros', 'a.descricao',
  'a.numero_serie', 'a.numero_serie_logico', 'a.patrimonio',
  'a.fabricante_id', 'a.tecnologia_id', 'a.modelo_id', 'a.tipo_ativo_id',
  'a.status', 'a.created_at', 'a.updated_at',
  'fab.nome as fabricante_nome',
  'fab.codigo_terceiros as fabricante_codigo_terceiros',
  'tec.nome as tecnologia_nome',
  'tec.codigo_terceiros as tecnologia_codigo_terceiros',
  'mod.nome as modelo_nome',
  'mod.part_number as modelo_part_number',
  'mod.codigo_terceiros as modelo_codigo_terceiros',
  'ta.nome as tipo_ativo_nome',
  'ta.codigo_terceiros as tipo_ativo_codigo_terceiros',
];

export class AtivosService {
  static async listAtivos(businessUnitId: number, params: ListAtivosParams): Promise<any> {
    const page = resolvePage(params.page);
    const pageSize = resolvePageSize(params.pageSize);
    const sort = resolveSort(params.sort);
    const offset = (page - 1) * pageSize;

    const query = db('ativos as a')
      .leftJoin('fabricantes as fab', 'a.fabricante_id', 'fab.id')
      .leftJoin('tecnologias as tec', 'a.tecnologia_id', 'tec.id')
      .leftJoin('modelos_ativo as mod', 'a.modelo_id', 'mod.id')
      .leftJoin('tipos_ativo as ta', 'a.tipo_ativo_id', 'ta.id')
      .where('a.business_unit_id', businessUnitId)
      .whereNull('a.deleted_at');

    if (params.status) query.where('a.status', params.status);
    if (params.fabricante_id) query.where('a.fabricante_id', params.fabricante_id);
    if (params.tecnologia_id) query.where('a.tecnologia_id', params.tecnologia_id);
    if (params.modelo_id) query.where('a.modelo_id', params.modelo_id);
    if (params.tipo_ativo_id) query.where('a.tipo_ativo_id', params.tipo_ativo_id);
    if (params.numero_serie) query.where('a.numero_serie', 'like', `%${params.numero_serie}%`);
    if (params.numero_serie_logico) query.where('a.numero_serie_logico', 'like', `%${params.numero_serie_logico}%`);
    if (params.patrimonio) query.where('a.patrimonio', 'like', `%${params.patrimonio}%`);
    if (params.codigo_terceiros) query.where('a.codigo_terceiros', 'like', `%${params.codigo_terceiros}%`);
    if (params.search) {
      query.andWhere(function () {
        this.where('a.descricao', 'like', `%${params.search}%`)
          .orWhere('a.numero_serie', 'like', `%${params.search}%`)
          .orWhere('a.numero_serie_logico', 'like', `%${params.search}%`)
          .orWhere('a.patrimonio', 'like', `%${params.search}%`)
          .orWhere('a.codigo_terceiros', 'like', `%${params.search}%`)
          .orWhere('mod.part_number', 'like', `%${params.search}%`)
          .orWhere('mod.codigo_terceiros', 'like', `%${params.search}%`);
      });
    }

    const totalRes = await query.clone().count('a.id as count').first();
    const total = totalRes ? Number(totalRes.count) : 0;

    const data = await query
      .select(
        ...ATIVO_SELECT,
        db.raw(`(SELECT loc.nome FROM base_instalada_ciclos bic JOIN localidades loc ON loc.id = bic.localidade_id WHERE bic.ativo_id = a.id AND bic.business_unit_id = a.business_unit_id AND bic.situacao = 'ATIVO' AND bic.deleted_at IS NULL ORDER BY bic.data_inicio DESC, bic.id DESC LIMIT 1) as localidade_atual_nome`)
      )
      .orderBy(`a.${sort}`, 'asc')
      .limit(pageSize)
      .offset(offset);

    return { data, total, page, pageSize };
  }

  static async getAtivoById(id: number, businessUnitId: number): Promise<any> {
    const row = await db('ativos as a')
      .leftJoin('fabricantes as fab', 'a.fabricante_id', 'fab.id')
      .leftJoin('tecnologias as tec', 'a.tecnologia_id', 'tec.id')
      .leftJoin('modelos_ativo as mod', 'a.modelo_id', 'mod.id')
      .leftJoin('tipos_ativo as ta', 'a.tipo_ativo_id', 'ta.id')
      .where('a.id', id)
      .where('a.business_unit_id', businessUnitId)
      .whereNull('a.deleted_at')
      .select(
        ...ATIVO_SELECT,
        db.raw(`(SELECT loc.nome FROM base_instalada_ciclos bic JOIN localidades loc ON loc.id = bic.localidade_id WHERE bic.ativo_id = a.id AND bic.business_unit_id = a.business_unit_id AND bic.situacao = 'ATIVO' AND bic.deleted_at IS NULL ORDER BY bic.data_inicio DESC, bic.id DESC LIMIT 1) as localidade_atual_nome`)
      )
      .first();

    if (!row) {
      throw Object.assign(new Error('Ativo não encontrado.'), { status: 404 });
    }
    return row;
  }

  static async createAtivo(
    businessUnitId: number,
    payload: CreateAtivoPayload,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<{ id: number }> {
    const descricao = (payload.descricao || '').trim();
    if (!descricao) throw Object.assign(new Error('Descrição é obrigatória.'), { status: 400, field: 'descricao' });
    if (!payload.modelo_id) throw Object.assign(new Error('Modelo é obrigatório.'), { status: 400, field: 'modelo_id' });

    // Derive fabricante/tipo/tecnologia from model (source of truth)
    const modelo = await this.resolveModelo(payload.modelo_id, businessUnitId);

    const status = payload.status && VALID_STATUSES.includes(payload.status) ? payload.status : 'ATIVO';

    if (payload.numero_serie) {
      const dup = await db('ativos')
        .where({ business_unit_id: businessUnitId, numero_serie: payload.numero_serie })
        .whereNull('deleted_at')
        .first();
      if (dup) throw Object.assign(new Error('Número de série já cadastrado nesta Business Unit.'), { status: 400, field: 'numero_serie' });
    }

    if (payload.patrimonio) {
      const dup = await db('ativos')
        .where({ business_unit_id: businessUnitId, patrimonio: payload.patrimonio })
        .whereNull('deleted_at')
        .first();
      if (dup) throw Object.assign(new Error('Patrimônio já cadastrado nesta Business Unit.'), { status: 400, field: 'patrimonio' });
    }

    const [id] = await db('ativos').insert({
      business_unit_id: businessUnitId,
      descricao,
      codigo_terceiros: (payload.codigo_terceiros || '').trim() || null,
      numero_serie: (payload.numero_serie || '').trim() || null,
      numero_serie_logico: (payload.numero_serie_logico || '').trim() || null,
      patrimonio: (payload.patrimonio || '').trim() || null,
      modelo_id: modelo.id,
      fabricante_id: modelo.fabricante_id,
      tecnologia_id: modelo.tecnologia_id ?? null,
      tipo_ativo_id: modelo.tipo_ativo_id,
      status
    });

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: 'criacao_ativo',
      entity: 'ativos',
      recordId: id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      newValues: { business_unit_id: businessUnitId, descricao, status, modelo_id: modelo.id }
    });

    const { DomainEventService } = await import('./DomainEventService');
    const snapshot = await EntitySnapshotService.getAtivoSnapshot(id);
    await DomainEventService.recordEvent({
      eventType: 'ativo.criado', aggregateType: 'ativo', aggregateId: id,
      businessUnitId, ativoId: id, actorUserId: actorId,
      payload: { ...snapshot },
    });

    return { id };
  }

  static async updateAtivo(
    id: number,
    businessUnitId: number,
    payload: UpdateAtivoPayload,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const row = await db('ativos')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();
    if (!row) throw Object.assign(new Error('Ativo não encontrado.'), { status: 404 });

    const updates: Record<string, any> = {};
    const previousCodigoTerceiros = row.codigo_terceiros;
    const previousModeloId = row.modelo_id;

    if (payload.descricao !== undefined) {
      const trimmed = (payload.descricao || '').trim();
      if (!trimmed) throw Object.assign(new Error('Descrição é obrigatória.'), { status: 400, field: 'descricao' });
      updates.descricao = trimmed;
    }

    if (payload.codigo_terceiros !== undefined) {
      updates.codigo_terceiros = (payload.codigo_terceiros || '').trim() || null;
    }

    if (payload.numero_serie !== undefined) {
      const ns = (payload.numero_serie || '').trim() || null;
      if (ns && ns !== row.numero_serie) {
        const dup = await db('ativos')
          .where({ business_unit_id: businessUnitId, numero_serie: ns })
          .whereNull('deleted_at')
          .whereNot({ id })
          .first();
        if (dup) throw Object.assign(new Error('Número de série já cadastrado nesta Business Unit.'), { status: 400, field: 'numero_serie' });
      }
      updates.numero_serie = ns;
    }

    if (payload.numero_serie_logico !== undefined) {
      updates.numero_serie_logico = (payload.numero_serie_logico || '').trim() || null;
    }

    if (payload.patrimonio !== undefined) {
      const pat = (payload.patrimonio || '').trim() || null;
      if (pat && pat !== row.patrimonio) {
        const dup = await db('ativos')
          .where({ business_unit_id: businessUnitId, patrimonio: pat })
          .whereNull('deleted_at')
          .whereNot({ id })
          .first();
        if (dup) throw Object.assign(new Error('Patrimônio já cadastrado nesta Business Unit.'), { status: 400, field: 'patrimonio' });
      }
      updates.patrimonio = pat;
    }

    if (payload.modelo_id !== undefined) {
      const modelo = await this.resolveModelo(payload.modelo_id, businessUnitId);
      updates.modelo_id = modelo.id;
      updates.fabricante_id = modelo.fabricante_id;
      updates.tecnologia_id = modelo.tecnologia_id ?? null;
      updates.tipo_ativo_id = modelo.tipo_ativo_id;
    }

    if (payload.status !== undefined) {
      if (!VALID_STATUSES.includes(payload.status)) {
        throw Object.assign(new Error(`Status inválido. Use: ${VALID_STATUSES.join(', ')}.`), { status: 400 });
      }
      updates.status = payload.status;
    }

    if (Object.keys(updates).length === 0) return;

    await versionedUpdate(db, 'ativos', { id }, (payload as any).version, updates);

    const { DomainEventService } = await import('./DomainEventService');
    const snapshot = await EntitySnapshotService.getAtivoSnapshot(id, undefined, { includeCicloAtual: true });

    if (updates.modelo_id !== undefined && updates.modelo_id !== previousModeloId) {
      await DomainEventService.recordEvent({
        eventType: 'ativo.modelo_alterado',
        aggregateType: 'ativo',
        aggregateId: id,
        businessUnitId,
        actorUserId: actorId,
        payload: {
          ...snapshot,
          modeloAnteriorId: previousModeloId ?? null,
          modeloNovoId: updates.modelo_id,
          fabricanteNovoId: updates.fabricante_id,
          tipoAtivoNovoId: updates.tipo_ativo_id,
          tecnologiaNovaId: updates.tecnologia_id ?? null,
          changes: [{ field: 'modelo_id', oldValue: previousModeloId ?? null, newValue: updates.modelo_id }],
        },
      });
    }

    if (updates.codigo_terceiros !== undefined && updates.codigo_terceiros !== previousCodigoTerceiros) {
      await DomainEventService.recordEvent({
        eventType: 'ativo.codigo_terceiros_alterado',
        aggregateType: 'ativo',
        aggregateId: id,
        businessUnitId,
        actorUserId: actorId,
        payload: {
          ...snapshot,
          codigoTerceirosAnterior: previousCodigoTerceiros ?? null,
          codigoTerceirosNovo: updates.codigo_terceiros,
          changes: [{ field: 'codigo_terceiros', oldValue: previousCodigoTerceiros ?? null, newValue: updates.codigo_terceiros }],
        },
      });
    }

    const numeroSerieChanges = computeFieldChanges(row, updates, ['numero_serie']);
    if (numeroSerieChanges.length > 0) {
      await DomainEventService.recordEvent({
        eventType: 'ativo.numero_serie_alterado',
        aggregateType: 'ativo',
        aggregateId: id,
        businessUnitId,
        actorUserId: actorId,
        payload: {
          ...snapshot,
          numeroSerieAnterior: numeroSerieChanges[0].oldValue,
          numeroSerieNovo: numeroSerieChanges[0].newValue,
          changes: numeroSerieChanges,
        },
      });
    }

    const numeroSerieLogicoChanges = computeFieldChanges(row, updates, ['numero_serie_logico']);
    if (numeroSerieLogicoChanges.length > 0) {
      await DomainEventService.recordEvent({
        eventType: 'ativo.numero_serie_logico_alterado',
        aggregateType: 'ativo',
        aggregateId: id,
        businessUnitId,
        actorUserId: actorId,
        payload: {
          ...snapshot,
          numeroSerieLogicoAnterior: numeroSerieLogicoChanges[0].oldValue,
          numeroSerieLogicoNovo: numeroSerieLogicoChanges[0].newValue,
          changes: numeroSerieLogicoChanges,
        },
      });
    }

    // Generic catch-all — fields with no dedicated event above (descricao, patrimonio, status).
    const genericChanges = computeFieldChanges(row, updates, ['descricao', 'patrimonio', 'status']);
    if (genericChanges.length > 0) {
      await DomainEventService.recordEvent({
        eventType: 'ativo.alterado',
        aggregateType: 'ativo',
        aggregateId: id,
        businessUnitId,
        actorUserId: actorId,
        payload: { ...snapshot, changes: genericChanges },
      });
    }

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: 'edicao_ativo',
      entity: 'ativos',
      recordId: id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      oldValues: { descricao: row.descricao, status: row.status, modelo_id: row.modelo_id },
      newValues: updates
    });
  }

  static async deleteAtivo(
    id: number,
    businessUnitId: number,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const row = await db('ativos')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();
    if (!row) throw Object.assign(new Error('Ativo não encontrado.'), { status: 404 });

    await this.validateNoActiveCycleForAtivo(id);

    const now = new Date();
    await db('ativos').where({ id }).update({ status: 'BAIXADO', deleted_at: now });

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: 'baixa_ativo',
      entity: 'ativos',
      recordId: id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      oldValues: { descricao: row.descricao, status: row.status },
      newValues: { status: 'BAIXADO', deleted_at: now.toISOString() }
    });
  }

  /** Load and validate a modelo, returning its fields for denormalization into the ativo. */
  static async resolveModelo(modeloId: number, businessUnitId: number): Promise<{
    id: number; nome: string; fabricante_id: number; tecnologia_id: number | null; tipo_ativo_id: number; part_number: string | null; codigo_terceiros: string | null;
  }> {
    const mod = await db('modelos_ativo')
      .where({ id: modeloId, business_unit_id: businessUnitId, status: 'ATIVO' })
      .whereNull('deleted_at')
      .select('id', 'nome', 'fabricante_id', 'tecnologia_id', 'tipo_ativo_id', 'part_number', 'codigo_terceiros')
      .first();

    if (!mod) {
      throw Object.assign(
        new Error('Modelo não encontrado, inativo ou pertencente a outra Business Unit.'),
        { status: 400 }
      );
    }
    return mod;
  }

  private static async validateNoActiveCycleForAtivo(ativoId: number): Promise<void> {
    const cycle = await db('base_instalada_ciclos')
      .where({ ativo_id: ativoId, situacao: 'ATIVO' })
      .whereNull('deleted_at')
      .first();
    if (cycle) {
      throw Object.assign(
        new Error('Este ativo possui um ciclo ativo na base instalada e não pode ser excluído. Encerre o ciclo antes.'),
        { status: 409 }
      );
    }
  }
}
