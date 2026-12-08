import type { Knex } from 'knex';
import db from '../config/db';
import { AuditService } from './AuditService';
import { SmtpService, buildApprovalLinks } from './SmtpService';
import { fieldError } from '../api/errors/AppError';
import {
  APPROVAL_TOKEN_TTL_HOURS,
  expiresInHours,
  generateOneTimeToken,
  oneTimeTokenLookupValues,
} from '../utils/oneTimeToken';

/**
 * Marca da trilha nas aprovações/rejeições pelo link público (sem login): o autor fica
 * nulo e `newValues.via = 'link'`. Antes gravava o usuário 1 ("primeiro admin") como autor.
 */
export const APPROVAL_VIA_LINK = 'link';

export const APPROVAL_MESSAGES = Object.freeze({
  linkInvalido: 'Link de aprovação inválido.',
  linkUtilizado: 'Este link de aprovação já foi utilizado.',
  linkExpirado: 'Este link de aprovação expirou.',
  naoPendente: 'Esta solicitação não está mais pendente.',
  usuarioAssociado: 'Usuário associado não encontrado.',
  usuarioNaoPendente: 'Usuário não encontrado ou não está pendente.',
  aprovarErro: 'Erro ao aprovar usuário.',
  papelNaoEncontrado: 'Papel não encontrado.',
  buNaoEncontrada: 'Business Unit não encontrada.',
});

type Executor = Knex | Knex.Transaction;

export class ApprovalService {
  public static async createRequest(userId: number): Promise<string> {
    // Solicitação e token juntos (sem solicitação órfã sem token).
    const { token, requestId } = await db.transaction((trx) => ApprovalService.createRequestWith(trx, userId));

    // E-mail aos aprovadores só depois de gravar (falha não interrompe o cadastro).
    await ApprovalService.notifyApprovers(userId, token, requestId);

    return token;
  }

  /**
   * Solicitação PENDENTE + token gravados pelo executor de quem chama (ex.: a transação do
   * cadastro público, junto com o usuário). Não manda e-mail: depois do commit, chamar
   * `notifyApprovers(userId, token, requestId)`.
   */
  public static async createRequestWith(trx: Executor, userId: number): Promise<{ token: string; requestId: number }> {
    // O link leva o token; o banco guarda só o SHA-256 dele.
    const { token, tokenHash } = generateOneTimeToken();
    const expiresAt = expiresInHours(APPROVAL_TOKEN_TTL_HOURS);

    const [requestId] = await trx('approval_requests').insert({
      user_id: userId,
      status: 'PENDENTE',
    });

    await trx('approval_tokens').insert({
      request_id: requestId,
      token: tokenHash,
      expires_at: expiresAt,
    });

    return { token, requestId };
  }

  /** Get full detail of a pending approval request (for dedicated approval page) */
  public static async getPendingDetail(userId: number): Promise<any> {
    const user = await db('users').where({ id: userId, deleted_at: null }).first();
    if (!user) throw Object.assign(new Error('Usuário não encontrado.'), { status: 404 });

    const request = await db('approval_requests')
      .where({ user_id: userId })
      .orderBy('requested_at', 'desc')
      .first();

    return {
      id: user.id,
      name: user.name,
      email: user.email,
      login: user.login,
      auth_type: user.auth_type,
      status: user.status,
      created_at: user.created_at,
      request_id: request?.id ?? null,
      request_status: request?.status ?? null,
      rejection_reason: request?.rejection_reason ?? null,
    };
  }

  /**
   * Approve a PENDENTE user with full BU/role/project access configuration.
   * Reuses UserAccessService.updateAccess for consistent access management.
   * All three flows (Approval, Gerenciar Conta, Settings > Usuários) use same persistence.
   */
  public static async approveWithFullAccess(
    userId: number,
    businessUnits: Array<{
      businessUnitId: number;
      roleId: number;
      accessMode: 'GLOBAL_BU' | 'PROJECT_RESTRICTED';
      projectIds: number[];
    }>,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    if (!businessUnits || businessUnits.length === 0) {
      throw Object.assign(new Error('Pelo menos uma Business Unit é obrigatória para aprovar.'), { status: 400 });
    }

    const user = await db('users').where({ id: userId, status: 'PENDENTE', deleted_at: null }).first();
    if (!user) throw Object.assign(new Error('Usuário não encontrado ou não está pendente.'), { status: 404 });

    // Validate BUs, roles, projects (same as UserAccessService) ANTES de ativar:
    // antes, acesso recusado deixava a pessoa ATIVA e sem acesso nenhum.
    const { UserAccessService } = await import('./UserAccessService');
    const { normalizeBuAccessConfigs } = await import('./UserAdminRules');
    await UserAccessService.assertAccessTargets(normalizeBuAccessConfigs(businessUnits, { requireAccessMode: true }));

    await db.transaction(async (trx) => {
      // Set user to ATIVO
      await trx('users').where({ id: userId }).update({ status: 'ATIVO' });

      // Update approval request
      await trx('approval_requests')
        .where({ user_id: userId, status: 'PENDENTE' })
        .update({ status: 'APROVADO', actioned_by: actorId, actioned_at: new Date() });

      // Mark any unused approval tokens
      await trx('approval_tokens')
        .whereNull('used_at')
        .whereExists(
          trx('approval_requests as ar')
            .where({ 'ar.user_id': userId })
            .whereRaw('ar.id = approval_tokens.request_id')
            .select(1)
        )
        .update({ used_at: new Date() });

      // Mesma linha (e máscara de dados sensíveis) do AuditService.log, dentro da transação.
      await AuditService.logWith(trx, {
        actorUserId: actorId,
        targetUserId: userId,
        action: 'aprovacao_usuario_com_acesso_completo',
        entity: 'users',
        recordId: userId,
        result: 'SUCCESS',
        ipAddress: ip,
        userAgent: ua,
        oldValues: { status: 'PENDENTE' },
        newValues: { status: 'ATIVO', businessUnits },
      });
    });

    // Apply BU/role/project access via UserAccessService (same logic as Gerenciar Conta)
    await UserAccessService.updateAccess(userId, businessUnits, actorId, ip, ua);

    // Send notification to the approved user
    try {
      const { SmtpService } = await import('./SmtpService');
      if (user.email) {
        await SmtpService.sendApprovalNotificationEmail({
          userEmail: user.email,
          userName: user.name,
          approved: true,
        });
      }
    } catch {}
  }

  // Send email to approver(s) — graceful failure (logs but does not throw)
  public static async notifyApprovers(userId: number, token: string, requestId: number): Promise<void> {
    try {
      const user = await db('users').where({ id: userId }).first();
      if (!user) return;

      const config = await db('system_configs').where({ config_key: 'APPROVAL_EMAIL' }).first();
      const approverEmail = config?.config_value || '';

      if (!approverEmail) {
        await AuditService.log({
          actorUserId: userId,
          action: 'email_aprovacao_nao_enviado',
          entity: 'users',
          recordId: userId,
          result: 'ERROR',
          oldValues: { reason: 'APPROVAL_EMAIL não configurado. Configure em Configurações → Segurança.' },
        });
        return;
      }

      // Aprovar: página autenticada de aprovação. Rejeitar: página pública do token.
      // Links montados só a partir de FRONTEND_URL + id/token codificados.
      const { approveLink, rejectLink } = buildApprovalLinks(requestId, token);

      const result = await SmtpService.sendApprovalRequestEmail({
        approverEmail,
        userName: user.name,
        userEmail: user.email,
        userLogin: user.login,
        approveLink,
        rejectLink,
      });

      if (!result.success) {
        await AuditService.log({
          actorUserId: userId,
          action: 'email_aprovacao_falhou',
          entity: 'users',
          recordId: userId,
          result: 'ERROR',
          oldValues: { reason: result.error },
        });
      } else {
        await AuditService.log({
          actorUserId: userId,
          action: 'email_aprovacao_enviado',
          entity: 'users',
          recordId: userId,
          result: 'SUCCESS',
          newValues: { approverEmail },
        });
      }
    } catch (err: any) {
      // Email failure must never break the registration flow
      console.error('[ApprovalService] Falha ao notificar aprovadores:', err?.message);
    }
  }

  /**
   * Confere o token do link: existe (procurado pelo SHA-256; linha antiga em texto puro
   * também vale até expirar), não usado, não vencido; solicitação PENDENTE; usuário existe.
   */
  public static async validateToken(token: string) {
    const lookup = oneTimeTokenLookupValues(token);
    const tRecord = lookup.length > 0
      ? await db('approval_tokens').whereIn('token', lookup).first()
      : undefined;

    if (!tRecord) {
      throw new Error(APPROVAL_MESSAGES.linkInvalido);
    }

    if (tRecord.used_at !== null) {
      throw new Error(APPROVAL_MESSAGES.linkUtilizado);
    }

    if (new Date() > new Date(tRecord.expires_at)) {
      throw new Error(APPROVAL_MESSAGES.linkExpirado);
    }

    const request = await db('approval_requests').where({ id: tRecord.request_id }).first();
    if (!request || request.status !== 'PENDENTE') {
      throw new Error(APPROVAL_MESSAGES.naoPendente);
    }

    const user = await db('users').where({ id: request.user_id }).first();
    if (!user) {
      throw new Error(APPROVAL_MESSAGES.usuarioAssociado);
    }

    return {
      tokenRecord: tRecord,
      requestRecord: request,
      user
    };
  }

  /**
   * Gasta o token de forma atômica (UPDATE ... WHERE used_at IS NULL + linhas afetadas):
   * duas requisições simultâneas com o mesmo link não passam as duas.
   */
  private static async consumeApprovalToken(trx: Executor, tokenId: number): Promise<void> {
    const consumed = await trx('approval_tokens')
      .where({ id: tokenId })
      .whereNull('used_at')
      .update({ used_at: new Date() });
    if (Number(consumed) !== 1) {
      throw new Error(APPROVAL_MESSAGES.linkUtilizado);
    }
  }

  /** Solicitação PENDENTE → novo status; se outra requisição já agiu, recusa (nada é gravado). */
  private static async closePendingRequest(trx: Executor, requestId: number, values: Record<string, unknown>): Promise<void> {
    const updated = await trx('approval_requests')
      .where({ id: requestId, status: 'PENDENTE' })
      .update(values);
    if (Number(updated) !== 1) {
      throw new Error(APPROVAL_MESSAGES.naoPendente);
    }
  }

  /**
   * Perfil e BU da aprovação existentes e não excluídos: 400 no campo (role_id /
   * business_unit_id, os nomes do corpo das rotas). Antes o link não conferia nada (só a FK:
   * perfil/BU excluídos passavam) e a aprovação administrativa aceitava perfil excluído.
   */
  private static async assertApprovalTargets(roleId: number, buId: number): Promise<void> {
    const role = await db('roles').where({ id: roleId }).whereNull('deleted_at').first();
    if (!role) throw fieldError('role_id', APPROVAL_MESSAGES.papelNaoEncontrado);

    const bu = await db('business_units').where({ id: buId }).whereNull('deleted_at').first();
    if (!bu) throw fieldError('business_unit_id', APPROVAL_MESSAGES.buNaoEncontrada);
  }

  /** Aviso de rejeição ao usuário (modelo já existente). Best-effort: falha não desfaz a rejeição. */
  private static async notifyRejection(user: { email?: string | null; name?: string | null } | null | undefined, reason: unknown): Promise<void> {
    try {
      if (!user?.email) return;
      await SmtpService.sendApprovalNotificationEmail({
        userEmail: user.email,
        userName: user.name || '',
        approved: false,
        rejectionReason: reason === undefined || reason === null ? undefined : String(reason),
      });
    } catch (err: any) {
      console.error('[ApprovalService] Falha ao avisar o usuário da rejeição:', err?.message);
    }
  }

  /**
   * Aprovação pelo link público (o token é a autorização). Tudo numa transação: gasta o
   * token, ativa o usuário, fecha a solicitação, cria o vínculo e grava a trilha — perfil/BU
   * inexistente ou vínculo repetido desfazem tudo (antes o usuário ficava ATIVO sem vínculo).
   * `actorId` nulo = link sem login (o controller sempre passa nulo); a trilha leva `via: 'link'`.
   */
  public static async approve(
    token: string,
    roleId: number,
    buId: number,
    actorId: number | null,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const { tokenRecord, requestRecord, user } = await this.validateToken(token);

    const isPositiveInt = (value: number) => Number.isInteger(value) && value > 0;
    if (!isPositiveInt(roleId) || !isPositiveInt(buId)) {
      throw Object.assign(new Error(APPROVAL_MESSAGES.aprovarErro), { status: 400 });
    }

    await ApprovalService.assertApprovalTargets(roleId, buId);

    const actor = actorId ?? null;

    await db.transaction(async (trx) => {
      await ApprovalService.consumeApprovalToken(trx, tokenRecord.id);

      await trx('users').where({ id: user.id }).update({ status: 'ATIVO' });

      await ApprovalService.closePendingRequest(trx, requestRecord.id, {
        status: 'APROVADO',
        actioned_by: actor,
        actioned_at: new Date()
      });

      await trx('user_business_units').insert({
        user_id: user.id,
        business_unit_id: buId,
        role_id: roleId
      });

      await AuditService.logWith(trx, {
        actorUserId: actor,
        targetUserId: user.id,
        action: 'aprovacao_rejeicao_usuario',
        entity: 'approval_requests',
        recordId: requestRecord.id,
        result: 'SUCCESS',
        ipAddress: ip,
        userAgent: ua,
        oldValues: { status: 'PENDENTE' },
        newValues: { status: 'APROVADO', roleId, buId, via: APPROVAL_VIA_LINK }
      });
    });
  }

  /**
   * Rejeição pelo link público. Numa transação: gasta o token, fecha a solicitação com o
   * motivo, inativa o usuário e grava a trilha (motivo acima de 255 desfaz tudo). Depois do
   * commit, avisa o usuário por e-mail (best-effort).
   */
  public static async reject(
    token: string,
    reason: string,
    actorId: number | null,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const { tokenRecord, requestRecord, user } = await this.validateToken(token);
    const actor = actorId ?? null;

    await db.transaction(async (trx) => {
      await ApprovalService.consumeApprovalToken(trx, tokenRecord.id);

      await ApprovalService.closePendingRequest(trx, requestRecord.id, {
        status: 'REJEITADO',
        actioned_by: actor,
        actioned_at: new Date(),
        rejection_reason: reason
      });

      await trx('users').where({ id: user.id }).update({ status: 'INATIVO' });

      await AuditService.logWith(trx, {
        actorUserId: actor,
        targetUserId: user.id,
        action: 'aprovacao_rejeicao_usuario',
        entity: 'approval_requests',
        recordId: requestRecord.id,
        result: 'SUCCESS',
        ipAddress: ip,
        userAgent: ua,
        oldValues: { status: 'PENDENTE' },
        newValues: { status: 'REJEITADO', reason, via: APPROVAL_VIA_LINK }
      });
    });

    await ApprovalService.notifyRejection(user, reason);
  }

  /**
   * Vínculo ativo do usuário na BU com o perfil: atualiza o vínculo ativo, se houver; senão
   * cria um novo. Vínculo excluído (deleted_at) nunca é alterado — antes o perfil era trocado
   * na linha excluída e o usuário ficava ATIVO sem acesso à BU aprovada.
   */
  public static async assignActiveBusinessUnitRole(trx: Executor, userId: number, buId: number, roleId: number): Promise<'updated' | 'inserted'> {
    const active = await trx('user_business_units')
      .where({ user_id: userId, business_unit_id: buId })
      .whereNull('deleted_at')
      .first();

    if (active) {
      await trx('user_business_units').where({ id: active.id }).update({ role_id: roleId });
      return 'updated';
    }

    await trx('user_business_units').insert({ user_id: userId, business_unit_id: buId, role_id: roleId });
    return 'inserted';
  }

  // ── Admin (authenticated) methods ────────────────────────────────────────────

  /** List users with PENDENTE status, joining their approval request. */
  public static async listPending(): Promise<any[]> {
    return db('users as u')
      .leftJoin('approval_requests as ar', function () {
        this.on('ar.user_id', '=', 'u.id').andOn('ar.status', '=', db.raw("'PENDENTE'"));
      })
      .where('u.status', 'PENDENTE')
      .whereNull('u.deleted_at')
      .select(
        'u.id', 'u.name', 'u.email', 'u.login', 'u.auth_type',
        'u.created_at as registered_at',
        'ar.id as request_id', 'ar.status as request_status'
      )
      .orderBy('u.created_at', 'asc');
  }

  /**
   * Approve a PENDENTE user directly (admin in-app flow, no token required).
   * Numa transação: ativa (só se ainda PENDENTE), fecha as solicitações, grava o vínculo
   * ativo na BU (ver assignActiveBusinessUnitRole) e a trilha. Evento de domínio depois do commit.
   */
  public static async adminApprove(
    userId: number,
    roleId: number,
    buId: number,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const user = await db('users').where({ id: userId, status: 'PENDENTE', deleted_at: null }).first();
    if (!user) throw Object.assign(new Error(APPROVAL_MESSAGES.usuarioNaoPendente), { status: 404 });

    await ApprovalService.assertApprovalTargets(roleId, buId);

    await db.transaction(async (trx) => {
      const activated = await trx('users')
        .where({ id: userId, status: 'PENDENTE', deleted_at: null })
        .update({ status: 'ATIVO' });
      if (Number(activated) !== 1) {
        throw Object.assign(new Error(APPROVAL_MESSAGES.usuarioNaoPendente), { status: 404 });
      }

      // Update pending request if it exists
      await trx('approval_requests')
        .where({ user_id: userId, status: 'PENDENTE' })
        .update({ status: 'APROVADO', actioned_by: actorId, actioned_at: new Date() });

      await ApprovalService.assignActiveBusinessUnitRole(trx, userId, buId, roleId);

      await AuditService.logWith(trx, {
        actorUserId: actorId,
        targetUserId: userId,
        action: 'admin_aprovacao_usuario',
        entity: 'users',
        recordId: userId,
        result: 'SUCCESS',
        ipAddress: ip,
        userAgent: ua,
        oldValues: { status: 'PENDENTE' },
        newValues: { status: 'ATIVO', roleId, buId },
      });
    });

    // Domain event: usuario.aprovado
    const { DomainEventService: DEa } = await import('./DomainEventService');
    const approvedUser = await db('users').where({ id: userId }).first();
    await DEa.recordEvent({
      eventType: 'usuario.aprovado', aggregateType: 'usuario', aggregateId: userId,
      actorUserId: actorId,
      payload: { userId, email: approvedUser?.email, authType: approvedUser?.auth_type, roleId, buId },
    });
  }

  /**
   * Reject a PENDENTE user directly (admin in-app flow).
   * Numa transação: inativa (só se ainda PENDENTE), fecha as solicitações com o motivo e
   * grava a trilha (motivo acima de 255 desfaz tudo; antes o usuário ficava INATIVO e a
   * solicitação PENDENTE). Depois do commit: evento de domínio e aviso ao usuário (best-effort).
   */
  public static async adminReject(
    userId: number,
    reason: string,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const user = await db('users').where({ id: userId, status: 'PENDENTE', deleted_at: null }).first();
    if (!user) throw Object.assign(new Error(APPROVAL_MESSAGES.usuarioNaoPendente), { status: 404 });

    await db.transaction(async (trx) => {
      const deactivated = await trx('users')
        .where({ id: userId, status: 'PENDENTE', deleted_at: null })
        .update({ status: 'INATIVO' });
      if (Number(deactivated) !== 1) {
        throw Object.assign(new Error(APPROVAL_MESSAGES.usuarioNaoPendente), { status: 404 });
      }

      await trx('approval_requests')
        .where({ user_id: userId, status: 'PENDENTE' })
        .update({
          status: 'REJEITADO',
          actioned_by: actorId,
          actioned_at: new Date(),
          rejection_reason: reason,
        });

      await AuditService.logWith(trx, {
        actorUserId: actorId,
        targetUserId: userId,
        action: 'admin_rejeicao_usuario',
        entity: 'users',
        recordId: userId,
        result: 'SUCCESS',
        ipAddress: ip,
        userAgent: ua,
        oldValues: { status: 'PENDENTE' },
        newValues: { status: 'INATIVO', reason },
      });
    });

    // Domain event: usuario.rejeitado
    const { DomainEventService: DEr } = await import('./DomainEventService');
    const rejectedUser = await db('users').where({ id: userId }).first();
    await DEr.recordEvent({
      eventType: 'usuario.rejeitado', aggregateType: 'usuario', aggregateId: userId,
      actorUserId: actorId,
      payload: { userId, email: rejectedUser?.email, authType: rejectedUser?.auth_type, reason },
    });

    await ApprovalService.notifyRejection(user, reason);
  }
}
