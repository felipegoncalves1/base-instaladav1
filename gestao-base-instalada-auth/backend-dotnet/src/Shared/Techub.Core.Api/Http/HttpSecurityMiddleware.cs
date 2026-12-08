using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Techub.Core.Api.Responses;

namespace Techub.Core.Api.Http;

/// <summary>Cabeçalhos de segurança de toda resposta (securityHeadersMiddleware do Node).</summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        var headers = context.Response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        headers["X-DNS-Prefetch-Control"] = "off";
        headers["Permissions-Policy"] = "camera=(), geolocation=(), microphone=()";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";
        headers["Cross-Origin-Opener-Policy"] = "same-origin";
        headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'";
        return next(context);
    }
}

/// <summary>Opções da guarda de Content-Type: rotas que aceitam multipart sem JSON (uploads).</summary>
public sealed class ContentTypeGuardOptions
{
    public List<Regex> MultipartPathPatterns { get; } = [];
}

/// <summary>
/// POST/PUT/PATCH com corpo exigem <c>application/json</c> (ou <c>application/*+json</c>, ou multipart): senão 415
/// UNSUPPORTED_MEDIA_TYPE (contentTypeGuard do Node).
/// </summary>
public sealed class ContentTypeGuardMiddleware(RequestDelegate next, ContentTypeGuardOptions options)
{
    private static readonly HashSet<string> JsonMethods = new(StringComparer.OrdinalIgnoreCase) { "POST", "PUT", "PATCH" };

    public Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        if (!JsonMethods.Contains(request.Method) || !HasBody(request)
            || options.MultipartPathPatterns.Any(p => p.IsMatch(request.Path.Value ?? string.Empty)))
            return next(context);

        var contentType = (request.ContentType ?? string.Empty).ToLowerInvariant();
        var mediaType = contentType.Split(';')[0].Trim();
        var isJson = mediaType == "application/json" || (mediaType.StartsWith("application/") && mediaType.EndsWith("+json"));
        if (isJson || mediaType.StartsWith("multipart/form-data")) return next(context);

        return ApiResponseWriter.WriteErrorAsync(context, StatusCodes.Status415UnsupportedMediaType,
            "Content-Type inválido. Utilize application/json nesta operação.", ApiErrorCodes.UnsupportedMediaType);
    }

    private static bool HasBody(HttpRequest request) =>
        request.ContentLength > 0 || request.Headers.ContainsKey("Transfer-Encoding");
}
