using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Techub.Core.Api.Responses;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Results;

namespace Techub.Core.Api.Authorization;

/// <summary>Requisito de permissão: módulo + ação + escopo, conferido pelo <see cref="IPermissionService"/> da aplicação.</summary>
public sealed class PermissionRequirement(PermissionRequest request) : IAuthorizationRequirement
{
    public PermissionRequest Request { get; } = request;

    public override string ToString() => Request.Scope == PermissionScope.GlobalAdministration
        ? "Administrador global"
        : Request.Module is null ? "BU ativa" : $"Permissão {Request.Module}:{Request.ActionName}";
}

/// <summary>
/// Endpoint protegido por permissão de módulo (<c>can_read/can_create/can_update/can_delete</c> do perfil), como o
/// [RequirePermission] do techub-oe. Por padrão exige a Business Unit ativa (cabeçalho <c>x-business-unit-id</c>
/// validado) — o <c>requireActiveBusinessUnit + requireOperationalPermission</c> do Node. Pode repetir (ex.: importação de
/// ativos exige <c>ativos:create</c> e <c>ativos:update</c>): as permissões são conferidas na ordem declarada e a primeira
/// recusa responde, como a cadeia de middlewares do Node.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequirePermissionAttribute(string module, PermissionAction action) : AuthorizeAttribute, IAuthorizationRequirementData
{
    public string Module { get; } = module;

    public PermissionAction Action { get; } = action;

    /// <summary>Escopo da conferência (padrão: com a BU ativa).</summary>
    public PermissionScope Scope { get; init; } = PermissionScope.ActiveBusinessUnit;

    public IEnumerable<IAuthorizationRequirement> GetRequirements() => [new PermissionRequirement(new PermissionRequest(Module, Action, Scope))];
}

/// <summary>Endpoint que só exige a Business Unit ativa validada, sem permissão de módulo (requireActiveBusinessUnit).</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public sealed class RequireActiveBusinessUnitAttribute : AuthorizeAttribute, IAuthorizationRequirementData
{
    public IEnumerable<IAuthorizationRequirement> GetRequirements() => [new PermissionRequirement(PermissionRequest.ActiveBusinessUnitOnly)];
}

/// <summary>
/// Endpoint só do administrador global (privilégio da conta, sem módulo e sem empresa ativa). A recusa é conferida e registrada pelo
/// <see cref="IPermissionService"/> da aplicação, como as demais.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public sealed class RequireGlobalAdminAttribute : AuthorizeAttribute, IAuthorizationRequirementData
{
    public IEnumerable<IAuthorizationRequirement> GetRequirements() => [new PermissionRequirement(PermissionRequest.GlobalAdministratorOnly)];
}

/// <summary>Endpoint aberto a qualquer usuário autenticado (dados da própria sessão, ex.: /auth/me).</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public sealed class AnyAuthenticatedUserAttribute : AuthorizeAttribute;

/// <summary>Motivo da recusa com o erro do contrato (status, código, mensagem e detalhes).</summary>
public sealed class ApiAuthorizationFailureReason(IAuthorizationHandler handler, Error error)
    : AuthorizationFailureReason(handler, error.Message)
{
    public Error Error { get; } = error;
}

/// <summary>Confere o <see cref="PermissionRequirement"/> pelo <see cref="IPermissionService"/> (só com usuário autenticado).</summary>
public sealed class PermissionAuthorizationHandler(IPermissionService permissions) : AuthorizationHandler<PermissionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true) return; // sem sessão: desafio do esquema de autenticação
        // Várias permissões na rota: a cadeia para na primeira recusa (sem conferir — nem registrar na trilha — as seguintes).
        if (context.HasFailed) return;

        var result = await permissions.AuthorizeAsync(requirement.Request);
        if (result.IsSuccess) context.Succeed(requirement);
        else context.Fail(new ApiAuthorizationFailureReason(this, result.Error!));
    }
}

/// <summary>
/// Resposta da autorização no formato do contrato: sem sessão, o desafio do esquema (que escreve o motivo); recusa com
/// <see cref="ApiAuthorizationFailureReason"/>, o erro dela; outras recusas, 403 genérico.
/// </summary>
public sealed class ApiAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Challenged)
        {
            await context.ChallengeAsync();
            return;
        }

        if (authorizeResult.Forbidden)
        {
            var reason = authorizeResult.AuthorizationFailure?.FailureReasons.OfType<ApiAuthorizationFailureReason>().FirstOrDefault();
            if (reason is not null) await ApiResponseWriter.WriteErrorAsync(context, reason.Error);
            else await ApiResponseWriter.WriteErrorAsync(context, StatusCodes.Status403Forbidden,
                "Você não possui permissão para executar esta ação neste módulo.", ApiErrorCodes.Forbidden);
            return;
        }

        await next(context);
    }
}
