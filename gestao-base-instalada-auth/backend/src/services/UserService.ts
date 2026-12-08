import bcrypt from 'bcrypt';
import db from '../config/db';
import { AppError, fieldError } from '../api/errors/AppError';
import { AuditService } from './AuditService';
import { OperationalScopeService, type OperationalAccessMode } from './OperationalScopeService';
import { UserPreferencesService, type InterfacePreferences } from './UserPreferencesService';
import { ProfilePhotoService, type PhotoMeta } from './ProfilePhotoService';
import { checkPasswordPolicy, isFlagSet, isLocalAccount, PasswordChangeService } from './PasswordChangeService';
import { UserAccessService } from './UserAccessService';
import {
  assertStatusChangeAllowed,
  CREATE_LINK_FIELDS,
  duplicateEntryError,
  identityConflictError,
  isMasterLogin,
  MESSAGES,
  normalizeAuthType,
  normalizeBuAccessConfigs,
  normalizeUserStatus,
  projectAccessRows,
  resolvePagination,
  USER_LIST_PAGINATION,
  USER_UNIQUE_INDEXES,
  type NormalizedBuAccess,
  type ProfileField,
  type ProfilePayload,
} from './UserAdminRules';

export interface UserBusinessUnitAssignment {
  business_unit_id: number;
  business_unit_name: string;
  business_unit_code: string;
  role_id: number;
  role_name: string;
}

export interface EffectivePermission {
  module_name: string;
  description: string | null;
  can_create: boolean;
  can_read: boolean;
  can_update: boolean;
  can_delete: boolean;
}

export interface UserDetailsContext {
  id: number;
  name: string;
  email: string;
  login: string;
  auth_type: string;
  status: string;
  department: string | null;
  position: string | null;
  created_at: Date;
  updated_at: Date;
  businessUnits: UserBusinessUnitAssignment[];
  activeBusinessUnit: UserBusinessUnitAssignment | null;
  activeBusinessUnitId: number | null;
  role: { id: number; name: string } | null;
  permissions: EffectivePermission[];
  projects: any[];
  accessMode: OperationalAccessMode | null;
  allowedProjectIds: number[];
  requiresBusinessUnitSelection: boolean;
  selectionMode: 'automatic' | 'manual' | null;
  /** Personalização da conta: posição do menu, tema e cor do menu. */
  preferences: InterfacePreferences;
  /** Foto do perfil (só a versão; a imagem vem de GET /auth/me/photo). */
  photo: PhotoMeta | null;
  /** Conta com senha local (pode usar "Alterar senha"); contas de rede (AD) trocam no Windows/AD. */
  isLocalAccount: boolean;
  /** Senha provisória: precisa ser trocada (sem a migração aplicada, sempre false). */
  mustChangePassword: boolean;
}

/** Corpo do POST /users (cadastro pelo administrador). */
export interface CreateUserInput {
  name?: unknown;
  email?: unknown;
  login?: unknown;
  auth_type?: unknown;
  password?: unknown;
  position?: unknown;
  department?: unknown;
  businessUnits?: unknown;
}

export class UserService {
  // AD is used only for authentication; name/email/login come from AD and are immutable.
  // department and position are user-managed and can be edited regardless of auth_type.
  private static readonly IMMUTABLE_AD_FIELDS: readonly ProfileField[] = ['name', 'email', 'login'];

  private static sanitizeText(value: any): string | null {
    if (value === undefined || value === null) return null;
    const normalized = String(value).trim();
    return normalized.length > 0 ? normalized : null;
  }

  private static async getActiveUserById(userId: number) {
    return db('users').where({ id: userId, deleted_at: null }).first();
  }

  private static async getUserAssignments(userId: number): Promise<UserBusinessUnitAssignment[]> {
    return db('user_business_units as ubu')
      .join('business_units as bu', 'ubu.business_unit_id', 'bu.id')
      .join('roles as r', 'ubu.role_id', 'r.id')
      .where('ubu.user_id', userId)
      .andWhere('ubu.deleted_at', null)
      .andWhere('bu.deleted_at', null)
      .andWhere('r.deleted_at', null)
      .orderBy('bu.name', 'asc')
      .select(
        'bu.id as business_unit_id',
        'bu.name as business_unit_name',
        'bu.code as business_unit_code',
        'r.id as role_id',
        'r.name as role_name'
      );
  }

  private static async getRolePermissions(roleId: number): Promise<EffectivePermission[]> {
    const permissions = await db('permissions as p')
      .leftJoin('role_permissions as rp', function () {
        this.on('rp.permission_id', '=', 'p.id').andOn('rp.role_id', '=', db.raw('?', [roleId]));
      })
      .where('p.deleted_at', null)
      .select(
        'p.module_name',
        'p.description',
        'rp.can_create',
        'rp.can_read',
        'rp.can_update',
        'rp.can_delete'
      )
      .orderBy('p.module_name', 'asc');

    return permissions.map((permission) => ({
      module_name: permission.module_name,
      description: permission.description || null,
      can_create: !!permission.can_create,
      can_read: !!permission.can_read,
      can_update: !!permission.can_update,
      can_delete: !!permission.can_delete
    }));
  }

  private static resolveActiveBusinessUnit(
    assignments: UserBusinessUnitAssignment[],
    preferredBusinessUnitId?: number | null
  ): { activeBusinessUnit: UserBusinessUnitAssignment | null; selectionMode: 'automatic' | 'manual' | null } {
    if (assignments.length === 0) {
      return { activeBusinessUnit: null, selectionMode: null };
    }

    if (preferredBusinessUnitId) {
      const selected = assignments.find((assignment) => assignment.business_unit_id === preferredBusinessUnitId) || null;
      return {
        activeBusinessUnit: selected,
        selectionMode: selected ? 'manual' : null
      };
    }

    if (assignments.length === 1) {
      return {
        activeBusinessUnit: assignments[0],
        selectionMode: 'automatic'
      };
    }

    return { activeBusinessUnit: null, selectionMode: null };
  }

  public static async getUserDetails(userId: number, preferredBusinessUnitId?: number | null): Promise<UserDetailsContext> {
    const user = await this.getActiveUserById(userId);

    if (!user) {
      throw new Error('Usuário não encontrado.');
    }

    const assignments = await this.getUserAssignments(userId);
    const { activeBusinessUnit, selectionMode } = this.resolveActiveBusinessUnit(assignments, preferredBusinessUnitId);
    const operationalScope = activeBusinessUnit
      ? await OperationalScopeService.getUserOperationalScope(userId, activeBusinessUnit.business_unit_id)
      : null;
    const permissions = operationalScope
      ? operationalScope.permissions
      : activeBusinessUnit
        ? await this.getRolePermissions(activeBusinessUnit.role_id)
        : [];
    // Tolerantes à migração pendente: sem as tabelas, voltam o padrão (o login não quebra).
    const [preferences, photo] = await Promise.all([
      UserPreferencesService.get(userId),
      ProfilePhotoService.getMeta(userId),
    ]);

    return {
      id: user.id,
      name: user.name,
      email: user.email,
      login: user.login,
      auth_type: user.auth_type,
      status: user.status,
      department: user.department || null,
      position: user.position || null,
      created_at: user.created_at,
      updated_at: user.updated_at,
      businessUnits: assignments,
      activeBusinessUnit,
      activeBusinessUnitId: activeBusinessUnit ? activeBusinessUnit.business_unit_id : null,
      role: activeBusinessUnit
        ? {
            id: activeBusinessUnit.role_id,
            name: activeBusinessUnit.role_name
          }
        : null,
      permissions,
      projects: [],
      accessMode: operationalScope ? operationalScope.accessMode : null,
      allowedProjectIds: operationalScope ? operationalScope.allowedProjectIds : [],
      requiresBusinessUnitSelection: assignments.length > 1 && !activeBusinessUnit,
      selectionMode,
      preferences,
      photo,
      isLocalAccount: isLocalAccount(user),
      mustChangePassword: isLocalAccount(user) && isFlagSet(user.must_change_password)
    };
  }

  public static async selectActiveBusinessUnit(
    userId: number,
    businessUnitId: number,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<UserDetailsContext> {
    const user = await this.getActiveUserById(userId);
    if (!user) {
      throw new Error('Usuário não encontrado.');
    }

    const businessUnit = await db('business_units').where({ id: businessUnitId, deleted_at: null }).first();

    if (!businessUnit) {
      await AuditService.log({
        actorUserId: actorId,
        targetUserId: userId,
        action: 'business_unit_ativa_selecao_negada',
        entity: 'business_units',
        recordId: businessUnitId,
        result: 'ERROR',
        ipAddress: ip,
        userAgent: ua,
        oldValues: { reason: 'Business Unit não encontrada ou inativa.' }
      });

      const error: any = new Error('Business Unit não encontrada ou inativa.');
      error.code = 'BUSINESS_UNIT_NOT_FOUND';
      throw error;
    }

    const assignments = await this.getUserAssignments(userId);
    const selectedAssignment = assignments.find((assignment) => assignment.business_unit_id === businessUnitId);

    if (!selectedAssignment) {
      await AuditService.log({
        actorUserId: actorId,
        targetUserId: userId,
        action: 'business_unit_ativa_selecao_negada',
        entity: 'business_units',
        recordId: businessUnitId,
        result: 'ERROR',
        ipAddress: ip,
        userAgent: ua,
        oldValues: { reason: 'Usuário sem vínculo ativo com a Business Unit.' }
      });

      const error: any = new Error('Acesso não autorizado para esta Business Unit.');
      error.code = 'BUSINESS_UNIT_NOT_AUTHORIZED';
      throw error;
    }

    await AuditService.log({
      actorUserId: actorId,
      targetUserId: userId,
      action: 'business_unit_ativa_selecionada',
      entity: 'business_units',
      recordId: businessUnitId,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      newValues: {
        business_unit_id: selectedAssignment.business_unit_id,
        role_id: selectedAssignment.role_id
      }
    });

    return this.getUserDetails(userId, businessUnitId);
  }

  public static async listUsers(filters: { status?: string; query?: string; page?: number; limit?: number }) {
    // Página/limite inválidos viram o padrão e o limite tem teto (antes, ?limit=1000000 carregava tudo).
    const { page, limit, offset } = resolvePagination(filters.page, filters.limit, USER_LIST_PAGINATION);

    const query = db('users').where({ deleted_at: null });

    if (filters.status) {
      query.where('status', filters.status);
    }

    if (filters.query) {
      query.andWhere((builder) => {
        builder.where('name', 'like', `%${filters.query}%`)
          .orWhere('email', 'like', `%${filters.query}%`)
          .orWhere('login', 'like', `%${filters.query}%`);
      });
    }

    const totalRes = await query.clone().count('* as count').first();
    const total = totalRes ? Number(totalRes.count) : 0;

    // Ordem estável entre as páginas (antes, a ordem ficava a cargo do MySQL).
    const users = await query
      .select('id', 'name', 'email', 'login', 'auth_type', 'status', 'department', 'position', 'created_at')
      .orderBy('id', 'asc')
      .limit(limit)
      .offset(offset);

    return {
      data: users,
      total,
      page,
      limit
    };
  }

  /**
   * Conflito de e-mail/login com qualquer linha da tabela (os índices únicos valem
   * também para os excluídos): ativo → 400 no campo; excluído → 409 no campo.
   */
  private static async findIdentityConflict(field: 'email' | 'login', value: unknown, excludeUserId?: number) {
    const query = db('users').where(field, value as any);
    if (excludeUserId) query.andWhereNot({ id: excludeUserId });
    const row = await query.first('id', 'deleted_at');
    return identityConflictError(field, row);
  }

  /** PATCH /users/:id. `payload` traz só os campos presentes no corpo (pickProfileFields). */
  public static async updateProfile(
    userId: number,
    payload: ProfilePayload,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const user = await this.getActiveUserById(userId);
    if (!user) {
      throw new Error(MESSAGES.userNotFound);
    }

    const has = (field: ProfileField) => Object.prototype.hasOwnProperty.call(payload, field);
    const updatePayload: Record<string, any> = {};

    if (user.auth_type === 'ad') {
      // Nome, e-mail e login vêm do AD; departamento e cargo seguem editáveis (é o que a tela envia).
      const forbidden = UserService.IMMUTABLE_AD_FIELDS.filter(has);
      if (forbidden.length > 0) {
        throw new AppError(MESSAGES.adImmutable, {
          code: 'VALIDATION_ERROR',
          status: 400,
          details: forbidden.map((field) => ({ field, message: MESSAGES.adImmutable })),
        });
      }
    } else {
      if (has('name')) {
        const value = this.sanitizeText(payload.name);
        if (!value) {
          throw fieldError('name', 'Nome é obrigatório para usuários manuais.');
        }
        updatePayload.name = value;
      }

      if (has('email')) {
        const value = this.sanitizeText(payload.email);
        if (!value) {
          throw fieldError('email', 'E-mail é obrigatório para usuários manuais.');
        }
        const conflict = await this.findIdentityConflict('email', value, userId);
        if (conflict) throw conflict;
        updatePayload.email = value;
      }

      if (has('login')) {
        const value = this.sanitizeText(payload.login);
        if (!value) {
          throw fieldError('login', 'Login é obrigatório para usuários manuais.');
        }
        // O login "master" dá acesso às rotas administrativas sem vínculo: não muda e não passa para outra conta.
        if (isMasterLogin(user.login)) {
          if (value !== user.login) throw fieldError('login', MESSAGES.masterLoginImmutable);
        } else if (isMasterLogin(value)) {
          throw fieldError('login', MESSAGES.masterLoginReserved);
        }
        const conflict = await this.findIdentityConflict('login', value, userId);
        if (conflict) throw conflict;
        updatePayload.login = value;
      }
    }

    if (has('department')) {
      updatePayload.department = this.sanitizeText(payload.department);
    }

    if (has('position')) {
      updatePayload.position = this.sanitizeText(payload.position);
    }

    if (Object.keys(updatePayload).length === 0) {
      return;
    }

    try {
      await db.transaction(async (trx) => {
        await trx('users').where({ id: userId }).update(updatePayload);

        await AuditService.logWith(trx, {
          actorUserId: actorId,
          targetUserId: userId,
          action: 'edicao_usuario_manual',
          entity: 'users',
          recordId: userId,
          result: 'SUCCESS',
          ipAddress: ip,
          userAgent: ua,
          oldValues: {
            name: user.name,
            email: user.email,
            login: user.login,
            department: user.department || null,
            position: user.position || null
          },
          newValues: updatePayload
        });
      });
    } catch (err) {
      throw duplicateEntryError(err, USER_UNIQUE_INDEXES) ?? err;
    }
  }

  public static async updateStatus(userId: number, rawStatus: unknown, actorId: number, ip?: string, ua?: string): Promise<void> {
    // "bloqueado" é gravado "BLOQUEADO" pelo MySQL: compara já com o membro do ENUM.
    const newStatus = normalizeUserStatus(rawStatus);
    if (!newStatus) {
      throw fieldError('status', MESSAGES.statusInvalid);
    }

    const user = await this.getActiveUserById(userId);
    if (!user) {
      throw new Error(MESSAGES.userNotFound);
    }

    assertStatusChangeAllowed(user, actorId, newStatus);

    const oldStatus = user.status;
    await db.transaction(async (trx) => {
      await trx('users').where({ id: userId }).update({ status: newStatus });

      if (newStatus === 'BLOQUEADO' || newStatus === 'INATIVO') {
        await trx('refresh_tokens').where({ user_id: userId }).del();
      }

      await AuditService.logWith(trx, {
        actorUserId: actorId,
        targetUserId: userId,
        action: 'bloqueio_inativacao',
        entity: 'users',
        recordId: userId,
        result: 'SUCCESS',
        ipAddress: ip,
        userAgent: ua,
        oldValues: { status: oldStatus },
        newValues: { status: newStatus }
      });
    });
  }

  public static async assignBusinessUnits(
    userId: number,
    buId: number,
    roleId: number,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const user = await this.getActiveUserById(userId);
    if (!user) {
      throw new Error(MESSAGES.userNotFound);
    }

    // O vínculo devolve a conta a PENDENTE: a conta master não volta a PENDENTE e
    // ninguém tranca a própria conta por aqui.
    const isMaster = isMasterLogin(user.login);
    if (!isMaster && Number(user.id) === Number(actorId)) {
      throw new AppError(MESSAGES.selfAssignment, { code: 'VALIDATION_ERROR', status: 400 });
    }

    const businessUnit = await db('business_units').where({ id: buId }).whereNull('deleted_at').first('id');
    if (!businessUnit) {
      throw fieldError('business_unit_id', MESSAGES.businessUnitNotFound);
    }
    const role = await db('roles').where({ id: roleId }).whereNull('deleted_at').first('id');
    if (!role) {
      throw fieldError('role_id', MESSAGES.roleNotFound);
    }

    const auditBase = { actorUserId: actorId, targetUserId: userId, result: 'SUCCESS' as const, ipAddress: ip, userAgent: ua };

    await db.transaction(async (trx) => {
      const existing = await trx('user_business_units')
        .where({ user_id: userId, business_unit_id: buId, deleted_at: null })
        .first();

      if (existing) {
        const oldRoleId = existing.role_id;
        await trx('user_business_units')
          .where({ id: existing.id })
          .update({ role_id: roleId });

        await AuditService.logWith(trx, {
          ...auditBase,
          action: 'alteracao_papel_permissao',
          entity: 'user_business_units',
          recordId: existing.id,
          oldValues: { role_id: oldRoleId },
          newValues: { role_id: roleId }
        });
      } else {
        const [id] = await trx('user_business_units').insert({
          user_id: userId,
          business_unit_id: buId,
          role_id: roleId
        });

        await AuditService.logWith(trx, {
          ...auditBase,
          action: 'alteracao_business_unit_autorizada',
          entity: 'user_business_units',
          recordId: id,
          newValues: { business_unit_id: buId, role_id: roleId }
        });
      }

      // Any BU/role access change goes back to pending for approval workflow (exceto a conta master).
      if (!isMaster && user.status !== 'PENDENTE') {
        await trx('users').where({ id: userId }).update({ status: 'PENDENTE' });
        await trx('refresh_tokens').where({ user_id: userId }).del();

        await AuditService.logWith(trx, {
          ...auditBase,
          action: 'usuario_retorno_pendente_pos_vinculo',
          entity: 'users',
          recordId: userId,
          oldValues: { status: user.status },
          newValues: { status: 'PENDENTE' }
        });
      }
    });
  }

  public static async softDelete(userId: number, actorId: number, ip?: string, ua?: string): Promise<void> {
    const user = await this.getActiveUserById(userId);
    if (!user) {
      throw new Error(MESSAGES.userNotFound);
    }

    if (isMasterLogin(user.login) || Number(user.id) === Number(actorId)) {
      throw new Error('Este usuário não pode ser excluído.');
    }

    const now = new Date();
    await db.transaction(async (trx) => {
      await trx('users').where({ id: userId }).update({
        status: 'INATIVO',
        deleted_at: now
      });

      await trx('user_business_units')
        .where({ user_id: userId, deleted_at: null })
        .update({ deleted_at: now });

      // Acesso por projeto também sai (antes as linhas continuavam ativas).
      await trx('user_project_access')
        .where({ user_id: userId })
        .whereNull('deleted_at')
        .update({ deleted_at: now, ativo: false });

      await trx('refresh_tokens').where({ user_id: userId }).del();

      await AuditService.logWith(trx, {
        actorUserId: actorId,
        targetUserId: userId,
        action: 'exclusao_usuario',
        entity: 'users',
        recordId: userId,
        result: 'SUCCESS',
        ipAddress: ip,
        userAgent: ua,
        oldValues: {
          name: user.name,
          email: user.email,
          login: user.login,
          auth_type: user.auth_type,
          status: user.status
        },
        newValues: { deleted_at: now.toISOString(), status: 'INATIVO' }
      });
    });
  }

  /**
   * POST /users (cadastro direto pelo administrador, já ATIVO). Confere tudo antes
   * de gravar (tipo de autenticação, login reservado, e-mail/login em uso, senha
   * pela mesma política da troca, vínculos) e grava usuário, senha provisória,
   * vínculos com BU e acesso por projeto numa transação: vínculo recusado não
   * deixa mais o usuário gravado.
   */
  public static async createUser(
    input: CreateUserInput,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<{ userId: number; mustChangePassword: boolean }> {
    const { name, email, login, position, department, businessUnits } = input;

    const authType = normalizeAuthType(input.auth_type);
    if (!authType) {
      throw fieldError('auth_type', MESSAGES.authTypeInvalid);
    }

    if (isMasterLogin(login)) {
      throw fieldError('login', MESSAGES.masterLoginReserved);
    }

    const emailConflict = await this.findIdentityConflict('email', email);
    if (emailConflict) throw emailConflict;
    const loginConflict = await this.findIdentityConflict('login', login);
    if (loginConflict) throw loginConflict;

    let passwordHash: string | null = null;
    if (authType === 'local') {
      const password = typeof input.password === 'string' ? input.password : '';
      if (!password) {
        throw fieldError('password', 'A senha é obrigatória para cadastro manual local.');
      }
      // Mesma política e mesma leitura de ENFORCE_STRONG_PASSWORD da troca de senha.
      const policyMessage = checkPasswordPolicy(password, await PasswordChangeService.getPolicy(), 'A senha');
      if (policyMessage) {
        throw fieldError('password', policyMessage);
      }
      passwordHash = await bcrypt.hash(password, await bcrypt.genSalt(12));
    }

    // Vínculos: formato e alvos conferidos antes de gravar. O modo de acesso por
    // projeto é opcional aqui (a tela não envia; sem ele vale o GLOBAL_BU por compatibilidade).
    let links: NormalizedBuAccess[] = [];
    if (businessUnits !== undefined && businessUnits !== null) {
      const raw = Array.isArray(businessUnits)
        ? businessUnits.map((item) => (item && typeof item === 'object' && !Array.isArray(item)
          ? {
            businessUnitId: (item as any).business_unit_id ?? (item as any).businessUnitId,
            roleId: (item as any).role_id ?? (item as any).roleId,
            accessMode: (item as any).accessMode ?? (item as any).access_mode,
            projectIds: (item as any).projectIds ?? (item as any).project_ids,
          }
          : item))
        : businessUnits;
      links = normalizeBuAccessConfigs(raw, { requireAccessMode: false, fields: CREATE_LINK_FIELDS });
      await UserAccessService.assertAccessTargets(links, CREATE_LINK_FIELDS);
    }

    let created: { userId: number; mustChangePassword: boolean };
    try {
      created = await db.transaction(async (trx) => {
        const [userId] = await trx('users').insert({
          name,
          email,
          login,
          password_hash: passwordHash,
          auth_type: authType,
          status: 'ATIVO',
          position: position || null,
          department: department || null
        });

        // Senha definida pelo administrador é provisória: a pessoa troca no primeiro acesso.
        // Sem a migração aplicada não marca (o cadastro segue normal, só não exige a troca).
        const mustChangePassword = authType === 'local'
          ? await PasswordChangeService.markMustChangePassword(userId, trx)
          : false;

        if (links.length > 0) {
          await trx('user_business_units').insert(links.map((link) => ({
            user_id: userId,
            business_unit_id: link.businessUnitId,
            role_id: link.roleId
          })));
          const accessRows = projectAccessRows(userId, links);
          if (accessRows.length > 0) {
            await trx('user_project_access').insert(accessRows);
          }
        }

        return { userId, mustChangePassword };
      });
    } catch (err) {
      throw duplicateEntryError(err, USER_UNIQUE_INDEXES) ?? err;
    }

    await AuditService.log({
      actorUserId: actorId,
      targetUserId: created.userId,
      action: 'criacao_usuario',
      entity: 'users',
      recordId: created.userId,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      newValues: {
        name, email, login, auth_type: authType, status: 'ATIVO', position, department, businessUnits,
        must_change_password: created.mustChangePassword
      }
    });

    return created;
  }
}
