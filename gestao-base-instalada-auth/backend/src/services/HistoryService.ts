import db from '../config/db';

// ─── Histórico de alterações por registro ("quem mudou o quê, de → para") ─────
// Fonte: audit_logs (old_values/new_values por ação). O registro precisa ser da
// BU ativa. Chaves estrangeiras viram texto ("CÓDIGO - Nome"), nunca o id.
// Mais recente primeiro; até 200 eventos.

export type HistoryEntryType = 'create' | 'update' | 'delete';

export interface HistoryChange {
  field: string;
  oldValue: unknown;
  newValue: unknown;
}

export interface HistoryEntry {
  id: number;
  at: string;
  actor: { id: number; name: string } | null;
  action: string;
  type: HistoryEntryType;
  changes: HistoryChange[];
}

/** Entidades com histórico: rota (/v1/<rota>/:id/alteracoes) → tabela e módulo de permissão. */
export const HISTORY_RESOURCES = {
  ativos: { table: 'ativos', module: 'ativos' },
  clientes: { table: 'clientes', module: 'clientes' },
  contratos: { table: 'contratos', module: 'contratos' },
  projetos: { table: 'projetos', module: 'projetos' },
  localidades: { table: 'localidades', module: 'localidades' },
  filiais: { table: 'filiais', module: 'filiais' },
  'base-instalada': { table: 'base_instalada_ciclos', module: 'base_instalada' },
  'cadastros/modelos-ativo': { table: 'modelos_ativo', module: 'modelos_ativo' },
} as const;

export type HistoryResource = keyof typeof HISTORY_RESOURCES;

/** Campos técnicos que não interessam a quem lê o histórico. */
const IGNORED_FIELDS = new Set([
  'id', 'created_at', 'updated_at', 'deleted_at', 'business_unit_id', 'password_hash', 'password', 'token',
  'refresh_token', 'secret', 'xml_nf', 'version',
]);

const MAX_ENTRIES = 200;

interface ForeignKey { table: string; label: (row: any) => string; select: string[] }

const FOREIGN_KEYS: Record<string, ForeignKey> = {
  cliente_id: { table: 'clientes', select: ['id', 'razao_social'], label: r => r.razao_social },
  projeto_id: { table: 'projetos', select: ['id', 'codigo_projeto', 'nome_projeto'], label: r => `${r.codigo_projeto} - ${r.nome_projeto}` },
  contrato_id: { table: 'contratos', select: ['id', 'numero_contrato'], label: r => r.numero_contrato },
  modelo_id: { table: 'modelos_ativo', select: ['id', 'nome'], label: r => r.nome },
  localidade_id: { table: 'localidades', select: ['id', 'nome'], label: r => r.nome },
  filial_saida_id: { table: 'filiais', select: ['id', 'codigo', 'nome'], label: r => `${r.codigo} - ${r.nome}` },
  ativo_id: { table: 'ativos', select: ['id', 'descricao'], label: r => r.descricao },
  fabricante_id: { table: 'fabricantes', select: ['id', 'nome'], label: r => r.nome },
  tipo_ativo_id: { table: 'tipos_ativo', select: ['id', 'nome'], label: r => r.nome },
  tecnologia_id: { table: 'tecnologias', select: ['id', 'nome'], label: r => r.nome },
  ciclo_substituto_id: { table: 'base_instalada_ciclos', select: ['id', 'ciclo_codigo'], label: r => r.ciclo_codigo },
  projetoIds: { table: 'projetos', select: ['id', 'codigo_projeto', 'nome_projeto'], label: r => `${r.codigo_projeto} - ${r.nome_projeto}` },
  contratoIds: { table: 'contratos', select: ['id', 'numero_contrato'], label: r => r.numero_contrato },
};

export const NOT_FOUND_LABEL = '(registro não encontrado)';

export class HistoryError extends Error {
  constructor(message: string, public readonly status: number) {
    super(message);
  }
}

function parseJson(value: unknown): Record<string, unknown> | null {
  if (value === null || value === undefined) return null;
  if (typeof value === 'object') return value as Record<string, unknown>;
  try {
    const parsed = JSON.parse(String(value));
    return parsed && typeof parsed === 'object' && !Array.isArray(parsed) ? parsed : null;
  } catch {
    return null;
  }
}

const same = (a: unknown, b: unknown) => JSON.stringify(a ?? null) === JSON.stringify(b ?? null);

/** Tipo do evento pelo nome da ação e pelos valores gravados. */
export function entryType(action: string, oldValues: unknown, newValues: unknown): HistoryEntryType {
  const a = action.toLowerCase();
  if (/(exclus|remoc|delet|cancelad)/.test(a) && !newValues) return 'delete';
  if (/(criac|cadastr|create|inclus)/.test(a) || (!oldValues && newValues)) return 'create';
  return 'update';
}

/** Lista de mudanças campo a campo (sem campos técnicos; só o que mudou). */
export function diffValues(type: HistoryEntryType, oldValues: Record<string, unknown> | null, newValues: Record<string, unknown> | null): HistoryChange[] {
  const fields = new Set([...Object.keys(oldValues ?? {}), ...Object.keys(newValues ?? {})]);
  const changes: HistoryChange[] = [];
  for (const field of fields) {
    if (IGNORED_FIELDS.has(field)) continue;
    const oldValue = oldValues?.[field] ?? null;
    const newValue = newValues?.[field] ?? null;
    if (type === 'update' && (!newValues || !(field in newValues))) continue; // atualização: só o que veio no novo
    if (type === 'update' && same(oldValue, newValue)) continue;
    if (type === 'create' && (newValue === null || newValue === '')) continue;
    changes.push({ field, oldValue: type === 'create' ? null : oldValue, newValue: type === 'delete' ? null : newValue });
  }
  return changes;
}

/** Troca ids de chaves estrangeiras pelo texto do registro (em lote, por tabela). */
async function resolveForeignKeys(entries: HistoryEntry[]): Promise<void> {
  const wanted = new Map<string, Set<number>>();
  const collect = (field: string, value: unknown) => {
    const fk = FOREIGN_KEYS[field];
    if (!fk) return;
    const ids = (Array.isArray(value) ? value : [value]).map(Number).filter(n => Number.isInteger(n) && n > 0);
    if (!ids.length) return;
    const set = wanted.get(fk.table) ?? new Set<number>();
    ids.forEach(id => set.add(id));
    wanted.set(fk.table, set);
  };
  for (const e of entries) for (const c of e.changes) { collect(c.field, c.oldValue); collect(c.field, c.newValue); }

  const labels = new Map<string, Map<number, string>>();
  for (const [table, ids] of wanted) {
    const fk = Object.values(FOREIGN_KEYS).find(f => f.table === table)!;
    const rows = await db(table).select(fk.select).whereIn('id', [...ids]);
    labels.set(table, new Map(rows.map((r: any) => [Number(r.id), fk.label(r)])));
  }

  const toText = (field: string, value: unknown): unknown => {
    const fk = FOREIGN_KEYS[field];
    if (!fk || value === null || value === undefined || value === '') return value;
    const map = labels.get(fk.table);
    const one = (v: unknown) => map?.get(Number(v)) ?? NOT_FOUND_LABEL;
    return Array.isArray(value) ? value.map(one) : one(value);
  };
  for (const e of entries) for (const c of e.changes) {
    c.oldValue = toText(c.field, c.oldValue);
    c.newValue = toText(c.field, c.newValue);
  }
}

export class HistoryService {
  static async get(resource: HistoryResource, recordId: number, businessUnitId: number): Promise<HistoryEntry[]> {
    const { table } = HISTORY_RESOURCES[resource];
    const record = await db(table).where({ id: recordId }).first();
    if (!record || ('business_unit_id' in record && Number(record.business_unit_id) !== Number(businessUnitId))) {
      throw new HistoryError('Registro não encontrado ou não pertence à BU ativa.', 404);
    }

    const rows = await db('audit_logs as a')
      .leftJoin('users as u', 'u.id', 'a.actor_user_id')
      .where({ 'a.entity': table, 'a.record_id': recordId, 'a.result': 'SUCCESS' })
      .orderBy([{ column: 'a.created_at', order: 'desc' }, { column: 'a.id', order: 'desc' }])
      .limit(MAX_ENTRIES)
      .select('a.id', 'a.action', 'a.old_values', 'a.new_values', 'a.created_at', 'a.actor_user_id', 'u.name as actor_name');

    const entries: HistoryEntry[] = rows.map((r: any) => {
      const oldValues = parseJson(r.old_values);
      const newValues = parseJson(r.new_values);
      const type = entryType(String(r.action ?? ''), oldValues, newValues);
      return {
        id: Number(r.id),
        at: new Date(r.created_at).toISOString(),
        actor: r.actor_user_id ? { id: Number(r.actor_user_id), name: r.actor_name ?? 'Usuário removido' } : null,
        action: String(r.action ?? ''),
        type,
        changes: diffValues(type, oldValues, newValues),
      };
    }).filter(e => e.type !== 'update' || e.changes.length > 0);

    await resolveForeignKeys(entries);
    return entries;
  }
}
