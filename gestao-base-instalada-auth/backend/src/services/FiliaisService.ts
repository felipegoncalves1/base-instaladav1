import db from '../config/db';
import { AuditService } from './AuditService';
import { computeFieldChanges } from '../utils/domainEventDiff';
import { EntitySnapshotService } from './EntitySnapshotService';
import { versionedUpdate } from '../utils/concurrency';
import { normalizeCnpj } from '../utils/cnpj';

// ─── Constants ────────────────────────────────────────────────────────────────

const VALID_STATUS = ['ATIVO', 'INATIVO'] as const;
const ALLOWED_SORT = ['codigo', 'nome', 'cidade', 'estado', 'status', 'created_at'];

// ─── Interfaces ───────────────────────────────────────────────────────────────

export interface ListFiliaisParams {
  page?: number;
  pageSize?: number;
  search?: string;
  status?: string;
  cidade?: string;
  estado?: string;
  sort?: string;
}

export interface CreateFilialPayload {
  codigo: string;
  nome: string;
  codigo_terceiros?: string | null;
  cnpj?: string | null;
  inscricao_estadual?: string | null;
  cidade?: string | null;
  estado?: string | null;
  status?: string;
}

export type UpdateFilialPayload = Partial<CreateFilialPayload>;

// ─── Helpers ──────────────────────────────────────────────────────────────────

function resolvePage(p?: number) { return p && p > 0 ? p : 1; }
function resolvePageSize(ps?: number) { return Math.min(ps && ps > 0 ? ps : 10, 200); }
function resolveSort(s?: string) { return s && ALLOWED_SORT.includes(s) ? s : 'nome'; }

// ─── Service ──────────────────────────────────────────────────────────────────

export class FiliaisService {

  // ── Validate filial belongs to BU (used by ciclo validation) ─────────────

  public static async validateForCiclo(filialId: number, buId: number): Promise<void> {
    const filial = await db('filiais')
      .where({ id: filialId, business_unit_id: buId })
      .whereNull('deleted_at')
      .first();
    if (!filial) throw Object.assign(new Error('Filial não encontrada ou não pertence à BU ativa.'), { status: 400 });
    if (filial.status !== 'ATIVO') throw Object.assign(new Error('Filial de saída não está ativa.'), { status: 400 });
  }

  // ── List ─────────────────────────────────────────────────────────────────

  public static async list(buId: number, params: ListFiliaisParams) {
    const page     = resolvePage(params.page);
    const pageSize = resolvePageSize(params.pageSize);
    const sort     = resolveSort(params.sort);
    const offset   = (page - 1) * pageSize;

    let q = db('filiais')
      .where({ business_unit_id: buId })
      .whereNull('deleted_at');

    if (params.status) {
      if (!VALID_STATUS.includes(params.status as any)) throw Object.assign(new Error('Status inválido.'), { status: 400, field: 'status' });
      q = q.where({ status: params.status });
    }
    if (params.cidade) q = q.where('cidade', 'like', `%${params.cidade}%`);
    if (params.estado) q = q.where({ estado: params.estado.toUpperCase() });

    if (params.search) {
      const s = `%${params.search}%`;
      const cnpjSearch = normalizeCnpj(params.search);
      q = q.andWhere(function () {
        this.where('codigo', 'like', s)
          .orWhere('nome', 'like', s)
          .orWhere('codigo_terceiros', 'like', s)
          .orWhere('cnpj', 'like', s)
          .orWhere('cidade', 'like', s);
        // CNPJ gravado sem máscara: busca também com o texto normalizado (com ou sem máscara)
        if (cnpjSearch) this.orWhere('cnpj', 'like', `%${cnpjSearch}%`);
      });
    }

    const [countRow] = await q.clone().count('id as total');
    const total = Number((countRow as any).total ?? 0);
    const data  = await q.select('*').orderBy(sort, 'asc').limit(pageSize).offset(offset);

    return { data, total, page, pageSize };
  }

  // ── Get by ID ─────────────────────────────────────────────────────────────

  public static async getById(id: number, buId: number) {
    const row = await db('filiais')
      .where({ id, business_unit_id: buId })
      .whereNull('deleted_at')
      .first();
    if (!row) throw Object.assign(new Error('Filial não encontrada.'), { status: 404 });
    return row;
  }

  // ── Create ────────────────────────────────────────────────────────────────

  public static async create(buId: number, actorId: number, payload: CreateFilialPayload) {
    const { codigo, nome, codigo_terceiros, cnpj, inscricao_estadual, cidade, estado, status } = payload;

    if (!codigo?.trim()) throw Object.assign(new Error('Código é obrigatório.'), { status: 400, field: 'codigo' });
    if (!nome?.trim()) throw Object.assign(new Error('Nome é obrigatório.'), { status: 400, field: 'nome' });
    if (status && !VALID_STATUS.includes(status as any)) throw Object.assign(new Error('Status inválido.'), { status: 400, field: 'status' });
    if (estado && estado.length !== 2) throw Object.assign(new Error('Estado deve ter 2 caracteres (UF).'), { status: 400, field: 'estado' });

    // Check unique codigo per BU
    const existing = await db('filiais')
      .where({ business_unit_id: buId, codigo: codigo.trim() })
      .whereNull('deleted_at')
      .first();
    if (existing) throw Object.assign(new Error('Já existe uma filial com este código nesta BU.'), { status: 409, field: 'codigo' });

    const [id] = await db('filiais').insert({
      business_unit_id: buId,
      codigo: codigo.trim(),
      nome: nome.trim(),
      codigo_terceiros: codigo_terceiros?.trim() || null,
      cnpj: cnpj ? normalizeCnpj(cnpj) || null : null, // sem máscara, como clientes e localidades
      inscricao_estadual: inscricao_estadual?.trim() || null,
      cidade: cidade?.trim() || null,
      estado: estado?.toUpperCase().trim() || null,
      status: status || 'ATIVO',
    });

    await AuditService.log({
      actorUserId: actorId, businessUnitId: buId, action: 'criacao_filial', entity: 'filiais',
      recordId: id, result: 'SUCCESS',
      newValues: { codigo, nome, status: status || 'ATIVO' },
    });

    return this.getById(id, buId);
  }

  // ── Update ────────────────────────────────────────────────────────────────

  public static async update(id: number, buId: number, actorId: number, payload: UpdateFilialPayload) {
    const current = await this.getById(id, buId);

    if (payload.status && !VALID_STATUS.includes(payload.status as any)) {
      throw Object.assign(new Error('Status inválido.'), { status: 400, field: 'status' });
    }
    if (payload.estado && payload.estado.length !== 2) {
      throw Object.assign(new Error('Estado deve ter 2 caracteres (UF).'), { status: 400, field: 'estado' });
    }

    // Código só com espaços gravava código vazio
    if (payload.codigo !== undefined && payload.codigo !== null && !String(payload.codigo).trim()) {
      throw Object.assign(new Error('Código é obrigatório.'), { status: 400, field: 'codigo' });
    }

    // Check unique codigo if changing
    if (payload.codigo && payload.codigo.trim() !== current.codigo) {
      const exists = await db('filiais')
        .where({ business_unit_id: buId, codigo: payload.codigo.trim() })
        .whereNull('deleted_at')
        .whereNot({ id })
        .first();
      if (exists) throw Object.assign(new Error('Já existe uma filial com este código nesta BU.'), { status: 409, field: 'codigo' });
    }

    const update: Record<string, any> = {};
    if (payload.codigo)           update.codigo            = payload.codigo.trim();
    if (payload.nome)             update.nome              = payload.nome.trim();
    if ('codigo_terceiros' in payload) update.codigo_terceiros = payload.codigo_terceiros?.trim() || null;
    if ('cnpj' in payload)        update.cnpj              = payload.cnpj ? normalizeCnpj(payload.cnpj) || null : null;
    if ('inscricao_estadual' in payload) update.inscricao_estadual = payload.inscricao_estadual?.trim() || null;
    if ('cidade' in payload)      update.cidade            = payload.cidade?.trim() || null;
    if ('estado' in payload)      update.estado            = payload.estado?.toUpperCase().trim() || null;
    if (payload.status)           update.status            = payload.status;

    if (Object.keys(update).length === 0) return current;

    await versionedUpdate(db, 'filiais', { id, business_unit_id: buId }, (payload as any).version, update);

    await AuditService.log({
      actorUserId: actorId, businessUnitId: buId, action: 'edicao_filial', entity: 'filiais',
      recordId: id, result: 'SUCCESS',
      oldValues: current,
      newValues: update,
    });

    const changes = computeFieldChanges(current, update, [
      'codigo', 'nome', 'codigo_terceiros', 'cnpj', 'inscricao_estadual', 'cidade', 'estado', 'status',
    ]);
    if (changes.length > 0) {
      const { DomainEventService } = await import('./DomainEventService');
      const snapshot = await EntitySnapshotService.getFilialSnapshot(id);
      await DomainEventService.recordEvent({
        eventType: 'filial.alterada',
        aggregateType: 'filial',
        aggregateId: id,
        businessUnitId: buId,
        actorUserId: actorId,
        payload: { ...snapshot, camposAlterados: changes.map(c => c.field), changes },
      });
    }

    return this.getById(id, buId);
  }

  // ── Soft delete (inativar) ────────────────────────────────────────────────

  public static async remove(id: number, buId: number, actorId: number) {
    const current = await this.getById(id, buId);

    // Check if filial is referenced by active ciclos
    const inUse = await db('base_instalada_ciclos')
      .where({ filial_saida_id: id, business_unit_id: buId })
      .whereNull('deleted_at')
      .where('situacao', 'ATIVO')
      .first();
    if (inUse) throw Object.assign(new Error('Filial está vinculada a ciclos ativos e não pode ser removida.'), { status: 409 });

    await db('filiais').where({ id, business_unit_id: buId }).update({ deleted_at: db.fn.now() });

    await AuditService.log({
      actorUserId: actorId, businessUnitId: buId, action: 'remocao_filial', entity: 'filiais',
      recordId: id, result: 'SUCCESS',
      oldValues: { codigo: current.codigo, nome: current.nome },
    });
  }

  // ── Lookup (for SearchableSelect / AsyncSelect) ───────────────────────────

  public static async lookup(buId: number, search?: string, pageSize = 20) {
    const limit = Math.min(pageSize, 50);

    let q = db('filiais')
      .where({ business_unit_id: buId, status: 'ATIVO' })
      .whereNull('deleted_at')
      .select('id', 'codigo', 'nome', 'codigo_terceiros', 'cidade', 'estado')
      .limit(limit);

    if (search?.trim()) {
      const s = `%${search.trim()}%`;
      q = q.andWhere(function () {
        this.where('codigo', 'like', s)
          .orWhere('nome', 'like', s)
          .orWhere('codigo_terceiros', 'like', s)
          .orWhere('cnpj', 'like', s)
          .orWhere('cidade', 'like', s);
      });
    }

    return q.orderBy('codigo', 'asc');
  }
}
