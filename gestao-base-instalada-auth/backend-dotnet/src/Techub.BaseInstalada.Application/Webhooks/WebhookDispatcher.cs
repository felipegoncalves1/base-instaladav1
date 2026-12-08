using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Techub.BaseInstalada.Domain.Webhooks;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Application.Webhooks;

/// <summary>Evento de domínio ainda não processado pelo despachante (as colunas do <c>select</c> do Node).</summary>
public sealed record RecordedDomainEvent(int Id, string EventId, string EventType, int? BusinessUnitId, string PayloadJson, string? CorrelationId,
    string? SchemaVersion);

/// <summary>
/// Gravações e leituras do despachante (processo de sistema: sem filtro de BU). Cada gravação vai para o banco na hora, como no Node. A reserva da
/// entrega (<see cref="ClaimDeliveryAsync"/>) é atômica e é o MESMO protocolo do <c>markInFlight</c> do Node de 30/11: <c>UPDATE ... SET status =
/// 'IN_FLIGHT', updated_at = agora WHERE id = @id AND (PENDING ou RETRY_SCHEDULED vencida)</c> com as linhas afetadas — despachantes Node e .NET sobre o
/// mesmo banco nunca enviam a mesma entrega (ADR-025/ADR-027).
/// </summary>
public interface IWebhookDispatchStore
{
    /// <summary><c>domain_events</c> com <c>status = 'RECORDED'</c> e <c>processed_at</c> nulo, pelo id, até <paramref name="batchSize"/>.</summary>
    Task<IReadOnlyList<RecordedDomainEvent>> ListRecordedEventsAsync(int batchSize, CancellationToken cancellationToken = default);

    /// <summary><c>markIgnored</c>: IGNORED, <c>processed_at</c> e o motivo em <c>error_message</c>.</summary>
    Task MarkEventIgnoredAsync(int id, string reason, DateTime processedAt, CancellationToken cancellationToken = default);

    /// <summary><c>markEventError</c> (Node de 30/11): ERROR, <c>processed_at</c> e o motivo em <c>error_message</c> — o evento sai da fila.</summary>
    Task MarkEventErrorAsync(int id, string reason, DateTime processedAt, CancellationToken cancellationToken = default);

    /// <summary>Só <c>processed_at</c> (a situação continua RECORDED, como no Node).</summary>
    Task MarkEventProcessedAsync(int id, DateTime processedAt, CancellationToken cancellationToken = default);

    /// <summary>Assinaturas ativas e não excluídas do tipo de evento na BU (com o segredo cifrado — nunca sai pela Api).</summary>
    Task<IReadOnlyList<WebhookSubscription>> ListActiveSubscriptionsAsync(string eventType, int businessUnitId, CancellationToken cancellationToken = default);

    /// <summary><c>createIdempotent</c>: a entrega com a chave <c>idempotency_key</c> já existente = <c>(id, false)</c>; senão inclui (o índice único protege a corrida).</summary>
    Task<(int Id, bool Created)> CreateDeliveryIdempotentAsync(WebhookDelivery delivery, CancellationToken cancellationToken = default);

    /// <summary>Ids das entregas PENDING ou RETRY_SCHEDULED com <c>next_retry_at &lt;= now</c>, pelo id, até <paramref name="batchSize"/> (o retrato do ciclo).</summary>
    Task<IReadOnlyList<int>> ListDueDeliveryIdsAsync(DateTime now, int batchSize, CancellationToken cancellationToken = default);

    /// <summary>Reserva atômica (→ IN_FLIGHT, <c>updated_at</c> = <paramref name="now"/>) e a entrega reservada; nulo = outro despachante pegou antes ou a situação mudou.</summary>
    Task<WebhookDelivery?> ClaimDeliveryAsync(int id, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>
    /// <c>recoverStuckInFlight</c> do Node de 30/11: entregas IN_FLIGHT com <c>updated_at &lt; cutoff</c> (o processo caiu no meio do envio) voltam para
    /// RETRY_SCHEDULED vencida em <paramref name="now"/>, com o motivo; devolve quantas.
    /// </summary>
    Task<int> RecoverStuckInFlightAsync(DateTime cutoff, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>Assinatura não excluída pelo id (mesmo inativa e de qualquer BU — o <c>where({ id }).whereNull('deleted_at')</c> do Node).</summary>
    Task<WebhookSubscription?> FindSubscriptionForDispatchAsync(int id, CancellationToken cancellationToken = default);

    Task AddAttemptAsync(WebhookDeliveryAttempt attempt, CancellationToken cancellationToken = default);

    /// <summary>Altera a entrega (as marcações <c>markDelivered</c>/<c>markFailed</c>/<c>markDeadLetter</c>/<c>markCanceled</c>/<c>scheduleRetry</c> do Node) e grava.</summary>
    Task UpdateDeliveryAsync(int id, Action<WebhookDelivery> change, CancellationToken cancellationToken = default);

    /// <summary>Batimento do Worker em <c>system_configs</c> (<see cref="WebhookWorkerSettings.HeartbeatKey"/>), para o <c>/webhooks/health</c> da Api.</summary>
    Task TouchHeartbeatAsync(string value, CancellationToken cancellationToken = default);

    /// <summary>Descarta o que ficou pendente no contexto depois de um erro (o próximo evento/entrega começa limpo).</summary>
    void DiscardChanges();

    /// <summary>
    /// Bloco B14 (ABI-04): a situação da entrega da resposta ao OE na Solicitação de Conciliação cuja última resposta é o evento — entregue ao
    /// middleware (2xx/409) = Aceita pelo middleware; falha definitiva = Falha na entrega (<see cref="Domain.SolicitacoesOe.SolicitacaoOeResposta.DepoisDaEntrega"/>).
    /// Sem solicitação com o evento, nada muda.
    /// </summary>
    Task AtualizarRespostaOeAsync(string eventId, bool entregue, CancellationToken cancellationToken = default);

    /// <summary>
    /// Bloco B15 (ABI-15): a situação da entrega do lote do estado diário ou da carga inicial cujo evento é o entregue
    /// (<see cref="Domain.EstadoDiario.EstadoDiarioEntrega.DepoisDaEntrega"/>) e, na execução, os lotes com falha e a situação (Concluída ou Concluída com
    /// falhas — <see cref="Domain.EstadoDiario.EstadoDiarioSituacao.DepoisDasEntregas"/>). Sem lote com o evento, nada muda.
    /// </summary>
    Task AtualizarLoteEstadoAsync(string eventId, bool entregue, CancellationToken cancellationToken = default);
}

/// <summary>
/// Falhas seguidas de cada evento na fase A (o <c>_eventFailures</c> do Node, em memória do processo): depois de
/// <see cref="MaxFailures"/> falhas seguidas o evento vira ERROR e sai da fila. Singleton do Worker (o despachante é criado a cada ciclo).
/// </summary>
public sealed class WebhookEventFailureTracker
{
    /// <summary><c>MAX_EVENT_PROCESSING_FAILURES</c>.</summary>
    public const int MaxFailures = 5;

    private readonly ConcurrentDictionary<int, int> _failures = new();

    /// <summary>A contagem desta falha (as anteriores + 1), sem gravar.</summary>
    public int Next(int eventId) => (_failures.TryGetValue(eventId, out var count) ? count : 0) + 1;

    public void Set(int eventId, int failures) => _failures[eventId] = failures;

    public void Clear(int eventId) => _failures.TryRemove(eventId, out _);
}

/// <summary>
/// Despachante de webhooks (o <c>WebhookDispatcherWorker</c> do Node de 30/11, padrão Outbox) — um ciclo:
/// <list type="number">
/// <item><b>Recuperação</b>: entregas IN_FLIGHT reservadas há mais de <c>WEBHOOK_WORKER_IN_FLIGHT_TIMEOUT_MS</c> (queda no meio do envio) voltam para
/// RETRY_SCHEDULED vencida, com o motivo.</item>
/// <item><b>Fase A</b>: eventos RECORDED não processados → sem BU, JSON inválido ou sem o envelope canônico (<c>eventId</c> texto) = IGNORED com o
/// motivo; senão as assinaturas ativas do tipo na BU, filtradas por <c>status_filter</c>/<c>filter_json</c> contra o <c>data</c> do envelope, ganham uma
/// entrega PENDING cada (chave <c>&lt;event_id&gt;_&lt;subscription_id&gt;</c>, idempotente) e o evento recebe <c>processed_at</c>. Evento que falha
/// <see cref="WebhookEventFailureTracker.MaxFailures"/> vezes seguidas = ERROR (não bloqueia mais o lote).</item>
/// <item><b>Fase B</b>: entregas PENDING ou RETRY_SCHEDULED vencidas, reservadas uma a uma (IN_FLIGHT atômico) → assinatura (excluída = FAILED; inativa
/// = CANCELED sem envio), destino conferido de novo (bloqueado = FAILED), segredo (não decifra = DEAD_LETTER sem tentativa), envio assinado sem seguir
/// redirecionamento, tentativa registrada e o desfecho: 2xx/409 = DELIVERED; destino recusado na conexão = FAILED; 400/401/403/422 = FAILED; tentativas
/// esgotadas = DEAD_LETTER; senão RETRY_SCHEDULED com o próximo horário (<see cref="WebhookRetryPolicy"/>).</item>
/// </list>
/// Erro num evento ou numa entrega fica no log e o ciclo segue. Desligamento no meio do envio devolve a entrega para a fila (PENDING).
/// </summary>
public sealed class WebhookDispatcher(
    IWebhookDispatchStore store,
    WebhookHttpClient http,
    WebhookTargetGuard guard,
    WebhookSecretCrypto crypto,
    WebhookEventFailureTracker eventFailures,
    IClock clock,
    ILogger<WebhookDispatcher> logger)
{
    public const string IgnoredMissingBu = "Ignored by WebhookDispatcher: missing business_unit_id";
    public const string IgnoredInvalidJson = "Ignored by WebhookDispatcher: invalid payload_json";
    public const string IgnoredLegacy = "Ignored by WebhookDispatcher: legacy payload without canonical envelope (missing eventId)";

    /// <summary>Motivo do destino recusado sem mensagem (o <c>'URL de destino não permitida'</c> do Node).</summary>
    public const string DestinoNaoPermitido = "URL de destino não permitida";

    /// <summary>O <c>Math.random()</c> da dispersão (<c>jitterPercent</c>); os testes fixam.</summary>
    public Func<double> Random { get; set; } = System.Random.Shared.NextDouble;

    /// <summary>
    /// <c>runCycle</c>: recuperação das entregas presas em IN_FLIGHT, fase A e fase B (cada uma com o próprio tratamento de erro: falha numa não impede
    /// as outras); devolve quantos eventos o ciclo leu e quantas entregas reservou.
    /// </summary>
    public async Task<(int Processed, int Dispatched)> RunCycleAsync(int batchSize, int inFlightTimeoutMs, CancellationToken cancellationToken = default)
    {
        var recovered = 0;
        var processed = 0;
        var dispatched = 0;
        try
        {
            recovered = await RecoverStuckDeliveriesAsync(inFlightTimeoutMs, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            store.DiscardChanges();
            logger.LogError(ex, "[WebhookWorker] recoverStuckDeliveries error");
        }
        try
        {
            processed = await ProcessNewEventsAsync(batchSize, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[WebhookWorker] processNewEvents error");
        }
        try
        {
            dispatched = await DispatchPendingDeliveriesAsync(batchSize, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[WebhookWorker] dispatchPendingDeliveries error");
        }
        if (recovered > 0) logger.LogWarning("[WebhookWorker] {Recovered} delivery(ies) stuck in IN_FLIGHT rescheduled", recovered);
        if (processed > 0 || dispatched > 0)
            logger.LogInformation("[WebhookWorker] Cycle: {Processed} event(s) processed, {Dispatched} delivery(ies) dispatched", processed, dispatched);
        return (processed, dispatched);
    }

    /// <summary><c>recoverStuckDeliveries</c>: IN_FLIGHT com <c>updated_at</c> anterior a agora − <paramref name="inFlightTimeoutMs"/> → RETRY_SCHEDULED vencida agora.</summary>
    public Task<int> RecoverStuckDeliveriesAsync(int inFlightTimeoutMs, CancellationToken cancellationToken = default)
    {
        var now = clock.Now;
        return store.RecoverStuckInFlightAsync(now.AddMilliseconds(-inFlightTimeoutMs), now, cancellationToken);
    }

    /// <summary>Fase A (<c>processNewEvents</c>).</summary>
    public async Task<int> ProcessNewEventsAsync(int batchSize, CancellationToken cancellationToken = default)
    {
        var events = await store.ListRecordedEventsAsync(batchSize, cancellationToken);
        foreach (var domainEvent in events)
        {
            try
            {
                await ProcessEventAsync(domainEvent, cancellationToken);
                eventFailures.Clear(domainEvent.Id);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                store.DiscardChanges();
                logger.LogError(ex, "[WebhookWorker] Error processing domain_event {EventId}", domainEvent.EventId);
                // Marca e segue: depois de N falhas seguidas o evento sai da fila (ERROR, com o motivo) e não bloqueia mais o lote.
                var failures = eventFailures.Next(domainEvent.Id);
                if (failures < WebhookEventFailureTracker.MaxFailures)
                {
                    eventFailures.Set(domainEvent.Id, failures);
                    continue;
                }
                try
                {
                    await store.MarkEventErrorAsync(domainEvent.Id, WebhookMessages.EventoComErro(failures, ex.Message), clock.Now, cancellationToken);
                    eventFailures.Clear(domainEvent.Id);
                }
                catch (Exception markEx) when (markEx is not OperationCanceledException)
                {
                    store.DiscardChanges();
                    logger.LogError(markEx, "[WebhookWorker] Could not mark domain_event {EventId} as ERROR", domainEvent.EventId);
                }
            }
        }
        return events.Count;
    }

    private async Task ProcessEventAsync(RecordedDomainEvent domainEvent, CancellationToken cancellationToken)
    {
        if (domainEvent.BusinessUnitId is not { } businessUnitId)
        {
            logger.LogWarning("[WebhookWorker] event {EventId}: missing business_unit_id — ignoring", domainEvent.EventId);
            await store.MarkEventIgnoredAsync(domainEvent.Id, IgnoredMissingBu, clock.Now, cancellationToken);
            return;
        }

        JsonDocument envelope;
        try
        {
            envelope = JsonDocument.Parse(domainEvent.PayloadJson);
        }
        catch (JsonException)
        {
            logger.LogWarning("[WebhookWorker] event {EventId}: invalid JSON in payload_json — ignoring", domainEvent.EventId);
            await store.MarkEventIgnoredAsync(domainEvent.Id, IgnoredInvalidJson, clock.Now, cancellationToken);
            return;
        }

        using (envelope)
        {
            var root = envelope.RootElement;
            if (!NodeCompat.IsTruthy(root) || JsJson.Get(root, "eventId") is not { ValueKind: JsonValueKind.String })
            {
                logger.LogWarning("[WebhookWorker] event {EventId}: legacy payload (no eventId) — ignoring", domainEvent.EventId);
                await store.MarkEventIgnoredAsync(domainEvent.Id, IgnoredLegacy, clock.Now, cancellationToken);
                return;
            }

            var data = JsJson.Get(root, "data") is { ValueKind: not JsonValueKind.Null } value ? value : (JsonElement?)null;
            var subscriptions = (await store.ListActiveSubscriptionsAsync(domainEvent.EventType, businessUnitId, cancellationToken))
                .Where(s => !NodeCompat.IsTruthy(data)
                            || (WebhookSubscriptionFilters.MatchesStatusFilter(s.StatusFilter, data!.Value)
                                && WebhookSubscriptionFilters.MatchesFilterJson(s.FilterJson, data!.Value)))
                .ToList();

            foreach (var subscription in subscriptions)
            {
                await store.CreateDeliveryIdempotentAsync(new WebhookDelivery
                {
                    SubscriptionId = subscription.Id,
                    BusinessUnitId = businessUnitId,
                    DomainEventId = domainEvent.Id,
                    EventId = domainEvent.EventId,
                    EventType = domainEvent.EventType,
                    PayloadJson = domainEvent.PayloadJson,
                    PayloadSchemaVersion = domainEvent.SchemaVersion ?? "1.0",
                    Status = WebhookDeliveryStatus.Pending,
                    AttemptsCount = 0,
                    CorrelationId = domainEvent.CorrelationId,
                    IdempotencyKey = $"{domainEvent.EventId}_{subscription.Id.ToString(CultureInfo.InvariantCulture)}",
                }, cancellationToken);
            }
            await store.MarkEventProcessedAsync(domainEvent.Id, clock.Now, cancellationToken);
        }
    }

    /// <summary>
    /// Fase B (<c>dispatchPendingDeliveries</c>): o retrato das vencidas e a reserva atômica de cada uma antes do envio; devolve quantas este
    /// despachante reservou (a reservada por outro despachante não conta).
    /// </summary>
    public async Task<int> DispatchPendingDeliveriesAsync(int batchSize, CancellationToken cancellationToken = default)
    {
        var ids = await store.ListDueDeliveryIdsAsync(clock.Now, batchSize, cancellationToken);
        var dispatched = 0;
        foreach (var id in ids)
        {
            try
            {
                if (await store.ClaimDeliveryAsync(id, clock.Now, cancellationToken) is not { } delivery) continue;
                dispatched++;
                await DispatchDeliveryAsync(delivery, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                store.DiscardChanges();
                logger.LogError(ex, "[WebhookWorker] Error dispatching delivery {DeliveryId}", id);
            }
        }
        return dispatched;
    }

    /// <summary><c>dispatchDelivery</c> de uma entrega já reservada (IN_FLIGHT; a linha atual, lida depois da reserva).</summary>
    public async Task DispatchDeliveryAsync(WebhookDelivery delivery, CancellationToken cancellationToken = default)
    {
        var subscription = await store.FindSubscriptionForDispatchAsync(delivery.SubscriptionId, cancellationToken);
        if (subscription is null)
        {
            await MarkFailedAsync(delivery.Id, delivery.AttemptsCount, WebhookMessages.AssinaturaNaoEncontrada, cancellationToken);
            await RespostaOeAsync(delivery, entregue: false, cancellationToken);
            return;
        }

        // Assinatura inativada com a entrega já na fila: não envia (o Node de 30/11; antes enviava mesmo assim).
        if (!subscription.IsActive)
        {
            await store.UpdateDeliveryAsync(delivery.Id, d =>
            {
                d.Status = WebhookDeliveryStatus.Canceled;
                d.AttemptsCount = delivery.AttemptsCount;
                d.LastError = WebhookMessages.AssinaturaInativa;
            }, cancellationToken);
            return;
        }

        // Destino conferido de novo a cada tentativa (DNS trocado depois da inclusão): bloqueado nunca vai dar certo — falha definitiva.
        if (await guard.CheckAsync(subscription.TargetUrl, cancellationToken) is { } blocked)
        {
            await MarkFailedAsync(delivery.Id, delivery.AttemptsCount, blocked, cancellationToken);
            await RespostaOeAsync(delivery, entregue: false, cancellationToken);
            return;
        }

        // Segredo que não decifra (chave ausente/trocada ou valor corrompido): falha de configuração, nunca dá certo sozinha — letra morta na hora,
        // sem tentativa registrada (nada foi enviado). Antes era tentado de novo até a letra morta.
        string secret;
        try
        {
            secret = crypto.Decrypt(subscription.SecretEncrypted); // em memória; nunca vai para log
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await store.UpdateDeliveryAsync(delivery.Id, d =>
            {
                d.Status = WebhookDeliveryStatus.DeadLetter;
                d.AttemptsCount = delivery.AttemptsCount;
                d.LastError = WebhookMessages.SegredoIlegivel;
            }, cancellationToken);
            await RespostaOeAsync(delivery, entregue: false, cancellationToken);
            return;
        }

        // x-bi-timestamp = quando esta tentativa saiu (toISOString), não a hora do evento (que vai no corpo).
        var dispatchedAt = clock.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        WebhookHttpResult result;
        try
        {
            result = await http.SendAsync(new WebhookRequest(subscription.TargetUrl, subscription.HttpMethod, subscription.HeadersJson, secret,
                subscription.TimeoutMs, delivery.PayloadJson, delivery.EventId, delivery.EventType, delivery.PayloadSchemaVersion, delivery.CorrelationId,
                delivery.IdempotencyKey, dispatchedAt), cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Desligamento do Worker no meio do envio: a entrega volta para a fila (não fica presa em IN_FLIGHT até a recuperação).
            await store.UpdateDeliveryAsync(delivery.Id, d => d.Status = WebhookDeliveryStatus.Pending, CancellationToken.None);
            throw;
        }
        catch (Exception ex)
        {
            result = WebhookHttpResult.BeforeSend(ex.Message);
        }

        var attempts = delivery.AttemptsCount + 1;
        await store.AddAttemptAsync(new WebhookDeliveryAttempt
        {
            DeliveryId = delivery.Id,
            AttemptNumber = attempts,
            RequestUrl = subscription.TargetUrl,
            RequestHeadersMasked = result.RequestHeadersMaskedJson,
            ResponseStatus = result.ResponseStatus,
            ResponseHeadersMasked = result.ResponseHeadersMaskedJson,
            ResponseBodyTruncated = string.IsNullOrEmpty(result.ResponseBodyTruncated) ? null : result.ResponseBodyTruncated,
            DurationMs = result.DurationMs,
            RetryAfterMs = result.RetryAfterMs,
            ErrorMessage = result.ErrorMessage,
            CreatedAt = clock.Now,
        }, cancellationToken);

        // Destino recusado na conexão (o nome passou a resolver para endereço bloqueado): nada foi enviado — falha definitiva.
        if (result.BlockedTarget)
        {
            await MarkFailedAsync(delivery.Id, attempts, result.ErrorMessage ?? DestinoNaoPermitido, cancellationToken);
            await RespostaOeAsync(delivery, entregue: false, cancellationToken);
            return;
        }

        if (WebhookRetryPolicy.IsSuccess(result.ResponseStatus))
        {
            await store.UpdateDeliveryAsync(delivery.Id, d =>
            {
                d.Status = WebhookDeliveryStatus.Delivered;
                d.AttemptsCount = attempts;
                d.DispatchedAt = clock.Now;
                d.LastError = null;
            }, cancellationToken);
            await RespostaOeAsync(delivery, entregue: true, cancellationToken);
            return;
        }

        if (WebhookRetryPolicy.IsDefinitiveFailure(result.ResponseStatus))
        {
            await MarkFailedAsync(delivery.Id, attempts, $"HTTP {result.ResponseStatus}", cancellationToken);
            await RespostaOeAsync(delivery, entregue: false, cancellationToken);
            return;
        }

        var lastError = result.ErrorMessage ?? $"HTTP {(result.ResponseStatus is { } status ? status.ToString(CultureInfo.InvariantCulture) : "unknown")}";
        if (!WebhookRetryPolicy.ShouldRetry(result.ResponseStatus, attempts, subscription.MaxRetries))
        {
            await store.UpdateDeliveryAsync(delivery.Id, d =>
            {
                d.Status = WebhookDeliveryStatus.DeadLetter;
                d.AttemptsCount = attempts;
                d.LastError = lastError;
            }, cancellationToken);
            await RespostaOeAsync(delivery, entregue: false, cancellationToken);
            return;
        }

        var nextRetryAt = WebhookRetryPolicy.NextRetryAt(clock.Now, attempts, subscription.RetryStrategyJson, result.RetryAfterMs, Random);
        await store.UpdateDeliveryAsync(delivery.Id, d =>
        {
            d.Status = WebhookDeliveryStatus.RetryScheduled;
            d.AttemptsCount = attempts;
            d.NextRetryAt = nextRetryAt;
            d.LastError = lastError;
        }, cancellationToken);
    }

    /// <summary>
    /// Bloco B14 (ABI-04): a entrega de uma resposta ao OE (<c>conciliacao.*</c>) atualiza a situação da resposta na solicitação — Aceita pelo middleware
    /// (2xx/409) ou Falha na entrega (tentativas esgotadas ou falha definitiva). Falha aqui não desfaz a entrega (só o log).
    /// </summary>
    private async Task RespostaOeAsync(WebhookDelivery delivery, bool entregue, CancellationToken cancellationToken)
    {
        if (delivery.EventType is EstadoDiario.EstadoDiarioMessages.EventoEstado or EstadoDiario.EstadoDiarioMessages.EventoCarga)
        {
            // Bloco B15 (ABI-15): a entrega do lote do estado diário ou da carga inicial.
            try
            {
                await store.AtualizarLoteEstadoAsync(delivery.EventId, entregue, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                store.DiscardChanges();
                logger.LogError(ex, "[WebhookWorker] Could not update the daily state batch of event {EventId}", delivery.EventId);
            }
            return;
        }
        if (!SolicitacoesOe.SolicitacaoOeEventos.EhResposta(delivery.EventType)) return;
        try
        {
            await store.AtualizarRespostaOeAsync(delivery.EventId, entregue, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            store.DiscardChanges();
            logger.LogError(ex, "[WebhookWorker] Could not update the OE response of event {EventId}", delivery.EventId);
        }
    }

    private Task MarkFailedAsync(int id, int attempts, string error, CancellationToken cancellationToken) =>
        store.UpdateDeliveryAsync(id, d =>
        {
            d.Status = WebhookDeliveryStatus.Failed;
            d.AttemptsCount = attempts;
            d.LastError = error;
        }, cancellationToken);
}
