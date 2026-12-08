using Techub.BaseInstalada.Api.Security;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.Papeis;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Api.Responses;
using Techub.Core.Application.Authorization;
using Techub.BaseInstalada.Application.Usuarios;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Perfis e permissões (RoleController do Node): <c>/api/roles...</c> e <c>/api/permissions</c>, com a autorização legada
/// <c>authorizePermission('papeis_permissoes', ...)</c>. Erro inesperado = 400 com a mensagem da rota (o <c>defaultStatus</c> do Node).
/// </summary>
[Route("api")]
[SemIsolamentoEmpresa("Perfis são do catálogo da aplicação (os perfis por empresa vêm no épico de usuários, PH-03).")]
public sealed class RolesController(PapelService papeis) : ApiControllerBase
{
    private const string Module = "papeis_permissoes";

    private IActionResult InvalidJson() => Failure(StatusCodes.Status400BadRequest, StrictJsonBody.InvalidMessage, ApiErrorCodes.InvalidJson);

    /// <summary>GET /api/roles — perfis não excluídos <c>{ id, name, description }</c>.</summary>
    [HttpGet("roles")]
    [RequirePermission(Module, PermissionAction.Read, Scope = PermissionScope.Administrative)]
    [ErrorFallback(PapelMessages.ListarErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Success(await papeis.ListAsync(cancellationToken), PapelMessages.Listados);

    /// <summary>POST /api/roles — <c>{ name, description }</c>; 201 <c>{ id }</c>.</summary>
    [HttpPost("roles")]
    [RequirePermission(Module, PermissionAction.Create, Scope = PermissionScope.Administrative)]
    [ErrorFallback(PapelMessages.CriarErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken)
    {
        if (StrictJsonBody.IsRejected(body)) return InvalidJson();
        var fields = new JsonBodyReader(body);
        var name = fields.Text("name");
        var description = fields.Text("description");
        if (fields.Invalid) return InvalidJson();
        return FromResult(await papeis.CreateAsync(name.Value, description, cancellationToken), PapelMessages.Criado, StatusCodes.Status201Created);
    }

    /// <summary>GET /api/permissions?role_id — a matriz de permissões (com as flags do perfil), agrupada pelo catálogo.</summary>
    [HttpGet("permissions")]
    [RequirePermission(Module, PermissionAction.Read, Scope = PermissionScope.Administrative)]
    [ErrorFallback(PapelMessages.PermissoesErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ListPermissions([FromQuery(Name = "role_id")] string? roleId, CancellationToken cancellationToken) =>
        FromResult(await papeis.ListPermissionsAsync(roleId, cancellationToken), PapelMessages.PermissoesListadas);

    /// <summary>PUT /api/roles/:id/permissions — corpo: <c>[{ permission_id, can_create, can_read, can_update, can_delete }]</c>.</summary>
    [HttpPut("roles/{id}/permissions")]
    [RequirePermission(Module, PermissionAction.Update, Scope = PermissionScope.Administrative)]
    [ErrorFallback(PapelMessages.MatrizErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdatePermissions(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken)
    {
        if (StrictJsonBody.IsRejected(body)) return InvalidJson();
        // Id estrito antes da lista (Node de 30/11): "5abc" não chega mais ao banco como 5.
        if (UserAdminRules.ParseStrictId(id) is not { } roleId) return Failure(PapelService.RoleNotFound);
        if (body is not { ValueKind: JsonValueKind.Array } list)
            return Failure(StatusCodes.Status400BadRequest, PapelMessages.ListaNaoEArray, ApiErrorCodes.BadRequest);
        return FromResult(await papeis.UpdatePermissionsAsync(roleId, list, cancellationToken), PapelMessages.MatrizAtualizada);
    }

    /// <summary>DELETE /api/roles/:id — exclusão lógica (Administrador protegido; perfil com usuários não sai).</summary>
    [HttpDelete("roles/{id}")]
    [RequirePermission(Module, PermissionAction.Delete, Scope = PermissionScope.Administrative)]
    [ErrorFallback(PapelMessages.ExcluirErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Delete(string id, CancellationToken cancellationToken) =>
        UserAdminRules.ParseStrictId(id) is { } roleId
            ? FromResult(await papeis.DeleteAsync(roleId, cancellationToken), PapelMessages.Excluido)
            : Failure(PapelService.RoleNotFound);

    /// <summary>GET /api/roles/:id/users — vínculos ativos com o perfil.</summary>
    [HttpGet("roles/{id}/users")]
    [RequirePermission(Module, PermissionAction.Read, Scope = PermissionScope.Administrative)]
    [ErrorFallback(PapelMessages.UsuariosErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ListUsers(string id, CancellationToken cancellationToken) =>
        UserAdminRules.ParseStrictId(id) is { } roleId
            ? Success(await papeis.ListUsersAsync(roleId, cancellationToken), PapelMessages.UsuariosListados)
            : Failure(PapelService.RoleNotFound);
}
