using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auditoria;
using Techub.BaseInstalada.Application.Configuracoes;
using Techub.BaseInstalada.Application.Conta;
using Techub.BaseInstalada.Application.Email;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.Usuarios;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.BaseInstalada.Domain.Auditoria;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Aprovacoes;

/// <summary>
/// Aprovação de cadastro (ApprovalController + ApprovalService do Node, versão de 30/11): solicitação e token criados no cadastro público (48 h, uso
/// único; o SHA-256 no banco e o texto no link — <see cref="OneTimeTokens"/>), aviso aos aprovadores (<c>APPROVAL_EMAIL</c>), aprovação/rejeição pelo
/// link (rotas públicas: o token é a autorização; sem autor na trilha, com <c>via: 'link'</c>) e as rotas administrativas (lista, detalhe, aprovar,
/// aprovar com acesso completo e rejeitar). Cada aprovação/rejeição grava numa transação, com o token e a solicitação (ou a situação do usuário)
/// gastos de forma atômica (<see cref="IConditionalUpdates"/>) e a trilha do <c>AuditService.logWith</c> dentro dela; evento de domínio e e-mail
/// ao usuário (aprovação completa e rejeições, melhor esforço) depois do commit.
/// </summary>
public sealed class ApprovalService(
    IApprovalRepository repository,
    ISystemConfigRepository configs,
    UserAccessAdminService accessAdmin,
    DirectAuditLog direct,
    EmailService email,
    IUnitOfWork unitOfWork,
    IConditionalUpdates conditional,
    IAuditTrail audit,
    DomainEventService domainEvents,
    ICurrentUser currentUser,
    IOptions<AccountOptions> account,
    IClock clock,
    ILogger<ApprovalService> logger)
{
    /// <summary>Marca da trilha nas aprovações/rejeições pelo link público (<c>APPROVAL_VIA_LINK</c>): autor nulo e <c>newValues.via = 'link'</c>.</summary>
    public const string ViaLink = "link";

    private DateTime Now => Seconds(clock.Now);

    private static DateTime Seconds(DateTime value) => value.AddTicks(-(value.Ticks % TimeSpan.TicksPerSecond));

    // ── Cadastro público ─────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// <c>createRequest</c> (parte do banco): solicitação PENDENTE e o token de 48 h (gravado o SHA-256). Chamado dentro da transação do cadastro;
    /// devolve o texto do token para o link. O aviso aos aprovadores vem depois de gravar (<see cref="NotifyApproversAsync"/>).
    /// </summary>
    internal async Task<(int RequestId, string Token)> CreateRequestAsync(int userId, CancellationToken cancellationToken)
    {
        var now = Now;
        var approvalRequest = new ApprovalRequest { UserId = userId, Status = ApprovalStatus.Pendente, RequestedAt = now };
        repository.AddRequest(approvalRequest);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var (token, tokenHash) = OneTimeTokens.Generate();
        repository.AddToken(new ApprovalToken { RequestId = approvalRequest.Id, Token = tokenHash, ExpiresAt = now.AddHours(OneTimeTokens.ApprovalTtlHours) });
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return (approvalRequest.Id, token);
    }

    /// <summary>
    /// <c>notifyApprovers</c>: sem <c>APPROVAL_EMAIL</c> = trilha <c>email_aprovacao_nao_enviado</c>; senão o e-mail com o link autenticado
    /// (<c>/aprovacoes/usuarios?requestId=</c>) e o de rejeição pelo token (<c>/approve/&lt;token codificado&gt;?action=reject</c>) e a trilha
    /// <c>email_aprovacao_enviado</c>/<c>email_aprovacao_falhou</c>. Nunca derruba o cadastro.
    /// </summary>
    internal async Task NotifyApproversAsync(int userId, string token, int requestId, CancellationToken cancellationToken)
    {
        try
        {
            var user = await repository.FindUserAsync(userId, cancellationToken);
            if (user is null) return;
            var approverEmail = await configs.GetAsync("APPROVAL_EMAIL", cancellationToken) ?? string.Empty;
            if (approverEmail.Length == 0)
            {
                await audit.LogAsync(new AuditEntry("email_aprovacao_nao_enviado", "users", AuditResult.Error)
                {
                    ActorUserId = userId, RecordId = userId, OldValues = new AuditValues { ["reason"] = ApprovalMessages.ApprovalEmailNaoConfigurado },
                }, cancellationToken);
                return;
            }

            var (approveLink, rejectLink) = EmailTemplates.ApprovalLinks(requestId, token, account.Value.FrontendBase);
            var result = await email.SendApprovalRequestEmailAsync(approverEmail, user.Name, user.Email, user.Login, approveLink, rejectLink,
                cancellationToken);
            await audit.LogAsync(result.Success
                ? new AuditEntry("email_aprovacao_enviado", "users", AuditResult.Success)
                {
                    ActorUserId = userId, RecordId = userId, NewValues = new AuditValues { ["approverEmail"] = approverEmail },
                }
                : new AuditEntry("email_aprovacao_falhou", "users", AuditResult.Error)
                {
                    ActorUserId = userId, RecordId = userId, OldValues = new AuditValues { ["reason"] = result.Error },
                }, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[ApprovalService] Falha ao notificar aprovadores.");
        }
    }

    // ── Rotas públicas do link ───────────────────────────────────────────────────────────────────────────────────────

    private sealed record Validated(ApprovalToken Token, ApprovalRequest Request, User User);

    /// <summary>
    /// <c>validateToken</c>: token procurado pelo SHA-256 (o texto antigo também, se tiver formato UUID), não usado e não vencido; solicitação
    /// PENDENTE; usuário existente (mesmo excluído, como o Node). Erros 400 VALIDATION_ERROR com a mensagem do Node.
    /// </summary>
    private async Task<Result<Validated>> ValidateTokenAsync(string token, CancellationToken cancellationToken)
    {
        var lookup = OneTimeTokens.LookupValues(token);
        var tokenRecord = lookup.Count > 0 ? await repository.FindTokenAsync(lookup, cancellationToken) : null;
        if (tokenRecord is null) return Error.Validation(ApprovalMessages.LinkInvalido);
        if (tokenRecord.UsedAt is not null) return Error.Validation(ApprovalMessages.LinkUtilizado);
        if (clock.Now > tokenRecord.ExpiresAt) return Error.Validation(ApprovalMessages.LinkExpirado);
        var approvalRequest = await repository.FindRequestAsync(tokenRecord.RequestId, cancellationToken);
        if (approvalRequest is null || approvalRequest.Status != ApprovalStatus.Pendente) return Error.Validation(ApprovalMessages.NaoPendente);
        var user = await repository.FindUserAsync(approvalRequest.UserId, cancellationToken);
        if (user is null) return Error.Validation(ApprovalMessages.UsuarioAssociadoNaoEncontrado);
        return new Validated(tokenRecord, approvalRequest, user);
    }

    /// <summary>GET /api/approval/validate/:token.</summary>
    public async Task<Result<ApprovalValidationDto>> ValidateAsync(string token, CancellationToken cancellationToken = default)
    {
        var validated = await ValidateTokenAsync(token, cancellationToken);
        if (validated.IsFailure) return validated.Error!;
        var (_, r, u) = validated.Value;
        return new ApprovalValidationDto(new ApprovalRequestInfoDto(r.Id, r.Status, r.RequestedAt),
            new ApprovalUserInfoDto(u.Id, u.Name, u.Email, u.Login, u.AuthType, u.Position, u.Department));
    }

    /// <summary>
    /// POST /api/approval/approve/:token (<c>role_id</c>/<c>business_unit_id</c> pelo <c>parseInt</c>; nulo = NaN): token conferido; ids que não são
    /// inteiros positivos = 400 "Erro ao aprovar usuário." sem gravar; perfil inexistente ou excluído = 400 "Papel não encontrado." no campo
    /// <c>role_id</c> e BU inexistente ou excluída = 400 "Business Unit não encontrada." no campo <c>business_unit_id</c> (o <c>assertApprovalTargets</c>
    /// do Node de 30/11; antes o link aceitava perfil/BU excluídos). O vínculo ativo repetido, que no Node só falha no insert, é conferido antes, com o
    /// 400 "Erro ao aprovar usuário.". Numa transação: token gasto (<c>WHERE used_at IS NULL</c>; 0 linhas = "Este link de aprovação já foi
    /// utilizado."), usuário ATIVO, solicitação PENDENTE → APROVADO sem autor (0 linhas = "Esta solicitação não está mais pendente."), vínculo e a
    /// trilha <c>aprovacao_rejeicao_usuario</c> sem autor e com <c>via: 'link'</c> — falha em qualquer passo desfaz tudo.
    /// </summary>
    public async Task<Result> ApproveAsync(string token, int? roleId, int? businessUnitId, CancellationToken cancellationToken = default)
    {
        var validated = await ValidateTokenAsync(token, cancellationToken);
        if (validated.IsFailure) return validated.Error!;
        var (tokenRecord, approvalRequest, user) = validated.Value;

        if (roleId is not > 0 || businessUnitId is not > 0) return Error.Validation(ApprovalMessages.AprovarErro);
        var role = roleId.Value;
        var bu = businessUnitId.Value;
        if (!await repository.RoleExistsAsync(role, cancellationToken)) return Error.Validation(ApprovalMessages.PapelNaoEncontrado, "role_id");
        if (!await repository.BusinessUnitExistsAsync(bu, cancellationToken))
            return Error.Validation(ApprovalMessages.BusinessUnitNaoEncontrada, "business_unit_id");
        if (await repository.ActiveAssignmentExistsAsync(user.Id, bu, cancellationToken)) return Error.Validation(ApprovalMessages.AprovarErro);

        var now = Now;
        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (await conditional.ConsumeApprovalTokenAsync(tokenRecord.Id, now, ct) != 1) return Result.Failure(Error.Validation(ApprovalMessages.LinkUtilizado));
            user.Status = UserStatus.Ativo;
            if (await conditional.ClosePendingRequestAsync(approvalRequest.Id, ApprovalStatus.Aprovado, null, now, null, ct) != 1)
                return Result.Failure(Error.Validation(ApprovalMessages.NaoPendente));
            repository.AddAssignment(new UserBusinessUnit { UserId = user.Id, BusinessUnitId = bu, RoleId = role });
            repository.AddAuditLog(direct.Create("aprovacao_rejeicao_usuario", "approval_requests", approvalRequest.Id, user.Id,
                new AuditValues { ["status"] = ApprovalStatus.Pendente },
                new AuditValues { ["status"] = ApprovalStatus.Aprovado, ["roleId"] = role, ["buId"] = bu, ["via"] = ViaLink }));
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);
    }

    /// <summary>
    /// POST /api/approval/reject/:token: numa transação, token gasto (0 linhas = "já foi utilizado"), solicitação PENDENTE → REJEITADO com o motivo e
    /// sem autor (0 linhas = "não está mais pendente"), usuário INATIVO e a trilha <c>aprovacao_rejeicao_usuario</c> com <c>via: 'link'</c>; depois do
    /// commit, o aviso de rejeição ao usuário (melhor esforço). Motivo acima de 255 (a coluna): o 400 "Erro ao rejeitar usuário." do Node (o banco
    /// recusa e a transação desfaz), conferido antes.
    /// </summary>
    public async Task<Result> RejectAsync(string token, string reason, CancellationToken cancellationToken = default)
    {
        var validated = await ValidateTokenAsync(token, cancellationToken);
        if (validated.IsFailure) return validated.Error!;
        var (tokenRecord, approvalRequest, user) = validated.Value;
        if (reason.Length > 255) return Error.Validation(ApprovalMessages.RejeitarErro);

        var now = Now;
        var result = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (await conditional.ConsumeApprovalTokenAsync(tokenRecord.Id, now, ct) != 1) return Result.Failure(Error.Validation(ApprovalMessages.LinkUtilizado));
            if (await conditional.ClosePendingRequestAsync(approvalRequest.Id, ApprovalStatus.Rejeitado, null, now, reason, ct) != 1)
                return Result.Failure(Error.Validation(ApprovalMessages.NaoPendente));
            user.Status = UserStatus.Inativo;
            repository.AddAuditLog(direct.Create("aprovacao_rejeicao_usuario", "approval_requests", approvalRequest.Id, user.Id,
                new AuditValues { ["status"] = ApprovalStatus.Pendente },
                new AuditValues { ["status"] = ApprovalStatus.Rejeitado, ["reason"] = reason, ["via"] = ViaLink }));
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);
        if (result.IsFailure) return result;

        await NotifyRejectionAsync(user, reason, cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// <c>notifyRejection</c>: aviso de rejeição ao usuário (modelo <c>rejection_notification</c>) — sem e-mail, nada; falha só vai para o log (não
    /// desfaz a rejeição).
    /// </summary>
    private async Task NotifyRejectionAsync(User user, string reason, CancellationToken cancellationToken)
    {
        try
        {
            if (string.IsNullOrEmpty(user.Email)) return;
            await email.SendApprovalNotificationEmailAsync(user.Email, user.Name ?? string.Empty, approved: false, reason, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[ApprovalService] Falha ao avisar o usuário da rejeição.");
        }
    }

    // ── Rotas administrativas ────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>GET /api/v1/admin/approval/pending.</summary>
    public Task<IReadOnlyList<PendingApprovalDto>> ListPendingAsync(CancellationToken cancellationToken = default) =>
        repository.ListPendingAsync(cancellationToken);

    /// <summary>GET /api/v1/admin/approval/pending/:userId: usuário não excluído (qualquer situação) e a solicitação mais recente. Id NaN = 404.</summary>
    public async Task<Result<PendingDetailDto>> GetPendingDetailAsync(int? userId, CancellationToken cancellationToken = default)
    {
        var user = userId is { } id ? await repository.FindNotDeletedUserAsync(id, cancellationToken) : null;
        if (user is null) return Error.NotFound(ApprovalMessages.UsuarioNaoEncontrado);
        var latest = await repository.FindLatestRequestAsync(user.Id, cancellationToken);
        return new PendingDetailDto(user.Id, user.Name, user.Email, user.Login, user.AuthType, user.Status, user.CreatedAt, latest?.Id, latest?.Status,
            latest?.RejectionReason);
    }

    /// <summary>
    /// POST /api/v1/admin/approval/:userId/approve: usuário PENDENTE (404), perfil não excluído (400 "Papel não encontrado." no campo <c>role_id</c>;
    /// id NaN também — antes o perfil excluído era aceito) e BU não excluída (400 "Business Unit não encontrada." no campo <c>business_unit_id</c>) — o
    /// <c>assertApprovalTargets</c> do Node de 30/11. Numa transação: ATIVO só se ainda PENDENTE (0 linhas = outro administrador agiu antes: 404 e nada
    /// gravado), solicitações PENDENTES → APROVADO, o vínculo ATIVO da BU recebe o perfil ou é criado — o excluído nunca é tocado
    /// (<c>assignActiveBusinessUnitRole</c>) — e a trilha <c>admin_aprovacao_usuario</c>; depois do commit, o evento <c>usuario.aprovado</c>.
    /// </summary>
    public async Task<Result> AdminApproveAsync(int? userId, int? roleId, int? businessUnitId, CancellationToken cancellationToken = default)
    {
        var user = userId is { } id ? await repository.FindPendingUserAsync(id, cancellationToken) : null;
        if (user is null) return Error.NotFound(ApprovalMessages.UsuarioNaoPendente);
        if (roleId is not { } role || !await repository.RoleExistsAsync(role, cancellationToken))
            return Error.Validation(ApprovalMessages.PapelNaoEncontrado, "role_id");
        if (businessUnitId is not { } bu || !await repository.BusinessUnitExistsAsync(bu, cancellationToken))
            return Error.Validation(ApprovalMessages.BusinessUnitNaoEncontrada, "business_unit_id");
        if (await accessAdmin.AssertMaintainableAsync(bu, cancellationToken) is { } outraEmpresa) return outraEmpresa; // CTX-02

        var now = Now;
        var actor = currentUser.Id;
        var result = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (await conditional.ChangePendingUserStatusAsync(user.Id, UserStatus.Ativo, ct) != 1)
                return Result.Failure(Error.NotFound(ApprovalMessages.UsuarioNaoPendente));
            foreach (var pending in await repository.ListPendingRequestsAsync(user.Id, ct))
            {
                pending.Status = ApprovalStatus.Aprovado;
                pending.ActionedBy = actor;
                pending.ActionedAt = now;
            }
            if (await repository.FindActiveAssignmentAsync(user.Id, bu, ct) is { } active) active.RoleId = role;
            else repository.AddAssignment(new UserBusinessUnit { UserId = user.Id, BusinessUnitId = bu, RoleId = role });
            repository.AddAuditLog(direct.Create("admin_aprovacao_usuario", "users", user.Id, user.Id,
                new AuditValues { ["status"] = UserStatus.Pendente },
                new AuditValues { ["status"] = UserStatus.Ativo, ["roleId"] = role, ["buId"] = bu }));
            // Bloco B10 (ABI-14): o evento na mesma transação da aprovação.
            await domainEvents.AddAsync(new DomainEventRequest("usuario.aprovado", "usuario", user.Id)
            {
                ActorUserId = actor,
                Payload = new JsonObject { ["userId"] = user.Id, ["email"] = user.Email, ["authType"] = user.AuthType, ["roleId"] = role, ["buId"] = bu },
            }, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);
        if (result.IsFailure) return result;
        return Result.Success();
    }

    /// <summary>
    /// POST /api/v1/admin/approval/:userId/approve-full (o controller já recusou a lista vazia): usuário PENDENTE (404); antes de ativar, o formato
    /// e os alvos do acesso por BU/projeto (<c>normalizeBuAccessConfigs</c> + <c>assertAccessTargets</c>, como o Node de 30/11: 400 no campo); numa
    /// transação: ATIVO, solicitações PENDENTES → APROVADO, tokens não usados marcados, a trilha <c>aprovacao_usuario_com_acesso_completo</c> pelo
    /// <c>AuditService.logWith</c> (com a máscara, a BU e os ids da requisição; <c>businessUnits</c> como veio) e o acesso gravado pelo mesmo
    /// <see cref="UserAccessAdminService"/> do PUT; depois, o e-mail de aprovação ao usuário (falha ignorada). No Node o acesso é gravado numa
    /// segunda transação, depois de ativar; aqui tudo numa só (ADR-012).
    /// </summary>
    public async Task<Result> ApproveWithFullAccessAsync(int? userId, JsonElement businessUnits, CancellationToken cancellationToken = default)
    {
        if (businessUnits.ValueKind != JsonValueKind.Array || businessUnits.GetArrayLength() == 0)
            return Error.Validation(ApprovalMessages.BusinessUnitObrigatoria);
        var user = userId is { } id ? await repository.FindPendingUserAsync(id, cancellationToken) : null;
        if (user is null) return Error.NotFound(ApprovalMessages.UsuarioNaoPendente);
        var configs = await accessAdmin.ValidateAccessAsync(businessUnits, cancellationToken);
        if (configs.IsFailure) return configs.Error;

        var now = Now;
        var actor = currentUser.Id;
        var result = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            user.Status = UserStatus.Ativo;
            foreach (var pending in await repository.ListPendingRequestsAsync(user.Id, ct))
            {
                pending.Status = ApprovalStatus.Aprovado;
                pending.ActionedBy = actor;
                pending.ActionedAt = now;
            }
            foreach (var unused in await repository.ListUnusedTokensAsync(user.Id, ct)) unused.UsedAt = now;
            repository.AddAuditLog(direct.Create("aprovacao_usuario_com_acesso_completo", "users", user.Id, user.Id,
                new AuditValues { ["status"] = UserStatus.Pendente },
                new AuditValues { ["status"] = UserStatus.Ativo, ["businessUnits"] = businessUnits }));
            await unitOfWork.SaveChangesAsync(ct);
            return await accessAdmin.ApplyAccessAsync(user.Id, configs.Value, ct);
        }, cancellationToken);
        if (result.IsFailure) return result;

        try
        {
            if (!string.IsNullOrEmpty(user.Email))
                await email.SendApprovalNotificationEmailAsync(user.Email, user.Name, approved: true, cancellationToken: cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Falha ao enviar o aviso de aprovação.");
        }
        return Result.Success();
    }

    /// <summary>
    /// POST /api/v1/admin/approval/:userId/reject (motivo aparado, já conferido pelo controller): usuário PENDENTE (404); numa transação: INATIVO só se
    /// ainda PENDENTE (0 linhas = 404, nada gravado), solicitações PENDENTES → REJEITADO com o motivo e a trilha <c>admin_rejeicao_usuario</c>; depois
    /// do commit, o evento <c>usuario.rejeitado</c> e o aviso ao usuário (melhor esforço). Motivo acima de 255: o 500 "Erro ao rejeitar usuário." do
    /// Node (o banco recusa e a transação desfaz), conferido antes.
    /// </summary>
    public async Task<Result> AdminRejectAsync(int? userId, string reason, CancellationToken cancellationToken = default)
    {
        var user = userId is { } id ? await repository.FindPendingUserAsync(id, cancellationToken) : null;
        if (user is null) return Error.NotFound(ApprovalMessages.UsuarioNaoPendente);
        if (reason.Length > 255) return Error.Unexpected(ApprovalMessages.RejeitarErro);

        var now = Now;
        var actor = currentUser.Id;
        var result = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (await conditional.ChangePendingUserStatusAsync(user.Id, UserStatus.Inativo, ct) != 1)
                return Result.Failure(Error.NotFound(ApprovalMessages.UsuarioNaoPendente));
            foreach (var pending in await repository.ListPendingRequestsAsync(user.Id, ct))
            {
                pending.Status = ApprovalStatus.Rejeitado;
                pending.ActionedBy = actor;
                pending.ActionedAt = now;
                pending.RejectionReason = reason;
            }
            repository.AddAuditLog(direct.Create("admin_rejeicao_usuario", "users", user.Id, user.Id,
                new AuditValues { ["status"] = UserStatus.Pendente },
                new AuditValues { ["status"] = UserStatus.Inativo, ["reason"] = reason }));
            // Bloco B10 (ABI-14): o evento na mesma transação da rejeição.
            await domainEvents.AddAsync(new DomainEventRequest("usuario.rejeitado", "usuario", user.Id)
            {
                ActorUserId = actor,
                Payload = new JsonObject { ["userId"] = user.Id, ["email"] = user.Email, ["authType"] = user.AuthType, ["reason"] = reason },
            }, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return Result.Success();
        }, cancellationToken);
        if (result.IsFailure) return result;
        await NotifyRejectionAsync(user, reason, cancellationToken);
        return Result.Success();
    }
}
