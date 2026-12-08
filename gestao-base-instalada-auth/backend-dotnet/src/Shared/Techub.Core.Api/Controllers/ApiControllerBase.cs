using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Techub.Core.Api.Export;
using Techub.Core.Api.Responses;
using Techub.Core.Application.Export;
using Techub.Core.Application.Results;

namespace Techub.Core.Api.Controllers;

/// <summary>
/// Base dos controllers (finos): traduzem a requisição para o caso de uso e o resultado para o envelope do contrato.
/// <see cref="Success"/> = sendSuccess; <see cref="Failure(Error)"/> = sendServiceError/sendError do Node.
/// </summary>
[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary><c>{ success: true, message, data, metadata }</c> com o status informado.</summary>
    protected IActionResult Success(object? data, string message = "Success", int status = StatusCodes.Status200OK) =>
        new ObjectResult(new ApiSuccess<object?>(true, message, data, ApiResponseWriter.Metadata(HttpContext))) { StatusCode = status };

    /// <summary>Envelope de erro do <see cref="Error"/> (status, código — o padrão do status, se nulo — e detalhes).</summary>
    protected IActionResult Failure(Error error) =>
        new ObjectResult(ApiResponseWriter.Failure(HttpContext, error)) { StatusCode = error.Status };

    /// <summary>Envelope de erro montado à mão (rotas que no Node usam <c>sendError</c> com código próprio).</summary>
    protected IActionResult Failure(int status, string message, string? code = null, IReadOnlyList<ErrorDetail>? details = null) =>
        new ObjectResult(ApiResponseWriter.Failure(HttpContext, status, message, code, details)) { StatusCode = status };

    /// <summary>Sucesso com o valor do resultado, ou o envelope de erro.</summary>
    protected IActionResult FromResult<T>(Result<T> result, string successMessage, int status = StatusCodes.Status200OK) =>
        result.IsSuccess ? Success(result.Value, successMessage, status) : Failure(result.Error!);

    /// <summary>Sucesso com <c>data: null</c>, ou o envelope de erro.</summary>
    protected IActionResult FromResult(Result result, string successMessage, int status = StatusCodes.Status200OK) =>
        result.IsSuccess ? Success(null, successMessage, status) : Failure(result.Error!);

    /// <summary>Download do arquivo gerado, ou o envelope de erro (ex.: 400 EXPORT_TOO_LARGE).</summary>
    protected IActionResult FromFile(Result<ExportFile> result) => result.IsSuccess ? Download(result.Value) : Failure(result.Error!);

    /// <summary>
    /// Arquivo para download como o Node: <c>Content-Disposition: attachment; filename="..."; filename*=UTF-8''...</c>,
    /// <c>Content-Type</c> do arquivo, <c>Content-Length</c> e <c>Cache-Control: no-store</c>.
    /// </summary>
    protected IActionResult Download(ExportFile file)
    {
        Response.Headers.ContentDisposition = ContentDispositionHeader.Attachment(file.FileName);
        Response.Headers.CacheControl = "no-store";
        return new FileContentResult(file.Content, file.ContentType);
    }
}
