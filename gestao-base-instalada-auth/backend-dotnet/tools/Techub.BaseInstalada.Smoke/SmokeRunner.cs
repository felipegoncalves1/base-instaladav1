using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Techub.BaseInstalada.Smoke;

internal enum SmokeStatus { Ok, Falhou, Pulado }

internal sealed record SmokeCheck(string Name, SmokeStatus Status, string? Detail = null)
{
    public override string ToString() =>
        $"[{Status switch { SmokeStatus.Ok => "OK", SmokeStatus.Falhou => "FALHOU", _ => "PULADO" }}] {Name}{(Detail is null ? string.Empty : $" — {Detail}")}";
}

internal sealed record SmokeReport(IReadOnlyList<SmokeCheck> Checks)
{
    public int Failures => Checks.Count(c => c.Status == SmokeStatus.Falhou);

    public int ExitCode => Failures == 0 ? 0 : 1;

    public SmokeCheck this[string name] => Checks.Single(c => c.Name == name);
}

/// <summary>
/// As conferências do <c>smoke-homolog.ts</c> do Node, no contrato da Api .NET de hoje: health (situação e ambiente), rota inexistente com o
/// envelope de erro e os cabeçalhos de correlação, CORS para a origem do front, POST sem 413 e — com credencial — login, <c>/auth/me</c> sem
/// campo sensível, o contexto da sessão (empresa escolhida quando há mais de uma, bloco B04), as listagens principais e o <c>/webhooks/health</c>;
/// no fim, a sessão aberta pelo login é encerrada. As conferências de "o script de backup/retenção existe" do Node saíram (os procedimentos
/// agora são documentos e scripts T-SQL). O <see cref="HttpClient"/> chega com o endereço base da Api.
/// </summary>
internal sealed class SmokeRunner(HttpClient http, SmokeOptions options, SmokeCredentials credentials, Action<string> log)
{
    /// <summary>Listagens conferidas com <c>page=1&amp;pageSize=1</c>: 200 = ok, 403 = pulada (sem permissão para o usuário do teste).</summary>
    public static readonly IReadOnlyList<(string Name, string Path)> Endpoints =
    [
        ("Clientes", "api/v1/clientes?page=1&pageSize=1"),
        ("Projetos", "api/v1/projetos?page=1&pageSize=1"),
        ("Contratos", "api/v1/contratos?page=1&pageSize=1"),
        ("Ativos", "api/v1/ativos?page=1&pageSize=1"),
        ("Base Instalada", "api/v1/base-instalada?page=1&pageSize=1"),
        ("Integrações (importações)", "api/v1/integracoes/importacoes?page=1&pageSize=1"),
        ("Auditoria", "api/audit-logs?page=1&limit=1"),
        ("Eventos de domínio", "api/v1/domain-events?page=1&pageSize=1"),
        ("Webhooks (saúde do despachante)", "api/v1/webhooks/health"),
    ];

    /// <summary>Nomes de campo que não podem aparecer no <c>/auth/me</c> (o <c>passwordPolicy</c> é a política, não a senha).</summary>
    private static readonly HashSet<string> SensitiveKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "senha", "password_hash", "passwordHash", "refresh_token_hash", "token_hash", "tokenHash", "secret", "secret_encrypted",
    };

    private readonly List<SmokeCheck> _checks = [];

    public async Task<SmokeReport> RunAsync(CancellationToken cancellationToken)
    {
        await HealthAsync(cancellationToken);
        await RotaInexistenteAsync(cancellationToken);
        await CorsAsync(cancellationToken);
        await PayloadAsync(cancellationToken);

        var (token, refreshToken) = await LoginAsync(cancellationToken);
        if (token is null)
        {
            foreach (var name in new[] { "Sessão (/auth/me)", "Dados sensíveis no /auth/me", "Contexto da sessão" }.Concat(Endpoints.Select(e => e.Name)))
                Add(name, SmokeStatus.Pulado, "sem credencial");
            return new SmokeReport(_checks);
        }

        var contextoPronto = await SessaoEContextoAsync(token, cancellationToken);
        foreach (var (name, path) in Endpoints)
        {
            if (!contextoPronto)
            {
                Add(name, SmokeStatus.Pulado, "sem empresa no contexto");
                continue;
            }
            await EndpointAsync(name, path, token, cancellationToken);
        }

        if (refreshToken is not null) await LogoutAsync(refreshToken, cancellationToken);
        return new SmokeReport(_checks);
    }

    private async Task HealthAsync(CancellationToken ct)
    {
        try
        {
            var (status, body) = await SendAsync(HttpMethod.Get, "api/health", null, null, ct);
            var data = Data(body);
            if (status == HttpStatusCode.OK && Text(data, "status") == "ok")
            {
                Add("Health", SmokeStatus.Ok);
                var environment = Text(data, "environment");
                Add("Ambiente", environment is null ? SmokeStatus.Falhou : SmokeStatus.Ok, environment ?? "campo environment ausente no /api/health");
            }
            else
            {
                Add("Health", SmokeStatus.Falhou, $"status {(int)status}");
                Add("Ambiente", SmokeStatus.Pulado, "health indisponível");
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Add("Health", SmokeStatus.Falhou, Describe(ex));
            Add("Ambiente", SmokeStatus.Pulado, "health indisponível");
        }
    }

    private async Task RotaInexistenteAsync(CancellationToken ct)
    {
        const string name = "Rota inexistente (envelope e correlação)";
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "api/rota-inexistente-smoke");
            using var response = await http.SendAsync(request, ct);
            var body = await ReadJsonAsync(response, ct);
            var envelope = body is { ValueKind: JsonValueKind.Object } b && b.TryGetProperty("success", out var success) && success.ValueKind == JsonValueKind.False;
            var correlated = response.Headers.Contains("x-request-id") && response.Headers.Contains("x-correlation-id");
            if (response.StatusCode == HttpStatusCode.NotFound && envelope && correlated) Add(name, SmokeStatus.Ok);
            else Add(name, SmokeStatus.Falhou, $"status {(int)response.StatusCode}{(envelope ? string.Empty : ", sem o envelope de erro")}{(correlated ? string.Empty : ", sem x-request-id/x-correlation-id")}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Add(name, SmokeStatus.Falhou, Describe(ex));
        }
    }

    private async Task CorsAsync(CancellationToken ct)
    {
        var name = $"CORS ({options.Origin})";
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Options, "api/health");
            request.Headers.TryAddWithoutValidation("Origin", options.Origin);
            request.Headers.TryAddWithoutValidation("Access-Control-Request-Method", "GET");
            using var response = await http.SendAsync(request, ct);
            var allowed = response.Headers.TryGetValues("Access-Control-Allow-Origin", out var values) && values.Contains(options.Origin);
            Add(name, allowed ? SmokeStatus.Ok : SmokeStatus.Falhou,
                allowed ? null : "a origem não é aceita (confira CORS_ORIGINS; em desenvolvimento, localhost é liberado)");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Add(name, SmokeStatus.Falhou, Describe(ex));
        }
    }

    private async Task PayloadAsync(CancellationToken ct)
    {
        const string name = "POST aceito (sem 413)";
        try
        {
            // Corpo pequeno e sem credencial: a resposta esperada é 400/401 (dados inválidos), nunca 413.
            var (status, _) = await SendAsync(HttpMethod.Post, "api/auth/login", null, "{\"smoke\":true}", ct);
            Add(name, status == HttpStatusCode.RequestEntityTooLarge ? SmokeStatus.Falhou : SmokeStatus.Ok, $"status {(int)status}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Add(name, SmokeStatus.Falhou, Describe(ex));
        }
    }

    private async Task<(string? Token, string? RefreshToken)> LoginAsync(CancellationToken ct)
    {
        const string name = "Login";
        if (credentials.Token is not null)
        {
            Add(name, SmokeStatus.Ok, $"token de {SmokeOptions.TokenVariable}");
            return (credentials.Token, null);
        }
        if (!credentials.HasLogin)
        {
            Add(name, SmokeStatus.Pulado, $"sem {SmokeOptions.LoginVariable}/{SmokeOptions.PasswordVariable} nem {SmokeOptions.TokenVariable}");
            return (null, null);
        }
        try
        {
            var json = JsonSerializer.Serialize(new Dictionary<string, string> { ["login"] = credentials.Login!, ["password"] = credentials.Password! });
            var (status, body) = await SendAsync(HttpMethod.Post, "api/auth/login", null, json, ct);
            var data = Data(body);
            var token = Text(data, "accessToken");
            if (status == HttpStatusCode.OK && token is not null)
            {
                Add(name, SmokeStatus.Ok);
                return (token, Text(data, "refreshToken"));
            }
            Add(name, SmokeStatus.Falhou, $"status {(int)status}{Message(body)}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Add(name, SmokeStatus.Falhou, Describe(ex));
        }
        return (null, null);
    }

    /// <summary><c>/auth/me</c>, a varredura de campos sensíveis e o contexto: devolve se há empresa no contexto para as listagens.</summary>
    private async Task<bool> SessaoEContextoAsync(string token, CancellationToken ct)
    {
        JsonElement me;
        try
        {
            var (status, body) = await SendAsync(HttpMethod.Get, "api/auth/me", token, null, ct);
            if (status != HttpStatusCode.OK)
            {
                Add("Sessão (/auth/me)", SmokeStatus.Falhou, $"status {(int)status}{Message(body)}");
                Add("Dados sensíveis no /auth/me", SmokeStatus.Pulado, "sem /auth/me");
                Add("Contexto da sessão", SmokeStatus.Pulado, "sem /auth/me");
                return false;
            }
            Add("Sessão (/auth/me)", SmokeStatus.Ok);
            var exposed = SensitiveFields(body).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            Add("Dados sensíveis no /auth/me", exposed.Count == 0 ? SmokeStatus.Ok : SmokeStatus.Falhou,
                exposed.Count == 0 ? null : $"campos expostos: {string.Join(", ", exposed)}");
            me = Data(body);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Add("Sessão (/auth/me)", SmokeStatus.Falhou, Describe(ex));
            Add("Dados sensíveis no /auth/me", SmokeStatus.Pulado, "sem /auth/me");
            Add("Contexto da sessão", SmokeStatus.Pulado, "sem /auth/me");
            return false;
        }

        const string name = "Contexto da sessão";
        var requiresSelection = me.ValueKind == JsonValueKind.Object && me.TryGetProperty("requiresBusinessUnitSelection", out var flag)
                                && flag.ValueKind == JsonValueKind.True;
        if (!requiresSelection)
        {
            Add(name, SmokeStatus.Ok, "empresa já no contexto");
            return true;
        }
        try
        {
            var (status, body) = await SendAsync(HttpMethod.Get, "api/auth/context/empresas", token, null, ct);
            var empresas = Data(body);
            var ids = status == HttpStatusCode.OK && empresas.ValueKind == JsonValueKind.Array
                ? empresas.EnumerateArray().Where(e => e.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Number)
                    .Select(e => e.GetProperty("id").GetInt32()).ToList()
                : [];
            if (ids.Count == 0)
            {
                Add(name, SmokeStatus.Falhou, $"nenhuma empresa disponível (status {(int)status})");
                return false;
            }
            var escolhida = options.EmpresaId ?? ids[0];
            if (!ids.Contains(escolhida))
            {
                Add(name, SmokeStatus.Falhou, $"a empresa {escolhida} (--empresa) não está entre as disponíveis para o usuário");
                return false;
            }
            var (setStatus, setBody) = await SendAsync(HttpMethod.Put, "api/auth/context", token, $"{{\"business_unit_id\":{escolhida}}}", ct);
            if (setStatus != HttpStatusCode.OK)
            {
                Add(name, SmokeStatus.Falhou, $"status {(int)setStatus}{Message(setBody)}");
                return false;
            }
            Add(name, SmokeStatus.Ok, $"empresa {escolhida}");
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Add(name, SmokeStatus.Falhou, Describe(ex));
            return false;
        }
    }

    private async Task EndpointAsync(string name, string path, string token, CancellationToken ct)
    {
        try
        {
            var (status, body) = await SendAsync(HttpMethod.Get, path, token, null, ct);
            if (status == HttpStatusCode.OK) Add(name, SmokeStatus.Ok);
            else if (status == HttpStatusCode.Forbidden) Add(name, SmokeStatus.Pulado, "sem permissão para o usuário do teste (403)");
            else Add(name, SmokeStatus.Falhou, $"status {(int)status}{Message(body)}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Add(name, SmokeStatus.Falhou, Describe(ex));
        }
    }

    private async Task LogoutAsync(string refreshToken, CancellationToken ct)
    {
        const string name = "Encerrar a sessão do teste";
        try
        {
            var json = JsonSerializer.Serialize(new Dictionary<string, string> { ["refreshToken"] = refreshToken });
            var (status, body) = await SendAsync(HttpMethod.Post, "api/auth/logout", null, json, ct);
            Add(name, status == HttpStatusCode.OK ? SmokeStatus.Ok : SmokeStatus.Falhou, status == HttpStatusCode.OK ? null : $"status {(int)status}{Message(body)}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Add(name, SmokeStatus.Falhou, Describe(ex));
        }
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(HttpMethod method, string path, string? token, string? json, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (json is not null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await http.SendAsync(request, ct);
        return (response.StatusCode, await ReadJsonAsync(response, ct));
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var text = await response.Content.ReadAsStringAsync(ct);
        if (string.IsNullOrWhiteSpace(text)) return default;
        try
        {
            return JsonDocument.Parse(text).RootElement.Clone();
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static JsonElement Data(JsonElement body) =>
        body.ValueKind == JsonValueKind.Object && body.TryGetProperty("data", out var data) ? data : default;

    private static string? Text(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>A mensagem do envelope de erro (texto da Api, sem dado sensível), para o detalhe da falha.</summary>
    private static string Message(JsonElement body) => Text(body, "message") is { } message ? $": {message}" : string.Empty;

    private static IEnumerable<string> SensitiveFields(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    if (SensitiveKeys.Contains(property.Name)) yield return property.Name;
                    foreach (var nested in SensitiveFields(property.Value)) yield return nested;
                }
                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                foreach (var nested in SensitiveFields(item))
                    yield return nested;
                break;
        }
    }

    private static string Describe(Exception ex) => ex is TaskCanceledException ? "tempo esgotado" : $"sem resposta ({ex.Message})";

    private void Add(string name, SmokeStatus status, string? detail = null)
    {
        var check = new SmokeCheck(name, status, detail);
        _checks.Add(check);
        log(check.ToString());
    }
}
