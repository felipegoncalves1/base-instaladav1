using System.Text.Json;
using System.Text.Json.Serialization;
using Techub.BaseInstalada.Domain.Webhooks;

namespace Techub.BaseInstalada.Application.Webhooks;

/// <summary>Mensagens do WebhookController e dos services de webhook do Node (as do <c>ssrfGuard.ts</c> e do <c>WebhookSecretCryptoService.ts</c> incluídas).</summary>
public static class WebhookMessages
{
    public const string Sucesso = "Success";
    public const string NomeObrigatorio = "name é obrigatório.";
    public const string EventTypeObrigatorio = "eventType é obrigatório.";
    public const string TargetUrlObrigatoria = "targetUrl é obrigatório.";
    public const string SecretObrigatorio = "secret é obrigatório.";
    public const string IdInvalido = "ID inválido.";
    public const string SubscriptionNaoEncontrada = "Subscription não encontrada.";
    public const string DeliveryNaoEncontrada = "Delivery não encontrada.";
    public const string RetryRecusado = "Delivery não encontrada ou não está em status FAILED/DEAD_LETTER.";
    public const string CancelRecusado = "Delivery não encontrada ou não está em status PENDING/RETRY_SCHEDULED.";

    public const string UrlInvalida = "URL de destino inválida. Informe uma URL completa.";
    public const string ProtocoloInvalido = "URL de destino deve usar protocolo http:// ou https://";
    public const string IpBloqueado = "URL de destino aponta para um endereço de rede não permitido (link-local/metadata/multicast).";

    public static string HostBloqueado(string host) =>
        $"URL de destino (\"{host}\") resolve para um endereço de rede não permitido (link-local/metadata/multicast).";

    /// <summary>Destino interno (loopback, redes privadas, CGNAT) fora da política (<c>WEBHOOK_TARGET_MESSAGES.ipInterno</c> — o Node usa o texto do .NET desde 30/11).</summary>
    public const string IpInterno = "URL de destino aponta para um endereço de rede interno não permitido (loopback/rede privada).";

    public static string HostInterno(string host) =>
        $"URL de destino (\"{host}\") resolve para um endereço de rede interno não permitido (loopback/rede privada).";

    public const string ChaveAusente = "[WebhookSecretCrypto] WEBHOOK_ENCRYPTION_KEY is not set";
    public const string ChaveInvalida = "[WebhookSecretCrypto] WEBHOOK_ENCRYPTION_KEY must be 32 bytes (64 hex chars or 44 base64 chars)";
    public const string FormatoCifraInvalido = "[WebhookSecretCrypto] Invalid ciphertext format — expected iv:authTag:ciphertext";
    public const string CifraNaoAutenticada = "Unsupported state or unable to authenticate data";

    /// <summary>Corpo com tipo errado (convenção do ADR-012).</summary>
    public const string PayloadInvalido = "Payload JSON inválido.";

    /// <summary><c>WEBHOOK_INTERNAL_ERROR</c> do WebhookController (30/11): erro inesperado = 500 com esta mensagem e o código INTERNAL_ERROR.</summary>
    public const string ErroInterno = "Erro interno no servidor. Tente novamente.";

    /// <summary>Código do erro inesperado e do erro da chave de cifra (o <c>sendError(..., 500, 'INTERNAL_ERROR')</c>/<c>sendServiceError</c> do Node).</summary>
    public const string CodigoErroInterno = "INTERNAL_ERROR";

    /// <summary>Campos JSON da assinatura (<c>toStoredJson</c> do <c>utils/storedJson.ts</c>): texto que não é JSON.</summary>
    public const string JsonInvalido = "JSON inválido.";

    /// <summary>Campos JSON da assinatura: valor que não é objeto JSON (número, texto, booleano).</summary>
    public const string ObjetoJsonEsperado = "Informe um objeto JSON.";

    public const string AssinaturaNaoEncontrada = "Subscription not found or deleted";
    public const string FalhaDesconhecida = "Unknown dispatch error";

    /// <summary><c>WEBHOOK_SUBSCRIPTION_INACTIVE_MESSAGE</c>: entrega na fila de uma assinatura inativada = CANCELED sem envio.</summary>
    public const string AssinaturaInativa =
        "Assinatura inativa: entrega cancelada sem envio (estava na fila quando a assinatura foi inativada).";

    /// <summary><c>WEBHOOK_SECRET_UNREADABLE_MESSAGE</c>: segredo que não decifra = DEAD_LETTER na hora, sem tentativa registrada.</summary>
    public const string SegredoIlegivel =
        "Não foi possível decifrar o segredo da assinatura (WEBHOOK_ENCRYPTION_KEY ausente ou diferente da usada ao salvar, ou segredo corrompido). "
        + "Corrija a chave ou salve um novo segredo na assinatura e reprocesse a entrega.";

    /// <summary><c>WEBHOOK_STUCK_IN_FLIGHT_MESSAGE</c>: entrega IN_FLIGHT além do limite (queda no meio do envio) reagendada.</summary>
    public const string EnvioInterrompido =
        "Envio interrompido: a entrega ficou em IN_FLIGHT além do limite (queda do processo durante o envio) e foi reagendada.";

    /// <summary><c>webhookRedirectMessage</c>: 3xx não é seguido — a tentativa falha com este motivo.</summary>
    public static string RedirecionamentoNaoSeguido(int status) =>
        $"Redirecionamento não seguido (HTTP {status.ToString(System.Globalization.CultureInfo.InvariantCulture)}): webhooks não seguem redirecionamento. "
        + "Atualize a URL de destino da assinatura.";

    /// <summary><c>eventErrorMessage</c> da fase A: evento que falhou <paramref name="failures"/> vezes seguidas vira ERROR com este motivo.</summary>
    public static string EventoComErro(int failures, string? detail) =>
        $"Erro no WebhookDispatcher após {failures.ToString(System.Globalization.CultureInfo.InvariantCulture)} tentativas seguidas; evento não será "
        + $"reprocessado automaticamente: {Slice(detail ?? "erro desconhecido", 500)}";

    private static string Slice(string text, int max) => text.Length <= max ? text : text[..max];
}

/// <summary>Situações de <c>webhook_deliveries.status</c> (<c>WebhookDeliveryStatus</c> do Node).</summary>
public static class WebhookDeliveryStatus
{
    public const string Pending = "PENDING";
    public const string InFlight = "IN_FLIGHT";
    public const string Delivered = "DELIVERED";
    public const string Failed = "FAILED";
    public const string RetryScheduled = "RETRY_SCHEDULED";
    public const string DeadLetter = "DEAD_LETTER";
    public const string Canceled = "CANCELED";
}

/// <summary>
/// Assinatura como a Api devolve (<c>toPublic</c> do Node): todas as colunas de <c>webhook_subscriptions</c> na ordem da tabela, sem
/// <c>secret_encrypted</c>, e <c>secret_masked: "****"</c> no fim. <c>is_active</c> sai 0/1 (o <c>tinyint(1)</c> do mysql2); os campos JSON saem como o
/// texto gravado.
/// </summary>
public sealed record WebhookSubscriptionDto(
    int Id, int BusinessUnitId, string Name, string? Description, string EventType, string? StatusFilter, string? FilterJson, string TargetUrl,
    string HttpMethod, string? HeadersJson, string SignatureAlgorithm, int IsActive, int TimeoutMs, int MaxRetries, string? RetryStrategyJson,
    int? CreatedBy, int? UpdatedBy, DateTime CreatedAt, DateTime UpdatedAt, DateTime? DeletedAt, string SecretMasked)
{
    public static WebhookSubscriptionDto From(WebhookSubscription s) => new(s.Id, s.BusinessUnitId, s.Name, s.Description, s.EventType, s.StatusFilter,
        s.FilterJson, s.TargetUrl, s.HttpMethod, s.HeadersJson, s.SignatureAlgorithm, s.IsActive ? 1 : 0, s.TimeoutMs, s.MaxRetries, s.RetryStrategyJson,
        s.CreatedBy, s.UpdatedBy, s.CreatedAt, s.UpdatedAt, s.DeletedAt, "****");
}

/// <summary>Página das listas de webhook: <c>{ data, total, page, pageSize }</c>.</summary>
public sealed record WebhookPageDto<T>(
    [property: JsonPropertyName("data")] IReadOnlyList<T> Data,
    [property: JsonPropertyName("total")] int Total,
    [property: JsonPropertyName("page")] long Page,
    [property: JsonPropertyName("pageSize")] long PageSize);

/// <summary>Entrega na listagem: as colunas do <c>select</c> do Node (sem <c>payload_json</c>).</summary>
public sealed record WebhookDeliveryListItemDto(
    int Id, int SubscriptionId, int BusinessUnitId, int DomainEventId, string EventId, string EventType, string PayloadSchemaVersion, string Status,
    int AttemptsCount, DateTime? NextRetryAt, string? LastError, string? CorrelationId, string IdempotencyKey, DateTime? DispatchedAt,
    DateTime CreatedAt, DateTime UpdatedAt);

/// <summary>Tentativa de entrega (todas as colunas de <c>webhook_delivery_attempts</c>, na ordem da tabela).</summary>
public sealed record WebhookDeliveryAttemptDto(
    int Id, int DeliveryId, int AttemptNumber, string RequestUrl, string? RequestHeadersMasked, int? ResponseStatus, string? ResponseHeadersMasked,
    string? ResponseBodyTruncated, int? DurationMs, int? RetryAfterMs, string? ErrorMessage, DateTime CreatedAt)
{
    public static WebhookDeliveryAttemptDto From(WebhookDeliveryAttempt a) => new(a.Id, a.DeliveryId, a.AttemptNumber, a.RequestUrl,
        a.RequestHeadersMasked, a.ResponseStatus, a.ResponseHeadersMasked, a.ResponseBodyTruncated, a.DurationMs, a.RetryAfterMs, a.ErrorMessage,
        a.CreatedAt);
}

/// <summary>Detalhe da entrega: todas as colunas de <c>webhook_deliveries</c> (com <c>payload_json</c>) e as tentativas pela ordem.</summary>
public sealed record WebhookDeliveryDetailDto(
    int Id, int SubscriptionId, int BusinessUnitId, int DomainEventId, string EventId, string EventType, string PayloadJson, string PayloadSchemaVersion,
    string Status, int AttemptsCount, DateTime? NextRetryAt, string? LastError, string? CorrelationId, string IdempotencyKey, DateTime? DispatchedAt,
    DateTime CreatedAt, DateTime UpdatedAt, IReadOnlyList<WebhookDeliveryAttemptDto> Attempts)
{
    public static WebhookDeliveryDetailDto From(WebhookDelivery d, IReadOnlyList<WebhookDeliveryAttemptDto> attempts) => new(d.Id, d.SubscriptionId,
        d.BusinessUnitId, d.DomainEventId, d.EventId, d.EventType, d.PayloadJson, d.PayloadSchemaVersion, d.Status, d.AttemptsCount, d.NextRetryAt,
        d.LastError, d.CorrelationId, d.IdempotencyKey, d.DispatchedAt, d.CreatedAt, d.UpdatedAt, attempts);
}

/// <summary>GET /api/v1/webhooks/health: <c>{ worker_enabled, worker_running, deliveries: { STATUS: n } }</c>.</summary>
public sealed record WebhookHealthDto(bool WorkerEnabled, bool WorkerRunning, IReadOnlyDictionary<string, int> Deliveries);

/// <summary>Item do catálogo de eventos para o formulário de assinatura: <c>{ eventType, description, aggregateType }</c>.</summary>
public sealed record WebhookEventCatalogItemDto(
    [property: JsonPropertyName("eventType")] string EventType,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("aggregateType")] string AggregateType);

/// <summary>Filtros de GET /api/v1/webhooks/subscriptions (página e tamanho já com o <c>parseInt(...) || padrão</c> do controller).</summary>
public sealed record WebhookSubscriptionListQuery(long Page, long PageSize, bool? IsActive, string? EventType);

/// <summary>
/// Filtros de GET /api/v1/webhooks/deliveries. <see cref="CreatedAtFrom"/>/<see cref="CreatedAtTo"/> já no horário de São Paulo; <see cref="InvalidDate"/>
/// = data que o <c>new Date(...)</c> do Node não entende (o MySQL não casa nenhuma linha com a data inválida).
/// </summary>
public sealed record WebhookDeliveryListQuery(long Page, long PageSize, string? Status, string? EventType, int? SubscriptionId, string? CorrelationId,
    DateTime? CreatedAtFrom, DateTime? CreatedAtTo, bool InvalidDate)
{
    /// <summary>Busca única do cabeçalho (contém): tipo do evento, ID do evento ou nome da assinatura.</summary>
    public string? Search { get; init; }
}

/// <summary>
/// Corpo do POST/PUT de assinatura como veio (o <c>req.body</c> do Node): cada campo como <see cref="JsonElement"/> (ausente = nulo; <c>null</c> enviado
/// = elemento <c>Null</c>), para reproduzir o <c>?? padrão</c> da inclusão e o <c>!== undefined</c> da alteração.
/// </summary>
public sealed class WebhookSubscriptionBody(IReadOnlyDictionary<string, JsonElement> fields)
{
    public JsonElement? this[string name] => fields.TryGetValue(name, out var value) ? value : null;

    public bool Has(string name) => fields.ContainsKey(name);
}

/// <summary>Consultas e gravações das rotas de webhook (sempre na BU ativa: os filtros globais de BU e de exclusão lógica valem).</summary>
public interface IWebhookRepository
{
    Task<(int Total, IReadOnlyList<WebhookSubscription> Rows)> ListSubscriptionsAsync(bool? isActive, string? eventType, int offset, int limit,
        CancellationToken cancellationToken = default);

    /// <summary>Assinatura não excluída da BU ativa, rastreada.</summary>
    Task<WebhookSubscription?> FindSubscriptionAsync(int id, CancellationToken cancellationToken = default);

    void AddSubscription(WebhookSubscription subscription);

    Task<(int Total, IReadOnlyList<WebhookDeliveryListItemDto> Rows)> ListDeliveriesAsync(WebhookDeliveryListQuery query, int offset, int limit,
        CancellationToken cancellationToken = default);

    Task<WebhookDelivery?> FindDeliveryAsync(int id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WebhookDeliveryAttemptDto>> ListAttemptsAsync(int deliveryId, CancellationToken cancellationToken = default);

    /// <summary>
    /// <c>UPDATE webhook_deliveries SET ... WHERE id AND status IN (...)</c> na BU ativa: devolve as linhas afetadas (0 = não existe, é de outra BU ou
    /// a situação mudou — por exemplo, o despachante acabou de pegá-la). <paramref name="resetForRetry"/> = o reprocessar do Node de 30/11:
    /// <c>attempts_count = 0</c>, sem próxima tentativa nem último erro.
    /// </summary>
    Task<int> ChangeDeliveryStatusAsync(int id, IReadOnlyCollection<string> fromStatuses, string toStatus, bool resetForRetry,
        CancellationToken cancellationToken = default);

    /// <summary>Contagem das entregas da BU ativa por situação (ordem alfabética da situação).</summary>
    Task<IReadOnlyDictionary<string, int>> CountDeliveriesByStatusAsync(CancellationToken cancellationToken = default);
}
