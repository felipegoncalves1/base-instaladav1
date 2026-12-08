using Microsoft.Extensions.Logging;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Domain.Acesso;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Acesso;

/// <summary>
/// Autorização da Base Instalada:
/// <list type="bullet">
/// <item><see cref="PermissionScope.ActiveBusinessUnit"/> (rotas operacionais): empresa ativa do contexto da sessão, depois a permissão do módulo no
/// perfil. Ativa a empresa (filtro global) e o escopo operacional da requisição.</item>
/// <item><see cref="PermissionScope.Administrative"/> (rotas administrativas: usuários, perfis, auditoria): o administrador global passa com ou sem
/// empresa ativa; os demais precisam da empresa ativa e da permissão do perfil do vínculo (linha de <c>role_permissions</c> ausente = 403
/// ROLE_PERMISSION_NOT_FOUND).</item>
/// <item><see cref="PermissionScope.GlobalAdministration"/>: só o administrador global, sem empresa ativa e sem a regra de somente consulta.</item>
/// </list>
/// <para>
/// Bloco B01 (AJ-USR-01): o privilégio de administrador global dá todas as permissões de todos os módulos, sem vínculo, e não dispensa a empresa nas
/// rotas operacionais.
/// </para>
/// <para>
/// Bloco B04 (CTX-02): a empresa e o Projeto ativos vêm só do contexto da sessão do servidor, conferido a cada requisição pela autenticação
/// (<see cref="SessionContextService.VerifyAsync"/>) — o cabeçalho <c>x-business-unit-id</c> deixou de ser lido. Nas rotas que dependem do contexto
/// (operacionais e administrativas fora do administrador global), o contexto retirado nesta requisição responde 409 <c>context_invalidated</c>; sem
/// empresa ativa, 403 genérico com a tentativa na trilha (<c>violacao_isolamento</c>). A regra "Empresa {Inativa|Encerrada}: somente consulta." fica
/// centralizada aqui: toda gravação nas rotas operacionais é recusada (ação diferente de consultar no módulo; nas rotas sem módulo, método diferente
/// de GET/HEAD) — as rotas da Administração Global e a manutenção de usuários do administrador global não dependem da empresa e não seguem a regra.
/// </para>
/// Toda recusa por falta de acesso é registrada na trilha.
/// </summary>
public sealed class PermissionService(
    ICurrentUser currentUser,
    ICurrentSessionContext session,
    IRequestContext request,
    OperationalScopeService scopes,
    OperationalScopeContext scopeContext,
    BusinessUnitContext businessUnitContext,
    IAccessRepository access,
    IAuditTrail audit,
    ILogger<PermissionService> logger) : IPermissionService
{
    public const string AdministratorRole = "Administrador";

    public const string NotAuthenticatedMessage = "Não autenticado.";
    public const string PermissionDeniedMessage = "Você não possui permissão para executar esta ação neste módulo.";
    public const string GlobalAdminRequiredMessage = "Acesso restrito ao administrador global.";
    public const string GlobalAdminRequiredCode = "GLOBAL_ADMIN_REQUIRED";

    /// <summary>Detalhe do 403 genérico da rota que depende da empresa chamada sem empresa ativa (a tela volta à escolha da empresa).</summary>
    public const string ActiveBusinessUnitRequiredDetail = "ACTIVE_BUSINESS_UNIT_REQUIRED";

    public Task<Result> AuthorizeAsync(PermissionRequest permission, CancellationToken cancellationToken = default) => permission.Scope switch
    {
        PermissionScope.Administrative => AuthorizeAdministrativeAsync(permission, cancellationToken),
        PermissionScope.GlobalAdministration => AuthorizeGlobalAdministrationAsync(cancellationToken),
        _ => AuthorizeOperationalAsync(permission, cancellationToken),
    };

    /// <summary>Rotas só do administrador global (manutenção das empresas, concessão do privilégio, relatórios): os demais, 403 com a trilha.</summary>
    private async Task<Result> AuthorizeGlobalAdministrationAsync(CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            return new Error(ErrorType.Unauthorized, NotAuthenticatedMessage, "NOT_AUTHENTICATED");
        try
        {
            if (session.UserId == userId ? session.IsGlobalAdmin : await access.IsGlobalAdminAsync(userId, cancellationToken)) return Result.Success();
            await audit.LogAsync(new AuditEntry("acesso_negado", "admin_global", AuditResult.Error)
            {
                ActorUserId = userId,
                TargetUserId = userId,
                OldValues = new Dictionary<string, object?>
                {
                    ["endpoint"] = request.Path,
                    ["method"] = request.Method,
                    ["reason"] = GlobalAdminRequiredMessage,
                },
            }, cancellationToken);
            return new Error(ErrorType.Forbidden, GlobalAdminRequiredMessage, GlobalAdminRequiredCode);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Falha na autorização do administrador global {UserId}.", userId);
            return new Error(ErrorType.Unexpected, "Erro de autorização.", "AUTHORIZATION_ERROR");
        }
    }

    private async Task<Result> AuthorizeOperationalAsync(PermissionRequest permission, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            return new Error(ErrorType.Unauthorized, NotAuthenticatedMessage, "BAD_REQUEST");

        var businessUnitId = session.BusinessUnitId;
        try
        {
            if (session.Notice is { Invalidou: true } notice) return ContextInvalidated(notice);
            if (businessUnitId is not { } buId) return await WithoutActiveBusinessUnitAsync(userId, permission, cancellationToken);

            var scope = scopeContext.Scope is { } loaded && loaded.BusinessUnitId == buId
                ? loaded
                : await scopes.FromSessionAsync(session, cancellationToken);
            if (scope is null) return await WithoutActiveBusinessUnitAsync(userId, permission, cancellationToken);

            scopeContext.Set(scope);
            businessUnitContext.Activate(buId);

            // Empresa Inativa ou Encerrada (só do administrador global): somente consulta — toda gravação é recusada.
            if (scope.SomenteConsulta && IsWrite(permission))
            {
                var readOnly = EmpresaDisponibilidade.MensagemSomenteConsulta(scope.BusinessUnitStatus ?? string.Empty);
                await LogDeniedAsync(userId, buId, readOnly, permission.Module ?? "business_units", cancellationToken);
                return new Error(ErrorType.Forbidden, readOnly, "BAD_REQUEST", [ErrorDetail.WithCode("BUSINESS_UNIT_READ_ONLY")]);
            }

            if (permission.Module is not { } module) return Result.Success();
            if (scope.IsGlobalAdmin) return Result.Success();

            var allowed = scope.Permissions.FirstOrDefault(p => p.ModuleName == module)?.Allows(permission.Action) == true;
            if (allowed) return Result.Success();

            await LogDeniedAsync(userId, buId, $"Permissão {permission.ActionName} negada para o módulo {module}.", module, cancellationToken);
            return new Error(ErrorType.Forbidden, PermissionDeniedMessage, "BAD_REQUEST",
                [ErrorDetail.Of(("code", "OPERATIONAL_PERMISSION_DENIED"), ("moduleName", module), ("action", permission.ActionName))]);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Falha ao validar o acesso operacional do usuário {UserId} na empresa {BusinessUnitId}.", userId, businessUnitId);
            const string reason = "Falha ao validar permissão operacional.";
            await LogDeniedAsync(userId, businessUnitId, reason, permission.Module ?? "business_units", cancellationToken);
            return new Error(ErrorType.Forbidden, reason, "BAD_REQUEST");
        }
    }

    private async Task<Result> AuthorizeAdministrativeAsync(PermissionRequest permission, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            return new Error(ErrorType.Unauthorized, NotAuthenticatedMessage, "NOT_AUTHENTICATED");

        try
        {
            // AJ-USR-01/CTX-02: o administrador global mantém usuários com ou sem empresa ativa (com empresa no contexto, ela fica ativa na requisição).
            if (session.UserId == userId ? session.IsGlobalAdmin : await access.IsGlobalAdminAsync(userId, cancellationToken))
            {
                if (session.BusinessUnitId is { } activeBu) businessUnitContext.Activate(activeBu);
                return Result.Success();
            }

            // Os demais dependem da empresa ativa da sessão (já conferida: Ativa com vínculo vigente) e do perfil do vínculo com ela.
            if (session.Notice is { Invalidou: true } notice) return ContextInvalidated(notice);
            if (session.BusinessUnitId is not { } businessUnitId || session.RoleId is not { } roleId)
                return await WithoutActiveBusinessUnitAsync(userId, permission, cancellationToken);

            businessUnitContext.Activate(businessUnitId);
            if (permission.Module is not { } module) return Result.Success();

            var permissionId = await access.FindPermissionIdAsync(module, cancellationToken);
            if (permissionId is null)
                return new Error(ErrorType.Unexpected, "Módulo de permissão não mapeado.", "PERMISSION_MODULE_NOT_FOUND");

            var rolePermission = await access.FindRolePermissionAsync(roleId, permissionId.Value, cancellationToken);
            if (rolePermission is null)
                return new Error(ErrorType.Forbidden, "Permissão não configurada para este perfil.", "ROLE_PERMISSION_NOT_FOUND");

            var allowed = permission.Action switch
            {
                PermissionAction.Create => rolePermission.CanCreate,
                PermissionAction.Read => rolePermission.CanRead,
                PermissionAction.Update => rolePermission.CanUpdate,
                PermissionAction.Delete => rolePermission.CanDelete,
                _ => false,
            };
            if (allowed) return Result.Success();

            await audit.LogAsync(new AuditEntry("acesso_negado", module, AuditResult.Error)
            {
                ActorUserId = userId,
                RecordId = permissionId,
                OldValues = new Dictionary<string, object?> { ["roleId"] = roleId, ["requiredAction"] = permission.ActionName },
            }, cancellationToken);
            return new Error(ErrorType.Forbidden, PermissionDeniedMessage, "PERMISSION_DENIED");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Falha na autorização administrativa do usuário {UserId}.", userId);
            return new Error(ErrorType.Unexpected, "Erro de autorização.", "AUTHORIZATION_ERROR");
        }
    }

    /// <summary>Gravação: ação diferente de consultar no módulo; na rota sem módulo, método diferente de GET/HEAD.</summary>
    private bool IsWrite(PermissionRequest permission) => permission.Module is not null
        ? permission.Action != PermissionAction.Read
        : !string.Equals(request.Method, "GET", StringComparison.OrdinalIgnoreCase) && !string.Equals(request.Method, "HEAD", StringComparison.OrdinalIgnoreCase);

    /// <summary>CTX-02: o contexto desta sessão deixou de valer nesta requisição (já ajustado e registrado pela conferência).</summary>
    private static Error ContextInvalidated(ContextNoticeDto notice) =>
        new(ErrorType.Conflict, notice.Message, ContextoMessages.ContextInvalidatedCode, [ErrorDetail.Of(("code", ContextoMessages.ContextInvalidatedCode), ("target", notice.Target))]);

    /// <summary>
    /// CTX-02: rota que depende da empresa chamada sem empresa ativa — 403 genérico, e a tentativa vai para a trilha como violação de isolamento
    /// (nenhum registro da empresa é lido nem gravado).
    /// </summary>
    private async Task<Result> WithoutActiveBusinessUnitAsync(int userId, PermissionRequest permission, CancellationToken cancellationToken)
    {
        await audit.LogAsync(new AuditEntry(ContextoAuditActions.ViolacaoIsolamento, permission.Module ?? "business_units", AuditResult.Error)
        {
            ActorUserId = userId,
            TargetUserId = userId,
            OldValues = new Dictionary<string, object?>
            {
                ["empresa_sessao"] = null,
                ["recurso"] = $"{request.Method} {request.Path}",
                ["resultado"] = 403,
                ["motivo"] = "Sem empresa ativa.",
            },
        }, cancellationToken);
        return new Error(ErrorType.Forbidden, PermissionDeniedMessage, "FORBIDDEN", [ErrorDetail.WithCode(ActiveBusinessUnitRequiredDetail)]);
    }

    /// <summary>logDeniedAccess do Node: <c>acesso_negado_operacional</c> com endpoint, método e motivo.</summary>
    private Task LogDeniedAsync(int userId, int? businessUnitId, string reason, string entity, CancellationToken cancellationToken) =>
        audit.LogAsync(new AuditEntry("acesso_negado_operacional", entity, AuditResult.Error)
        {
            ActorUserId = userId,
            TargetUserId = userId,
            BusinessUnitId = businessUnitId,
            RecordId = businessUnitId,
            OldValues = new Dictionary<string, object?>
            {
                ["endpoint"] = request.Path,
                ["method"] = request.Method,
                ["reason"] = reason,
            },
        }, cancellationToken);
}
