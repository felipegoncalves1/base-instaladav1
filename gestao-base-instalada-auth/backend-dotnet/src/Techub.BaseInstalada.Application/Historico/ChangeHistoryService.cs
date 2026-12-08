using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Techub.Core.Application.Abstractions;
using Techub.Core.Application.Json;
using Techub.Core.Application.Results;

namespace Techub.BaseInstalada.Application.Historico;

/// <summary>
/// Histórico de alterações de um registro, "quem mudou o quê, de → para" (HistoryService do Node), genérico para os
/// recursos de <see cref="HistoryResources"/>. Fonte: <c>audit_logs</c> (old_values/new_values de cada ação de sucesso). O
/// registro precisa ser da BU ativa (senão 404). Ignora campos técnicos, mostra só o que mudou e troca ids de chaves
/// estrangeiras pelo texto do registro ("(registro não encontrado)" quando não existe). Mais recente primeiro; até 200
/// eventos (o limite vale antes de descartar as alterações sem mudança, como no Node).
/// </summary>
public sealed class ChangeHistoryService(IChangeHistoryRepository repository, IClock clock)
{
    public const int MaxEntries = 200;
    public const string SuccessMessage = "Success";
    public const string FallbackMessage = "Não foi possível carregar o histórico.";
    public const string InvalidIdMessage = "Registro não encontrado.";
    public const string NotFoundMessage = "Registro não encontrado ou não pertence à BU ativa.";
    public const string NotFoundLabel = "(registro não encontrado)";
    public const string RemovedUserName = "Usuário removido";

    public const string Create = "create";
    public const string Update = "update";
    public const string Delete = "delete";

    /// <summary>Campos técnicos que não interessam a quem lê o histórico.</summary>
    public static readonly IReadOnlySet<string> IgnoredFields = new HashSet<string>(StringComparer.Ordinal)
    {
        "id", "created_at", "updated_at", "deleted_at", "business_unit_id", "password_hash", "password", "token",
        "refresh_token", "secret", "xml_nf", "version",
    };

    /// <summary>Campo de chave estrangeira → tabela referenciada (FOREIGN_KEYS do Node; o texto vem do repositório).</summary>
    public static readonly IReadOnlyDictionary<string, string> ForeignKeys = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["cliente_id"] = "clientes",
        ["projeto_id"] = "projetos",
        ["contrato_id"] = "contratos",
        ["modelo_id"] = "modelos_ativo",
        ["localidade_id"] = "localidades",
        ["filial_saida_id"] = "filiais",
        ["ativo_id"] = "ativos",
        ["fabricante_id"] = "fabricantes",
        ["tipo_ativo_id"] = "tipos_ativo",
        ["tecnologia_id"] = "tecnologias",
        ["ciclo_substituto_id"] = "base_instalada_ciclos",
        ["projetoIds"] = "projetos",
        ["contratoIds"] = "contratos",
    };

    private static readonly string[] DeleteMarkers = ["exclus", "remoc", "delet", "cancelad"];
    private static readonly string[] CreateMarkers = ["criac", "cadastr", "create", "inclus"];

    /// <summary>GET /api/v1/&lt;recurso&gt;/:id/alteracoes. Id ausente, inválido ou ≤ 0 = 404 "Registro não encontrado.".</summary>
    public async Task<Result<IReadOnlyList<HistoryEntryDto>>> GetAsync(HistoryResource resource, int? recordId,
        CancellationToken cancellationToken = default)
    {
        if (recordId is not > 0) return Error.NotFound(InvalidIdMessage);
        var id = recordId.Value;
        if (!await repository.RecordExistsAsync(resource.Table, id, cancellationToken)) return Error.NotFound(NotFoundMessage);

        var rows = await repository.ListAuditAsync(resource.Table, id, MaxEntries, cancellationToken, resource.Actions);
        var entries = new List<HistoryEntryDto>();
        foreach (var row in rows)
        {
            var oldValues = ParseObject(row.OldValues);
            var newValues = ParseObject(row.NewValues);
            var type = EntryType(row.Action, oldValues, newValues);
            var changes = DiffValues(type, oldValues, newValues);
            if (type == Update && changes.Count == 0) continue;
            entries.Add(new HistoryEntryDto(
                row.Id,
                row.CreatedAt is { } at ? NodeCompat.ToIsoUtc(at, clock.UtcOffset) : "1970-01-01T00:00:00.000Z", // new Date(null)
                row.ActorUserId is { } actor && actor != 0 ? new HistoryActorDto(actor, row.ActorName ?? RemovedUserName) : null,
                row.Action,
                type,
                changes));
        }

        return Result.Success(await ResolveForeignKeysAsync(entries, cancellationToken));
    }

    /// <summary>Tipo do evento pelo nome da ação e pelos valores gravados (entryType do Node).</summary>
    public static string EntryType(string action, JsonObject? oldValues, JsonObject? newValues)
    {
        var a = action.ToLowerInvariant();
        if (DeleteMarkers.Any(m => a.Contains(m, StringComparison.Ordinal)) && newValues is null) return Delete;
        if (CreateMarkers.Any(m => a.Contains(m, StringComparison.Ordinal)) || (oldValues is null && newValues is not null)) return Create;
        return Update;
    }

    /// <summary>Mudanças campo a campo, sem campos técnicos; na atualização, só o que veio no novo e mudou (diffValues do Node).</summary>
    public static List<HistoryChangeDto> DiffValues(string type, JsonObject? oldValues, JsonObject? newValues)
    {
        var fields = new List<string>();
        foreach (var source in new[] { oldValues, newValues })
            if (source is not null)
                foreach (var (key, _) in source)
                    if (!fields.Contains(key)) fields.Add(key);

        var changes = new List<HistoryChangeDto>();
        foreach (var field in fields)
        {
            if (IgnoredFields.Contains(field)) continue;
            var oldValue = oldValues?[field];
            var newValue = newValues?[field];
            if (type == Update && (newValues is null || !newValues.ContainsKey(field))) continue;
            if (type == Update && SameAsJson(oldValue, newValue)) continue;
            if (type == Create && (newValue is null || IsEmptyString(newValue))) continue;
            changes.Add(new HistoryChangeDto(field, type == Create ? null : oldValue?.DeepClone(), type == Delete ? null : newValue?.DeepClone()));
        }
        return changes;
    }

    /// <summary>
    /// Igualdade do <c>JSON.stringify(a ?? null) === JSON.stringify(b ?? null)</c>: números pelo valor, textos exatos,
    /// listas item a item e objetos com as mesmas chaves na mesma ordem.
    /// </summary>
    public static bool SameAsJson(JsonNode? a, JsonNode? b)
    {
        if (a is null || b is null) return a is null && b is null;
        var kind = a.GetValueKind();
        if (kind != b.GetValueKind()) return false; // inclui true × false e 1 × "1"
        switch (kind)
        {
            case JsonValueKind.String:
                return string.Equals(a.GetValue<string>(), b.GetValue<string>(), StringComparison.Ordinal);
            case JsonValueKind.Number:
                return a.GetValue<double>().Equals(b.GetValue<double>());
            case JsonValueKind.Array:
                var left = a.AsArray();
                var right = b.AsArray();
                return left.Count == right.Count && left.Zip(right).All(p => SameAsJson(p.First, p.Second));
            case JsonValueKind.Object:
                var l = a.AsObject().ToList();
                var r = b.AsObject().ToList();
                return l.Count == r.Count && l.Zip(r).All(p => p.First.Key == p.Second.Key && SameAsJson(p.First.Value, p.Second.Value));
            default:
                return true; // true/true, false/false
        }
    }

    /// <summary>Troca ids de chaves estrangeiras pelo texto do registro (em lote, por tabela).</summary>
    private async Task<IReadOnlyList<HistoryEntryDto>> ResolveForeignKeysAsync(List<HistoryEntryDto> entries, CancellationToken cancellationToken)
    {
        var wanted = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
        foreach (var change in entries.SelectMany(e => e.Changes))
        {
            if (!ForeignKeys.TryGetValue(change.Field, out var table)) continue;
            foreach (var value in new[] { change.OldValue, change.NewValue })
                foreach (var item in value is JsonArray array ? array.ToArray() : [value])
                    if (ToJsNumber(item) is var n && n > 0 && n == Math.Floor(n) && n <= int.MaxValue)
                        (wanted.TryGetValue(table, out var set) ? set : wanted[table] = []).Add((int)n);
        }
        if (wanted.Count == 0) return entries;

        var labels = new Dictionary<string, IReadOnlyDictionary<int, string>>(StringComparer.Ordinal);
        foreach (var (table, ids) in wanted)
            labels[table] = await repository.LoadLabelsAsync(table, ids, cancellationToken);

        JsonNode? ToText(string field, JsonNode? value)
        {
            if (!ForeignKeys.TryGetValue(field, out var table) || value is null || IsEmptyString(value)) return value;
            labels.TryGetValue(table, out var map);
            JsonNode One(JsonNode? v) => JsonValue.Create(
                ToJsNumber(v) is var n && n == Math.Floor(n) && n is >= int.MinValue and <= int.MaxValue && map is not null
                && map.TryGetValue((int)n, out var label) && label is not null ? label : NotFoundLabel)!;
            return value is JsonArray array ? new JsonArray(array.Select(One).ToArray()) : One(value);
        }

        return entries.Select(e => e with
        {
            Changes = e.Changes.Select(c => c with { OldValue = ToText(c.Field, c.OldValue), NewValue = ToText(c.Field, c.NewValue) }).ToList(),
        }).ToList();
    }

    /// <summary>
    /// Valores gravados (texto JSON) → objeto. Texto JSON que contém outro JSON (gravado duas vezes) também vale, como o
    /// <c>parseJson</c> do Node sobre o que o mysql2 devolve; qualquer outra coisa = nulo.
    /// </summary>
    public static JsonObject? ParseObject(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var node = JsonNode.Parse(json);
            if (node is JsonObject obj) return obj;
            if (node is JsonValue value && value.GetValueKind() == JsonValueKind.String)
                return JsonNode.Parse(value.GetValue<string>()) as JsonObject;
            return null;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private static bool IsEmptyString(JsonNode node) =>
        node.GetValueKind() == JsonValueKind.String && node.GetValue<string>().Length == 0;

    /// <summary><c>Number(valor)</c> do JavaScript (NaN quando não é número).</summary>
    private static double ToJsNumber(JsonNode? node)
    {
        if (node is null) return 0;
        switch (node.GetValueKind())
        {
            case JsonValueKind.Number:
                return node.GetValue<double>();
            case JsonValueKind.True:
                return 1;
            case JsonValueKind.False:
                return 0;
            case JsonValueKind.String:
                var text = node.GetValue<string>().Trim();
                if (text.Length == 0) return 0;
                if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                    && long.TryParse(text[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex))
                    return hex;
                return double.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
                    CultureInfo.InvariantCulture, out var parsed) ? parsed : double.NaN;
            default:
                return double.NaN;
        }
    }
}
