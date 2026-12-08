using System.Globalization;
using Techub.BaseInstalada.DataLoad.Conversion;
using Techub.BaseInstalada.DataLoad.Schema;

namespace Techub.BaseInstalada.DataLoad.Planning;

/// <summary>O que a carga faz com uma linha órfã com <c>--skip-orphans</c> (sem a opção, qualquer órfã é erro e nada é gravado).</summary>
public static class OrphanActions
{
    /// <summary>FK em coluna obrigatória (ou anulável que um CHECK exige preenchida): a linha não é copiada — e os filhos dela também ficam órfãos.</summary>
    public const string PularLinha = "pular_linha";

    /// <summary>FK em coluna anulável (inclusive a FK para a própria tabela): a linha é copiada com a coluna NULL.</summary>
    public const string AnularColuna = "anular_coluna";
}

/// <summary>
/// Valores de chave das colunas que uma FK referencia: inteiros num <see cref="HashSet{T}"/> de <see cref="long"/> (todas as FKs do modelo apontam para
/// <c>[id]</c>); texto pela chave da collation (<see cref="CollationKey"/>: o SQL Server compara a FK sem caixa/acento); chave composta pelos valores
/// canônicos juntos.
/// </summary>
public sealed class KeySet
{
    private readonly HashSet<long> _integers = [];
    private readonly HashSet<string> _others = new(StringComparer.Ordinal);

    public long Count => _integers.Count + _others.Count;

    public bool Add(IReadOnlyList<object?> key) => AsInteger(key, out var number) ? _integers.Add(number) : _others.Add(Text(key));

    public bool Contains(IReadOnlyList<object?> key) => AsInteger(key, out var number) ? _integers.Contains(number) : _others.Contains(Text(key));

    private static bool AsInteger(IReadOnlyList<object?> key, out long value)
    {
        value = 0;
        if (key.Count != 1) return false;
        switch (key[0])
        {
            case sbyte or byte or short or ushort or int or uint or long:
                value = System.Convert.ToInt64(key[0], CultureInfo.InvariantCulture);
                return true;
            default:
                return false;
        }
    }

    private static string Text(IReadOnlyList<object?> key) =>
        string.Join('\u001F', key.Select(v => v is string s ? "s" + CollationKey.For(s) : RowHasher.Canonical(v)));

    /// <summary>A chave para o relatório: "12" ou "12|7" — só números (ids); outro tipo de valor não é escrito (poderia ser dado pessoal).</summary>
    public static string Format(IReadOnlyList<object?> key) =>
        string.Join("|", key.Select(v => v switch
        {
            sbyte or byte or short or ushort or int or uint or long or ulong => ((IFormattable)v).ToString(null, CultureInfo.InvariantCulture),
            _ => "(valor não numérico omitido)",
        }));
}

/// <summary>
/// Chaves de uma tabela nas colunas que alguma FK referencia (em geral <c>id</c>): as das linhas mantidas (<see cref="Kept"/>) e as das puladas por
/// serem órfãs (<see cref="Skipped"/>, para o relatório dizer "pai pulado em cascata"). Preenchidas na conferência, na ordem da carga (o pai sempre antes
/// do filho); na cópia, só consultadas.
/// </summary>
public sealed class ReferencedKey(string table, IReadOnlyList<string> columns)
{
    public string Table { get; } = table;
    public IReadOnlyList<string> Columns { get; } = columns;
    public KeySet Kept { get; } = new();
    public KeySet Skipped { get; } = new();

    /// <summary>A tabela já foi conferida. Falsa = tabela/coluna ausente na origem (a estrutura já bloqueia): as FKs para ela não são conferidas.</summary>
    public bool Ready { get; internal set; }
}

/// <summary>As <see cref="ReferencedKey"/> de todas as tabelas referenciadas por FKs do modelo (uma por tabela + colunas referenciadas).</summary>
public sealed class ReferenceRegistry
{
    private readonly Dictionary<string, List<ReferencedKey>> _byTable = new(StringComparer.OrdinalIgnoreCase);

    public ReferenceRegistry(IEnumerable<TableSchema> tables)
    {
        var list = tables.ToList();
        var names = list.Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var fk in list.SelectMany(t => t.ForeignKeys))
        {
            if (!names.Contains(fk.PrincipalTable) || Find(fk.PrincipalTable, fk.PrincipalColumns) is not null) continue;
            if (!_byTable.TryGetValue(fk.PrincipalTable, out var keys)) _byTable[fk.PrincipalTable] = keys = [];
            keys.Add(new ReferencedKey(fk.PrincipalTable, fk.PrincipalColumns));
        }
    }

    public IReadOnlyList<ReferencedKey> Of(string table) => _byTable.TryGetValue(table, out var keys) ? keys : [];

    public ReferencedKey? Find(string table, IReadOnlyList<string> columns) =>
        Of(table).FirstOrDefault(k => k.Columns.Count == columns.Count
                                      && k.Columns.Zip(columns).All(p => p.First.Equals(p.Second, StringComparison.OrdinalIgnoreCase)));
}

/// <summary>Órfãs de uma FK: linhas puladas/anuladas, quantas por pai pulado (cascata), até 20 valores de chave ausentes e até 10 linhas de exemplo (ids).</summary>
public sealed class OrphanTally(string table, ForeignKeySchema foreignKey, string action, string? nullingForbiddenBy)
{
    public const int MaxMissingKeys = 20;
    public const int MaxSampleRows = 10;

    private readonly HashSet<string> _missing = new(StringComparer.Ordinal);

    public string Table { get; } = table;
    public ForeignKeySchema ForeignKey { get; } = foreignKey;

    /// <summary><see cref="OrphanActions.PularLinha"/> ou <see cref="OrphanActions.AnularColuna"/>.</summary>
    public string Action { get; } = action;

    /// <summary>Coluna anulável que um CHECK exige preenchida (ex.: <c>chk_user_project_access_scope</c>): a linha é pulada em vez de anulada.</summary>
    public string? NullingForbiddenBy { get; } = nullingForbiddenBy;

    public long SkippedRows { get; private set; }
    public long NulledRows { get; private set; }

    /// <summary>Das linhas contadas, quantas apontam para uma linha do pai que existe na origem, mas foi pulada (cascata).</summary>
    public long ParentSkippedRows { get; private set; }

    public long Rows => SkippedRows + NulledRows;
    public long MissingKeyCount => _missing.Count;
    public List<string> MissingKeys { get; } = [];
    public List<string> SampleRows { get; } = [];

    internal void Add(string rowKey, IReadOnlyList<object?> parentKey, bool parentSkipped)
    {
        if (Action == OrphanActions.PularLinha) SkippedRows++;
        else NulledRows++;
        if (parentSkipped) ParentSkippedRows++;
        var text = KeySet.Format(parentKey);
        if (_missing.Add(text) && MissingKeys.Count < MaxMissingKeys) MissingKeys.Add(text);
        if (SampleRows.Count < MaxSampleRows) SampleRows.Add(rowKey);
    }
}

/// <summary>
/// Integridade referencial de uma tabela sobre as linhas convertidas: para cada FK do modelo, o valor (não nulo) precisa existir entre as linhas
/// <b>mantidas</b> do pai — em cascata: linha de pai pulada deixa os filhos órfãos. Linha órfã numa FK obrigatória (ou anulável que um CHECK exige
/// preenchida) é pulada; numa FK anulável, fica com a coluna NULL. A FK para a própria tabela (<c>ciclo_substituto_id</c>, gravada no fim) segue a regra
/// da anulável. A decisão é a mesma com e sem <c>--skip-orphans</c> (sem a opção, o runner trata cada órfã como erro e não grava nada).
/// <para>Na conferência (<c>record</c> = verdadeiro) as chaves das linhas mantidas/puladas vão para o <see cref="ReferenceRegistry"/> e a FK para a
/// própria tabela é conferida no fim (<see cref="Complete"/>), quando todas as linhas já foram lidas. Na cópia (<c>record</c> = falso), as chaves já estão
/// completas e só são consultadas — as mesmas linhas são puladas/anuladas (a origem é uma fotografia consistente), e <see cref="SkippedRows"/>/
/// <see cref="RemovedSums"/> ajustam a validação à origem filtrada.</para>
/// </summary>
public sealed class OrphanResolver
{
    private sealed record Check(ForeignKeySchema Fk, int[] Positions, ReferencedKey Parent, OrphanTally Tally);

    private readonly bool _record;
    private readonly List<Check> _checks = [];
    private readonly List<(ReferencedKey Key, int[] Positions)> _own = [];
    private readonly Dictionary<int, string> _keyColumns = [];
    private readonly List<(Check Check, string RowKey, object?[] Key)> _pendingSelf = [];

    public OrphanResolver(TablePlan plan, ReferenceRegistry registry, bool record)
    {
        _record = record;
        var names = plan.SourcedColumns.Select(c => c.Target.Name).ToList();
        int Position(string column) => names.FindIndex(n => n.Equals(column, StringComparison.OrdinalIgnoreCase));

        foreach (var key in registry.Of(plan.Target.Name))
        {
            var positions = key.Columns.Select(Position).ToArray();
            if (positions.All(p => p >= 0)) _own.Add((key, positions));
        }
        foreach (var fk in plan.Target.ForeignKeys)
        {
            var parent = registry.Find(fk.PrincipalTable, fk.PrincipalColumns);
            var positions = fk.Columns.Select(Position).ToArray();
            // Coluna da FK ausente na origem: o destino recebe NULL (nada a conferir).
            if (parent is null || positions.Any(p => p < 0)) continue;
            // Pai ainda não conferido: tabela/coluna ausente na origem (já é erro de estrutura) — ou a própria tabela, conferida no fim.
            var selfDuringCheck = fk.IsSelfReference && record && _own.Any(o => ReferenceEquals(o.Key, parent));
            if (!parent.Ready && !selfDuringCheck) continue;
            var (action, forbiddenBy) = ActionFor(plan.Target, fk);
            _checks.Add(new Check(fk, positions, parent, new OrphanTally(plan.Target.Name, fk, action, forbiddenBy)));
        }
        foreach (var column in plan.Target.KeyColumns)
            if (Position(column) is var position and >= 0) _keyColumns[position] = column;
    }

    /// <summary>Linhas puladas (distintas) da tabela.</summary>
    public long SkippedRows { get; private set; }

    /// <summary>Valores de FK anulados (uma FK numa linha = 1).</summary>
    public long NulledValues { get; private set; }

    /// <summary>
    /// Quanto as linhas puladas e as colunas anuladas tiram das somas das colunas-chave inteiras (<see cref="TableSchema.KeyColumns"/>): a soma da
    /// origem menos isto = a soma esperada no destino.
    /// </summary>
    public Dictionary<string, long> RemovedSums { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>As FKs conferidas (inclusive as sem órfãs: <see cref="OrphanTally.Rows"/> = 0).</summary>
    public IEnumerable<OrphanTally> Tallies => _checks.Select(c => c.Tally);

    /// <summary>
    /// Ação para as órfãs de uma FK: anulável (todas as colunas) = anula — salvo se um CHECK da tabela exige a coluna preenchida (<c>[coluna] is not
    /// null</c>, como o <c>chk_user_project_access_scope</c>: anular faria o banco recusar a linha), aí pula; obrigatória = pula; para a própria tabela =
    /// anula (a coluna é gravada depois, então é sempre anulável).
    /// </summary>
    public static (string Action, string? NullingForbiddenBy) ActionFor(TableSchema table, ForeignKeySchema fk)
    {
        if (fk.IsSelfReference) return (OrphanActions.AnularColuna, null);
        if (!fk.Columns.All(c => table.Column(c)?.IsNullable == true)) return (OrphanActions.PularLinha, null);
        var forbiddenBy = table.Checks.FirstOrDefault(check =>
        {
            var sql = string.Join(' ', check.Sql.Split((char[])[' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
            return fk.Columns.Any(c => sql.Contains($"[{c}] is not null", StringComparison.OrdinalIgnoreCase));
        })?.Name;
        return forbiddenBy is null ? (OrphanActions.AnularColuna, null) : (OrphanActions.PularLinha, forbiddenBy);
    }

    /// <summary>
    /// Confere as FKs da linha convertida (<paramref name="values"/>, na ordem das colunas lidas; <paramref name="rowKey"/> = a chave primária, para o
    /// relatório). Verdadeiro = a linha é pulada; falso = a linha fica, com as FKs anuláveis órfãs anuladas em <paramref name="values"/>.
    /// </summary>
    public bool Apply(object?[] values, string rowKey)
    {
        var skip = false;
        List<(Check Check, object?[] Key)>? toNull = null;
        foreach (var check in _checks)
        {
            if (check.Fk.IsSelfReference && _record) continue; // o pai pode vir depois na tabela: conferida em Complete
            if (KeyOf(values, check.Positions) is not { } key || check.Parent.Kept.Contains(key)) continue;
            if (check.Tally.Action == OrphanActions.PularLinha)
            {
                skip = true;
                check.Tally.Add(rowKey, key, check.Parent.Skipped.Contains(key));
            }
            else
            {
                (toNull ??= []).Add((check, key));
            }
        }

        if (skip)
        {
            SkippedRows++;
            foreach (var position in _keyColumns.Keys) Remove(position, values[position]);
            if (_record)
                foreach (var (own, positions) in _own)
                    if (KeyOf(values, positions) is { } ownKey) own.Skipped.Add(ownKey);
            return true;
        }

        foreach (var (check, key) in toNull ?? [])
        {
            check.Tally.Add(rowKey, key, check.Parent.Skipped.Contains(key));
            Nullify(values, check.Positions);
        }
        if (_record)
        {
            foreach (var (own, positions) in _own)
                if (KeyOf(values, positions) is { } ownKey) own.Kept.Add(ownKey);
            foreach (var check in _checks.Where(c => c.Fk.IsSelfReference))
                if (KeyOf(values, check.Positions) is { } selfKey) _pendingSelf.Add((check, rowKey, selfKey));
        }
        return false;
    }

    /// <summary>
    /// Fim da tabela na conferência: a FK para a própria tabela contra as linhas mantidas (pai pulado ou inexistente = anulada) e as chaves da tabela
    /// ficam prontas para os filhos.
    /// </summary>
    public void Complete()
    {
        if (!_record) return;
        foreach (var (check, rowKey, key) in _pendingSelf)
        {
            if (check.Parent.Kept.Contains(key)) continue;
            check.Tally.Add(rowKey, key, check.Parent.Skipped.Contains(key));
            for (var i = 0; i < check.Positions.Length; i++) Remove(check.Positions[i], key[i]);
            NulledValues++;
        }
        _pendingSelf.Clear();
        foreach (var (own, _) in _own) own.Ready = true;
    }

    private void Nullify(object?[] values, int[] positions)
    {
        foreach (var position in positions)
        {
            Remove(position, values[position]);
            values[position] = null;
        }
        NulledValues++;
    }

    private void Remove(int position, object? value)
    {
        if (value is null || !_keyColumns.TryGetValue(position, out var column)) return;
        RemovedSums[column] = RemovedSums.GetValueOrDefault(column) + System.Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }

    /// <summary>Valores da FK na linha; nulo se alguma coluna for NULL (o SQL Server não confere a FK).</summary>
    private static object?[]? KeyOf(object?[] values, int[] positions)
    {
        var key = new object?[positions.Length];
        for (var i = 0; i < positions.Length; i++)
        {
            if (values[positions[i]] is not { } value) return null;
            key[i] = value;
        }
        return key;
    }
}
