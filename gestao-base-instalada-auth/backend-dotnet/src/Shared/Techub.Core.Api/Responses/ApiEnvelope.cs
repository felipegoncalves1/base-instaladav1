using System.Text.Json.Serialization;
using Techub.Core.Application.Results;

namespace Techub.Core.Api.Responses;

/// <summary><c>metadata</c> de toda resposta: identificação da requisição (eco dos cabeçalhos ou gerada).</summary>
public sealed record ApiMetadata(
    [property: JsonPropertyName("requestId")] string? RequestId,
    [property: JsonPropertyName("correlationId")] string? CorrelationId);

/// <summary>Resposta de sucesso: <c>{ success: true, message, data, metadata }</c> (sendSuccess do Node).</summary>
public sealed record ApiSuccess<T>(
    [property: JsonPropertyName("success")] bool Success,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("data")] T Data,
    [property: JsonPropertyName("metadata")] ApiMetadata Metadata);

/// <summary><c>error</c> da resposta de erro.</summary>
public sealed record ApiErrorBody(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("details")] IReadOnlyList<ErrorDetail> Details);

/// <summary>
/// Resposta de erro: <c>{ success: false, error: { code, message, details }, message, metadata }</c> (sendError do Node).
/// </summary>
public sealed record ApiFailure(
    [property: JsonPropertyName("success")] bool Success,
    [property: JsonPropertyName("error")] ApiErrorBody Error,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("metadata")] ApiMetadata Metadata);

/// <summary>Códigos padrão por status quando o erro não traz um (DEFAULT_CODES do <c>sendServiceError</c> do Node).</summary>
public static class ApiErrorCodes
{
    public const string BadRequest = "BAD_REQUEST";
    public const string ValidationError = "VALIDATION_ERROR";
    public const string Unauthorized = "UNAUTHORIZED";
    public const string Forbidden = "FORBIDDEN";
    public const string NotFound = "NOT_FOUND";
    public const string Conflict = "CONFLICT";
    public const string InternalError = "INTERNAL_ERROR";
    public const string ServiceUnavailable = "SERVICE_UNAVAILABLE";
    public const string RouteNotFound = "ROUTE_NOT_FOUND";
    public const string InvalidJson = "INVALID_JSON";
    public const string PayloadTooLarge = "PAYLOAD_TOO_LARGE";
    public const string UnsupportedMediaType = "UNSUPPORTED_MEDIA_TYPE";

    public static string ForStatus(int status) => status switch
    {
        400 => ValidationError,
        401 => Unauthorized,
        403 => Forbidden,
        404 => NotFound,
        409 => Conflict,
        422 => ValidationError,
        503 => ServiceUnavailable,
        >= 500 => InternalError,
        _ => BadRequest,
    };

    /// <summary>Código do erro: o informado, ou o padrão do status.</summary>
    public static string Resolve(Error error) => error.Code ?? ForStatus(error.Status);
}
