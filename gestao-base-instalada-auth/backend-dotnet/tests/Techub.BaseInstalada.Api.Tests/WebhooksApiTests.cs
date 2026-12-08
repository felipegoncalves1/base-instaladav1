using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Techub.BaseInstalada.Application.Webhooks;
using Techub.BaseInstalada.Domain.Configuracoes;
using Techub.BaseInstalada.Domain.Webhooks;

namespace Techub.BaseInstalada.Api.Tests;

/// <summary>
/// As 12 rotas de webhooks (etapa 9b), comparadas ao WebhookController e aos services de webhook do Node: assinaturas (CRUD, segredo cifrado no
/// formato do Node, política de destino), entregas (lista, detalhe com tentativas, reprocessar, cancelar), saúde e catálogo — sempre na BU ativa,
/// com <c>webhook_events:*</c>. DNS pelo dublê (<see cref="FakeHostResolver"/>).
/// </summary>
public sealed class WebhooksApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private SeedData _s = null!;

    public async ValueTask InitializeAsync()
    {
        _s = await factory.ResetAsync();
        await factory.GrantAdminAsync("webhook_events");
        factory.Time.Set(new DateTimeOffset(2026, 11, 30, 10, 0, 0, TimeSpan.FromHours(-3)));
        factory.Hosts.Set("hooks.cliente.com.br", "200.10.20.30");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin(int? bu = null) => factory.ClientFor(_s.Admin, "admin", bu ?? _s.Bu1);

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(HttpClient client, HttpMethod method, string url, string? json = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (json is not null) request.Content = Http.Body(json);
        var response = await client.SendAsync(request, Ct);
        return (response.StatusCode, await response.JsonAsync());
    }

    private const string NovaAssinatura = """
        {"name":"ERP do cliente","description":"Ciclos encerrados","eventType":"ciclo.encerrado","statusFilter":"ENCERRADO",
         "filterJson":{"projetoId":[1, 2]},"targetUrl":"https://hooks.cliente.com.br/bi","headersJson":{"Authorization":"Bearer abc","X-Origem":"bi"},
         "secret":"segredo-do-webhook","timeoutMs":5000}
        """;

    /// <summary>Erro de campo do <c>sendServiceError</c> (400 VALIDATION_ERROR com <c>{ field, message }</c>).</summary>
    private static void AssertField(JsonElement body, string field, string message)
    {
        var detail = Assert.Single(body.AssertError("VALIDATION_ERROR", message).GetProperty("details").EnumerateArray());
        Assert.Equal(["field", "message"], detail.Keys());
        Assert.Equal((field, message), (detail.GetProperty("field").GetString(), detail.GetProperty("message").GetString()));
    }

    private async Task<int> CreateAsync(string json = NovaAssinatura, int? bu = null)
    {
        var (status, body) = await SendAsync(Admin(bu), HttpMethod.Post, "/api/v1/webhooks/subscriptions", json);
        Assert.Equal(HttpStatusCode.Created, status);
        return body.GetProperty("data").GetProperty("id").GetInt32();
    }

    // ── Assinaturas ──────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Inclusao_responde_201_fora_do_envelope_com_o_segredo_cifrado_no_formato_do_Node()
    {
        var (status, body) = await SendAsync(Admin(), HttpMethod.Post, "/api/v1/webhooks/subscriptions", NovaAssinatura);
        Assert.Equal(HttpStatusCode.Created, status);
        Assert.Equal(["success", "data"], body.Keys()); // res.status(201).json({ success: true, data: sub })
        var data = body.GetProperty("data");
        Assert.Equal(["id", "business_unit_id", "name", "description", "event_type", "status_filter", "filter_json", "target_url", "http_method", "headers_json",
            "signature_algorithm", "is_active", "timeout_ms", "max_retries", "retry_strategy_json", "created_by", "updated_by", "created_at", "updated_at",
            "deleted_at", "secret_masked"], data.Keys());
        Assert.Equal((_s.Bu1, "POST", "HMAC-SHA256", 1, 5000, 5, "****", _s.Admin, _s.Admin), (data.GetProperty("business_unit_id").GetInt32(),
            data.GetProperty("http_method").GetString(), data.GetProperty("signature_algorithm").GetString(), data.GetProperty("is_active").GetInt32(),
            data.GetProperty("timeout_ms").GetInt32(), data.GetProperty("max_retries").GetInt32(), data.GetProperty("secret_masked").GetString(),
            data.GetProperty("created_by").GetInt32(), data.GetProperty("updated_by").GetInt32()));
        // Campos JSON pelo JSON.stringify (compacto), devolvidos como o texto gravado.
        Assert.Equal(("""{"projetoId":[1,2]}""", """{"Authorization":"Bearer abc","X-Origem":"bi"}""", JsonValueKind.Null),
            (data.GetProperty("filter_json").GetString(), data.GetProperty("headers_json").GetString(), data.GetProperty("retry_strategy_json").ValueKind));
        Assert.Equal("2026-11-30T13:00:00.000Z", data.GetProperty("created_at").GetString());
        Assert.DoesNotContain("segredo-do-webhook", body.GetRawText());

        // Segredo: AES-256-GCM "iv:tag:cifra" (hex) com a WEBHOOK_ENCRYPTION_KEY — o Node decifra com a mesma chave.
        var stored = await factory.WithDbAsync(db => db.WebhookSubscriptions.SingleAsync(Ct));
        Assert.True(WebhookSecretCrypto.IsValidFormat(stored.SecretEncrypted));
        var crypto = new WebhookSecretCrypto(Options.Create(new WebhookCryptoOptions { EncryptionKey = ApiFactory.WebhookTestKey }));
        Assert.Equal("segredo-do-webhook", crypto.Decrypt(stored.SecretEncrypted));
    }

    [Fact]
    public async Task Listagem_detalhe_alteracao_ativacao_e_exclusao_na_BU_ativa()
    {
        var primeira = await CreateAsync();
        factory.Time.Set(new DateTimeOffset(2026, 11, 30, 11, 0, 0, TimeSpan.FromHours(-3)));
        var segunda = await CreateAsync("""{"name":"Outro","eventType":"ativo.alterado","targetUrl":"https://hooks.cliente.com.br/b","secret":"s","isActive":false}""");
        var outraBu = await CreateAsync("""{"name":"Da BU 2","eventType":"ciclo.encerrado","targetUrl":"https://hooks.cliente.com.br/c","secret":"s"}""", _s.Bu2);

        // Lista: mais recentes primeiro, só a BU ativa; { data, total, page, pageSize }; mensagem "Success".
        var (status, body) = await SendAsync(Admin(), HttpMethod.Get, "/api/v1/webhooks/subscriptions");
        Assert.Equal(HttpStatusCode.OK, status);
        var pagina = body.AssertSuccess("Success");
        Assert.Equal(["data", "total", "page", "pageSize"], pagina.Keys());
        Assert.Equal([segunda, primeira], pagina.GetProperty("data").EnumerateArray().Select(e => e.GetProperty("id").GetInt32()));
        Assert.Equal((2, 1, 20), (pagina.GetProperty("total").GetInt32(), pagina.GetProperty("page").GetInt32(), pagina.GetProperty("pageSize").GetInt32()));
        async Task<int[]> Ids(string query) => (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/webhooks/subscriptions?{query}")).Body.GetProperty("data")
            .GetProperty("data").EnumerateArray().Select(e => e.GetProperty("id").GetInt32()).ToArray();
        Assert.Equal([primeira], await Ids("isActive=true"));
        Assert.Equal([segunda], await Ids("isActive=1")); // só "true" é verdadeiro
        Assert.Equal([segunda], await Ids("eventType=ativo"));
        Assert.Equal([primeira], await Ids("pageSize=1&page=2"));
        var limites = (await SendAsync(Admin(), HttpMethod.Get, "/api/v1/webhooks/subscriptions?page=-3&pageSize=500")).Body.GetProperty("data");
        Assert.Equal((1, 100), (limites.GetProperty("page").GetInt32(), limites.GetProperty("pageSize").GetInt32()));

        // Detalhe; outra BU, inexistente e id inválido como o Node (sendError: código BAD_REQUEST também no 404).
        Assert.Equal(primeira, (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/webhooks/subscriptions/{primeira}")).Body.AssertSuccess("Success")
            .GetProperty("id").GetInt32());
        foreach (var id in new[] { outraBu.ToString(System.Globalization.CultureInfo.InvariantCulture), "999999", "-1" })
            (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/webhooks/subscriptions/{id}")).Body.AssertError("BAD_REQUEST", "Subscription não encontrada.");
        (await SendAsync(Admin(), HttpMethod.Get, "/api/v1/webhooks/subscriptions/abc")).Body.AssertError("BAD_REQUEST", "ID inválido.");
        Assert.Equal(primeira, (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/webhooks/subscriptions/{primeira}abc")).Body.GetProperty("data")
            .GetProperty("id").GetInt32()); // parseInt("12abc") = 12

        // Alteração: só os campos enviados; segredo vazio não troca; JSON falso = null.
        var antes = await factory.WithDbAsync(db => db.WebhookSubscriptions.AsNoTracking().SingleAsync(s => s.Id == primeira, Ct));
        (status, body) = await SendAsync(factory.ClientFor(_s.Felipe, "felipe.teste", _s.Bu1), HttpMethod.Put, $"/api/v1/webhooks/subscriptions/{primeira}",
            """{"name":"ERP novo","secret":"  ","filterJson":null,"maxRetries":"3","httpMethod":"PUT"}""");
        Assert.Equal(HttpStatusCode.OK, status);
        var alterada = body.AssertSuccess("Success");
        Assert.Equal(("ERP novo", JsonValueKind.Null, 3, "PUT", "Ciclos encerrados", _s.Felipe), (alterada.GetProperty("name").GetString(),
            alterada.GetProperty("filter_json").ValueKind, alterada.GetProperty("max_retries").GetInt32(), alterada.GetProperty("http_method").GetString(),
            alterada.GetProperty("description").GetString(), alterada.GetProperty("updated_by").GetInt32()));
        var depois = await factory.WithDbAsync(db => db.WebhookSubscriptions.AsNoTracking().SingleAsync(s => s.Id == primeira, Ct));
        Assert.Equal(antes.SecretEncrypted, depois.SecretEncrypted);
        await SendAsync(Admin(), HttpMethod.Put, $"/api/v1/webhooks/subscriptions/{primeira}", """{"secret":"novo-segredo"}""");
        Assert.NotEqual(antes.SecretEncrypted, (await factory.WithDbAsync(db => db.WebhookSubscriptions.AsNoTracking().SingleAsync(s => s.Id == primeira, Ct))).SecretEncrypted);

        // null numa coluna obrigatória (fora name/targetUrl): o banco recusa no Node — 500 com a mensagem genérica e INTERNAL_ERROR (Node de 30/11).
        (status, body) = await SendAsync(Admin(), HttpMethod.Put, $"/api/v1/webhooks/subscriptions/{primeira}", """{"httpMethod":null}""");
        Assert.Equal(HttpStatusCode.InternalServerError, status);
        body.AssertError("INTERNAL_ERROR", "Erro interno no servidor. Tente novamente.");
        (status, body) = await SendAsync(Admin(), HttpMethod.Put, $"/api/v1/webhooks/subscriptions/{primeira}", """{"targetUrl":"ftp://x"}""");
        Assert.Equal(HttpStatusCode.BadRequest, status);
        AssertField(body, "targetUrl", "URL de destino deve usar protocolo http:// ou https://");
        (await SendAsync(Admin(), HttpMethod.Put, $"/api/v1/webhooks/subscriptions/{outraBu}", """{"name":"x"}""")).Body
            .AssertError("BAD_REQUEST", "Subscription não encontrada.");

        // Ativa/inativa e exclusão lógica.
        var toggle = (await SendAsync(Admin(), HttpMethod.Patch, $"/api/v1/webhooks/subscriptions/{segunda}/toggle")).Body.AssertSuccess("Success");
        Assert.Equal(1, toggle.GetProperty("is_active").GetInt32());
        (status, body) = await SendAsync(Admin(), HttpMethod.Delete, $"/api/v1/webhooks/subscriptions/{segunda}");
        Assert.Equal("""{"deleted":true}""", body.AssertSuccess("Success").GetRawText());
        var excluida = await factory.WithDbAsync(db => db.WebhookSubscriptions.IgnoreQueryFilters().SingleAsync(s => s.Id == segunda, Ct));
        Assert.Equal((false, new DateTime(2026, 11, 30, 11, 0, 0), _s.Admin), (excluida.IsActive, excluida.DeletedAt, excluida.UpdatedBy!.Value));
        (await SendAsync(Admin(), HttpMethod.Delete, $"/api/v1/webhooks/subscriptions/{segunda}")).Body.AssertError("BAD_REQUEST", "Subscription não encontrada.");
        (await SendAsync(Admin(), HttpMethod.Patch, $"/api/v1/webhooks/subscriptions/{segunda}/toggle")).Body.AssertError("BAD_REQUEST", "Subscription não encontrada.");
    }

    [Fact]
    public async Task Inclusao_valida_como_o_Node_e_protege_o_destino()
    {
        foreach (var (json, message) in new[]
                 {
                     ("{}", "name é obrigatório."),
                     ("""{"name":"   "}""", "name é obrigatório."),
                     ("""{"name":5}""", "name é obrigatório."),
                     ("""{"name":"A","eventType":5}""", "eventType é obrigatório."),
                     ("""{"name":"A","eventType":"x"}""", "targetUrl é obrigatório."),
                     ("""{"name":"A","eventType":"x","targetUrl":"https://h"}""", "secret é obrigatório."),
                     ("""{"name":"A","eventType":"x","targetUrl":"https://h","secret":"  "}""", "secret é obrigatório."),
                     ("[]", "name é obrigatório."),
                 })
        {
            var (status, body) = await SendAsync(Admin(), HttpMethod.Post, "/api/v1/webhooks/subscriptions", json);
            Assert.Equal(HttpStatusCode.BadRequest, status);
            body.AssertError("BAD_REQUEST", message);
        }

        // Destino recusado (WebhookTargetError do Node de 30/11): sempre 400 VALIDATION_ERROR no campo targetUrl — antes o status saía do texto e o
        // bloqueio de link-local respondia 500.
        async Task Recusa(string url, string message)
        {
            var (status, body) = await SendAsync(Admin(), HttpMethod.Post, "/api/v1/webhooks/subscriptions",
                JsonSerializer.Serialize(new { name = "A", eventType = "ciclo.encerrado", targetUrl = url, secret = "s" }));
            Assert.Equal(HttpStatusCode.BadRequest, status);
            AssertField(body, "targetUrl", message);
        }
        await Recusa("hooks.cliente.com.br/sem-esquema", "URL de destino inválida. Informe uma URL completa.");
        await Recusa("   ", "URL de destino inválida. Informe uma URL completa."); // passa no controller (texto verdadeiro); o new URL recusa
        await Recusa("ftp://hooks.cliente.com.br", "URL de destino deve usar protocolo http:// ou https://");
        await Recusa("http://169.254.169.254/latest/meta-data", "URL de destino aponta para um endereço de rede não permitido (link-local/metadata/multicast).");
        await Recusa("http://[::ffff:a9fe:a9fe]/x", "URL de destino aponta para um endereço de rede não permitido (link-local/metadata/multicast).");
        factory.Hosts.Set("metadata.interno", "169.254.169.254");
        await Recusa("http://metadata.interno/x",
            "URL de destino (\"metadata.interno\") resolve para um endereço de rede não permitido (link-local/metadata/multicast).");

        // Loopback, redes privadas e CGNAT bloqueados por padrão (o Node também, desde 30/11 — a "Middleware Local" em localhost:3002 precisa de
        // WEBHOOK_ALLOW_PRIVATE_TARGETS=true em dev/homologação ou da rede em WEBHOOK_ALLOWED_TARGET_NETWORKS).
        await Recusa("http://10.0.0.5:8080/hook", "URL de destino aponta para um endereço de rede interno não permitido (loopback/rede privada).");
        factory.Hosts.Set("localhost", "127.0.0.1", "::1");
        await Recusa("http://localhost:3002/hook",
            "URL de destino (\"localhost\") resolve para um endereço de rede interno não permitido (loopback/rede privada).");

        // Nome que não resolve passa (erro de rede, não SSRF — como o Node).
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(Admin(), HttpMethod.Post, "/api/v1/webhooks/subscriptions",
            """{"name":"A","eventType":"x","targetUrl":"https://nao-resolve.exemplo","secret":"s"}""")).Status);

        // Tipo errado nos campos opcionais (convenção do ADR-012): 400 INVALID_JSON, nada gravado.
        var (s1, b1) = await SendAsync(Admin(), HttpMethod.Post, "/api/v1/webhooks/subscriptions",
            """{"name":"A","eventType":"x","targetUrl":"https://hooks.cliente.com.br","secret":"s","timeoutMs":"abc"}""");
        Assert.Equal(HttpStatusCode.BadRequest, s1);
        b1.AssertError("INVALID_JSON", "Payload JSON inválido.");

        // Campos JSON (toStoredJson do Node de 30/11): texto que não é JSON, ou JSON que não é objeto = 400 no campo, nada gravado.
        foreach (var (campo, valor, message) in new[]
                 {
                     ("filterJson", "\"{x\"", "JSON inválido."),
                     ("headersJson", "5", "Informe um objeto JSON."),
                     ("retryStrategyJson", "\"5\"", "Informe um objeto JSON."),
                     ("filterJson", "false", "Informe um objeto JSON."),
                 })
        {
            var (s2, b2) = await SendAsync(Admin(), HttpMethod.Post, "/api/v1/webhooks/subscriptions",
                $$"""{"name":"A","eventType":"x","targetUrl":"https://hooks.cliente.com.br","secret":"s","{{campo}}":{{valor}}}""");
            Assert.Equal(HttpStatusCode.BadRequest, s2);
            AssertField(b2, campo, message);
        }
        Assert.Equal(1, await factory.WithDbAsync(db => db.WebhookSubscriptions.IgnoreQueryFilters().CountAsync(Ct)));
    }

    [Fact]
    public async Task Campos_JSON_da_tela_sao_gravados_uma_vez_so()
    {
        // Item 17 (Node de 30/11): a tela manda texto JSON; antes era gravado com mais uma camada de aspas (texto dentro de texto).
        var id = await CreateAsync("""
            {"name":"Tela","eventType":"ciclo.encerrado","targetUrl":"https://hooks.cliente.com.br/bi","secret":"s",
             "filterJson":"{\"projetoId\": [1, 2]}","headersJson":"  {\"X-Token\":\"abc\"}  ","retryStrategyJson":"null"}
            """);
        var gravada = await factory.WithDbAsync(db => db.WebhookSubscriptions.AsNoTracking().SingleAsync(s => s.Id == id, Ct));
        Assert.Equal(("""{"projetoId":[1,2]}""", """{"X-Token":"abc"}""", (string?)null), (gravada.FilterJson, gravada.HeadersJson, gravada.RetryStrategyJson));

        // Alteração: o mesmo; vazio/espaços/"null" = null.
        var (status, body) = await SendAsync(Admin(), HttpMethod.Put, $"/api/v1/webhooks/subscriptions/{id}",
            """{"retryStrategyJson":"{\"delays\":[0,1000]}","headersJson":"   ","filterJson":{"tipo":"A"}}""");
        Assert.Equal(HttpStatusCode.OK, status);
        var alterada = body.AssertSuccess("Success");
        Assert.Equal(("""{"delays":[0,1000]}""", JsonValueKind.Null, """{"tipo":"A"}"""), (alterada.GetProperty("retry_strategy_json").GetString(),
            alterada.GetProperty("headers_json").ValueKind, alterada.GetProperty("filter_json").GetString()));
        (status, body) = await SendAsync(Admin(), HttpMethod.Put, $"/api/v1/webhooks/subscriptions/{id}", """{"headersJson":"[1"}""");
        Assert.Equal(HttpStatusCode.BadRequest, status);
        AssertField(body, "headersJson", "JSON inválido.");
    }

    [Fact]
    public async Task Alteracao_com_targetUrl_vazio_ou_nao_texto_e_name_nulo_responde_400_no_campo()
    {
        // Item 11 (Node de 30/11): antes targetUrl "" era gravado sem conferir (cada entrega falhava depois) e name null virava erro do banco (500).
        var id = await CreateAsync();
        foreach (var valor in new[] { "\"\"", "\"   \"", "null", "123" })
        {
            var (status, body) = await SendAsync(Admin(), HttpMethod.Put, $"/api/v1/webhooks/subscriptions/{id}", $$"""{"targetUrl":{{valor}}}""");
            Assert.Equal(HttpStatusCode.BadRequest, status);
            AssertField(body, "targetUrl", "targetUrl é obrigatório.");
        }
        foreach (var valor in new[] { "null", "\"  \"", "5" })
        {
            var (status, body) = await SendAsync(Admin(), HttpMethod.Put, $"/api/v1/webhooks/subscriptions/{id}", $$"""{"name":{{valor}},"description":"x"}""");
            Assert.Equal(HttpStatusCode.BadRequest, status);
            AssertField(body, "name", "name é obrigatório.");
        }
        var intacta = await factory.WithDbAsync(db => db.WebhookSubscriptions.AsNoTracking().SingleAsync(s => s.Id == id, Ct));
        Assert.Equal(("ERP do cliente", "https://hooks.cliente.com.br/bi", "Ciclos encerrados"), (intacta.Name, intacta.TargetUrl, intacta.Description));

        // Sem targetUrl no corpo, a URL gravada não é conferida nem trocada (mesmo que hoje fosse recusada).
        await factory.WithDbAsync(async db =>
        {
            (await db.WebhookSubscriptions.SingleAsync(s => s.Id == id, Ct)).TargetUrl = "http://10.0.0.9/hook";
            return await db.SaveChangesAsync(Ct);
        });
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(Admin(), HttpMethod.Put, $"/api/v1/webhooks/subscriptions/{id}", """{"description":"nova"}""")).Status);
        Assert.Equal("http://10.0.0.9/hook", (await factory.WithDbAsync(db => db.WebhookSubscriptions.AsNoTracking().SingleAsync(s => s.Id == id, Ct))).TargetUrl);
    }

    // ── Entregas ─────────────────────────────────────────────────────────────────────────────────────────────────────

    private async Task<(int Falha, int Pendente, int Entregue, int OutraBu)> SeedDeliveriesAsync()
    {
        var assinatura = await CreateAsync();
        return await factory.WithDbAsync(async db =>
        {
            WebhookDelivery Entrega(int bu, string status, string evento, DateTime criada, string correlacao) => new()
            {
                SubscriptionId = assinatura, BusinessUnitId = bu, DomainEventId = 1, EventId = Guid.NewGuid().ToString(), EventType = evento,
                PayloadJson = """{"eventId":"x","data":{}}""", Status = status, AttemptsCount = 2, CorrelationId = correlacao,
                IdempotencyKey = Guid.NewGuid().ToString(), CreatedAt = criada, UpdatedAt = criada,
                NextRetryAt = status == "FAILED" ? new DateTime(2026, 11, 30, 12, 0, 0) : null, LastError = status == "FAILED" ? "HTTP 400" : null,
            };
            var falha = Entrega(_s.Bu1, "FAILED", "ciclo.encerrado", new DateTime(2026, 11, 28, 9, 0, 0), "corr-a");
            var pendente = Entrega(_s.Bu1, "PENDING", "ciclo.encerrado", new DateTime(2026, 11, 29, 9, 0, 0), "corr-b");
            var entregue = Entrega(_s.Bu1, "DELIVERED", "ativo.alterado", new DateTime(2026, 11, 30, 9, 0, 0), "corr-a");
            var outraBu = Entrega(_s.Bu2, "FAILED", "ciclo.encerrado", new DateTime(2026, 11, 30, 9, 30, 0), "corr-a");
            db.WebhookDeliveries.AddRange(falha, pendente, entregue, outraBu);
            await db.SaveChangesAsync(Ct);
            db.WebhookDeliveryAttempts.AddRange(
                new WebhookDeliveryAttempt { DeliveryId = falha.Id, AttemptNumber = 2, RequestUrl = "https://hooks.cliente.com.br/bi", ResponseStatus = 400,
                    RequestHeadersMasked = "{}", ResponseHeadersMasked = "{}", DurationMs = 15, CreatedAt = new DateTime(2026, 11, 28, 9, 2, 0) },
                new WebhookDeliveryAttempt { DeliveryId = falha.Id, AttemptNumber = 1, RequestUrl = "https://hooks.cliente.com.br/bi", ErrorMessage = "fetch failed",
                    RequestHeadersMasked = "{}", ResponseHeadersMasked = "{}", DurationMs = 0, CreatedAt = new DateTime(2026, 11, 28, 9, 1, 0) });
            await db.SaveChangesAsync(Ct);
            return (falha.Id, pendente.Id, entregue.Id, outraBu.Id);
        });
    }

    [Fact]
    public async Task Entregas_busca_unica_no_tipo_no_ID_do_evento_e_no_nome_da_assinatura()
    {
        var erp = await CreateAsync(); // "ERP do cliente"
        var painel = await CreateAsync("""{"name":"Painel Norte","eventType":"ativo.alterado","targetUrl":"https://hooks.cliente.com.br/b","secret":"s"}""");
        var (a, b, c) = await factory.WithDbAsync(async db =>
        {
            WebhookDelivery Entrega(int assinatura, string evento, string eventId, DateTime criada) => new()
            {
                SubscriptionId = assinatura, BusinessUnitId = _s.Bu1, DomainEventId = 1, EventId = eventId, EventType = evento,
                PayloadJson = """{"eventId":"x","data":{}}""", Status = "PENDING", AttemptsCount = 0, IdempotencyKey = Guid.NewGuid().ToString(),
                CreatedAt = criada, UpdatedAt = criada,
            };
            var x = Entrega(erp, "ciclo.encerrado", "3f2a9c10-1111-4bbb-8ccc-000000000001", new DateTime(2026, 11, 28, 9, 0, 0));
            var y = Entrega(erp, "ciclo.criado", "7d41e2b0-2222-4bbb-8ccc-000000000002", new DateTime(2026, 11, 29, 9, 0, 0));
            var z = Entrega(painel, "ativo.alterado", "c0ffee00-3333-4bbb-8ccc-000000000003", new DateTime(2026, 11, 30, 9, 0, 0));
            db.WebhookDeliveries.AddRange(x, y, z);
            await db.SaveChangesAsync(Ct);
            return (x.Id, y.Id, z.Id);
        });

        async Task<int[]> Ids(string query) => (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/webhooks/deliveries?{query}")).Body.GetProperty("data")
            .GetProperty("data").EnumerateArray().Select(e => e.GetProperty("id").GetInt32()).ToArray();
        Assert.Equal([b], await Ids("search=criado"));                // tipo do evento
        Assert.Equal([a], await Ids("search=3f2a9c"));                // parte do ID do evento
        Assert.Equal([c], await Ids("search=C0FFEE00-3333"));         // ID do evento sem diferenciar caixa
        Assert.Equal([c], await Ids("search=painel%20norte"));        // nome da assinatura
        Assert.Equal([b, a], await Ids("search=erp%20do"));
        Assert.Equal([a], await Ids("search=erp&eventType=encerrado")); // junto com o filtro antigo
        Assert.Empty(await Ids("search=nada-casa"));
        Assert.Equal([c, b, a], await Ids("search=%20"));             // vazia = sem filtro
        Assert.Equal(1, (await SendAsync(Admin(), HttpMethod.Get, "/api/v1/webhooks/deliveries?search=criado")).Body.GetProperty("data")
            .GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Entregas_lista_filtros_detalhe_reprocessar_e_cancelar()
    {
        var (falha, pendente, entregue, outraBu) = await SeedDeliveriesAsync();

        var pagina = (await SendAsync(Admin(), HttpMethod.Get, "/api/v1/webhooks/deliveries")).Body.AssertSuccess("Success");
        Assert.Equal(3, pagina.GetProperty("total").GetInt32());
        var itens = pagina.GetProperty("data");
        Assert.Equal([entregue, pendente, falha], itens.EnumerateArray().Select(e => e.GetProperty("id").GetInt32()));
        Assert.Equal(["id", "subscription_id", "business_unit_id", "domain_event_id", "event_id", "event_type", "payload_schema_version", "status",
            "attempts_count", "next_retry_at", "last_error", "correlation_id", "idempotency_key", "dispatched_at", "created_at", "updated_at"], itens[0].Keys());

        async Task<int[]> Ids(string query) => (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/webhooks/deliveries?{query}")).Body.GetProperty("data")
            .GetProperty("data").EnumerateArray().Select(e => e.GetProperty("id").GetInt32()).ToArray();
        Assert.Equal([falha], await Ids("status=FAILED"));
        Assert.Equal([entregue], await Ids("eventType=ativo"));
        Assert.Equal([entregue, falha], await Ids("correlationId=corr-a"));
        Assert.Equal([entregue, pendente, falha], await Ids("subscriptionId=abc")); // parseInt NaN = sem filtro
        Assert.Empty(await Ids("subscriptionId=999"));
        // new Date("2026-11-29") = meia-noite UTC = 28/11 21:00 em São Paulo; data com fuso = o instante.
        Assert.Equal([entregue, pendente], await Ids("createdAtFrom=2026-11-29"));
        Assert.Equal([falha], await Ids("createdAtTo=2026-11-28T12:30:00Z"));
        Assert.Empty(await Ids("createdAtFrom=nao-e-data")); // Invalid Date: o MySQL não casa nenhuma linha

        // Detalhe: todas as colunas (com payload_json) e as tentativas na ordem de gravação (id — Node de 30/11; a numeração recomeça depois do
        // reprocessamento).
        var detalhe = (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/webhooks/deliveries/{falha}")).Body.AssertSuccess("Success");
        Assert.Equal(["id", "subscription_id", "business_unit_id", "domain_event_id", "event_id", "event_type", "payload_json", "payload_schema_version",
            "status", "attempts_count", "next_retry_at", "last_error", "correlation_id", "idempotency_key", "dispatched_at", "created_at", "updated_at",
            "attempts"], detalhe.Keys());
        var tentativas = detalhe.GetProperty("attempts");
        Assert.Equal([2, 1], tentativas.EnumerateArray().Select(t => t.GetProperty("attempt_number").GetInt32())); // gravadas nesta ordem
        Assert.Equal(["id", "delivery_id", "attempt_number", "request_url", "request_headers_masked", "response_status", "response_headers_masked",
            "response_body_truncated", "duration_ms", "retry_after_ms", "error_message", "created_at"], tentativas[0].Keys());
        (await SendAsync(Admin(), HttpMethod.Get, $"/api/v1/webhooks/deliveries/{outraBu}")).Body.AssertError("BAD_REQUEST", "Delivery não encontrada.");
        (await SendAsync(Admin(), HttpMethod.Get, "/api/v1/webhooks/deliveries/x")).Body.AssertError("BAD_REQUEST", "ID inválido.");

        // Reprocessar: FAILED/DEAD_LETTER → PENDING, sem próxima tentativa nem erro e com a contagem zerada (item 10, Node de 30/11: ganha de novo
        // todas as max_retries).
        Assert.Equal("""{"queued":true}""", (await SendAsync(Admin(), HttpMethod.Post, $"/api/v1/webhooks/deliveries/{falha}/retry")).Body.AssertSuccess("Success").GetRawText());
        var reprocessada = await factory.WithDbAsync(db => db.WebhookDeliveries.SingleAsync(d => d.Id == falha, Ct));
        Assert.Equal(("PENDING", (DateTime?)null, (string?)null, 0), (reprocessada.Status, reprocessada.NextRetryAt, reprocessada.LastError, reprocessada.AttemptsCount));
        foreach (var id in new[] { falha, entregue, outraBu })
            (await SendAsync(Admin(), HttpMethod.Post, $"/api/v1/webhooks/deliveries/{id}/retry")).Body
                .AssertError("BAD_REQUEST", "Delivery não encontrada ou não está em status FAILED/DEAD_LETTER.");

        // Cancelar: PENDING/RETRY_SCHEDULED → CANCELED.
        Assert.Equal("""{"canceled":true}""", (await SendAsync(Admin(), HttpMethod.Post, $"/api/v1/webhooks/deliveries/{pendente}/cancel")).Body.AssertSuccess("Success").GetRawText());
        Assert.Equal("CANCELED", (await factory.WithDbAsync(db => db.WebhookDeliveries.SingleAsync(d => d.Id == pendente, Ct))).Status);
        foreach (var id in new[] { pendente, entregue, outraBu })
            (await SendAsync(Admin(), HttpMethod.Post, $"/api/v1/webhooks/deliveries/{id}/cancel")).Body
                .AssertError("BAD_REQUEST", "Delivery não encontrada ou não está em status PENDING/RETRY_SCHEDULED.");
    }

    // ── Saúde, catálogo e permissões ─────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Saude_conta_por_situacao_e_le_o_batimento_do_Worker()
    {
        await SeedDeliveriesAsync();
        var saude = (await SendAsync(Admin(), HttpMethod.Get, "/api/v1/webhooks/health")).Body.AssertSuccess("Success");
        Assert.Equal("""{"worker_enabled":false,"worker_running":false,"deliveries":{"DELIVERED":1,"FAILED":1,"PENDING":1}}""", saude.GetRawText());

        // Worker .NET com batimento recente (o despachante roda fora da Api): em execução — e, portanto, habilitado.
        await factory.WithDbAsync(async db =>
        {
            db.SystemConfigs.Add(new SystemConfig { ConfigKey = WebhookWorkerSettings.HeartbeatKey, ConfigValue = "2026-11-30T12:59:10.000Z" });
            return await db.SaveChangesAsync(Ct);
        });
        saude = (await SendAsync(Admin(), HttpMethod.Get, "/api/v1/webhooks/health")).Body.AssertSuccess("Success");
        Assert.Equal((true, true), (saude.GetProperty("worker_enabled").GetBoolean(), saude.GetProperty("worker_running").GetBoolean()));
        factory.Time.Set(new DateTimeOffset(2026, 11, 30, 10, 5, 0, TimeSpan.FromHours(-3))); // 5 min sem batimento
        saude = (await SendAsync(Admin(), HttpMethod.Get, "/api/v1/webhooks/health")).Body.AssertSuccess("Success");
        Assert.False(saude.GetProperty("worker_running").GetBoolean());
    }

    [Fact]
    public async Task Catalogo_de_eventos_ordenado_e_permissoes_do_modulo()
    {
        var catalogo = (await SendAsync(Admin(), HttpMethod.Get, "/api/v1/webhooks/event-catalog")).Body.AssertSuccess("Success");
        Assert.Equal(Techub.BaseInstalada.Application.Eventos.DomainEventCatalog.Entries.Count, catalogo.GetArrayLength());
        Assert.Equal(["eventType", "description", "aggregateType"], catalogo[0].Keys());
        var tipos = catalogo.EnumerateArray().Select(e => e.GetProperty("eventType").GetString()!).ToList();
        Assert.Equal(tipos.Order(StringComparer.Ordinal), tipos); // para os tipos atuais, localeCompare = ordem por código

        // Operador sem webhook_events: 403; com leitura: lê, mas não inclui.
        var ana = factory.ClientFor(_s.Ana, "ana", _s.Bu1);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(ana, HttpMethod.Get, "/api/v1/webhooks/subscriptions")).Status);
        await factory.GrantAsync("Operador", false, true, false, false, "webhook_events");
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(ana, HttpMethod.Get, "/api/v1/webhooks/health")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(ana, HttpMethod.Post, "/api/v1/webhooks/subscriptions", NovaAssinatura)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(ana, HttpMethod.Post, "/api/v1/webhooks/deliveries/1/retry")).Status);
        // Sem BU ativa: recusado pela autorização operacional; sem token: 401.
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(factory.ClientFor(_s.Admin, "admin"), HttpMethod.Get, "/api/v1/webhooks/health")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/v1/webhooks/health", Ct)).StatusCode);
    }
}
