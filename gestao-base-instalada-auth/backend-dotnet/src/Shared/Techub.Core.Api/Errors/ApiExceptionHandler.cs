using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Techub.Core.Api.Responses;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Results;
using Techub.Core.Domain.Exceptions;

namespace Techub.Core.Api.Errors;

/// <summary>
/// Mensagem do erro inesperado desta ação (o <c>fallback</c> do <c>sendServiceError</c> do Node, ex.: "Erro ao criar
/// cliente."). Sem o atributo, vale a mensagem genérica do errorHandler do Node.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false)]
public sealed class ErrorFallbackAttribute(string message) : Attribute
{
    public string Message { get; } = message;

    /// <summary>Status do erro inesperado (o <c>defaultStatus</c> do sendServiceError; algumas rotas do Node usam 400).</summary>
    public int Status { get; init; } = StatusCodes.Status500InternalServerError;

    /// <summary>Código do erro inesperado quando a rota do Node usa um próprio (ex.: <c>DOMAIN_EVENTS_LIST_ERROR</c>); nulo = o padrão do status.</summary>
    public string? Code { get; init; }
}

/// <summary>
/// Exceções não tratadas → envelope de erro. Nunca expõe texto técnico (SQL, pilha): erro inesperado devolve a mensagem
/// de <see cref="ErrorFallbackAttribute"/> da ação com 500 INTERNAL_ERROR. Exceções conhecidas viram o status próprio.
/// </summary>
public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public const string GenericMessage = "Erro interno no servidor. Tente novamente.";

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        // O UseExceptionHandler limpa o endpoint da requisição antes de chamar os IExceptionHandler; o original fica no
        // IExceptionHandlerFeature (sem isso a mensagem da ação nunca era achada e saía a genérica).
        var endpoint = httpContext.Features.Get<IExceptionHandlerFeature>()?.Endpoint ?? httpContext.GetEndpoint();
        var attribute = endpoint?.Metadata.GetMetadata<ErrorFallbackAttribute>();
        var error = Map(exception, attribute?.Message ?? GenericMessage);
        if (error.Type == ErrorType.Unexpected && attribute is { Status: not StatusCodes.Status500InternalServerError })
            error = error with { Type = (ErrorType)attribute.Status, Code = ApiErrorCodes.ForStatus(attribute.Status) };
        if (error.Type == ErrorType.Unexpected && attribute?.Code is { } code) error = error with { Code = code };
        if (error.Status >= 500) logger.LogError(exception, "Erro não tratado em {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);
        else logger.LogWarning(exception, "Requisição recusada em {Method} {Path}: {Message}", httpContext.Request.Method, httpContext.Request.Path, error.Message);
        await ApiResponseWriter.WriteErrorAsync(httpContext, error);
        return true;
    }

    public static Error Map(Exception exception, string fallback) => exception switch
    {
        BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } =>
            new Error(ErrorType.PayloadTooLarge, "Payload acima do limite permitido para esta operação.", "PAYLOAD_TOO_LARGE"),
        BadHttpRequestException => new Error(ErrorType.Validation, "Payload JSON inválido.", ApiErrorCodes.InvalidJson),
        UniqueConstraintViolationException => new Error(ErrorType.Conflict, fallback, ApiErrorCodes.Conflict),
        ConcurrencyConflictException => ConcurrencyConflictException.ToError(),
        OperationNotRecordedException notRecorded => new Error(ErrorType.Unavailable, notRecorded.Message, OperationNotRecordedException.Code),
        BusinessUnitIsolationException => new Error(ErrorType.Forbidden, "Acesso não autorizado para esta Business Unit.", "BUSINESS_UNIT_ACCESS_DENIED"),
        DomainValidationException validation => Error.Validation(validation.Message, validation.Field),
        DomainException domain => Error.Validation(domain.Message),
        OperationCanceledException => new Error(ErrorType.Validation, "Requisição cancelada.", ApiErrorCodes.BadRequest),
        _ => new Error(ErrorType.Unexpected, fallback, ApiErrorCodes.InternalError),
    };
}
