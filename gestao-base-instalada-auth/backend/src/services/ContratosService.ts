import db from '../config/db';
import { AuditService } from './AuditService';
import { computeFieldChanges } from '../utils/domainEventDiff';
import { EntitySnapshotService } from './EntitySnapshotService';
import type { OperationalScope } from './OperationalScopeService';
import { versionedUpdate } from '../utils/concurrency';

export interface ListContratosParams {
  page?: number;
  pageSize?: number;
  search?: string;
  status?: string;
  tipo?: string;
  projeto_id?: number;
  numero_contrato?: string;
  data_inicio?: string;
  data_fim?: string;
  sort?: string;
}

export interface CreateContratoPayload {
  projeto_id: number;
  numero_contrato: string;
  tipo: string;
  descricao?: string;
  data_inicio?: string;
  data_fim?: string;
  status?: string;
}

export interface UpdateContratoPayload {
  projeto_id?: number;
  numero_contrato?: string;
  tipo?: string;
  descricao?: string;
  data_inicio?: string;
  data_fim?: string;
  status?: string;
}

const VALID_STATUSES = ['ATIVO', 'INATIVO', 'ENCERRADO', 'CANCELADO'];
const VALID_TIPOS = ['CONTRATO', 'ADITIVO'];
const ALLOWED_SORT = ['numero_contrato', 'tipo', 'status', 'data_inicio', 'data_fim', 'created_at', 'projeto_id'];

function resolvePage(p?: number): number { return p && p > 0 ? p : 1; }
function resolvePageSize(ps?: number): number { return Math.min(ps && ps > 0 ? ps : 10, 100); }
function resolveSort(raw?: string): string { return raw && ALLOWED_SORT.includes(raw) ? raw : 'numero_contrato'; }

const toDateStr = (val: any): string | null => {
  if (!val) return null;
  if (typeof val === 'string') return val.substring(0, 10);
  if (val instanceof Date) return val.toISOString().substring(0, 10);
  return String(val).substring(0, 10);
};

export class ContratosService {
  static async listContratos(businessUnitId: number, scope: OperationalScope, params: ListContratosParams): Promise<any> {
    const page = resolvePage(params.page);
    const pageSize = resolvePageSize(params.pageSize);
    const sort = resolveSort(params.sort);
    const offset = (page - 1) * pageSize;

    const query = db('contratos as c')
      .join('projetos as p', 'c.projeto_id', 'p.id')
      .where('c.business_unit_id', businessUnitId)
      .whereNull('c.deleted_at');

    if (scope.accessMode === 'PROJECT_RESTRICTED' && scope.allowedProjectIds.length > 0) {
      query.whereIn('c.projeto_id', scope.allowedProjectIds);
    } else if (scope.accessMode === 'PROJECT_RESTRICTED' && scope.allowedProjectIds.length === 0) {
      return { data: [], total: 0, page, pageSize };
    }

    if (params.status) query.where('c.status', params.status);
    if (params.tipo) query.where('c.tipo', params.tipo);
    if (params.projeto_id) query.where('c.projeto_id', params.projeto_id);
    if (params.numero_contrato) query.where('c.numero_contrato', 'like', `%${params.numero_contrato}%`);
    if (params.data_inicio) query.where('c.data_inicio', '>=', params.data_inicio);
    if (params.data_fim) query.where('c.data_fim', '<=', params.data_fim);
    if (params.search) {
      query.andWhere(function () {
        this.where('c.numero_contrato', 'like', `%${params.search}%`)
          .orWhere('c.descricao', 'like', `%${params.search}%`)
          .orWhere('p.nome_projeto', 'like', `%${params.search}%`)
          .orWhere('p.codigo_projeto', 'like', `%${params.search}%`);
      });
    }

    const totalRes = await query.clone().count('c.id as count').first();
    const total = totalRes ? Number(totalRes.count) : 0;

    const data = await query
      .select(
        'c.id', 'c.business_unit_id', 'c.projeto_id', 'c.numero_contrato', 'c.tipo',
        'c.descricao', 'c.data_inicio', 'c.data_fim', 'c.status', 'c.created_at', 'c.updated_at',
        'p.codigo_projeto as projeto_codigo', 'p.nome_projeto as projeto_nome'
      )
      .orderBy(`c.${sort}`, 'asc')
      .limit(pageSize)
      .offset(offset);

    return { data, total, page, pageSize };
  }

  static async getContratoById(id: number, businessUnitId: number, scope: OperationalScope): Promise<any> {
    const query = db('contratos as c')
      .join('projetos as p', 'c.projeto_id', 'p.id')
      .where('c.id', id)
      .where('c.business_unit_id', businessUnitId)
      .whereNull('c.deleted_at')
      .select(
        'c.id', 'c.business_unit_id', 'c.projeto_id', 'c.numero_contrato', 'c.tipo',
        'c.descricao', 'c.data_inicio', 'c.data_fim', 'c.status', 'c.created_at', 'c.updated_at',
        'p.codigo_projeto as projeto_codigo', 'p.nome_projeto as projeto_nome'
      )
      .first();

    const row = await query;
    if (!row) throw Object.assign(new Error('Contrato não encontrado.'), { status: 404 });

    if (scope.accessMode === 'PROJECT_RESTRICTED' && !scope.allowedProjectIds.includes(Number(row.projeto_id))) {
      throw Object.assign(new Error('Acesso não autorizado a este contrato.'), { status: 403 });
    }

    return row;
  }

  static async createContrato(
    businessUnitId: number,
    payload: CreateContratoPayload,
    scope: OperationalScope,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<{ id: number }> {
    if (!payload.projeto_id) {
      throw Object.assign(new Error('Projeto é obrigatório.'), { status: 400, field: 'projeto_id' });
    }

    const numero = (payload.numero_contrato || '').trim();
    if (!numero) throw Object.assign(new Error('Número do contrato é obrigatório.'), { status: 400, field: 'numero_contrato' });

    const tipo = (payload.tipo || '').trim().toUpperCase();
    if (!tipo || !VALID_TIPOS.includes(tipo)) {
      throw Object.assign(new Error(`Tipo inválido. Use: ${VALID_TIPOS.join(', ')}.`), { status: 400 });
    }

    const projetoId = Number(payload.projeto_id);
    await this.validateProjeto(projetoId, businessUnitId, scope);
    await this.validateUniqueNumeroContrato(businessUnitId, projetoId, numero);
    this.validateDatas(payload.data_inicio, payload.data_fim);

    const status = payload.status && VALID_STATUSES.includes(payload.status) ? payload.status : 'ATIVO';

    const [id] = await db('contratos').insert({
      business_unit_id: businessUnitId,
      projeto_id: projetoId,
      numero_contrato: numero,
      tipo,
      descricao: (payload.descricao || '').trim() || null,
      data_inicio: payload.data_inicio || null,
      data_fim: payload.data_fim || null,
      status
    });

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: 'criacao_contrato',
      entity: 'contratos',
      recordId: id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      newValues: { business_unit_id: businessUnitId, projeto_id: projetoId, numero_contrato: numero, tipo, status }
    });

    return { id };
  }

  static async updateContrato(
    id: number,
    businessUnitId: number,
    payload: UpdateContratoPayload,
    scope: OperationalScope,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const row = await db('contratos')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();
    if (!row) throw Object.assign(new Error('Contrato não encontrado.'), { status: 404 });

    if (scope.accessMode === 'PROJECT_RESTRICTED' && !scope.allowedProjectIds.includes(Number(row.projeto_id))) {
      throw Object.assign(new Error('Acesso não autorizado a este contrato.'), { status: 403 });
    }

    const updates: Record<string, any> = {};

    const targetProjetoId = payload.projeto_id !== undefined ? Number(payload.projeto_id) : Number(row.projeto_id);

    if (payload.projeto_id !== undefined) {
      if (!payload.projeto_id) throw Object.assign(new Error('Projeto é obrigatório.'), { status: 400, field: 'projeto_id' });
      await this.validateProjeto(targetProjetoId, businessUnitId, scope);
      updates.projeto_id = targetProjetoId;
    }

    if (payload.numero_contrato !== undefined) {
      const numero = (payload.numero_contrato || '').trim();
      if (!numero) throw Object.assign(new Error('Número do contrato é obrigatório.'), { status: 400, field: 'numero_contrato' });
      if (numero !== row.numero_contrato || targetProjetoId !== Number(row.projeto_id)) {
        await this.validateUniqueNumeroContrato(businessUnitId, targetProjetoId, numero, id);
      }
      updates.numero_contrato = numero;
    } else if (payload.projeto_id !== undefined && targetProjetoId !== Number(row.projeto_id)) {
      await this.validateUniqueNumeroContrato(businessUnitId, targetProjetoId, row.numero_contrato, id);
    }

    if (payload.tipo !== undefined) {
      const tipo = (payload.tipo || '').trim().toUpperCase();
      if (!tipo || !VALID_TIPOS.includes(tipo)) {
        throw Object.assign(new Error(`Tipo inválido. Use: ${VALID_TIPOS.join(', ')}.`), { status: 400 });
      }
      updates.tipo = tipo;
    }

    if (payload.descricao !== undefined) {
      updates.descricao = (payload.descricao || '').trim() || null;
    }

    const newDataInicio = payload.data_inicio !== undefined ? (payload.data_inicio || null) : toDateStr(row.data_inicio);
    const newDataFim = payload.data_fim !== undefined ? (payload.data_fim || null) : toDateStr(row.data_fim);

    if (payload.data_inicio !== undefined || payload.data_fim !== undefined) {
      this.validateDatas(newDataInicio || undefined, newDataFim || undefined);
    }

    if (payload.data_inicio !== undefined) updates.data_inicio = payload.data_inicio || null;
    if (payload.data_fim !== undefined) updates.data_fim = payload.data_fim || null;

    if (payload.status !== undefined) {
      if (!VALID_STATUSES.includes(payload.status)) {
        throw Object.assign(new Error(`Status inválido. Use: ${VALID_STATUSES.join(', ')}.`), { status: 400 });
      }
      updates.status = payload.status;
    }

    if (Object.keys(updates).length === 0) return;

    await versionedUpdate(db, 'contratos', { id }, (payload as any).version, updates);

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: 'edicao_contrato',
      entity: 'contratos',
      recordId: id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      oldValues: { numero_contrato: row.numero_contrato, tipo: row.tipo, status: row.status, projeto_id: row.projeto_id },
      newValues: updates
    });

    const changes = computeFieldChanges(row, updates, [
      'projeto_id', 'numero_contrato', 'tipo', 'descricao', 'data_inicio', 'data_fim', 'status',
    ], { dateFields: ['data_inicio', 'data_fim'] });
    if (changes.length > 0) {
      const { DomainEventService } = await import('./DomainEventService');
      const snapshot = await EntitySnapshotService.getContratoSnapshot(id);
      await DomainEventService.recordEvent({
        eventType: 'contrato.alterado',
        aggregateType: 'contrato',
        aggregateId: id,
        businessUnitId,
        actorUserId: actorId,
        payload: { ...snapshot, camposAlterados: changes.map(c => c.field), changes },
      });
    }
  }

  static async deleteContrato(
    id: number,
    businessUnitId: number,
    scope: OperationalScope,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const row = await db('contratos')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();
    if (!row) throw Object.assign(new Error('Contrato não encontrado.'), { status: 404 });

    if (scope.accessMode === 'PROJECT_RESTRICTED' && !scope.allowedProjectIds.includes(Number(row.projeto_id))) {
      throw Object.assign(new Error('Acesso não autorizado a este contrato.'), { status: 403 });
    }

    await this.validateNoActiveLinksForContrato(id);

    const now = new Date();
    await db('contratos').where({ id }).update({ status: 'CANCELADO', deleted_at: now });

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: 'cancelamento_contrato',
      entity: 'contratos',
      recordId: id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      oldValues: { numero_contrato: row.numero_contrato, tipo: row.tipo, status: row.status },
      newValues: { status: 'CANCELADO', deleted_at: now.toISOString() }
    });
  }

  private static async validateProjeto(projetoId: number, businessUnitId: number, scope: OperationalScope): Promise<void> {
    const projeto = await db('projetos')
      .where({ id: projetoId, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();

    if (!projeto) {
      throw Object.assign(new Error('Projeto não encontrado ou não pertence à Business Unit ativa.'), { status: 400, field: 'projeto_id' });
    }

    if (projeto.status !== 'ATIVO') {
      throw Object.assign(new Error('O projeto informado não está ativo.'), { status: 400, field: 'projeto_id' });
    }

    if (scope.accessMode === 'PROJECT_RESTRICTED' && !scope.allowedProjectIds.includes(projetoId)) {
      throw Object.assign(new Error('Acesso não autorizado ao projeto informado.'), { status: 403 });
    }
  }

  private static async validateUniqueNumeroContrato(
    businessUnitId: number,
    projetoId: number,
    numero: string,
    excludeId?: number
  ): Promise<void> {
    const query = db('contratos')
      .where({ business_unit_id: businessUnitId, projeto_id: projetoId, numero_contrato: numero })
      .whereNull('deleted_at');
    if (excludeId) query.whereNot({ id: excludeId });
    const dup = await query.first();
    if (dup) throw Object.assign(new Error('Número do contrato já cadastrado neste projeto.'), { status: 400, field: 'numero_contrato' });
  }

  private static validateDatas(dataInicio?: string | null, dataFim?: string | null): void {
    if (dataInicio && dataFim && dataFim < dataInicio) {
      throw Object.assign(new Error('Data de fim deve ser maior ou igual à data de início.'), { status: 400, field: 'data_fim' });
    }
  }

  private static async validateNoActiveLinksForContrato(contratoId: number): Promise<void> {
    const ciclo = await db('base_instalada_ciclos')
      .where({ contrato_id: contratoId, situacao: 'ATIVO' })
      .whereNull('deleted_at')
      .first();
    if (ciclo) {
      throw Object.assign(
        new Error('Este contrato possui ciclos ativos na base instalada e não pode ser cancelado.'),
        { status: 409 }
      );
    }
  }
}
