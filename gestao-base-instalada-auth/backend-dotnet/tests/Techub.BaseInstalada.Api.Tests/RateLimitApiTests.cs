using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Techub.BaseInstalada.Api.Hosting;
using Techub.Core.Api.Http;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// Limite de requisições (o <c>rateLimitMiddleware</c> do <c>httpSecurity.ts</c> do Node, versão de 30/11 com as rotas públicas de autenticação e o
/// balde geral por rota normalizada — <c>generalRateLimitRoute</c>): janela fixa por IP e rota em <c>/api/v1</c> (fora o health; minúsculas, sem barra
/// final, ids numéricos = ":id"), balde estrito por IP e rota nas rotas públicas de autenticação (sem o token do
/// link na chave), 429 RATE_LIMIT_EXCEEDED com <c>Retry-After</c>, <c>RATE_LIMIT_ENABLED=false</c> e o IP do cliente pelo <c>TRUST_PROXY</c>.
/// </summary>
public sealed class RateLimitApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _s = null!;

    public async ValueTask InitializeAsync() => _s = await factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A Api com o limite ligado (limites baixos) e o relógio do teste no lugar do <see cref="TimeProvider"/>.</summary>
    private WebApplicationFactory<Program> Limited(params (string Key, string Value)[] settings) => factory.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("RATE_LIMIT_ENABLED", "true");
        builder.UseSetting("RATE_LIMIT_MAX", "3");
        builder.UseSetting("RATE_LIMIT_WINDOW_MS", "60000");
        builder.UseSetting("AUTH_RATE_LIMIT_MAX", "2");
        builder.UseSetting("AUTH_RATE_LIMIT_WINDOW_MS", "60000");
        foreach (var (key, value) in settings) builder.UseSetting(key, value);
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(factory.Time));
    });

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string url, string json = "{}", string? forwardedFor = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = Http.Body(json) };
        if (forwardedFor is not null) request.Headers.Add("X-Forwarded-For", forwardedFor);
        return await client.SendAsync(request, Ct);
    }

    [Fact]
    public async Task Limite_geral_por_IP_e_caminho_em_api_v1_com_429_e_Retry_After()
    {
        factory.Time.Set(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
        await using var app = Limited();
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", factory.TokenFor(_s.Ana, "ana", _s.Bu1));

        for (var i = 0; i < 3; i++) Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/clientes", Ct)).StatusCode);
        factory.Time.Set(new DateTimeOffset(2026, 11, 30, 12, 0, 20, 500, TimeSpan.Zero));
        var blocked = await client.GetAsync("/api/v1/clientes?page=2", Ct); // a query não muda a chave
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.Equal("40", blocked.Headers.GetValues("Retry-After").Single()); // ceil(39,5 s)
        var error = (await blocked.JsonAsync()).AssertError("RATE_LIMIT_EXCEEDED", "Limite de requisições excedido. Tente novamente em instantes.");
        Assert.Equal(0, error.GetProperty("details").GetArrayLength());
        Assert.Equal("nosniff", blocked.Headers.GetValues("X-Content-Type-Options").Single());

        // Outra rota tem o próprio balde; o health (em qualquer caixa) e as rotas fora de /api/v1 (que não são de autenticação pública) ficam livres.
        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await client.GetAsync("/api/v1/projetos", Ct)).StatusCode);
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/health", Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/API/V1/Health/", Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me", Ct)).StatusCode);
        }
        // Caminho com outra caixa ou barra no fim conta no mesmo balde (Node de 30/11; antes passava livre).
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.GetAsync("/API/V1/clientes/", Ct)).StatusCode);

        // A janela abre de novo depois de 60 s, contados da primeira requisição.
        factory.Time.Set(new DateTimeOffset(2026, 11, 30, 12, 1, 0, TimeSpan.Zero));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/clientes", Ct)).StatusCode);
    }

    [Fact]
    public async Task Varredura_de_ids_conta_no_mesmo_balde_e_outro_IP_tem_o_proprio()
    {
        factory.Time.Set(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
        await using var app = Limited(("TRUST_PROXY", "true"));
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", factory.TokenFor(_s.Ana, "ana", _s.Bu1));

        async Task<HttpStatusCode> Get(string url, string ip)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("X-Forwarded-For", ip);
            return (await client.SendAsync(request, Ct)).StatusCode;
        }

        Assert.NotEqual(HttpStatusCode.TooManyRequests, await Get("/api/v1/clientes/1", "9.9.9.1"));
        Assert.NotEqual(HttpStatusCode.TooManyRequests, await Get("/api/v1/clientes/2", "9.9.9.1"));
        Assert.NotEqual(HttpStatusCode.TooManyRequests, await Get("/API/V1/CLIENTES/3/", "9.9.9.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await Get("/api/v1/clientes/4", "9.9.9.1")); // antes cada id abria um balde novo
        Assert.NotEqual(HttpStatusCode.TooManyRequests, await Get("/api/v1/projetos/1", "9.9.9.1"));
        Assert.NotEqual(HttpStatusCode.TooManyRequests, await Get("/api/v1/clientes/5", "9.9.9.2"));
    }

    [Fact]
    public async Task Rotas_publicas_de_autenticacao_com_o_balde_estrito_por_IP_e_rota()
    {
        await using var app = Limited();
        var client = app.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(client, "/api/auth/login", """{"login":"ana","password":"x"}""")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(client, "/API/Auth/Login/", """{"login":"ana","password":"x"}""")).StatusCode);
        var blocked = await PostAsync(client, "/api/auth/login", """{"login":"ana","password":"Senha@Forte123"}""");
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode); // nem a senha certa passa: o limite vem antes
        (await blocked.JsonAsync()).AssertError("RATE_LIMIT_EXCEEDED", "Limite de requisições excedido. Tente novamente em instantes.");
        Assert.True(int.Parse(blocked.Headers.GetValues("Retry-After").Single(), System.Globalization.CultureInfo.InvariantCulture) >= 1);

        // Outra rota pública tem o próprio balde; a renovação de sessão fica fora do limite estrito.
        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await PostAsync(client, "/api/auth/forgot-password", """{"email":"x@t.com"}""")).StatusCode);
        for (var i = 0; i < 3; i++)
            Assert.NotEqual(HttpStatusCode.TooManyRequests, (await PostAsync(client, "/api/auth/refresh", """{"refreshToken":"x"}""")).StatusCode);

        // O token do link de aprovação não entra na chave: um token novo por tentativa não abre um balde novo.
        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await client.GetAsync("/api/approval/validate/token-1", Ct)).StatusCode);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await client.GetAsync("/api/approval/validate/token-2", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.GetAsync("/api/approval/validate/token-3", Ct)).StatusCode);
    }

    [Fact]
    public async Task Desligado_e_IP_do_cliente_pelo_TRUST_PROXY()
    {
        await using (var off = Limited(("RATE_LIMIT_ENABLED", "false")))
        {
            var client = off.CreateClient();
            for (var i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(client, "/api/auth/login", """{"login":"ana","password":"x"}""")).StatusCode);
        }

        // TRUST_PROXY=true: o IP é o primeiro do X-Forwarded-For — cada cliente atrás do proxy tem o próprio balde (e a trilha grava esse IP).
        await using var proxied = Limited(("TRUST_PROXY", "true"));
        var c = proxied.CreateClient();
        for (var i = 0; i < 2; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(c, "/api/auth/login", """{"login":"ana","password":"x"}""", "10.1.2.3, 172.16.0.1")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await PostAsync(c, "/api/auth/login", """{"login":"ana","password":"x"}""", "10.1.2.3")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(c, "/api/auth/login", """{"login":"ana","password":"x"}""", "10.9.9.9")).StatusCode);
        var ips = await factory.WithDbAsync(db => db.AuditLogs.Where(a => a.Action == "falha_login").Select(a => a.IpAddress).ToListAsync(Ct));
        Assert.Contains("10.1.2.3", ips);
        Assert.Contains("10.9.9.9", ips);
    }

    [Fact]
    public void Chaves_rotas_e_variaveis_como_o_Node()
    {
        var options = ApiHostingExtensions.RateLimit(new ConfigurationBuilder().Build());
        Assert.Equal((true, 300, 60000, 20, 60000), (options.Enabled, options.Max, options.WindowMs, options.StrictMax, options.StrictWindowMs));
        Assert.Equal("auth-login", options.StrictKey("/api/auth/login"));
        Assert.Equal("auth-login", options.StrictKey("/API/Auth/Login/"));
        Assert.Equal("auth-login-change-password", options.StrictKey("/api/auth/login/change-password"));
        Assert.Null(options.StrictKey("/api/auth/refresh"));
        Assert.Null(options.StrictKey("/api/v1/auth/refresh"));
        Assert.Equal(("auth-register", "auth-forgot-password", "auth-reset-password", "auth-check-ad"), (options.StrictKey("/api/auth/register"),
            options.StrictKey("/api/auth/forgot-password"), options.StrictKey("/api/auth/reset-password"), options.StrictKey("/api/auth/check-ad")));
        Assert.Equal(("approval-validate", "approval-approve", "approval-reject"), (options.StrictKey("/api/approval/validate/0f8fad5b-d9cb-469f-a165-70867728950e"),
            options.StrictKey("/api/approval/approve/abc"), options.StrictKey("/api/approval/reject/abc")));
        Assert.Null(options.StrictKey("/api/auth/me"));
        Assert.Null(options.StrictKey("/api/v1/ativos"));
        Assert.Null(options.StrictKey("/api/approval/validate/a/b"));

        // generalRateLimitRoute (Node de 30/11): minúsculas, sem barra final, segmentos numéricos = ":id"; health e fora de /api/v1 = sem limite geral.
        Assert.Equal("/api/v1/ativos/:id", options.GeneralRoute("/api/v1/ativos/123"));
        Assert.Equal("/api/v1/ativos/:id", options.GeneralRoute("/API/V1/Ativos/123/"));
        Assert.Equal("/api/v1/base-instalada/:id/attachments/:id", options.GeneralRoute("/api/v1/base-instalada/12/attachments/34"));
        Assert.Equal("/api/v1/ativos", options.GeneralRoute("/api/v1/ativos"));
        Assert.Equal("/api/v1/ativos/abc", options.GeneralRoute("/api/v1/ativos/abc"));
        Assert.Equal("/api/v1/ativos/١٢", options.GeneralRoute("/api/v1/ativos/١٢")); // só dígitos ASCII (o \d do JavaScript)
        Assert.Null(options.GeneralRoute("/api/v1/health"));
        Assert.Null(options.GeneralRoute("/API/V1/HEALTH/"));
        Assert.Null(options.GeneralRoute("/api/auth/me"));
        Assert.Null(options.GeneralRoute("/"));
        Assert.Equal("/api/v1/auth/refresh", options.GeneralRoute("/api/v1/auth/refresh"));

        var custom = ApiHostingExtensions.RateLimit(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RATE_LIMIT_ENABLED"] = "off", ["AUTH_RATE_LIMIT_MAX"] = " 5 ", ["AUTH_RATE_LIMIT_WINDOW_MS"] = "9e5",
        }).Build());
        Assert.Equal((false, 5, 900000), (custom.Enabled, custom.StrictMax, custom.StrictWindowMs));
        foreach (var invalid in new[] { "", "0", "-1", "1.5", "abc" })
            Assert.Throws<InvalidOperationException>(() => ApiHostingExtensions.RateLimit(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["RATE_LIMIT_MAX"] = invalid }).Build()));
    }

    [Fact]
    public void Trust_proxy_como_o_Express()
    {
        static string? Ip(string setting, string? socket, string? forwarded)
        {
            var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
            if (socket is not null) context.Connection.RemoteIpAddress = IPAddress.Parse(socket);
            if (forwarded is not null) context.Request.Headers["X-Forwarded-For"] = forwarded;
            return TrustProxySetting.Parse(setting).ClientIp(context);
        }

        Assert.Equal("10.0.0.5", Ip("false", "10.0.0.5", "1.1.1.1"));
        Assert.Equal("10.0.0.5", Ip("", "10.0.0.5", "1.1.1.1"));
        Assert.Equal("1.1.1.1", Ip("true", "10.0.0.5", "1.1.1.1, 2.2.2.2"));
        Assert.Equal("2.2.2.2", Ip("1", "10.0.0.5", "1.1.1.1, 2.2.2.2"));     // um proxy à frente: o último do cabeçalho
        Assert.Equal("1.1.1.1", Ip("5", "10.0.0.5", "1.1.1.1, 2.2.2.2"));     // mais saltos que endereços: o primeiro
        Assert.Equal("2.2.2.2", Ip("loopback, 10.0.0.0/8", "10.0.0.5", "1.1.1.1, 2.2.2.2, 127.0.0.1"));
        Assert.Equal("::ffff:192.168.0.9", Ip("uniquelocal", "::ffff:10.0.0.5", "::ffff:192.168.0.9")); // IPv4 mapeado confere com a rede IPv4
        Assert.Equal("10.0.0.5", Ip("loopback", "10.0.0.5", "1.1.1.1"));      // conexão não confiável: ela mesma
        Assert.Equal("10.0.0.5", Ip("true", "10.0.0.5", null));
        Assert.Throws<InvalidOperationException>(() => TrustProxySetting.Parse("rede-invalida"));
        Assert.Matches(new Regex("^false$"), TrustProxySetting.Parse("off").Description);
    }
}
