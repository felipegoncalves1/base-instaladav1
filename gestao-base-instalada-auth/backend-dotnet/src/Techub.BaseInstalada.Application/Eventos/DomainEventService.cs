using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Techub.BaseInstalada.Application.Abstractions;
using Techub.BaseInstalada.Domain.Eventos;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Security;

namespace Techub.BaseInstalada.Application.Eventos;

/// <summary>Uma alteração de campo: <c>{ field, oldValue, newValue }</c> (FieldChange do Node).</summary>
public sealed record FieldChange(string Field, object? OldValue, object? NewValue);

/// <summary>
/// Opções da comparação (ComputeFieldChangesOptions do Node). <see cref="DateFields"/>: colunas DATE, comparadas pela data
/// de calendário (o valor do banco é o <see cref="DateTime"/> local ou o texto ISO; o da tela, "AAAA-MM-DD"), como o Node
/// corrigido em 27/11 (antes comparava o instante e acusava mudança falsa toda vez que a tela reenviava a mesma data).
/// <see cref="NumericFields"/>: colunas DECIMAL, comparadas pelo valor numérico. <see cref="BooleanFields"/>: colunas TINYINT(1)
/// (o banco devolve 0/1 e a tela manda true/false/"SIM"/"NAO"), comparadas como booleano — o <c>booleanFields</c> que o Node
/// ganhou em 29/11 (reenviar <c>monitoramento</c> = 1 como <c>true</c> gerava <c>ciclo.alterado</c> sem mudança).
/// </summary>
public sealed record FieldChangeOptions
{
    public IReadOnlyCollection<string> DateFields { get; init; } = [];
    public IReadOnlyCollection<string> NumericFields { get; init; } = [];
    public IReadOnlyCollection<string> BooleanFields { get; init; } = [];

    /// <summary>Fuso das datas locais, para converter texto com fuso (…Z) na data local.</summary>
    public TimeSpan UtcOffset { get; init; } = SystemClock.DefaultOffset;
}

/// <summary>
/// computeFieldChanges do Node: só os campos enviados (presentes em <c>after</c>) cujo valor mudou (vazio, null e ausente
/// são iguais). <c>oldValue</c>/<c>newValue</c> são os valores como vieram (null no lugar de ausente). Datas devem chegar
/// como texto ISO (<see cref="NodeCompat.ToIsoUtc"/>) para o payload sair como o <c>Date.toJSON()</c> do Node.
/// </summary>
public static partial class FieldChanges
{
    public static IReadOnlyList<FieldChange> Compute(IReadOnlyDictionary<string, object?> before,
        IReadOnlyDictionary<string, object?> after, IEnumerable<string> fields, FieldChangeOptions? options = null)
    {
        options ??= new FieldChangeOptions();
        var changes = new List<FieldChange>();
        foreach (var field in fields)
        {
            if (!after.TryGetValue(field, out var newValue)) continue;
            before.TryGetValue(field, out var oldValue);
            if (!Equals(Normalize(field, oldValue, options), Normalize(field, newValue, options)))
                changes.Add(new FieldChange(field, oldValue, newValue));
        }
        return changes;
    }

    /// <summary><c>changes</c> do payload: <c>[{ field, oldValue, newValue }]</c>.</summary>
    public static JsonArray ToJson(IEnumerable<FieldChange> changes) =>
        new(changes.Select(c => (JsonNode?)new JsonObject
        {
            ["field"] = c.Field,
            ["oldValue"] = ToNode(c.OldValue),
            ["newValue"] = ToNode(c.NewValue),
        }).ToArray());

    /// <summary><c>camposAlterados</c> do payload: os nomes dos campos.</summary>
    public static JsonArray FieldNames(IEnumerable<FieldChange> changes) =>
        new(changes.Select(c => (JsonNode?)JsonValue.Create(c.Field)).ToArray());

    /// <summary>Valor para o JSON do payload (datas viram o texto ISO UTC do Node).</summary>
    public static JsonNode? ToNode(object? value) => value switch
    {
        null => null,
        JsonNode node => node.DeepClone(),
        string s => JsonValue.Create(s),
        bool b => JsonValue.Create(b),
        int i => JsonValue.Create(i),
        long l => JsonValue.Create(l),
        decimal m => JsonValue.Create(m),
        double d => JsonValue.Create(d),
        DateTime dt => JsonValue.Create(NodeCompat.ToIsoUtc(dt, SystemClock.DefaultOffset)),
        _ => JsonSerializer.SerializeToNode(value, value.GetType(), SensitiveDataMasker.RawJsonOptions),
    };

    private static object? Normalize(string field, object? value, FieldChangeOptions options)
    {
        if (value is null or "") return null;
        if (options.DateFields.Contains(field)) return CalendarDate(value, options.UtcOffset) ?? value;
        if (options.BooleanFields.Contains(field) && JsBoolean(value) is { } flag) return flag;
        if (options.NumericFields.Contains(field)) return Numeric(value) ?? value;
        return value is int or long or short ? Convert.ToInt64(value, CultureInfo.InvariantCulture) : value;
    }

    /// <summary>
    /// <c>toBoolean</c> do domainEventDiff do Node: <c>true</c>/1/"1"/"SIM"/"true" = verdadeiro; <c>false</c>/0/"0"/"NAO"/"false" =
    /// falso; qualquer outro valor fica como está (nulo aqui).
    /// </summary>
    private static bool? JsBoolean(object value) => value switch
    {
        bool b => b,
        "1" or "SIM" or "true" => true,
        "0" or "NAO" or "false" => false,
        int or long or short or double or decimal or float => Convert.ToDouble(value, CultureInfo.InvariantCulture) switch
        {
            1.0 => true,
            0.0 => false,
            _ => null,
        },
        _ => null,
    };

    /// <summary>Data de calendário de um valor de coluna DATE: <see cref="DateTime"/> local, "AAAA-MM-DD…" ou ISO com fuso.</summary>
    public static DateTime? CalendarDate(object? value, TimeSpan utcOffset)
    {
        switch (value)
        {
            case DateTime dateTime:
                return dateTime.Date;
            case string text when OffsetSuffix().IsMatch(text)
                                  && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var withOffset):
                return (withOffset.UtcDateTime + utcOffset).Date;
            case string text when DatePrefix().Match(text) is { Success: true } match
                                  && DateTime.TryParseExact(match.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day):
                return day;
            default:
                return null;
        }
    }

    private static decimal? Numeric(object value) => value switch
    {
        decimal m => m,
        int or long or short or double or float => Convert.ToDecimal(value, CultureInfo.InvariantCulture),
        string s when decimal.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) => parsed,
        _ => null,
    };

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}")]
    private static partial Regex DatePrefix();

    [GeneratedRegex(@"T\d{2}:\d{2}(:\d{2}(\.\d+)?)?(Z|[+-]\d{2}:?\d{2})$", RegexOptions.IgnoreCase)]
    private static partial Regex OffsetSuffix();
}

/// <summary>Montagem do <c>data</c> dos eventos (o <c>{ ...snapshot, campo: valor }</c> do Node).</summary>
public static class EventPayload
{
    /// <summary>Cópia do retrato da entidade (nulo = objeto vazio, como o <c>...null</c>) para acrescentar os campos do evento.</summary>
    public static JsonObject FromSnapshot(JsonObject? snapshot) => snapshot?.DeepClone().AsObject() ?? [];
}

/// <summary>Parâmetros de um evento de domínio (RecordEventParams do Node).</summary>
public sealed record DomainEventRequest(string EventType, string AggregateType, int? AggregateId)
{
    public int? BusinessUnitId { get; init; }
    public int? ActorUserId { get; init; }
    public int? ClienteId { get; init; }
    public int? ProjetoId { get; init; }
    public int? ContratoId { get; init; }
    public int? AtivoId { get; init; }
    public int? CicloId { get; init; }
    public int? LocalidadeId { get; init; }
    public string ActorType { get; init; } = "USER";
    public string Source { get; init; } = "WEB_APP";
    public string SchemaVersion { get; init; } = "1.0";

    /// <summary>Correlação explícita (integrações); nulo = a da requisição.</summary>
    public string? CorrelationId { get; init; }

    public string? CausationId { get; init; }
    public JsonObject Payload { get; init; } = [];

    /// <summary>
    /// Chaves do primeiro nível do <see cref="Payload"/> gravadas sem a máscara de dados sensíveis (bloco B10, ABI-14): o estado operacional do ciclo e o
    /// XML das NFs são o contrato com o Novo OE — o CNPJ da loja, o número de série e o número do Contrato precisam chegar inteiros (a máscara trocaria,
    /// por exemplo, um número de série de 11 dígitos por asteriscos, como se fosse CPF). A consulta dos eventos na tela continua mascarando na exibição.
    /// </summary>
    public IReadOnlyCollection<string> SemMascara { get; init; } = [];
}

/// <summary>
/// Modo estrito do catálogo (<c>DOMAIN_EVENTS_STRICT_MODE=true</c>, mesma variável do Node): evento fora do catálogo, ou
/// operacional sem BU, não é gravado. Desligado: grava e só registra o aviso no log.
/// </summary>
public sealed class DomainEventOptions
{
    public const string StrictModeVariable = "DOMAIN_EVENTS_STRICT_MODE";

    public bool StrictMode { get; set; }

    /// <summary><c>String(valor).toLowerCase() === 'true'</c>.</summary>
    public static bool ParseStrictMode(string? value) => string.Equals(value?.Trim(), "true", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Gravação dos eventos (outbox <c>domain_events</c>) e as consultas de nomes do envelope.</summary>
public interface IDomainEventStore
{
    Task<(string? Code, string? Name)?> FindBusinessUnitAsync(int businessUnitId, CancellationToken cancellationToken = default);

    Task<string?> FindUserNameAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Grava o evento fora da transação do caso de uso; falha não derruba a requisição (só o log).</summary>
    Task AppendAsync(DomainEvent domainEvent, CancellationToken cancellationToken = default);

    /// <summary>
    /// Acrescenta o evento ao contexto do caso de uso (bloco B10, ABI-14): vai para o banco no próximo <c>SaveChanges</c>, na mesma transação da
    /// operação — desfeita a transação, o evento some junto.
    /// </summary>
    void Add(DomainEvent domainEvent);
}

/// <summary>
/// Metadados acrescentados a todos os eventos gravados nesta requisição enquanto ligados (bloco B14 — ABI-04): a confirmação de uma Solicitação de
/// Conciliação põe o Nº, a versão e o código do Tenant da solicitação em <c>metadata.solicitacaoOe</c> de cada evento da operação e da criação dos
/// cadastros — o OE reconhece que eles são consequência da confirmação. Escopo da requisição.
/// </summary>
public sealed class DomainEventContexto
{
    /// <summary>O bloco <c>solicitacaoOe</c> dos metadados (nulo = nada a acrescentar).</summary>
    public JsonObject? SolicitacaoOe { get; private set; }

    public void Ligar(JsonObject solicitacaoOe) => SolicitacaoOe = solicitacaoOe;

    public void Desligar() => SolicitacaoOe = null;
}

/// <summary>Mensagens da gravação dos eventos (bloco B10, ABI-14).</summary>
public static class DomainEventMessages
{
    /// <summary>A operação foi desfeita porque o evento não pôde ser registrado.</summary>
    public const string OperacaoNaoRegistrada = "Não foi possível registrar a operação. Tente de novo.";
}

/// <summary>
/// Registro de eventos de domínio no outbox (DomainEventService.recordEvent do Node): confere o tipo no
/// <see cref="DomainEventCatalog"/> (modo estrito opcional), monta o envelope <c>{ eventId, eventType, schemaVersion,
/// occurredAt, sourceSystem, businessUnit, aggregate, correlationId, causationId, triggeredBy, data, metadata }</c>, mascara
/// dados sensíveis e grava com status RECORDED para o despachante de webhooks. Como no Node, nunca derruba o caso de uso:
/// qualquer falha vai para o log e devolve nulo.
/// </summary>
public sealed class DomainEventService(IDomainEventStore store, IRequestContext request, ICurrentBusinessUnit currentBusinessUnit,
    IClock clock, IOptions<AppEnvironmentOptions> environment, IOptions<DomainEventOptions> options, ILogger<DomainEventService> logger,
    DomainEventContexto? contexto = null)
{
    private static readonly Dictionary<string, string> SourceToOrigin = new()
    {
        ["WEB_APP"] = "ui", ["API"] = "api", ["SYSTEM_JOB"] = "job", ["IMPORT"] = "integration", ["INTEGRATION"] = "integration",
    };

    /// <summary>Grava o evento e devolve o <c>eventId</c> (nulo se recusado pelo modo estrito ou se a gravação falhou).</summary>
    public async Task<string?> RecordAsync(DomainEventRequest e, CancellationToken cancellationToken = default)
    {
        var domainEvent = await BuildAsync(e, cancellationToken);
        if (domainEvent is null) return null;
        try
        {
            await store.AppendAsync(domainEvent, cancellationToken);
            return domainEvent.EventId;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "[DomainEventService] Falha ao registrar o evento {EventType}.", e.EventType);
            return null;
        }
    }

    /// <summary>
    /// Evento gravado na transação da operação (bloco B10, ABI-14): monta e acrescenta ao contexto do caso de uso — a linha vai para o banco no
    /// próximo <c>SaveChanges</c> de quem chama, junto com a operação. Recusa do modo estrito, falha na montagem ou no acréscimo =
    /// <see cref="OperationNotRecordedException"/> ("Não foi possível registrar a operação. Tente de novo."): a transação é desfeita e nada da
    /// operação fica. Nenhum erro é ignorado. Devolve o <c>eventId</c> (bloco B13: a resposta ao OE guarda o evento que a leva).
    /// </summary>
    public async Task<string> AddAsync(DomainEventRequest e, CancellationToken cancellationToken = default)
    {
        DomainEvent? domainEvent;
        try
        {
            domainEvent = await BuildAsync(e, cancellationToken);
            if (domainEvent is not null) store.Add(domainEvent);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[DomainEventService] Falha ao registrar o evento {EventType} na transação.", e.EventType);
            throw new OperationNotRecordedException(DomainEventMessages.OperacaoNaoRegistrada, ex);
        }
        if (domainEvent is null) throw new OperationNotRecordedException(DomainEventMessages.OperacaoNaoRegistrada);
        return domainEvent.EventId;
    }

    /// <summary>
    /// Monta a linha do outbox sem gravar (o <c>recordEvent(params, trx)</c> do Node de 30/11: quem chama grava pela transação do caso de uso, e o
    /// evento some se ela for desfeita). As consultas do envelope (nome da BU e do autor) usam o contexto do caso de uso, como o <c>trx</c> do Node.
    /// Nulo se recusado pelo modo estrito ou se a montagem falhou (só o log, como no Node).
    /// </summary>
    public async Task<DomainEvent?> BuildAsync(DomainEventRequest e, CancellationToken cancellationToken = default)
    {
        var eventId = Guid.NewGuid().ToString();
        try
        {
            var strict = options.Value.StrictMode;
            var entry = DomainEventCatalog.Find(e.EventType);
            if (entry is null)
            {
                if (strict)
                {
                    logger.LogError("[DomainEventService] STRICT: tipo de evento fora do catálogo recusado: {EventType}", e.EventType);
                    return null;
                }
                logger.LogWarning("[DomainEventService] Tipo de evento fora do catálogo: {EventType}", e.EventType);
            }
            if (entry is { RequiresBusinessUnit: true } && e.BusinessUnitId is not > 0)
            {
                if (strict)
                {
                    logger.LogError("[DomainEventService] STRICT: businessUnitId obrigatório para {EventType}", e.EventType);
                    return null;
                }
                logger.LogWarning("[DomainEventService] Evento operacional sem businessUnitId: {EventType}", e.EventType);
            }

            var now = clock.Now;
            JsonObject? businessUnit = null;
            if (e.BusinessUnitId is > 0 and var buId)
            {
                var bu = await store.FindBusinessUnitAsync(buId, cancellationToken);
                businessUnit = new JsonObject { ["id"] = buId, ["codigo"] = bu?.Code, ["nome"] = bu?.Name };
            }
            var actorName = e.ActorUserId is > 0 and var actorId ? await store.FindUserNameAsync(actorId, cancellationToken) : null;

            var metadata = new JsonObject
            {
                ["environment"] = environment.Value.Name,
                ["origin"] = SourceToOrigin.GetValueOrDefault(e.Source, "ui"),
            };
            // Campos indefinidos somem do JSON no Node (JSON.stringify omite undefined).
            if (request.RequestId is { } requestId) metadata["requestId"] = requestId;
            if (request.IpAddress is { } ip) metadata["ip"] = ip;
            if (request.UserAgent is { } userAgent) metadata["userAgent"] = userAgent;
            // Bloco B14 (ABI-04): o Nº e a versão da Solicitação de Conciliação cuja confirmação gerou o evento (sem máscara: o Nº é o do OE).
            var solicitacaoOe = contexto?.SolicitacaoOe?.DeepClone();

            var correlationId = e.CorrelationId ?? request.CorrelationId;
            var envelope = new JsonObject
            {
                ["eventId"] = eventId,
                ["eventType"] = e.EventType,
                ["schemaVersion"] = e.SchemaVersion,
                ["occurredAt"] = NodeCompat.ToIsoUtc(now, clock.UtcOffset),
                ["sourceSystem"] = "BASE_INSTALADA",
                ["businessUnit"] = businessUnit,
                ["aggregate"] = new JsonObject { ["type"] = e.AggregateType, ["id"] = e.AggregateId },
                ["correlationId"] = correlationId,
                ["causationId"] = e.CausationId,
                ["triggeredBy"] = new JsonObject { ["type"] = e.ActorType.ToLowerInvariant(), ["id"] = e.ActorUserId, ["name"] = actorName },
                ["data"] = DadosDoEvento(e),
                ["metadata"] = SensitiveDataMasker.Mask(metadata),
            };
            if (solicitacaoOe is not null && envelope["metadata"] is JsonObject metadados) metadados["solicitacaoOe"] = solicitacaoOe;

            return new DomainEvent
            {
                EventId = eventId,
                EventType = e.EventType,
                SchemaVersion = e.SchemaVersion,
                AggregateType = e.AggregateType,
                AggregateId = e.AggregateId,
                BusinessUnitId = e.BusinessUnitId ?? currentBusinessUnit.Id,
                ClienteId = e.ClienteId,
                ProjetoId = e.ProjetoId,
                ContratoId = e.ContratoId,
                AtivoId = e.AtivoId,
                CicloId = e.CicloId,
                LocalidadeId = e.LocalidadeId,
                ActorUserId = e.ActorUserId,
                ActorType = e.ActorType,
                Source = e.Source,
                CorrelationId = Truncate(correlationId, 36),
                CausationId = Truncate(e.CausationId, 36),
                PayloadJson = envelope.ToJsonString(SensitiveDataMasker.RawJsonOptions),
                MetadataJson = envelope["metadata"]!.ToJsonString(SensitiveDataMasker.RawJsonOptions),
                OccurredAt = now,
                Status = "RECORDED",
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "[DomainEventService] Falha ao registrar o evento {EventType}.", e.EventType);
            return null;
        }
    }

    private static string? Truncate(string? value, int max) => value is null || value.Length <= max ? value : value[..max];

    /// <summary>O <c>data</c> mascarado, com as chaves de <see cref="DomainEventRequest.SemMascara"/> como vieram (no mesmo lugar).</summary>
    private static JsonNode? DadosDoEvento(DomainEventRequest e)
    {
        var data = SensitiveDataMasker.Mask(e.Payload);
        if (data is JsonObject mascarado)
            foreach (var chave in e.SemMascara)
                if (e.Payload.TryGetPropertyValue(chave, out var original)) mascarado[chave] = original?.DeepClone();
        return data;
    }
}
