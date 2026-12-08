import db from '../config/db';
import { AuditService } from './AuditService';
import { computeFieldChanges } from '../utils/domainEventDiff';
import { EntitySnapshotService } from './EntitySnapshotService';
import { versionedUpdate } from '../utils/concurrency';

export interface ListProjetosParams {
  page?: number;
  pageSize?: number;
  search?: string;
  status?: string;
  segmento?: string;
  codigo_projeto?: string;
  data_inicio?: string;
  data_fim?: string;
  sort?: string;
}

export interface CreateProjetoPayload {
  codigo_projeto: string;
  nome_projeto: string;
  descricao?: string;
  segmento?: string;
  data_inicio?: string;
  data_fim?: string;
  status?: string;
  clienteIds?: number[];
}

export interface UpdateProjetoPayload {
  codigo_projeto?: string;
  nome_projeto?: string;
  descricao?: string;
  segmento?: string;
  data_inicio?: string;
  data_fim?: string;
  status?: string;
  clienteIds?: number[];
}

const VALID_STATUSES = ['ATIVO', 'INATIVO', 'CONCLUIDO', 'CANCELADO'];
const ALLOWED_SORT = ['nome_projeto', 'codigo_projeto', 'status', 'data_inicio', 'data_fim', 'created_at', 'segmento'];

function resolvePage(p?: number): number { return p && p > 0 ? p : 1; }
function resolvePageSize(ps?: number): number { return Math.min(ps && ps > 0 ? ps : 10, 100); }
function resolveSort(raw?: string): string { return raw && ALLOWED_SORT.includes(raw) ? raw : 'nome_projeto'; }

export class ProjetosService {
  static async listProjetos(businessUnitId: number, params: ListProjetosParams): Promise<any> {
    const page = resolvePage(params.page);
    const pageSize = resolvePageSize(params.pageSize);
    const sort = resolveSort(params.sort);
    const offset = (page - 1) * pageSize;

    const query = db('projetos')
      .where('business_unit_id', businessUnitId)
      .whereNull('deleted_at');

    if (params.status) query.where('status', params.status);
    if (params.segmento) query.where('segmento', 'like', `%${params.segmento}%`);
    if (params.codigo_projeto) query.where('codigo_projeto', 'like', `%${params.codigo_projeto}%`);
    if (params.data_inicio) query.where('data_inicio', '>=', params.data_inicio);
    if (params.data_fim) query.where('data_fim', '<=', params.data_fim);
    if (params.search) {
      query.andWhere(function () {
        this.where('codigo_projeto', 'like', `%${params.search}%`)
          .orWhere('nome_projeto', 'like', `%${params.search}%`)
          .orWhere('descricao', 'like', `%${params.search}%`);
      });
    }

    const totalRes = await query.clone().count('id as count').first();
    const total = totalRes ? Number(totalRes.count) : 0;

    const data = await query
      .select('id', 'business_unit_id', 'codigo_projeto', 'nome_projeto', 'descricao',
        'segmento', 'data_inicio', 'data_fim', 'status', 'created_at', 'updated_at')
      .orderBy(sort, 'asc')
      .limit(pageSize)
      .offset(offset);

    return { data, total, page, pageSize };
  }

  static async getProjetoById(id: number, businessUnitId: number): Promise<any> {
    const row = await db('projetos')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .select('id', 'business_unit_id', 'codigo_projeto', 'nome_projeto', 'descricao',
        'segmento', 'data_inicio', 'data_fim', 'status', 'created_at', 'updated_at')
      .first();

    if (!row) throw Object.assign(new Error('Projeto não encontrado.'), { status: 404 });

    const clienteLinks = await db('cliente_projetos')
      .where({ projeto_id: id, business_unit_id: businessUnitId, ativo: true })
      .whereNull('deleted_at')
      .pluck('cliente_id');

    return { ...row, clienteIds: clienteLinks.map(Number) };
  }

  static async getProjetoClientes(projetoId: number, businessUnitId: number): Promise<any[]> {
    const row = await db('projetos')
      .where({ id: projetoId, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();
    if (!row) throw Object.assign(new Error('Projeto não encontrado.'), { status: 404 });

    return db('cliente_projetos as cp')
      .join('clientes as c', 'cp.cliente_id', 'c.id')
      .where({ 'cp.projeto_id': projetoId, 'cp.business_unit_id': businessUnitId, 'cp.ativo': true })
      .whereNull('cp.deleted_at')
      .select('cp.id', 'cp.cliente_id', 'c.nome_fantasia', 'c.razao_social', 'c.cnpj', 'cp.created_at');
  }

  static async createProjeto(
    businessUnitId: number,
    payload: CreateProjetoPayload,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<{ id: number }> {
    const codigo = (payload.codigo_projeto || '').trim();
    if (!codigo) throw Object.assign(new Error('Código do projeto é obrigatório.'), { status: 400, field: 'codigo_projeto' });

    const nome = (payload.nome_projeto || '').trim();
    if (!nome) throw Object.assign(new Error('Nome do projeto é obrigatório.'), { status: 400, field: 'nome_projeto' });
    if (nome.length > 200) throw Object.assign(new Error('Nome do projeto deve ter no máximo 200 caracteres.'), { status: 400, field: 'nome_projeto' });

    await this.validateUniqueCodigoProjeto(businessUnitId, codigo);
    this.validateDatas(payload.data_inicio, payload.data_fim);

    const status = payload.status && VALID_STATUSES.includes(payload.status) ? payload.status : 'ATIVO';

    const [id] = await db('projetos').insert({
      business_unit_id: businessUnitId,
      codigo_projeto: codigo,
      nome_projeto: nome,
      descricao: (payload.descricao || '').trim() || null,
      segmento: (payload.segmento || '').trim() || null,
      data_inicio: payload.data_inicio || null,
      data_fim: payload.data_fim || null,
      status
    });

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: 'criacao_projeto',
      entity: 'projetos',
      recordId: id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      newValues: { business_unit_id: businessUnitId, codigo_projeto: codigo, nome_projeto: nome, status }
    });

    if (payload.clienteIds && payload.clienteIds.length > 0) {
      await this.syncProjetoClientes(id, businessUnitId, payload.clienteIds, actorId, ip, ua);
    }

    return { id };
  }

  static async updateProjeto(
    id: number,
    businessUnitId: number,
    payload: UpdateProjetoPayload,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const row = await db('projetos')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();
    if (!row) throw Object.assign(new Error('Projeto não encontrado.'), { status: 404 });

    const updates: Record<string, any> = {};

    if (payload.codigo_projeto !== undefined) {
      const codigo = (payload.codigo_projeto || '').trim();
      if (!codigo) throw Object.assign(new Error('Código do projeto é obrigatório.'), { status: 400, field: 'codigo_projeto' });
      if (codigo !== row.codigo_projeto) {
        await this.validateUniqueCodigoProjeto(businessUnitId, codigo, id);
      }
      updates.codigo_projeto = codigo;
    }

    if (payload.nome_projeto !== undefined) {
      const nome = (payload.nome_projeto || '').trim();
      if (!nome) throw Object.assign(new Error('Nome do projeto é obrigatório.'), { status: 400, field: 'nome_projeto' });
      if (nome.length > 200) throw Object.assign(new Error('Nome do projeto deve ter no máximo 200 caracteres.'), { status: 400, field: 'nome_projeto' });
      updates.nome_projeto = nome;
    }

    if (payload.descricao !== undefined) {
      updates.descricao = (payload.descricao || '').trim() || null;
    }

    if (payload.segmento !== undefined) {
      updates.segmento = (payload.segmento || '').trim() || null;
    }

    const toDateStr = (val: any): string | null => {
      if (!val) return null;
      if (typeof val === 'string') return val.substring(0, 10);
      if (val instanceof Date) return val.toISOString().substring(0, 10);
      return String(val).substring(0, 10);
    };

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

    if (Object.keys(updates).length > 0) {
      await versionedUpdate(db, 'projetos', { id }, (payload as any).version, updates);

      await AuditService.log({
        actorUserId:    actorId,
        businessUnitId: businessUnitId,
        action: 'edicao_projeto',
        entity: 'projetos',
        recordId: id,
        result: 'SUCCESS',
        ipAddress: ip,
        userAgent: ua,
        oldValues: { codigo_projeto: row.codigo_projeto, nome_projeto: row.nome_projeto, status: row.status },
        newValues: updates
      });

      const changes = computeFieldChanges(row, updates, [
        'codigo_projeto', 'nome_projeto', 'descricao', 'segmento', 'data_inicio', 'data_fim', 'status',
      ], { dateFields: ['data_inicio', 'data_fim'] });
      if (changes.length > 0) {
        const { DomainEventService } = await import('./DomainEventService');
        const snapshot = await EntitySnapshotService.getProjetoSnapshot(id);
        await DomainEventService.recordEvent({
          eventType: 'projeto.alterado',
          aggregateType: 'projeto',
          aggregateId: id,
          businessUnitId,
          actorUserId: actorId,
          payload: { ...snapshot, camposAlterados: changes.map(c => c.field), changes },
        });
      }
    }

    if (payload.clienteIds !== undefined) {
      await this.syncProjetoClientes(id, businessUnitId, payload.clienteIds, actorId, ip, ua);
    }
  }

  static async deleteProjeto(
    id: number,
    businessUnitId: number,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const row = await db('projetos')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();
    if (!row) throw Object.assign(new Error('Projeto não encontrado.'), { status: 404 });

    await this.validateNoActiveLinksForProjeto(id);

    const now = new Date();
    await db('projetos').where({ id }).update({ status: 'CANCELADO', deleted_at: now });

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: 'cancelamento_projeto',
      entity: 'projetos',
      recordId: id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      oldValues: { codigo_projeto: row.codigo_projeto, status: row.status },
      newValues: { status: 'CANCELADO', deleted_at: now.toISOString() }
    });
  }

  private static async syncProjetoClientes(
    projetoId: number,
    businessUnitId: number,
    clienteIds: number[],
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const { DomainEventService } = await import('./DomainEventService');

    await db.transaction(async (trx) => {
      const projetoSnapshot = await EntitySnapshotService.getProjetoSnapshot(projetoId, trx);
      const currentLinks = await trx('cliente_projetos as cp')
        .leftJoin('clientes as cl', 'cl.id', 'cp.cliente_id')
        .where({ 'cp.projeto_id': projetoId, 'cp.business_unit_id': businessUnitId, 'cp.ativo': true })
        .whereNull('cp.deleted_at')
        .select('cp.id', 'cp.cliente_id', 'cl.razao_social as cliente_razao_social');

      const currentClienteIds = currentLinks.map((l: any) => Number(l.cliente_id));
      const targetClienteIds = clienteIds.map(Number);

      const toAdd = targetClienteIds.filter(id => !currentClienteIds.includes(id));
      const toRemove = currentLinks.filter((l: any) => !targetClienteIds.includes(Number(l.cliente_id)));

      for (const clienteId of toAdd) {
        const cliente = await trx('clientes')
          .where({ id: clienteId, business_unit_id: businessUnitId, status: 'ATIVO' })
          .whereNull('deleted_at')
          .first();
        if (!cliente) {
          throw Object.assign(
            new Error(`Cliente ID ${clienteId} não encontrado, inativo ou pertencente a outra Business Unit.`),
            { status: 400 }
          );
        }

        // Reactivate soft-deleted link if it exists; otherwise insert new
        const softDeleted = await trx('cliente_projetos')
          .where({ projeto_id: projetoId, business_unit_id: businessUnitId, cliente_id: clienteId })
          .whereNotNull('deleted_at')
          .orderBy('id', 'desc')
          .first();

        if (softDeleted) {
          await trx('cliente_projetos')
            .where({ id: softDeleted.id })
            .update({ ativo: true, deleted_at: null });
        } else {
          await trx('cliente_projetos').insert({
            business_unit_id: businessUnitId,
            cliente_id: clienteId,
            projeto_id: projetoId,
            ativo: true
          });
        }

        await AuditService.log({
          actorUserId:    actorId,
          businessUnitId: businessUnitId,
          action: 'vinculo_projeto_cliente',
          entity: 'cliente_projetos',
          recordId: projetoId,
          result: 'SUCCESS',
          ipAddress: ip,
          userAgent: ua,
          newValues: { projeto_id: projetoId, cliente_id: clienteId }
        });

        await DomainEventService.recordEvent({
          eventType: 'projeto.cliente_vinculado',
          aggregateType: 'projeto',
          aggregateId: projetoId,
          businessUnitId,
          projetoId,
          actorUserId: actorId,
          payload: { ...projetoSnapshot, clienteId, clienteNome: cliente.razao_social }
        });
      }

      for (const link of toRemove) {
        const now = new Date();
        await trx('cliente_projetos').where({ id: link.id }).update({ ativo: false, deleted_at: now });

        await AuditService.log({
          actorUserId:    actorId,
          businessUnitId: businessUnitId,
          action: 'remocao_vinculo_projeto_cliente',
          entity: 'cliente_projetos',
          recordId: projetoId,
          result: 'SUCCESS',
          ipAddress: ip,
          userAgent: ua,
          oldValues: { projeto_id: projetoId, cliente_id: Number(link.cliente_id) }
        });

        await DomainEventService.recordEvent({
          eventType: 'projeto.cliente_desvinculado',
          aggregateType: 'projeto',
          aggregateId: projetoId,
          businessUnitId,
          projetoId,
          actorUserId: actorId,
          payload: { ...projetoSnapshot, clienteId: Number(link.cliente_id), clienteNome: link.cliente_razao_social }
        });
      }

      if (toAdd.length > 0 || toRemove.length > 0) {
        await DomainEventService.recordEvent({
          eventType: 'projeto.clientes_sincronizados',
          aggregateType: 'projeto',
          aggregateId: projetoId,
          businessUnitId,
          projetoId,
          actorUserId: actorId,
          payload: {
            ...projetoSnapshot,
            clienteIdsAntes: currentClienteIds,
            clienteIdsDepois: targetClienteIds,
            adicionados: toAdd,
            removidos: toRemove.map((l: any) => Number(l.cliente_id)),
          }
        });
      }
    });
  }

  private static async validateUniqueCodigoProjeto(
    businessUnitId: number,
    codigo: string,
    excludeId?: number
  ): Promise<void> {
    const query = db('projetos')
      .where({ business_unit_id: businessUnitId, codigo_projeto: codigo })
      .whereNull('deleted_at');
    if (excludeId) query.whereNot({ id: excludeId });
    const dup = await query.first();
    if (dup) throw Object.assign(new Error('Código do projeto já cadastrado nesta Business Unit.'), { status: 400, field: 'codigo_projeto' });
  }

  private static validateDatas(dataInicio?: string | null, dataFim?: string | null): void {
    if (dataInicio && dataFim && dataFim < dataInicio) {
      throw Object.assign(new Error('Data de fim deve ser maior ou igual à data de início.'), { status: 400, field: 'data_fim' });
    }
  }

  private static async validateNoActiveLinksForProjeto(projetoId: number): Promise<void> {
    const ciclo = await db('base_instalada_ciclos')
      .where({ projeto_id: projetoId, situacao: 'ATIVO' })
      .whereNull('deleted_at')
      .first();
    if (ciclo) {
      throw Object.assign(
        new Error('Este projeto possui ciclos ativos na base instalada e não pode ser cancelado.'),
        { status: 409 }
      );
    }
  }
}
