using Techub.BaseInstalada.Api.Security;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.Favoritos;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Api.Responses;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>Favoritos do menu (FavoritesController do Node): só autenticação e BU ativa, sem permissão de módulo.</summary>
[Route("api/v1/favorites")]
[SemIsolamentoEmpresa("Favoritos são da conta do usuário logado.")]
public sealed class FavoritesController(FavoritesService favorites, ICurrentUser currentUser) : ApiControllerBase
{
    private int UserId => currentUser.Id!.Value;

    /// <summary>GET /api/v1/favorites — os favoritos ativos dos módulos que o perfil lê.</summary>
    [HttpGet]
    [RequireActiveBusinessUnit]
    [ErrorFallback(FavoritesMessages.ListarErro)]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Success(await favorites.ListAsync(UserId, cancellationToken), FavoritesMessages.Listados);

    /// <summary>POST /api/v1/favorites/toggle — <c>{ type?, key, label, route, moduleName?, icon?, sortOrder? }</c>: inclui ou remove.</summary>
    [HttpPost("toggle")]
    [RequireActiveBusinessUnit]
    [ErrorFallback(FavoritesMessages.AlternarErro)]
    public async Task<IActionResult> Toggle([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body, CancellationToken cancellationToken)
    {
        if (StrictJsonBody.IsRejected(body)) return Failure(StatusCodes.Status400BadRequest, StrictJsonBody.InvalidMessage, ApiErrorCodes.InvalidJson);
        var result = await favorites.ToggleAsync(UserId, body, cancellationToken);
        return result.IsSuccess
            ? Success(result.Value, result.Value.Added ? FavoritesMessages.Adicionado : FavoritesMessages.Removido)
            : Failure(result.Error!);
    }

    /// <summary>DELETE /api/v1/favorites/:id (<c>Number(id)</c>: inválido = "Favorito não encontrado.").</summary>
    [HttpDelete("{id}")]
    [RequireActiveBusinessUnit]
    [ErrorFallback(FavoritesMessages.RemoverErro)]
    public async Task<IActionResult> Remove(string id, CancellationToken cancellationToken) =>
        FromResult(await favorites.RemoveAsync(UserId, RouteIds.Number(id), cancellationToken), FavoritesMessages.Removido);
}
