using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Techub.BaseInstalada.DataLoad.Conversion;
using Techub.BaseInstalada.DataLoad.Schema;

namespace Techub.BaseInstalada.DataLoad.Planning;

/// <summary>Contagem de um tipo de achado numa coluna, com até 10 chaves primárias de exemplo (só os ids — nunca o valor).</summary>
public sealed class IssueTally(string? column, string kind, Severity severity, string? detail = null)
{
    public const int MaxSamples = 10;

    public string? Column { get; } = column;
    public string Kind { get; } = kind;
    public Severity Severity { get; } = severity;
    public string? Detail { get; } = detail;
    public long Count { get; private set; }
    public List<string> SampleKeys { get; } = [];

    public void Add(string key)
    {
        Count++;
        if (SampleKeys.Count < MaxSamples) SampleKeys.Add(key);
    }
}

/// <summary>
/// Linha convertida: valores na ordem das colunas lidas (as FKs para a própria tabela vão nulas e voltam em <see cref="Deferred"/>).
/// <see cref="Skipped"/>: linha órfã pulada (<see cref="OrphanResolver"/>) — não é gravada.
/// </summary>
public sealed record ConvertedRow(object?[] Values, IReadOnlyList<(string Column, object Value)> Deferred, object?[] KeyValues, bool HasError,
    bool Skipped = false);

/// <summary>
/// Conversão e conferência das linhas de uma tabela pelo <see cref="TablePlan"/>: converte cada valor (<see cref="ValueConverter"/>), resolve as FKs
/// órfãs (<see cref="Orphans"/>: linha pulada ou FK anulada), conta os achados por coluna, confere os índices únicos do destino (aproximação da
/// collation) e acumula o hash do conteúdo (independente da ordem das linhas) para a validação depois da carga. Linha pulada não entra em nada disso:
/// os achados, as duplicidades, os valores coletados e o hash são os das linhas que vão para o destino, com as FKs já anuladas.
/// </summary>
public sealed class TableAnalysis
{
    private readonly Dictionary<(string? Column, string Kind), IssueTally> _tallies = [];
    private readonly List<UniqueIndexTracker> _uniques = [];
    private readonly int[] _keyPositions;

    public TableAnalysis(TablePlan plan)
    {
        Plan = plan;
        var names = plan.SourcedColumns.Select(c => c.Target.Name).ToList();
        _keyPositions = plan.Target.PrimaryKey.Select(k => names.FindIndex(n => n.Equals(k, StringComparison.OrdinalIgnoreCase))).ToArray();
        foreach (var index in plan.Target.UniqueIndexes)
        {
            var tracker = UniqueIndexTracker.Create(index, names);
            if (tracker is null) UncheckedUniqueIndexes.Add(index.Name);
            else _uniques.Add(tracker);
        }
    }

    public TablePlan Plan { get; }
    public long RowsRead { get; private set; }
    public RowHasher Hash { get; } = new();
    public List<string> UncheckedUniqueIndexes { get; } = [];
    public IEnumerable<IssueTally> Issues => _tallies.Values;
    public bool HasErrors => _tallies.Values.Any(t => t.Severity == Severity.Erro);

    /// <summary>Valores convertidos de uma coluna (para o cálculo da SEQUENCE a partir de <c>ciclo_codigo</c>).</summary>
    public List<string> CollectedValues { get; } = [];

    /// <summary>Coluna cujos valores convertidos são guardados em <see cref="CollectedValues"/> (nula = nenhuma).</summary>
    public string? CollectColumn { get; init; }

    /// <summary>Conferência das FKs contra as linhas mantidas dos pais (nula = sem conferência).</summary>
    public OrphanResolver? Orphans { get; init; }

    public ConvertedRow Convert(object?[] sourceRow)
    {
        RowsRead++;
        var columns = Plan.SourcedColumns;
        var values = new object?[columns.Count];
        var key = KeyText(_keyPositions.Select(p => p >= 0 && p < sourceRow.Length ? sourceRow[p] : null).ToArray());
        var hasError = false;
        List<(string Column, string Issue, Severity Severity)>? issues = null;
        List<(string, object)>? deferred = null;
        for (var i = 0; i < columns.Count; i++)
        {
            var plan = columns[i];
            var converted = ValueConverter.Convert(sourceRow[i], plan.Target, plan.Rules);
            if (converted.Issue is { } issue)
            {
                (issues ??= []).Add((plan.Target.Name, issue, converted.Severity));
                hasError |= converted.IsError;
            }
            values[i] = converted.Value;
        }
        var keyValues = _keyPositions.Select(p => p >= 0 ? values[p] : null).ToArray();

        // Órfã numa FK obrigatória: a linha não vai para o destino (os outros achados dela não contam). Senão, as FKs anuláveis órfãs ficam NULL.
        if (Orphans?.Apply(values, key) == true) return new ConvertedRow(values, [], keyValues, HasError: false, Skipped: true);

        foreach (var (column, issue, severity) in issues ?? []) Tally(column, issue, severity).Add(key);
        if (CollectColumn is { } collect)
            for (var i = 0; i < columns.Count; i++)
                if (values[i] is string text && columns[i].Target.Name.Equals(collect, StringComparison.OrdinalIgnoreCase))
                    CollectedValues.Add(text);
        Hash.Add(values);
        foreach (var unique in _uniques)
            if (unique.Add(values, key) is { } duplicateOf)
                Tally(string.Join("+", unique.Index.Columns), IssueKinds.PossivelDuplicidade, Severity.Aviso,
                    $"índice {unique.Index.Name}: duplicado sob a collation do SQL Server (sem caixa/acento, espaços à direita); outra linha: {duplicateOf}").Add(key);

        for (var i = 0; i < columns.Count; i++)
        {
            if (!columns[i].Deferred || values[i] is null) continue;
            (deferred ??= []).Add((columns[i].Target.Name, values[i]!));
            values[i] = null;
        }
        return new ConvertedRow(values, deferred ?? [], keyValues, hasError);
    }

    private IssueTally Tally(string? column, string kind, Severity severity, string? detail = null)
    {
        if (!_tallies.TryGetValue((column, kind), out var tally))
            _tallies[(column, kind)] = tally = new IssueTally(column, kind, severity, detail);
        return tally;
    }

    /// <summary>"id=12" ou "user_id=3,table_key=clientes" (as chaves primárias: ids, não dados pessoais).</summary>
    private string KeyText(object?[] keyValues) =>
        string.Join(",", Plan.Target.PrimaryKey.Select((k, i) => $"{k}={Format(i < keyValues.Length ? keyValues[i] : null)}"));

    private static string Format(object? value) => value switch
    {
        null => "null",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };
}

/// <summary>
/// Hash do conteúdo de uma tabela que não depende da ordem das linhas: soma (com estouro) dos primeiros 8 bytes do SHA-256 de cada linha, numa forma
/// canônica por tipo (bit, inteiro, DECIMAL normalizado, data em ticks, texto, binário). Calculado sobre os valores convertidos na carga e sobre os
/// lidos de volta do destino — iguais = o conteúdo chegou inteiro.
/// </summary>
public sealed class RowHasher
{
    private ulong _sum;

    public long Rows { get; private set; }

    public string Value => $"{Rows}:{_sum:x16}";

    public void Add(IReadOnlyList<object?> values)
    {
        var sb = new StringBuilder();
        foreach (var value in values)
        {
            sb.Append(Canonical(value));
            sb.Append('\u001F');
        }
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()), hash);
        _sum = unchecked(_sum + BitConverter.ToUInt64(hash[..8]));
        Rows++;
    }

    public static string Canonical(object? value) => value switch
    {
        null or DBNull => "\u0000N",
        bool b => b ? "b1" : "b0",
        sbyte or byte or short or ushort or int or uint or long => "i" + System.Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
        ulong u => "i" + u.ToString(CultureInfo.InvariantCulture),
        decimal d => "d" + (d / 1.0000000000000000000000000000m).ToString(CultureInfo.InvariantCulture),
        DateTime dt => "t" + dt.Ticks.ToString(CultureInfo.InvariantCulture),
        string s => "s" + s.Length.ToString(CultureInfo.InvariantCulture) + ":" + s,
        byte[] bytes => "x" + System.Convert.ToBase64String(bytes),
        IFormattable f => "o" + f.ToString(null, CultureInfo.InvariantCulture),
        _ => "o" + value,
    };
}

/// <summary>
/// Conferência de um índice único do destino sobre as linhas convertidas, com o filtro do índice (<c>[deleted_at] IS NULL</c>, <c>[ativo] = 1</c>...)
/// e a comparação aproximada da collation (<see cref="CollationKey"/>); NULL conta como valor (o SQL Server recusa dois NULL num índice único sem
/// filtro, o MySQL aceita). Índice com filtro que não se sabe avaliar fica de fora (relatado).
/// </summary>
public sealed partial class UniqueIndexTracker
{
    private readonly int[] _positions;
    private readonly List<Func<object?[], bool>> _filter;
    private readonly Dictionary<string, string> _seen = new(StringComparer.Ordinal);

    private UniqueIndexTracker(UniqueIndexSchema index, int[] positions, List<Func<object?[], bool>> filter)
    {
        Index = index;
        _positions = positions;
        _filter = filter;
    }

    public UniqueIndexSchema Index { get; }

    public static UniqueIndexTracker? Create(UniqueIndexSchema index, IReadOnlyList<string> columns)
    {
        int Position(string name) => columns.ToList().FindIndex(c => c.Equals(name, StringComparison.OrdinalIgnoreCase));
        var positions = index.Columns.Select(Position).ToArray();
        if (positions.Any(p => p < 0)) return null;
        var filter = new List<Func<object?[], bool>>();
        if (!string.IsNullOrWhiteSpace(index.Filter))
        {
            foreach (var term in AndSplit().Split(index.Filter))
            {
                var match = Term().Match(term.Trim().Trim('(', ')'));
                if (!match.Success) return null;
                var position = Position(match.Groups["column"].Value);
                if (position < 0) return null;
                if (match.Groups["isnull"].Success)
                {
                    var not = match.Groups["not"].Success;
                    filter.Add(row => (row[position] is null) != not);
                }
                else if (match.Groups["text"].Success)
                {
                    var expected = match.Groups["text"].Value.Replace("''", "'", StringComparison.Ordinal);
                    filter.Add(row => row[position] is string s && CollationKey.Equal(s, expected));
                }
                else
                {
                    var number = long.Parse(match.Groups["number"].Value, CultureInfo.InvariantCulture);
                    filter.Add(row => row[position] switch
                    {
                        bool b => (b ? 1 : 0) == number,
                        null => false,
                        IConvertible c => c.ToInt64(CultureInfo.InvariantCulture) == number,
                        _ => false,
                    });
                }
            }
        }
        return new UniqueIndexTracker(index, positions, filter);
    }

    /// <summary>Acrescenta a linha (<paramref name="rowKey"/>: a chave primária dela); devolve a chave da linha anterior com a mesma chave do índice, ou nulo.</summary>
    public string? Add(object?[] values, string rowKey)
    {
        if (_filter.Any(f => !f(values))) return null;
        var key = string.Join('\u001F', _positions.Select(p => values[p] switch
        {
            null => "\u0001NULL",
            string s => CollationKey.For(s),
            var other => RowHasher.Canonical(other),
        }));
        if (_seen.TryGetValue(key, out var first)) return first;
        _seen[key] = rowKey;
        return null;
    }

    [GeneratedRegex(@"\s+AND\s+", RegexOptions.IgnoreCase)]
    private static partial Regex AndSplit();

    [GeneratedRegex(@"^\[(?<column>[^\]]+)\]\s*(?:(?<isnull>IS\s+(?<not>NOT\s+)?NULL)|=\s*(?:N'(?<text>(?:[^']|'')*)'|(?<number>-?\d+)))$", RegexOptions.IgnoreCase)]
    private static partial Regex Term();
}
