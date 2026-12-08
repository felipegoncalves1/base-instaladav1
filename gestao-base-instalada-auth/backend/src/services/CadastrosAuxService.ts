import db from '../config/db';
import { AuditService } from './AuditService';
import { computeFieldChanges } from '../utils/domainEventDiff';
import { EntitySnapshotService } from './EntitySnapshotService';

export interface ListParams {
  page?: number;
  pageSize?: number;
  search?: string;
  status?: string;
  sort?: string;
}

export interface ListModelosParams extends ListParams {
  fabricante_id?: number;
  tecnologia_id?: number;
  tipo_ativo_id?: number;
}

export interface ListResult<T> {
  data: T[];
  total: number;
  page: number;
  pageSize: number;
}

// ─── helpers ────────────────────────────────────────────────────────────────

const SIMPLE_TABLES = ['fabricantes', 'tecnologias', 'tipos_ativo'] as const;
type SimpleTable = (typeof SIMPLE_TABLES)[number];
const ALLOWED_SORT_SIMPLE = ['nome', 'status', 'created_at', 'codigo_terceiros'];
const MODELO_DUPLICADO = 'Já existe um modelo com este nome nesta Business Unit.';
const ALLOWED_SORT_MODELOS =['nome', 'status', 'created_at', 'fabricante_id', 'tecnologia_id', 'tipo_ativo_id', 'part_number'];

function resolvePage(p?: number): number {
  return p && p > 0 ? p : 1;
}

function resolvePageSize(ps?: number): number {
  const n = ps && ps > 0 ? ps : 10;
  return Math.min(n, 100);
}

function resolveSort(raw: string | undefined, allowed: string[]): string {
  return raw && allowed.includes(raw) ? raw : 'nome';
}

// ─── Simple table CRUD (fabricantes / tecnologias / tipos_ativo) ─────────────

export class CadastrosAuxService {
  // ── LIST ──────────────────────────────────────────────────────────────────

  private static async listSimple(
    table: SimpleTable,
    businessUnitId: number,
    params: ListParams
  ): Promise<ListResult<any>> {
    const page = resolvePage(params.page);
    const pageSize = resolvePageSize(params.pageSize);
    const sort = resolveSort(params.sort, ALLOWED_SORT_SIMPLE);
    const offset = (page - 1) * pageSize;

    const query = db(table).where('business_unit_id', businessUnitId).whereNull('deleted_at');

    if (params.status) {
      query.where('status', params.status);
    }
    if (params.search) {
      query.andWhere(function () {
        this.where('nome', 'like', `%${params.search}%`)
          .orWhere('codigo_terceiros', 'like', `%${params.search}%`);
      });
    }

    const totalRes = await query.clone().count('* as count').first();
    const total = totalRes ? Number(totalRes.count) : 0;

    const data = await query
      .select('id', 'business_unit_id', 'nome', 'codigo_terceiros', 'status', 'created_at', 'updated_at')
      .orderBy(sort, 'asc')
      .limit(pageSize)
      .offset(offset);

    return { data, total, page, pageSize };
  }

  static async listFabricantes(businessUnitId: number, params: ListParams): Promise<ListResult<any>> {
    return this.listSimple('fabricantes', businessUnitId, params);
  }

  static async listTecnologias(businessUnitId: number, params: ListParams): Promise<ListResult<any>> {
    return this.listSimple('tecnologias', businessUnitId, params);
  }

  static async listTiposAtivo(businessUnitId: number, params: ListParams): Promise<ListResult<any>> {
    return this.listSimple('tipos_ativo', businessUnitId, params);
  }

  // ── GET BY ID ─────────────────────────────────────────────────────────────

  private static async getSimpleById(table: SimpleTable, id: number, businessUnitId: number): Promise<any> {
    const row = await db(table).where({ id, business_unit_id: businessUnitId }).whereNull('deleted_at').first();
    if (!row) {
      throw Object.assign(new Error('Registro não encontrado.'), { status: 404 });
    }
    return row;
  }

  static async getFabricanteById(id: number, businessUnitId: number): Promise<any> {
    return this.getSimpleById('fabricantes', id, businessUnitId);
  }

  static async getTecnologiaById(id: number, businessUnitId: number): Promise<any> {
    return this.getSimpleById('tecnologias', id, businessUnitId);
  }

  static async getTipoAtivoById(id: number, businessUnitId: number): Promise<any> {
    return this.getSimpleById('tipos_ativo', id, businessUnitId);
  }

  // ── CREATE ────────────────────────────────────────────────────────────────

  private static async createSimple(
    table: SimpleTable,
    businessUnitId: number,
    nome: string,
    codigoTerceiros: string | null | undefined,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<{ id: number }> {
    const trimmed = (nome || '').trim();
    if (!trimmed) {
      throw Object.assign(new Error('Nome é obrigatório.'), { status: 400, field: 'nome' });
    }

    const duplicate = await db(table)
      .where({ business_unit_id: businessUnitId, nome: trimmed })
      .whereNull('deleted_at')
      .first();

    if (duplicate) {
      throw Object.assign(new Error('Já existe um registro com este nome nesta Business Unit.'), { status: 400, field: 'nome' });
    }

    const ct = (codigoTerceiros || '').trim() || null;

    const [id] = await db(table).insert({
      business_unit_id: businessUnitId,
      nome: trimmed,
      codigo_terceiros: ct,
      status: 'ATIVO'
    });

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: `criacao_${table}`,
      entity: table,
      recordId: id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      newValues: { business_unit_id: businessUnitId, nome: trimmed, codigo_terceiros: ct, status: 'ATIVO' }
    });

    return { id };
  }

  static async createFabricante(
    businessUnitId: number, nome: string, codigoTerceiros: string | undefined, actorId: number, ip?: string, ua?: string
  ) {
    return this.createSimple('fabricantes', businessUnitId, nome, codigoTerceiros, actorId, ip, ua);
  }

  static async createTecnologia(
    businessUnitId: number, nome: string, codigoTerceiros: string | undefined, actorId: number, ip?: string, ua?: string
  ) {
    return this.createSimple('tecnologias', businessUnitId, nome, codigoTerceiros, actorId, ip, ua);
  }

  static async createTipoAtivo(
    businessUnitId: number, nome: string, codigoTerceiros: string | undefined, actorId: number, ip?: string, ua?: string
  ) {
    return this.createSimple('tipos_ativo', businessUnitId, nome, codigoTerceiros, actorId, ip, ua);
  }

  // ── UPDATE ────────────────────────────────────────────────────────────────

  private static async updateSimple(
    table: SimpleTable,
    id: number,
    businessUnitId: number,
    payload: { nome?: string; status?: string; codigo_terceiros?: string | null },
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const row = await db(table).where({ id, business_unit_id: businessUnitId }).whereNull('deleted_at').first();
    if (!row) {
      throw Object.assign(new Error('Registro não encontrado.'), { status: 404 });
    }

    const updates: Record<string, any> = {};

    if (payload.nome !== undefined) {
      const trimmed = (payload.nome || '').trim();
      if (!trimmed) {
        throw Object.assign(new Error('Nome é obrigatório.'), { status: 400, field: 'nome' });
      }
      if (trimmed !== row.nome) {
        const dup = await db(table)
          .where({ business_unit_id: businessUnitId, nome: trimmed })
          .whereNull('deleted_at')
          .whereNot({ id })
          .first();
        if (dup) {
          throw Object.assign(new Error('Já existe um registro com este nome nesta Business Unit.'), { status: 400, field: 'nome' });
        }
      }
      updates.nome = trimmed;
    }

    if (payload.codigo_terceiros !== undefined) {
      updates.codigo_terceiros = (payload.codigo_terceiros || '').trim() || null;
    }

    if (payload.status !== undefined) {
      if (!['ATIVO', 'INATIVO'].includes(payload.status)) {
        throw Object.assign(new Error('Status inválido. Use ATIVO ou INATIVO.'), { status: 400, field: 'status' });
      }
      updates.status = payload.status;
    }

    if (Object.keys(updates).length === 0) return;

    await db(table).where({ id }).update(updates);

    // Emit domain event for codigo_terceiros change
    if (updates.codigo_terceiros !== undefined && updates.codigo_terceiros !== row.codigo_terceiros) {
      const entityMap: Record<SimpleTable, string> = {
        fabricantes: 'fabricante',
        tecnologias: 'tecnologia',
        tipos_ativo: 'tipo_ativo',
      };
      const eventType = `${entityMap[table]}.codigo_terceiros_alterado`;
      const { DomainEventService } = await import('./DomainEventService');
      const snapshotByTable: Record<SimpleTable, (id: number) => Promise<Record<string, any> | null>> = {
        fabricantes: EntitySnapshotService.getFabricanteSnapshot,
        tecnologias: EntitySnapshotService.getTecnologiaSnapshot,
        tipos_ativo: EntitySnapshotService.getTipoAtivoSnapshot,
      };
      const snapshot = await snapshotByTable[table](id);
      await DomainEventService.recordEvent({
        eventType,
        aggregateType: entityMap[table],
        aggregateId: id,
        businessUnitId,
        actorUserId: actorId,
        payload: {
          ...snapshot,
          codigoTerceirosAnterior: row.codigo_terceiros ?? null,
          codigoTerceirosNovo: updates.codigo_terceiros,
          changes: [{ field: 'codigo_terceiros', oldValue: row.codigo_terceiros ?? null, newValue: updates.codigo_terceiros }],
        },
      });
    }

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: `edicao_${table}`,
      entity: table,
      recordId: id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      oldValues: { nome: row.nome, codigo_terceiros: row.codigo_terceiros, status: row.status },
      newValues: updates
    });
  }

  static async updateFabricante(
    id: number, businessUnitId: number, payload: { nome?: string; status?: string; codigo_terceiros?: string | null },
    actorId: number, ip?: string, ua?: string
  ) {
    return this.updateSimple('fabricantes', id, businessUnitId, payload, actorId, ip, ua);
  }

  static async updateTecnologia(
    id: number, businessUnitId: number, payload: { nome?: string; status?: string; codigo_terceiros?: string | null },
    actorId: number, ip?: string, ua?: string
  ) {
    return this.updateSimple('tecnologias', id, businessUnitId, payload, actorId, ip, ua);
  }

  static async updateTipoAtivo(
    id: number, businessUnitId: number, payload: { nome?: string; status?: string; codigo_terceiros?: string | null },
    actorId: number, ip?: string, ua?: string
  ) {
    return this.updateSimple('tipos_ativo', id, businessUnitId, payload, actorId, ip, ua);
  }

  // ── DELETE (soft) ─────────────────────────────────────────────────────────

  private static async deleteSimple(
    table: SimpleTable,
    id: number,
    businessUnitId: number,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const row = await db(table).where({ id, business_unit_id: businessUnitId }).whereNull('deleted_at').first();
    if (!row) {
      throw Object.assign(new Error('Registro não encontrado.'), { status: 404 });
    }

    const now = new Date();
    await db(table).where({ id }).update({ status: 'INATIVO', deleted_at: now });

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: `inativacao_${table}`,
      entity: table,
      recordId: id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      oldValues: { nome: row.nome, status: row.status },
      newValues: { status: 'INATIVO', deleted_at: now.toISOString() }
    });
  }

  static async deleteFabricante(id: number, businessUnitId: number, actorId: number, ip?: string, ua?: string) {
    return this.deleteSimple('fabricantes', id, businessUnitId, actorId, ip, ua);
  }

  static async deleteTecnologia(id: number, businessUnitId: number, actorId: number, ip?: string, ua?: string) {
    return this.deleteSimple('tecnologias', id, businessUnitId, actorId, ip, ua);
  }

  static async deleteTipoAtivo(id: number, businessUnitId: number, actorId: number, ip?: string, ua?: string) {
    return this.deleteSimple('tipos_ativo', id, businessUnitId, actorId, ip, ua);
  }

  // ─── MODELOS DE ATIVO ────────────────────────────────────────────────────

  static async listModelosAtivo(businessUnitId: number, params: ListModelosParams): Promise<ListResult<any>> {
    const page = resolvePage(params.page);
    const pageSize = resolvePageSize(params.pageSize);
    const sort = resolveSort(params.sort, ALLOWED_SORT_MODELOS);
    const offset = (page - 1) * pageSize;

    const query = db('modelos_ativo as ma')
      .join('fabricantes as fab', 'ma.fabricante_id', 'fab.id')
      .leftJoin('tecnologias as tec', 'ma.tecnologia_id', 'tec.id')
      .join('tipos_ativo as ta', 'ma.tipo_ativo_id', 'ta.id')
      .where('ma.business_unit_id', businessUnitId)
      .whereNull('ma.deleted_at');

    if (params.status) {
      query.where('ma.status', params.status);
    }
    if (params.search) {
      query.andWhere(function () {
        this.where('ma.nome', 'like', `%${params.search}%`)
          .orWhere('ma.part_number', 'like', `%${params.search}%`)
          .orWhere('ma.codigo_terceiros', 'like', `%${params.search}%`)
          .orWhere('fab.nome', 'like', `%${params.search}%`);
      });
    }
    if (params.fabricante_id) {
      query.where('ma.fabricante_id', params.fabricante_id);
    }
    if (params.tecnologia_id) {
      query.where('ma.tecnologia_id', params.tecnologia_id);
    }
    if (params.tipo_ativo_id) {
      query.where('ma.tipo_ativo_id', params.tipo_ativo_id);
    }

    const totalRes = await query.clone().count('ma.id as count').first();
    const total = totalRes ? Number(totalRes.count) : 0;

    const data = await query
      .select(
        'ma.id',
        'ma.business_unit_id',
        'ma.fabricante_id',
        'fab.nome as fabricante_nome',
        'fab.codigo_terceiros as fabricante_codigo_terceiros',
        'ma.tecnologia_id',
        'tec.nome as tecnologia_nome',
        'tec.codigo_terceiros as tecnologia_codigo_terceiros',
        'ma.tipo_ativo_id',
        'ta.nome as tipo_ativo_nome',
        'ta.codigo_terceiros as tipo_ativo_codigo_terceiros',
        'ma.nome',
        'ma.part_number',
        'ma.codigo_terceiros',
        'ma.descricao',
        'ma.status',
        'ma.created_at',
        'ma.updated_at'
      )
      .orderBy(`ma.${sort}`, 'asc')
      .limit(pageSize)
      .offset(offset);

    return { data, total, page, pageSize };
  }

  static async getModeloAtivoById(id: number, businessUnitId: number): Promise<any> {
    const row = await db('modelos_ativo as ma')
      .join('fabricantes as fab', 'ma.fabricante_id', 'fab.id')
      .leftJoin('tecnologias as tec', 'ma.tecnologia_id', 'tec.id')
      .join('tipos_ativo as ta', 'ma.tipo_ativo_id', 'ta.id')
      .where('ma.id', id)
      .where('ma.business_unit_id', businessUnitId)
      .whereNull('ma.deleted_at')
      .select(
        'ma.id',
        'ma.business_unit_id',
        'ma.fabricante_id',
        'fab.nome as fabricante_nome',
        'fab.codigo_terceiros as fabricante_codigo_terceiros',
        'ma.tecnologia_id',
        'tec.nome as tecnologia_nome',
        'tec.codigo_terceiros as tecnologia_codigo_terceiros',
        'ma.tipo_ativo_id',
        'ta.nome as tipo_ativo_nome',
        'ta.codigo_terceiros as tipo_ativo_codigo_terceiros',
        'ma.nome',
        'ma.part_number',
        'ma.codigo_terceiros',
        'ma.descricao',
        'ma.status',
        'ma.created_at',
        'ma.updated_at'
      )
      .first();

    if (!row) {
      throw Object.assign(new Error('Modelo de ativo não encontrado.'), { status: 404 });
    }
    return row;
  }

  static async createModeloAtivo(
    businessUnitId: number,
    payload: {
      fabricante_id: number;
      tecnologia_id?: number | null;
      tipo_ativo_id: number;
      nome: string;
      part_number?: string;
      codigo_terceiros?: string;
      descricao?: string;
    },
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<{ id: number }> {
    const nome = (payload.nome || '').trim();
    if (!nome) {
      throw Object.assign(new Error('Nome é obrigatório.'), { status: 400, field: 'nome' });
    }
    if (!payload.fabricante_id) {
      throw Object.assign(new Error('Fabricante é obrigatório.'), { status: 400, field: 'fabricante_id' });
    }
    if (!payload.tipo_ativo_id) {
      throw Object.assign(new Error('Tipo de ativo é obrigatório.'), { status: 400, field: 'tipo_ativo_id' });
    }

    await this.validateRelations(businessUnitId, payload.fabricante_id, payload.tecnologia_id ?? null, payload.tipo_ativo_id);

    // Mesma regra do índice único do banco (ux_modelos_ativo_bu_nome_active): nome único na BU,
    // qualquer fabricante. Antes conferia por fabricante e o banco recusava com erro 500.
    const duplicate = await db('modelos_ativo')
      .where({ business_unit_id: businessUnitId, nome })
      .whereNull('deleted_at')
      .first();

    if (duplicate) {
      throw Object.assign(
        new Error(MODELO_DUPLICADO),
        { status: 400, field: 'nome' }
      );
    }

    const partNumber = (payload.part_number || '').trim() || null;
    const codigoTerceiros = (payload.codigo_terceiros || '').trim() || null;

    const [id] = await db('modelos_ativo').insert({
      business_unit_id: businessUnitId,
      fabricante_id: payload.fabricante_id,
      tecnologia_id: payload.tecnologia_id ?? null,
      tipo_ativo_id: payload.tipo_ativo_id,
      nome,
      part_number: partNumber,
      codigo_terceiros: codigoTerceiros,
      descricao: payload.descricao || null,
      status: 'ATIVO'
    });

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: 'criacao_modelos_ativo',
      entity: 'modelos_ativo',
      recordId: id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      newValues: { business_unit_id: businessUnitId, ...payload, nome, part_number: partNumber, codigo_terceiros: codigoTerceiros, status: 'ATIVO' }
    });

    const { DomainEventService } = await import('./DomainEventService');
    const createdSnapshot = await EntitySnapshotService.getModeloAtivoSnapshot(id);
    await DomainEventService.recordEvent({
      eventType: 'modelo_ativo.criado',
      aggregateType: 'modelo_ativo',
      aggregateId: id,
      businessUnitId,
      actorUserId: actorId,
      payload: { ...createdSnapshot },
    });

    return { id };
  }

  static async updateModeloAtivo(
    id: number,
    businessUnitId: number,
    payload: {
      fabricante_id?: number;
      tecnologia_id?: number | null;
      tipo_ativo_id?: number;
      nome?: string;
      part_number?: string | null;
      codigo_terceiros?: string | null;
      descricao?: string;
      status?: string;
    },
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const row = await db('modelos_ativo').where({ id, business_unit_id: businessUnitId }).whereNull('deleted_at').first();
    if (!row) {
      throw Object.assign(new Error('Modelo de ativo não encontrado.'), { status: 404 });
    }

    const updates: Record<string, any> = {};

    const newFabricanteId = payload.fabricante_id ?? row.fabricante_id;
    const newTecnologiaId = payload.tecnologia_id !== undefined ? payload.tecnologia_id : row.tecnologia_id;
    const newTipoAtivoId = payload.tipo_ativo_id ?? row.tipo_ativo_id;
    const relationsChanged =
      payload.fabricante_id !== undefined ||
      payload.tecnologia_id !== undefined ||
      payload.tipo_ativo_id !== undefined;

    if (relationsChanged) {
      await this.validateRelations(businessUnitId, newFabricanteId, newTecnologiaId, newTipoAtivoId);
    }

    if (payload.fabricante_id !== undefined) updates.fabricante_id = payload.fabricante_id;
    if (payload.tecnologia_id !== undefined) updates.tecnologia_id = payload.tecnologia_id ?? null;
    if (payload.tipo_ativo_id !== undefined) updates.tipo_ativo_id = payload.tipo_ativo_id;

    if (payload.nome !== undefined) {
      const trimmed = (payload.nome || '').trim();
      if (!trimmed) {
        throw Object.assign(new Error('Nome é obrigatório.'), { status: 400, field: 'nome' });
      }
      // Unicidade só depende do nome (índice do banco); trocar o fabricante não muda nada.
      if (trimmed !== row.nome) {
        const dup = await db('modelos_ativo')
          .where({ business_unit_id: businessUnitId, nome: trimmed })
          .whereNull('deleted_at')
          .whereNot({ id })
          .first();
        if (dup) {
          throw Object.assign(
            new Error(MODELO_DUPLICADO),
            { status: 400, field: 'nome' }
          );
        }
      }
      updates.nome = trimmed;
    }

    if (payload.part_number !== undefined) {
      updates.part_number = (payload.part_number || '').trim() || null;
    }

    if (payload.codigo_terceiros !== undefined) {
      updates.codigo_terceiros = (payload.codigo_terceiros || '').trim() || null;
    }

    if (payload.descricao !== undefined) {
      updates.descricao = (payload.descricao || '').trim() || null;
    }

    if (payload.status !== undefined) {
      if (!['ATIVO', 'INATIVO'].includes(payload.status)) {
        throw Object.assign(new Error('Status inválido. Use ATIVO ou INATIVO.'), { status: 400, field: 'status' });
      }
      updates.status = payload.status;
    }

    if (Object.keys(updates).length === 0) return;

    await db('modelos_ativo').where({ id }).update(updates);

    // Domain events for tracked changes
    const { DomainEventService } = await import('./DomainEventService');
    const modeloSnapshot = await EntitySnapshotService.getModeloAtivoSnapshot(id);

    const partNumberChanges = computeFieldChanges(row, updates, ['part_number']);
    if (partNumberChanges.length > 0) {
      await DomainEventService.recordEvent({
        eventType: 'modelo_ativo.part_number_alterado',
        aggregateType: 'modelo_ativo',
        aggregateId: id,
        businessUnitId,
        actorUserId: actorId,
        payload: {
          ...modeloSnapshot,
          partNumberAnterior: partNumberChanges[0].oldValue,
          partNumberNovo: partNumberChanges[0].newValue,
          changes: partNumberChanges,
        },
      });
    }

    const codigoTerceirosChanges = computeFieldChanges(row, updates, ['codigo_terceiros']);
    if (codigoTerceirosChanges.length > 0) {
      await DomainEventService.recordEvent({
        eventType: 'modelo_ativo.codigo_terceiros_alterado',
        aggregateType: 'modelo_ativo',
        aggregateId: id,
        businessUnitId,
        actorUserId: actorId,
        payload: {
          ...modeloSnapshot,
          codigoTerceirosAnterior: codigoTerceirosChanges[0].oldValue,
          codigoTerceirosNovo: codigoTerceirosChanges[0].newValue,
          changes: codigoTerceirosChanges,
        },
      });
    }

    // Generic catch-all — fields with no dedicated event above.
    const genericChanges = computeFieldChanges(row, updates, [
      'fabricante_id', 'tecnologia_id', 'tipo_ativo_id', 'nome', 'descricao', 'status',
    ]);
    if (genericChanges.length > 0) {
      await DomainEventService.recordEvent({
        eventType: 'modelo_ativo.alterado',
        aggregateType: 'modelo_ativo',
        aggregateId: id,
        businessUnitId,
        actorUserId: actorId,
        // `alteracoes` kept for backward compat (previously the only field here).
        payload: { ...modeloSnapshot, alteracoes: updates, changes: genericChanges },
      });
    }

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: 'edicao_modelos_ativo',
      entity: 'modelos_ativo',
      recordId: id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      oldValues: {
        nome: row.nome,
        fabricante_id: row.fabricante_id,
        tecnologia_id: row.tecnologia_id,
        tipo_ativo_id: row.tipo_ativo_id,
        part_number: row.part_number,
        codigo_terceiros: row.codigo_terceiros,
        status: row.status
      },
      newValues: updates
    });
  }

  static async deleteModeloAtivo(
    id: number, businessUnitId: number, actorId: number, ip?: string, ua?: string
  ): Promise<void> {
    const row = await db('modelos_ativo').where({ id, business_unit_id: businessUnitId }).whereNull('deleted_at').first();
    if (!row) {
      throw Object.assign(new Error('Modelo de ativo não encontrado.'), { status: 404 });
    }

    const now = new Date();
    await db('modelos_ativo').where({ id }).update({ status: 'INATIVO', deleted_at: now });

    await AuditService.log({
      actorUserId: actorId,
      action: 'inativacao_modelos_ativo',
      entity: 'modelos_ativo',
      recordId: id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      oldValues: { nome: row.nome, status: row.status },
      newValues: { status: 'INATIVO', deleted_at: now.toISOString() }
    });
  }

  // ── private validation ────────────────────────────────────────────────────

  private static async validateRelations(
    businessUnitId: number,
    fabricanteId: number,
    tecnologiaId: number | null,
    tipoAtivoId: number
  ): Promise<void> {
    const fabricante = await db('fabricantes')
      .where({ id: fabricanteId, business_unit_id: businessUnitId, status: 'ATIVO' })
      .whereNull('deleted_at')
      .first();
    if (!fabricante) {
      throw Object.assign(
        new Error('Fabricante não encontrado, inativo ou pertencente a outra Business Unit.'),
        { status: 400 }
      );
    }

    if (tecnologiaId) {
      const tecnologia = await db('tecnologias')
        .where({ id: tecnologiaId, business_unit_id: businessUnitId, status: 'ATIVO' })
        .whereNull('deleted_at')
        .first();
      if (!tecnologia) {
        throw Object.assign(
          new Error('Tecnologia não encontrada, inativa ou pertencente a outra Business Unit.'),
          { status: 400 }
        );
      }
    }

    const tipoAtivo = await db('tipos_ativo')
      .where({ id: tipoAtivoId, business_unit_id: businessUnitId, status: 'ATIVO' })
      .whereNull('deleted_at')
      .first();
    if (!tipoAtivo) {
      throw Object.assign(
        new Error('Tipo de ativo não encontrado, inativo ou pertencente a outra Business Unit.'),
        { status: 400 }
      );
    }
  }
}
