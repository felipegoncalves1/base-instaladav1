using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Techub.BaseInstalada.Application.UnidadesNegocio;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Authorization;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>Resposta da rota pública de BUs, fora do envelope: <c>{ success: true, data }</c>.</summary>
public sealed record PublicBusinessUnitsResponse(
    [property: JsonPropertyName("success")] bool Success,
    [property: JsonPropertyName("data")] IReadOnlyList<PublicBusinessUnitDto> Data);

/// <summary>Erro da rota pública de BUs, fora do envelope: <c>{ success: false, error }</c>.</summary>
public sealed record PublicBusinessUnitsError(
    [property: JsonPropertyName("success")] bool Success,
    [property: JsonPropertyName("error")] string Error);

/// <summary>
/// Business Units: a lista para a administração de usuários (vincular usuário a empresa) e a rota pública inline
/// <c>GET /api/auth/business-units</c> do <c>routes/index.ts</c> (sem autenticação, fora do envelope, usada pela tela pública de aprovação).
/// Bloco B01 (EMP-04): o módulo <c>business_units</c> saiu do catálogo — a lista passou a exigir a leitura de <c>usuarios</c> (quem vincula
/// usuários a empresas), e o cadastro (<c>POST /api/business-units</c>) deu lugar às Empresas (<c>/api/v1/empresas</c>, só do administrador
/// global).
/// </summary>
[Route("api")]
public sealed class BusinessUnitsController(BusinessUnitService businessUnits, ILogger<BusinessUnitsController> logger) : ApiControllerBase
{
    /// <summary>GET /api/business-units — <c>{ id, name, code }</c> das BUs não excluídas.</summary>
    [HttpGet("business-units")]
    [RequirePermission("usuarios", PermissionAction.Read, Scope = PermissionScope.Administrative)]
    [ErrorFallback(BusinessUnitMessages.ListarErro, Status = StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Success(await businessUnits.ListAsync(cancellationToken), BusinessUnitMessages.Listadas);

    /// <summary>
    /// GET /api/auth/business-units (pública, <c>BuController.listPublic</c> do Node de 30/11): só <c>{ id, name }</c> das BUs não excluídas, por id,
    /// em <c>{ success, data }</c>; erro = 500 <c>{ success: false, error: "Erro ao carregar Business Units." }</c> (nunca o texto do banco).
    /// </summary>
    [HttpGet("auth/business-units")]
    [AllowAnonymous]
    public async Task<IActionResult> ListPublic(CancellationToken cancellationToken)
    {
        try
        {
            return Ok(new PublicBusinessUnitsResponse(true, await businessUnits.ListPublicAsync(cancellationToken)));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Erro ao listar as Business Units da rota pública.");
            return StatusCode(StatusCodes.Status500InternalServerError, new PublicBusinessUnitsError(false, BusinessUnitMessages.ListarErro));
        }
    }
}
