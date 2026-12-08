import db from '../config/db';
import { AuditService } from './AuditService';
import { computeFieldChanges } from '../utils/domainEventDiff';
import { EntitySnapshotService } from './EntitySnapshotService';
import type { OperationalScope } from './OperationalScopeService';
import { versionedUpdate } from '../utils/concurrency';

// ─── Types ────────────────────────────────────────────────────────────────────

const VALID_STATUS     = ['ATIVO', 'INATIVO'] as const;
const VALID_TIPOS      = ['MATRIZ', 'FILIAL', 'CD', 'LOJA', 'ESCRITORIO', 'UNIDADE', 'OUTRO'] as const;
const ALLOWED_SORT     = ['nome', 'codigo_localidade', 'cidade', 'estado', 'status', 'created_at', 'tipo_localidade'];

export interface ListLocalidadesParams {
  page?: number;
  pageSize?: number;
  search?: string;
  cliente_id?: number;
  status?: string;
  cidade?: string;
  estado?: string;
  codigo_localidade?: string;
  sort?: string;
}

export interface CreateLocalidadePayload {
  cliente_id: number;
  codigo_localidade?: string | null;
  nome: string;
  tipo_localidade?: string;
  cnpj_unidade?: string | null;
  endereco?: string | null;
  numero?: string | null;
  complemento?: string | null;
  bairro?: string | null;
  cidade?: string | null;
  estado?: string | null;
  cep?: string | null;
  responsavel_nome?: string | null;
  responsavel_email?: string | null;
  responsavel_telefone?: string | null;
  status?: string;
}

export type UpdateLocalidadePayload = Partial<Omit<CreateLocalidadePayload, 'cliente_id'>>;

function resolvePage(p?: number)     { return p && p > 0 ? p : 1; }
function resolvePageSize(ps?: number){ return Math.min(ps && ps > 0 ? ps : 10, 200); }
function resolveSort(s?: string)     { return s && ALLOWED_SORT.includes(s) ? s : 'nome'; }

// ─── Service ──────────────────────────────────────────────────────────────────

export class LocalidadesService {

  /** Validate that cliente belongs to BU */
  private static async assertClienteBelongsToBu(clienteId: number, buId: number): Promise<void> {
    const c = await db('clientes').where({ id: clienteId, business_unit_id: buId }).whereNull('deleted_at').first();
    if (!c) throw Object.assign(new Error('Cliente não encontrado ou não pertence à BU ativa.'), { status: 400, field: 'cliente_id' });
  }

  /** Validate that localidade belongs to BU + is active + belongs to client */
  public static async validateForCiclo(
    localidadeId: number,
    buId: number,
    clienteId: number | null
  ): Promise<void> {
    const loc = await db('localidades').where({ id: localidadeId, business_unit_id: buId }).whereNull('deleted_at').first();
    if (!loc) throw Object.assign(new Error('Localidade não encontrada ou não pertence à BU ativa.'), { status: 400, field: 'localidade_id' });
    if (loc.status !== 'ATIVO') throw Object.assign(new Error('Localidade não está ativa.'), { status: 400, field: 'localidade_id' });
    if (clienteId && loc.cliente_id !== clienteId) {
      throw Object.assign(new Error('Localidade não pertence ao cliente informado no ciclo.'), { status: 400, field: 'localidade_id' });
    }
  }

  // ── List ──────────────────────────────────────────────────────────────────

  public static async listLocalidades(
    buId: number,
    scope: OperationalScope,
    params: ListLocalidadesParams
  ) {
    const page     = resolvePage(params.page);
    const pageSize = resolvePageSize(params.pageSize);
    const sort     = resolveSort(params.sort);
    const offset   = (page - 1) * pageSize;

    let q = db('localidades as l')
      .join('clientes as c', 'c.id', 'l.cliente_id')
      .where('l.business_unit_id', buId)
      .whereNull('l.deleted_at');

    // PROJECT_RESTRICTED: only show localidades of clients linked to allowed projects
    if (!scope.isGlobalBuAccess && scope.allowedProjectIds.length > 0) {
      q = q.whereExists(
        db('cliente_projetos as cp')
          .whereRaw('cp.cliente_id = l.cliente_id')
          .whereIn('cp.projeto_id', scope.allowedProjectIds)
          .where('cp.ativo', true)
          .whereNull('cp.deleted_at')
          .select(db.raw('1'))
      );
    } else if (!scope.isGlobalBuAccess && scope.allowedProjectIds.length === 0) {
      return { data: [], total: 0, page, pageSize };
    }

    if (params.status) q = q.where('l.status', params.status);
    if (params.cliente_id) q = q.where('l.cliente_id', params.cliente_id);
    if (params.cidade) q = q.where('l.cidade', 'like', `%${params.cidade}%`);
    if (params.estado) q = q.where('l.estado', params.estado);
    if (params.codigo_localidade) q = q.where('l.codigo_localidade', 'like', `%${params.codigo_localidade}%`);
    if (params.search) {
      q = q.andWhere(b => {
        b.where('l.nome',             'like', `%${params.search}%`)
          .orWhere('l.codigo_localidade', 'like', `%${params.search}%`)
          .orWhere('l.cidade',           'like', `%${params.search}%`)
          .orWhere('l.bairro',           'like', `%${params.search}%`)
          .orWhere('c.razao_social',     'like', `%${params.search}%`);
      });
    }

    const totalRes = await q.clone().count('l.id as cnt').first() as any;
    const total = Number(totalRes?.cnt ?? 0);

    const data = await q
      .select(
        'l.id', 'l.cliente_id', 'c.razao_social as cliente_nome',
        'l.codigo_localidade', 'l.nome', 'l.tipo_localidade',
        'l.cnpj_unidade', 'l.endereco', 'l.numero', 'l.complemento',
        'l.bairro', 'l.cidade', 'l.estado', 'l.cep',
        'l.responsavel_nome', 'l.responsavel_email', 'l.responsavel_telefone',
        'l.status', 'l.created_at', 'l.updated_at'
      )
      .orderBy(`l.${sort}`, 'asc')
      .limit(pageSize)
      .offset(offset);

    return { data, total, page, pageSize };
  }

  // ── Get by id ─────────────────────────────────────────────────────────────

  public static async getLocalidadeById(id: number, buId: number, _scope: OperationalScope) {
    const loc = await db('localidades as l')
      .join('clientes as c', 'c.id', 'l.cliente_id')
      .where({ 'l.id': id, 'l.business_unit_id': buId })
      .whereNull('l.deleted_at')
      .select(
        'l.*', 'c.razao_social as cliente_nome'
      )
      .first();

    if (!loc) throw Object.assign(new Error('Localidade não encontrada.'), { status: 404 });
    return loc;
  }

  // ── Create ────────────────────────────────────────────────────────────────

  public static async createLocalidade(
    buId: number,
    payload: CreateLocalidadePayload,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<{ id: number }> {
    if (!payload.nome?.trim()) throw Object.assign(new Error('Nome é obrigatório.'), { status: 400, field: 'nome' });
    if (!payload.cliente_id)   throw Object.assign(new Error('Cliente é obrigatório.'), { status: 400, field: 'cliente_id' });

    await this.assertClienteBelongsToBu(payload.cliente_id, buId);

    if (payload.tipo_localidade && !VALID_TIPOS.includes(payload.tipo_localidade as any)) {
      throw Object.assign(new Error('Tipo de localidade inválido.'), { status: 400, field: 'tipo_localidade' });
    }

    // Check duplicate codigo_localidade per client
    if (payload.codigo_localidade?.trim()) {
      const dup = await db('localidades')
        .where({ business_unit_id: buId, cliente_id: payload.cliente_id, codigo_localidade: payload.codigo_localidade.trim() })
        .whereNull('deleted_at').first();
      if (dup) throw Object.assign(new Error('Código de localidade já existe para este cliente.'), { status: 409, field: 'codigo_localidade' });
    }

    const [id] = await db('localidades').insert({
      business_unit_id:   buId,
      cliente_id:         payload.cliente_id,
      codigo_localidade:  payload.codigo_localidade?.trim() || null,
      nome:               payload.nome.trim(),
      tipo_localidade:    payload.tipo_localidade || 'UNIDADE',
      cnpj_unidade:       payload.cnpj_unidade?.trim() || null,
      endereco:           payload.endereco?.trim() || null,
      numero:             payload.numero?.trim() || null,
      complemento:        payload.complemento?.trim() || null,
      bairro:             payload.bairro?.trim() || null,
      cidade:             payload.cidade?.trim() || null,
      estado:             payload.estado?.trim().toUpperCase() || null,
      cep:                payload.cep?.replace(/\D/g, '') || null,
      responsavel_nome:   payload.responsavel_nome?.trim() || null,
      responsavel_email:  payload.responsavel_email?.trim() || null,
      responsavel_telefone: payload.responsavel_telefone?.replace(/\D/g, '') || null,
      status:             payload.status && VALID_STATUS.includes(payload.status as any) ? payload.status : 'ATIVO',
    });

    await AuditService.log({
      actorUserId: actorId, businessUnitId: buId, action: 'criacao_localidade', entity: 'localidades',
      recordId: id, result: 'SUCCESS', ipAddress: ip, userAgent: ua,
      newValues: { business_unit_id: buId, cliente_id: payload.cliente_id, nome: payload.nome, codigo_localidade: payload.codigo_localidade },
    });

    // Domain event: localidade.criada
    const { DomainEventService } = await import('./DomainEventService');
    const createdSnapshot = await EntitySnapshotService.getLocalidadeSnapshot(id);
    await DomainEventService.recordEvent({
      eventType: 'localidade.criada', aggregateType: 'localidade', aggregateId: id,
      businessUnitId: buId, clienteId: payload.cliente_id, localidadeId: id, actorUserId: actorId,
      payload: { ...createdSnapshot },
    });

    return { id };
  }

  // ── Update ────────────────────────────────────────────────────────────────

  public static async updateLocalidade(
    id: number,
    buId: number,
    payload: UpdateLocalidadePayload,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const existing = await db('localidades').where({ id, business_unit_id: buId }).whereNull('deleted_at').first();
    if (!existing) throw Object.assign(new Error('Localidade não encontrada.'), { status: 404 });

    const updates: Record<string, any> = {};

    if (payload.nome !== undefined) {
      // nome: null quebrava em .trim() (erro 500)
      const nome = typeof payload.nome === 'string' ? payload.nome.trim() : '';
      if (!nome) throw Object.assign(new Error('Nome é obrigatório.'), { status: 400, field: 'nome' });
      updates.nome = nome;
    }
    if (payload.tipo_localidade !== undefined) {
      // Mesma regra do cadastro (antes, tipo inválido na edição caía em erro do banco: 500)
      if (!VALID_TIPOS.includes(payload.tipo_localidade as any)) {
        throw Object.assign(new Error('Tipo de localidade inválido.'), { status: 400, field: 'tipo_localidade' });
      }
      updates.tipo_localidade = payload.tipo_localidade;
    }
    if (payload.codigo_localidade !== undefined) {
      const code = payload.codigo_localidade?.trim() || null;
      if (code) {
        const dup = await db('localidades')
          .where({ business_unit_id: buId, cliente_id: existing.cliente_id, codigo_localidade: code })
          .whereNull('deleted_at').whereNot({ id }).first();
        if (dup) throw Object.assign(new Error('Código de localidade já existe para este cliente.'), { status: 409, field: 'codigo_localidade' });
      }
      updates.codigo_localidade = code;
    }
    if (payload.cnpj_unidade    !== undefined) updates.cnpj_unidade        = payload.cnpj_unidade?.trim() || null;
    if (payload.endereco        !== undefined) updates.endereco             = payload.endereco?.trim() || null;
    if (payload.numero          !== undefined) updates.numero               = payload.numero?.trim() || null;
    if (payload.complemento     !== undefined) updates.complemento          = payload.complemento?.trim() || null;
    if (payload.bairro          !== undefined) updates.bairro               = payload.bairro?.trim() || null;
    if (payload.cidade          !== undefined) updates.cidade               = payload.cidade?.trim() || null;
    if (payload.estado          !== undefined) updates.estado               = payload.estado?.trim().toUpperCase() || null;
    if (payload.cep             !== undefined) updates.cep                  = payload.cep?.replace(/\D/g, '') || null;
    if (payload.responsavel_nome  !== undefined) updates.responsavel_nome   = payload.responsavel_nome?.trim() || null;
    if (payload.responsavel_email !== undefined) updates.responsavel_email  = payload.responsavel_email?.trim() || null;
    if (payload.responsavel_telefone !== undefined) updates.responsavel_telefone = payload.responsavel_telefone?.replace(/\D/g, '') || null;
    if (payload.status          !== undefined) {
      if (!VALID_STATUS.includes(payload.status as any)) throw Object.assign(new Error('Status inválido.'), { status: 400, field: 'status' });
      updates.status = payload.status;
    }

    if (Object.keys(updates).length === 0) return;

    await versionedUpdate(db, 'localidades', { id }, (payload as any).version, updates);

    await AuditService.log({
      actorUserId: actorId, businessUnitId: buId, action: 'edicao_localidade', entity: 'localidades',
      recordId: id, result: 'SUCCESS', ipAddress: ip, userAgent: ua,
      oldValues: { nome: existing.nome, status: existing.status },
      newValues: updates,
    });

    const changes = computeFieldChanges(existing, updates, [
      'nome', 'tipo_localidade', 'codigo_localidade', 'cnpj_unidade', 'endereco', 'numero',
      'complemento', 'bairro', 'cidade', 'estado', 'cep',
      'responsavel_nome', 'responsavel_email', 'responsavel_telefone', 'status',
    ]);
    if (changes.length > 0) {
      const { DomainEventService } = await import('./DomainEventService');
      const snapshot = await EntitySnapshotService.getLocalidadeSnapshot(id);
      await DomainEventService.recordEvent({
        eventType: 'localidade.alterada',
        aggregateType: 'localidade',
        aggregateId: id,
        businessUnitId: buId,
        actorUserId: actorId,
        payload: { ...snapshot, camposAlterados: changes.map(c => c.field), changes },
      });
    }
  }

  // ── Delete (soft) ─────────────────────────────────────────────────────────

  public static async deleteLocalidade(
    id: number,
    buId: number,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const existing = await db('localidades').where({ id, business_unit_id: buId }).whereNull('deleted_at').first();
    if (!existing) throw Object.assign(new Error('Localidade não encontrada.'), { status: 404 });

    // Warn if there are active ciclos using this localidade
    const activeCiclos = await db('base_instalada_ciclos')
      .where({ localidade_id: id, situacao: 'ATIVO' })
      .whereNull('deleted_at')
      .count('id as cnt').first() as any;

    if (Number(activeCiclos?.cnt ?? 0) > 0) {
      throw Object.assign(
        new Error('Não é possível excluir esta localidade pois há ciclos ativos vinculados a ela.'),
        { status: 409 }
      );
    }

    await db('localidades').where({ id }).update({ deleted_at: new Date(), status: 'INATIVO' });

    await AuditService.log({
      actorUserId: actorId, businessUnitId: buId, action: 'exclusao_localidade', entity: 'localidades',
      recordId: id, result: 'SUCCESS', ipAddress: ip, userAgent: ua,
      oldValues: { nome: existing.nome, status: existing.status },
    });
  }

  // ── Lookup (for dropdown in ciclo form) ───────────────────────────────────

  public static async lookupLocalidades(
    buId: number,
    clienteId: number,
    search?: string
  ) {
    let q = db('localidades')
      .where({ business_unit_id: buId, cliente_id: clienteId, status: 'ATIVO' })
      .whereNull('deleted_at')
      .orderBy('nome', 'asc')
      .select('id', 'codigo_localidade', 'nome', 'cidade', 'estado', 'tipo_localidade')
      .limit(100);

    if (search?.trim()) {
      q = q.andWhere(b => {
        b.where('nome', 'like', `%${search}%`).orWhere('codigo_localidade', 'like', `%${search}%`).orWhere('cidade', 'like', `%${search}%`);
      });
    }

    return q;
  }
}
