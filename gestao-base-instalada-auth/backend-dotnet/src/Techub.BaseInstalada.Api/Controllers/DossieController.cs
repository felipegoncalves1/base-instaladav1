using Techub.BaseInstalada.Api.Security;
using Microsoft.AspNetCore.Mvc;
using Techub.BaseInstalada.Application.Dossie;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Dossiê do ativo e do contrato (DossieController do Node). Duas permissões em cada rota, na ordem do Node (a do módulo e depois
/// <c>base_instalada:read</c>). Respostas fora do envelope, como lá: <c>{ data }</c> no sucesso e <c>{ error }</c> nos erros (as recusas de
/// autenticação, BU e permissão continuam no envelope dos middlewares).
/// </summary>
[Route("api/v1")]
public sealed class DossieController(DossieService dossie, ILogger<DossieController> logger) : ApiControllerBase
{
    /// <summary>GET /api/v1/ativos/:id/dossie (<c>Number(id)</c>: 0 ou NaN = 400 "ID de ativo inválido.").</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Ativos.Ativo))]
    [HttpGet("ativos/{id}/dossie")]
    [RequirePermission("ativos", PermissionAction.Read)]
    [RequirePermission("base_instalada", PermissionAction.Read)]
    [ErrorFallback(DossieMessages.AtivoErro)]
    public async Task<IActionResult> Ativo(string id, CancellationToken cancellationToken)
    {
        var number = NodeCompat.JsNumber(id);
        if (number == 0 || double.IsNaN(number)) return Raw(StatusCodes.Status400BadRequest, new { error = DossieMessages.AtivoIdInvalido });
        try
        {
            return Respond(await dossie.GetAtivoAsync(IntegerOrNull(number), cancellationToken));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[DossieController.getAtivoDossie]");
            return Raw(StatusCodes.Status500InternalServerError, new { error = DossieMessages.AtivoErro });
        }
    }

    /// <summary>GET /api/v1/contratos/:id/dossie (<c>Number(id)</c>: 0 ou NaN = 400 "ID de contrato inválido.").</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Contratos.Contrato))]
    [HttpGet("contratos/{id}/dossie")]
    [RequirePermission("contratos", PermissionAction.Read)]
    [RequirePermission("base_instalada", PermissionAction.Read)]
    [ErrorFallback(DossieMessages.ContratoErro)]
    public async Task<IActionResult> Contrato(string id, CancellationToken cancellationToken)
    {
        var number = NodeCompat.JsNumber(id);
        if (number == 0 || double.IsNaN(number)) return Raw(StatusCodes.Status400BadRequest, new { error = DossieMessages.ContratoIdInvalido });
        try
        {
            return Respond(await dossie.GetContratoAsync(IntegerOrNull(number), cancellationToken));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[DossieController.getContratoDossie]");
            return Raw(StatusCodes.Status500InternalServerError, new { error = DossieMessages.ContratoErro });
        }
    }

    /// <summary><c>res.json({ data })</c> ou <c>res.status(404|403).json({ error })</c>.</summary>
    private static IActionResult Respond<T>(Result<T> result) =>
        result.IsSuccess ? Raw(StatusCodes.Status200OK, new { data = result.Value }) : Raw(result.Error.Status, new { error = result.Error.Message });

    private static IActionResult Raw(int status, object body) => new ObjectResult(body) { StatusCode = status };

    /// <summary>Número inteiro que cabe num id; senão nulo (nunca casa).</summary>
    private static int? IntegerOrNull(double number) =>
        number is >= int.MinValue and <= int.MaxValue && Math.Floor(number) == number ? (int)number : null;
}
