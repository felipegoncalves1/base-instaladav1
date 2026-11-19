import crypto from 'crypto';
import db from '../config/db';
import { AuditService } from './AuditService';
import { SmtpService } from './SmtpService';
import { env } from '../config/env';

export class ApprovalService {
  public static async createRequest(userId: number): Promise<string> {
    const token = crypto.randomUUID();
    const expiresAt = new Date();
    expiresAt.setHours(expiresAt.getHours() + 48); // expires in 48 hours

    const [requestId] = await db('approval_requests').insert({
      user_id: userId,
      status: 'PENDENTE',
    });

    await db('approval_tokens').insert({
      request_id: requestId,
      token,
      expires_at: expiresAt,
    });

    // Attempt to send approval email to configured approver(s)
    await ApprovalService.notifyApprovers(userId, token, requestId);

    return token;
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

    // Validate BUs, roles, projects (same as UserAccessService)
    const { UserAccessService } = await import('./UserAccessService');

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

      await trx('audit_logs').insert({
        actor_user_id: actorId,
        target_user_id: userId,
        action: 'aprovacao_usuario_com_acesso_completo',
        entity: 'users',
        record_id: userId,
        result: 'SUCCESS',
        ip_address: ip ? (ip.startsWith('::ffff:') ? ip.substring(7) : ip) : null,
        user_agent: ua || null,
        old_values: JSON.stringify({ status: 'PENDENTE' }),
        new_values: JSON.stringify({ status: 'ATIVO', businessUnits }),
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
  private static async notifyApprovers(userId: number, token: string, requestId: number): Promise<void> {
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

      const frontendUrl = env.app_frontend.url.replace(/\/$/, '');
      // Authenticated link — leads to the dedicated approval page (requires login)
      const authenticatedLink = `${frontendUrl}/aprovacoes/usuarios?requestId=${requestId}`;
      // Public token link — preserved for external approvers / backwards compatibility
      const approveLink = authenticatedLink; // primary link is now authenticated
      const rejectLink  = `${frontendUrl}/approve/${token}?action=reject`;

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

  public static async validateToken(token: string) {
    const tRecord = await db('approval_tokens').where({ token }).first();

    if (!tRecord) {
      throw new Error('Link de aprovação inválido.');
    }

    if (tRecord.used_at !== null) {
      throw new Error('Este link de aprovação já foi utilizado.');
    }

    if (new Date() > new Date(tRecord.expires_at)) {
      throw new Error('Este link de aprovação expirou.');
    }

    const request = await db('approval_requests').where({ id: tRecord.request_id }).first();
    if (!request || request.status !== 'PENDENTE') {
      throw new Error('Esta solicitação não está mais pendente.');
    }

    const user = await db('users').where({ id: request.user_id }).first();
    if (!user) {
      throw new Error('Usuário associado não encontrado.');
    }

    return {
      tokenRecord: tRecord,
      requestRecord: request,
      user
    };
  }

  public static async approve(
    token: string,
    roleId: number,
    buId: number,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const { tokenRecord, requestRecord, user } = await this.validateToken(token);

    // Update user status
    await db('users').where({ id: user.id }).update({ status: 'ATIVO' });

    // Update request
    await db('approval_requests')
      .where({ id: requestRecord.id })
      .update({
        status: 'APROVADO',
        actioned_by: actorId,
        actioned_at: new Date()
      });

    // Invalidate token
    await db('approval_tokens')
      .where({ id: tokenRecord.id })
      .update({ used_at: new Date() });

    // Associate to Business Unit with Role
    await db('user_business_units').insert({
      user_id: user.id,
      business_unit_id: buId,
      role_id: roleId
    });

    await AuditService.log({
      actorUserId: actorId,
      targetUserId: user.id,
      action: 'aprovacao_rejeicao_usuario',
      entity: 'approval_requests',
      recordId: requestRecord.id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      oldValues: { status: 'PENDENTE' },
      newValues: { status: 'APROVADO', roleId, buId }
    });
  }

  public static async reject(
    token: string,
    reason: string,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const { tokenRecord, requestRecord, user } = await this.validateToken(token);

    // Update request
    await db('approval_requests')
      .where({ id: requestRecord.id })
      .update({
        status: 'REJEITADO',
        actioned_by: actorId,
        actioned_at: new Date(),
        rejection_reason: reason
      });

    // Update user status
    await db('users').where({ id: user.id }).update({ status: 'INATIVO' });

    // Invalidate token
    await db('approval_tokens')
      .where({ id: tokenRecord.id })
      .update({ used_at: new Date() });

    await AuditService.log({
      actorUserId: actorId,
      targetUserId: user.id,
      action: 'aprovacao_rejeicao_usuario',
      entity: 'approval_requests',
      recordId: requestRecord.id,
      result: 'SUCCESS',
      ipAddress: ip,
      userAgent: ua,
      oldValues: { status: 'PENDENTE' },
      newValues: { status: 'REJEITADO', reason }
    });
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

  /** Approve a PENDENTE user directly (admin in-app flow, no token required). */
  public static async adminApprove(
    userId: number,
    roleId: number,
    buId: number,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const user = await db('users').where({ id: userId, status: 'PENDENTE', deleted_at: null }).first();
    if (!user) throw Object.assign(new Error('Usuário não encontrado ou não está pendente.'), { status: 404 });

    const role = await db('roles').where({ id: roleId }).first();
    if (!role) throw Object.assign(new Error('Papel não encontrado.'), { status: 400 });

    const bu = await db('business_units').where({ id: buId, deleted_at: null }).first();
    if (!bu) throw Object.assign(new Error('Business Unit não encontrada.'), { status: 400 });

    await db('users').where({ id: userId }).update({ status: 'ATIVO' });

    // Update pending request if it exists
    await db('approval_requests')
      .where({ user_id: userId, status: 'PENDENTE' })
      .update({ status: 'APROVADO', actioned_by: actorId, actioned_at: new Date() });

    // Associate to BU with Role (skip if already exists)
    const existing = await db('user_business_units').where({ user_id: userId, business_unit_id: buId }).first();
    if (!existing) {
      await db('user_business_units').insert({ user_id: userId, business_unit_id: buId, role_id: roleId });
    } else {
      await db('user_business_units').where({ user_id: userId, business_unit_id: buId }).update({ role_id: roleId });
    }

    await AuditService.log({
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

    // Domain event: usuario.aprovado
    const { DomainEventService: DEa } = await import('./DomainEventService');
    const approvedUser = await db('users').where({ id: userId }).first();
    await DEa.recordEvent({
      eventType: 'usuario.aprovado', aggregateType: 'usuario', aggregateId: userId,
      actorUserId: actorId,
      payload: { userId, email: approvedUser?.email, authType: approvedUser?.auth_type, roleId, buId },
    });
  }

  /** Reject a PENDENTE user directly (admin in-app flow). */
  public static async adminReject(
    userId: number,
    reason: string,
    actorId: number,
    ip?: string,
    ua?: string
  ): Promise<void> {
    const user = await db('users').where({ id: userId, status: 'PENDENTE', deleted_at: null }).first();
    if (!user) throw Object.assign(new Error('Usuário não encontrado ou não está pendente.'), { status: 404 });

    await db('users').where({ id: userId }).update({ status: 'INATIVO' });

    await db('approval_requests')
      .where({ user_id: userId, status: 'PENDENTE' })
      .update({
        status: 'REJEITADO',
        actioned_by: actorId,
        actioned_at: new Date(),
        rejection_reason: reason,
      });

    await AuditService.log({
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

    // Domain event: usuario.rejeitado
    const { DomainEventService: DEr } = await import('./DomainEventService');
    const rejectedUser = await db('users').where({ id: userId }).first();
    await DEr.recordEvent({
      eventType: 'usuario.rejeitado', aggregateType: 'usuario', aggregateId: userId,
      actorUserId: actorId,
      payload: { userId, email: rejectedUser?.email, authType: rejectedUser?.auth_type, reason },
    });
  }
}
