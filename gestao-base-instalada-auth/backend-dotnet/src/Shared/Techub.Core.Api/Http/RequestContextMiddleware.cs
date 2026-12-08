using Microsoft.AspNetCore.Http;
using Techub.Core.Application.Abstractions;

namespace Techub.Core.Api.Http;

/// <summary>Identificação da requisição guardada no <see cref="HttpContext"/>.</summary>
public sealed record RequestInfo(string RequestId, string CorrelationId, string Method, string Path, string IpAddress, string? UserAgent);

/// <summary>
/// Correlação das requisições (requestContextMiddleware do Node): <c>x-request-id</c> recebido ou <c>req_&lt;uuid&gt;</c>;
/// <c>x-correlation-id</c> recebido ou o próprio request id. Os dois voltam nos cabeçalhos da resposta e no
/// <c>metadata</c> de todo envelope. O IP é o <c>req.ip</c> do Express: o da conexão ou, com <c>TRUST_PROXY</c>, o do <c>X-Forwarded-For</c>
/// (<see cref="TrustProxySetting"/>).
/// </summary>
public sealed class RequestContextMiddleware(RequestDelegate next, TrustProxySetting trustProxy)
{
    private const string ItemKey = "Techub.RequestInfo";
    public const string RequestIdHeader = "x-request-id";
    public const string CorrelationIdHeader = "x-correlation-id";

    public static RequestInfo? Get(HttpContext context) =>
        context.Items.TryGetValue(ItemKey, out var value) ? value as RequestInfo : null;

    public Task InvokeAsync(HttpContext context)
    {
        var requestId = Header(context, RequestIdHeader) ?? $"req_{Guid.NewGuid():N}";
        var correlationId = Header(context, CorrelationIdHeader) ?? requestId;
        var info = new RequestInfo(requestId, correlationId, context.Request.Method,
            context.Request.Path + context.Request.QueryString,
            trustProxy.ClientIp(context) ?? "127.0.0.1",
            Header(context, "user-agent"));
        context.Items[ItemKey] = info;
        context.Response.Headers[RequestIdHeader] = requestId;
        context.Response.Headers[CorrelationIdHeader] = correlationId;
        return next(context);
    }

    private static string? Header(HttpContext context, string name)
    {
        var value = context.Request.Headers[name].ToString().Trim();
        return value.Length > 0 ? value : null;
    }
}

/// <summary><see cref="IRequestContext"/> da requisição HTTP atual (vazio fora de requisição).</summary>
public sealed class HttpRequestContext(IHttpContextAccessor accessor) : IRequestContext
{
    private RequestInfo? Info => accessor.HttpContext is { } context ? RequestContextMiddleware.Get(context) : null;

    public string? RequestId => Info?.RequestId;
    public string? CorrelationId => Info?.CorrelationId;
    public string? IpAddress => Info?.IpAddress;
    public string? UserAgent => Info?.UserAgent;
    public string? Method => Info?.Method;
    public string? Path => Info?.Path;
}
