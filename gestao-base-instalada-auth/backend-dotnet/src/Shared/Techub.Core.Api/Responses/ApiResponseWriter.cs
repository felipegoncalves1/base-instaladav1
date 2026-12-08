using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Techub.Core.Api.Http;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;

namespace Techub.Core.Api.Responses;

/// <summary>
/// Escreve os envelopes direto na resposta, fora dos controllers (middlewares, autenticação, autorização, erros), com as
/// mesmas opções JSON dos controllers.
/// </summary>
public static class ApiResponseWriter
{
    public static ApiMetadata Metadata(HttpContext context)
    {
        var info = RequestContextMiddleware.Get(context);
        return new ApiMetadata(info?.RequestId, info?.CorrelationId);
    }

    public static ApiFailure Failure(HttpContext context, int status, string message, string? code = null,
        IReadOnlyList<ErrorDetail>? details = null) =>
        new(false, new ApiErrorBody(code ?? ApiErrorCodes.ForStatus(status), message, details ?? []), message, Metadata(context));

    public static ApiFailure Failure(HttpContext context, Error error) =>
        Failure(context, error.Status, error.Message, ApiErrorCodes.Resolve(error), error.DetailsOrEmpty);

    public static Task WriteErrorAsync(HttpContext context, int status, string message, string? code = null,
        IReadOnlyList<ErrorDetail>? details = null) =>
        WriteAsync(context, status, Failure(context, status, message, code, details));

    public static Task WriteErrorAsync(HttpContext context, Error error) =>
        WriteAsync(context, error.Status, Failure(context, error));

    public static Task WriteSuccessAsync<T>(HttpContext context, T data, string message = "Success", int status = 200) =>
        WriteAsync(context, status, new ApiSuccess<T>(true, message, data, Metadata(context)));

    private static async Task WriteAsync<T>(HttpContext context, int status, T body)
    {
        if (context.Response.HasStarted) return;
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json; charset=utf-8";
        var options = context.RequestServices?.GetService<IOptions<Microsoft.AspNetCore.Mvc.JsonOptions>>()?.Value.JsonSerializerOptions
                      ?? TechubJson.Create(SystemClock.DefaultOffset);
        await JsonSerializer.SerializeAsync(context.Response.Body, body, options, context.RequestAborted);
    }
}
