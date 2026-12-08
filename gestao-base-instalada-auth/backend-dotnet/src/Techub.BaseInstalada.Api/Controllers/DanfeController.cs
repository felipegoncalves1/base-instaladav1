using Techub.BaseInstalada.Api.Security;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.Danfe;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Api.Responses;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// DANFE / NF-e (DanfeController do Node). Respostas fora do envelope, como lá: PDF (<c>Content-Type: application/pdf</c>,
/// <c>Content-Disposition: inline</c>), <c>{ success: true, data }</c> no parse e <c>{ success: false, message }</c> nos erros (as recusas de
/// autenticação, BU e permissão continuam no envelope dos middlewares). <c>danfe/parse</c> e <c>danfe/preview</c> só exigem BU ativa.
/// </summary>
[Route("api/v1")]
[IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Ciclos.BaseInstaladaCiclo))]
public sealed class DanfeController(DanfeService danfe, ILogger<DanfeController> logger) : ApiControllerBase
{
    /// <summary>GET /api/v1/base-instalada/:id/danfe — PDF do XML gravado no ciclo (<c>Number(id)</c>: 0 ou NaN = 400 "ID do ciclo inválido.").</summary>
    [HttpGet("base-instalada/{id}/danfe")]
    [RequirePermission("base_instalada", PermissionAction.Read)]
    [ErrorFallback(DanfeMessages.ErroGerar)]
    public async Task<IActionResult> GetDanfe(string id, CancellationToken cancellationToken)
    {
        var number = NodeCompat.JsNumber(id);
        if (number == 0 || double.IsNaN(number)) return RawFailure(StatusCodes.Status400BadRequest, DanfeMessages.IdInvalido);
        try
        {
            var result = await danfe.FromCicloAsync(IntegerOrNull(number), cancellationToken);
            if (result.IsFailure) return RawFailure(result.Error.Status, result.Error.Message);
            return Pdf(result.Value.Content, result.Value.FileName);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[DanfeController] Erro ao gerar DANFE.");
            return RawFailure(StatusCodes.Status500InternalServerError, DanfeMessages.ErroGerar);
        }
    }

    /// <summary>POST /api/v1/danfe/preview — <c>{ xml }</c>: PDF sem gravar (<c>DANFE-preview.pdf</c>).</summary>
    [HttpPost("danfe/preview")]
    [RequireActiveBusinessUnit]
    [ErrorFallback(DanfeMessages.ErroGerar)]
    public IActionResult Preview([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body)
    {
        if (StrictJsonBody.IsRejected(body)) return Failure(StatusCodes.Status400BadRequest, StrictJsonBody.InvalidMessage, ApiErrorCodes.InvalidJson);
        if (Xml(body) is not { } xml) return RawFailure(StatusCodes.Status400BadRequest, DanfeMessages.XmlObrigatorio);
        try
        {
            var result = danfe.Preview(xml);
            return result.IsSuccess ? Pdf(result.Value, "DANFE-preview.pdf") : RawFailure(result.Error.Status, result.Error.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[DanfeController] Erro ao gerar prévia do DANFE.");
            return RawFailure(StatusCodes.Status500InternalServerError, DanfeMessages.ErroGerar);
        }
    }

    /// <summary>POST /api/v1/danfe/parse — <c>{ xml }</c>: campos da NF-e para preencher o formulário (<c>{ success: true, data }</c>).</summary>
    [HttpPost("danfe/parse")]
    [RequireActiveBusinessUnit]
    [ErrorFallback(DanfeMessages.ErroProcessar)]
    public IActionResult Parse([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body)
    {
        if (StrictJsonBody.IsRejected(body)) return Failure(StatusCodes.Status400BadRequest, StrictJsonBody.InvalidMessage, ApiErrorCodes.InvalidJson);
        if (Xml(body) is not { } xml) return RawFailure(StatusCodes.Status400BadRequest, DanfeMessages.XmlObrigatorio);
        try
        {
            var result = DanfeService.Parse(xml);
            return result.IsSuccess
                ? new ObjectResult(new { success = true, data = result.Value }) { StatusCode = StatusCodes.Status200OK }
                : RawFailure(result.Error.Status, result.Error.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[DanfeController] Erro ao processar o XML.");
            return RawFailure(StatusCodes.Status500InternalServerError, DanfeMessages.ErroProcessar);
        }
    }

    /// <summary>
    /// <c>const { xml } = req.body; if (!xml || !xml.trim())</c>: ausente, falso ou só espaços = sem XML. Valor que não é texto (número,
    /// objeto, lista): no Node o <c>xml.trim()</c> lança fora do <c>try</c> e a promessa rejeitada derruba o processo (o
    /// <c>uncaughtException</c> chama <c>process.exit(1)</c>); aqui vale como XML não informado (400) — correção de segurança, ADR-021.
    /// </summary>
    private static string? Xml(JsonElement? body) =>
        NodeCompat.Property(body, "xml") is { ValueKind: JsonValueKind.String } value && value.GetString() is { } xml && NodeCompat.JsTrim(xml).Length > 0
            ? xml
            : null;

    /// <summary>Número inteiro que cabe num id; senão nulo (nunca casa).</summary>
    private static int? IntegerOrNull(double number) =>
        number is >= int.MinValue and <= int.MaxValue && Math.Floor(number) == number ? (int)number : null;

    private IActionResult Pdf(byte[] content, string fileName)
    {
        Response.Headers.ContentDisposition = $"inline; filename=\"{fileName}\"";
        return File(content, "application/pdf");
    }

    private static IActionResult RawFailure(int status, string message) =>
        new ObjectResult(new { success = false, message }) { StatusCode = status };
}
