using Techub.BaseInstalada.Api.Security;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Techub.BaseInstalada.Application.Webhooks;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Api.Responses;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Administração dos webhooks (WebhookController do Node de 30/11): assinaturas, entregas, saúde do despachante e catálogo de eventos, na BU ativa, com
/// <c>webhook_events:read|create|update|delete</c>. Como o Node: respostas de sucesso com a mensagem "Success" (a inclusão responde 201
/// <c>{ success, data }</c>, fora do envelope); validações do controller e "não encontrada" pelo <c>sendError</c> (código BAD_REQUEST, também no 404);
/// erros dos services pelo <c>sendWebhookError</c> (4xx no campo, VALIDATION_ERROR; chave de cifra = 500 com a mensagem); id da rota pelo
/// <c>parseInt</c> (NaN = 400 "ID inválido."). Erro inesperado = 500 "Erro interno no servidor. Tente novamente." com o código INTERNAL_ERROR.
/// </summary>
[Route("api/v1/webhooks")]
public sealed partial class WebhooksController(WebhookSubscriptionService subscriptions, WebhookDeliveryService deliveries, IClock clock) : ApiControllerBase
{
    private const string Module = "webhook_events";

    private IActionResult InvalidId() => Failure(StatusCodes.Status400BadRequest, WebhookMessages.IdInvalido, ApiErrorCodes.BadRequest);

    private IActionResult BadRequestMessage(string message) => Failure(StatusCodes.Status400BadRequest, message, ApiErrorCodes.BadRequest);

    /// <summary><c>parseInt(req.params.id, 10)</c>: NaN = inválido; número fora do <c>int</c> = nunca casa.</summary>
    private static (bool Valid, int? Id) ParseId(string raw)
    {
        var number = NodeCompat.JsParseInt(raw);
        if (double.IsNaN(number)) return (false, null);
        return (true, number is >= int.MinValue and <= int.MaxValue ? (int)number : null);
    }

    /// <summary><c>parseInt(x) || padrão</c> da página e do tamanho.</summary>
    private static long PageNumber(string? raw, long defaultValue)
    {
        var number = NodeCompat.JsParseInt(raw);
        return double.IsNaN(number) || number == 0 ? defaultValue : (long)Math.Clamp(number, long.MinValue / 2, long.MaxValue / 2);
    }

    /// <summary>O <c>req.body</c> como campos (lista ou corpo vazio = nenhum campo; chave repetida = a última, como o <c>JSON.parse</c>).</summary>
    private static WebhookSubscriptionBody Fields(JsonElement? body)
    {
        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (body is { ValueKind: JsonValueKind.Object } json)
            foreach (var property in json.EnumerateObject()) fields[property.Name] = property.Value;
        return new WebhookSubscriptionBody(fields);
    }

    // ── Assinaturas ──────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>GET /api/v1/webhooks/subscriptions — <c>page</c>, <c>pageSize</c> (até 100), <c>isActive</c> ("true" = ativas; outro valor = inativas), <c>eventType</c> (contém).</summary>
    [HttpGet("subscriptions")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(WebhookMessages.ErroInterno)]
    public async Task<IActionResult> ListSubscriptions([FromQuery] string? page, [FromQuery] string? pageSize, [FromQuery] string? isActive,
        [FromQuery] string? eventType, CancellationToken cancellationToken)
    {
        var query = new WebhookSubscriptionListQuery(PageNumber(page, 1), PageNumber(pageSize, 20), isActive is null ? null : isActive == "true", eventType);
        return Success(await subscriptions.ListAsync(query, cancellationToken), WebhookMessages.Sucesso);
    }

    /// <summary>POST /api/v1/webhooks/subscriptions — 201 <c>{ success: true, data }</c> (sem <c>message</c> nem <c>metadata</c>, como o Node).</summary>
    [HttpPost("subscriptions")]
    [RequirePermission(Module, PermissionAction.Create)]
    [ErrorFallback(WebhookMessages.ErroInterno)]
    public async Task<IActionResult> CreateSubscription([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken)
    {
        if (StrictJsonBody.IsRejected(body)) return Failure(StatusCodes.Status400BadRequest, StrictJsonBody.InvalidMessage, ApiErrorCodes.InvalidJson);
        var fields = Fields(body);
        if (fields["name"] is not { ValueKind: JsonValueKind.String } name || NodeCompat.JsTrim(name.GetString()!).Length == 0)
            return BadRequestMessage(WebhookMessages.NomeObrigatorio);
        if (fields["eventType"] is not { ValueKind: JsonValueKind.String } eventType || eventType.GetString()!.Length == 0)
            return BadRequestMessage(WebhookMessages.EventTypeObrigatorio);
        if (fields["targetUrl"] is not { ValueKind: JsonValueKind.String } targetUrl || targetUrl.GetString()!.Length == 0)
            return BadRequestMessage(WebhookMessages.TargetUrlObrigatoria);
        if (fields["secret"] is not { ValueKind: JsonValueKind.String } secret || NodeCompat.JsTrim(secret.GetString()!).Length == 0)
            return BadRequestMessage(WebhookMessages.SecretObrigatorio);

        var result = await subscriptions.CreateAsync(fields, cancellationToken);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, new CreatedResponse(true, result.Value)) : Failure(result.Error!);
    }

    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Webhooks.WebhookSubscription))]
    [HttpGet("subscriptions/{id}")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(WebhookMessages.ErroInterno)]
    public async Task<IActionResult> GetSubscription(string id, CancellationToken cancellationToken)
    {
        var (valid, key) = ParseId(id);
        return valid ? FromResult(await subscriptions.GetAsync(key, cancellationToken), WebhookMessages.Sucesso) : InvalidId();
    }

    /// <summary>PUT /api/v1/webhooks/subscriptions/:id — só os campos enviados; <c>secret</c> só quando vier preenchido.</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Webhooks.WebhookSubscription))]
    [HttpPut("subscriptions/{id}")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback(WebhookMessages.ErroInterno)]
    public async Task<IActionResult> UpdateSubscription(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? body,
        CancellationToken cancellationToken)
    {
        var (valid, key) = ParseId(id);
        if (!valid) return InvalidId();
        if (StrictJsonBody.IsRejected(body)) return Failure(StatusCodes.Status400BadRequest, StrictJsonBody.InvalidMessage, ApiErrorCodes.InvalidJson);
        return FromResult(await subscriptions.UpdateAsync(key, Fields(body), cancellationToken), WebhookMessages.Sucesso);
    }

    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Webhooks.WebhookSubscription))]
    [HttpPatch("subscriptions/{id}/toggle")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback(WebhookMessages.ErroInterno)]
    public async Task<IActionResult> ToggleSubscription(string id, CancellationToken cancellationToken)
    {
        var (valid, key) = ParseId(id);
        return valid ? FromResult(await subscriptions.ToggleAsync(key, cancellationToken), WebhookMessages.Sucesso) : InvalidId();
    }

    /// <summary>DELETE /api/v1/webhooks/subscriptions/:id — exclusão lógica; <c>{ deleted: true }</c>.</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Webhooks.WebhookSubscription))]
    [HttpDelete("subscriptions/{id}")]
    [RequirePermission(Module, PermissionAction.Delete)]
    [ErrorFallback(WebhookMessages.ErroInterno)]
    public async Task<IActionResult> DeleteSubscription(string id, CancellationToken cancellationToken)
    {
        var (valid, key) = ParseId(id);
        if (!valid) return InvalidId();
        var result = await subscriptions.DeleteAsync(key, cancellationToken);
        return result.IsSuccess ? Success(new DeletedResponse(true), WebhookMessages.Sucesso) : Failure(result.Error!);
    }

    // ── Entregas ─────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// GET /api/v1/webhooks/deliveries — <c>page</c>, <c>pageSize</c>, <c>status</c>, <c>eventType</c> (contém), <c>subscriptionId</c>, <c>correlationId</c>,
    /// <c>createdAtFrom</c>/<c>createdAtTo</c> (o <c>new Date(texto)</c> do Node; data inválida = nenhuma linha) e <c>search</c> (a busca única: contém no
    /// tipo do evento, no ID do evento ou no nome da assinatura).
    /// </summary>
    [HttpGet("deliveries")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(WebhookMessages.ErroInterno)]
    public async Task<IActionResult> ListDeliveries([FromQuery] string? page, [FromQuery] string? pageSize, [FromQuery] string? status,
        [FromQuery] string? eventType, [FromQuery] string? subscriptionId, [FromQuery] string? correlationId, [FromQuery] string? createdAtFrom,
        [FromQuery] string? createdAtTo, [FromQuery] string? search, CancellationToken cancellationToken)
    {
        var subscription = string.IsNullOrEmpty(subscriptionId) ? double.NaN : NodeCompat.JsParseInt(subscriptionId);
        var from = string.IsNullOrEmpty(createdAtFrom) ? (Valid: true, Local: (DateTime?)null) : JsDate(createdAtFrom);
        var to = string.IsNullOrEmpty(createdAtTo) ? (Valid: true, Local: (DateTime?)null) : JsDate(createdAtTo);
        var query = new WebhookDeliveryListQuery(PageNumber(page, 1), PageNumber(pageSize, 20), status, eventType,
            double.IsNaN(subscription) || subscription is < int.MinValue or > int.MaxValue ? null : (int)subscription, correlationId, from.Local, to.Local,
            !from.Valid || !to.Valid) { Search = string.IsNullOrWhiteSpace(search) ? null : search.Trim() };
        return Success(await deliveries.ListAsync(query, cancellationToken), WebhookMessages.Sucesso);
    }

    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Webhooks.WebhookDelivery))]
    [HttpGet("deliveries/{id}")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(WebhookMessages.ErroInterno)]
    public async Task<IActionResult> GetDelivery(string id, CancellationToken cancellationToken)
    {
        var (valid, key) = ParseId(id);
        return valid ? FromResult(await deliveries.GetAsync(key, cancellationToken), WebhookMessages.Sucesso) : InvalidId();
    }

    /// <summary>POST /api/v1/webhooks/deliveries/:id/retry — FAILED/DEAD_LETTER volta para PENDING; <c>{ queued: true }</c>.</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Webhooks.WebhookDelivery))]
    [HttpPost("deliveries/{id}/retry")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback(WebhookMessages.ErroInterno)]
    public async Task<IActionResult> RetryDelivery(string id, CancellationToken cancellationToken)
    {
        var (valid, key) = ParseId(id);
        if (!valid) return InvalidId();
        var result = await deliveries.RetryAsync(key, cancellationToken);
        return result.IsSuccess ? Success(new QueuedResponse(true), WebhookMessages.Sucesso) : Failure(result.Error!);
    }

    /// <summary>POST /api/v1/webhooks/deliveries/:id/cancel — PENDING/RETRY_SCHEDULED vira CANCELED; <c>{ canceled: true }</c>.</summary>
    [IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Webhooks.WebhookDelivery))]
    [HttpPost("deliveries/{id}/cancel")]
    [RequirePermission(Module, PermissionAction.Update)]
    [ErrorFallback(WebhookMessages.ErroInterno)]
    public async Task<IActionResult> CancelDelivery(string id, CancellationToken cancellationToken)
    {
        var (valid, key) = ParseId(id);
        if (!valid) return InvalidId();
        var result = await deliveries.CancelAsync(key, cancellationToken);
        return result.IsSuccess ? Success(new CanceledResponse(true), WebhookMessages.Sucesso) : Failure(result.Error!);
    }

    // ── Saúde e catálogo ─────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>GET /api/v1/webhooks/health — <c>{ worker_enabled, worker_running, deliveries }</c>.</summary>
    [HttpGet("health")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(WebhookMessages.ErroInterno)]
    public async Task<IActionResult> Health(CancellationToken cancellationToken) =>
        Success(await deliveries.HealthAsync(cancellationToken), WebhookMessages.Sucesso);

    /// <summary>GET /api/v1/webhooks/event-catalog — os tipos que uma assinatura pode escolher.</summary>
    [HttpGet("event-catalog")]
    [RequirePermission(Module, PermissionAction.Read)]
    public IActionResult EventCatalog() => Success(WebhookDeliveryService.EventCatalog(), WebhookMessages.Sucesso);

    /// <summary>
    /// <c>new Date(texto)</c> do Node, no horário de São Paulo (como o mysql2 grava a data no filtro): só a data ("AAAA-MM-DD") = meia-noite UTC; data e
    /// hora ISO com fuso = o instante; sem fuso = horário local do servidor Node (São Paulo); outros formatos pelo leitor do .NET. Inválida = Valid falso.
    /// </summary>
    private (bool Valid, DateTime? Local) JsDate(string text)
    {
        var value = text.Trim();
        DateTimeOffset instant;
        var dateOnly = IsoDateOnly().Match(value);
        if (dateOnly.Success)
        {
            var year = int.Parse(dateOnly.Groups[1].Value, CultureInfo.InvariantCulture);
            var month = dateOnly.Groups[2].Success ? int.Parse(dateOnly.Groups[2].Value, CultureInfo.InvariantCulture) : 1;
            var day = dateOnly.Groups[3].Success ? int.Parse(dateOnly.Groups[3].Value, CultureInfo.InvariantCulture) : 1;
            if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(Math.Max(year, 1), month)) return (false, null);
            instant = new DateTimeOffset(year, month, day, 0, 0, 0, TimeSpan.Zero);
        }
        else if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var parsed))
        {
            instant = HasZone().IsMatch(value) ? parsed : new DateTimeOffset(parsed.DateTime, clock.UtcOffset);
        }
        else
        {
            return (false, null);
        }
        return (true, DateTime.SpecifyKind(instant.UtcDateTime + clock.UtcOffset, DateTimeKind.Unspecified));
    }

    [GeneratedRegex(@"^(\d{4})(?:-(\d{2})(?:-(\d{2}))?)?$")]
    private static partial Regex IsoDateOnly();

    [GeneratedRegex(@"(Z|[+-]\d{2}:?\d{2}|GMT|UTC)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex HasZone();

    private sealed record CreatedResponse(bool Success, WebhookSubscriptionDto Data);

    private sealed record DeletedResponse(bool Deleted);

    private sealed record QueuedResponse(bool Queued);

    private sealed record CanceledResponse(bool Canceled);
}
