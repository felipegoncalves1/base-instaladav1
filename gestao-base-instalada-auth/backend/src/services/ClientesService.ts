import db from '../config/db';
import { AuditService } from './AuditService';
import { computeFieldChanges } from '../utils/domainEventDiff';
import { CNPJ_DV_MESSAGE, CNPJ_FORMAT_MESSAGE, isCnpjFormat, isValidCnpj, normalizeCnpj } from '../utils/cnpj';
import type { OperationalScope } from './OperationalScopeService';
import { versionedUpdate } from '../utils/concurrency';

export interface ListClientesParams {
  page?: number;
  pageSize?: number;
  search?: string;
  status?: string;
  cnpj?: string;
  codigo_terceiros?: string;
  projeto_id?: number;
  contrato_id?: number;
  sort?: string;
}

export interface CreateClientePayload {
  razao_social: string;
  nome_fantasia?: string;
  cnpj: string;
  endereco: string;
  codigo_terceiros?: string;
  status?: string;
  projetoIds?: number[];
  contratoIds?: number[];
}

export interface UpdateClientePayload {
  razao_social?: string;
  nome_fantasia?: string;
  cnpj?: string;
  endereco?: string;
  codigo_terceiros?: string;
  status?: string;
  projetoIds?: number[];
  contratoIds?: number[];
}

const VALID_STATUSES = ['ATIVO', 'INATIVO'];
const ALLOWED_SORT = ['razao_social', 'nome_fantasia', 'cnpj', 'status', 'created_at', 'codigo_terceiros'];

function resolvePage(p?: number): number { return p && p > 0 ? p : 1; }
function resolvePageSize(ps?: number): number { return Math.min(ps && ps > 0 ? ps : 10, 100); }
function resolveSort(raw?: string): string { return raw && ALLOWED_SORT.includes(raw) ? raw : 'razao_social'; }

/**
 * CNPJ numérico ou alfanumérico. O formato é sempre conferido; os dígitos
 * verificadores só quando o CNPJ é novo ou alterado — cadastros antigos com DV
 * fora do padrão continuam editáveis nos outros campos.
 */
function assertCnpj(cnpj: string, checkDigits: boolean): void {
  if (!isCnpjFormat(cnpj)) {
    throw Object.assign(new Error(CNPJ_FORMAT_MESSAGE), { status: 400, field: 'cnpj' });
  }
  if (checkDigits && !isValidCnpj(cnpj)) {
    throw Object.assign(new Error(CNPJ_DV_MESSAGE), { status: 400, field: 'cnpj' });
  }
}

export class ClientesService {
  static async listClientes(
    businessUnitId: number,
    _scope: OperationalScope,
    params: ListClientesParams
  ): Promise<any> {
    const page = resolvePage(params.page);
    const pageSize = resolvePageSize(params.pageSize);
    const sort = resolveSort(params.sort);
    const offset = (page - 1) * pageSize;

    const query = db('clientes')
      .where('business_unit_id', businessUnitId)
      .whereNull('deleted_at');

    if (params.status) query.where('status', params.status);

    if (params.cnpj) query.where('cnpj', 'like', `%${normalizeCnpj(params.cnpj)}%`);

    if (params.codigo_terceiros) query.where('codigo_terceiros', 'like', `%${params.codigo_terceiros}%`);

    if (params.search) {
      query.andWhere(function () {
        this.where('razao_social', 'like', `%${params.search}%`)
          .orWhere('nome_fantasia', 'like', `%${params.search}%`)
          .orWhere('cnpj', 'like', `%${params.search}%`)
          .orWhere('codigo_terceiros', 'like', `%${params.search}%`)
          .orWhere('endereco', 'like', `%${params.search}%`);
      });
    }

    if (params.projeto_id) {
      query.whereExists(
        db('cliente_projetos as cp')
          .select(db.raw('1'))
          .whereRaw('cp.cliente_id = clientes.id')
          .where('cp.projeto_id', params.projeto_id)
          .where('cp.ativo', true)
          .whereNull('cp.deleted_at')
      );
    }

    if (params.contrato_id) {
      query.whereExists(
        db('cliente_contratos as cc')
          .select(db.raw('1'))
          .whereRaw('cc.cliente_id = clientes.id')
          .where('cc.contrato_id', params.contrato_id)
          .where('cc.ativo', true)
          .whereNull('cc.deleted_at')
      );
    }

    const totalRes = await query.clone().count('id as count').first();
    const total = totalRes ? Number(totalRes.count) : 0;

    const data = await query
      .select('id', 'business_unit_id', 'razao_social', 'nome_fantasia', 'cnpj',
        'endereco', 'codigo_terceiros', 'status', 'created_at', 'updated_at')
      .orderBy(sort, 'asc')
      .limit(pageSize)
      .offset(offset);

    return { data, total, page, pageSize };
  }

  static async getClienteById(id: number, businessUnitId: number, _scope: OperationalScope): Promise<any> {
    const row = await db('clientes')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .select('id', 'business_unit_id', 'razao_social', 'nome_fantasia', 'cnpj',
        'endereco', 'codigo_terceiros', 'status', 'created_at', 'updated_at')
      .first();

    if (!row) throw Object.assign(new Error('Cliente não encontrado.'), { status: 404 });

    const projLinks = await db('cliente_projetos')
      .where({ cliente_id: id, business_unit_id: businessUnitId, ativo: true })
      .whereNull('deleted_at')
      .select('projeto_id');

    const ctrLinks = await db('cliente_contratos')
      .where({ cliente_id: id, business_unit_id: businessUnitId, ativo: true })
      .whereNull('deleted_at')
      .select('contrato_id');

    return {
      ...row,
      projetoIds: projLinks.map((l: any) => Number(l.projeto_id)),
      contratoIds: ctrLinks.map((l: any) => Number(l.contrato_id))
    };
  }

  static async createCliente(
    businessUnitId: number,
    payload: CreateClientePayload,
    scope: OperationalScope,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<{ id: number }> {
    const razaoSocial = (payload.razao_social || '').trim();
    if (!razaoSocial) throw Object.assign(new Error('Razão social é obrigatória.'), { status: 400, field: 'razao_social' });

    const rawCnpj = (payload.cnpj || '').trim();
    if (!rawCnpj) throw Object.assign(new Error('CNPJ é obrigatório.'), { status: 400, field: 'cnpj' });
    const cnpj = normalizeCnpj(rawCnpj);
    assertCnpj(cnpj, true);

    const endereco = (payload.endereco || '').trim();
    if (!endereco) throw Object.assign(new Error('Endereço é obrigatório.'), { status: 400, field: 'endereco' });

    await this.validateUniqueCnpjEndereco(businessUnitId, cnpj, endereco);

    const status = payload.status && VALID_STATUSES.includes(payload.status) ? payload.status : 'ATIVO';

    const [id] = await db('clientes').insert({
      business_unit_id: businessUnitId,
      razao_social: razaoSocial,
      nome_fantasia: (payload.nome_fantasia || '').trim() || null,
      cnpj,
      endereco,
      codigo_terceiros: (payload.codigo_terceiros || '').trim() || null,
      status
    });

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: 'criacao_cliente',
      entity: 'clientes',
      recordId: id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      newValues: { business_unit_id: businessUnitId, razao_social: razaoSocial, cnpj, status }
    });

    if (payload.projetoIds && payload.projetoIds.length > 0) {
      await this.syncVinculosProjetos(id, businessUnitId, payload.projetoIds, scope, actorId, ip, ua);
    }
    if (payload.contratoIds && payload.contratoIds.length > 0) {
      await this.syncVinculosContratos(id, businessUnitId, payload.contratoIds, scope, actorId, ip, ua);
    }

    return { id };
  }

  static async updateCliente(
    id: number,
    businessUnitId: number,
    payload: UpdateClientePayload,
    scope: OperationalScope,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const row = await db('clientes')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();
    if (!row) throw Object.assign(new Error('Cliente não encontrado.'), { status: 404 });

    const updates: Record<string, any> = {};

    if (payload.razao_social !== undefined) {
      const razaoSocial = (payload.razao_social || '').trim();
      if (!razaoSocial) throw Object.assign(new Error('Razão social é obrigatória.'), { status: 400, field: 'razao_social' });
      updates.razao_social = razaoSocial;
    }

    if (payload.nome_fantasia !== undefined) {
      updates.nome_fantasia = (payload.nome_fantasia || '').trim() || null;
    }

    let targetCnpj = row.cnpj;
    let targetEndereco = row.endereco;

    if (payload.cnpj !== undefined) {
      const rawCnpj = (payload.cnpj || '').trim();
      if (!rawCnpj) throw Object.assign(new Error('CNPJ é obrigatório.'), { status: 400, field: 'cnpj' });
      const cnpj = normalizeCnpj(rawCnpj);
      assertCnpj(cnpj, cnpj !== normalizeCnpj(row.cnpj ?? ''));
      targetCnpj = cnpj;
      updates.cnpj = cnpj;
    }

    if (payload.endereco !== undefined) {
      const endereco = (payload.endereco || '').trim();
      if (!endereco) throw Object.assign(new Error('Endereço é obrigatório.'), { status: 400, field: 'endereco' });
      targetEndereco = endereco;
      updates.endereco = endereco;
    }

    if ((payload.cnpj !== undefined || payload.endereco !== undefined) &&
        (targetCnpj !== row.cnpj || targetEndereco !== row.endereco)) {
      await this.validateUniqueCnpjEndereco(businessUnitId, targetCnpj, targetEndereco, id);
    }

    if (payload.codigo_terceiros !== undefined) {
      updates.codigo_terceiros = (payload.codigo_terceiros || '').trim() || null;
    }

    if (payload.status !== undefined) {
      if (!VALID_STATUSES.includes(payload.status)) {
        throw Object.assign(new Error(`Status inválido. Use: ${VALID_STATUSES.join(', ')}.`), { status: 400 });
      }
      updates.status = payload.status;
    }

    if (Object.keys(updates).length > 0) {
      await versionedUpdate(db, 'clientes', { id }, (payload as any).version, updates);

      await AuditService.log({
        actorUserId:    actorId,
        businessUnitId: businessUnitId,
        action: 'edicao_cliente',
        entity: 'clientes',
        recordId: id,
        result: 'SUCCESS',
        ipAddress: ip,
        userAgent: ua,
        oldValues: { razao_social: row.razao_social, cnpj: row.cnpj, status: row.status },
        newValues: updates
      });

      const changes = computeFieldChanges(row, updates, [
        'razao_social', 'nome_fantasia', 'cnpj', 'endereco', 'codigo_terceiros', 'status',
      ]);
      if (changes.length > 0) {
        const { DomainEventService } = await import('./DomainEventService');
        const { EntitySnapshotService } = await import('./EntitySnapshotService');
        const snapshot = await EntitySnapshotService.getClienteSnapshot(id);
        await DomainEventService.recordEvent({
          eventType: 'cliente.alterado',
          aggregateType: 'cliente',
          aggregateId: id,
          businessUnitId,
          actorUserId: actorId,
          payload: { ...snapshot, camposAlterados: changes.map(c => c.field), changes },
        });
      }
    }

    if (payload.projetoIds !== undefined) {
      await this.syncVinculosProjetos(id, businessUnitId, payload.projetoIds, scope, actorId, ip, ua);
    }
    if (payload.contratoIds !== undefined) {
      await this.syncVinculosContratos(id, businessUnitId, payload.contratoIds, scope, actorId, ip, ua);
    }
  }

  static async deleteCliente(
    id: number,
    businessUnitId: number,
    _scope: OperationalScope,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const row = await db('clientes')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();
    if (!row) throw Object.assign(new Error('Cliente não encontrado.'), { status: 404 });

    const cicloAtivo = await db('base_instalada_ciclos')
      .where({ cliente_id: id, situacao: 'ATIVO' })
      .whereNull('deleted_at')
      .first();
    if (cicloAtivo) {
      throw Object.assign(
        new Error('Este cliente possui ciclos ativos na base instalada e não pode ser inativado.'),
        { status: 409 }
      );
    }

    const now = new Date();
    await db('clientes').where({ id }).update({ status: 'INATIVO', deleted_at: now });

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: 'inativacao_cliente',
      entity: 'clientes',
      recordId: id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      oldValues: { razao_social: row.razao_social, status: row.status },
      newValues: { status: 'INATIVO', deleted_at: now.toISOString() }
    });
  }

  // ─── Vínculos Projetos ───────────────────────────────────────────────────────

  static async listClienteProjetos(
    clienteId: number,
    businessUnitId: number,
    scope: OperationalScope
  ): Promise<any[]> {
    await this.requireCliente(clienteId, businessUnitId);

    if (scope.accessMode === 'PROJECT_RESTRICTED' && scope.allowedProjectIds.length === 0) {
      return [];
    }

    const query = db('cliente_projetos as cp')
      .join('projetos as p', 'cp.projeto_id', 'p.id')
      .where('cp.cliente_id', clienteId)
      .where('cp.business_unit_id', businessUnitId)
      .where('cp.ativo', true)
      .whereNull('cp.deleted_at');

    if (scope.accessMode === 'PROJECT_RESTRICTED') {
      query.whereIn('cp.projeto_id', scope.allowedProjectIds);
    }

    return query.select(
      'cp.id', 'cp.projeto_id', 'p.codigo_projeto', 'p.nome_projeto',
      'p.status as projeto_status', 'cp.created_at'
    );
  }

  static async addClienteProjeto(
    clienteId: number,
    projetoId: number,
    businessUnitId: number,
    scope: OperationalScope,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    await this.requireCliente(clienteId, businessUnitId);
    await this.validateProjetoForVinculo(projetoId, businessUnitId, scope);

    const existing = await db('cliente_projetos')
      .where({ cliente_id: clienteId, projeto_id: projetoId, business_unit_id: businessUnitId, ativo: true })
      .whereNull('deleted_at')
      .first();
    if (existing) throw Object.assign(new Error('Vínculo cliente-projeto já existe.'), { status: 409 });

    await db('cliente_projetos').insert({
      business_unit_id: businessUnitId,
      cliente_id: clienteId,
      projeto_id: projetoId,
      ativo: true
    });

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: 'vinculo_cliente_projeto',
      entity: 'cliente_projetos',
      recordId: clienteId,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      newValues: { cliente_id: clienteId, projeto_id: projetoId }
    });
  }

  static async removeClienteProjeto(
    clienteId: number,
    projetoId: number,
    businessUnitId: number,
    _scope: OperationalScope,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    await this.requireCliente(clienteId, businessUnitId);

    const link = await db('cliente_projetos')
      .where({ cliente_id: clienteId, projeto_id: projetoId, business_unit_id: businessUnitId, ativo: true })
      .whereNull('deleted_at')
      .first();
    if (!link) throw Object.assign(new Error('Vínculo não encontrado.'), { status: 404 });

    await db('cliente_projetos').where({ id: link.id }).update({ ativo: false, deleted_at: new Date() });

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: 'remocao_vinculo_cliente_projeto',
      entity: 'cliente_projetos',
      recordId: clienteId,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      oldValues: { cliente_id: clienteId, projeto_id: projetoId }
    });
  }

  // ─── Vínculos Contratos ──────────────────────────────────────────────────────

  static async listClienteContratos(
    clienteId: number,
    businessUnitId: number,
    scope: OperationalScope,
    projetoId?: number
  ): Promise<any[]> {
    await this.requireCliente(clienteId, businessUnitId);

    if (scope.accessMode === 'PROJECT_RESTRICTED' && scope.allowedProjectIds.length === 0) {
      return [];
    }

    const query = db('cliente_contratos as cc')
      .join('contratos as c', 'cc.contrato_id', 'c.id')
      .join('projetos as p', 'c.projeto_id', 'p.id')
      .where('cc.cliente_id', clienteId)
      .where('cc.business_unit_id', businessUnitId)
      .where('cc.ativo', true)
      .whereNull('cc.deleted_at')
      .where('c.status', 'ATIVO');

    if (projetoId) {
      query.where('c.projeto_id', projetoId);
    }

    if (scope.accessMode === 'PROJECT_RESTRICTED') {
      query.whereIn('c.projeto_id', scope.allowedProjectIds);
    }

    return query.select(
      'cc.id', 'cc.contrato_id', 'c.numero_contrato', 'c.tipo',
      'c.status as contrato_status', 'p.id as projeto_id',
      'p.codigo_projeto', 'p.nome_projeto', 'cc.created_at'
    );
  }

  static async addClienteContrato(
    clienteId: number,
    contratoId: number,
    businessUnitId: number,
    scope: OperationalScope,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    await this.requireCliente(clienteId, businessUnitId);
    await this.validateContratoForVinculo(contratoId, businessUnitId, scope);

    const existing = await db('cliente_contratos')
      .where({ cliente_id: clienteId, contrato_id: contratoId, business_unit_id: businessUnitId, ativo: true })
      .whereNull('deleted_at')
      .first();
    if (existing) throw Object.assign(new Error('Vínculo cliente-contrato já existe.'), { status: 409 });

    await db('cliente_contratos').insert({
      business_unit_id: businessUnitId,
      cliente_id: clienteId,
      contrato_id: contratoId,
      ativo: true
    });

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: 'vinculo_cliente_contrato',
      entity: 'cliente_contratos',
      recordId: clienteId,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      newValues: { cliente_id: clienteId, contrato_id: contratoId }
    });
  }

  static async removeClienteContrato(
    clienteId: number,
    contratoId: number,
    businessUnitId: number,
    _scope: OperationalScope,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    await this.requireCliente(clienteId, businessUnitId);

    const link = await db('cliente_contratos')
      .where({ cliente_id: clienteId, contrato_id: contratoId, business_unit_id: businessUnitId, ativo: true })
      .whereNull('deleted_at')
      .first();
    if (!link) throw Object.assign(new Error('Vínculo não encontrado.'), { status: 404 });

    await db('cliente_contratos').where({ id: link.id }).update({ ativo: false, deleted_at: new Date() });

    await AuditService.log({
      actorUserId:    actorId,
      businessUnitId: businessUnitId,
      action: 'remocao_vinculo_cliente_contrato',
      entity: 'cliente_contratos',
      recordId: clienteId,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      oldValues: { cliente_id: clienteId, contrato_id: contratoId }
    });
  }

  // ─── Private helpers ─────────────────────────────────────────────────────────

  private static async requireCliente(id: number, businessUnitId: number): Promise<void> {
    const row = await db('clientes')
      .where({ id, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();
    if (!row) throw Object.assign(new Error('Cliente não encontrado.'), { status: 404 });
  }

  private static async validateUniqueCnpjEndereco(
    businessUnitId: number,
    cnpj: string,
    endereco: string,
    excludeId?: number
  ): Promise<void> {
    const query = db('clientes')
      .where({ business_unit_id: businessUnitId, cnpj, endereco })
      .whereNull('deleted_at');
    if (excludeId) query.whereNot({ id: excludeId });
    const dup = await query.first();
    if (dup) throw Object.assign(new Error('CNPJ e endereço já cadastrados para esta Business Unit.'), { status: 400, field: 'cnpj' });
  }

  private static async validateProjetoForVinculo(
    projetoId: number,
    businessUnitId: number,
    scope: OperationalScope
  ): Promise<void> {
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

  private static async validateContratoForVinculo(
    contratoId: number,
    businessUnitId: number,
    scope: OperationalScope
  ): Promise<void> {
    const contrato = await db('contratos')
      .where({ id: contratoId, business_unit_id: businessUnitId })
      .whereNull('deleted_at')
      .first();

    if (!contrato) {
      throw Object.assign(new Error('Contrato não encontrado ou não pertence à Business Unit ativa.'), { status: 400, field: 'contrato_id' });
    }
    if (contrato.status !== 'ATIVO') {
      throw Object.assign(new Error('O contrato informado não está ativo.'), { status: 400, field: 'contrato_id' });
    }
    if (scope.accessMode === 'PROJECT_RESTRICTED' && !scope.allowedProjectIds.includes(Number(contrato.projeto_id))) {
      throw Object.assign(new Error('Acesso não autorizado ao contrato informado.'), { status: 403 });
    }
  }

  private static async syncVinculosProjetos(
    clienteId: number,
    businessUnitId: number,
    projetoIds: number[],
    scope: OperationalScope,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const currentLinks = await db('cliente_projetos')
      .where({ cliente_id: clienteId, business_unit_id: businessUnitId, ativo: true })
      .whereNull('deleted_at')
      .select('id', 'projeto_id');

    const currentIds = currentLinks.map((l: any) => Number(l.projeto_id));
    const targetIds = projetoIds.map(Number);

    // Add new links
    for (const projetoId of targetIds.filter(id => !currentIds.includes(id))) {
      await this.addClienteProjeto(clienteId, projetoId, businessUnitId, scope, actorId, ip, ua);
    }

    // Remove links no longer in the target list, including cascading contrato links
    for (const link of currentLinks.filter((l: any) => !targetIds.includes(Number(l.projeto_id)))) {
      const now = new Date();
      await db('cliente_projetos').where({ id: link.id }).update({ ativo: false, deleted_at: now });

      await AuditService.log({
        actorUserId: actorId,
        action: 'remocao_vinculo_cliente_projeto',
        entity: 'cliente_projetos',
        recordId: clienteId,
        result: 'SUCCESS',
        ipAddress: ip,
        userAgent: ua,
        oldValues: { cliente_id: clienteId, projeto_id: link.projeto_id }
      });

      // Cascade: remove contrato links whose contrato belongs to the removed projeto
      const orphanContratoLinks = await db('cliente_contratos as cc')
        .join('contratos as c', 'cc.contrato_id', 'c.id')
        .where('cc.cliente_id', clienteId)
        .where('cc.business_unit_id', businessUnitId)
        .where('cc.ativo', true)
        .whereNull('cc.deleted_at')
        .where('c.projeto_id', Number(link.projeto_id))
        .select('cc.id', 'cc.contrato_id');

      for (const cl of orphanContratoLinks) {
        await db('cliente_contratos').where({ id: cl.id }).update({ ativo: false, deleted_at: now });
        await AuditService.log({
          actorUserId:    actorId,
          businessUnitId: businessUnitId,
          action: 'remocao_vinculo_cliente_contrato',
          entity: 'cliente_contratos',
          recordId: clienteId,
          result: 'SUCCESS',
          ipAddress: ip,
          userAgent: ua,
          oldValues: { cliente_id: clienteId, contrato_id: cl.contrato_id }
        });
      }
    }
  }

  private static async syncVinculosContratos(
    clienteId: number,
    businessUnitId: number,
    contratoIds: number[],
    scope: OperationalScope,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const currentLinks = await db('cliente_contratos')
      .where({ cliente_id: clienteId, business_unit_id: businessUnitId, ativo: true })
      .whereNull('deleted_at')
      .select('id', 'contrato_id');

    const currentIds = currentLinks.map((l: any) => Number(l.contrato_id));
    const targetIds = contratoIds.map(Number);

    for (const contratoId of targetIds.filter(id => !currentIds.includes(id))) {
      await this.addClienteContrato(clienteId, contratoId, businessUnitId, scope, actorId, ip, ua);
    }

    for (const link of currentLinks.filter((l: any) => !targetIds.includes(Number(l.contrato_id)))) {
      await db('cliente_contratos').where({ id: link.id }).update({ ativo: false, deleted_at: new Date() });
      await AuditService.log({
        actorUserId:    actorId,
        businessUnitId: businessUnitId,
        action: 'remocao_vinculo_cliente_contrato',
        entity: 'cliente_contratos',
        recordId: clienteId,
        result: 'SUCCESS',
        ipAddress: ip,
        userAgent: ua,
        oldValues: { cliente_id: clienteId, contrato_id: link.contrato_id }
      });
    }
  }
}
