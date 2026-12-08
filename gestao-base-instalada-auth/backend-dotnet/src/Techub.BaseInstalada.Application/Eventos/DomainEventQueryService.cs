using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Techub.BaseInstalada.Application.Acesso;
using Techub.BaseInstalada.Domain.Eventos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;
using Techub.Core.Application.Security;

namespace Techub.BaseInstalada.Application.Eventos;

/// <summary>Mensagens e códigos do DomainEventsController do Node.</summary>
public static class DomainEventQueryMessages
{
    public const string Listados = "Eventos de domínio listados.";
    public const string Carregado = "Evento carregado.";
    public const string DaEntidade = "Eventos da entidade carregados.";
    public const string NaoEncontrado = "Evento não encontrado.";
    public const string AcessoNegado = "Acesso não autorizado a este evento.";
    public const string ListarErro = "Erro ao listar eventos.";
    public const string CarregarErro = "Erro ao carregar evento.";
    public const string BuscarErro = "Erro ao buscar eventos.";

    public const string ListErrorCode = "DOMAIN_EVENTS_LIST_ERROR";
    public const string DetailErrorCode = "DOMAIN_EVENT_DETAIL_ERROR";
    public const string AggregateErrorCode = "DOMAIN_EVENTS_AGGREGATE_ERROR";
    public const string NotFoundCode = "DOMAIN_EVENT_NOT_FOUND";
    public const string AccessDeniedCode = "DOMAIN_EVENT_ACCESS_DENIED";
}

/// <summary>Item da listagem (as colunas do <c>listEvents</c>, sem payload).</summary>
public sealed record DomainEventListItemDto(
    int Id,
    string EventId,
    string EventType,
    string SchemaVersion,
    string AggregateType,
    int? AggregateId,
    int? BusinessUnitId,
    int? ClienteId,
    int? ProjetoId,
    int? ContratoId,
    int? AtivoId,
    int? CicloId,
    int? LocalidadeId,
    int? ActorUserId,
    string ActorType,
    string Source,
    DateTime OccurredAt,
    string Status);

/// <summary>Evento inteiro (<c>select *</c>: todas as colunas de <c>domain_events</c>, na ordem da tabela).</summary>
public sealed record DomainEventDto(
    int Id,
    string EventId,
    string EventType,
    string SchemaVersion,
    string AggregateType,
    int? AggregateId,
    int? BusinessUnitId,
    int? ClienteId,
    int? ProjetoId,
    int? ContratoId,
    int? AtivoId,
    int? CicloId,
    int? LocalidadeId,
    int? ActorUserId,
    string ActorType,
    string Source,
    string? CorrelationId,
    string? CausationId,
    string? PayloadJson,
    string? MetadataJson,
    DateTime OccurredAt,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? ProcessedAt,
    string Status,
    string? ErrorMessage)
{
    public static DomainEventDto From(DomainEvent e) => new(e.Id, e.EventId, e.EventType, e.SchemaVersion, e.AggregateType, e.AggregateId,
        e.BusinessUnitId, e.ClienteId, e.ProjetoId, e.ContratoId, e.AtivoId, e.CicloId, e.LocalidadeId, e.ActorUserId, e.ActorType, e.Source,
        e.CorrelationId, e.CausationId, e.PayloadJson, e.MetadataJson, e.OccurredAt, e.CreatedAt, e.UpdatedAt, e.ProcessedAt, e.Status,
        e.ErrorMessage);
}

/// <summary>
/// Página da listagem: <c>{ data, total, page, pageSize }</c>. <c>page</c>/<c>pageSize</c> como o Node os ecoa (o <c>Number()</c> da
/// query, ex.: 2.5); o banco usa a parte inteira (o <c>parseInt</c> do <c>limit</c>/<c>offset</c> do Knex).
/// </summary>
public sealed record DomainEventPageDto(
    IReadOnlyList<DomainEventListItemDto> Data,
    int Total,
    double Page,
    [property: JsonPropertyName("pageSize")] double PageSize);

/// <summary>Filtros da listagem (query string do Node, como veio).</summary>
public sealed record DomainEventListQuery(
    string? Page = null, string? PageSize = null, string? EventType = null, string? AggregateType = null, string? AggregateId = null,
    string? ClienteId = null, string? ProjetoId = null, string? ContratoId = null, string? AtivoId = null, string? CicloId = null,
    string? LocalidadeId = null, string? ActorUserId = null, string? Source = null, string? Status = null, string? OccurredAtFrom = null,
    string? OccurredAtTo = null);

/// <summary>
/// Filtro numérico do Node (<c>x ? Number(x) : undefined</c> + <c>if (params.x)</c>): vazio, 0 ou NaN = sem filtro; número não inteiro
/// (ou fora do int) = filtro que nunca casa (<see cref="Value"/> nulo).
/// </summary>
public sealed record NumberFilter(int? Value)
{
    public static NumberFilter? Parse(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return null;
        var n = NodeCompat.JsNumber(raw);
        if (n == 0 || double.IsNaN(n)) return null;
        return new NumberFilter(n is >= int.MinValue and <= int.MaxValue && Math.Floor(n) == n ? (int)n : null);
    }
}

/// <summary>Filtros resolvidos para o repositório.</summary>
public sealed record DomainEventFilter(
    int BusinessUnitId, IReadOnlyCollection<int>? RestrictToProjetoIds, string? EventType, string? AggregateType, NumberFilter? AggregateId,
    NumberFilter? ClienteId, NumberFilter? ProjetoId, NumberFilter? ContratoId, NumberFilter? AtivoId, NumberFilter? CicloId,
    NumberFilter? LocalidadeId, NumberFilter? ActorUserId, string? Source, string? Status, DateTime? OccurredAtFrom, DateTime? OccurredAtTo,
    int Offset, int Limit);

/// <summary>Consultas de <c>domain_events</c> (sem filtro global: a BU é conferida à mão, como no Node).</summary>
public interface IDomainEventQueryRepository
{
    Task<(int Total, IReadOnlyList<DomainEventListItemDto> Data)> ListAsync(DomainEventFilter filter, CancellationToken cancellationToken = default);

    Task<DomainEvent?> GetAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Até 500 eventos do agregado na BU, por ocorrência (mais recente primeiro). <paramref name="restrictToProjetoIds"/> nulo = sem
    /// restrição; lista = eventos desses projetos ou sem projeto (o escopo da listagem).
    /// </summary>
    Task<IReadOnlyList<DomainEvent>> ListByAggregateAsync(string aggregateType, int aggregateId, int businessUnitId,
        IReadOnlyCollection<int>? restrictToProjetoIds, CancellationToken cancellationToken = default);
}

/// <summary>
/// Consulta dos eventos de domínio (DomainEventsController + <c>listEvents</c>/<c>getEventById</c>/<c>findEventsByAggregate</c> do Node):
/// listagem paginada da BU ativa com escopo por projeto (sem projeto permitido = vazia; com projetos = deles ou sem projeto), detalhe
/// com o payload e os metadados mascarados de novo, e os eventos de um agregado (com o escopo da listagem desde o Node de 30/11).
/// </summary>
public sealed class DomainEventQueryService(IDomainEventQueryRepository repository, ICurrentBusinessUnit currentBusinessUnit,
    ICurrentOperationalScope currentScope)
{
    private int BusinessUnitId => currentBusinessUnit.Id
        ?? throw new InvalidOperationException("Business Unit ativa não definida: a rota precisa de [RequirePermission].");

    private OperationalScope Scope => currentScope.Scope
        ?? throw new InvalidOperationException("Escopo operacional não definido: a rota precisa de [RequirePermission].");

    /// <summary>GET /api/v1/domain-events.</summary>
    public async Task<DomainEventPageDto> ListAsync(DomainEventListQuery query, CancellationToken cancellationToken = default)
    {
        // page/pageSize: `x ? Number(x) : undefined`; `page > 0 ? page : 1`; `pageSize > 0 ? min(pageSize, 100) : 20`.
        var rawPage = string.IsNullOrEmpty(query.Page) ? double.NaN : NodeCompat.JsNumber(query.Page);
        var rawSize = string.IsNullOrEmpty(query.PageSize) ? double.NaN : NodeCompat.JsNumber(query.PageSize);
        var page = rawPage > 0 ? rawPage : 1;
        var pageSize = rawSize > 0 ? Math.Min(rawSize, 100) : 20;

        var scope = Scope;
        IReadOnlyCollection<int>? restrict = scope.IsGlobalBuAccess ? null : scope.AllowedProjectIds;
        if (restrict is { Count: 0 }) return new DomainEventPageDto([], 0, page, pageSize);

        // limit/offset do Knex: parseInt do valor.
        var limit = KnexInt(pageSize) ?? 0;
        var offset = KnexInt((page - 1) * pageSize) ?? 0;
        var filter = new DomainEventFilter(BusinessUnitId, restrict, Truthy(query.EventType), Truthy(query.AggregateType),
            NumberFilter.Parse(query.AggregateId), NumberFilter.Parse(query.ClienteId), NumberFilter.Parse(query.ProjetoId),
            NumberFilter.Parse(query.ContratoId), NumberFilter.Parse(query.AtivoId), NumberFilter.Parse(query.CicloId),
            NumberFilter.Parse(query.LocalidadeId), NumberFilter.Parse(query.ActorUserId), Truthy(query.Source), Truthy(query.Status),
            ParseDateTime(query.OccurredAtFrom), ParseDateTime(query.OccurredAtTo), offset, limit);
        var (total, data) = await repository.ListAsync(filter, cancellationToken);
        return new DomainEventPageDto(data, total, page, pageSize);
    }

    /// <summary>
    /// GET /api/v1/domain-events/:id(\d+): 404 DOMAIN_EVENT_NOT_FOUND; evento de outra BU ou de projeto fora do escopo = 403
    /// DOMAIN_EVENT_ACCESS_DENIED (evento sem BU é visível, como no Node); <c>payload_json</c>/<c>metadata_json</c> mascarados de novo
    /// (<c>JSON.stringify(sanitizePayload(JSON.parse(x)))</c>).
    /// </summary>
    public async Task<Result<DomainEventDto>> GetAsync(int? id, CancellationToken cancellationToken = default)
    {
        var evento = id is { } eventId ? await repository.GetAsync(eventId, cancellationToken) : null;
        if (evento is null) return new Error(ErrorType.NotFound, DomainEventQueryMessages.NaoEncontrado, DomainEventQueryMessages.NotFoundCode);
        if (evento.BusinessUnitId is { } bu && bu != BusinessUnitId)
            return new Error(ErrorType.Forbidden, DomainEventQueryMessages.AcessoNegado, DomainEventQueryMessages.AccessDeniedCode);
        var scope = Scope;
        if (!scope.IsGlobalBuAccess && evento.ProjetoId is { } projeto and not 0 && !scope.AllowedProjectIds.Contains(projeto))
            return new Error(ErrorType.Forbidden, DomainEventQueryMessages.AcessoNegado, DomainEventQueryMessages.AccessDeniedCode);
        return DomainEventDto.From(evento) with { PayloadJson = Remask(evento.PayloadJson), MetadataJson = Remask(evento.MetadataJson) };
    }

    /// <summary>
    /// GET /api/v1/domain-events/entity/:aggregateType/:aggregateId: os eventos do agregado na BU ativa (payload como gravado), com o
    /// escopo por projeto da listagem (Node de 30/11): acesso restrito sem projeto liberado = nenhum; senão os eventos dos projetos
    /// liberados ou sem projeto. <paramref name="aggregateId"/> que não é inteiro positivo (nulo, 0, negativo) = lista vazia, sem ir ao
    /// banco (antes o Node mandava <c>= NaN</c> ao MySQL e respondia 500).
    /// </summary>
    public async Task<IReadOnlyList<DomainEventDto>> ByAggregateAsync(string aggregateType, int? aggregateId, CancellationToken cancellationToken = default)
    {
        if (aggregateId is not (> 0 and var id)) return [];
        var scope = Scope;
        IReadOnlyCollection<int>? restrict = scope.IsGlobalBuAccess ? null : scope.AllowedProjectIds;
        if (restrict is { Count: 0 }) return [];
        return (await repository.ListByAggregateAsync(aggregateType, id, BusinessUnitId, restrict, cancellationToken)).Select(DomainEventDto.From).ToList();
    }

    /// <summary>Texto JSON mascarado de novo; vazio/nulo fica como está.</summary>
    private static string? Remask(string? json)
    {
        if (string.IsNullOrEmpty(json)) return json;
        var node = JsonNode.Parse(json); // JSON inválido: exceção → 500 com a mensagem da rota
        return node is null ? "null" : SensitiveDataMasker.MaskToJson(node);
    }

    private static string? Truthy(string? value) => string.IsNullOrEmpty(value) ? null : value;

    /// <summary><c>parseInt(n, 10)</c> do número (via <c>String(n)</c>); NaN = nulo.</summary>
    private static int? KnexInt(double value) => NodeCompat.ParseInt(NodeCompat.NumberToString(value));

    /// <summary>
    /// Texto de data/hora comparado com a coluna DATETIME (o MySQL converte o texto): "AAAA-MM-DD" (meia-noite) ou com hora
    /// ("AAAA-MM-DD HH:mm[:ss[.fff]]", também com "T"). Outro formato = filtro ignorado.
    /// </summary>
    public static DateTime? ParseDateTime(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        var text = value.Trim().Replace('T', ' ');
        string[] formats = ["yyyy-MM-dd", "yyyy-M-d", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss.FFFFFFF", "yyyy-M-d H:m",
            "yyyy-M-d H:m:s"];
        return DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }
}
