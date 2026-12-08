using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Techub.BaseInstalada.Api.Danfe;
using Techub.BaseInstalada.Api.Integration;
using Techub.BaseInstalada.Api.Security;
using Techub.BaseInstalada.Application;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Application.Auth;
using Techub.BaseInstalada.Application.Configuracoes;
using Techub.BaseInstalada.Application.Conta;
using Techub.BaseInstalada.Application.Danfe;
using Techub.BaseInstalada.Application.Diretorio;
using Techub.BaseInstalada.Application.Email;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Application.Webhooks;
using Techub.BaseInstalada.Data;
using Techub.Core.Api;
using Techub.Core.Api.Http;
using Techub.Core.Api.Storage;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Api.Hosting;

/// <summary>Ambiente da execução, como o <c>env.app.env</c> do Node (NODE_ENV/APP_ENV): production, homologation, test ou development.</summary>
public sealed class RuntimeEnvironment
{
    public string Name { get; set; } = "development";

    public bool IsDevelopmentLike => Name is "development" or "test";

    public static string Resolve(IConfiguration configuration, IHostEnvironment host)
    {
        var raw = (configuration["NODE_ENV"] ?? configuration["APP_ENV"] ?? host.EnvironmentName).Trim().ToLowerInvariant();
        return raw switch
        {
            "production" => "production",
            "homologation" or "staging" => "homologation",
            "test" => "test",
            _ => "development",
        };
    }
}

public static partial class ApiHostingExtensions
{
    public const string CorsPolicy = "frontend";

    /// <summary>Serviços da Api: núcleo HTTP, aplicação, dados, sessão compatível com o Node, autorização e CORS.</summary>
    public static IServiceCollection AddBaseInstaladaApi(this IServiceCollection services, IConfiguration configuration, IHostEnvironment host)
    {
        var clock = new Techub.Core.Application.Abstractions.SystemClock();
        var environment = RuntimeEnvironment.Resolve(configuration, host);
        var jwt = JwtSettings.FromConfiguration(configuration);

        services.AddTechubApi(clock.UtcOffset);
        services.AddSingleton<IClock>(clock);
        services.AddSingleton(TimeProvider.System);
        services.AddApplication();
        services.AddApplicationSecurity();
        services.AddApplicationAdministration();
        services.AddApplicationAccountAndSettings();
        services.AddTechubSpreadsheetExport("Gestão Base Instalada");
        services.AddTechubSpreadsheetImport();
        services.AddApplicationExports();
        services.AddData(configuration);

        // Anexos em disco (UPLOAD_DIR, padrão ./uploads — o mesmo do Node) e PDF do DANFE
        services.AddTechubLocalFileStorage(UploadDirectory(configuration));
        services.AddSingleton<IDanfePdfRenderer, DanfePdfRenderer>();

        // Conta pública, aprovações e configurações (etapa 8b): SMTP (MailKit) e AD (Novell) atrás das portas da Application
        services.AddSingleton<IEmailTransport, MailKitEmailTransport>();
        services.AddSingleton<ILdapConnector, NovellLdapConnector>();
        services.Configure<AccountOptions>(o => ConfigureAccount(o, configuration));
        services.Configure<SmtpEnvOptions>(o => ConfigureSmtp(o, configuration));
        services.Configure<LdapEnvOptions>(o => ConfigureLdap(o, configuration));

        services.Configure<RuntimeEnvironment>(o => o.Name = environment);
        services.Configure<AppEnvironmentOptions>(o => o.Name = environment == "test" ? "development" : environment);
        services.Configure<DomainEventOptions>(o =>
            o.StrictMode = DomainEventOptions.ParseStrictMode(configuration[DomainEventOptions.StrictModeVariable]));
        services.Configure<AuthOptions>(o =>
        {
            o.AccessTokenExpiresIn = jwt.ExpiresIn;
            o.RefreshTokenExpiresIn = jwt.RefreshExpiresIn;
        });

        // Sessão (JWT compatível com o Node) e contexto da requisição
        services.AddSingleton(jwt);
        services.AddSingleton<IAuthTokenService, JwtTokenService>();
        services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();
        services.AddScoped<IDirectoryAuthenticator, LdapDirectoryAuthenticator>(); // login de conta AD (etapa 9)
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        // Bloco B04 (CTX-02): a empresa e o Projeto ativos vêm da sessão do servidor (ICurrentSessionContext, preenchido pela autenticação);
        // o cabeçalho x-business-unit-id deixou de ser lido.
        // CTX-06: violação de isolamento (id de outra empresa = 404 + trilha; gravação fora da empresa ativa recusada + trilha)
        services.Configure<Microsoft.AspNetCore.Mvc.MvcOptions>(o => o.Filters.Add<IsolamentoEmpresaFilter>());
        services.AddAuthentication(NodeJwtAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, NodeJwtAuthenticationHandler>(NodeJwtAuthenticationHandler.SchemeName, null);
        services.AddAuthorization();

        // Webhooks (etapa 9b): chave dos segredos (WEBHOOK_ENCRYPTION_KEY), política de destino e o WEBHOOK_WORKER_ENABLED do /webhooks/health
        services.AddWebhookSettings(name => configuration[name]);

        // IP do cliente atrás de proxy (TRUST_PROXY) e limite de requisições (RATE_LIMIT_* / AUTH_RATE_LIMIT_*), como o httpSecurity.ts do Node
        services.AddSingleton(TrustProxySetting.Parse(configuration["TRUST_PROXY"]));
        services.AddSingleton(RateLimit(configuration));

        // Upload de anexos aceita multipart sem JSON (mesma exceção do contentTypeGuard do Node)
        services.AddSingleton(_ =>
        {
            var guard = new ContentTypeGuardOptions();
            guard.MultipartPathPatterns.Add(AttachmentsPath());
            return guard;
        });

        // CORS: CORS_ORIGINS (vírgulas) e, em desenvolvimento, qualquer localhost/127.0.0.1 (createCorsMiddleware do Node)
        var origins = (configuration["CORS_ORIGINS"] ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var developmentLike = environment is "development" or "test";
        services.AddCors(o => o.AddPolicy(CorsPolicy, policy => policy
            .SetIsOriginAllowed(origin => origins.Contains(origin) || (developmentLike && LocalhostOrigin().IsMatch(origin)))
            .AllowCredentials()
            .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE", "OPTIONS")
            .WithHeaders("Content-Type", "Authorization", "x-business-unit-id", "x-correlation-id", "x-request-id", "idempotency-key")
            // Aviso do contexto da sessão (B04, CTX-02) legível pela tela em outra origem.
            .WithExposedHeaders(Application.Acesso.ContextoMessages.NoticeHeader, Application.Acesso.ContextoMessages.NoticeCodeHeader)));

        return services;
    }

    /// <summary>
    /// <c>FRONTEND_URL</c> (padrão <c>http://localhost:5173</c>), <c>EXPOSE_PASSWORD_RESET_TOKEN</c> e <c>EXPOSE_APPROVAL_TOKEN</c> (padrão
    /// <c>false</c>; "true", "1", "yes", "y", "on" = ligado — o <c>parseBoolean</c> do <c>env.ts</c>).
    /// </summary>
    public static void ConfigureAccount(AccountOptions o, IConfiguration configuration)
    {
        o.FrontendUrl = configuration["FRONTEND_URL"] ?? "http://localhost:5173";
        o.ExposePasswordResetToken = JsValues.EnvBoolean(configuration["EXPOSE_PASSWORD_RESET_TOKEN"]);
        o.ExposeApprovalToken = JsValues.EnvBoolean(configuration["EXPOSE_APPROVAL_TOKEN"]);
    }

    /// <summary>Reserva de SMTP do ambiente (<c>SMTP_*</c>, padrões do <c>env.ts</c>) e <c>SMTP_TLS_REJECT_UNAUTHORIZED</c> (só do .NET, padrão <c>true</c>).</summary>
    public static void ConfigureSmtp(SmtpEnvOptions o, IConfiguration configuration)
    {
        o.Host = configuration["SMTP_HOST"] ?? string.Empty;
        o.Port = JsValues.EnvInt(configuration["SMTP_PORT"] is { Length: > 0 } port ? port : "587", 587);
        o.User = configuration["SMTP_USER"] ?? string.Empty;
        o.Password = configuration["SMTP_PASSWORD"] ?? string.Empty;
        o.FromEmail = configuration["SMTP_FROM_EMAIL"] ?? "no-reply@tecnoset.com.br";
        o.FromName = configuration["SMTP_FROM_NAME"] ?? "Gestao Base Instalada";
        o.TlsRejectUnauthorized = JsValues.EnvBoolean(configuration["SMTP_TLS_REJECT_UNAUTHORIZED"], true);
    }

    /// <summary>
    /// Reserva de LDAP do ambiente (<c>LDAP_*</c>, padrões do <c>env.ts</c>); a conta de consulta é <c>LDAP_AUTH_USERNAME</c>/<c>LDAP_AUTH_PASSWORD</c>
    /// com reserva em <c>LDAP_BIND_DN</c>/<c>LDAP_BIND_PASSWORD</c> (o <c>env.ldap.authUsername/authPassword</c> do Node).
    /// </summary>
    public static void ConfigureLdap(LdapEnvOptions o, IConfiguration configuration)
    {
        o.Url = configuration["LDAP_URL"] ?? string.Empty;
        o.BaseDn = configuration["LDAP_BASE_DN"] ?? string.Empty;
        o.BindDn = configuration["LDAP_BIND_DN"] ?? string.Empty;
        o.BindPassword = configuration["LDAP_BIND_PASSWORD"] ?? string.Empty;
        o.AuthUsername = configuration["LDAP_AUTH_USERNAME"] ?? string.Empty; // vazio = LDAP_BIND_DN
        o.AuthPassword = configuration["LDAP_AUTH_PASSWORD"] ?? string.Empty; // vazio = LDAP_BIND_PASSWORD
        o.TimeoutMs = JsValues.EnvInt(configuration["LDAP_TIMEOUT_MS"] is { Length: > 0 } timeout ? timeout : "5000", 5000);
        o.TlsRejectUnauthorized = JsValues.EnvBoolean(configuration["LDAP_TLS_REJECT_UNAUTHORIZED"], true);
        o.TlsUseSystemCa = JsValues.EnvBoolean(configuration["LDAP_TLS_USE_SYSTEM_CA"]);
        o.TlsCaPem = configuration["LDAP_TLS_CA_PEM"] ?? string.Empty;
        o.TlsServerName = configuration["LDAP_TLS_SERVER_NAME"] ?? string.Empty;
        o.TlsSkipHostnameCheck = JsValues.EnvBoolean(configuration["LDAP_TLS_SKIP_HOSTNAME_CHECK"]);
    }

    /// <summary>
    /// Limite de requisições do <c>httpSecurity.ts</c> do Node (versão de 30/11 com as rotas públicas de autenticação): <c>RATE_LIMIT_ENABLED</c>
    /// (padrão ligado), <c>RATE_LIMIT_MAX</c>/<c>RATE_LIMIT_WINDOW_MS</c> (300 por 60 s, por IP e caminho, em <c>/api/v1</c> menos o health) e
    /// <c>AUTH_RATE_LIMIT_MAX</c>/<c>AUTH_RATE_LIMIT_WINDOW_MS</c> (20 por 60 s, por IP e rota) no login, troca obrigatória de senha, cadastro,
    /// recuperação/redefinição de senha, check-ad e nas três rotas do link de aprovação (sem o token na chave). A renovação de sessão fica no geral.
    /// Número inválido = erro na subida (o <c>z.coerce.number().int().positive()</c> do <c>env.ts</c>).
    /// </summary>
    public static RateLimitOptions RateLimit(IConfiguration configuration)
    {
        var options = new RateLimitOptions
        {
            Enabled = JsValues.EnvBoolean(configuration["RATE_LIMIT_ENABLED"], true),
            Max = PositiveInt(configuration, "RATE_LIMIT_MAX", 300),
            WindowMs = PositiveInt(configuration, "RATE_LIMIT_WINDOW_MS", 60_000),
            StrictMax = PositiveInt(configuration, "AUTH_RATE_LIMIT_MAX", 20),
            StrictWindowMs = PositiveInt(configuration, "AUTH_RATE_LIMIT_WINDOW_MS", 60_000),
            LimitedPrefix = "/api/v1",
        };
        options.ExemptPaths.Add("/api/v1/health");
        options.StrictRoutes.AddRange(
        [
            (AuthRoute("^/api/auth/login$"), "auth-login"),
            (AuthRoute("^/api/auth/login/change-password$"), "auth-login-change-password"),
            (AuthRoute("^/api/auth/register$"), "auth-register"),
            (AuthRoute("^/api/auth/forgot-password$"), "auth-forgot-password"),
            (AuthRoute("^/api/auth/reset-password$"), "auth-reset-password"),
            (AuthRoute("^/api/auth/check-ad$"), "auth-check-ad"),
            (AuthRoute("^/api/approval/validate/[^/]+$"), "approval-validate"),
            (AuthRoute("^/api/approval/approve/[^/]+$"), "approval-approve"),
            (AuthRoute("^/api/approval/reject/[^/]+$"), "approval-reject"),
        ]);
        return options;
    }

    private static Regex AuthRoute(string pattern) => new(pattern, RegexOptions.CultureInvariant);

    /// <summary>Inteiro positivo do ambiente (ausente = padrão; vazio, fração, zero ou texto = erro, como o zod do Node).</summary>
    private static int PositiveInt(IConfiguration configuration, string name, int defaultValue)
    {
        var raw = configuration[name];
        if (raw is null) return defaultValue;
        var value = NodeCompat.JsNumber(raw);
        if (double.IsNaN(value) || value <= 0 || Math.Floor(value) != value || value > int.MaxValue)
            throw new InvalidOperationException($"{name} inválido: informe um número inteiro positivo.");
        return (int)value;
    }

    /// <summary>Pasta dos anexos: <c>UPLOAD_DIR</c> ou <c>./uploads</c> (relativa à pasta de trabalho, como o <c>process.cwd()</c> do Node).</summary>
    public static string UploadDirectory(IConfiguration configuration) =>
        string.IsNullOrWhiteSpace(configuration["UPLOAD_DIR"]) ? "./uploads" : configuration["UPLOAD_DIR"]!;

    /// <summary>
    /// Limite do corpo JSON (MAX_JSON_PAYLOAD_MB, padrão 5 MB) e porta (APP_PORT, se ASPNETCORE_URLS não vier). Antes de qualquer leitura, os
    /// user-secrets saem no ambiente de testes (<see cref="RemoveUserSecretsInTests"/>).
    /// </summary>
    public static void ConfigureBaseInstaladaHost(this WebApplicationBuilder builder)
    {
        RemoveUserSecretsInTests(builder.Configuration, builder.Environment);
        var maxMb = double.TryParse(builder.Configuration["MAX_JSON_PAYLOAD_MB"], System.Globalization.CultureInfo.InvariantCulture, out var mb)
                    && mb is > 0 and <= 50 ? mb : 5;
        builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = (long)(maxMb * 1024 * 1024));
        if (string.IsNullOrEmpty(builder.Configuration["ASPNETCORE_URLS"]) && string.IsNullOrEmpty(builder.Configuration["urls"])
            && int.TryParse(builder.Configuration["APP_PORT"], out var port) && port > 0)
            builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
    }

    /// <summary>
    /// B15 parte 2 (ADR-043): em Development o host carrega os user-secrets do desenvolvedor (<c>UserSecretsId</c> no .csproj), abaixo das
    /// variáveis de ambiente. No ambiente <c>test</c> (NODE_ENV/APP_ENV, como no <c>ApiFactory</c>) a fonte é retirada: os testes não leem a
    /// configuração de quem os roda (ex.: <c>WEBHOOK_ALLOW_PRIVATE_TARGETS</c> ou <c>EXPOSE_PASSWORD_RESET_TOKEN</c> ligados no dev).
    /// Devolve quantas fontes saíram.
    /// </summary>
    public static int RemoveUserSecretsInTests(IConfigurationManager configuration, IHostEnvironment host)
    {
        if (RuntimeEnvironment.Resolve(configuration, host) != "test") return 0;
        var userSecrets = configuration.Sources.Where(IsUserSecretsSource).ToList();
        foreach (var source in userSecrets) configuration.Sources.Remove(source);
        return userSecrets.Count;
    }

    /// <summary>A fonte do <c>AddUserSecrets</c>: o arquivo <c>secrets.json</c> da pasta do <c>UserSecretsId</c>.</summary>
    internal static bool IsUserSecretsSource(IConfigurationSource source) =>
        source is Microsoft.Extensions.Configuration.Json.JsonConfigurationSource { Path: "secrets.json" };

    [GeneratedRegex(@"^/api/v1/base-instalada/\d+/attachments$")]
    private static partial Regex AttachmentsPath();

    [GeneratedRegex(@"^https?://(localhost|127\.0\.0\.1)(:\d+)?$", RegexOptions.IgnoreCase)]
    private static partial Regex LocalhostOrigin();
}
