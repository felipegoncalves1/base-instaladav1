using Techub.BaseInstalada.Api.Security;
using Microsoft.AspNetCore.Mvc;
using Techub.BaseInstalada.Application.Eventos;
using Techub.Core.Api.Authorization;
using Techub.Core.Api.Controllers;
using Techub.Core.Api.Errors;
using Techub.Core.Application.Authorization;
using Techub.Core.Application.Json;

namespace Techub.BaseInstalada.Api.Controllers;

/// <summary>
/// Consulta dos eventos de domínio (DomainEventsController do Node), permissão <c>eventos_dominio:read</c>. Erros com os códigos próprios
/// do Node (<c>DOMAIN_EVENT_NOT_FOUND</c>, <c>DOMAIN_EVENT_ACCESS_DENIED</c>...): erro de regra (4xx) mantém mensagem e código; o inesperado
/// sai com a mensagem e o código da rota (<c>DOMAIN_EVENTS_LIST_ERROR</c>...), sem texto técnico — o <c>fail()</c> do Node desde 30/11.
/// </summary>
[Route("api/v1/domain-events")]
[IsolamentoEmpresa(typeof(Techub.BaseInstalada.Domain.Eventos.DomainEvent))]
public sealed class DomainEventsController(DomainEventQueryService events) : ApiControllerBase
{
    private const string Module = "eventos_dominio";

    /// <summary>GET /api/v1/domain-events — filtros, página (padrão 1) e tamanho (padrão 20, até 100).</summary>
    [HttpGet]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(DomainEventQueryMessages.ListarErro, Code = DomainEventQueryMessages.ListErrorCode)]
    public async Task<IActionResult> List(
        [FromQuery] string? page, [FromQuery] string? pageSize, [FromQuery] string? eventType, [FromQuery] string? aggregateType,
        [FromQuery] string? aggregateId, [FromQuery] string? clienteId, [FromQuery] string? projetoId, [FromQuery] string? contratoId,
        [FromQuery] string? ativoId, [FromQuery] string? cicloId, [FromQuery] string? localidadeId, [FromQuery] string? actorUserId,
        [FromQuery] string? source, [FromQuery] string? status, [FromQuery] string? occurredAtFrom, [FromQuery] string? occurredAtTo,
        CancellationToken cancellationToken)
    {
        var query = new DomainEventListQuery(page, pageSize, eventType, aggregateType, aggregateId, clienteId, projetoId, contratoId, ativoId,
            cicloId, localidadeId, actorUserId, source, status, occurredAtFrom, occurredAtTo);
        return Success(await events.ListAsync(query, cancellationToken), DomainEventQueryMessages.Listados);
    }

    /// <summary>GET /api/v1/domain-events/:id(\d+) — só dígitos (outro texto não é esta rota: 404 "Rota não encontrada.").</summary>
    [HttpGet("{id:regex(^[[0-9]]+$)}")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(DomainEventQueryMessages.CarregarErro, Code = DomainEventQueryMessages.DetailErrorCode)]
    public async Task<IActionResult> Get(string id, CancellationToken cancellationToken)
    {
        // Number("000123") = 123; número grande demais para um id nunca casa.
        var eventId = int.TryParse(id.TrimStart('0') is { Length: > 0 } digits ? digits : "0", out var value) ? value : (int?)null;
        return FromResult(await events.GetAsync(eventId, cancellationToken), DomainEventQueryMessages.Carregado);
    }

    /// <summary>
    /// GET /api/v1/domain-events/entity/:aggregateType/:aggregateId — até 500 eventos do agregado na BU ativa, com o escopo por projeto;
    /// id que não é inteiro positivo = 200 com lista vazia.
    /// </summary>
    [SemIsolamentoEmpresa("Agregado de tipo variável; a consulta filtra os eventos pela empresa da sessão.")]
    [HttpGet("entity/{aggregateType}/{aggregateId}")]
    [RequirePermission(Module, PermissionAction.Read)]
    [ErrorFallback(DomainEventQueryMessages.BuscarErro, Code = DomainEventQueryMessages.AggregateErrorCode)]
    public async Task<IActionResult> ByAggregate(string aggregateType, string aggregateId, CancellationToken cancellationToken)
    {
        var number = NodeCompat.JsNumber(aggregateId);
        int? id = number is >= int.MinValue and <= int.MaxValue && Math.Floor(number) == number ? (int)number : null;
        return Success(await events.ByAggregateAsync(aggregateType, id, cancellationToken), DomainEventQueryMessages.DaEntidade);
    }
}
