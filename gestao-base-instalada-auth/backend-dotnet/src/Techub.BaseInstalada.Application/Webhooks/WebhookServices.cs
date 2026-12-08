using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Techub.BaseInstalada.Application.Configuracoes;
using Techub.BaseInstalada.Application.Eventos;
using Techub.BaseInstalada.Domain.Webhooks;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Webhooks;

/// <summary>
/// Despachante (Worker) com os nomes, padrões e faixas do <c>config/webhookSettings.ts</c> do Node de 30/11: <c>WEBHOOK_WORKER_ENABLED</c> (só o texto
/// "true", sem diferenciar maiúsculas e espaços, liga), <c>WEBHOOK_WORKER_INTERVAL_MS</c> (padrão 5000, de 1 s a 1 h), <c>WEBHOOK_WORKER_BATCH_SIZE</c> (padrão 20, de 1 a 500) e
/// <c>WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS</c> (padrão 600000 = 10 min, de 1 min a 24 h: entrega IN_FLIGHT há mais que isso volta para a fila). Valor
/// inválido = o padrão; fora da faixa = o limite mais próximo (<see cref="ParseBoundedInt"/>); nunca impede a subida.
/// </summary>
public sealed class WebhookWorkerSettings
{
    public const string EnabledVariable = "WEBHOOK_WORKER_ENABLED";
    public const string IntervalVariable = "WEBHOOK_WORKER_INTERVAL_MS";
    public const string BatchSizeVariable = "WEBHOOK_WORKER_BATCH_SIZE";
    public const string InFlightTimeoutVariable = "WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS";

    public const int DefaultIntervalMs = 5000;
    public const int DefaultBatchSize = 20;
    public const int DefaultInFlightTimeoutMs = 600_000;

    /// <summary>Chave de <c>system_configs</c> onde o Worker .NET registra que está rodando (o <c>/webhooks/health</c> da Api lê).</summary>
    public const string HeartbeatKey = "WEBHOOK_WORKER_HEARTBEAT";

    /// <summary>Sem batimento há mais que isso, a Api considera o despachante parado.</summary>
    public static readonly TimeSpan HeartbeatStaleAfter = TimeSpan.FromMinutes(2);

    public bool Enabled { get; set; }
    public int IntervalMs { get; set; } = DefaultIntervalMs;
    public int BatchSize { get; set; } = DefaultBatchSize;
    public int InFlightTimeoutMs { get; set; } = DefaultInFlightTimeoutMs;

    public static WebhookWorkerSettings FromEnvironment(string? enabled, string? intervalMs, string? batchSize, string? inFlightTimeoutMs = null) => new()
    {
        // isWebhookWorkerEnabled do Node (30/11): só "true", sem diferenciar maiúsculas e espaços.
        Enabled = string.Equals(enabled is null ? null : NodeCompat.JsTrim(enabled), "true", StringComparison.OrdinalIgnoreCase),
        IntervalMs = ParseBoundedInt(intervalMs, DefaultIntervalMs, 1000, 3_600_000),
        BatchSize = ParseBoundedInt(batchSize, DefaultBatchSize, 1, 500),
        InFlightTimeoutMs = ParseBoundedInt(inFlightTimeoutMs, DefaultInFlightTimeoutMs, 60_000, 86_400_000),
    };

    /// <summary>
    /// <c>parseBoundedInt</c> do Node: texto aparado só com dígitos (ASCII) e inteiro positivo seguro; senão o padrão ("abc", "1e3", "0x10", "1.5", "0",
    /// "-3", vazio); fora da faixa = o limite mais próximo.
    /// </summary>
    public static int ParseBoundedInt(string? value, int defaultValue, int min, int max)
    {
        var text = NodeCompat.JsTrim(value ?? string.Empty);
        if (text.Length == 0 || !text.All(char.IsAsciiDigit)) return defaultValue;
        if (!double.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed > 9_007_199_254_740_991d || parsed <= 0)
            return defaultValue;
        return (int)Math.Min(Math.Max(parsed, min), max);
    }
}

/// <summary>
/// Assinaturas de webhook (WebhookController + WebhookSubscriptionService do Node de 30/11), sempre na BU ativa: listagem paginada, detalhe, inclusão
/// (URL conferida pelo <see cref="WebhookTargetGuard"/>, segredo cifrado pelo <see cref="WebhookSecretCrypto"/>, campos JSON gravados uma vez pelo
/// <see cref="WebhookStoredJson"/>), alteração dos campos enviados, ativa/inativa e exclusão lógica. Erros como o <c>sendWebhookError</c> do Node: destino
/// recusado e campos inválidos = 400 VALIDATION_ERROR no campo; erro da chave de cifra = 500 com a mensagem da chave (código INTERNAL_ERROR); erro do
/// banco/inesperado = 500 "Erro interno no servidor. Tente novamente." (INTERNAL_ERROR); "não encontrada" = 404 com o código BAD_REQUEST do <c>sendError</c>.
/// </summary>
public sealed class WebhookSubscriptionService(
    IWebhookRepository repository,
    WebhookTargetGuard guard,
    WebhookSecretCrypto crypto,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary><c>WebhookTargetError</c> do Node: 400 VALIDATION_ERROR no campo <c>targetUrl</c> (antes o status saía do texto — link-local dava 500).</summary>
    public static Error TargetError(string message) => Error.Validation(message, "targetUrl");

    /// <summary>Erro da chave de cifra (mensagem "[WebhookSecretCrypto] ..."): 500 com a mensagem — o <c>sendServiceError</c> do Node (código INTERNAL_ERROR).</summary>
    private static Error CryptoError(string message) => new(ErrorType.Unexpected, message, WebhookMessages.CodigoErroInterno);

    /// <summary>Erro que no Node vem do banco (coluna NOT NULL com <c>null</c>): 500 com a mensagem genérica e o código INTERNAL_ERROR.</summary>
    private static Error DatabaseError() => new(ErrorType.Unexpected, WebhookMessages.ErroInterno, WebhookMessages.CodigoErroInterno);

    private static Error InvalidJson() => new(ErrorType.Validation, WebhookMessages.PayloadInvalido, "INVALID_JSON");

    /// <summary><c>list</c>: página ≤ 0 = 1; tamanho ≤ 0 = 20, até 100; filtros <c>is_active</c> e <c>event_type LIKE %x%</c>; mais recentes primeiro.</summary>
    public async Task<WebhookPageDto<WebhookSubscriptionDto>> ListAsync(WebhookSubscriptionListQuery query, CancellationToken cancellationToken = default)
    {
        var (page, pageSize, offset) = Paging(query.Page, query.PageSize);
        var (total, rows) = await repository.ListSubscriptionsAsync(query.IsActive, query.EventType, offset ?? 0, offset is null ? 0 : (int)pageSize,
            cancellationToken);
        return new WebhookPageDto<WebhookSubscriptionDto>(offset is null ? [] : rows.Select(WebhookSubscriptionDto.From).ToList(), total, page, pageSize);
    }

    /// <summary>Página e tamanho do Node (<c>page > 0 ? page : 1</c>; <c>pageSize > 0 ? min(pageSize, 100) : 20</c>); deslocamento fora do <c>int</c> = página vazia.</summary>
    public static (long Page, long PageSize, int? Offset) Paging(long page, long pageSize)
    {
        var p = page > 0 ? page : 1;
        var size = pageSize > 0 ? Math.Min(pageSize, 100) : 20;
        var offset = (p - 1) * size;
        return (p, size, offset <= int.MaxValue ? (int)offset : null);
    }

    public async Task<Result<WebhookSubscriptionDto>> GetAsync(int? id, CancellationToken cancellationToken = default) =>
        id is { } key && await repository.FindSubscriptionAsync(key, cancellationToken) is { } subscription
            ? WebhookSubscriptionDto.From(subscription)
            : Error.NotFound(WebhookMessages.SubscriptionNaoEncontrada).WithCode("BAD_REQUEST");

    /// <summary>
    /// <c>create</c> (o controller já conferiu <c>name</c>, <c>eventType</c>, <c>targetUrl</c> e <c>secret</c>): URL de destino (400 no campo
    /// <c>targetUrl</c>) → segredo cifrado → campos JSON pelo <c>toStoredJson</c> (400 no campo) → gravação com os padrões do Node (<c>POST</c>,
    /// <c>HMAC-SHA256</c>, ativa, 10 s, 5 tentativas) e o autor.
    /// </summary>
    public async Task<Result<WebhookSubscriptionDto>> CreateAsync(WebhookSubscriptionBody body, CancellationToken cancellationToken = default)
    {
        var targetUrl = body["targetUrl"]!.Value.GetString()!;
        if (await guard.CheckAsync(targetUrl, cancellationToken) is { } urlError) return TargetError(urlError);

        string encrypted;
        try
        {
            encrypted = crypto.Encrypt(body["secret"]!.Value.GetString()!);
        }
        catch (WebhookException ex)
        {
            return CryptoError(ex.Message);
        }

        // O objeto do insert do Node avalia filter_json, headers_json e retry_strategy_json nesta ordem (o primeiro inválido responde).
        var filterJson = WebhookStoredJson.ToStored(body["filterJson"], "filterJson");
        if (filterJson.Error is { } filterError) return filterError;
        var headersJson = WebhookStoredJson.ToStored(body["headersJson"], "headersJson");
        if (headersJson.Error is { } headersError) return headersError;
        var retryStrategy = WebhookStoredJson.ToStored(body["retryStrategyJson"], "retryStrategyJson");
        if (retryStrategy.Error is { } retryError) return retryError;

        var fields = new FieldReader(body);
        var description = fields.Text("description");
        var statusFilter = fields.Text("statusFilter");
        var httpMethod = fields.Text("httpMethod");
        var signature = fields.Text("signatureAlgorithm");
        var isActive = fields.Flag("isActive");
        var timeout = fields.Integer("timeoutMs");
        var retries = fields.Integer("maxRetries");
        if (fields.Invalid) return InvalidJson();

        var subscription = new WebhookSubscription
        {
            Name = body["name"]!.Value.GetString()!,
            Description = description.Value,
            EventType = body["eventType"]!.Value.GetString()!,
            StatusFilter = statusFilter.Value,
            FilterJson = filterJson.Value,
            TargetUrl = targetUrl,
            HttpMethod = httpMethod.Value ?? "POST",
            HeadersJson = headersJson.Value,
            SecretEncrypted = encrypted,
            SignatureAlgorithm = signature.Value ?? "HMAC-SHA256",
            IsActive = isActive.Value ?? true,
            TimeoutMs = timeout.Value ?? 10000,
            MaxRetries = retries.Value ?? 5,
            RetryStrategyJson = retryStrategy.Value,
            CreatedBy = currentUser.Id,
            UpdatedBy = currentUser.Id,
        };
        repository.AddSubscription(subscription);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return WebhookSubscriptionDto.From(subscription);
    }

    /// <summary>
    /// <c>update</c> (Node de 30/11): assinatura da BU ativa (senão 404); <c>name</c> enviado precisa ser texto não vazio (400 no campo <c>name</c>);
    /// <c>targetUrl</c> enviado precisa ser texto não vazio (400 "targetUrl é obrigatório." no campo) e passar pela política de destino (400 no campo) —
    /// antes <c>""</c> era gravado sem conferir e <c>null</c> virava erro do banco; campos JSON pelo <c>toStoredJson</c> (400 no campo); grava só os
    /// campos enviados (<c>!== undefined</c>; <c>null</c> nas outras colunas obrigatórias = o 500 do banco no Node), o segredo só quando vier texto não
    /// vazio, e sempre o autor da alteração.
    /// </summary>
    public async Task<Result<WebhookSubscriptionDto>> UpdateAsync(int? id, WebhookSubscriptionBody body, CancellationToken cancellationToken = default)
    {
        if (id is not { } key || await repository.FindSubscriptionAsync(key, cancellationToken) is not { } subscription)
            return Error.NotFound(WebhookMessages.SubscriptionNaoEncontrada).WithCode("BAD_REQUEST");

        if (body.Has("name") && !IsFilledText(body["name"]))
            return Error.Validation(WebhookMessages.NomeObrigatorio, "name");
        if (body.Has("targetUrl"))
        {
            if (!IsFilledText(body["targetUrl"])) return Error.Validation(WebhookMessages.TargetUrlObrigatoria, "targetUrl");
            if (await guard.CheckAsync(body["targetUrl"]!.Value.GetString()!, cancellationToken) is { } urlError) return TargetError(urlError);
        }

        // Ordem do objeto de alterações do Node: filter_json, headers_json, retry_strategy_json.
        var filterJson = body.Has("filterJson") ? WebhookStoredJson.ToStored(body["filterJson"], "filterJson") : default;
        if (filterJson.Error is { } filterError) return filterError;
        var headersJson = body.Has("headersJson") ? WebhookStoredJson.ToStored(body["headersJson"], "headersJson") : default;
        if (headersJson.Error is { } headersError) return headersError;
        var retryStrategy = body.Has("retryStrategyJson") ? WebhookStoredJson.ToStored(body["retryStrategyJson"], "retryStrategyJson") : default;
        if (retryStrategy.Error is { } retryError) return retryError;

        var fields = new FieldReader(body);
        var description = fields.Text("description");
        var statusFilter = fields.Text("statusFilter");
        var httpMethod = fields.Text("httpMethod");
        var isActive = fields.Flag("isActive");
        var timeout = fields.Integer("timeoutMs");
        var retries = fields.Integer("maxRetries");
        var secret = fields.Text("secret");
        if (fields.Invalid) return InvalidJson();

        // O segredo é cifrado antes da gravação (erro da chave antes do erro do banco, como no Node).
        string? encrypted = null;
        if (secret.Value is { } newSecret && NodeCompat.JsTrim(newSecret).Length > 0)
        {
            try
            {
                encrypted = crypto.Encrypt(newSecret);
            }
            catch (WebhookException ex)
            {
                return CryptoError(ex.Message);
            }
        }

        // Colunas NOT NULL recebendo null: o MySQL recusa no Node (500 com a mensagem genérica desde 30/11).
        if (httpMethod is { HasValue: true, Value: null } || isActive is { HasValue: true, Value: null } || timeout is { HasValue: true, Value: null }
            || retries is { HasValue: true, Value: null })
            return DatabaseError();

        if (body.Has("name")) subscription.Name = body["name"]!.Value.GetString()!;
        if (description.HasValue) subscription.Description = description.Value;
        if (statusFilter.HasValue) subscription.StatusFilter = statusFilter.Value;
        if (body.Has("filterJson")) subscription.FilterJson = filterJson.Value;
        if (body.Has("targetUrl")) subscription.TargetUrl = body["targetUrl"]!.Value.GetString()!;
        if (httpMethod.HasValue) subscription.HttpMethod = httpMethod.Value!;
        if (body.Has("headersJson")) subscription.HeadersJson = headersJson.Value;
        if (isActive.HasValue) subscription.IsActive = isActive.Value!.Value;
        if (timeout.HasValue) subscription.TimeoutMs = timeout.Value!.Value;
        if (retries.HasValue) subscription.MaxRetries = retries.Value!.Value;
        if (body.Has("retryStrategyJson")) subscription.RetryStrategyJson = retryStrategy.Value;
        if (encrypted is not null) subscription.SecretEncrypted = encrypted;
        subscription.UpdatedBy = currentUser.Id;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return WebhookSubscriptionDto.From(subscription);
    }

    /// <summary><c>typeof v === 'string' &amp;&amp; v.trim() !== ''</c> (o <c>trim</c> do JavaScript).</summary>
    private static bool IsFilledText(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.String } text && NodeCompat.JsTrim(text.GetString()!).Length > 0;

    /// <summary><c>toggle</c>: inverte <c>is_active</c> e grava o autor.</summary>
    public async Task<Result<WebhookSubscriptionDto>> ToggleAsync(int? id, CancellationToken cancellationToken = default)
    {
        if (id is not { } key || await repository.FindSubscriptionAsync(key, cancellationToken) is not { } subscription)
            return Error.NotFound(WebhookMessages.SubscriptionNaoEncontrada).WithCode("BAD_REQUEST");
        subscription.IsActive = !subscription.IsActive;
        subscription.UpdatedBy = currentUser.Id;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return WebhookSubscriptionDto.From(subscription);
    }

    /// <summary><c>softDelete</c>: <c>deleted_at</c>, inativa e grava o autor.</summary>
    public async Task<Result> DeleteAsync(int? id, CancellationToken cancellationToken = default)
    {
        if (id is not { } key || await repository.FindSubscriptionAsync(key, cancellationToken) is not { } subscription)
            return Error.NotFound(WebhookMessages.SubscriptionNaoEncontrada).WithCode("BAD_REQUEST");
        subscription.DeletedAt = clock.Now;
        subscription.IsActive = false;
        subscription.UpdatedBy = currentUser.Id;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// Leitura dos campos opcionais com a convenção do ADR-012 ("Tipos no corpo"): texto (ou número, gravado como texto) e <c>null</c>; booleano (ou
    /// número: diferente de zero = verdadeiro) e <c>null</c>; inteiro não negativo (número ou texto numérico, arredondado como o MySQL) e <c>null</c>.
    /// Outro tipo = <see cref="Invalid"/> (400 INVALID_JSON). Os campos JSON vão pelo <see cref="WebhookStoredJson.ToStored"/> (400 no campo).
    /// </summary>
    private sealed class FieldReader(WebhookSubscriptionBody body)
    {
        public bool Invalid { get; private set; }

        public Optional<string?> Text(string name)
        {
            if (!body.Has(name)) return Optional<string?>.Unset;
            var value = body[name]!.Value;
            switch (value.ValueKind)
            {
                case JsonValueKind.Null: return new Optional<string?>(null);
                case JsonValueKind.String: return value.GetString();
                case JsonValueKind.Number: return NodeCompat.NumberToString(value.GetDouble());
                default:
                    Invalid = true;
                    return Optional<string?>.Unset;
            }
        }

        public Optional<bool?> Flag(string name)
        {
            if (!body.Has(name)) return Optional<bool?>.Unset;
            var value = body[name]!.Value;
            switch (value.ValueKind)
            {
                case JsonValueKind.Null: return new Optional<bool?>(null);
                case JsonValueKind.True: return true;
                case JsonValueKind.False: return false;
                case JsonValueKind.Number: return value.GetDouble() != 0;
                default:
                    Invalid = true;
                    return Optional<bool?>.Unset;
            }
        }

        public Optional<int?> Integer(string name)
        {
            if (!body.Has(name)) return Optional<int?>.Unset;
            var value = body[name]!.Value;
            var number = value.ValueKind switch
            {
                JsonValueKind.Null => (double?)null,
                JsonValueKind.Number => value.GetDouble(),
                JsonValueKind.String => NodeCompat.JsNumber(value.GetString()),
                _ => double.NaN,
            };
            if (number is null) return new Optional<int?>(null);
            var rounded = Math.Round(number.Value, MidpointRounding.AwayFromZero);
            if (double.IsNaN(rounded) || rounded < 0 || rounded > int.MaxValue || (value.ValueKind == JsonValueKind.String && value.GetString()!.Trim().Length == 0))
            {
                Invalid = true;
                return Optional<int?>.Unset;
            }
            return (int)rounded;
        }
    }
}

/// <summary>
/// Entregas de webhook (WebhookController + WebhookDeliveryService do Node), na BU ativa: listagem com filtros, detalhe com as tentativas,
/// reprocessar (FAILED/DEAD_LETTER → PENDING), cancelar (PENDING/RETRY_SCHEDULED → CANCELED), o painel de saúde e o catálogo de eventos.
/// </summary>
public sealed class WebhookDeliveryService(
    IWebhookRepository repository,
    ISystemConfigRepository configs,
    IOptions<WebhookWorkerSettings> worker,
    IClock clock)
{
    private static readonly string[] RetryFrom = [WebhookDeliveryStatus.Failed, WebhookDeliveryStatus.DeadLetter];
    private static readonly string[] CancelFrom = [WebhookDeliveryStatus.Pending, WebhookDeliveryStatus.RetryScheduled];

    public async Task<WebhookPageDto<WebhookDeliveryListItemDto>> ListAsync(WebhookDeliveryListQuery query, CancellationToken cancellationToken = default)
    {
        var (page, pageSize, offset) = WebhookSubscriptionService.Paging(query.Page, query.PageSize);
        if (query.InvalidDate) return new WebhookPageDto<WebhookDeliveryListItemDto>([], 0, page, pageSize);
        var (total, rows) = await repository.ListDeliveriesAsync(query, offset ?? 0, offset is null ? 0 : (int)pageSize, cancellationToken);
        return new WebhookPageDto<WebhookDeliveryListItemDto>(offset is null ? [] : rows, total, page, pageSize);
    }

    public async Task<Result<WebhookDeliveryDetailDto>> GetAsync(int? id, CancellationToken cancellationToken = default)
    {
        if (id is not { } key || await repository.FindDeliveryAsync(key, cancellationToken) is not { } delivery)
            return Error.NotFound(WebhookMessages.DeliveryNaoEncontrada).WithCode("BAD_REQUEST");
        return WebhookDeliveryDetailDto.From(delivery, await repository.ListAttemptsAsync(delivery.Id, cancellationToken));
    }

    /// <summary>
    /// <c>reprocess</c> (Node de 30/11): FAILED/DEAD_LETTER → PENDING com <c>attempts_count = 0</c> (o reprocessamento manual ganha de novo todas as
    /// <c>max_retries</c>; antes a letra morta ganhava uma tentativa só), sem próxima tentativa nem último erro. A troca é condicional à situação (o
    /// <c>UPDATE ... WHERE status IN (...)</c> do Node): se o despachante mudou a entrega no meio, 404 como no caso de situação errada.
    /// </summary>
    public async Task<Result> RetryAsync(int? id, CancellationToken cancellationToken = default) =>
        id is { } key && await repository.ChangeDeliveryStatusAsync(key, RetryFrom, WebhookDeliveryStatus.Pending, resetForRetry: true, cancellationToken) == 1
            ? Result.Success()
            : Error.NotFound(WebhookMessages.RetryRecusado).WithCode("BAD_REQUEST");

    /// <summary><c>cancel</c>: PENDING/RETRY_SCHEDULED → CANCELED (condicional, como o reprocessar).</summary>
    public async Task<Result> CancelAsync(int? id, CancellationToken cancellationToken = default) =>
        id is { } key && await repository.ChangeDeliveryStatusAsync(key, CancelFrom, WebhookDeliveryStatus.Canceled, resetForRetry: false, cancellationToken) == 1
            ? Result.Success()
            : Error.NotFound(WebhookMessages.CancelRecusado).WithCode("BAD_REQUEST");

    /// <summary>
    /// <c>getHealth</c>: contagem por situação na BU ativa; <c>worker_running</c> = o Worker .NET registrou batimento há menos de 2 minutos
    /// (<see cref="WebhookWorkerSettings.HeartbeatKey"/> — no Node o despachante roda dentro da Api e ela sabe pelo próprio processo);
    /// <c>worker_enabled</c> = <c>WEBHOOK_WORKER_ENABLED === 'true'</c> no ambiente da Api ou o Worker rodando.
    /// </summary>
    public async Task<WebhookHealthDto> HealthAsync(CancellationToken cancellationToken = default)
    {
        var counts = await repository.CountDeliveriesByStatusAsync(cancellationToken);
        var running = false;
        try
        {
            if (await configs.GetAsync(WebhookWorkerSettings.HeartbeatKey, cancellationToken) is { } beat
                && DateTimeOffset.TryParse(beat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var last))
                running = clock.UtcNow - last.UtcDateTime <= WebhookWorkerSettings.HeartbeatStaleAfter;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            running = false;
        }
        return new WebhookHealthDto(worker.Value.Enabled || running, running, counts);
    }

    /// <summary><c>getEventCatalog</c>: os tipos do catálogo (<c>eventType</c>, <c>description</c>, <c>aggregateType</c>) pela ordem do <c>localeCompare</c>.</summary>
    public static IReadOnlyList<WebhookEventCatalogItemDto> EventCatalog() =>
        DomainEventCatalog.Entries.Select(e => new WebhookEventCatalogItemDto(e.EventType, e.Description, e.AggregateType))
            .OrderBy(e => e.EventType, LocaleOrder.Instance).ToList();

    /// <summary>
    /// <c>String.prototype.localeCompare</c> (ICU, raiz) para os tipos de evento: pontuação antes de dígitos e letras ("_" antes de "."), letras sem
    /// diferença de caixa no primeiro nível. Independe da cultura do servidor (o modo invariante do .NET compara por código).
    /// </summary>
    private sealed class LocaleOrder : IComparer<string>
    {
        public static readonly LocaleOrder Instance = new();

        public int Compare(string? x, string? y)
        {
            if (ReferenceEquals(x, y)) return 0;
            if (x is null) return -1;
            if (y is null) return 1;
            for (var i = 0; i < Math.Min(x.Length, y.Length); i++)
            {
                var diff = Weight(x[i]).CompareTo(Weight(y[i]));
                if (diff != 0) return diff;
            }
            var length = x.Length.CompareTo(y.Length);
            return length != 0 ? length : string.CompareOrdinal(x, y);
        }

        private static int Weight(char c) => c switch
        {
            '_' => 1,
            '-' => 2,
            '.' => 3,
            >= '0' and <= '9' => 100 + c,
            >= 'a' and <= 'z' => 1000 + (c - 'a') * 2,
            >= 'A' and <= 'Z' => 1000 + (c - 'A') * 2,
            _ => 10_000 + c,
        };
    }
}

/// <summary>Configuração dos webhooks a partir do ambiente (Api e Worker leem as mesmas variáveis).</summary>
public static class WebhookSettingsRegistration
{
    /// <summary>
    /// <c>WEBHOOK_ENCRYPTION_KEY</c> (a mesma do Node), <c>WEBHOOK_WORKER_*</c> (inclusive <c>WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS</c>) e a política de
    /// destino (<c>WEBHOOK_ALLOW_PRIVATE_TARGETS</c>, <c>WEBHOOK_ALLOWED_TARGET_NETWORKS</c> — rede inválida = erro na subida, como o <c>env.ts</c> do
    /// Node). <paramref name="setting"/> lê uma variável (nula = ausente).
    /// </summary>
    public static IServiceCollection AddWebhookSettings(
        this IServiceCollection services, Func<string, string?> setting)
    {
        var networks = WebhookTargetPolicy.ParseNetworks(setting(WebhookTargetPolicy.AllowedNetworksVariable));
        services.Configure<WebhookCryptoOptions>(o => o.EncryptionKey = setting(WebhookCryptoOptions.Variable));
        services.Configure<WebhookTargetPolicy>(o =>
        {
            o.AllowPrivateTargets = JsValues.EnvBoolean(setting(WebhookTargetPolicy.AllowPrivateVariable));
            o.AllowedNetworks.Clear();
            o.AllowedNetworks.AddRange(networks);
        });
        services.Configure<WebhookWorkerSettings>(o =>
        {
            var parsed = WebhookWorkerSettings.FromEnvironment(setting(WebhookWorkerSettings.EnabledVariable), setting(WebhookWorkerSettings.IntervalVariable),
                setting(WebhookWorkerSettings.BatchSizeVariable), setting(WebhookWorkerSettings.InFlightTimeoutVariable));
            o.Enabled = parsed.Enabled;
            o.IntervalMs = parsed.IntervalMs;
            o.BatchSize = parsed.BatchSize;
            o.InFlightTimeoutMs = parsed.InFlightTimeoutMs;
        });
        return services;
    }
}
