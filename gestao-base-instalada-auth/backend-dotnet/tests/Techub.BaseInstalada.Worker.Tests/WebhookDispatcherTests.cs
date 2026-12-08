using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Techub.BaseInstalada.Application.Webhooks;
using Techub.BaseInstalada.Data;
using Techub.BaseInstalada.Data.Repositories;
using Techub.BaseInstalada.Domain.Eventos;
using Techub.BaseInstalada.Domain.Webhooks;
using Techub.Core.Application.Abstractions;
using Techub.Core.Data;

namespace Techub.BaseInstalada.Worker.Tests;

/// <summary>Hora dos testes: um instante fixo (avança à mão).</summary>
public sealed class TestTime(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;

    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>HTTP de mentira: grava cada envio e responde o que o teste programar (nenhuma chamada real).</summary>
public sealed class StubHttp : HttpMessageHandler
{
    public List<(HttpRequestMessage Request, string Body)> Sent { get; } = [];

    public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Respond { get; set; } =
        (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Accepted));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (Sent) Sent.Add((request, request.Content is null ? "" : request.Content.ReadAsStringAsync(cancellationToken).Result));
        return await Respond(request, cancellationToken);
    }
}

/// <summary>DNS de mentira (nome desconhecido = falha de resolução).</summary>
public sealed class StubDns : IHostAddressResolver
{
    public Dictionary<string, string[]> Hosts { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Task<IReadOnlyList<IPAddress>> ResolveAsync(string host, CancellationToken cancellationToken = default) =>
        Hosts.TryGetValue(host, out var addresses)
            ? Task.FromResult<IReadOnlyList<IPAddress>>(addresses.Select(IPAddress.Parse).ToList())
            : throw new System.Net.Sockets.SocketException(11001);
}

/// <summary>
/// Despachante de webhooks (etapa 9b) sobre o EF InMemory com o <see cref="WebhookDispatchStore"/> real, o <see cref="WebhookHttpClient"/> com um
/// <see cref="HttpMessageHandler"/> dublê e o relógio fixo: as fases A e B do <c>WebhookDispatcherWorker</c> do Node, a reserva atômica, os desfechos
/// e o batimento do Worker.
/// </summary>
public sealed class WebhookDispatcherTests : IAsyncDisposable
{
    public const string Key = "000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f";
    private static readonly DateTime Agora = new(2026, 11, 30, 10, 0, 0); // São Paulo

    private readonly ServiceProvider _services;
    private readonly TestTime _time = new(new DateTimeOffset(2026, 11, 30, 10, 0, 0, TimeSpan.FromHours(-3)));
    private readonly StubHttp _http = new();
    private readonly StubDns _dns = new();

    public WebhookDispatcherTests()
    {
        _dns.Hosts["hooks.cliente.com.br"] = ["200.10.20.30"];
        var database = $"worker-tests-{Guid.NewGuid():N}";
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(_time);
        services.AddSingleton<IClock>(new SystemClock(_time));
        services.AddScoped<BusinessUnitContext>();
        services.AddScoped<ICurrentBusinessUnit>(sp => sp.GetRequiredService<BusinessUnitContext>());
        services.AddTechubDataInterceptors();
        services.AddDbContext<BaseInstaladaDbContext>((sp, o) => o.UseInMemoryDatabase(database).AddInterceptors(sp.TechubInterceptors()));
        services.AddScoped<IWebhookDispatchStore, WebhookDispatchStore>();
        services.AddSingleton<IHostAddressResolver>(_dns);
        services.Configure<WebhookTargetPolicy>(_ => { });
        services.AddSingleton<WebhookTargetGuard>();
        services.Configure<WebhookCryptoOptions>(o => o.EncryptionKey = Key);
        services.AddSingleton<WebhookSecretCrypto>();
        services.AddSingleton(new WebhookHttpClient(new HttpClient(_http), _time));
        services.AddSingleton<WebhookEventFailureTracker>();
        services.AddScoped<WebhookDispatcher>();
        services.Configure<WebhookWorkerSettings>(o =>
        {
            o.Enabled = true;
            o.BatchSize = 20;
        });
        _services = services.BuildServiceProvider();
    }

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private AsyncServiceScope System()
    {
        var scope = _services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<BusinessUnitContext>().RunAsSystemProcess();
        return scope;
    }

    private async Task<T> WithDbAsync<T>(Func<BaseInstaladaDbContext, Task<T>> action)
    {
        await using var scope = System();
        return await action(scope.ServiceProvider.GetRequiredService<BaseInstaladaDbContext>());
    }

    private async Task<(int Processed, int Dispatched)> CycleAsync(CancellationToken? cancellationToken = null)
    {
        await using var scope = System();
        return await scope.ServiceProvider.GetRequiredService<WebhookDispatcher>().RunCycleAsync(20, WebhookWorkerSettings.DefaultInFlightTimeoutMs,
            cancellationToken ?? Ct);
    }

    private static string Encrypt(string secret, string key = Key) =>
        new WebhookSecretCrypto(Options.Create(new WebhookCryptoOptions { EncryptionKey = key })).Encrypt(secret);

    private Task<int> SubscriptionAsync(string eventType = "ciclo.encerrado", int bu = 1, bool active = true, string? statusFilter = null,
        string? filterJson = null, DateTime? deletedAt = null, string url = "https://hooks.cliente.com.br/bi", int maxRetries = 5, string? retry = null,
        string? secret = null, string? headers = null) =>
        WithDbAsync(async db =>
        {
            var s = new WebhookSubscription
            {
                BusinessUnitId = bu, Name = "Assinatura", EventType = eventType, StatusFilter = statusFilter, FilterJson = filterJson, TargetUrl = url,
                SecretEncrypted = secret ?? Encrypt("segredo-do-webhook"), IsActive = active, DeletedAt = deletedAt, MaxRetries = maxRetries,
                RetryStrategyJson = retry, HeadersJson = headers, TimeoutMs = 10_000,
            };
            db.WebhookSubscriptions.Add(s);
            await db.SaveChangesAsync(Ct);
            return s.Id;
        });

    private static string Envelope(string eventId, string data) =>
        $$"""{"eventId":"{{eventId}}","eventType":"ciclo.encerrado","occurredAt":"2026-11-30T12:00:00.000Z","data":{{data}}}""";

    private Task<int> EventAsync(string payload, int? bu = 1, string eventId = "11111111-1111-4111-8111-111111111111", string type = "ciclo.encerrado") =>
        WithDbAsync(async db =>
        {
            var e = new DomainEvent
            {
                EventId = eventId, EventType = type, AggregateType = "ciclo", AggregateId = 10, BusinessUnitId = bu, PayloadJson = payload,
                MetadataJson = "{}", OccurredAt = Agora, CorrelationId = "corr-1", SchemaVersion = "1.0",
            };
            db.DomainEvents.Add(e);
            await db.SaveChangesAsync(Ct);
            return e.Id;
        });

    private Task<int> DeliveryAsync(int subscription, string status = "PENDING", int attempts = 0, DateTime? nextRetry = null, string key = "e1_1",
        DateTime? updatedAt = null) =>
        WithDbAsync(async db =>
        {
            var d = new WebhookDelivery
            {
                SubscriptionId = subscription, BusinessUnitId = 1, DomainEventId = 1, EventId = "e1", EventType = "ciclo.encerrado",
                PayloadJson = """{"eventId":"e1","data":{"a":1}}""", Status = status, AttemptsCount = attempts, NextRetryAt = nextRetry, IdempotencyKey = key,
                CorrelationId = "corr-9", UpdatedAt = updatedAt ?? default,
            };
            db.WebhookDeliveries.Add(d);
            await db.SaveChangesAsync(Ct);
            return d.Id;
        });

    private Task<WebhookDelivery> GetDeliveryAsync(int id) => WithDbAsync(db => db.WebhookDeliveries.AsNoTracking().SingleAsync(d => d.Id == id, Ct));

    // ── Fase A ───────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Fase_A_cria_uma_entrega_por_assinatura_que_casa_e_ignora_eventos_sem_envelope()
    {
        var casa = await SubscriptionAsync(statusFilter: "ENCERRADO, CANCELADO", filterJson: """{"projetoId":[1,2]}""");
        await SubscriptionAsync(statusFilter: "ATIVO");                       // situação não casa
        await SubscriptionAsync(filterJson: """{"projetoId":3}""");            // filter_json não casa
        await SubscriptionAsync(active: false);                               // inativa
        await SubscriptionAsync(bu: 2);                                       // outra BU
        await SubscriptionAsync(deletedAt: Agora);                            // excluída
        await SubscriptionAsync(eventType: "ativo.alterado");                 // outro tipo
        var payload = Envelope("11111111-1111-4111-8111-111111111111", """{"statusNovo":"encerrado","projetoId":1}""");
        var evento = await EventAsync(payload);
        var semBu = await EventAsync(Envelope("e2", "{}"), bu: null, eventId: "e2");
        var invalido = await EventAsync("{não é json", eventId: "e3");
        var legado = await EventAsync("""{"cicloId":10}""", eventId: "e4");
        var semAssinatura = await EventAsync(Envelope("e5", "{}"), eventId: "e5", type: "contrato.alterado");

        _time.Now = _time.Now.AddMinutes(1);
        var (processed, _) = await CycleAsync();
        Assert.Equal(5, processed);

        var entrega = Assert.Single(await WithDbAsync(db => db.WebhookDeliveries.AsNoTracking().ToListAsync(Ct)));
        Assert.Equal((casa, 1, evento, "ciclo.encerrado", payload, "1.0", "corr-1", $"11111111-1111-4111-8111-111111111111_{casa}"),
            (entrega.SubscriptionId, entrega.BusinessUnitId, entrega.DomainEventId, entrega.EventType, entrega.PayloadJson, entrega.PayloadSchemaVersion,
                entrega.CorrelationId, entrega.IdempotencyKey));
        Assert.True(entrega.Status is "PENDING" or "DELIVERED"); // a fase B do mesmo ciclo já tenta entregar

        var eventos = await WithDbAsync(db => db.DomainEvents.AsNoTracking().OrderBy(e => e.Id).ToListAsync(Ct));
        var porId = eventos.ToDictionary(e => e.Id);
        Assert.Equal(("RECORDED", Agora.AddMinutes(1), (string?)null), (porId[evento].Status, porId[evento].ProcessedAt, porId[evento].ErrorMessage));
        Assert.Equal(("IGNORED", WebhookDispatcher.IgnoredMissingBu), (porId[semBu].Status, porId[semBu].ErrorMessage));
        Assert.Equal(("IGNORED", WebhookDispatcher.IgnoredInvalidJson), (porId[invalido].Status, porId[invalido].ErrorMessage));
        Assert.Equal(("IGNORED", WebhookDispatcher.IgnoredLegacy), (porId[legado].Status, porId[legado].ErrorMessage));
        Assert.Equal(("RECORDED", Agora.AddMinutes(1)), (porId[semAssinatura].Status, porId[semAssinatura].ProcessedAt));

        // Idempotente: o mesmo evento de novo não duplica a entrega.
        await WithDbAsync(async db =>
        {
            (await db.DomainEvents.SingleAsync(e => e.Id == evento, Ct)).ProcessedAt = null;
            return await db.SaveChangesAsync(Ct);
        });
        await CycleAsync();
        Assert.Equal(1, await WithDbAsync(db => db.WebhookDeliveries.CountAsync(Ct)));
    }

    [Fact]
    public async Task Fase_A_com_filter_json_null_lista_ou_gravado_em_dobro_nao_trava_o_evento()
    {
        // Item 6 (Node de 30/11): "null" e lista = sem filtro (antes o Object.entries(null) lançava e o evento voltava a cada ciclo); o filtro
        // gravado em dobro pelas versões anteriores (texto JSON dentro de texto) é lido como o objeto.
        var nulo = await SubscriptionAsync(filterJson: "null");
        var lista = await SubscriptionAsync(filterJson: "[1,2]");
        var emDobro = await SubscriptionAsync(filterJson: JsonSerializer.Serialize("""{"a":1}"""));
        await SubscriptionAsync(filterJson: JsonSerializer.Serialize("""{"a":2}""")); // em dobro, não casa
        var evento = await EventAsync(Envelope("e1", """{"a":1}"""));
        await CycleAsync();
        var gravado = await WithDbAsync(db => db.DomainEvents.AsNoTracking().SingleAsync(e => e.Id == evento, Ct));
        Assert.Equal(("RECORDED", (DateTime?)Agora), (gravado.Status, gravado.ProcessedAt));
        Assert.Equal([nulo, lista, emDobro],
            await WithDbAsync(db => db.WebhookDeliveries.OrderBy(d => d.SubscriptionId).Select(d => d.SubscriptionId).ToListAsync(Ct)));
    }

    /// <summary>Loja que falha sempre ao procurar as assinaturas de um tipo de evento (o erro repetido da fase A).</summary>
    private sealed class FailingStore(IWebhookDispatchStore inner, string failingType) : IWebhookDispatchStore
    {
        public Task<IReadOnlyList<RecordedDomainEvent>> ListRecordedEventsAsync(int batchSize, CancellationToken cancellationToken = default) =>
            inner.ListRecordedEventsAsync(batchSize, cancellationToken);

        public Task MarkEventIgnoredAsync(int id, string reason, DateTime processedAt, CancellationToken cancellationToken = default) =>
            inner.MarkEventIgnoredAsync(id, reason, processedAt, cancellationToken);

        public Task MarkEventErrorAsync(int id, string reason, DateTime processedAt, CancellationToken cancellationToken = default) =>
            inner.MarkEventErrorAsync(id, reason, processedAt, cancellationToken);

        public Task MarkEventProcessedAsync(int id, DateTime processedAt, CancellationToken cancellationToken = default) =>
            inner.MarkEventProcessedAsync(id, processedAt, cancellationToken);

        public Task<IReadOnlyList<WebhookSubscription>> ListActiveSubscriptionsAsync(string eventType, int businessUnitId,
            CancellationToken cancellationToken = default) =>
            eventType == failingType
                ? throw new InvalidOperationException("falha permanente no evento")
                : inner.ListActiveSubscriptionsAsync(eventType, businessUnitId, cancellationToken);

        public Task<(int Id, bool Created)> CreateDeliveryIdempotentAsync(WebhookDelivery delivery, CancellationToken cancellationToken = default) =>
            inner.CreateDeliveryIdempotentAsync(delivery, cancellationToken);

        public Task<IReadOnlyList<int>> ListDueDeliveryIdsAsync(DateTime now, int batchSize, CancellationToken cancellationToken = default) =>
            inner.ListDueDeliveryIdsAsync(now, batchSize, cancellationToken);

        public Task<WebhookDelivery?> ClaimDeliveryAsync(int id, DateTime now, CancellationToken cancellationToken = default) =>
            inner.ClaimDeliveryAsync(id, now, cancellationToken);

        public Task<int> RecoverStuckInFlightAsync(DateTime cutoff, DateTime now, CancellationToken cancellationToken = default) =>
            inner.RecoverStuckInFlightAsync(cutoff, now, cancellationToken);

        public Task<WebhookSubscription?> FindSubscriptionForDispatchAsync(int id, CancellationToken cancellationToken = default) =>
            inner.FindSubscriptionForDispatchAsync(id, cancellationToken);

        public Task AddAttemptAsync(WebhookDeliveryAttempt attempt, CancellationToken cancellationToken = default) =>
            inner.AddAttemptAsync(attempt, cancellationToken);

        public Task UpdateDeliveryAsync(int id, Action<WebhookDelivery> change, CancellationToken cancellationToken = default) =>
            inner.UpdateDeliveryAsync(id, change, cancellationToken);

        public Task TouchHeartbeatAsync(string value, CancellationToken cancellationToken = default) => inner.TouchHeartbeatAsync(value, cancellationToken);

        public void DiscardChanges() => inner.DiscardChanges();

        public Task AtualizarRespostaOeAsync(string eventId, bool entregue, CancellationToken cancellationToken = default) =>
            inner.AtualizarRespostaOeAsync(eventId, entregue, cancellationToken);

        public Task AtualizarLoteEstadoAsync(string eventId, bool entregue, CancellationToken cancellationToken = default) =>
            inner.AtualizarLoteEstadoAsync(eventId, entregue, cancellationToken);
    }

    [Fact]
    public async Task Fase_A_evento_que_sempre_falha_vira_ERROR_depois_de_5_falhas_seguidas_e_os_outros_seguem()
    {
        var ruim = await EventAsync(Envelope("evt-ruim", "{}"), eventId: "evt-ruim", type: "falha.permanente");
        var bom = await EventAsync(Envelope("evt-bom", "{}"), eventId: "evt-bom", type: "contrato.alterado");
        var tracker = _services.GetRequiredService<WebhookEventFailureTracker>();

        async Task Phase()
        {
            await using var scope = System();
            var sp = scope.ServiceProvider;
            var dispatcher = new WebhookDispatcher(new FailingStore(sp.GetRequiredService<IWebhookDispatchStore>(), "falha.permanente"),
                sp.GetRequiredService<WebhookHttpClient>(), sp.GetRequiredService<WebhookTargetGuard>(), sp.GetRequiredService<WebhookSecretCrypto>(), tracker,
                sp.GetRequiredService<IClock>(), NullLogger<WebhookDispatcher>.Instance);
            await dispatcher.ProcessNewEventsAsync(20, Ct);
        }

        for (var i = 1; i < WebhookEventFailureTracker.MaxFailures; i++) await Phase();
        var eventos = await WithDbAsync(db => db.DomainEvents.AsNoTracking().ToDictionaryAsync(e => e.Id, Ct));
        Assert.Equal(("RECORDED", (DateTime?)null), (eventos[ruim].Status, eventos[ruim].ProcessedAt)); // ainda na fila
        Assert.Equal(Agora, eventos[bom].ProcessedAt); // o evento seguinte não ficou bloqueado

        await Phase(); // 5ª falha seguida
        var marcado = await WithDbAsync(db => db.DomainEvents.AsNoTracking().SingleAsync(e => e.Id == ruim, Ct));
        Assert.Equal(("ERROR", (DateTime?)Agora), (marcado.Status, marcado.ProcessedAt));
        Assert.Equal(WebhookMessages.EventoComErro(5, "falha permanente no evento"), marcado.ErrorMessage);
        Assert.StartsWith("Erro no WebhookDispatcher após 5 tentativas seguidas; evento não será reprocessado automaticamente: falha permanente",
            marcado.ErrorMessage);
        Assert.Equal(1, tracker.Next(ruim)); // contagem zerada
    }

    // ── Fase B ───────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Fase_B_entrega_com_os_cabecalhos_a_assinatura_e_registra_a_tentativa()
    {
        var assinatura = await SubscriptionAsync(headers: """{"Authorization":"Bearer abc"}""");
        var entrega = await DeliveryAsync(assinatura, key: $"e1_{assinatura}");
        _time.Now = new DateTimeOffset(2026, 11, 30, 10, 0, 1, 250, TimeSpan.FromHours(-3));

        var (_, dispatched) = await CycleAsync();
        Assert.Equal(1, dispatched);

        var (request, body) = Assert.Single(_http.Sent);
        Assert.Equal((HttpMethod.Post, "https://hooks.cliente.com.br/bi", """{"eventId":"e1","data":{"a":1}}"""), (request.Method, request.RequestUri!.ToString(), body));
        Assert.Equal(WebhookSignature.Sign(body, "segredo-do-webhook"), request.Headers.GetValues("x-bi-signature").Single());
        Assert.Equal("2026-11-30T13:00:01.250Z", request.Headers.GetValues("x-bi-timestamp").Single()); // hora do envio, em UTC
        Assert.Equal(("corr-9", $"e1_{assinatura}", "Bearer abc"), (request.Headers.GetValues("x-bi-correlation-id").Single(),
            request.Headers.GetValues("x-bi-idempotency-key").Single(), request.Headers.GetValues("Authorization").Single()));

        var gravada = await GetDeliveryAsync(entrega);
        Assert.Equal(("DELIVERED", 1, (string?)null), (gravada.Status, gravada.AttemptsCount, gravada.LastError));
        Assert.Equal(new DateTime(2026, 11, 30, 10, 0, 1, 250), gravada.DispatchedAt);
        var tentativa = Assert.Single(await WithDbAsync(db => db.WebhookDeliveryAttempts.AsNoTracking().ToListAsync(Ct)));
        Assert.Equal((entrega, 1, "https://hooks.cliente.com.br/bi", (int?)202, (string?)null), (tentativa.DeliveryId, tentativa.AttemptNumber,
            tentativa.RequestUrl, tentativa.ResponseStatus, tentativa.ErrorMessage));
        using var headers = JsonDocument.Parse(tentativa.RequestHeadersMasked!);
        Assert.Equal("***MASKED***", headers.RootElement.GetProperty("Authorization").GetString());
        Assert.Null(tentativa.ResponseBodyTruncated); // corpo vazio = null, como o Node
    }

    [Fact]
    public async Task Desfechos_como_o_Node_falha_definitiva_retentativa_letra_morta_e_200_nao_e_sucesso()
    {
        async Task<WebhookDelivery> Run(HttpStatusCode status, int attempts = 0, int maxRetries = 5, string? retryAfter = null, string? strategy = null)
        {
            _http.Respond = (_, _) =>
            {
                var response = new HttpResponseMessage(status) { Content = new StringContent("resposta") };
                if (retryAfter is not null) response.Headers.TryAddWithoutValidation("Retry-After", retryAfter);
                return Task.FromResult(response);
            };
            var assinatura = await SubscriptionAsync(maxRetries: maxRetries, retry: strategy);
            var id = await DeliveryAsync(assinatura, attempts: attempts, key: Guid.NewGuid().ToString());
            await CycleAsync();
            return await GetDeliveryAsync(id);
        }

        var falha = await Run(HttpStatusCode.BadRequest);
        Assert.Equal(("FAILED", 1, "HTTP 400"), (falha.Status, falha.AttemptsCount, falha.LastError));
        var retentativa = await Run(HttpStatusCode.InternalServerError);
        Assert.Equal(("RETRY_SCHEDULED", 1, "HTTP 500", Agora.AddMinutes(1)), (retentativa.Status, retentativa.AttemptsCount, retentativa.LastError,
            retentativa.NextRetryAt!.Value));
        var ok200 = await Run(HttpStatusCode.OK); // item 5 (Node de 30/11): qualquer 2xx é entregue (antes 200 tentava de novo até a letra morta)
        Assert.Equal(("DELIVERED", 1, (string?)null), (ok200.Status, ok200.AttemptsCount, ok200.LastError));
        Assert.Equal("DELIVERED", (await Run(HttpStatusCode.NoContent)).Status);
        var limite = await Run((HttpStatusCode)429, retryAfter: "30");
        Assert.Equal(Agora.AddSeconds(30), limite.NextRetryAt);
        var estrategia = await Run(HttpStatusCode.ServiceUnavailable, attempts: 1, strategy: """{"delays":[0,1000,7000]}""");
        Assert.Equal(Agora.AddSeconds(7), estrategia.NextRetryAt);
        var morta = await Run(HttpStatusCode.ServiceUnavailable, attempts: 4, maxRetries: 5);
        Assert.Equal(("DEAD_LETTER", 5, "HTTP 503"), (morta.Status, morta.AttemptsCount, morta.LastError));

        _http.Respond = (_, _) => throw new HttpRequestException("Connection refused");
        var assinatura = await SubscriptionAsync();
        var rede = await DeliveryAsync(assinatura, key: "rede");
        await CycleAsync();
        var semResposta = await GetDeliveryAsync(rede);
        Assert.Equal(("RETRY_SCHEDULED", "fetch failed"), (semResposta.Status, semResposta.LastError));
    }

    [Fact]
    public async Task ABI14_CA3_destino_que_responde_200_ou_409_fica_entregue_sem_reenvio()
    {
        // Bloco B10 (ABI-14): qualquer 2xx conta como entrega com sucesso; o 409 (evento já recebido pelo destino) também.
        foreach (var status in new[] { HttpStatusCode.OK, HttpStatusCode.Conflict })
        {
            var chamadas = 0;
            _http.Respond = (_, _) =>
            {
                chamadas++;
                return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent("ok") });
            };
            var assinatura = await SubscriptionAsync();
            var id = await DeliveryAsync(assinatura, key: $"abi14-{(int)status}");
            await CycleAsync();
            var entrega = await GetDeliveryAsync(id);
            Assert.Equal(("DELIVERED", 1, (DateTime?)null), (entrega.Status, entrega.AttemptsCount, entrega.NextRetryAt));
            await CycleAsync(); // entregue: não sai de novo
            Assert.Equal(1, chamadas);
        }
    }

    [Fact]
    public async Task ABI04_CA6_resposta_ao_OE_aceita_pelo_middleware_ou_com_as_tentativas_esgotadas_atualiza_a_solicitacao()
    {
        // Bloco B14: a entrega de conciliacao.* atualiza a situação da resposta na solicitação cujo último evento de resposta é o entregue.
        async Task<int> SolicitacaoAsync(string numero, string eventId) => await WithDbAsync(async db =>
        {
            var s = new Domain.SolicitacoesOe.SolicitacaoOe
            {
                BusinessUnitId = 1, NumeroSolicitacao = numero, TipoOperacao = "RETIRADA_COBRANCA", Situacao = "CONFIRMADA", VersaoVigente = 1,
                AbertaEm = Agora, ResponsavelOeNome = "F", ResponsavelOeLogin = "f", RespostaEventoId = eventId, RespostaSituacao = "AGUARDANDO_ENTREGA",
            };
            db.SolicitacoesOe.Add(s);
            await db.SaveChangesAsync(Ct);
            return s.Id;
        });
        Task<int> EntregaAsync(int assinatura, string eventId, int attempts = 0) => WithDbAsync(async db =>
        {
            var d = new WebhookDelivery
            {
                SubscriptionId = assinatura, BusinessUnitId = 1, DomainEventId = 1, EventId = eventId, EventType = "conciliacao.confirmada",
                PayloadJson = "{\"eventId\":\"" + eventId + "\",\"data\":{}}", Status = "PENDING", AttemptsCount = attempts, IdempotencyKey = $"{eventId}_k",
            };
            db.WebhookDeliveries.Add(d);
            await db.SaveChangesAsync(Ct);
            return d.Id;
        });
        Task<string?> RespostaAsync(int id) => WithDbAsync(db => db.SolicitacoesOe.AsNoTracking().Where(s => s.Id == id).Select(s => s.RespostaSituacao).SingleAsync(Ct));

        var aceita = await SolicitacaoAsync("100", "evt-aceita");
        var falha = await SolicitacaoAsync("101", "evt-falha");
        _http.Respond = (request, _) => Task.FromResult(new HttpResponseMessage(
            request.Headers.GetValues("x-bi-event-id").Single() == "evt-aceita" ? HttpStatusCode.Accepted : HttpStatusCode.ServiceUnavailable));
        var assinatura = await SubscriptionAsync("conciliacao.confirmada", maxRetries: 1);
        await EntregaAsync(assinatura, "evt-aceita");
        await EntregaAsync(assinatura, "evt-falha", attempts: 1); // a última tentativa
        await CycleAsync();
        Assert.Equal("ACEITA_MIDDLEWARE", await RespostaAsync(aceita));
        Assert.Equal("FALHA_ENTREGA", await RespostaAsync(falha));
    }

    [Fact]
    public async Task ABI15_entrega_do_lote_do_estado_diario_atualiza_o_lote_e_a_execucao_concluida_com_falhas()
    {
        // Bloco B15: a entrega de base_instalada.estado_ciclos atualiza o lote do evento; a falha definitiva deixa a execução Concluída com falhas.
        var execucao = await WithDbAsync(async db =>
        {
            var e = new Domain.EstadoDiario.EstadoDiarioExecucao
            {
                BusinessUnitId = 1, Tipo = "DIARIA", Situacao = "CONCLUIDA", IniciadaEm = Agora, TotalLotes = 2, CiclosEnviados = 2,
            };
            db.EstadoDiarioExecucoes.Add(e);
            await db.SaveChangesAsync(Ct);
            db.EstadoDiarioLotes.AddRange(
                new Domain.EstadoDiario.EstadoDiarioLote { BusinessUnitId = 1, ExecucaoId = e.Id, Lote = 1, TotalLotes = 2, EventId = "evt-lote-1", QuantidadeCiclos = 1 },
                new Domain.EstadoDiario.EstadoDiarioLote { BusinessUnitId = 1, ExecucaoId = e.Id, Lote = 2, TotalLotes = 2, EventId = "evt-lote-2", QuantidadeCiclos = 1 });
            await db.SaveChangesAsync(Ct);
            return e.Id;
        });
        Task EntregaAsync(int assinatura, string eventId, int attempts = 0) => WithDbAsync(async db =>
        {
            db.WebhookDeliveries.Add(new WebhookDelivery
            {
                SubscriptionId = assinatura, BusinessUnitId = 1, DomainEventId = 1, EventId = eventId, EventType = "base_instalada.estado_ciclos",
                PayloadJson = "{\"eventId\":\"" + eventId + "\",\"data\":{}}", Status = "PENDING", AttemptsCount = attempts, IdempotencyKey = $"{eventId}_k",
            });
            return await db.SaveChangesAsync(Ct);
        });
        _http.Respond = (request, _) => Task.FromResult(new HttpResponseMessage(
            request.Headers.GetValues("x-bi-event-id").Single() == "evt-lote-1" ? HttpStatusCode.OK : HttpStatusCode.ServiceUnavailable));
        var assinatura = await SubscriptionAsync("base_instalada.estado_ciclos", maxRetries: 1);
        await EntregaAsync(assinatura, "evt-lote-1");
        await EntregaAsync(assinatura, "evt-lote-2", attempts: 1); // a última tentativa
        await CycleAsync();
        var lotes = await WithDbAsync(db => db.EstadoDiarioLotes.AsNoTracking().OrderBy(l => l.Lote).Select(l => l.SituacaoEntrega).ToListAsync(Ct));
        Assert.Equal(["ENTREGUE", "FALHA_ENTREGA"], lotes);
        var e = await WithDbAsync(db => db.EstadoDiarioExecucoes.AsNoTracking().SingleAsync(x => x.Id == execucao, Ct));
        Assert.Equal(("CONCLUIDA_COM_FALHAS", 1), (e.Situacao, e.LotesComFalha));
    }

    [Fact]
    public async Task Retentativa_so_quando_vencida_e_reserva_atomica_entre_dois_despachantes()
    {
        var assinatura = await SubscriptionAsync();
        var futura = await DeliveryAsync(assinatura, "RETRY_SCHEDULED", 1, Agora.AddMinutes(5), "futura");
        var vencida = await DeliveryAsync(assinatura, "RETRY_SCHEDULED", 1, Agora.AddSeconds(-1), "vencida");
        await DeliveryAsync(assinatura, "IN_FLIGHT", 0, null, "em-voo");
        await DeliveryAsync(assinatura, "CANCELED", 0, null, "cancelada");

        // Dois despachantes (contextos diferentes) com o mesmo retrato: só o primeiro reserva; o segundo recebe nulo e não envia.
        await using var a = System();
        await using var b = System();
        var storeA = a.ServiceProvider.GetRequiredService<IWebhookDispatchStore>();
        var storeB = b.ServiceProvider.GetRequiredService<IWebhookDispatchStore>();
        Assert.Equal([vencida], await storeA.ListDueDeliveryIdsAsync(Agora, 20, Ct));
        Assert.Equal([vencida], await storeB.ListDueDeliveryIdsAsync(Agora, 20, Ct));
        Assert.NotNull(await storeA.ClaimDeliveryAsync(vencida, Agora, Ct));
        Assert.Null(await storeB.ClaimDeliveryAsync(vencida, Agora, Ct));
        Assert.Equal("IN_FLIGHT", (await GetDeliveryAsync(vencida)).Status);
        Assert.Null(await storeB.ClaimDeliveryAsync(futura, Agora, Ct)); // ainda não vence

        await CycleAsync();
        Assert.Empty(_http.Sent); // a vencida já estava reservada (IN_FLIGHT): ninguém envia de novo
        _time.Now = _time.Now.AddMinutes(6);
        await CycleAsync();
        Assert.Single(_http.Sent); // a futura venceu
        Assert.Equal("DELIVERED", (await GetDeliveryAsync(futura)).Status);
    }

    [Fact]
    public async Task Assinatura_excluida_ou_inativa_destino_bloqueado_e_segredo_que_nao_decifra()
    {
        var excluida = await DeliveryAsync(await SubscriptionAsync(deletedAt: Agora), attempts: 2, key: "excluida");
        var inativa = await DeliveryAsync(await SubscriptionAsync(active: false), attempts: 1, key: "inativa");
        _dns.Hosts["metadata.interno"] = ["169.254.169.254"];
        var bloqueada = await DeliveryAsync(await SubscriptionAsync(url: "http://metadata.interno/x"), key: "bloqueada");
        var outraChave = await DeliveryAsync(await SubscriptionAsync(secret: Encrypt("s", "ffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff")),
            attempts: 2, key: "outra-chave");
        var corrompido = await DeliveryAsync(await SubscriptionAsync(secret: "a:b:c"), key: "corrompido");
        await CycleAsync();

        Assert.Empty(_http.Sent);
        Assert.Empty(await WithDbAsync(db => db.WebhookDeliveryAttempts.AsNoTracking().ToListAsync(Ct))); // nenhuma tentativa registrada
        var e = await GetDeliveryAsync(excluida);
        Assert.Equal(("FAILED", 2, "Subscription not found or deleted"), (e.Status, e.AttemptsCount, e.LastError)); // sem contar tentativa
        // Item 9 (Node de 30/11): assinatura inativada com a entrega na fila = CANCELED sem envio, com o motivo.
        var i = await GetDeliveryAsync(inativa);
        Assert.Equal(("CANCELED", 1, WebhookMessages.AssinaturaInativa), (i.Status, i.AttemptsCount, i.LastError));
        var b = await GetDeliveryAsync(bloqueada);
        Assert.Equal(("FAILED", 0, WebhookMessages.HostBloqueado("metadata.interno")), (b.Status, b.AttemptsCount, b.LastError));
        // Item 8 (Node de 30/11): segredo que não decifra (chave trocada ou valor corrompido) = DEAD_LETTER na hora, sem tentativa nem transporte.
        foreach (var (id, attempts) in new[] { (outraChave, 2), (corrompido, 0) })
        {
            var c = await GetDeliveryAsync(id);
            Assert.Equal(("DEAD_LETTER", attempts, WebhookMessages.SegredoIlegivel), (c.Status, c.AttemptsCount, c.LastError));
        }
    }

    [Fact]
    public async Task Redirecionamento_nao_e_seguido_e_destino_recusado_na_conexao_e_falha_definitiva()
    {
        // Item 2 (Node de 30/11): 3xx não é seguido — uma requisição só; a tentativa registra a resposta e falha com o motivo (nova tentativa depois).
        _http.Respond = (_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Found) { Content = new StringContent("moved") };
            response.Headers.Location = new Uri("http://169.254.169.254/latest/meta-data");
            return Task.FromResult(response);
        };
        var redirecionada = await DeliveryAsync(await SubscriptionAsync(), key: "redirecionada");
        await CycleAsync();
        Assert.Single(_http.Sent);
        var r = await GetDeliveryAsync(redirecionada);
        Assert.Equal(("RETRY_SCHEDULED", 1, WebhookMessages.RedirecionamentoNaoSeguido(302)), (r.Status, r.AttemptsCount, r.LastError));
        var tentativa = await WithDbAsync(db => db.WebhookDeliveryAttempts.AsNoTracking().SingleAsync(t => t.DeliveryId == redirecionada, Ct));
        Assert.Equal(((int?)302, "moved", WebhookMessages.RedirecionamentoNaoSeguido(302)), (tentativa.ResponseStatus, tentativa.ResponseBodyTruncated,
            tentativa.ErrorMessage));

        // Conexão recusada pela política de destino (DNS trocado entre a conferência e a conexão): tentativa sem resposta e FAILED definitivo.
        _http.Respond = (_, _) => throw new HttpRequestException("x", new WebhookTargetBlockedException(WebhookMessages.HostInterno("hooks.cliente.com.br")));
        var recusada = await DeliveryAsync(await SubscriptionAsync(), key: "recusada");
        await CycleAsync();
        var f = await GetDeliveryAsync(recusada);
        Assert.Equal(("FAILED", 1, WebhookMessages.HostInterno("hooks.cliente.com.br")), (f.Status, f.AttemptsCount, f.LastError));
        var semResposta = await WithDbAsync(db => db.WebhookDeliveryAttempts.AsNoTracking().SingleAsync(t => t.DeliveryId == recusada, Ct));
        Assert.Equal(((int?)null, (string?)null, "{}", WebhookMessages.HostInterno("hooks.cliente.com.br")), (semResposta.ResponseStatus,
            semResposta.ResponseBodyTruncated, semResposta.ResponseHeadersMasked, semResposta.ErrorMessage));
    }

    [Fact]
    public async Task Entrega_presa_em_IN_FLIGHT_alem_do_limite_volta_para_a_fila()
    {
        // Item 4 (Node de 30/11): IN_FLIGHT reservada há mais de WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS → RETRY_SCHEDULED vencida agora, com o motivo.
        var assinatura = await SubscriptionAsync();
        var presa = await DeliveryAsync(assinatura, "IN_FLIGHT", 2, null, "presa", updatedAt: Agora.AddMinutes(-11));
        var recente = await DeliveryAsync(assinatura, "IN_FLIGHT", 0, null, "recente", updatedAt: Agora.AddMinutes(-5));
        var pendente = await DeliveryAsync(assinatura, "CANCELED", 0, null, "cancelada", updatedAt: Agora.AddHours(-3));

        await using (var scope = System())
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<WebhookDispatcher>().RecoverStuckDeliveriesAsync(600_000, Ct));
        var p = await GetDeliveryAsync(presa);
        Assert.Equal(("RETRY_SCHEDULED", 2, (DateTime?)Agora, WebhookMessages.EnvioInterrompido), (p.Status, p.AttemptsCount, p.NextRetryAt, p.LastError));
        Assert.Equal("IN_FLIGHT", (await GetDeliveryAsync(recente)).Status);
        Assert.Equal("CANCELED", (await GetDeliveryAsync(pendente)).Status);

        // Limite menor (2 min): a de 5 min também volta. No ciclo, a recuperação vem antes da fase B (as recuperadas já são enviadas).
        await using (var scope = System())
            await scope.ServiceProvider.GetRequiredService<WebhookDispatcher>().RunCycleAsync(20, 120_000, Ct);
        var r = await GetDeliveryAsync(recente);
        Assert.Equal(("DELIVERED", 1), (r.Status, r.AttemptsCount));
        Assert.Equal(("DELIVERED", 3), ((await GetDeliveryAsync(presa)).Status, (await GetDeliveryAsync(presa)).AttemptsCount));
        Assert.Equal(2, _http.Sent.Count);
    }

    [Fact]
    public async Task Desligamento_no_meio_do_envio_devolve_a_entrega_para_a_fila()
    {
        var entrega = await DeliveryAsync(await SubscriptionAsync(), key: "longa");
        using var stop = new CancellationTokenSource();
        _http.Respond = async (_, ct) =>
        {
            await stop.CancelAsync();
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.Accepted);
        };
        await using var scope = System();
        var dispatcher = scope.ServiceProvider.GetRequiredService<WebhookDispatcher>();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => dispatcher.DispatchPendingDeliveriesAsync(20, stop.Token));
        var gravada = await GetDeliveryAsync(entrega);
        Assert.Equal(("PENDING", 0), (gravada.Status, gravada.AttemptsCount));
    }

    // ── Worker (laço, batimento) e conexão protegida ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Worker_desligado_nao_roda_e_o_ciclo_registra_o_batimento()
    {
        var desligado = new WebhookDispatcherWorker(_services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new WebhookWorkerSettings { Enabled = false }), _services.GetRequiredService<IClock>(), _time,
            NullLogger<WebhookDispatcherWorker>.Instance);
        await desligado.StartAsync(Ct);
        await desligado.ExecuteTask!;
        Assert.False(desligado.IsRunning);

        var worker = new WebhookDispatcherWorker(_services.GetRequiredService<IServiceScopeFactory>(),
            _services.GetRequiredService<IOptions<WebhookWorkerSettings>>(), _services.GetRequiredService<IClock>(), _time,
            NullLogger<WebhookDispatcherWorker>.Instance);
        var entrega = await DeliveryAsync(await SubscriptionAsync(), key: "ciclo");
        await worker.RunOnceAsync(Ct);
        Assert.Equal("DELIVERED", (await GetDeliveryAsync(entrega)).Status);
        var batimento = await WithDbAsync(db => db.SystemConfigs.AsNoTracking().SingleAsync(c => c.ConfigKey == WebhookWorkerSettings.HeartbeatKey, Ct));
        Assert.Equal("2026-11-30T13:00:00.000Z", batimento.ConfigValue);

        _time.Now = _time.Now.AddSeconds(10); // menos de 30 s: não regrava
        await worker.RunOnceAsync(Ct);
        Assert.Equal("2026-11-30T13:00:00.000Z", (await WithDbAsync(db => db.SystemConfigs.AsNoTracking().SingleAsync(Ct))).ConfigValue);
        _time.Now = _time.Now.AddSeconds(30);
        await worker.RunOnceAsync(Ct);
        Assert.Equal("2026-11-30T13:00:40.000Z", (await WithDbAsync(db => db.SystemConfigs.AsNoTracking().SingleAsync(Ct))).ConfigValue);
    }

    [Fact]
    public async Task Conexao_protegida_recusa_destino_bloqueado_antes_de_abrir_o_socket()
    {
        var guard = _services.GetRequiredService<WebhookTargetGuard>();
        _dns.Hosts["rebind.exemplo"] = ["200.1.1.1", "10.0.0.7"]; // DNS que muda para um IP interno na hora da conexão
        var link = await Assert.ThrowsAsync<WebhookTargetBlockedException>(async () =>
            await WebhookConnection.ConnectAsync(new DnsEndPoint("169.254.169.254", 80), guard, _dns, Ct));
        Assert.Equal(WebhookMessages.IpBloqueado, link.Message);
        var interno = await Assert.ThrowsAsync<WebhookTargetBlockedException>(async () =>
            await WebhookConnection.ConnectAsync(new DnsEndPoint("rebind.exemplo", 443), guard, _dns, Ct));
        Assert.Equal(WebhookMessages.HostInterno("rebind.exemplo"), interno.Message);
        await Assert.ThrowsAsync<WebhookTargetBlockedException>(async () =>
            await WebhookConnection.ConnectAsync(new DnsEndPoint("::1", 80), guard, _dns, Ct));

        using var handler = WebhookConnection.CreateHandler(guard, _dns);
        Assert.Equal((false, false), (handler.UseProxy, handler.AllowAutoRedirect)); // não segue redirecionamento (Node de 30/11)
        Assert.NotNull(handler.ConnectCallback);
    }

    [Fact]
    public void Variaveis_do_Worker_com_os_padroes_e_faixas_do_Node()
    {
        var padrao = WebhookWorkerSettings.FromEnvironment(null, null, null);
        Assert.Equal((false, 5000, 20, 600_000), (padrao.Enabled, padrao.IntervalMs, padrao.BatchSize, padrao.InFlightTimeoutMs));
        var ligado = WebhookWorkerSettings.FromEnvironment("true", "1500", "50", "120000");
        Assert.Equal((true, 1500, 50, 120_000), (ligado.Enabled, ligado.IntervalMs, ligado.BatchSize, ligado.InFlightTimeoutMs));
        Assert.True(WebhookWorkerSettings.FromEnvironment(" TRUE ", null, null).Enabled); // "true" sem caixa/espaços (isWebhookWorkerEnabled do Node, item 109)
        var invalido = WebhookWorkerSettings.FromEnvironment("1", "abc", "-3", "1e3");
        Assert.Equal((false, 5000, 20, 600_000), (invalido.Enabled, invalido.IntervalMs, invalido.BatchSize, invalido.InFlightTimeoutMs));
        // Item 7 (Node de 30/11): fora da faixa = o limite (1 s–1 h, 1–500, 1 min–24 h).
        var limites = WebhookWorkerSettings.FromEnvironment("true", "1", "100000", "5");
        Assert.Equal((1000, 500, 60_000), (limites.IntervalMs, limites.BatchSize, limites.InFlightTimeoutMs));
        Assert.Equal((3_600_000, 86_400_000), (WebhookWorkerSettings.FromEnvironment(null, "99999999", null).IntervalMs,
            WebhookWorkerSettings.FromEnvironment(null, null, null, "999999999999").InFlightTimeoutMs));

        // parseBoundedInt do Node (os mesmos casos do etapa9b-correcoes.test.ts).
        Assert.Equal([5000, 5000, 5000, 5000, 5000, 5000, 5000, 2500, 1000, 10_000, 5000],
            new string?[] { null, "", "abc", "0", "-3", "1e3", "0x10", " 2500 ", "10", "99999999", "1.5" }
                .Select(v => WebhookWorkerSettings.ParseBoundedInt(v, 5000, 1000, 10_000)));
    }
}
