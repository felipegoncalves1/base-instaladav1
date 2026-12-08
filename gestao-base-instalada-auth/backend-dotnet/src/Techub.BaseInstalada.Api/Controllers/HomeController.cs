using Microsoft.AspNetCore.Mvc;
using Techub.BaseInstalada.Application.Home;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Abstractions;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>Tela Início (HomeController do Node): só autenticação e BU ativa.</summary>
[Route("api/v1/home")]
public sealed class HomeController(HomeService home, ICurrentUser currentUser) : ApiControllerBase
{
    /// <summary>GET /api/v1/home — <c>{ welcome, quickActions, pending, authorizedProjects, favorites }</c>.</summary>
    [HttpGet]
    [RequireActiveBusinessUnit]
    [ErrorFallback(HomeService.Erro)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        Success(await home.GetAsync(currentUser.Id!.Value, cancellationToken), HomeService.Carregado);
}
