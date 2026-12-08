import { AppError, fieldError } from '../api/errors/AppError';

// ─── Regras puras da administração de acesso (usuários, perfis, vínculos) ─────
// Sem banco: validações e normalizações usadas pelos controllers e services de
// usuários, perfis e acesso por BU/projeto (correções da etapa 8a da migração).

export const MASTER_LOGIN = 'master';

export const USER_STATUSES = ['PENDENTE', 'ATIVO', 'BLOQUEADO', 'INATIVO'] as const;
export type UserStatus = (typeof USER_STATUSES)[number];

export const AUTH_TYPES = ['local', 'ad'] as const;
export type AuthType = (typeof AUTH_TYPES)[number];

export const ACCESS_MODES = ['GLOBAL_BU', 'PROJECT_RESTRICTED'] as const;
export type AccessMode = (typeof ACCESS_MODES)[number];

export const PROFILE_FIELDS = ['name', 'email', 'login', 'department', 'position'] as const;
export type ProfileField = (typeof PROFILE_FIELDS)[number];
export type ProfilePayload = Partial<Record<ProfileField, unknown>>;

export const MESSAGES = {
  invalidId: 'ID inválido.',
  userNotFound: 'Usuário não encontrado.',
  roleNotFound: 'Perfil funcional não encontrado.',
  statusInvalid: 'Status inválido. Use ATIVO, BLOQUEADO, INATIVO ou PENDENTE.',
  authTypeInvalid: 'Tipo de autenticação inválido. Use local ou ad.',
  accessModeInvalid: 'Modo de acesso inválido. Use GLOBAL_BU ou PROJECT_RESTRICTED.',
  masterStatus: 'A situação da conta master não pode ser alterada.',
  selfStatus: 'Você não pode alterar a situação da sua própria conta.',
  selfAssignment: 'Você não pode alterar o vínculo da sua própria conta: ela voltaria para PENDENTE e você perderia o acesso.',
  masterLoginImmutable: 'O login da conta master não pode ser alterado.',
  masterLoginReserved: 'O login "master" é reservado.',
  adImmutable: 'Nome, e-mail e login de usuários AD vêm da rede e não podem ser alterados.',
  emailInUse: 'E-mail já está em uso por outro usuário.',
  loginInUse: 'Login já está em uso por outro usuário.',
  emailDeleted: 'Este e-mail pertence a um usuário excluído e não pode ser reutilizado.',
  loginDeleted: 'Este login pertence a um usuário excluído e não pode ser reutilizado.',
  roleNameInUse: 'Já existe um perfil com este nome.',
  roleNameDeleted: 'Este nome pertence a um perfil excluído e não pode ser reutilizado.',
  roleInvalid: 'Perfil inválido.',
  businessUnitRequired: 'Business Unit é obrigatória.',
  businessUnitInvalid: 'Business Unit inválida.',
  businessUnitNotFound: 'Business Unit não encontrada ou inativa.',
  roleRequired: 'Perfil é obrigatório.',
  linkInvalid: 'Vínculo de Business Unit inválido.',
  linksNotArray: 'businessUnits deve ser um array.',
  duplicateBusinessUnits: 'Payload contém Business Units duplicadas.',
  projectIdsInvalid: 'Lista de projetos inválida.',
} as const;

/** 400 "ID inválido." (mesmo texto do `parseId` dos cadastros). */
export function invalidIdError(): AppError {
  return new AppError(MESSAGES.invalidId, { code: 'VALIDATION_ERROR', status: 400 });
}

/** 404 com código NOT_FOUND. */
export function notFoundError(message: string): AppError {
  return new AppError(message, { code: 'NOT_FOUND', status: 404 });
}

/**
 * Id estrito (rota, query ou corpo): só inteiro positivo. Texto só com dígitos
 * ("12") também vale; "5abc", "1.5", "-1", "0", "" e outros tipos → null
 * (antes o parseInt transformava "5abc" em 5).
 */
export function parseStrictId(value: unknown): number | null {
  let n: number;
  if (typeof value === 'number') n = value;
  else if (typeof value === 'string' && /^\d+$/.test(value)) n = Number(value);
  else return null;
  return Number.isSafeInteger(n) && n > 0 ? n : null;
}

/** A conta é (ou o texto é) o login reservado "master", sem diferenciar maiúsculas. */
export function isMasterLogin(login: unknown): boolean {
  return typeof login === 'string' && login.trim().toLowerCase() === MASTER_LOGIN;
}

/** Situação em qualquer caixa ("bloqueado") → membro do ENUM; fora da lista → null. */
export function normalizeUserStatus(value: unknown): UserStatus | null {
  if (typeof value !== 'string') return null;
  const upper = value.trim().toUpperCase();
  return (USER_STATUSES as readonly string[]).includes(upper) ? (upper as UserStatus) : null;
}

/** Tipo de autenticação em qualquer caixa ("LOCAL") → membro do ENUM; fora da lista → null. */
export function normalizeAuthType(value: unknown): AuthType | null {
  if (typeof value !== 'string') return null;
  const lower = value.trim().toLowerCase();
  return (AUTH_TYPES as readonly string[]).includes(lower) ? (lower as AuthType) : null;
}

/**
 * Só os campos do perfil presentes no corpo do PATCH: campo ausente não vira
 * "obrigatório" nem é apagado (antes as cinco chaves iam sempre, com undefined).
 */
export function pickProfileFields(body: unknown): ProfilePayload {
  const out: ProfilePayload = {};
  if (!body || typeof body !== 'object' || Array.isArray(body)) return out;
  for (const field of PROFILE_FIELDS) {
    if (Object.prototype.hasOwnProperty.call(body, field)) {
      out[field] = (body as Record<string, unknown>)[field];
    }
  }
  return out;
}

/**
 * Proteção da troca de situação: a conta master e a própria conta não mudam de
 * situação (a exclusão já protegia as duas). Mesma situação = nada muda, passa.
 */
export function assertStatusChangeAllowed(
  target: { id: number; login: unknown; status: unknown },
  actorId: number,
  newStatus: UserStatus,
): void {
  if (normalizeUserStatus(target.status) === newStatus) return;
  if (isMasterLogin(target.login)) {
    // Voltar para ATIVO é permitido: recupera um master bloqueado antes desta proteção.
    if (newStatus === 'ATIVO') return;
    throw fieldError('status', MESSAGES.masterStatus);
  }
  if (Number(target.id) === Number(actorId)) throw fieldError('status', MESSAGES.selfStatus);
}

export interface PaginationDefaults {
  limit: number;
  maxLimit: number;
}

/** Listas administrativas: até 100 por página, como as demais listas do projeto. */
export const USER_LIST_PAGINATION: PaginationDefaults = { limit: 10, maxLimit: 100 };
export const AUDIT_LIST_PAGINATION: PaginationDefaults = { limit: 20, maxLimit: 100 };

/**
 * Página e limite das listas: inválido ou ≤ 0 vira o padrão (página 1 / limite
 * padrão) e o limite tem teto. Antes, page=0 gerava offset negativo e o Knex
 * lançava erro técnico; limit=abc listava tudo.
 */
export function resolvePagination(
  rawPage: unknown,
  rawLimit: unknown,
  defaults: PaginationDefaults,
): { page: number; limit: number; offset: number } {
  const page = parseStrictId(rawPage) ?? 1;
  const limit = Math.min(parseStrictId(rawLimit) ?? defaults.limit, defaults.maxLimit);
  return { page, limit, offset: (page - 1) * limit };
}

/**
 * Conflito de e-mail/login com a linha que já ocupa o índice único (a tabela
 * inteira, inclusive excluídos): ativo → 400 no campo (mensagem de sempre);
 * excluído → 409 no campo, dizendo que pertence a um usuário excluído.
 */
export function identityConflictError(
  field: 'email' | 'login',
  row: { deleted_at?: unknown } | null | undefined,
): AppError | null {
  if (!row) return null;
  if (row.deleted_at === null || row.deleted_at === undefined) {
    return fieldError(field, field === 'email' ? MESSAGES.emailInUse : MESSAGES.loginInUse);
  }
  return fieldError(field, field === 'email' ? MESSAGES.emailDeleted : MESSAGES.loginDeleted, 409, 'CONFLICT');
}

/** Nome de perfil já usado (roles_name_unique vale para a tabela inteira; a exclusão é lógica). */
export function roleNameConflictError(row: { deleted_at?: unknown } | null | undefined): AppError | null {
  if (!row) return null;
  if (row.deleted_at === null || row.deleted_at === undefined) return fieldError('name', MESSAGES.roleNameInUse);
  return fieldError('name', MESSAGES.roleNameDeleted, 409, 'CONFLICT');
}

/**
 * ER_DUP_ENTRY (corrida entre a conferência e a gravação) → 409 no campo do
 * índice. Outro erro → null (segue o tratamento normal).
 */
export function duplicateEntryError(
  err: unknown,
  indexes: Record<string, { field: string; message: string }>,
): AppError | null {
  const e = err as { code?: unknown; errno?: unknown; sqlMessage?: unknown; message?: unknown } | null;
  if (!e || (e.code !== 'ER_DUP_ENTRY' && e.errno !== 1062)) return null;
  const text = String(e.sqlMessage ?? e.message ?? '');
  for (const [index, info] of Object.entries(indexes)) {
    if (text.includes(index)) return fieldError(info.field, info.message, 409, 'CONFLICT');
  }
  return null;
}

export const USER_UNIQUE_INDEXES = {
  users_email_unique: { field: 'email', message: MESSAGES.emailInUse },
  users_login_unique: { field: 'login', message: MESSAGES.loginInUse },
};

export const ROLE_UNIQUE_INDEXES = {
  roles_name_unique: { field: 'name', message: MESSAGES.roleNameInUse },
};

// ─── Vínculos com BU e acesso por projeto ────────────────────────────────────

export interface NormalizedBuAccess {
  businessUnitId: number;
  roleId: number;
  /** null = sem acesso por projeto informado (cadastro sem o modo: vale o GLOBAL_BU por compatibilidade). */
  accessMode: AccessMode | null;
  projectIds: number[];
}

/** Nome do campo de cada erro (o PUT de acesso usa camelCase; o cadastro, a lista `businessUnits`). */
export interface AccessFieldNames {
  list: string;
  businessUnit: string;
  role: string;
  accessMode: string;
  projects: string;
}

export const ACCESS_FIELDS: AccessFieldNames = {
  list: 'businessUnits',
  businessUnit: 'businessUnitId',
  role: 'roleId',
  accessMode: 'accessMode',
  projects: 'projectIds',
};

export const CREATE_LINK_FIELDS: AccessFieldNames = {
  list: 'businessUnits',
  businessUnit: 'businessUnits',
  role: 'businessUnits',
  accessMode: 'businessUnits',
  projects: 'businessUnits',
};

const isBlank = (value: unknown): boolean => value === undefined || value === null || value === '';

/**
 * Confere o formato da lista de vínculos (sem banco): ids inteiros positivos,
 * modo de acesso da lista (obrigatório no PUT de acesso; opcional no cadastro),
 * projetos como lista de ids e nenhuma BU repetida. Devolve os vínculos com
 * números (antes "5" e 5 passavam como BUs diferentes e o Knex recebia undefined).
 */
export function normalizeBuAccessConfigs(
  raw: unknown,
  options: { requireAccessMode: boolean; fields?: AccessFieldNames },
): NormalizedBuAccess[] {
  const fields = options.fields ?? ACCESS_FIELDS;
  if (!Array.isArray(raw)) throw fieldError(fields.list, MESSAGES.linksNotArray);

  const result: NormalizedBuAccess[] = [];
  for (const item of raw) {
    if (!item || typeof item !== 'object' || Array.isArray(item)) throw fieldError(fields.list, MESSAGES.linkInvalid);
    const entry = item as Record<string, unknown>;

    if (isBlank(entry.businessUnitId)) throw fieldError(fields.businessUnit, MESSAGES.businessUnitRequired);
    const businessUnitId = parseStrictId(entry.businessUnitId);
    if (businessUnitId === null) throw fieldError(fields.businessUnit, MESSAGES.businessUnitInvalid);

    if (isBlank(entry.roleId)) throw fieldError(fields.role, MESSAGES.roleRequired);
    const roleId = parseStrictId(entry.roleId);
    if (roleId === null) throw fieldError(fields.role, MESSAGES.roleInvalid);

    let accessMode: AccessMode | null = null;
    if (options.requireAccessMode || !isBlank(entry.accessMode)) {
      if (typeof entry.accessMode !== 'string' || !(ACCESS_MODES as readonly string[]).includes(entry.accessMode)) {
        throw fieldError(fields.accessMode, MESSAGES.accessModeInvalid);
      }
      accessMode = entry.accessMode as AccessMode;
    }

    let projectIds: number[] = [];
    if (accessMode === 'PROJECT_RESTRICTED' && !isBlank(entry.projectIds)) {
      if (!Array.isArray(entry.projectIds)) throw fieldError(fields.projects, MESSAGES.projectIdsInvalid);
      const ids = entry.projectIds.map(parseStrictId);
      if (ids.some((id) => id === null)) throw fieldError(fields.projects, MESSAGES.projectIdsInvalid);
      projectIds = [...new Set(ids as number[])];
    }

    result.push({ businessUnitId, roleId, accessMode, projectIds });
  }

  const buIds = result.map((c) => c.businessUnitId);
  if (new Set(buIds).size !== buIds.length) throw fieldError(fields.list, MESSAGES.duplicateBusinessUnits);
  return result;
}

/** Linhas de user_project_access de cada vínculo (modo null = nenhuma linha). */
export function projectAccessRows(userId: number, configs: NormalizedBuAccess[]): Array<Record<string, unknown>> {
  const rows: Array<Record<string, unknown>> = [];
  for (const config of configs) {
    if (config.accessMode === 'GLOBAL_BU') {
      rows.push({ user_id: userId, business_unit_id: config.businessUnitId, projeto_id: null, access_type: 'GLOBAL_BU', ativo: true });
    } else if (config.accessMode === 'PROJECT_RESTRICTED') {
      for (const projectId of config.projectIds) {
        rows.push({ user_id: userId, business_unit_id: config.businessUnitId, projeto_id: projectId, access_type: 'PROJECT_RESTRICTED', ativo: true });
      }
    }
  }
  return rows;
}
