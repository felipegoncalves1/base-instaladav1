using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging;
using Techub.Core.Api.Responses;

namespace Techub.Core.Api.Http;

/// <summary>
/// Limite de requisições em memória (o <c>rateLimitMiddleware</c> do <c>httpSecurity.ts</c> do Node): janela fixa por chave, aberta na primeira
/// requisição. Rotas com limite estrito (<see cref="StrictRoutes"/>: as públicas de autenticação, chave por IP e rota, sem o token do link) usam
/// <see cref="StrictMax"/>/<see cref="StrictWindowMs"/>; as do prefixo limitado (<see cref="LimitedPrefix"/>, fora as <see cref="ExemptPaths"/>),
/// <see cref="Max"/>/<see cref="WindowMs"/> por IP e rota normalizada (<see cref="GeneralRoute"/>, Node de 30/11); o resto passa livre.
/// </summary>
public sealed class RateLimitOptions
{
    public const string ExceededMessage = "Limite de requisições excedido. Tente novamente em instantes.";
    public const string ExceededCode = "RATE_LIMIT_EXCEEDED";

    public bool Enabled { get; set; } = true;
    public int Max { get; set; } = 300;
    public int WindowMs { get; set; } = 60_000;
    public int StrictMax { get; set; } = 20;
    public int StrictWindowMs { get; set; } = 60_000;

    /// <summary>Prefixo com o limite geral (em minúsculas; comparado com o caminho normalizado — <see cref="GeneralRoute"/>).</summary>
    public string LimitedPrefix { get; set; } = "/api/v1";

    /// <summary>Caminhos do prefixo que ficam livres (em minúsculas, sem barra final; igualdade com o caminho normalizado).</summary>
    public List<string> ExemptPaths { get; } = [];

    /// <summary>Rotas com o limite estrito: padrão (sobre o caminho em minúsculas e sem barras no fim) e a chave do balde.</summary>
    public List<(Regex Pattern, string Key)> StrictRoutes { get; } = [];

    /// <summary>Quantidade de baldes a partir da qual os vencidos são descartados (<c>pruneRateLimitStore</c>).</summary>
    public int PruneThreshold { get; set; } = 5000;

    /// <summary>
    /// <c>generalRateLimitRoute</c> do Node (30/11): a rota do limite geral (chave do balde), ou nulo se o caminho fica fora dele (fora do prefixo ou
    /// isento). Como o roteamento do Express, ignora maiúsculas e barras no fim; segmentos só com dígitos viram ":id" — <c>/api/v1/ativos/123</c> e
    /// <c>/api/v1/ativos/124</c> contam no mesmo balde. Antes a chave era o caminho cru: cada id abria um balde novo (varredura de ids sem limite) e
    /// <c>/API/V1/...</c> passava livre.
    /// </summary>
    public string? GeneralRoute(string? path)
    {
        var normalized = string.Join('/', (path ?? string.Empty).ToLowerInvariant().TrimEnd('/').Split('/')
            .Select(segment => segment.Length > 0 && segment.All(char.IsAsciiDigit) ? ":id" : segment));
        if (!normalized.StartsWith(LimitedPrefix, StringComparison.Ordinal) || ExemptPaths.Contains(normalized, StringComparer.Ordinal)) return null;
        return normalized;
    }

    /// <summary>
    /// <c>publicAuthRateLimitKey</c>: chave do limite estrito para o caminho, ou nulo. Como o roteamento do Express, ignora maiúsculas e barras no
    /// fim do caminho.
    /// </summary>
    public string? StrictKey(string? path)
    {
        var normalized = (path ?? string.Empty).ToLowerInvariant().TrimEnd('/');
        foreach (var (pattern, key) in StrictRoutes)
            if (pattern.IsMatch(normalized)) return key;
        return null;
    }
}

/// <summary>Baldes do limite de requisições (o <c>Map</c> em memória do Node: por instância, perdido ao reiniciar).</summary>
public sealed class RateLimitStore
{
    private readonly Dictionary<string, (int Count, long ResetAt)> _entries = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    public int Count
    {
        get
        {
            lock (_gate) return _entries.Count;
        }
    }

    /// <summary>
    /// <c>consumeRateLimit</c>: conta a requisição no balde; nulo = liberada; senão os segundos até a janela abrir de novo (mínimo 1). Ao estourar,
    /// a contagem não sobe.
    /// </summary>
    public int? Consume(string key, int max, int windowMs, long nowMs, int pruneThreshold)
    {
        lock (_gate)
        {
            if (_entries.Count >= pruneThreshold)
                foreach (var expired in _entries.Where(e => e.Value.ResetAt <= nowMs).Select(e => e.Key).ToList()) _entries.Remove(expired);

            if (!_entries.TryGetValue(key, out var current) || current.ResetAt <= nowMs)
            {
                _entries[key] = (1, nowMs + windowMs);
                return null;
            }
            if (current.Count >= max) return Math.Max((int)Math.Ceiling((current.ResetAt - nowMs) / 1000d), 1);
            _entries[key] = (current.Count + 1, current.ResetAt);
            return null;
        }
    }

    public void Clear()
    {
        lock (_gate) _entries.Clear();
    }
}

/// <summary>
/// O <c>rateLimitMiddleware</c> do Node: desligado (<see cref="RateLimitOptions.Enabled"/>) passa tudo; chave <c>auth:&lt;ip&gt;:&lt;rota&gt;</c> nas
/// rotas estritas e <c>&lt;ip&gt;:&lt;rota normalizada&gt;</c> no prefixo limitado (IP pelo <see cref="TrustProxySetting"/>, ou "unknown"); estourou = 429
/// RATE_LIMIT_EXCEEDED no envelope de erro, com <c>Retry-After</c> em segundos e o aviso <c>rate_limit_exceeded</c> no log.
/// </summary>
public sealed class RateLimitMiddleware(RequestDelegate next, RateLimitOptions options, RateLimitStore store, TrustProxySetting trustProxy,
    TimeProvider time, ILogger<RateLimitMiddleware> logger)
{
    public Task InvokeAsync(HttpContext context)
    {
        if (!options.Enabled) return next(context);

        var path = RawPath(context);
        var strictKey = options.StrictKey(path);
        var generalRoute = strictKey is null ? options.GeneralRoute(path) : null;
        if (strictKey is null && generalRoute is null) return next(context);

        var nowMs = time.GetUtcNow().ToUnixTimeMilliseconds();
        var ip = trustProxy.ClientIp(context) is { Length: > 0 } address ? address : "unknown";
        var retryAfter = strictKey is not null
            ? store.Consume($"auth:{ip}:{strictKey}", options.StrictMax, options.StrictWindowMs, nowMs, options.PruneThreshold)
            : store.Consume($"{ip}:{generalRoute}", options.Max, options.WindowMs, nowMs, options.PruneThreshold);
        if (retryAfter is null) return next(context);

        context.Response.Headers.RetryAfter = retryAfter.Value.ToString(CultureInfo.InvariantCulture);
        var info = RequestContextMiddleware.Get(context);
        logger.LogWarning("[Security] rate_limit_exceeded {Ip} {Path} {Method} {RequestId} {CorrelationId}", ip, strictKey ?? generalRoute,
            context.Request.Method, info?.RequestId, info?.CorrelationId);
        return ApiResponseWriter.WriteErrorAsync(context, StatusCodes.Status429TooManyRequests, RateLimitOptions.ExceededMessage,
            RateLimitOptions.ExceededCode);
    }

    /// <summary>O <c>req.path</c> do Express: o caminho como veio na requisição (sem decodificar), sem a query.</summary>
    private static string RawPath(HttpContext context)
    {
        var raw = context.Features.Get<IHttpRequestFeature>()?.RawTarget;
        if (string.IsNullOrEmpty(raw) || raw[0] != '/') return context.Request.PathBase.Add(context.Request.Path).Value ?? "/";
        var query = raw.IndexOf('?', StringComparison.Ordinal);
        return query < 0 ? raw : raw[..query];
    }
}

public static class RateLimitExtensions
{
    /// <summary>Liga o limite de requisições (registre <see cref="RateLimitOptions"/>, <see cref="RateLimitStore"/> e <see cref="TrustProxySetting"/>).</summary>
    public static IApplicationBuilder UseTechubRateLimit(this IApplicationBuilder app) => app.UseMiddleware<RateLimitMiddleware>();
}
